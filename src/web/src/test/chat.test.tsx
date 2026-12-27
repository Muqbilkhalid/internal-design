import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import type { ChatMessage } from '../features/chat/chatApi';
import { composeProblem, formatSize, hideReasonProblem, mergeMessages } from '../features/chat/chatRules';
import { setRealtime } from '../features/chat/realtime';
import type { Realtime, RealtimeEvents } from '../features/chat/realtime';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';

const upload = vi.hoisted(() => vi.fn());
vi.mock('../features/projects/api/filesApi', async (orig) => ({ ...(await orig<typeof import('../features/projects/api/filesApi')>()), uploadFile: upload }));

const ME = 'u-me';
const OTHER = 'u-other';
const user = (role: SessionUser['role']): SessionUser => ({ role, id: ME, name: 'Me', email: 'me@example.com', language: 'en' });

const msg = (seq: number, over: Partial<ChatMessage> = {}): ChatMessage => ({
  id: `m${seq}`, projectId: 'p1', seq, senderId: OTHER, senderName: 'Sara', senderRole: 'CLIENT', body: `text ${seq}`, attachments: [],
  createdAt: '2026-12-22T10:00:00Z', isHidden: false, hiddenReason: null, hiddenAt: null, ...over,
});
const page = (items: ChatMessage[], over: Record<string, unknown> = {}) => ({ items: [...items].reverse(), nextBefore: null, unread: 0, canWrite: true, ...over });
const PROJECT = { id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', services: [], references: [], spaces: [], styleIds: [], version: 'v1' };

/** A fake hub: tests push events with `emit`. */
function fakeRealtime(joinError?: string) {
  const handlers = new Set<RealtimeEvents>();
  const join = vi.fn(async () => {
    if (joinError) throw new Error(joinError);
  });
  const rt: Realtime = {
    subscribe: (h) => {
      handlers.add(h);
      return () => handlers.delete(h);
    },
    join,
    leave: vi.fn(async () => undefined),
    stop: vi.fn(async () => undefined),
  };
  setRealtime(rt);
  return { join, rt, emit: (fn: (h: RealtimeEvents) => void) => act(() => handlers.forEach(fn)) };
}

beforeEach(async () => {
  tokenStore.clear();
  await setLanguage('en');
  upload.mockReset();
  Element.prototype.scrollIntoView = vi.fn();
});
afterEach(() => vi.unstubAllGlobals());

function chatApi(first: unknown, extra: Record<string, () => Response> = {}) {
  return mockApi({
    'GET /api/v1/projects/p1/messages': () => (first instanceof Response ? first : json(first)),
    'GET /api/v1/projects/p1': () => json(PROJECT),
    'GET /api/v1/chats/unread': () => json({ totalUnread: 0, items: [] }),
    'POST /api/v1/projects/p1/messages/read': () => json({ projectId: 'p1', lastReadSeq: 3, unread: 0 }),
    ...extra,
  });
}

describe('chat rules', () => {
  it('merges by id and keeps oldest first', () => {
    const merged = mergeMessages([msg(2), msg(1)], [msg(3), msg(2, { isHidden: true, body: null })]);
    expect(merged.map((m) => m.id)).toEqual(['m1', 'm2', 'm3']);
    expect(merged[1].isHidden).toBe(true);
  });
  it('checks the composer (text 1-4000, files max 10)', () => {
    expect(composeProblem('  ', 0)).toBe('empty');
    expect(composeProblem('', 1)).toBeNull();
    expect(composeProblem('hi', 0)).toBeNull();
    expect(composeProblem('x'.repeat(4001), 0)).toBe('tooLong');
    expect(composeProblem('hi', 11)).toBe('tooMany');
  });
  it('checks the hide reason (5-500)', () => {
    expect(hideReasonProblem('')).toBe('required');
    expect(hideReasonProblem('abcd')).toBe('tooShort');
    expect(hideReasonProblem('abcde')).toBeNull();
    expect(hideReasonProblem('x'.repeat(501))).toBe('tooLong');
  });
  it('formats sizes', () => {
    expect(formatSize(500)).toBe('500 B');
    expect(formatSize(2048)).toBe('2 KB');
    expect(formatSize(3 * 1024 * 1024)).toBe('3.0 MB');
  });
});

describe('client chat', () => {
  it('shows the messages oldest first, joins the project and marks them read', async () => {
    const rt = fakeRealtime();
    const calls = chatApi(page([msg(1), msg(2), msg(3, { senderId: ME, senderName: 'Me', senderRole: 'CLIENT' })], { unread: 2 }));
    renderApp('/client/projects/p1/chat', user('client'));
    const items = await screen.findAllByTestId('chat-message');
    expect(items.map((i) => i.textContent)).toEqual([expect.stringContaining('text 1'), expect.stringContaining('text 2'), expect.stringContaining('text 3')]);
    expect(within(items[2]).getByText('You')).toBeInTheDocument();
    expect(rt.join).toHaveBeenCalledWith('p1');
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/projects/p1/messages/read')).toBe(true));
  });

  it('adds a live message and replaces a hidden one', async () => {
    const rt = fakeRealtime();
    chatApi(page([msg(1)]));
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText('text 1');
    rt.emit((h) => h.messageCreated?.(msg(2, { body: 'live hello' })));
    expect(await screen.findByText('live hello')).toBeInTheDocument();
    rt.emit((h) => h.messageHidden?.(msg(2, { isHidden: true, body: null })));
    expect(await screen.findByText('This message was hidden by the platform team.')).toBeInTheDocument();
    expect(screen.queryByText('live hello')).not.toBeInTheDocument();
  });

  it('sends text, shows it once even when the live copy arrives too', async () => {
    const rt = fakeRealtime();
    const sent = msg(2, { senderId: ME, senderName: 'Me', body: 'my words' });
    const calls = chatApi(page([msg(1)]), { 'POST /api/v1/projects/p1/messages': () => json(sent, 201) });
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText('text 1');
    await userEvent.type(screen.getByLabelText('Message'), '  my words ');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    await screen.findByText('my words');
    rt.emit((h) => h.messageCreated?.(sent));
    expect(screen.getAllByText('my words')).toHaveLength(1);
    const post = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/projects/p1/messages');
    expect(post?.body).toEqual({ body: 'my words', fileIds: null });
    expect(screen.getByLabelText('Message')).toHaveValue('');
  });

  it('does not send an empty message', async () => {
    fakeRealtime();
    const calls = chatApi(page([]));
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText(/No messages yet/);
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    expect(await screen.findByText('Write a message or attach a file.')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'POST' && c.path.endsWith('/messages'))).toBe(false);
  });

  it('uploads attachments as CHAT_ATTACHMENT, sends their ids and stops at 10 files', async () => {
    fakeRealtime();
    let n = 0;
    upload.mockImplementation(async (file: File) => ({ id: `f${++n}`, name: file.name, contentType: 'application/pdf', sizeBytes: 10, purpose: 'CHAT_ATTACHMENT', scanStatus: 'CLEAN', createdAt: '' }));
    const calls = chatApi(page([]), { 'POST /api/v1/projects/p1/messages': () => json(msg(1, { senderId: ME, body: null }), 201) });
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText(/No messages yet/);
    const files = Array.from({ length: 11 }, (_, i) => new File(['x'], `plan${i}.pdf`, { type: 'application/pdf' }));
    await userEvent.upload(screen.getByTestId('chat-file-input'), files);
    await screen.findByText('A message can have at most 10 files.');
    expect(upload).toHaveBeenCalledTimes(10);
    expect(upload.mock.calls[0][1]).toBe('CHAT_ATTACHMENT');
    expect(screen.getByRole('button', { name: 'Attach files' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Remove plan0.pdf' }));
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/projects/p1/messages')).toBe(true));
    const post = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/projects/p1/messages');
    expect(post?.body).toEqual({ body: null, fileIds: ['f2', 'f3', 'f4', 'f5', 'f6', 'f7', 'f8', 'f9', 'f10'] });
  });

  it('shows the API error when sending is refused', async () => {
    fakeRealtime();
    chatApi(page([]), { 'POST /api/v1/projects/p1/messages': () => problem(400, 'file_not_available') });
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText(/No messages yet/);
    await userEvent.type(screen.getByLabelText('Message'), 'hi');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    expect(await screen.findByText(/not ready or was rejected/)).toBeInTheDocument();
    expect(screen.getByLabelText('Message')).toHaveValue('hi');
  });

  it('loads older messages with the cursor', async () => {
    fakeRealtime();
    const older = page([msg(3), msg(4)]);
    let first = true;
    const calls = chatApi(page([msg(5), msg(6)], { nextBefore: 5 }), {
      'GET /api/v1/projects/p1/messages': () => (first ? ((first = false), json(page([msg(5), msg(6)], { nextBefore: 5 }))) : json(older)),
    });
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText('text 6');
    await userEvent.click(screen.getByRole('button', { name: 'Load older messages' }));
    await screen.findByText('text 3');
    expect(calls.filter((c) => c.path.endsWith('/messages')).at(-1)?.query.get('before')).toBe('5');
    expect(screen.queryByRole('button', { name: 'Load older messages' })).not.toBeInTheDocument();
    expect(screen.getAllByTestId('chat-message').map((i) => i.textContent?.match(/text \d/)?.[0])).toEqual(['text 3', 'text 4', 'text 5', 'text 6']);
  });
});

describe('freelancer chat', () => {
  it('is read only for a reassigned freelancer: no composer, no mark-read, explanation shown', async () => {
    fakeRealtime('chat_read_only');
    const calls = chatApi(page([msg(1)], { canWrite: false, unread: 0 }));
    renderApp('/freelancer/projects/p1/chat', user('freelancer'));
    await screen.findByText('text 1');
    expect(screen.getByText(/read only for you/)).toBeInTheDocument();
    expect(screen.queryByLabelText('Message')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Send' })).not.toBeInTheDocument();
    expect(calls.some((c) => c.path.endsWith('/read'))).toBe(false);
  });

  it('shows "no access" for a freelancer who declined (404)', async () => {
    fakeRealtime('not_found');
    chatApi(problem(404, 'not_found'));
    renderApp('/freelancer/projects/p1/chat', user('freelancer'));
    expect(await screen.findByText('You do not have access to this chat.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Message')).not.toBeInTheDocument();
  });
});

describe('admin chat', () => {
  const hiddenForAdmin = msg(1, { isHidden: true, body: 'rude text', hiddenReason: 'Offensive language', hiddenAt: '2026-12-22T11:00:00Z' });

  it('hides a message with a reason and shows the placeholder', async () => {
    fakeRealtime();
    const calls = chatApi(page([msg(1)]), {
      'POST /api/v1/admin/messages/m1/hide': () => json(hiddenForAdmin),
    });
    renderApp('/admin/projects/p1/chat', user('admin'));
    await screen.findByText('text 1');
    await userEvent.click(screen.getByRole('button', { name: 'Hide' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Hide message' }));
    expect(await within(dialog).findByText('Write the reason.')).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Reason (not shown to others)'), 'Offensive language');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Hide message' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls.find((c) => c.path === '/api/v1/admin/messages/m1/hide')?.body).toEqual({ reason: 'Offensive language' });
    expect(screen.getByText('This message was hidden by the platform team.')).toBeInTheDocument();
    // Admins keep the text and the reason.
    expect(screen.getByText('rude text')).toBeInTheDocument();
    expect(screen.getByText(/Offensive language/)).toBeInTheDocument();
  });

  it('only admins get the hide button', async () => {
    fakeRealtime();
    chatApi(page([msg(1)]));
    renderApp('/client/projects/p1/chat', user('client'));
    await screen.findByText('text 1');
    expect(screen.queryByRole('button', { name: 'Hide' })).not.toBeInTheDocument();
  });
});

describe('Arabic', () => {
  it('shows the chat in Arabic with RTL strings', async () => {
    await setLanguage('ar');
    fakeRealtime();
    chatApi(page([]));
    renderApp('/client/projects/p1/chat', user('client'));
    expect(await screen.findByText('لا توجد رسائل بعد. اكتب أول رسالة.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إرسال' })).toBeInTheDocument();
  });
});
