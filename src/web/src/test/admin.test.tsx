import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { empty, json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const admin: SessionUser = { role: 'admin', name: 'Root Admin', email: 'root@example.com', language: 'en' };
const page = <T,>(items: T[], total = items.length, p = 1) => ({ items, page: p, pageSize: 20, total });
const lastCall = (calls: Call[], method: string, path: string) => [...calls].reverse().find((c) => c.method === method && c.path === path);

const F1 = '22222222-2222-2222-2222-222222222221';
const freelancer = (over: Record<string, unknown> = {}) => ({
  id: F1,
  fullName: 'Nora Salem',
  email: 'nora@example.com',
  mobile: '+966501234567',
  status: 'ACTIVE',
  preferredLanguage: 'AR',
  workRoles: ['Designer'],
  serviceIds: ['s1'],
  cityIds: ['c1'],
  openWorkload: 2,
  pendingOffers: 1,
  averageRating: null,
  ratingsCount: 0,
  createdAt: '2026-12-01T10:00:00Z',
  lastSignInAt: null,
  ...over,
});
const freelancerDetail = (over: Record<string, unknown> = {}) => ({
  ...freelancer(),
  bio: 'Interior designer',
  services: [{ id: 's1', code: 'D-01', nameAr: 'تصميم', nameEn: 'Concept design' }],
  cities: [{ id: 'c1', code: 'riyadh', nameAr: 'الرياض', nameEn: 'Riyadh' }],
  invitedAt: null,
  statusReason: null,
  ...over,
});
const services = [
  { id: 's1', code: 'D-01', nameAr: 'تصميم مفاهيمي', nameEn: 'Concept design', type: 'Design', designRequirement: 'None', descriptionAr: null, descriptionEn: null, displayOrder: 1 },
  { id: 's2', code: 'I-01', nameAr: 'تنفيذ', nameEn: 'Fit-out works', type: 'Implementation', designRequirement: 'Required', descriptionAr: null, descriptionEn: null, displayOrder: 2 },
];
const cities = [{ id: 'c1', code: 'riyadh', nameAr: 'الرياض', nameEn: 'Riyadh', displayOrder: 1 }];
const choices = {
  'GET /api/v1/catalog/services': () => json(services),
  'GET /api/v1/lookups/cities': () => json(cities),
};
const userItem = (over: Record<string, unknown> = {}) => ({
  id: '33333333-3333-3333-3333-333333333331',
  fullName: 'Omar Admin',
  email: 'omar@example.com',
  mobile: null,
  status: 'ACTIVE',
  preferredLanguage: 'EN',
  createdAt: '2026-12-01T10:00:00Z',
  invitedAt: null,
  lastSignInAt: null,
  ...over,
});

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('admin shell', () => {
  it('shows the admin navigation and the dashboard cards', async () => {
    mockApi({});
    renderApp('/admin', admin);
    const nav = await screen.findByRole('navigation', { name: 'Admin sections' });
    for (const label of ['Freelancers', 'Clients', 'Admins', 'Service catalog', 'Lookups', 'Audit log']) {
      expect(within(nav).getByRole('link', { name: label })).toBeInTheDocument();
    }
    expect(screen.getByRole('heading', { name: 'Admin dashboard' })).toBeInTheDocument();
  });

  it('keeps clients out of the admin area', async () => {
    mockApi({});
    const router = renderApp('/admin/freelancers', { role: 'client' });
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    expect(screen.queryByRole('navigation', { name: 'Admin sections' })).toBeNull();
  });

  it('is in Arabic and mirrored (dir rtl) when the language is Arabic', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/admin/freelancers': () => json(page([freelancer()])) });
    renderApp('/admin/freelancers', { ...admin, language: 'ar' });
    expect(await screen.findByRole('heading', { name: 'المستقلون' })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('rtl');
    expect(await screen.findByText('مصمم')).toBeInTheDocument();
  });
});

describe('freelancers list', () => {
  it('lists freelancers and sends the status, work role and search filters, and pages', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/freelancers': () => json(page([freelancer()], 45)) });
    renderApp('/admin/freelancers', admin);
    expect(await screen.findByText('Nora Salem')).toBeInTheDocument();
    expect(screen.getByText('Page 1 of 3')).toBeInTheDocument();
    const user = userEvent.setup();
    await user.selectOptions(screen.getByLabelText('Status'), 'INVITED');
    await user.selectOptions(screen.getByLabelText('Work role'), 'Implementer');
    await user.type(screen.getByLabelText('Search'), 'nora');
    await user.click(screen.getByRole('button', { name: 'Search' }));
    await waitFor(() => {
      const q = lastCall(calls, 'GET', '/api/v1/admin/freelancers')!.query;
      expect([q.get('status'), q.get('role'), q.get('q'), q.get('page')]).toEqual(['INVITED', 'Implementer', 'nora', '1']);
    });
    await user.click(await screen.findByRole('button', { name: 'Next' }));
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/admin/freelancers')!.query.get('page')).toBe('2'));
  });

  it('shows the empty state and the error state with retry', async () => {
    let fail = true;
    mockApi({ 'GET /api/v1/admin/freelancers': () => (fail ? problem(500, 'internal_error') : json(page([]))) });
    renderApp('/admin/freelancers', admin);
    expect(await screen.findByText('The server had a problem. Try again later')).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('No freelancers match these filters')).toBeInTheDocument();
  });

  it('resends the invitation of an invited freelancer and reactivates a deactivated one', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/freelancers': () =>
        json(page([freelancer({ status: 'INVITED' }), freelancer({ id: 'f2', fullName: 'Lina Deactivated', status: 'DEACTIVATED' })])),
      [`POST /api/v1/admin/freelancers/${F1}/resend-invitation`]: () => empty(204),
      'POST /api/v1/admin/freelancers/f2/reactivate': () => json(userItem({ id: 'f2' })),
    });
    renderApp('/admin/freelancers', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Resend invitation' }));
    expect(await screen.findByText('The invitation was sent again')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Reactivate' }));
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/f2/reactivate'))).toBe(true));
  });

  it('shows the BR-22 message when a freelancer with active work is deactivated', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/freelancers': () => json(page([freelancer()])),
      [`POST /api/v1/admin/freelancers/${F1}/deactivate`]: () => problem(409, 'freelancer_has_active_assignments'),
    });
    renderApp('/admin/freelancers', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Deactivate' }));
    const dialog = screen.getByRole('dialog');
    await user.type(within(dialog).getByLabelText('Reason (optional)'), 'left the platform');
    await user.click(within(dialog).getByRole('button', { name: 'Deactivate' }));
    expect(await within(dialog).findByText(/still has services in progress/)).toBeInTheDocument();
    expect(lastCall(calls, 'POST', `/api/v1/admin/freelancers/${F1}/deactivate`)?.body).toEqual({ reason: 'left the platform' });
  });
});

describe('freelancer form', () => {
  it('validates, shows only the services of the chosen role and creates the freelancer', async () => {
    const calls = mockApi({
      ...choices,
      'POST /api/v1/admin/freelancers': () => json(freelancerDetail(), 201),
      [`GET /api/v1/admin/freelancers/${F1}`]: () => json(freelancerDetail()),
    });
    renderApp('/admin/freelancers/new', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Create and send invitation' }));
    expect(await screen.findByText('Choose at least one work role')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);

    await user.type(screen.getByLabelText('Full name'), 'Nora Salem');
    await user.type(screen.getByLabelText('Email'), 'nora@example.com');
    await user.type(screen.getByLabelText(/^Mobile/), '0501234567');
    expect(screen.queryByLabelText('Concept design')).toBeNull();
    await user.click(screen.getByLabelText('Designer'));
    expect(screen.getByLabelText('Concept design')).toBeInTheDocument();
    expect(screen.queryByLabelText('Fit-out works')).toBeNull();
    await user.click(screen.getByLabelText('Concept design'));
    await user.click(screen.getByLabelText('Riyadh'));
    await user.click(screen.getByRole('button', { name: 'Create and send invitation' }));

    expect(await screen.findByText('The freelancer was created and the invitation was sent')).toBeInTheDocument();
    expect(lastCall(calls, 'POST', '/api/v1/admin/freelancers')?.body).toEqual({
      fullName: 'Nora Salem',
      email: 'nora@example.com',
      mobile: '+966501234567',
      preferredLanguage: 'AR',
      bio: null,
      cityIds: ['c1'],
      workRoles: ['Designer'],
      serviceIds: ['s1'],
    });
  });

  it('puts the server field errors and the duplicate-email message on the form', async () => {
    mockApi({ ...choices, 'POST /api/v1/admin/freelancers': () => problem(409, 'email_already_registered') });
    renderApp('/admin/freelancers/new', admin);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Full name'), 'Nora Salem');
    await user.type(screen.getByLabelText('Email'), 'nora@example.com');
    await user.click(screen.getByLabelText('Designer'));
    await user.click(screen.getByLabelText('Concept design'));
    await user.click(screen.getByLabelText('Riyadh'));
    await user.click(screen.getByRole('button', { name: 'Create and send invitation' }));
    expect(await screen.findByText(/This email already has an account/)).toBeInTheDocument();
    expect(screen.queryByText(/Sign in instead/)).not.toBeInTheDocument();
  });

  it('requires at least one service and one city before sending', async () => {
    const calls = mockApi({ ...choices });
    renderApp('/admin/freelancers/new', admin);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Full name'), 'Nora Salem');
    await user.type(screen.getByLabelText('Email'), 'nora@example.com');
    await user.click(screen.getByLabelText('Designer'));
    await user.click(screen.getByRole('button', { name: 'Create and send invitation' }));
    expect(await screen.findAllByText('Choose at least one')).toHaveLength(2);
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
  });

  it('edits with PUT and sends every field', async () => {
    const calls = mockApi({
      ...choices,
      [`GET /api/v1/admin/freelancers/${F1}`]: () => json(freelancerDetail()),
      [`PUT /api/v1/admin/freelancers/${F1}`]: () => json(freelancerDetail({ bio: 'New bio' })),
    });
    renderApp(`/admin/freelancers/${F1}`, admin);
    const user = userEvent.setup();
    const bio = await screen.findByLabelText('Bio');
    expect(screen.getByLabelText('Full name')).toHaveValue('Nora Salem');
    await user.clear(bio);
    await user.type(bio, 'New bio');
    await user.click(screen.getByRole('button', { name: 'Save changes' }));
    expect(await screen.findByText('Your changes were saved')).toBeInTheDocument();
    const body = lastCall(calls, 'PUT', `/api/v1/admin/freelancers/${F1}`)?.body;
    expect(Object.keys(body!).sort()).toEqual(['bio', 'cityIds', 'email', 'fullName', 'mobile', 'preferredLanguage', 'serviceIds', 'workRoles']);
    expect(body).toMatchObject({ bio: 'New bio', mobile: '+966501234567', workRoles: ['Designer'], serviceIds: ['s1'], cityIds: ['c1'], preferredLanguage: 'AR' });
  });
});

describe('admins', () => {
  it('invites an admin and shows a server refusal', async () => {
    let refuse = true;
    const calls = mockApi({
      'GET /api/v1/admin/admins': () => json(page([userItem()])),
      'POST /api/v1/admin/admins': () => (refuse ? problem(409, 'email_already_registered') : json(userItem({ status: 'INVITED' }), 201)),
    });
    renderApp('/admin/admins', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Invite admin' }));
    const dialog = screen.getByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Invite admin' }));
    expect(await within(dialog).findByText('Enter your email')).toBeInTheDocument();
    await user.type(within(dialog).getByLabelText('Full name'), 'New Admin');
    await user.type(within(dialog).getByLabelText('Email'), 'new@example.com');
    await user.click(within(dialog).getByRole('button', { name: 'Invite admin' }));
    expect(await within(dialog).findByText(/This email already has an account/)).toBeInTheDocument();
    refuse = false;
    await user.click(within(dialog).getByRole('button', { name: 'Invite admin' }));
    expect(await screen.findByText('The invitation was sent')).toBeInTheDocument();
    expect(lastCall(calls, 'POST', '/api/v1/admin/admins')?.body).toEqual({ fullName: 'New Admin', email: 'new@example.com', mobile: null, preferredLanguage: 'AR' });
  });

  it('explains why the last active admin cannot be deactivated', async () => {
    mockApi({
      'GET /api/v1/admin/admins': () => json(page([userItem()])),
      'POST /api/v1/admin/admins/33333333-3333-3333-3333-333333333331/deactivate': () => problem(409, 'last_active_admin'),
    });
    renderApp('/admin/admins', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Deactivate' }));
    const dialog = screen.getByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Deactivate' }));
    expect(await within(dialog).findByText('This is the last active admin, so it cannot be deactivated')).toBeInTheDocument();
  });

  it('has no deactivate action on the signed-in admin\'s own row (WEB-38)', async () => {
    const ME = '33333333-3333-3333-3333-333333333331';
    mockApi({
      'GET /api/v1/admin/admins': () => json(page([userItem({ id: ME }), userItem({ id: '33333333-3333-3333-3333-333333333332', fullName: 'Other Admin', email: 'other@example.com' })])),
    });
    renderApp('/admin/admins', { ...admin, id: ME });
    await screen.findByText('Other Admin');
    expect(screen.getAllByRole('button', { name: 'Deactivate' })).toHaveLength(1);
  });
});

describe('clients', () => {
  const C1 = '44444444-4444-4444-4444-444444444441';
  it('lists clients, opens the detail and deactivates', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/clients': () => json(page([userItem({ id: C1, fullName: 'Sara Client' })])),
      [`GET /api/v1/admin/clients/${C1}`]: () =>
        json({
          ...userItem({ id: C1, fullName: 'Sara Client' }),
          emailConfirmed: true,
          mobileConfirmed: false,
          statusReason: null,
          projectCounts: { ACTIVE: 2 },
          consents: [{ documentType: 'terms', documentVersion: '1.0', acceptedAt: '2026-12-01T10:00:00Z' }],
        }),
      [`POST /api/v1/admin/clients/${C1}/deactivate`]: () => json(userItem({ id: C1, status: 'DEACTIVATED' })),
    });
    renderApp('/admin/clients', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('link', { name: 'Sara Client' }));
    expect(await screen.findByText('Accepted documents')).toBeInTheDocument();
    expect(screen.getByText(/terms 1\.0/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Deactivate' }));
    await waitFor(() => expect(lastCall(calls, 'POST', `/api/v1/admin/clients/${C1}/deactivate`)).toBeDefined());
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});

describe('catalog and lookups', () => {
  const catalogItem = (over: Record<string, unknown> = {}) => ({
    id: 'cat1',
    code: 'D-01',
    nameAr: 'تصميم مفاهيمي',
    nameEn: 'Concept design',
    descriptionAr: null,
    descriptionEn: 'Concept',
    type: 'Design',
    designRequirement: 'None',
    isActive: true,
    displayOrder: 1,
    inUse: true,
    ...over,
  });

  it('creates a service whose code prefix sets the type', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/catalog/services': () => json(page([catalogItem()])),
      'POST /api/v1/admin/catalog/services': () => json(catalogItem({ id: 'cat2', code: 'I-05' }), 201),
    });
    renderApp('/admin/catalog', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Add service' }));
    const dialog = screen.getByRole('dialog');
    await user.type(within(dialog).getByLabelText('Code'), 'X-1');
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }));
    expect(await within(dialog).findByText('Use D-01 for a design service or I-01 for an implementation service')).toBeInTheDocument();
    await user.clear(within(dialog).getByLabelText('Code'));
    await user.type(within(dialog).getByLabelText('Code'), 'i-05');
    await user.type(within(dialog).getByLabelText('Name (Arabic)'), 'تركيب');
    await user.type(within(dialog).getByLabelText('Name (English)'), 'Installation');
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(lastCall(calls, 'POST', '/api/v1/admin/catalog/services')?.body).toEqual({
      code: 'I-05',
      nameAr: 'تركيب',
      nameEn: 'Installation',
      descriptionAr: null,
      descriptionEn: null,
      type: 'Implementation',
      designRequirement: 'None',
      displayOrder: 0,
    });
  });

  it('edits a service with the code fixed and sends every field', async () => {
    const calls = mockApi({
      'GET /api/v1/admin/catalog/services': () => json(page([catalogItem()])),
      'PUT /api/v1/admin/catalog/services/cat1': () => json(catalogItem({ nameEn: 'Concept design v2' })),
    });
    renderApp('/admin/catalog', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByLabelText('Code')).toHaveAttribute('readonly');
    const en = within(dialog).getByLabelText('Name (English)');
    await user.clear(en);
    await user.type(en, 'Concept design v2');
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(lastCall(calls, 'PUT', '/api/v1/admin/catalog/services/cat1')?.body).toEqual({
      code: 'D-01',
      nameAr: 'تصميم مفاهيمي',
      nameEn: 'Concept design v2',
      descriptionAr: null,
      descriptionEn: 'Concept',
      type: 'Design',
      designRequirement: 'None',
      displayOrder: 1,
    });
  });

  it('shows the API refusal when a service in use cannot be changed', async () => {
    mockApi({
      'GET /api/v1/admin/catalog/services': () => json(page([catalogItem()])),
      'PUT /api/v1/admin/catalog/services/cat1': () => problem(409, 'catalog_service_locked'),
    });
    renderApp('/admin/catalog', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const dialog = screen.getByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }));
    expect(await within(dialog).findByText('This service is already used by projects, so this change is not allowed')).toBeInTheDocument();
  });

  it('edits a lookup name, switches the list and deactivates an item', async () => {
    const lookup = { id: 'l1', code: 'villa', nameAr: 'فيلا', nameEn: 'Villa', isActive: true, displayOrder: 1 };
    const calls = mockApi({
      'GET /api/v1/admin/lookups/property-types': () => json(page([lookup])),
      'GET /api/v1/admin/lookups/cities': () => json(page([])),
      'PUT /api/v1/admin/lookups/property-types/l1': () => json({ ...lookup, nameEn: 'Villa house' }),
      'POST /api/v1/admin/lookups/property-types/l1/deactivate': () => json({ ...lookup, isActive: false }),
    });
    renderApp('/admin/lookups', admin);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Edit' }));
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByLabelText('Code')).toHaveAttribute('readonly');
    const en = within(dialog).getByLabelText('Name (English)');
    await user.clear(en);
    await user.type(en, 'Villa house');
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(lastCall(calls, 'PUT', '/api/v1/admin/lookups/property-types/l1')?.body).toEqual({
      code: 'villa',
      nameAr: 'فيلا',
      nameEn: 'Villa house',
      displayOrder: 1,
    });
    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/admin/lookups/property-types/l1/deactivate')).toBeDefined());
    await user.selectOptions(screen.getByLabelText('List'), 'cities');
    expect(await screen.findByText('No items')).toBeInTheDocument();
  });
});

describe('audit log', () => {
  const entry = {
    id: 'a1',
    seq: 1,
    occurredAt: '2026-12-20T09:30:00Z',
    actorType: 'USER',
    actorUserId: '55555555-5555-5555-5555-555555555555',
    actorRole: 'Admin',
    action: 'freelancer.deactivated',
    entityType: 'User',
    entityId: '66666666-6666-6666-6666-666666666666',
    projectId: null,
    reason: 'left the platform',
    before: { status: 'ACTIVE' },
    after: { status: 'DEACTIVATED' },
  };

  it('filters by actor, entity, action and date range, newest first', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/audit-log': () => json(page([entry])) });
    renderApp('/admin/audit-log', admin);
    expect(await screen.findByText('freelancer.deactivated')).toBeInTheDocument();
    expect(screen.getByText('left the platform')).toBeInTheDocument();
    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Actor (user id)'), '55555555-5555-5555-5555-555555555555');
    await user.type(screen.getByLabelText('Entity'), 'User');
    await user.type(screen.getByLabelText('Action'), 'freelancer.deactivated');
    await user.type(screen.getByLabelText('From date'), '2026-12-01');
    await user.type(screen.getByLabelText('To date'), '2026-12-20');
    await user.click(screen.getByRole('button', { name: 'Apply filters' }));
    await waitFor(() => {
      const q = lastCall(calls, 'GET', '/api/v1/admin/audit-log')!.query;
      expect(q.get('actorId')).toBe('55555555-5555-5555-5555-555555555555');
      expect(q.get('entityType')).toBe('User');
      expect(q.get('action')).toBe('freelancer.deactivated');
      expect(q.get('from')).toMatch(/^2026-(11-30|12-01)T/); // local midnight, any time zone
      expect(q.get('to')).toMatch(/^2026-12-(20|21)T/);
    });
  });

  it('rejects a bad actor id and a reversed date range before calling the API', async () => {
    const calls = mockApi({ 'GET /api/v1/admin/audit-log': () => json(page([])) });
    renderApp('/admin/audit-log', admin);
    const user = userEvent.setup();
    expect(await screen.findByText('No records for these filters')).toBeInTheDocument();
    const before = calls.length;
    await user.type(screen.getByLabelText('Actor (user id)'), 'not-an-id');
    await user.click(screen.getByRole('button', { name: 'Apply filters' }));
    expect(screen.getByText('Enter a valid user id')).toBeInTheDocument();
    await user.clear(screen.getByLabelText('Actor (user id)'));
    await user.type(screen.getByLabelText('From date'), '2026-12-20');
    await user.type(screen.getByLabelText('To date'), '2026-12-01');
    await user.click(screen.getByRole('button', { name: 'Apply filters' }));
    expect(screen.getByText('The start date is after the end date')).toBeInTheDocument();
    expect(calls.length).toBe(before);
  });
});
