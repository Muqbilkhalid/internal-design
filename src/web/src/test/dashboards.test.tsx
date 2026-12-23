import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, renderApp } from './helpers';

const user = (role: SessionUser['role']): SessionUser => ({ role, id: 'u1', name: 'Me', email: 'me@example.com', language: 'en' });
const DESIGN = { id: 'cs1', code: 'D-01', nameAr: 'تصميم مفاهيمي', nameEn: 'Concept design', type: 'Design', designRequirement: 'None' };
const svc = (id: string, status: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-1-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Family villa', cityId: 'c1',
  catalogService: DESIGN, status, isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null,
  submittedAt: '2026-12-01T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', needsMyAction: false, allowedActions: [], note: null,
  revisionsUsed: 0, revisionsAllowed: 3, version: 'v1', reminderDue: false, ...over,
});
const page = <T,>(items: T[], total = items.length) => ({ items, page: 1, pageSize: 20, total });
const project = (id: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-${id}`, title: `Villa ${id}`, status: 'ACTIVE', cityNameAr: 'الرياض', cityNameEn: 'Riyadh', serviceCount: 2,
  submittedAt: '2026-12-01T10:00:00Z', createdAt: '2026-12-01T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z',
  unreadMessages: 0, lastMessageAt: null, lastMessagePreview: null, ...over,
});
const choices = {
  'GET /api/v1/catalog/services': () => json([{ ...DESIGN, descriptionAr: null, descriptionEn: null, displayOrder: 1 }]),
  'GET /api/v1/lookups/cities': () => json([{ id: 'c1', code: 'riyadh', nameAr: 'الرياض', nameEn: 'Riyadh', displayOrder: 1 }]),
  'GET /api/v1/lookups/property-types': () => json([]),
  'GET /api/v1/lookups/space-types': () => json([]),
  'GET /api/v1/lookups/styles': () => json([]),
};

const adminDash = {
  tiles: { submittedWaiting: 4, offersOlderThan48h: 2, revisionLimitCases: 1, clientsInactiveOver3Days: 3, onHold: 5, pendingHandoverApprovals: 0 },
  servicesByStatus: { SUBMITTED: 4, IN_PROGRESS: 9 },
  oldestSubmitted: [svc('s1', 'SUBMITTED')], offersOlderThan48h: [], revisionLimitCases: [svc('s2', 'REVISION')],
  workload: [{ freelancerId: 'f1', displayName: 'Nora Salem', workRoles: ['Designer'], active: 3, pendingOffers: 1, averageRating: 4.5, ratingsCount: 8 }],
  unreadMessages: 6,
};

beforeEach(async () => {
  tokenStore.clear();
  await setLanguage('en');
});

describe('admin dashboard', () => {
  it('shows the tiles as links to the filtered queue, services by status and the workload with ratings', async () => {
    mockApi({ 'GET /api/v1/admin/dashboard': () => json(adminDash) });
    renderApp('/admin', user('admin'));
    const waiting = (await screen.findByText('Waiting for assignment')).closest('a')!;
    expect(waiting.getAttribute('href')).toBe('/admin/queue?status=SUBMITTED');
    expect(within(waiting).getByText('4')).toBeTruthy();
    expect(screen.getAllByText('Offers waiting over 48 h')[0].closest('a')!.getAttribute('href')).toBe('/admin/queue?status=PENDING_ACCEPTANCE&reminderDue=true');
    expect(screen.getAllByText('Revision limit reached')[0].closest('a')!.getAttribute('href')).toBe('/admin/queue?revisionLimit=true');
    expect(screen.getByText('On hold').closest('a')!.getAttribute('href')).toBe('/admin/queue?status=ON_HOLD');
    const byStatus = screen.getByTestId('by-status');
    expect(within(byStatus).getAllByRole('link').map((a) => a.getAttribute('href'))).toEqual(['/admin/queue?status=SUBMITTED', '/admin/queue?status=IN_PROGRESS']);
    expect(screen.getByRole('link', { name: 'Nora Salem' }).getAttribute('href')).toBe('/admin/freelancers/f1');
    expect(screen.getByText('4.5 (8)')).toBeTruthy();
  });

  it('shows an error with retry when the dashboard fails', async () => {
    mockApi({ 'GET /api/v1/admin/dashboard': () => new Response(null, { status: 500 }) });
    renderApp('/admin', user('admin'));
    expect(await screen.findByRole('button', { name: /retry|try again/i })).toBeTruthy();
  });
});

describe('freelancer dashboard', () => {
  it('shows offers, active, waiting and completed counters and never a rating', async () => {
    mockApi({
      'GET /api/v1/dashboard/freelancer': () =>
        json({
          pendingOffers: [svc('s1', 'PENDING_ACCEPTANCE')], needsMyAction: [svc('s2', 'IN_PROGRESS')], waitingOnClient: [],
          counts: { pendingOffers: 1, active: 4, awaitingClient: 2, completed: 7, completedThisMonth: 1 }, unreadMessages: 2,
        }),
    });
    renderApp('/freelancer', user('freelancer'));
    expect((await screen.findAllByText('Offers to answer'))[0].closest('a')!.getAttribute('href')).toBe('/freelancer/offers');
    expect(screen.getByText('Active work').closest('a')!.getAttribute('href')).toBe('/freelancer/work?tab=active');
    expect(screen.getByText('Completed').closest('a')!.getAttribute('href')).toBe('/freelancer/work?tab=completed');
    expect(screen.getAllByRole('link', { name: /Concept design/ }).map((a) => a.getAttribute('href'))).toEqual(['/freelancer/offers/s1', '/freelancer/work/s2']);
    expect(document.body.textContent).not.toMatch(/rating|stars/i);
  });
});

describe('client dashboard', () => {
  it('shows the counters, projects by status, actions, drafts and what to rate', async () => {
    mockApi({
      'GET /api/v1/dashboard/client': () =>
        json({
          needsMyAction: [svc('s1', 'DELIVERED')], toRate: [svc('s2', 'COMPLETED')],
          drafts: [{ projectId: 'd1', title: 'Draft villa', updatedAt: '2026-12-20T10:00:00Z', completedSteps: 2 }],
          counts: { activeProjects: 3, servicesInProgress: 2, completedServices: 5 },
          projectsByStatus: { DRAFT: 1, ACTIVE: 3, COMPLETED: 0, CANCELLED: 0 }, servicesAwaitingClient: 1, unreadMessages: 0,
        }),
    });
    renderApp('/client', user('client'));
    expect((await screen.findByText('Active projects')).closest('a')!.getAttribute('href')).toBe('/client/projects?status=ACTIVE');
    expect(screen.getByText('Waiting for my answer').closest('a')!.getAttribute('href')).toBe(
      '/client/projects?serviceStatus=AWAITING_CLIENT,DELIVERED,PENDING_CLIENT_APPROVAL',
    );
    expect(within(screen.getByTestId('projects-by-status')).getAllByRole('link')).toHaveLength(4);
    expect(screen.getByRole('link', { name: /Draft villa/ }).getAttribute('href')).toBe('/client/projects/d1/wizard/1');
    expect(screen.getAllByRole('link', { name: /Concept design/ }).map((a) => a.getAttribute('href'))).toEqual([
      '/client/projects/p1/services/s1',
      '/client/projects/p1/services/s2',
    ]);
  });
});

describe('lists', () => {
  it('client project list sends the URL filters to the API and shows the unread badge and last message', async () => {
    const calls = mockApi({
      ...choices,
      'GET /api/v1/projects': () => json(page([project('1', { unreadMessages: 3, lastMessagePreview: 'Are the drawings ready?' })])),
    });
    renderApp('/client/projects?status=ACTIVE&type=DESIGN&city=c1&from=2026-12-01&to=2026-12-20&unread=true&serviceStatus=DELIVERED,COMPLETED', user('client'));
    expect(await screen.findByText('Are the drawings ready?')).toBeTruthy();
    expect(screen.getByTestId('row-unread').textContent).toBe('3');
    const q = calls.find((c) => c.path === '/api/v1/projects')!.query;
    expect(q.get('Status')).toBe('ACTIVE');
    expect(q.get('Type')).toBe('DESIGN');
    expect(q.get('CityId')).toBe('c1');
    expect(q.get('UpdatedFrom')).toBe('2026-12-01T00:00:00Z');
    expect(q.get('UpdatedTo')).toBe('2026-12-20T23:59:59Z');
    expect(q.get('HasUnread')).toBe('true');
    expect(q.get('Sort')).toBe('-lastMessageAt');
    expect(q.getAll('ServiceStatus')).toEqual(['DELIVERED', 'COMPLETED']);
  });

  it('changing a filter writes it to the URL and reloads the list', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/projects': () => json(page([project('1')])) });
    const router = renderApp('/client/projects', user('client'));
    await screen.findByText('Villa 1');
    await userEvent.selectOptions(screen.getByLabelText('Type'), 'IMPLEMENTATION');
    await waitFor(() => expect(router.state.location.search).toBe('?type=IMPLEMENTATION'));
    await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/projects').pop()!.query.get('Type')).toBe('IMPLEMENTATION'));
    await userEvent.click(screen.getByRole('tab', { name: 'Completed' }));
    await waitFor(() => expect(router.state.location.search).toBe('?type=IMPLEMENTATION&status=COMPLETED'));
  });

  it('freelancer projects: Current and Past tabs use the past filter', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/projects': () => json(page([project('9', { status: 'COMPLETED', unreadMessages: 1 })])) });
    const router = renderApp('/freelancer/projects', user('freelancer'));
    await screen.findByText('Villa 9');
    expect(calls.find((c) => c.path === '/api/v1/projects')!.query.get('Past')).toBe('false');
    await userEvent.click(screen.getByRole('tab', { name: 'Past' }));
    await waitFor(() => expect(router.state.location.search).toBe('?tab=past'));
    await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/projects').pop()!.query.get('Past')).toBe('true'));
    expect(screen.getByTestId('row-unread').textContent).toBe('1');
  });

  it('freelancer My work: the Past tab asks for past services without a status', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/services': () => json(page([svc('s1', 'COMPLETED')])) });
    renderApp('/freelancer/work?tab=past', user('freelancer'));
    await screen.findByText('Family villa');
    const q = calls.find((c) => c.path === '/api/v1/services')!.query;
    expect(q.get('Past')).toBe('true');
    expect(q.getAll('Status')).toEqual([]);
    expect(screen.getByRole('tab', { name: 'Past', selected: true })).toBeTruthy();
  });

  it('freelancer My work: a dashboard card narrows the active tab to one status', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/services': () => json(page([svc('s1', 'AWAITING_CLIENT')])) });
    renderApp('/freelancer/work?tab=active&status=AWAITING_CLIENT', user('freelancer'));
    await screen.findByText('Family villa');
    expect(calls.find((c) => c.path === '/api/v1/services')!.query.getAll('Status')).toEqual(['AWAITING_CLIENT']);
  });

  it('admin queue: URL filters (freelancer, revision limit, type, dates) reach the API; the status of a dashboard card is kept', async () => {
    const calls = mockApi({
      ...choices,
      'GET /api/v1/admin/freelancers': () => json(page([{ id: 'f1', fullName: 'Nora Salem', status: 'ACTIVE', workRoles: ['Designer'] }])),
      'GET /api/v1/admin/queue': () => json(page([svc('s1', 'IN_PROGRESS')])),
    });
    renderApp('/admin/queue?status=IN_PROGRESS&revisionLimit=true&freelancer=f1&type=DESIGN&from=2026-12-01', user('admin'));
    await screen.findByText('PRJ-1-s1');
    const q = calls.find((c) => c.path === '/api/v1/admin/queue')!.query;
    expect(q.getAll('Status')).toEqual(['IN_PROGRESS']);
    expect(q.get('RevisionLimit')).toBe('true');
    expect(q.get('FreelancerId')).toBe('f1');
    expect(q.get('CatalogServiceType')).toBe('Design');
    expect(q.get('UpdatedFrom')).toBe('2026-12-01T00:00:00Z');
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('IN_PROGRESS');
    expect(await screen.findByRole('option', { name: 'Nora Salem' })).toBeTruthy();
  });
});

describe('admin global search', () => {
  const result = {
    query: 'villa',
    projects: [{ id: 'p1', reference: 'PRJ-1', title: 'Family villa', status: 'ACTIVE' }],
    services: [{ id: 's1', reference: 'PRJ-1-s1', projectId: 'p1', projectReference: 'PRJ-1', status: 'IN_PROGRESS' }],
    clients: [{ id: 'c1', fullName: 'Sara Ali', status: 'ACTIVE' }],
    freelancers: [{ id: 'f1', fullName: 'Nora Salem', status: 'ACTIVE' }],
  };

  it('the header box opens the results page, which lists every group with its link', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/dashboard': () => json(adminDash), 'GET /api/v1/admin/search': () => json(result) });
    const router = renderApp('/admin', user('admin'));
    await screen.findByText('Waiting for assignment');
    await userEvent.type(screen.getByRole('searchbox'), ' villa {Enter}');
    await waitFor(() => expect(router.state.location.pathname).toBe('/admin/search'));
    expect(router.state.location.search).toBe('?q=villa');
    expect(await screen.findByText('Sara Ali')).toBeTruthy();
    const q = calls.find((c) => c.path === '/api/v1/admin/search')!.query;
    expect(q.get('q')).toBe('villa');
    expect(screen.getByRole('link', { name: /Family villa/ }).getAttribute('href')).toBe('/admin/queue?q=PRJ-1');
    expect(screen.getByRole('link', { name: /PRJ-1-s1/ }).getAttribute('href')).toBe('/admin/services/s1');
    expect(screen.getByRole('link', { name: /Sara Ali/ }).getAttribute('href')).toBe('/admin/clients/c1');
    expect(screen.getByRole('link', { name: /Nora Salem/ }).getAttribute('href')).toBe('/admin/freelancers/f1');
  });

  it('a one-character query is not sent to the API', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/search': () => json(result) });
    renderApp('/admin/search?q=a', user('admin'));
    expect(await screen.findByText('Type at least 2 characters.')).toBeTruthy();
    expect(calls.filter((c) => c.path === '/api/v1/admin/search')).toHaveLength(0);
  });

  it('says so when nothing is found', async () => {
    mockApi({ 'GET /api/v1/admin/search': () => json({ query: 'zzz', projects: [], services: [], clients: [], freelancers: [] }) });
    renderApp('/admin/search?q=zzz', user('admin'));
    expect(await screen.findByText(/No results for "zzz"/)).toBeTruthy();
  });

  it('works in Arabic (RTL texts)', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/admin/search': () => json(result) });
    renderApp('/admin/search?q=villa', user('admin'));
    expect(await screen.findByText('المشاريع')).toBeTruthy();
    expect(screen.getAllByText('العملاء').length).toBeGreaterThan(0);
  });
});
