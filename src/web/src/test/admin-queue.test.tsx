import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const admin: SessionUser = { role: 'admin', name: 'Root Admin', email: 'root@example.com', language: 'en' };
const hoursAgo = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();
const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, total: items.length });
const calls = (all: Call[], method: string, path: string) => all.filter((c) => c.method === method && c.path === path);

const DESIGN = { id: 'cat-d', code: 'D-01', nameAr: 'التصميم الداخلي', nameEn: 'Interior design', type: 'Design' };
const FITOUT = { id: 'cat-i', code: 'I-01', nameAr: 'تنفيذ متكامل', nameEn: 'Full fit-out', type: 'Implementation' };

const svc = (id: string, c: typeof DESIGN, status: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-1-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: 'c1',
  catalogService: c, status, isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null,
  submittedAt: hoursAgo(100), updatedAt: hoursAgo(1), needsMyAction: false, allowedActions: [], note: null, revisionsUsed: 0,
  revisionsAllowed: 3, version: 'v1', reminderDue: false, ...over,
});
const event = (id: string, to: string) => ({
  id, kind: 'STATUS', occurredAt: '2026-12-20T10:00:00Z', serviceId: 's1', serviceReference: 'PRJ-1-s1', transitionCode: 'T-01',
  eventType: null, fromStatus: null, toStatus: to, actorType: 'USER', actorRole: 'Client', actorName: 'Sara Ali', reason: null,
  freelancerId: null, freelancerName: null, assignmentType: null, triggerEvent: null,
});
const project = (services: unknown[]) => ({ id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', services });
const cand = (id: string, name: string, over: Record<string, unknown> = {}) => ({
  id, displayName: name, workRoles: ['Designer'], openWorkload: 2, pendingOffers: 1, avgRating: 4.5, ratingsCount: 8,
  coversCity: true, pastDeclines: 0, isCurrent: false, ...over,
});
const CANDS = [cand('f1', 'Nora Salem'), cand('f2', 'Omar Fahd', { workRoles: ['Designer', 'Implementer'], avgRating: null, ratingsCount: 0, coversCity: false })];

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('admin queue', () => {
  it('lists the services and flags only offers older than 48 hours', async () => {
    const log = mockApi({
      'GET /api/v1/admin/queue': () =>
        json(page([
          svc('s1', DESIGN, 'SUBMITTED'),
          svc('s2', FITOUT, 'PENDING_ACCEPTANCE', { offerSentAt: hoursAgo(60), currentFreelancer: { id: 'f1', displayName: 'Nora Salem' } }),
          svc('s3', FITOUT, 'PENDING_ACCEPTANCE', { offerSentAt: hoursAgo(5.5) }),
          svc('s4', DESIGN, 'ON_HOLD'),
        ])),
    });
    renderApp('/admin/queue', admin);
    expect(await screen.findByRole('heading', { name: 'Service queue' })).toBeInTheDocument();
    const rows = await screen.findAllByRole('row');
    expect(rows).toHaveLength(5);
    expect(within(rows[2]).getByText('Reminder due')).toBeInTheDocument();
    expect(within(rows[2]).getByText('Nora Salem')).toBeInTheDocument();
    expect(within(rows[2]).getByText('2 d')).toBeInTheDocument();
    expect(within(rows[3]).queryByText('Reminder due')).not.toBeInTheDocument();
    expect(within(rows[3]).getByText('5 h')).toBeInTheDocument();
    expect(within(rows[1]).queryByText('Reminder due')).not.toBeInTheDocument();
    expect(within(rows[1]).getAllByRole('link', { name: 'Open' })[0]).toHaveAttribute('href', '/admin/services/s1');
    expect(calls(log, 'GET', '/api/v1/admin/queue')[0].query.get('PageSize')).toBe('20');
  });

  it('also trusts the API flag reminderDue', async () => {
    mockApi({ 'GET /api/v1/admin/queue': () => json(page([svc('s2', FITOUT, 'PENDING_ACCEPTANCE', { offerSentAt: hoursAgo(3), reminderDue: true })])) });
    renderApp('/admin/queue', admin);
    expect(await screen.findByText('Reminder due')).toBeInTheDocument();
  });

  it('UAT-01: an unknown ?status= is ignored (all statuses, no raw key)', async () => {
    const log = mockApi({ 'GET /api/v1/admin/queue': () => json(page([svc('s1', DESIGN, 'SUBMITTED')])) });
    renderApp('/admin/queue?status=zzz', admin);
    await screen.findByText('PRJ-1-s1');
    expect(screen.queryByText('status.service.zzz')).not.toBeInTheDocument();
    expect(calls(log, 'GET', '/api/v1/admin/queue').at(-1)?.query.get('Status')).toBeNull();
  });

  it('sends the status, reminder and search filters', async () => {
    const user = userEvent.setup();
    const log = mockApi({ 'GET /api/v1/admin/queue': () => json(page([svc('s1', DESIGN, 'SUBMITTED')])) });
    renderApp('/admin/queue', admin);
    await screen.findByText('PRJ-1-s1');
    await user.selectOptions(screen.getByLabelText('Status'), 'ON_HOLD');
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/admin/queue').at(-1)?.query.get('Status')).toBe('ON_HOLD'));
    await user.click(screen.getByLabelText('Offers waiting over 48 hours'));
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/admin/queue').at(-1)?.query.get('ReminderDue')).toBe('true'));
    await user.type(screen.getByLabelText('Search'), 'villa');
    await user.click(screen.getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/admin/queue').at(-1)?.query.get('Q')).toBe('villa'));
  });

  it('shows the empty state and the error state with retry', async () => {
    const user = userEvent.setup();
    let fail = true;
    mockApi({ 'GET /api/v1/admin/queue': () => (fail ? problem(500, 'server_error') : json(page([]))) });
    renderApp('/admin/queue', admin);
    expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument();
    fail = false;
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('Nothing is waiting. The queue is clear.')).toBeInTheDocument();
  });

  it('is in the admin navigation and renders in Arabic', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/admin/queue': () => json(page([svc('s1', DESIGN, 'SUBMITTED')])) });
    renderApp('/admin/queue', { ...admin, language: 'ar' });
    expect(await screen.findByText('التصميم الداخلي')).toBeInTheDocument();
    expect(screen.getAllByText('قائمة الخدمات').length).toBeGreaterThan(1);
  });
});

interface Setup {
  service: ReturnType<typeof svc>;
  all?: unknown[];
  extra?: Parameters<typeof mockApi>[0];
}
function serviceApi({ service, all, extra = {} }: Setup) {
  return mockApi({
    [`GET /api/v1/services/${service.id}`]: () => json(service),
    [`GET /api/v1/services/${service.id}/history`]: () => json([event('e1', service.status)]),
    'GET /api/v1/projects/p1': () => json(project(all ?? [service])),
    [`GET /api/v1/admin/services/${service.id}/candidates`]: () => json(CANDS),
    ...extra,
  });
}
const dialog = () => screen.getByRole('dialog');
const ok = (service: unknown) => () => json(service);

describe('admin service detail and candidates', () => {
  it('shows the data, the offered freelancer, the candidates and only the allowed actions', async () => {
    const s = svc('s1', DESIGN, 'PENDING_ACCEPTANCE', {
      allowedActions: ['reassign', 'cancel'], currentFreelancer: { id: 'f1', displayName: 'Nora Salem' }, offerSentAt: hoursAgo(70), note: 'Please be quick',
    });
    serviceApi({ service: s });
    renderApp('/admin/services/s1', admin);
    expect(await screen.findByRole('heading', { name: 'Interior design' })).toBeInTheDocument();
    expect(screen.getByText('Offered to Nora Salem')).toBeInTheDocument();
    expect(screen.getByText('Reminder due')).toBeInTheDocument();
    expect(screen.getByText('Please be quick')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Timeline' })).toBeInTheDocument();
    const table = screen.getByRole('table');
    expect(within(table).getByText('Omar Fahd')).toBeInTheDocument();
    expect(within(table).getByText('Designer · Implementer')).toBeInTheDocument();
    expect(within(table).getByText('4.5 (8)')).toBeInTheDocument();
    expect(within(table).getByText('No ratings')).toBeInTheDocument();
    expect(within(table).getByText('Outside their cities')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reassign' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel service' })).toBeInTheDocument();
    for (const n of ['Assign', 'Put on hold', 'Resume', 'Unlink from design']) expect(screen.queryByRole('button', { name: n })).not.toBeInTheDocument();
  });

  it('does not load candidates when neither assign nor reassign is allowed', async () => {
    const s = svc('s1', DESIGN, 'ON_HOLD', { allowedActions: ['resume', 'cancel'] });
    const log = serviceApi({ service: s });
    renderApp('/admin/services/s1', admin);
    await screen.findByRole('button', { name: 'Resume' });
    expect(calls(log, 'GET', '/api/v1/admin/services/s1/candidates')).toHaveLength(0);
    expect(screen.queryByText('Candidate freelancers')).not.toBeInTheDocument();
  });

  it('shows an empty candidates message', async () => {
    const s = svc('s1', DESIGN, 'SUBMITTED', { allowedActions: ['assign', 'cancel'] });
    serviceApi({ service: s, extra: { 'GET /api/v1/admin/services/s1/candidates': () => json([]) } });
    renderApp('/admin/services/s1', admin);
    expect(await screen.findByText(/No freelancer can take this service/)).toBeInTheDocument();
  });
});

describe('admin actions', () => {
  it('assign: the freelancer is required, the reason is optional, one Idempotency-Key is sent', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'SUBMITTED', { allowedActions: ['assign', 'cancel'] });
    const log = serviceApi({ service: s, extra: { 'POST /api/v1/services/s1/actions/assign': ok(svc('s1', DESIGN, 'PENDING_ACCEPTANCE')) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Assign' }));
    await user.click(within(dialog()).getByRole('button', { name: 'Send offer' }));
    expect(within(dialog()).getByText('Choose a freelancer.')).toBeInTheDocument();
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/assign')).toHaveLength(0);
    await user.selectOptions(within(dialog()).getByLabelText('Freelancer'), 'f1');
    await user.click(within(dialog()).getByRole('button', { name: 'Send offer' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/assign')).toHaveLength(1));
    const post = calls(log, 'POST', '/api/v1/services/s1/actions/assign')[0];
    expect(post.body).toEqual({ version: 'v1', freelancerId: 'f1' });
    expect(post.idempotency).toMatch(/^[0-9a-f-]{36}$/);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls(log, 'GET', '/api/v1/services/s1').length).toBeGreaterThan(1);
  });

  it('reassign: needs a 10-1000 character reason and does not offer the current freelancer', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: ['reassign', 'hold', 'cancel'] });
    const log = serviceApi({
      service: s,
      extra: {
        'GET /api/v1/admin/services/s1/candidates': () => json([cand('f1', 'Nora Salem', { isCurrent: true }), cand('f2', 'Omar Fahd')]),
        'POST /api/v1/services/s1/actions/reassign': ok(svc('s1', DESIGN, 'PENDING_ACCEPTANCE')),
      },
    });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Reassign' }));
    const select = within(dialog()).getByLabelText('Freelancer');
    expect(within(select).queryByRole('option', { name: 'Nora Salem' })).not.toBeInTheDocument();
    await user.selectOptions(select, 'f2');
    await user.click(within(dialog()).getByRole('button', { name: 'Reassign' }));
    expect(await within(dialog()).findByText(/required/i)).toBeInTheDocument();
    await user.type(within(dialog()).getByLabelText(/Reason/), 'short');
    await user.click(within(dialog()).getByRole('button', { name: 'Reassign' }));
    expect((await within(dialog()).findAllByText('Write between 10 and 1,000 characters')).length).toBeGreaterThan(0);
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/reassign')).toHaveLength(0);
    await user.type(within(dialog()).getByLabelText(/Reason/), ' - not responding to the client');
    await user.click(within(dialog()).getByRole('button', { name: 'Reassign' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/reassign')).toHaveLength(1));
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/reassign')[0].body).toEqual({
      version: 'v1', freelancerId: 'f2', reason: 'short - not responding to the client',
    });
  });

  it('hold requires a reason; resume and unlink send what the API needs', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: ['hold', 'cancel'] });
    const log = serviceApi({ service: s, extra: { 'POST /api/v1/services/s1/actions/hold': ok(svc('s1', DESIGN, 'ON_HOLD')) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Put on hold' }));
    await user.click(within(dialog()).getByRole('button', { name: 'Put on hold' }));
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/hold')).toHaveLength(0);
    await user.type(within(dialog()).getByLabelText(/Reason/), 'Client asked to pause the work');
    await user.click(within(dialog()).getByRole('button', { name: 'Put on hold' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/hold')[0]?.body).toEqual({ version: 'v1', reason: 'Client asked to pause the work' }));
  });

  it('resume works without a reason', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'ON_HOLD', { allowedActions: ['resume', 'cancel'] });
    const log = serviceApi({ service: s, extra: { 'POST /api/v1/services/s1/actions/resume': ok(svc('s1', DESIGN, 'IN_PROGRESS')) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Resume' }));
    await user.click(within(dialog()).getByRole('button', { name: 'Resume' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/resume')[0]?.body).toEqual({ version: 'v1' }));
  });

  it('unlink-design needs a reason', async () => {
    const user = userEvent.setup();
    const s = svc('s2', FITOUT, 'WAITING_FOR_DESIGN', { allowedActions: ['unlink-design', 'cancel'], linkedDesignServiceId: 's1' });
    const design = svc('s1', DESIGN, 'IN_PROGRESS');
    const log = serviceApi({ service: s, all: [design, s], extra: { 'POST /api/v1/services/s2/actions/unlink-design': ok(svc('s2', FITOUT, 'SUBMITTED')) } });
    renderApp('/admin/services/s2', admin);
    await screen.findByText(/Follows design: Interior design/);
    await user.click(screen.getByRole('button', { name: 'Unlink from design' }));
    await user.click(within(dialog()).getByRole('button', { name: 'Unlink' }));
    expect(calls(log, 'POST', '/api/v1/services/s2/actions/unlink-design')).toHaveLength(0);
    await user.type(within(dialog()).getByLabelText(/Reason/), 'The client will bring their own design');
    await user.click(within(dialog()).getByRole('button', { name: 'Unlink' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s2/actions/unlink-design')).toHaveLength(1));
  });

  it('cancel of a design with waiting implementations asks for linkedAction (default cancel, unlink possible)', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: ['hold', 'cancel'] });
    const waiting = svc('s2', FITOUT, 'WAITING_FOR_DESIGN', { linkedDesignServiceId: 's1' });
    const log = serviceApi({ service: s, all: [s, waiting], extra: { 'POST /api/v1/services/s1/actions/cancel': ok(svc('s1', DESIGN, 'CANCELLED')) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
    const d = dialog();
    expect(within(d).getByText('These services wait for this design:')).toBeInTheDocument();
    expect(within(d).getByText('Full fit-out')).toBeInTheDocument();
    expect(within(d).getByRole('radio', { name: 'Cancel them too' })).toBeChecked();
    await user.click(within(d).getByRole('radio', { name: 'Unlink them and send them to the queue' }));
    await user.type(within(d).getByLabelText(/Reason/), 'The design was cancelled by the client');
    await user.click(within(d).getByRole('button', { name: 'Cancel service' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/cancel')).toHaveLength(1));
    expect(calls(log, 'POST', '/api/v1/services/s1/actions/cancel')[0].body).toEqual({
      version: 'v1', reason: 'The design was cancelled by the client', linkedAction: 'unlink',
    });
  });

  it('cancel without waiting implementations sends no linkedAction and shows no choice', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'SUBMITTED', { allowedActions: ['assign', 'cancel'] });
    const log = serviceApi({ service: s, extra: { 'POST /api/v1/services/s1/actions/cancel': ok(svc('s1', DESIGN, 'CANCELLED')) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
    expect(within(dialog()).queryByRole('radio')).not.toBeInTheDocument();
    await user.type(within(dialog()).getByLabelText(/Reason/), 'Duplicate of another request');
    await user.click(within(dialog()).getByRole('button', { name: 'Cancel service' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/cancel')[0]?.body).toEqual({ version: 'v1', reason: 'Duplicate of another request' }));
  });
});

describe('admin action errors', () => {
  async function openHold(extra: Parameters<typeof mockApi>[0]) {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: ['hold', 'cancel'] });
    const log = serviceApi({ service: s, extra });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Put on hold' }));
    await user.type(within(dialog()).getByLabelText(/Reason/), 'Waiting for the client to answer');
    await user.click(within(dialog()).getByRole('button', { name: 'Put on hold' }));
    return log;
  }

  it('409 status_changed: closes the dialog, shows a message and reloads the page', async () => {
    const log = await openHold({ 'POST /api/v1/services/s1/actions/hold': () => problem(409, 'status_changed') });
    expect(await screen.findByText(/changed by someone else/)).toBeInTheDocument();
    expect(screen.getByText(/The page was refreshed/)).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1').length).toBeGreaterThan(1));
  });

  it('409 transition_not_allowed: shows the API message and reloads', async () => {
    const log = await openHold({ 'POST /api/v1/services/s1/actions/hold': () => problem(409, 'service_not_holdable') });
    expect(await screen.findByText(/The page was refreshed/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1').length).toBeGreaterThan(1));
  });

  it('403: shows the message and reloads', async () => {
    const log = await openHold({ 'POST /api/v1/services/s1/actions/hold': () => problem(403, 'forbidden') });
    expect(await screen.findByText(/The page was refreshed/)).toBeInTheDocument();
    await waitFor(() => expect(calls(log, 'GET', '/api/v1/services/s1').length).toBeGreaterThan(1));
  });

  it('400 on the reason: shown inline, the dialog stays open and the next attempt uses a new key', async () => {
    const user = userEvent.setup();
    let n = 0;
    const log = await openHold({
      'POST /api/v1/services/s1/actions/hold': () => (n++ === 0 ? problem(400, 'validation_failed', { reason: ['length_10_1000'] }) : json(svc('s1', DESIGN, 'ON_HOLD'))),
    });
    await waitFor(() => expect(within(dialog()).getByLabelText(/Reason/)).toHaveAttribute('aria-invalid', 'true'));
    await user.click(within(dialog()).getByRole('button', { name: 'Put on hold' }));
    await waitFor(() => expect(calls(log, 'POST', '/api/v1/services/s1/actions/hold')).toHaveLength(2));
    const [a, b] = calls(log, 'POST', '/api/v1/services/s1/actions/hold');
    expect(a.idempotency).not.toEqual(b.idempotency);
  });

  it('422 freelancer_not_eligible: shown in the dialog, which stays open', async () => {
    const user = userEvent.setup();
    const s = svc('s1', DESIGN, 'SUBMITTED', { allowedActions: ['assign', 'cancel'] });
    serviceApi({ service: s, extra: { 'POST /api/v1/services/s1/actions/assign': () => problem(422, 'freelancer_not_eligible', { freelancerId: ['role_mismatch'] }) } });
    renderApp('/admin/services/s1', admin);
    await user.click(await screen.findByRole('button', { name: 'Assign' }));
    await user.selectOptions(within(dialog()).getByLabelText('Freelancer'), 'f2');
    await user.click(within(dialog()).getByRole('button', { name: 'Send offer' }));
    expect(await within(dialog()).findByText('This freelancer cannot take this service')).toBeInTheDocument();
  });

  it('shows the Arabic dialog text', async () => {
    await setLanguage('ar');
    const user = userEvent.setup();
    serviceApi({ service: svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: ['hold'] }) });
    renderApp('/admin/services/s1', { ...admin, language: 'ar' });
    await user.click(await screen.findByRole('button', { name: 'تعليق' }));
    expect(within(dialog()).getByText('تعليق هذه الخدمة')).toBeInTheDocument();
  });
});
