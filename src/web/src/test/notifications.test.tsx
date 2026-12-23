import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setRealtime } from '../features/chat/realtime';
import type { Realtime, RealtimeEvents } from '../features/chat/realtime';
import { notificationRoute } from '../features/notifications/notificationLink';
import type { NotificationItem } from '../features/notifications/notificationsApi';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, renderApp } from './helpers';

const user = (role: SessionUser['role']): SessionUser => ({ role, id: 'u1', name: 'Me', email: 'me@example.com', language: 'en' });
const note = (id: string, over: Partial<NotificationItem> = {}, link: Partial<NotificationItem['link']> = {}): NotificationItem => ({
  id, eventCode: 'N-03', title: `Title ${id}`, body: `Body ${id}`, createdAt: '2026-12-22T10:00:00Z', readAt: null, isRead: false,
  link: { entityType: 'service', projectId: 'p1', serviceId: 's1', route: '/projects/p1/services/s1', ...link }, ...over,
});
const paged = (items: NotificationItem[], total = items.length, page = 1) => ({ items, page, pageSize: 20, total });

function fakeRealtime() {
  const handlers = new Set<RealtimeEvents>();
  const rt: Realtime = {
    subscribe: (h) => {
      handlers.add(h);
      return () => handlers.delete(h);
    },
    join: vi.fn(async () => undefined),
    leave: vi.fn(async () => undefined),
    stop: vi.fn(async () => undefined),
  };
  setRealtime(rt);
  return { emit: (fn: (h: RealtimeEvents) => void) => act(() => handlers.forEach(fn)) };
}

beforeEach(async () => {
  tokenStore.clear();
  await setLanguage('en');
});

describe('notification links', () => {
  it('builds the route by role', () => {
    expect(notificationRoute(note('a'), 'client')).toBe('/client/projects/p1/services/s1');
    expect(notificationRoute(note('a'), 'admin')).toBe('/admin/services/s1');
    expect(notificationRoute(note('a', {}, { route: '/offers/s1' }), 'freelancer')).toBe('/freelancer/offers/s1');
    expect(notificationRoute(note('a', {}, { route: '/work/s1' }), 'freelancer')).toBe('/freelancer/work/s1');
    expect(notificationRoute(note('a', { eventCode: 'N-19' }), 'client')).toBe('/client/projects/p1/chat');
    expect(notificationRoute(note('a', {}, { serviceId: null, route: '/projects/p1' }), 'freelancer')).toBe('/freelancer/projects/p1');
    expect(notificationRoute(note('a', {}, { projectId: null, serviceId: null, route: '/work' }), 'freelancer')).toBe('/freelancer/work');
    expect(notificationRoute(note('a', {}, { serviceId: null, route: '/admin/queue' }), 'admin')).toBe('/admin/queue');
  });
});

describe('bell', () => {
  it('shows the unread count and follows the hub event', async () => {
    const hub = fakeRealtime();
    mockApi({ 'GET /api/v1/notifications/unread-count': () => json({ unread: 3 }) });
    renderApp('/client/notifications', user('client'));
    expect(await screen.findByRole('link', { name: 'Notifications, 3 unread' })).toBeInTheDocument();
    hub.emit((h) => h.unreadNotifications?.({ unread: 7 }));
    expect(await screen.findByRole('link', { name: 'Notifications, 7 unread' })).toBeInTheDocument();
    hub.emit((h) => h.unreadNotifications?.({ unread: 0 }));
    await waitFor(() => expect(screen.queryByTestId('bell-badge')).toBeNull());
  });
});

describe('notifications page', () => {
  it('lists, marks one and all read, and opens the linked page', async () => {
    fakeRealtime();
    const api = mockApi({
      'GET /api/v1/notifications/unread-count': () => json({ unread: 2 }),
      'GET /api/v1/notifications': () => json(paged([note('a'), note('b', { isRead: true, readAt: '2026-12-22T11:00:00Z' })])),
      'POST /api/v1/notifications/a/read': () => json({ marked: 1, unread: 1 }),
      'POST /api/v1/notifications/read-all': () => json({ marked: 1, unread: 0 }),
    });
    const router = renderApp('/client/notifications', user('client'));
    expect(await screen.findByText('Title a')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Mark as read' }));
    await waitFor(() => expect(api.some((c) => c.method === 'POST' && c.path.endsWith('/notifications/a/read'))).toBe(true));
    expect(screen.queryByRole('button', { name: 'Mark as read' })).toBeNull();
    await userEvent.click(screen.getByText('Title b'));
    await waitFor(() => expect(router.state.location.pathname).toBe('/client/projects/p1/services/s1'));
  });

  it('mark all read reloads the list', async () => {
    fakeRealtime();
    let read = false;
    const api = mockApi({
      'GET /api/v1/notifications/unread-count': () => json({ unread: 1 }),
      'GET /api/v1/notifications': () => json(paged([note('a', read ? { isRead: true, readAt: '2026-12-22T11:00:00Z' } : {})])),
      'POST /api/v1/notifications/read-all': () => {
        read = true;
        return json({ marked: 1, unread: 0 });
      },
    });
    renderApp('/admin/notifications', user('admin'));
    await userEvent.click(await screen.findByRole('button', { name: 'Mark all as read' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled());
    expect(api.some((c) => c.path.endsWith('/notifications/read-all'))).toBe(true);
  });

  it('pages, filters unread and shows empty and error states', async () => {
    fakeRealtime();
    const api = mockApi({
      'GET /api/v1/notifications/unread-count': () => json({ unread: 0 }),
      'GET /api/v1/notifications': (c) =>
        c.query.get('unreadOnly') === 'true' ? json(paged([])) : c.query.get('page') === '2' ? json(paged([note('c')], 21, 2)) : json(paged([note('a'), note('b')], 21, 1)),
    });
    renderApp('/freelancer/notifications', user('freelancer'));
    await screen.findByText('Title a');
    await userEvent.click(screen.getByRole('button', { name: 'Load more' }));
    expect(await screen.findByText('Title c')).toBeInTheDocument();
    expect(screen.getByText('Title a')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Unread' }));
    expect(await screen.findByText('No unread notifications.')).toBeInTheDocument();
    expect(api.some((c) => c.query.get('unreadOnly') === 'true')).toBe(true);
  });

  it('shows an error with retry and works in Arabic', async () => {
    fakeRealtime();
    await setLanguage('ar');
    let fail = true;
    mockApi({
      'GET /api/v1/notifications/unread-count': () => json({ unread: 0 }),
      'GET /api/v1/notifications': () => (fail ? new Response('x', { status: 500 }) : json(paged([note('a')]))),
    });
    renderApp('/client/notifications', user('client'));
    expect(await screen.findByText('تعذّر تحميل الإشعارات.')).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: /مرة أخرى|Try again|حاول/ }));
    expect(await screen.findByText('Title a')).toBeInTheDocument();
  });
});

describe('preferences', () => {
  it('toggles an email category and keeps workflow locked', async () => {
    fakeRealtime();
    const api = mockApi({
      'GET /api/v1/notifications/unread-count': () => json({ unread: 0 }),
      'GET /api/v1/me/notification-preferences': () => json({ items: [{ category: 'CHAT_MESSAGES', channel: 'EMAIL', enabled: true }, { category: 'REMINDERS', channel: 'EMAIL', enabled: true }] }),
      'PUT /api/v1/me/notification-preferences': (c) => json({ items: (c.body as { items: unknown[] }).items }),
    });
    renderApp('/client/notifications/preferences', user('client'));
    const chat = await screen.findByRole('switch', { name: /Email for chat messages/ });
    expect(chat).toBeChecked();
    expect(screen.getByRole('switch', { name: /Workflow updates/ })).toBeDisabled();
    await userEvent.click(chat);
    await waitFor(() => expect(chat).not.toBeChecked());
    const put = api.find((c) => c.method === 'PUT');
    expect(put?.body).toEqual({ items: [{ category: 'CHAT_MESSAGES', channel: 'EMAIL', enabled: false }, { category: 'REMINDERS', channel: 'EMAIL', enabled: true }] });
    expect(await screen.findByText('Preferences saved.')).toBeInTheDocument();
  });
});
