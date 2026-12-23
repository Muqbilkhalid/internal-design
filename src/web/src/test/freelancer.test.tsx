import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const freelancer: SessionUser = { role: 'freelancer', name: 'Nora Salem', email: 'nora@example.com', language: 'en' };
const hoursAgo = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();
const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, total: items.length });
const calls = (all: Call[], method: string, path: string) => all.filter((c) => c.method === method && c.path === path);

const DESIGN = { id: 'cat-d', code: 'D-01', nameAr: 'التصميم الداخلي', nameEn: 'Interior design', type: 'Design' };
const FITOUT = { id: 'cat-i', code: 'I-01', nameAr: 'تنفيذ متكامل', nameEn: 'Full fit-out', type: 'Implementation' };

const svc = (id: string, c: typeof DESIGN, status: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-1-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: 'c1',
  catalogService: c, status, isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null,
  submittedAt: hoursAgo(100), updatedAt: hoursAgo(1), needsMyAction: false, allowedActions: [], note: null, revisionsUsed: 1,
  revisionsAllowed: 3, version: 'v1', reminderDue: false, ...over,
});
const OFFER = (id = 's1', over: Record<string, unknown> = {}) =>
  svc(id, DESIGN, 'PENDING_ACCEPTANCE', { allowedActions: ['accept', 'decline'], offerSentAt: hoursAgo(3), ...over });
const project = (services: unknown[], over: Record<string, unknown> = {}) => ({
  id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', propertyTypeId: 'pt1', cityId: 'c1', cityNameAr: 'الرياض',
  cityNameEn: 'Riyadh', district: 'Al Rawdah', addressText: null, locationLat: null, locationLng: null, totalAreaM2: 160, floors: 1,
  requirements: 'Modern majlis', styleNotes: null, productNotes: null, budgetFromSar: 50000, budgetToSar: 80000,
  expectedCompletionDate: null, spaces: [], styleIds: ['st1'], services, references: [], canEdit: false,
  submittedAt: '2026-11-20T10:00:00Z', createdAt: '2026-11-19T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', version: 'v1', ...over,
});
const event = (id: string, to: string) => ({
  id, kind: 'STATUS', occurredAt: '2026-12-20T10:00:00Z', serviceId: 's1', serviceReference: 'PRJ-1-s1', transitionCode: 'T-04',
  eventType: null, fromStatus: 'PENDING_ACCEPTANCE', toStatus: to, actorType: 'USER', actorRole: 'Freelancer', actorName: 'Nora Salem',
  reason: null, freelancerId: null, freelancerName: null, assignmentType: null, triggerEvent: null,
});
const lookups = {
  'GET /api/v1/lookups/property-types': () => json([{ id: 'pt1', code: 'VILLA', nameAr: 'فيلا', nameEn: 'Villa', displayOrder: 1 }]),
  'GET /api/v1/lookups/cities': () => json([{ id: 'c1', code: 'RUH', nameAr: 'الرياض', nameEn: 'Riyadh', displayOrder: 1 }]),
  'GET /api/v1/lookups/space-types': () => json([]),
  'GET /api/v1/lookups/styles': () => json([{ id: 'st1', code: 'MOD', nameAr: 'عصري', nameEn: 'Modern', displayOrder: 1 }]),
  'GET /api/v1/catalog/services': () => json([DESIGN, FITOUT]),
};
/** Handlers for one offer page: the service, its project and the lookups. */
const offerPage = (s: ReturnType<typeof OFFER>, p = project([s])) => ({
  ...lookups,
  [`GET /api/v1/services/${s.id}`]: () => json(s),
  'GET /api/v1/projects/p1': () => json(p),
});

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('freelancer offers list', () => {
  it('lists offers with project, city, service, offered date, age and the 48 h hint', async () => {
    const log = mockApi({
      ...lookups,
      'GET /api/v1/freelancer/offers': () =>
        json(page([OFFER('s1', { offerSentAt: hoursAgo(60) }), OFFER('s2', { offerSentAt: hoursAgo(5.5), isHandoverOffer: true })])),
    });
    renderApp('/freelancer/offers', freelancer);
    expect(await screen.findByRole('heading', { name: 'Offers' })).toBeInTheDocument();
    const rows = await screen.findAllByRole('row');
    expect(rows).toHaveLength(3);
    expect(within(rows[1]).getByText('Family villa')).toBeInTheDocument();
    expect(await within(rows[1]).findByText('Riyadh')).toBeInTheDocument();
    expect(within(rows[1]).getByText('2 d')).toBeInTheDocument();
    expect(within(rows[1]).getByText('Waiting over 48 hours')).toBeInTheDocument();
    expect(within(rows[2]).getByText('5 h')).toBeInTheDocument();
    expect(within(rows[2]).queryByText('Waiting over 48 hours')).not.toBeInTheDocument();
    expect(within(rows[2]).getByText('Hand-over')).toBeInTheDocument();
    expect(within(rows[1]).getByRole('link', { name: 'View' })).toHaveAttribute('href', '/freelancer/offers/s1');
    expect(calls(log, 'GET', '/api/v1/freelancer/offers')).toHaveLength(1);
  });

  it('shows the empty state', async () => {
    mockApi({ ...lookups, 'GET /api/v1/freelancer/offers': () => json(page([])) });
    renderApp('/freelancer/offers', freelancer);
    expect(await screen.findByText(/No offers right now/)).toBeInTheDocument();
  });

  it('shows the error state with a retry that loads again', async () => {
    let fail = true;
    mockApi({ ...lookups, 'GET /api/v1/freelancer/offers': () => (fail ? problem(500, 'server_error') : json(page([OFFER()]))) });
    renderApp('/freelancer/offers', freelancer);
    const retry = await screen.findByRole('button', { name: 'Try again' });
    fail = false;
    await userEvent.click(retry);
    expect(await screen.findByText('Family villa')).toBeInTheDocument();
  });
});

describe('offer detail and accept', () => {
  it('shows the brief, hides the address and downloads a reference through the signed link', async () => {
    const open = vi.fn();
    vi.stubGlobal('open', open);
    const s = OFFER('s1', { note: 'Please keep the old floor' });
    const refs = [
      { id: 'r1', purpose: 'PROJECT_REFERENCE', serviceId: null, kind: 'FILE', fileId: 'f1', fileName: 'majlis.jpg', url: null, title: null, note: null },
    ];
    const log = mockApi({ ...offerPage(s, project([s], { references: refs })), 'GET /api/v1/files/f1/url': () => json({ url: 'https://files.test/signed?sig=abc', expiresAt: hoursAgo(-1) }) });
    renderApp('/freelancer/offers/s1', freelancer);
    expect(await screen.findByRole('heading', { name: 'Interior design' })).toBeInTheDocument();
    expect(screen.getByText('Modern majlis')).toBeInTheDocument();
    expect(screen.getByText('Shown after you accept')).toBeInTheDocument();
    expect(screen.getByText('Please keep the old floor')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Download' }));
    await waitFor(() => expect(open).toHaveBeenCalledWith('https://files.test/signed?sig=abc', '_blank', 'noopener'));
    expect(calls(log, 'GET', '/api/v1/files/f1/url')).toHaveLength(1);
  });

  it('accepts after a confirmation, sends version and one Idempotency-Key, then opens the work page', async () => {
    const s = OFFER();
    const log = mockApi({
      ...offerPage(s),
      'POST /api/v1/services/s1/actions/accept': () => json(svc('s1', DESIGN, 'IN_PROGRESS')),
      'GET /api/v1/services/s1/history': () => json([event('e1', 'IN_PROGRESS')]),
      'GET /api/v1/services/s1/deliveries': () => json([]),
      'GET /api/v1/services/s1/info-requests': () => json([]),
    });
    renderApp('/freelancer/offers/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Accept offer' }));
    const dialog = await screen.findByRole('dialog');
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/accept')).toHaveLength(0);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Accept' }));
    const post = await waitFor(() => {
      const c = calls(log, 'POST', '/api/v1/services/s1/actions/accept');
      expect(c).toHaveLength(1);
      return c[0];
    });
    expect(post.body).toEqual({ version: 'v1' });
    expect(post.idempotency).toMatch(/[0-9a-f-]{36}/);
    expect(await screen.findByText('Offer accepted. You can start working.')).toBeInTheDocument();
    expect(await screen.findByText('Timeline')).toBeInTheDocument();
  });

  it('accepts a hand-over offer (B3): the first acceptance leaves it waiting for the client, no special 409 branch', async () => {
    const s = OFFER('s1', { isHandoverOffer: true });
    let accepted = false;
    const log = mockApi({
      ...offerPage(s),
      'GET /api/v1/services/s1': () => json(accepted ? { ...s, status: 'PENDING_CLIENT_APPROVAL', allowedActions: [] } : s),
      'POST /api/v1/services/s1/actions/accept': () => {
        accepted = true;
        return json({ ...s, status: 'PENDING_CLIENT_APPROVAL', allowedActions: [] });
      },
    });
    renderApp('/freelancer/offers/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Accept offer' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Accept the implementation?')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Accept' }));
    expect(await screen.findByText('Accepted. Waiting for the client\'s approval.')).toBeInTheDocument();
    expect(await screen.findByText('Waiting for the client\'s approval.')).toBeInTheDocument();
    expect(screen.queryByText(/cannot be accepted yet/)).not.toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/accept')[0].body).toEqual({ version: 'v1' });
  });

  it('a 409 offer_not_pending on a hand-over offer is a normal conflict: toast and reload (Arabic too)', async () => {
    await setLanguage('ar');
    const s = OFFER('s1', { isHandoverOffer: true });
    const log = mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/accept': () => problem(409, 'offer_not_pending') });
    renderApp('/freelancer/offers/s1', { ...freelancer, language: 'ar' });
    await userEvent.click(await screen.findByRole('button', { name: 'قبول العرض' }));
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'قبول' }));
    expect(await screen.findByText(/لم يعد هذا العرض بانتظار الرد/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('on 409 status_changed shows a toast and reloads the offer', async () => {
    const s = OFFER();
    const log = mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/accept': () => problem(409, 'status_changed') });
    renderApp('/freelancer/offers/s1', freelancer);
    await userEvent.click(await screen.findByRole('button', { name: 'Accept offer' }));
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Accept' }));
    expect(await screen.findByText(/changed by someone else/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('shows "no longer available" when the offer is gone (404)', async () => {
    mockApi({ ...lookups, 'GET /api/v1/services/s9': () => problem(404, 'not_found') });
    renderApp('/freelancer/offers/s9', freelancer);
    expect(await screen.findByText('This offer is no longer available.')).toBeInTheDocument();
  });
});

describe('decline', () => {
  async function openDecline() {
    await userEvent.click(await screen.findByRole('button', { name: 'Decline' }));
    return screen.findByRole('dialog');
  }
  const reasonBox = (d: HTMLElement) => within(d).getByLabelText(/Reason for declining/);

  it('rejects 9 characters, empty and over 1000 before sending; accepts 10', async () => {
    const s = OFFER();
    const log = mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/decline': () => json(svc('s1', DESIGN, 'SUBMITTED')), 'GET /api/v1/freelancer/offers': () => json(page([])) });
    renderApp('/freelancer/offers/s1', freelancer);
    const d = await openDecline();
    const send = () => userEvent.click(within(d).getByRole('button', { name: 'Decline' }));
    await send();
    expect(await within(d).findByText('This is required')).toBeInTheDocument();
    fireEvent.change(reasonBox(d), { target: { value: '123456789' } });
    await send();
    expect(await within(d).findByText('Write between 10 and 1,000 characters')).toBeInTheDocument();
    fireEvent.change(reasonBox(d), { target: { value: 'x'.repeat(1001) } });
    await send();
    expect(within(d).getByText('Write between 10 and 1,000 characters')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/decline')).toHaveLength(0);
    fireEvent.change(reasonBox(d), { target: { value: '1234567890' } });
    await send();
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/decline')).toHaveLength(1));
    const post = calls(log, 'POST', '/api/v1/services/s1/actions/decline')[0];
    expect(post.body).toEqual({ version: 'v1', reason: '1234567890' });
    expect(post.idempotency).toBeTruthy();
  });

  it('accepts exactly 1000 characters', async () => {
    const s = OFFER();
    const log = mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/decline': () => json(svc('s1', DESIGN, 'SUBMITTED')), 'GET /api/v1/freelancer/offers': () => json(page([])) });
    renderApp('/freelancer/offers/s1', freelancer);
    const d = await openDecline();
    fireEvent.change(reasonBox(d), { target: { value: 'y'.repeat(1000) } });
    await userEvent.click(within(d).getByRole('button', { name: 'Decline' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/decline')).toHaveLength(1));
  });

  it('goes back to the list with a success toast and does not fetch the service again', async () => {
    const s = OFFER();
    const log = mockApi({
      ...offerPage(s),
      'POST /api/v1/services/s1/actions/decline': () => json(svc('s1', DESIGN, 'SUBMITTED', { allowedActions: [] })),
      'GET /api/v1/freelancer/offers': () => json(page([])),
    });
    renderApp('/freelancer/offers/s1', freelancer);
    const d = await openDecline();
    fireEvent.change(reasonBox(d), { target: { value: 'Not available in that month' } });
    await userEvent.click(within(d).getByRole('button', { name: 'Decline' }));
    expect(await screen.findByRole('heading', { name: 'Offers' })).toBeInTheDocument();
    expect(await screen.findByText('You declined the offer.')).toBeInTheDocument();
    expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(1);
    expect(calls(log, 'GET', '/api/v1/projects/p1')).toHaveLength(1);
    expect(calls(log, 'GET', '/api/v1/freelancer/offers')).toHaveLength(1);
  });

  it("shows the server's 400 on the reason inline", async () => {
    const s = OFFER();
    mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/decline': () => problem(400, 'validation_failed', { reason: ['length_10_1000'] }) });
    renderApp('/freelancer/offers/s1', freelancer);
    const d = await openDecline();
    fireEvent.change(reasonBox(d), { target: { value: 'long enough reason' } });
    await userEvent.click(within(d).getByRole('button', { name: 'Decline' }));
    expect(await within(d).findByText('Write between 10 and 1,000 characters')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('on 409 status_changed closes the dialog, toasts and reloads', async () => {
    const s = OFFER();
    const log = mockApi({ ...offerPage(s), 'POST /api/v1/services/s1/actions/decline': () => problem(409, 'status_changed') });
    renderApp('/freelancer/offers/s1', freelancer);
    const d = await openDecline();
    fireEvent.change(reasonBox(d), { target: { value: 'long enough reason' } });
    await userEvent.click(within(d).getByRole('button', { name: 'Decline' }));
    expect(await screen.findByText(/changed by someone else/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1')).toHaveLength(2));
  });
});

describe('assigned projects and work', () => {
  it('lists my work by tab and asks the API for the tab statuses', async () => {
    const log = mockApi({
      'GET /api/v1/services': (c) =>
        json(page(c.query.getAll('Status').includes('ON_HOLD') ? [svc('s2', FITOUT, 'ON_HOLD')] : [svc('s1', DESIGN, 'IN_PROGRESS'), svc('s3', FITOUT, 'REVISION')])),
    });
    renderApp('/freelancer/work', freelancer);
    expect(await screen.findByRole('heading', { name: 'My work' })).toBeInTheDocument();
    expect(await screen.findAllByRole('row')).toHaveLength(3);
    expect(calls(log, 'GET', '/api/v1/services')[0].query.getAll('Status')).toEqual(['IN_PROGRESS', 'REVISION', 'AWAITING_CLIENT', 'DELIVERED', 'PENDING_CLIENT_APPROVAL']);
    expect(screen.getAllByRole('link', { name: 'Open' })[0]).toHaveAttribute('href', '/freelancer/work/s1');
    await userEvent.click(screen.getByRole('tab', { name: 'On hold' }));
    await waitFor(() => expect(screen.getAllByRole('row')).toHaveLength(2));
    expect(screen.getByText('Full fit-out')).toBeInTheDocument();
  });

  it('shows the work detail with status note and timeline', async () => {
    const s = svc('s1', DESIGN, 'ON_HOLD', { allowedActions: [] });
    mockApi({
      'GET /api/v1/services/s1': () => json(s),
      'GET /api/v1/services/s1/history': () => json([event('e1', 'IN_PROGRESS'), event('e2', 'ON_HOLD')]),
      'GET /api/v1/projects/p1': () => json(project([s])),
      'GET /api/v1/services/s1/deliveries': () => json([]),
      'GET /api/v1/services/s1/info-requests': () => json([]),
    });
    renderApp('/freelancer/work/s1', freelancer);
    expect(await screen.findByRole('heading', { name: 'Interior design' })).toBeInTheDocument();
    expect(screen.getByText('The platform team put this service on hold.')).toBeInTheDocument();
    expect(screen.getByText('Timeline')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'View project brief' })).toHaveAttribute('href', '/freelancer/projects/p1');
    expect(screen.getAllByText(/Nora Salem/).length).toBeGreaterThan(0);
  });

  it('lists assigned projects and opens one with its services and timeline', async () => {
    const s = svc('s1', DESIGN, 'IN_PROGRESS');
    mockApi({
      ...lookups,
      'GET /api/v1/projects': () =>
        json(page([{ id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', cityId: 'c1', cityNameAr: 'الرياض', cityNameEn: 'Riyadh', serviceCount: 1, submittedAt: null, createdAt: hoursAgo(9), updatedAt: hoursAgo(2) }])),
      'GET /api/v1/projects/p1': () => json(project([s, svc('s2', FITOUT, 'PENDING_ACCEPTANCE')], { addressText: 'Street 5' })),
      'GET /api/v1/projects/p1/history': () => json([event('e1', 'IN_PROGRESS')]),
    });
    renderApp('/freelancer/projects', freelancer);
    const link = await screen.findByRole('link', { name: 'Open' });
    expect(link).toHaveAttribute('href', '/freelancer/projects/p1');
    await userEvent.click(link);
    expect(await screen.findByRole('heading', { name: 'Family villa' })).toBeInTheDocument();
    expect(screen.getByText('Street 5')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Interior design' })).toHaveAttribute('href', '/freelancer/work/s1');
    expect(screen.getByRole('link', { name: 'Full fit-out' })).toHaveAttribute('href', '/freelancer/offers/s2');
    expect(screen.getByText('Project history')).toBeInTheDocument();
  });
});
