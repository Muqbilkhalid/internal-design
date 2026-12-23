import { cleanup, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';

const client: SessionUser = { role: 'client', name: 'Sara Ali', email: 'sara@example.com', emailVerified: true, language: 'en' };

const cat = (code: string, type: 'Design' | 'Implementation', en: string, ar: string, req = 'None') => ({
  id: `cat-${code}`, code, nameAr: ar, nameEn: en, descriptionAr: null, descriptionEn: null, type, designRequirement: req, displayOrder: 1,
});
const DESIGN = cat('D-01', 'Design', 'Interior design', 'التصميم الداخلي');
const FITOUT = cat('I-01', 'Implementation', 'Full fit-out', 'تنفيذ متكامل', 'Required');
const FLOORING = cat('I-02', 'Implementation', 'Flooring', 'الأرضيات');

const svc = (id: string, c: typeof DESIGN, status: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-1-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: null,
  catalogService: { id: c.id, code: c.code, nameAr: c.nameAr, nameEn: c.nameEn, type: c.type },
  status, isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null, submittedAt: '2026-12-20T10:00:00Z',
  updatedAt: '2026-12-20T10:00:00Z', needsMyAction: false, allowedActions: [], note: null, revisionsUsed: 1, revisionsAllowed: 3,
  version: 'v1', reminderDue: false, ...over,
});
const project = (services: unknown[], over: Record<string, unknown> = {}) => ({
  id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE', propertyTypeId: 'pt1', cityId: 'c1', cityNameAr: 'الرياض',
  cityNameEn: 'Riyadh', district: null, addressText: null, locationLat: null, locationLng: null, totalAreaM2: 420, floors: 2,
  requirements: 'Modern majlis', styleNotes: null, productNotes: null, budgetFromSar: 250000, budgetToSar: 400000,
  expectedCompletionDate: null, spaces: [], styleIds: ['st1'], services, references: [], canEdit: false,
  submittedAt: '2026-11-20T10:00:00Z', createdAt: '2026-11-19T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', version: 'v1', ...over,
});
const event = (id: string, to: string, over: Record<string, unknown> = {}) => ({
  id, kind: 'STATUS', occurredAt: '2026-12-20T10:00:00Z', serviceId: 's1', serviceReference: 'PRJ-1-s1', transitionCode: 'T-01',
  eventType: null, fromStatus: null, toStatus: to, actorType: 'USER', actorRole: 'Client', actorName: 'Sara Ali', reason: null,
  freelancerId: null, freelancerName: null, assignmentType: null, triggerEvent: null, ...over,
});
const lookups = {
  'GET /api/v1/lookups/property-types': () => json([{ id: 'pt1', code: 'VILLA', nameAr: 'فيلا', nameEn: 'Villa', displayOrder: 1 }]),
  'GET /api/v1/lookups/cities': () => json([{ id: 'c1', code: 'RUH', nameAr: 'الرياض', nameEn: 'Riyadh', displayOrder: 1 }]),
  'GET /api/v1/lookups/space-types': () => json([]),
  'GET /api/v1/lookups/styles': () => json([{ id: 'st1', code: 'MOD', nameAr: 'عصري', nameEn: 'Modern', displayOrder: 1 }]),
  'GET /api/v1/catalog/services': () => json([DESIGN, FITOUT, FLOORING]),
};

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

function projectApi(services: unknown[], over: Record<string, unknown> = {}, extra: Parameters<typeof mockApi>[0] = {}) {
  return mockApi({
    'GET /api/v1/projects/p1': () => json(project(services, over)),
    'GET /api/v1/projects/p1/history': () => json([event('e1', 'SUBMITTED'), event('e2', 'PENDING_ACCEPTANCE', { fromStatus: 'SUBMITTED', actorRole: 'Admin', actorName: 'Admin One' })]),
    ...lookups,
    ...extra,
  });
}
function serviceApi(s: ReturnType<typeof svc>, all: unknown[], extra: Parameters<typeof mockApi>[0] = {}, history: unknown[] = [event('e1', 'SUBMITTED')]) {
  return mockApi({
    [`GET /api/v1/services/${s.id}`]: () => json(s),
    [`GET /api/v1/services/${s.id}/history`]: () => json(history),
    [`GET /api/v1/services/${s.id}/deliveries`]: () => json([]),
    [`GET /api/v1/services/${s.id}/info-requests`]: () => json([]),
    'GET /api/v1/projects/p1': () => json(project(all)),
    ...extra,
  });
}

describe('client project page', () => {
  it('shows the project, each service with its status, and the project timeline', async () => {
    projectApi([svc('s1', DESIGN, 'IN_PROGRESS', { currentFreelancer: { id: 'f1', displayName: 'Sara Al-Qahtani' } }), svc('s2', FITOUT, 'WAITING_FOR_DESIGN')]);
    renderApp('/client/projects/p1', client);
    expect(await screen.findByRole('heading', { name: 'Family villa' })).toBeInTheDocument();
    expect(screen.getByText('PRJ-1')).toBeInTheDocument();
    expect(screen.getByText('The project was sent, so its details are read-only.')).toBeInTheDocument();
    expect(screen.getByText('Modern majlis')).toBeInTheDocument();
    expect(screen.getByText(/250,000 – 400,000 SAR/)).toBeInTheDocument();
    const design = screen.getByRole('heading', { name: 'Interior design' }).closest('div[class*="flex-col"]')!;
    expect(within(design as HTMLElement).getByText('In progress')).toBeInTheDocument();
    expect(screen.getByText('Waiting for design')).toBeInTheDocument();
    const timeline = screen.getByRole('list', { name: 'Timeline' });
    expect(within(timeline).getByText(/by Admin One/)).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'Open' })[0]).toHaveAttribute('href', '/client/projects/p1/services/s1');
  });

  it('never shows the offered freelancer name in PENDING_ACCEPTANCE, even if the payload carried it', async () => {
    projectApi([svc('s3', FLOORING, 'PENDING_ACCEPTANCE', { currentFreelancer: { id: 'f9', displayName: 'Hidden Person' } })]);
    renderApp('/client/projects/p1', client);
    expect(await screen.findByText(/You will see their name once they accept/)).toBeInTheDocument();
    expect(screen.queryByText(/Hidden Person/)).not.toBeInTheDocument();
  });

  it('sends a draft to the wizard', async () => {
    projectApi([], { status: 'DRAFT', submittedAt: null });
    renderApp('/client/projects/p1', client);
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Family villa' })).not.toBeInTheDocument());
  });

  it('shows Arabic labels in AR', async () => {
    await setLanguage('ar');
    projectApi([svc('s1', DESIGN, 'SUBMITTED')]);
    renderApp('/client/projects/p1', { ...client, language: 'ar' });
    expect(await screen.findByRole('heading', { name: 'التصميم الداخلي' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إضافة خدمة' })).toBeInTheDocument();
  });
});

describe('add a service (FR-27)', () => {
  it('is offered only for an ACTIVE project', async () => {
    projectApi([svc('s1', DESIGN, 'COMPLETED')], { status: 'COMPLETED' });
    renderApp('/client/projects/p1', client);
    await screen.findByRole('heading', { name: 'Family villa' });
    expect(screen.queryByRole('button', { name: 'Add service' })).not.toBeInTheDocument();
  });

  it('hides services already in the project, sends an Idempotency-Key and reloads', async () => {
    const calls = projectApi([svc('s1', DESIGN, 'IN_PROGRESS')], {}, {
      'POST /api/v1/projects/p1/services': () => json(svc('s9', FLOORING, 'SUBMITTED'), 201),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1', client);
    await user.click(await screen.findByRole('button', { name: 'Add service' }));
    const dialog = await screen.findByRole('dialog');
    const select = await within(dialog).findByLabelText('Service');
    expect(within(select).queryByRole('option', { name: /Interior design/ })).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Add and send' }));
    expect(await within(dialog).findByText('Choose a service.')).toBeInTheDocument();
    await user.selectOptions(select, 'cat-I-02');
    await user.click(within(dialog).getByRole('button', { name: 'Add and send' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.body).toMatchObject({ catalogServiceId: 'cat-I-02', linkedDesignServiceId: null });
    expect(post.idempotency).toMatch(/[0-9a-f-]{36}/);
    expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/projects/p1').length).toBe(2);
  });

  it('asks for the design link when the service requires one, and sends it', async () => {
    const calls = projectApi([svc('s1', DESIGN, 'IN_PROGRESS')], {}, {
      'POST /api/v1/projects/p1/services': () => json(svc('s9', FITOUT, 'WAITING_FOR_DESIGN'), 201),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1', client);
    await user.click(await screen.findByRole('button', { name: 'Add service' }));
    const dialog = await screen.findByRole('dialog');
    await user.selectOptions(await within(dialog).findByLabelText('Service'), 'cat-I-01');
    await user.click(within(dialog).getByRole('button', { name: 'Add and send' }));
    expect(await within(dialog).findByText('Choose the design this service follows.')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
    await user.selectOptions(within(dialog).getByLabelText('Linked design'), 's1');
    await user.click(within(dialog).getByRole('button', { name: 'Add and send' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    expect(calls.find((c) => c.method === 'POST')!.body).toMatchObject({ catalogServiceId: 'cat-I-01', linkedDesignServiceId: 's1' });
  });

  it('shows a 409 answer inside the dialog', async () => {
    projectApi([svc('s1', DESIGN, 'IN_PROGRESS')], {}, {
      'POST /api/v1/projects/p1/services': () => problem(409, 'service_already_requested'),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1', client);
    await user.click(await screen.findByRole('button', { name: 'Add service' }));
    const dialog = await screen.findByRole('dialog');
    await user.selectOptions(await within(dialog).findByLabelText('Service'), 'cat-I-02');
    await user.click(within(dialog).getByRole('button', { name: 'Add and send' }));
    expect(await within(dialog).findByText('This service is already in the project')).toBeInTheDocument();
  });
});

describe('client service page', () => {
  it('shows status, revisions, the history and no name while the offer is pending', async () => {
    const s = svc('s3', FLOORING, 'PENDING_ACCEPTANCE', { currentFreelancer: { id: 'f9', displayName: 'Hidden Person' } });
    serviceApi(s, [s]);
    renderApp('/client/projects/p1/services/s3', client);
    expect(await screen.findByRole('heading', { name: 'Flooring' })).toBeInTheDocument();
    expect(screen.getByText('Pending acceptance')).toBeInTheDocument();
    expect(screen.getByText('Not assigned yet.')).toBeInTheDocument();
    expect(screen.getByText('1 of 3 used')).toBeInTheDocument();
    expect(screen.getByText(/You will see their name once they accept/)).toBeInTheDocument();
    expect(screen.queryByText(/Hidden Person/)).not.toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Timeline' })).toBeInTheDocument();
  });

  it('shows the name once the freelancer has accepted, and the linked design', async () => {
    const d = svc('s1', DESIGN, 'IN_PROGRESS');
    const s = svc('s2', FITOUT, 'IN_PROGRESS', { linkedDesignServiceId: 's1', currentFreelancer: { id: 'f1', displayName: 'Omar Z' } });
    serviceApi(s, [d, s]);
    renderApp('/client/projects/p1/services/s2', client);
    expect(await screen.findByText('Omar Z')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Linked design: Interior design/ })).toHaveAttribute('href', '/client/projects/p1/services/s1');
  });

  it('renders the history events the API returned (who, reason)', async () => {
    const s = svc('s1', DESIGN, 'CANCELLED');
    serviceApi(s, [s], {}, [event('e1', 'SUBMITTED'), event('e9', 'CANCELLED', { fromStatus: 'SUBMITTED', reason: 'Changed my plans' })]);
    renderApp('/client/projects/p1/services/s1', client);
    expect(await screen.findByText('Changed my plans')).toBeInTheDocument();
    expect(screen.getAllByText(/by Sara Ali/).length).toBe(2);
  });
});

describe('cancel a service', () => {
  it('has no cancel action once work has started (the API lists none)', async () => {
    const s = svc('s1', DESIGN, 'IN_PROGRESS', { allowedActions: [] });
    serviceApi(s, [s]);
    renderApp('/client/projects/p1/services/s1', client);
    await screen.findByRole('heading', { name: 'Interior design' });
    expect(screen.queryByRole('button', { name: 'Cancel service' })).not.toBeInTheDocument();
  });

  it('needs a reason of 10-1000 characters, then sends version, reason and a key', async () => {
    const s = svc('s2', FLOORING, 'SUBMITTED', { allowedActions: ['cancel'] });
    const calls = serviceApi(s, [s], { 'POST /api/v1/services/s2/actions/cancel': () => json({ ...s, status: 'CANCELLED', allowedActions: [] }) });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/services/s2', client);
    await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Reason for cancelling'), 'too short');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel service' }));
    expect(await within(dialog).findByText('Write between 10 and 1,000 characters')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
    await user.type(within(dialog).getByLabelText('Reason for cancelling'), ' and now long enough');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel service' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.body).toEqual({ version: 'v1', reason: 'too short and now long enough' });
    expect(post.idempotency).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('a design with a waiting implementation: warns, offers no unlink, sends linkedAction cancel', async () => {
    const d = svc('s1', DESIGN, 'SUBMITTED', { allowedActions: ['cancel'] });
    const w = svc('s2', FITOUT, 'WAITING_FOR_DESIGN', { linkedDesignServiceId: 's1' });
    const calls = serviceApi(d, [d, w], { 'POST /api/v1/services/s1/actions/cancel': () => json({ ...d, status: 'CANCELLED', allowedActions: [] }) });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/services/s1', client);
    await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(/will be cancelled too/)).toBeInTheDocument();
    expect(within(dialog).getByText('Full fit-out')).toBeInTheDocument();
    expect(within(dialog).queryByRole('radio')).not.toBeInTheDocument();
    expect(within(dialog).queryByText(/unlink/i)).not.toBeInTheDocument();
    await user.type(within(dialog).getByLabelText('Reason for cancelling'), 'We changed the plan');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel service' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    expect(calls.find((c) => c.method === 'POST')!.body).toMatchObject({ linkedAction: 'cancel', reason: 'We changed the plan' });
  });

  it('409 status_changed: shows the message and reloads', async () => {
    const s = svc('s2', FLOORING, 'SUBMITTED', { allowedActions: ['cancel'] });
    const calls = serviceApi(s, [s], { 'POST /api/v1/services/s2/actions/cancel': () => problem(409, 'status_changed') });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/services/s2', client);
    await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Reason for cancelling'), 'Reason long enough');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel service' }));
    expect(await screen.findByText(/changed by someone else/)).toBeInTheDocument();
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/services/s2').length).toBe(2));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('409 cancel_not_allowed_after_work_started and 403 give their own message', async () => {
    for (const [status, code, text] of [
      [409, 'cancel_not_allowed_after_work_started', /after work has started/],
      [403, 'forbidden', /do not have access/],
    ] as const) {
      const s = svc('s2', FLOORING, 'SUBMITTED', { allowedActions: ['cancel'] });
      serviceApi(s, [s], { 'POST /api/v1/services/s2/actions/cancel': () => problem(status, code) });
      const user = userEvent.setup();
      renderApp('/client/projects/p1/services/s2', client);
      await user.click(await screen.findByRole('button', { name: 'Cancel service' }));
      const dialog = await screen.findByRole('dialog');
      await user.type(within(dialog).getByLabelText('Reason for cancelling'), 'Reason long enough');
      await user.click(within(dialog).getByRole('button', { name: 'Cancel service' }));
      expect(await screen.findByText(text)).toBeInTheDocument();
      cleanup();
      vi.unstubAllGlobals();
    }
  });
});
