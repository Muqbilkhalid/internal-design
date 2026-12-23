import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/client';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import type { DeliveryRound } from '../features/freelancer/deliveryApi';
import {
  canAsk, canDeliver, canSubmitDraft, draftOf, frozenRounds, isImplementation, linkProblem, noteProblem, questionProblem,
} from '../features/freelancer/deliveryRules';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const upload = vi.hoisted(() => vi.fn());
vi.mock('../features/projects/api/filesApi', async (orig) => ({ ...(await orig<typeof import('../features/projects/api/filesApi')>()), uploadFile: upload }));

const freelancer: SessionUser = { role: 'freelancer', name: 'Nora Salem', email: 'nora@example.com', language: 'en' };
const calls = (all: Call[], method: string, path: string) => all.filter((c) => c.method === method && c.path === path);

const DESIGN = { id: 'cat-d', code: 'D-01', nameAr: 'التصميم الداخلي', nameEn: 'Interior design', type: 'Design' };
const FITOUT = { id: 'cat-i', code: 'I-01', nameAr: 'تنفيذ متكامل', nameEn: 'Full fit-out', type: 'Implementation' };

const svc = (c: typeof DESIGN, status: string, allowedActions: string[], over: Record<string, unknown> = {}) => ({
  id: 's1', reference: 'PRJ-1-s1', projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: 'c1',
  catalogService: c, status, isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null,
  submittedAt: '2026-12-01T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', needsMyAction: false, allowedActions, note: null,
  revisionsUsed: 0, revisionsAllowed: 3, version: 'v7', reminderDue: false, rated: false, ...over,
});
const item = (id: string, over: Record<string, unknown> = {}) => ({
  id, kind: 'FILE', fileId: `f-${id}`, fileName: `${id}.pdf`, url: null, title: `${id}.pdf`, note: null, sortOrder: 0, ...over,
});
const round = (no: number, status: string, deliverables: unknown[], over: Record<string, unknown> = {}): DeliveryRound =>
  ({
    id: `r${no}`, roundNo: no, status, freelancerId: 'fr1', note: null, deliveredAt: status === 'DRAFT' ? null : '2026-12-18T10:00:00Z',
    reviewedAt: null, revisionComment: null, revisionNo: null, deliverables, ...over,
  }) as DeliveryRound;
const project = { id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', services: [], references: [], spaces: [], styleIds: [], version: 'v1' };

function workApi(s: ReturnType<typeof svc>, rounds: DeliveryRound[], questions: unknown[] = [], extra: Record<string, () => Response> = {}) {
  return mockApi({
    [`GET /api/v1/services/${s.id}`]: () => json(s),
    [`GET /api/v1/services/${s.id}/history`]: () => json([]),
    [`GET /api/v1/services/${s.id}/deliveries`]: () => json(rounds),
    [`GET /api/v1/services/${s.id}/info-requests`]: () => json(questions),
    'GET /api/v1/projects/p1': () => json(project),
    ...extra,
  });
}

beforeEach(async () => {
  tokenStore.clear();
  await setLanguage('en');
  upload.mockReset();
});
afterEach(() => vi.unstubAllGlobals());

describe('delivery rules', () => {
  it('reads the actions, the service type and the rounds', () => {
    const s = svc(FITOUT, 'IN_PROGRESS', ['ask', 'deliver']);
    expect(canAsk(s as never)).toBe(true);
    expect(canDeliver(svc(DESIGN, 'IN_PROGRESS', []) as never)).toBe(false);
    expect(isImplementation(s as never)).toBe(true);
    const rounds = [round(2, 'DRAFT', []), round(1, 'REVISION_REQUESTED', [item('a')])];
    expect(draftOf(rounds)?.roundNo).toBe(2);
    expect(frozenRounds(rounds).map((r) => r.roundNo)).toEqual([1]);
  });
  it('validates links like the server (https only, 2048 max)', () => {
    expect(linkProblem('')).toBe('required');
    expect(linkProblem('http://a.com')).toBe('https_only');
    expect(linkProblem('not a url')).toBe('https_only');
    expect(linkProblem(`https://a.com/${'x'.repeat(2048)}`)).toBe('max_2048');
    expect(linkProblem(' https://a.com/x ')).toBeNull();
  });
  it('validates the question and the note', () => {
    expect(questionProblem('  ')).toBe('required');
    expect(questionProblem('x'.repeat(1001))).toBe('max_1000');
    expect(questionProblem('Which color?')).toBeNull();
    expect(noteProblem('x'.repeat(2001))).toBe('max_2000');
    expect(noteProblem('')).toBeNull();
  });
  it('needs at least one item and no running upload to deliver (BR-16)', () => {
    expect(canSubmitDraft(undefined, false)).toBe(false);
    expect(canSubmitDraft(round(1, 'DRAFT', []), false)).toBe(false);
    expect(canSubmitDraft(round(1, 'DRAFT', [item('a')]), true)).toBe(false);
    expect(canSubmitDraft(round(1, 'DRAFT', [item('a')]), false)).toBe(true);
  });
});

describe('FW-05 deliveries', () => {
  it('shows the draft with its items; Deliver is disabled while the draft is empty', async () => {
    workApi(svc(DESIGN, 'IN_PROGRESS', ['ask', 'deliver']), []);
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByText('Draft: delivery 1')).toBeInTheDocument();
    expect(screen.getByText('Nothing added yet. Upload files or add links.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Deliver' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Ask the client' })).toBeInTheDocument();
  });

  it('shows no action when allowedActions is empty and says the view is read-only (reassigned freelancer)', async () => {
    const frozen = round(1, 'DELIVERED', [item('plan')], { note: 'First version' });
    workApi(svc(DESIGN, 'IN_PROGRESS', []), [frozen]);
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByText(/read-only view/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Deliver' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ask the client' })).not.toBeInTheDocument();
    expect(screen.getByText('Delivery 1')).toBeInTheDocument();
    expect(screen.getByText('First version')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Remove' })).not.toBeInTheDocument();
  });

  it('adds a link: rejects http without a request, then posts https with the title', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [], [], {
      'POST /api/v1/services/s1/deliverables': () => json(round(1, 'DRAFT', [item('l1', { kind: 'LINK', fileId: null, url: 'https://x.com/a', title: 'Board' })])),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.type(await screen.findByLabelText('Link (https://)'), 'http://x.com/a');
    await userEvent.click(screen.getByRole('button', { name: 'Add link' }));
    expect(await screen.findByText('Enter a link that starts with https://')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')).toHaveLength(0);
    await userEvent.clear(screen.getByLabelText('Link (https://)'));
    await userEvent.type(screen.getByLabelText('Link (https://)'), 'https://x.com/a');
    await userEvent.type(screen.getByLabelText('Title (optional)'), 'Board');
    await userEvent.click(screen.getByRole('button', { name: 'Add link' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')).toHaveLength(1));
    expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')[0].body).toEqual({ url: 'https://x.com/a', title: 'Board' });
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1/deliveries')).toHaveLength(2));
  });

  it('uploads a file with purpose DELIVERABLE and attaches it to the draft', async () => {
    upload.mockResolvedValue({ id: 'file-9', fileName: 'plan.pdf' });
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [], [], {
      'POST /api/v1/services/s1/deliverables': () => json(round(1, 'DRAFT', [item('a')])),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await screen.findByText('Draft: delivery 1');
    await userEvent.upload(screen.getByTestId('upload-DELIVERABLE'), new File(['x'], 'plan.pdf', { type: 'application/pdf' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')).toHaveLength(1));
    expect(upload).toHaveBeenCalledWith(expect.any(File), 'DELIVERABLE');
    expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')[0].body).toEqual({ fileId: 'file-9' });
  });

  it('shows a scanner rejection and does not attach the file', async () => {
    upload.mockRejectedValue(new ApiError(422, { status: 422, code: 'file_infected', title: 'x' } as never));
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), []);
    renderApp('/freelancer/work/s1', freelancer);
    await screen.findByText('Draft: delivery 1');
    await userEvent.upload(screen.getByTestId('upload-DELIVERABLE'), new File(['x'], 'bad.pdf', { type: 'application/pdf' }));
    expect(await screen.findByText(/rejected by the security scan/)).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/deliverables')).toHaveLength(0);
  });

  it('removes a draft item', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('a')])], [], {
      'DELETE /api/v1/services/s1/deliverables/a': () => new Response(null, { status: 204 }),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Remove' }));
    await waitFor(() => expect(calls(log, 'DELETE', '/api/v1/services/s1/deliverables/a')).toHaveLength(1));
  });

  it('delivers: confirm dialog with the summary and the freeze warning, then sends note, version and one key', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('a'), item('l', { kind: 'LINK', fileId: null, url: 'https://x.com' })])], [], {
      'POST /api/v1/services/s1/actions/deliver': () => json(svc(DESIGN, 'DELIVERED', [])),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Deliver' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('1 file(s) and 1 link(s) will be delivered.')).toBeInTheDocument();
    expect(within(dialog).getByText("You can't remove files after delivery.")).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Delivery note (optional)'), '  Please review  ');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Deliver' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/deliver')).toHaveLength(1));
    const post = calls(log, 'POST', '/api/v1/services/s1/actions/deliver')[0];
    expect(post.body).toEqual({ note: 'Please review', version: 'v7' });
    expect(post.idempotency).toMatch(/[0-9a-f-]{36}/);
    expect(await screen.findByText('Delivered. Waiting for the client\'s review.')).toBeInTheDocument();
  });

  it('deliver 400 (no item): keeps the dialog open with a clear message', async () => {
    workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('a')])], [], {
      'POST /api/v1/services/s1/actions/deliver': () => problem(400, 'validation_failed', { deliverables: ['required'] }),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Deliver' }));
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deliver' }));
    expect(await screen.findByText('Add at least one file or link before delivering.')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('deliver 409 service_not_in_progress: closes the dialog, toasts the API text and reloads', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('a')])], [], {
      'POST /api/v1/services/s1/actions/deliver': () => problem(409, 'service_not_in_progress'),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Deliver' }));
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deliver' }));
    expect(await screen.findByText(/not in progress, so it cannot be delivered/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('remove 409 deliverable_frozen: toast and reload', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('a')])], [], {
      'DELETE /api/v1/services/s1/deliverables/a': () => problem(409, 'deliverable_frozen'),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Remove' }));
    expect(await screen.findByText(/cannot be changed or removed/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
  });

  it('asks the client: validates, sends question + version + key, then reloads', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['ask', 'deliver']), [], [], {
      'POST /api/v1/services/s1/actions/ask': () => json(svc(DESIGN, 'AWAITING_CLIENT', [])),
    });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Ask the client' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Send question' }));
    expect(await within(dialog).findByText('This is required')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/ask')).toHaveLength(0);
    await userEvent.type(within(dialog).getByLabelText('Your question'), 'Which paint?');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Send question' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/ask')).toHaveLength(1));
    const post = calls(log, 'POST', '/api/v1/services/s1/actions/ask')[0];
    expect(post.body).toEqual({ question: 'Which paint?', version: 'v7' });
    expect(post.idempotency).toMatch(/[0-9a-f-]{36}/);
    expect(await screen.findByText('Question sent. Waiting for the client\'s reply.')).toBeInTheDocument();
  });

  it('ask 409 service_not_askable: toast with the API text and reload', async () => {
    const log = workApi(svc(DESIGN, 'IN_PROGRESS', ['ask']), [], [], { 'POST /api/v1/services/s1/actions/ask': () => problem(409, 'service_not_askable') });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Ask the client' }));
    await userEvent.type(within(await screen.findByRole('dialog')).getByLabelText('Your question'), 'Which paint?');
    await userEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Send question' }));
    expect(await screen.findByText(/only while the service is in progress or in revision/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
  });

  it('ask 403: toast and reload', async () => {
    workApi(svc(DESIGN, 'IN_PROGRESS', ['ask']), [], [], { 'POST /api/v1/services/s1/actions/ask': () => problem(403, 'forbidden') });
    renderApp('/freelancer/work/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Ask the client' }));
    await userEvent.type(within(await screen.findByRole('dialog')).getByLabelText('Your question'), 'Which paint?');
    await userEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Send question' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('shows the questions with the client answers, and hides Deliver while awaiting the client', async () => {
    workApi(svc(DESIGN, 'AWAITING_CLIENT', []), [], [
      { id: 'q1', question: 'Which paint?', askedAt: '2026-12-19T10:00:00Z', status: 'ANSWERED', answer: 'Matte white', answeredAt: '2026-12-20T10:00:00Z' },
      { id: 'q2', question: 'Which floor?', askedAt: '2026-12-21T10:00:00Z', status: 'OPEN', answer: null, answeredAt: null },
    ]);
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByText('Matte white')).toBeInTheDocument();
    expect(screen.getByText('Which floor?')).toBeInTheDocument();
    expect(screen.getByText('No answer yet.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Deliver' })).not.toBeInTheDocument();
  });

  it('lists frozen rounds with the revision comment and opens a file through the signed link', async () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    workApi(svc(DESIGN, 'REVISION', ['ask', 'deliver'], { revisionsUsed: 1 }), [
      round(1, 'REVISION_REQUESTED', [item('plan')], { revisionComment: 'Change the sofa', revisionNo: 1 }),
      round(2, 'DRAFT', []),
    ], [], { 'GET /api/v1/files/f-plan/url': () => json({ url: 'https://files.example/plan', expiresAt: '2026-12-22T10:00:00Z' }) });
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByText('Draft: delivery 2')).toBeInTheDocument();
    expect(screen.getByText('Changes requested')).toBeInTheDocument();
    expect(screen.getByText('Change the sofa')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Download' }));
    await waitFor(() => expect(open).toHaveBeenCalledWith('https://files.example/plan', '_blank', 'noopener'));
    open.mockRestore();
  });

  it('implementation: uses the site hand-over wording', async () => {
    workApi(svc(FITOUT, 'IN_PROGRESS', ['deliver']), [round(1, 'DRAFT', [item('photo')])]);
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByText('Site hand-over (draft 1)')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Upload photos and documents' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Submit site hand-over' }));
    expect(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Submit hand-over' })).toBeInTheDocument();
  });

  it('renders in Arabic', async () => {
    await setLanguage('ar');
    workApi(svc(DESIGN, 'IN_PROGRESS', ['ask', 'deliver']), []);
    renderApp('/freelancer/work/s1', { ...freelancer, language: 'ar' });
    expect(await screen.findByText('مسودة: التسليم 1')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'سؤال العميل' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'تسليم' })).toBeDisabled();
  });
});
