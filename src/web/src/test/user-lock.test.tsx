import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const admin: SessionUser = { role: 'admin', name: 'Root Admin', email: 'root@example.com', language: 'en' };
const ID = '44444444-4444-4444-4444-444444444441';
const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, total: items.length });
const item = (over: Record<string, unknown> = {}) => ({
  id: ID,
  fullName: 'Lina Client',
  email: 'lina@example.com',
  mobile: null,
  status: 'ACTIVE',
  preferredLanguage: 'EN',
  createdAt: '2026-12-01T10:00:00Z',
  invitedAt: null,
  lastSignInAt: null,
  isLocked: false,
  lockReason: null,
  lockedUntil: null,
  lockedAt: null,
  ...over,
});
const locked = (over: Record<string, unknown> = {}) =>
  item({ isLocked: true, lockReason: 'too_many_wrong_codes', lockedAt: '2026-12-29T09:00:00Z', lockedUntil: '2026-12-30T09:00:00Z', ...over });
const detail = (over: Record<string, unknown> = {}) => ({
  ...item(),
  emailConfirmed: true,
  mobileConfirmed: false,
  statusReason: null,
  projectCounts: {},
  consents: [],
  ...over,
});
const lastCall = (calls: Call[], method: string, path: string) => [...calls].reverse().find((c) => c.method === method && c.path === path);

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('Locked users (admin)', () => {
  it('shows a Locked badge with the date and reason, none for unlocked rows', async () => {
    mockApi({
      'GET /api/v1/admin/clients': () => json(page([locked(), item({ id: 'x2', fullName: 'Free User', email: 'free@example.com' })])),
    });
    renderApp('/admin/clients', admin);
    const badge = await screen.findByText(/Locked until/);
    expect(badge).toHaveTextContent(/2026/);
    expect(badge).toHaveAttribute('title', 'Too many wrong codes in a row');
    expect(screen.getAllByText(/Locked until/)).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: 'Unlock' })).toHaveLength(1);
  });

  it('sends the locked filter as a query parameter', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/clients': () => json(page([locked()])) });
    renderApp('/admin/clients', admin);
    await screen.findByText(/Locked until/);
    expect(lastCall(calls, 'GET', '/api/v1/admin/clients')?.query.has('locked')).toBe(false);
    await userEvent.selectOptions(screen.getByLabelText('Lock'), 'true');
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/admin/clients')?.query.get('locked')).toBe('true'));
    await userEvent.selectOptions(screen.getByLabelText('Lock'), 'false');
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/admin/clients')?.query.get('locked')).toBe('false'));
  });

  it('has the filter on the freelancer and admin lists too', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/freelancers': () => json(page([])),
      'GET /api/v1/admin/admins': () => json(page([])),
    });
    const router = renderApp('/admin/freelancers', admin);
    await userEvent.selectOptions(await screen.findByLabelText('Lock'), 'true');
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/admin/freelancers')?.query.get('locked')).toBe('true'));
    await router.navigate('/admin/admins');
    await screen.findByRole('heading', { name: 'Admins', level: 1 });
    await userEvent.selectOptions(await screen.findByLabelText('Lock'), 'true');
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/admin/admins')?.query.get('locked')).toBe('true'));
  });

  it('unlocks from the user page after a confirmation, then refreshes', async () => {
    let isLocked = true;
    const calls = mockApi({
      [`GET /api/v1/admin/clients/${ID}`]: () => json(isLocked ? detail(locked()) : detail()),
      [`POST /api/v1/admin/users/${ID}/unlock`]: () => {
        isLocked = false;
        return json(item());
      },
    });
    renderApp(`/admin/clients/${ID}`, admin);
    const block = (await screen.findByRole('heading', { name: 'Account locked' })).closest('div') as HTMLElement;
    expect(within(block).getByText('Too many wrong codes in a row')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Unlock' }));
    const dialog = await screen.findByRole('dialog');
    expect(calls.some((c) => c.method === 'POST')).toBe(false); // nothing sent before confirming
    await userEvent.click(within(dialog).getByRole('button', { name: 'Unlock' }));
    expect(await screen.findByText('The account was unlocked')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Account locked' })).not.toBeInTheDocument());
    expect(screen.queryByRole('button', { name: 'Unlock' })).not.toBeInTheDocument();
  });

  it('shows no lock block and no Unlock button for an unlocked user', async () => {
    mockApi({ ['GET /api/v1/admin/clients/' + ID]: () => json(detail()) });
    renderApp(`/admin/clients/${ID}`, admin);
    await screen.findByRole('heading', { name: 'Lina Client' });
    expect(screen.queryByRole('heading', { name: 'Account locked' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Unlock' })).not.toBeInTheDocument();
  });

  it('shows the error inside the dialog when unlock fails (403) and stays locked', async () => {
    mockApi({
      'GET /api/v1/admin/clients': () => json(page([locked()])),
      [`POST /api/v1/admin/users/${ID}/unlock`]: () => problem(403, 'forbidden'),
    });
    renderApp('/admin/clients', admin);
    await userEvent.click(await screen.findByRole('button', { name: 'Unlock' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Unlock' }));
    expect(await within(dialog).findByText('You do not have access to this')).toBeInTheDocument();
    expect(screen.getByText(/Locked until/)).toBeInTheDocument();
  });

  it('shows the 404 error too', async () => {
    mockApi({
      'GET /api/v1/admin/clients': () => json(page([locked()])),
      [`POST /api/v1/admin/users/${ID}/unlock`]: () => problem(404, 'not_found'),
    });
    renderApp('/admin/clients', admin);
    await userEvent.click(await screen.findByRole('button', { name: 'Unlock' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Unlock' }));
    expect(await within(dialog).findByText('Not found')).toBeInTheDocument();
  });

  it('is translated to Arabic', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/admin/clients': () => json(page([locked()])) });
    renderApp('/admin/clients', { ...admin, language: 'ar' });
    const badge = await screen.findByText(/مقفل حتى/);
    expect(badge).toHaveAttribute('title', 'رموز خاطئة كثيرة متتالية');
    expect(screen.getByRole('button', { name: 'فتح القفل' })).toBeInTheDocument();
  });
});
