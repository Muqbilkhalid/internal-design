import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { canGrantRevisions, countProblem, hideReasonProblem, isUuid } from '../features/admin/ratingsApi';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const admin: SessionUser = { role: 'admin', name: 'Root Admin', email: 'root@example.com', language: 'en' };
const calls = (all: Call[], method: string, path: string) => all.filter((c) => c.method === method && c.path === path);
const FID = '11111111-2222-3333-4444-555555555555';

const DESIGN = { id: 'cat-d', code: 'D-01', nameAr: 'التصميم الداخلي', nameEn: 'Interior design', type: 'Design' };
const svc = (status: string, over: Record<string, unknown> = {}) => ({
  id: 's1', reference: 'PRJ-1-s1', projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: 'c1',
  catalogService: DESIGN, status, isHandoverOffer: false, linkedDesignServiceId: null,
  currentFreelancer: { id: 'f1', displayName: 'Nora Salem' }, submittedAt: '2026-12-01T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z',
  needsMyAction: false, allowedActions: [], note: null, revisionsUsed: 3, revisionsAllowed: 3, version: 'v1', reminderDue: false, ...over,
});
const project = { id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', services: [svc('REVISION')] };
const rating = (id: string, over: Record<string, unknown> = {}) => ({
  id, serviceId: 's1', serviceReference: 'PRJ-1-s1', freelancerId: FID, freelancerName: 'Nora Salem', clientId: 'cccccccc-0000-0000-0000-000000000000',
  stars: 4, comment: 'Lovely work', commentHidden: false, commentHiddenReason: null, createdAt: '2026-12-21T10:00:00Z', ...over,
});
const page = <T,>(items: T[], total = items.length) => ({ items, page: 1, pageSize: 20, total });

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('admin B3 rules', () => {
  it('allows 1 to 5 rounds only', () => {
    expect(countProblem(1)).toBeNull();
    expect(countProblem(5)).toBeNull();
    expect(countProblem(0)).toBe('range_1_5');
    expect(countProblem(6)).toBe('range_1_5');
    expect(countProblem(1.5)).toBe('range_1_5');
  });
  it('checks the hide reason (10 to 500) and the freelancer id', () => {
    expect(hideReasonProblem('')).toBe('required');
    expect(hideReasonProblem('too short')).toBe('length');
    expect(hideReasonProblem('x'.repeat(501))).toBe('length');
    expect(hideReasonProblem('Contains personal data')).toBeNull();
    expect(isUuid(FID)).toBe(true);
    expect(isUuid('nope')).toBe(false);
  });
  it('offers extra rounds only once work has started and is not final', () => {
    expect(canGrantRevisions({ status: 'REVISION', allowedActions: [] })).toBe(true);
    expect(canGrantRevisions({ status: 'DELIVERED', allowedActions: [] })).toBe(true);
    expect(canGrantRevisions({ status: 'SUBMITTED', allowedActions: [] })).toBe(false);
    expect(canGrantRevisions({ status: 'COMPLETED', allowedActions: [] })).toBe(false);
  });
});

describe('admin service page: extra revision rounds', () => {
  const handlers = (status = 'REVISION', extra: Record<string, (c: Call) => Response> = {}) => ({
    'GET /api/v1/services/s1': () => json(svc(status)),
    'GET /api/v1/services/s1/history': () => json([]),
    'GET /api/v1/projects/p1': () => json(project),
    ...extra,
  });

  it('grants rounds with a reason and sends count, reason, version and a key', async () => {
    const user = userEvent.setup();
    const log = mockApi(handlers('REVISION', { 'POST /api/v1/admin/services/s1/revisions': () => json(svc('REVISION', { revisionsAllowed: 5 })) }));
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Grant extra revisions' }));
    const dlg = await screen.findByRole('dialog');
    expect(within(dlg).getByText('Now: 3 of 3 rounds used')).toBeInTheDocument();
    await user.clear(within(dlg).getByLabelText('Number of rounds (1 to 5)'));
    await user.type(within(dlg).getByLabelText('Number of rounds (1 to 5)'), '2');
    await user.type(within(dlg).getByLabelText('Reason'), 'The client needs more time with the freelancer');
    await user.click(within(dlg).getByRole('button', { name: 'Grant rounds' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/admin/services/s1/revisions')).toHaveLength(1));
    const c = calls(log, 'POST', '/api/v1/admin/services/s1/revisions')[0];
    expect(c.body).toEqual({ count: 2, reason: 'The client needs more time with the freelancer', version: 'v1' });
    expect(c.idempotency).toBeTruthy();
    expect(await screen.findByText('Extra rounds granted.')).toBeInTheDocument();
  });

  it('refuses a short reason and a count of 6 before calling the API', async () => {
    const user = userEvent.setup();
    const log = mockApi(handlers());
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Grant extra revisions' }));
    const dlg = await screen.findByRole('dialog');
    await user.clear(within(dlg).getByLabelText('Number of rounds (1 to 5)'));
    await user.type(within(dlg).getByLabelText('Number of rounds (1 to 5)'), '6');
    await user.type(within(dlg).getByLabelText('Reason'), 'short');
    await user.click(within(dlg).getByRole('button', { name: 'Grant rounds' }));
    expect(await within(dlg).findByText('Enter a whole number from 1 to 5')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/admin/services/s1/revisions')).toHaveLength(0);
  });

  it('shows a 409 service_not_started message and reloads', async () => {
    const user = userEvent.setup();
    const log = mockApi(handlers('IN_PROGRESS', { 'POST /api/v1/admin/services/s1/revisions': () => problem(409, 'service_not_started') }));
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Grant extra revisions' }));
    const dlg = await screen.findByRole('dialog');
    await user.type(within(dlg).getByLabelText('Reason'), 'Needs more rounds please');
    await user.click(within(dlg).getByRole('button', { name: 'Grant rounds' }));
    expect(await screen.findByText(/Extra revisions can be granted only after work has started/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1').length).toBeGreaterThan(1));
  });

  it('has no grant button before work starts', async () => {
    mockApi(handlers('SUBMITTED', { 'GET /api/v1/admin/services/s1/candidates': () => json([]) }));
    renderApp('/admin/services/s1', admin);
    await screen.findByText('Service history');
    expect(screen.queryByRole('button', { name: 'Grant extra revisions' })).not.toBeInTheDocument();
  });

  it('shows the freelancer average and count in the candidates list', async () => {
    mockApi({
      ...handlers('SUBMITTED', { 'GET /api/v1/admin/services/s1/candidates': () => json([
        { id: 'f1', displayName: 'Nora Salem', workRoles: ['Designer'], openWorkload: 1, pendingOffers: 0, avgRating: 4.5, ratingsCount: 8, coversCity: true, pastDeclines: 0, isCurrent: false },
      ]) }),
      'GET /api/v1/services/s1': () => json(svc('SUBMITTED', { allowedActions: ['assign'] })),
    });
    renderApp('/admin/services/s1', admin);
    expect(await screen.findByText(/4\.5/)).toBeInTheDocument();
  });
});

describe('admin ratings page', () => {
  it('lists ratings with stars, comment, service and date, and sends paging', async () => {
    const log = mockApi({ 'GET /api/v1/admin/ratings': () => json(page([rating('r1'), rating('r2', { stars: 2, comment: null })])) });
    renderApp('/admin/ratings', admin);
    expect(await screen.findByText('Lovely work')).toBeInTheDocument();
    expect(screen.getByRole('img', { name: '4 of 5' })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: '2 of 5' })).toBeInTheDocument();
    expect(screen.getByText('No comment')).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'PRJ-1-s1' })[0]).toHaveAttribute('href', '/admin/services/s1');
    expect(calls(log, 'GET', '/api/v1/admin/ratings')[0].query.get('pageSize')).toBe('20');
    expect(screen.getAllByRole('button', { name: 'Hide comment' })).toHaveLength(1);
  });

  it('shows a hidden comment as hidden with its reason and no hide button', async () => {
    mockApi({ 'GET /api/v1/admin/ratings': () => json(page([rating('r1', { commentHidden: true, commentHiddenReason: 'Personal data in text' })])) });
    renderApp('/admin/ratings', admin);
    expect(await screen.findByText('Comment hidden')).toBeInTheDocument();
    expect(screen.getByText('Reason: Personal data in text')).toBeInTheDocument();
    expect(screen.queryByText('Lovely work')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Hide comment' })).not.toBeInTheDocument();
  });

  it('hides a comment: reason required (10-500), then the list reloads', async () => {
    const user = userEvent.setup();
    let hidden = false;
    const log = mockApi({
      'GET /api/v1/admin/ratings': () => json(page([rating('r1', hidden ? { commentHidden: true, commentHiddenReason: 'Rude words in the comment' } : {})])),
      'POST /api/v1/admin/ratings/r1/hide-comment': () => {
        hidden = true;
        return json(rating('r1', { commentHidden: true }));
      },
    });
    renderApp('/admin/ratings', admin);
    await user.click(await screen.findByRole('button', { name: 'Hide comment' }));
    const dlg = await screen.findByRole('dialog');
    await user.type(within(dlg).getByLabelText('Reason'), 'short');
    await user.click(within(dlg).getByRole('button', { name: 'Hide comment' }));
    expect(await within(dlg).findByText('Enter 10 to 500 characters')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/admin/ratings/r1/hide-comment')).toHaveLength(0);
    await user.clear(within(dlg).getByLabelText('Reason'));
    await user.type(within(dlg).getByLabelText('Reason'), 'Rude words in the comment');
    await user.click(within(dlg).getByRole('button', { name: 'Hide comment' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/admin/ratings/r1/hide-comment')[0]?.body).toEqual({ reason: 'Rude words in the comment' }));
    expect(await screen.findByText('Comment hidden')).toBeInTheDocument();
  });

  it('explains a 409 already_hidden in the page and reloads', async () => {
    const user = userEvent.setup();
    mockApi({
      'GET /api/v1/admin/ratings': () => json(page([rating('r1')])),
      'POST /api/v1/admin/ratings/r1/hide-comment': () => problem(409, 'already_hidden'),
    });
    renderApp('/admin/ratings', admin);
    await user.click(await screen.findByRole('button', { name: 'Hide comment' }));
    const dlg = await screen.findByRole('dialog');
    await user.type(within(dlg).getByLabelText('Reason'), 'Contains a phone number');
    await user.click(within(dlg).getByRole('button', { name: 'Hide comment' }));
    expect(await screen.findByText(/The comment is hidden already/)).toBeInTheDocument();
  });

  it('filters by freelancer id and refuses an invalid one', async () => {
    const user = userEvent.setup();
    const log = mockApi({ 'GET /api/v1/admin/ratings': () => json(page([rating('r1')])) });
    renderApp('/admin/ratings', admin);
    await screen.findByText('Lovely work');
    await user.type(screen.getByLabelText('Freelancer (ID)'), 'abc');
    await user.click(screen.getByRole('button', { name: 'Apply' }));
    expect(await screen.findByText('Enter a valid freelancer ID')).toBeInTheDocument();
    await user.clear(screen.getByLabelText('Freelancer (ID)'));
    await user.type(screen.getByLabelText('Freelancer (ID)'), FID);
    await user.click(screen.getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/admin/ratings').at(-1)?.query.get('freelancerId')).toBe(FID));
  });

  it('shows the empty state and renders in Arabic', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/admin/ratings': () => json(page([])) });
    renderApp('/admin/ratings', { ...admin, language: 'ar' });
    expect(await screen.findByText('لا توجد تقييمات بعد.')).toBeInTheDocument();
  });
});
