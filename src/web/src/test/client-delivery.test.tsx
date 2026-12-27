import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import type { DeliveryRound } from '../features/freelancer/deliveryApi';
import {
  canRate, canReply, commentProblem, decisionsReady, pendingHandovers, replyProblem, revisionLimitReached,
  revisionsLeft, roundToReview, splitBatch, starsProblem,
} from '../features/projects/detail/clientDeliveryRules';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const client: SessionUser = { role: 'client', name: 'Sara Ali', email: 'sara@example.com', emailVerified: true, language: 'en' };
const calls = (all: Call[], method: string, path: string) => all.filter((c) => c.method === method && c.path === path);

const DESIGN = { id: 'cat-d', code: 'D-01', nameAr: 'التصميم الداخلي', nameEn: 'Interior design', type: 'Design' };
const FITOUT = { id: 'cat-i', code: 'I-01', nameAr: 'تنفيذ متكامل', nameEn: 'Full fit-out', type: 'Implementation' };

const svc = (id: string, c: typeof DESIGN, status: string, allowedActions: string[], over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-1-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: null,
  catalogService: c, status, isHandoverOffer: false, linkedDesignServiceId: null,
  currentFreelancer: { id: 'f1', displayName: 'Sara Al-Qahtani' }, submittedAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-20T10:00:00Z', needsMyAction: true, allowedActions, note: null, revisionsUsed: 1, revisionsAllowed: 3,
  version: 'v7', reminderDue: false, rated: false, ...over,
});
const item = (id: string, over: Record<string, unknown> = {}) => ({
  id, kind: 'FILE', fileId: `f-${id}`, fileName: `${id}.pdf`, url: null, title: `${id}.pdf`, note: null, sortOrder: 0, ...over,
});
const round = (no: number, status: string, deliverables: unknown[], over: Record<string, unknown> = {}) =>
  ({
    id: `r${no}`, roundNo: no, status, freelancerId: 'fr1', note: null, deliveredAt: '2026-12-18T10:00:00Z', reviewedAt: null,
    revisionComment: null, revisionNo: null, deliverables, ...over,
  }) as DeliveryRound;
const project = (services: unknown[]) => ({
  id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', propertyTypeId: 'pt1', cityId: 'c1', cityNameAr: 'الرياض',
  cityNameEn: 'Riyadh', spaces: [], styleIds: [], services, references: [], canEdit: false, submittedAt: '2026-11-20T10:00:00Z',
  createdAt: '2026-11-19T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', version: 'v1',
});
const lookups = {
  'GET /api/v1/lookups/property-types': () => json([{ id: 'pt1', code: 'VILLA', nameAr: 'فيلا', nameEn: 'Villa', displayOrder: 1 }]),
  'GET /api/v1/lookups/cities': () => json([]),
  'GET /api/v1/lookups/space-types': () => json([]),
  'GET /api/v1/lookups/styles': () => json([]),
  'GET /api/v1/catalog/services': () => json([]),
};

function serviceApi(s: ReturnType<typeof svc>, rounds: DeliveryRound[], questions: unknown[] = [], extra: Parameters<typeof mockApi>[0] = {}) {
  return mockApi({
    [`GET /api/v1/services/${s.id}`]: () => json(s),
    [`GET /api/v1/services/${s.id}/history`]: () => json([]),
    [`GET /api/v1/services/${s.id}/deliveries`]: () => json(rounds),
    [`GET /api/v1/services/${s.id}/info-requests`]: () => json(questions),
    'GET /api/v1/projects/p1': () => json(project([s])),
    ...extra,
  });
}
const page = (id: string) => `/client/projects/p1/services/${id}`;

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('client delivery rules', () => {
  it('reads the actions and the revisions left', () => {
    const s = svc('s1', DESIGN, 'AWAITING_CLIENT', ['reply']) as never;
    expect(canReply(s)).toBe(true);
    expect(revisionsLeft(svc('s1', DESIGN, 'DELIVERED', [], { revisionsUsed: 3 }) as never)).toBe(0);
    expect(revisionsLeft(svc('s1', DESIGN, 'DELIVERED', [], { revisionsUsed: 5 }) as never)).toBe(0);
    expect(revisionLimitReached(svc('s1', DESIGN, 'DELIVERED', ['accept-delivery'], { revisionsUsed: 3 }) as never)).toBe(true);
    expect(revisionLimitReached(svc('s1', DESIGN, 'DELIVERED', ['accept-delivery', 'request-revision']) as never)).toBe(false);
  });
  it('rates only with `rate` and not once rated', () => {
    expect(canRate(svc('s1', DESIGN, 'COMPLETED', ['rate']) as never)).toBe(true);
    expect(canRate(svc('s1', DESIGN, 'COMPLETED', ['rate'], { rated: true }) as never)).toBe(false);
    expect(canRate(svc('s1', DESIGN, 'COMPLETED', []) as never)).toBe(false);
  });
  it('validates reply, comment and stars like the server', () => {
    expect(replyProblem(' ')).toBe('required');
    expect(replyProblem('x'.repeat(5001))).toBe('length_1_5000');
    expect(replyProblem('Yes')).toBeNull();
    expect(commentProblem('x'.repeat(2001))).toBe('max_2000');
    expect(starsProblem(0)).toBe('range_1_5');
    expect(starsProblem(5)).toBeNull();
  });
  it('picks the newest delivered round and the pending hand-overs', () => {
    expect(roundToReview([round(1, 'REVISION_REQUESTED', []), round(2, 'DELIVERED', []), round(3, 'DRAFT', [])])?.roundNo).toBe(2);
    const a = svc('a', FITOUT, 'PENDING_CLIENT_APPROVAL', ['approve-handover', 'decline-handover']);
    const b = svc('b', FITOUT, 'PENDING_CLIENT_APPROVAL', []);
    expect(pendingHandovers([a, b, svc('c', DESIGN, 'IN_PROGRESS', [])] as never).map((s) => s.id)).toEqual(['a']);
  });
  it('needs a choice per card and a 10-1000 character reason on declines', () => {
    expect(decisionsReady({}, ['a'])).toBe(false);
    expect(decisionsReady({ a: { choice: 'approve', reason: '' } }, ['a'])).toBe(true);
    expect(decisionsReady({ a: { choice: 'decline', reason: 'short' } }, ['a'])).toBe(false);
    expect(decisionsReady({ a: { choice: 'decline', reason: 'Not the person I wanted' } }, ['a'])).toBe(true);
    expect(decisionsReady({}, [])).toBe(false);
  });
  it('splits the batch answer', () => {
    const r = splitBatch([
      { serviceId: 'a', approved: true, status: 'IN_PROGRESS', errorCode: null },
      { serviceId: 'b', approved: false, status: null, errorCode: 'approval_not_pending' },
    ]);
    expect(r.ok).toHaveLength(1);
    expect(r.failed[0].errorCode).toBe('approval_not_pending');
  });
});

describe('CW-09 questions', () => {
  it('shows the open question and sends the reply with version and key', async () => {
    const s = svc('s1', DESIGN, 'AWAITING_CLIENT', ['reply']);
    const q = { id: 'q1', question: 'Marble in the entrance?', askedAt: '2026-12-19T10:00:00Z', status: 'OPEN', answer: null, answeredAt: null };
    const all = serviceApi(s, [], [q], { 'POST /api/v1/services/s1/actions/reply': () => json({ ...s, status: 'IN_PROGRESS', allowedActions: [] }) });
    renderApp(page('s1'), client);
    expect((await screen.findAllByText('Marble in the entrance?')).length).toBeGreaterThan(0);
    await userEvent.click(screen.getByRole('button', { name: 'Reply' }));
    const dlg = screen.getByRole('dialog');
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send reply' }));
    expect(await within(dlg).findByText('This is required')).toBeInTheDocument();
    await userEvent.type(within(dlg).getByRole('textbox'), 'Yes please');
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send reply' }));
    await waitFor(() => expect(calls(all, 'POST', '/api/v1/services/s1/actions/reply')).toHaveLength(1));
    const sent = calls(all, 'POST', '/api/v1/services/s1/actions/reply')[0];
    expect(sent.body).toMatchObject({ text: 'Yes please', version: 'v7' });
  });

  it('shows no reply action when allowedActions has none', async () => {
    serviceApi(svc('s1', DESIGN, 'IN_PROGRESS', []), []);
    renderApp(page('s1'), client);
    await screen.findByRole('heading', { name: 'Interior design' });
    expect(screen.queryByRole('button', { name: 'Reply' })).not.toBeInTheDocument();
  });
});

describe('CW-10 review a delivery', () => {
  const delivered = (over: Record<string, unknown> = {}) => svc('s1', DESIGN, 'DELIVERED', ['accept-delivery', 'request-revision'], over);
  const rounds = [round(1, 'DELIVERED', [item('plan'), item('tour', { kind: 'LINK', fileId: null, fileName: null, url: 'https://tour.example.com', title: '3D tour' })], { note: 'Final colors' })];

  it('UAT-05: a round waiting for review is not followed by "Nothing delivered yet"', async () => {
    serviceApi(delivered(), rounds, []);
    renderApp(page('s1'), client);
    expect(await screen.findByText('Final colors')).toBeInTheDocument();
    expect(screen.queryByText('Nothing delivered yet.')).not.toBeInTheDocument();
  });

  it('shows files, links, note and the revisions left; accept sends the action after a confirmation', async () => {
    const s = delivered();
    const all = serviceApi(s, rounds, [], { 'POST /api/v1/services/s1/actions/accept-delivery': () => json({ ...s, status: 'COMPLETED', allowedActions: ['rate'] }) });
    renderApp(page('s1'), client);
    expect(await screen.findByText('Final colors')).toBeInTheDocument();
    expect(screen.getByText('plan.pdf')).toBeInTheDocument();
    expect(screen.getByText('3D tour')).toBeInTheDocument();
    expect(screen.getByTestId('revisions-left')).toHaveTextContent('Revisions used: 1 of 3 · 2 left');
    await userEvent.click(screen.getByRole('button', { name: 'Accept the final design' }));
    expect(screen.getByText(/You can't undo this/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Accept design' }));
    await waitFor(() => expect(calls(all, 'POST', '/api/v1/services/s1/actions/accept-delivery')).toHaveLength(1));
    expect(calls(all, 'POST', '/api/v1/services/s1/actions/accept-delivery')[0].body).toMatchObject({ version: 'v7' });
  });

  it('request changes needs a comment of 10-1000 characters', async () => {
    const s = delivered();
    const all = serviceApi(s, rounds, [], { 'POST /api/v1/services/s1/actions/request-revision': () => json({ ...s, status: 'REVISION', allowedActions: [] }) });
    renderApp(page('s1'), client);
    await userEvent.click(await screen.findByRole('button', { name: 'Request changes' }));
    const dlg = screen.getByRole('dialog');
    await userEvent.type(within(dlg).getByRole('textbox'), 'short');
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send request' }));
    expect(await within(dlg).findByText('Write between 10 and 1,000 characters')).toBeInTheDocument();
    expect(calls(all, 'POST', '/api/v1/services/s1/actions/request-revision')).toHaveLength(0);
    await userEvent.type(within(dlg).getByRole('textbox'), ' - change the sofa color');
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send request' }));
    await waitFor(() => expect(calls(all, 'POST', '/api/v1/services/s1/actions/request-revision')).toHaveLength(1));
    expect(calls(all, 'POST', '/api/v1/services/s1/actions/request-revision')[0].body).toMatchObject({ reason: 'short - change the sofa color', version: 'v7' });
  });

  it('with no revisions left it says so and hides the revision action', async () => {
    serviceApi(svc('s1', DESIGN, 'DELIVERED', ['accept-delivery'], { revisionsUsed: 3 }), rounds);
    renderApp(page('s1'), client);
    expect(await screen.findByText(/You've used all 3 revision rounds/)).toBeInTheDocument();
    expect(screen.getByTestId('revisions-left')).toHaveTextContent('none left');
    expect(screen.queryByRole('button', { name: 'Request changes' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Accept the final design' })).toBeInTheDocument();
  });

  it('shows no review block when allowedActions is empty', async () => {
    serviceApi(svc('s1', DESIGN, 'DELIVERED', []), rounds);
    renderApp(page('s1'), client);
    await screen.findByRole('heading', { name: 'Interior design' });
    expect(screen.queryByRole('button', { name: 'Accept the final design' })).not.toBeInTheDocument();
  });

  it('409 revision_limit_reached shows its message in the dialog flow and reloads', async () => {
    const s = delivered();
    serviceApi(s, rounds, [], { 'POST /api/v1/services/s1/actions/request-revision': () => problem(409, 'revision_limit_reached') });
    renderApp(page('s1'), client);
    await userEvent.click(await screen.findByRole('button', { name: 'Request changes' }));
    await userEvent.type(within(screen.getByRole('dialog')).getByRole('textbox'), 'Please change the floor color');
    await userEvent.click(screen.getByRole('button', { name: 'Send request' }));
    expect(await screen.findByText(/All revision rounds were used/)).toBeInTheDocument();
  });
});

describe('CW-12 rating', () => {
  it('rates once: stars required, a final warning first, then POST', async () => {
    const s = svc('s1', DESIGN, 'COMPLETED', ['rate']);
    const all = serviceApi(s, [], [], { 'POST /api/v1/services/s1/rating': () => json({ serviceId: 's1', stars: 4, createdAt: '2026-12-22T10:00:00Z' }, 201) });
    renderApp(page('s1'), client);
    await userEvent.click(await screen.findByRole('button', { name: 'Rate' }));
    const dlg = screen.getByRole('dialog');
    expect(within(dlg).getByRole('button', { name: 'Submit rating' })).toBeDisabled();
    await userEvent.click(within(dlg).getByRole('radio', { name: '4 of 5 stars' }));
    await userEvent.type(within(dlg).getByRole('textbox'), 'Great work');
    await userEvent.click(within(dlg).getByRole('button', { name: 'Submit rating' }));
    expect(within(dlg).getByText(/A rating is final/)).toBeInTheDocument();
    expect(calls(all, 'POST', '/api/v1/services/s1/rating')).toHaveLength(0);
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send final rating' }));
    await waitFor(() => expect(calls(all, 'POST', '/api/v1/services/s1/rating')).toHaveLength(1));
    expect(calls(all, 'POST', '/api/v1/services/s1/rating')[0].body).toEqual({ stars: 4, comment: 'Great work' });
  });

  it('shows "rated" and no form when rated is true', async () => {
    serviceApi(svc('s1', DESIGN, 'COMPLETED', [], { rated: true }), []);
    renderApp(page('s1'), client);
    expect(await screen.findByText(/You rated this service/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Rate' })).not.toBeInTheDocument();
  });

  it('409 already_rated shows its message', async () => {
    serviceApi(svc('s1', DESIGN, 'COMPLETED', ['rate']), [], [], { 'POST /api/v1/services/s1/rating': () => problem(409, 'already_rated') });
    renderApp(page('s1'), client);
    await userEvent.click(await screen.findByRole('button', { name: 'Rate' }));
    const dlg = screen.getByRole('dialog');
    await userEvent.click(within(dlg).getByRole('radio', { name: '5 of 5 stars' }));
    await userEvent.click(within(dlg).getByRole('button', { name: 'Submit rating' }));
    await userEvent.click(within(dlg).getByRole('button', { name: 'Send final rating' }));
    expect(await screen.findByText(/rated already/)).toBeInTheDocument();
  });
});

describe('CW-11 hand-over approval', () => {
  const design = svc('d1', DESIGN, 'COMPLETED', []);
  const a = svc('a', FITOUT, 'PENDING_CLIENT_APPROVAL', ['approve-handover', 'decline-handover'], { linkedDesignServiceId: 'd1', isHandoverOffer: true });
  const b = svc('b', { ...FITOUT, id: 'cat-i6', code: 'I-06', nameEn: 'Kitchen fit-out' }, 'PENDING_CLIENT_APPROVAL', ['approve-handover', 'decline-handover'], { linkedDesignServiceId: 'd1', isHandoverOffer: true });
  const mk = (extra: Parameters<typeof mockApi>[0]) => mockApi({
    'GET /api/v1/projects/p1': () => json(project([design, a, b])),
    'GET /api/v1/services/d1/deliveries': () => json([round(1, 'ACCEPTED', [item('final')])]),
    ...lookups,
    ...extra,
  });

  it('lists the cards without a rating; submit waits for every decision, then approves in batch and declines singly', async () => {
    const all = mk({
      'POST /api/v1/client/handovers/approve': () => json({ items: [{ serviceId: 'a', approved: true, status: 'IN_PROGRESS', errorCode: null }], approved: 1, failed: 0 }),
      'POST /api/v1/services/b/actions/decline-handover': () => json({ ...b, status: 'SUBMITTED' }),
    });
    renderApp('/client/projects/p1/handover', client);
    expect(await screen.findByTestId('handover-a')).toBeInTheDocument();
    expect(screen.queryByText(/★|rating/i)).not.toBeInTheDocument();
    expect(screen.getAllByText(/Sara Al-Qahtani/).length).toBe(2);
    const submit = screen.getByRole('button', { name: /Send decisions/ });
    expect(submit).toBeDisabled();
    await userEvent.click(within(screen.getByTestId('handover-a')).getByRole('radio', { name: 'Approve' }));
    await userEvent.click(within(screen.getByTestId('handover-b')).getByRole('radio', { name: 'Decline' }));
    expect(submit).toBeDisabled();
    await userEvent.type(within(screen.getByTestId('handover-b')).getByRole('textbox'), 'I prefer another contractor');
    expect(submit).toBeEnabled();
    await userEvent.click(submit);
    expect(await screen.findByText('Approved. The work will start.')).toBeInTheDocument();
    expect(screen.getByText('Declined. Returned to the platform team.')).toBeInTheDocument();
    expect(calls(all, 'POST', '/api/v1/client/handovers/approve')[0].body).toEqual({ serviceIds: ['a'] });
    expect(calls(all, 'POST', '/api/v1/services/b/actions/decline-handover')[0].body).toMatchObject({ reason: 'I prefer another contractor', version: 'v7' });
  });

  it('lists a partial failure per service and keeps the other result', async () => {
    mk({
      'POST /api/v1/client/handovers/approve': () => json({
        items: [
          { serviceId: 'a', approved: true, status: 'IN_PROGRESS', errorCode: null },
          { serviceId: 'b', approved: false, status: null, errorCode: 'approval_not_pending' },
        ], approved: 1, failed: 1,
      }),
    });
    renderApp('/client/projects/p1/handover', client);
    await userEvent.click(await within(await screen.findByTestId('handover-a')).findByRole('radio', { name: 'Approve' }));
    await userEvent.click(within(screen.getByTestId('handover-b')).getByRole('radio', { name: 'Approve' }));
    await userEvent.click(screen.getByRole('button', { name: /Send decisions/ }));
    expect(await screen.findByText('Approved. The work will start.')).toBeInTheDocument();
    expect(screen.getByText(/no longer waiting for approval/)).toBeInTheDocument();
    expect(screen.getByText(/1 decision\(s\) couldn't be saved/)).toBeInTheDocument();
  });

  it('shows the empty state when nothing is waiting', async () => {
    mockApi({ 'GET /api/v1/projects/p1': () => json(project([design])), ...lookups });
    renderApp('/client/projects/p1/handover', client);
    expect(await screen.findByText('No implementers are waiting for your approval.')).toBeInTheDocument();
  });

  it('the project page shows the banner with a link', async () => {
    mockApi({ 'GET /api/v1/projects/p1': () => json(project([design, a])), 'GET /api/v1/projects/p1/history': () => json([]), ...lookups });
    renderApp('/client/projects/p1', client);
    expect(await screen.findByText(/1 implementer\(s\) are waiting for your approval/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Review' })).toHaveAttribute('href', '/client/projects/p1/handover');
  });

  it('renders in Arabic', async () => {
    await setLanguage('ar');
    mk({});
    renderApp('/client/projects/p1/handover', client);
    expect(await screen.findByText('وافق على منفّذي مشروعك')).toBeInTheDocument();
    expect(screen.getAllByRole('radio', { name: 'موافقة' }).length).toBe(2);
  });
});
