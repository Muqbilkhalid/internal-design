import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { empty, json, mockApi, problem, renderApp } from './helpers';

const upload = vi.hoisted(() => vi.fn());
vi.mock('../features/projects/api/filesApi', async (orig) => ({ ...(await orig<typeof import('../features/projects/api/filesApi')>()), uploadFile: upload }));

const client: SessionUser = { role: 'client', name: 'Sara Ali', email: 'sara@example.com', emailVerified: true, language: 'en' };
const lookup = (id: string, en: string) => ({ id, code: id, nameAr: `${en}-ar`, nameEn: en, displayOrder: 1 });
const catalog = [
  { id: 'cs-d1', code: 'D-01', nameAr: 'تصميم', nameEn: 'Interior design', descriptionAr: null, descriptionEn: null, type: 'Design', designRequirement: 'None', displayOrder: 1 },
  { id: 'cs-i1', code: 'I-01', nameAr: 'تنفيذ', nameEn: 'Full fit-out', descriptionAr: null, descriptionEn: null, type: 'Implementation', designRequirement: 'Required', displayOrder: 2 },
];
const choices = {
  'GET /api/v1/lookups/property-types': () => json([lookup('pt1', 'Villa')]),
  'GET /api/v1/lookups/cities': () => json([lookup('c1', 'Riyadh')]),
  'GET /api/v1/lookups/space-types': () => json([lookup('st1', 'Majlis')]),
  'GET /api/v1/lookups/styles': () => json([lookup('sty1', 'Modern')]),
  'GET /api/v1/catalog/services': () => json(catalog),
};
const svc = (id: string, cs: (typeof catalog)[number], over: Record<string, unknown> = {}) => ({
  id, reference: `SRV-${id}`, projectId: 'p1', projectReference: 'PRJ-1', projectTitle: 'Villa', cityId: 'c1',
  catalogService: { id: cs.id, code: cs.code, nameAr: cs.nameAr, nameEn: cs.nameEn, type: cs.type },
  status: 'DRAFT', isHandoverOffer: false, linkedDesignServiceId: null, currentFreelancer: null, submittedAt: null,
  updatedAt: '2026-12-21T10:00:00Z', needsMyAction: false, allowedActions: [], note: null, revisionsUsed: 0, revisionsAllowed: 3, version: '1', reminderDue: false, ...over,
});
const project = (over: Record<string, unknown> = {}) => ({
  id: 'p1', reference: 'PRJ-2026-000001', title: 'Villa', status: 'DRAFT', propertyTypeId: 'pt1', cityId: 'c1', cityNameAr: null, cityNameEn: 'Riyadh',
  district: null, addressText: null, locationLat: null, locationLng: null, totalAreaM2: 300, floors: null, requirements: 'Modern look', styleNotes: null,
  productNotes: null, budgetFromSar: null, budgetToSar: null, expectedCompletionDate: null, spaces: [], styleIds: [], services: [], references: [],
  canEdit: true, submittedAt: null, createdAt: '2026-12-21T10:00:00Z', updatedAt: '2026-12-21T10:00:00Z', version: '1', ...over,
});

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
  upload.mockReset();
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('project wizard', () => {
  it('validates step 1 locally (nothing is sent), then creates the draft with the whole form', async () => {
    const calls = mockApi({ ...choices, 'POST /api/v1/projects': () => json(project(), 201), 'GET /api/v1/projects/p1': () => json(project()) });
    const user = userEvent.setup();
    renderApp('/client/projects/new', client);
    await screen.findByLabelText('Project title *');
    await user.click(screen.getByRole('button', { name: /^Next/ }));
    expect(await screen.findByText('Enter a project title')).toBeInTheDocument();
    expect(screen.getByText('Choose a property type')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);

    await user.type(screen.getByLabelText('Project title *'), 'Villa');
    await user.selectOptions(screen.getByLabelText('Property type *'), 'pt1');
    await user.selectOptions(screen.getByLabelText('City *'), 'c1');
    await user.click(screen.getByRole('button', { name: /^Next/ }));
    await screen.findByLabelText('Total area (m²) *');
    const post = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/projects')!;
    expect(post.body).toMatchObject({ title: 'Villa', propertyTypeId: 'pt1', cityId: 'c1' });
  });

  it('saves the draft and leaves with "Save and exit" (PUT, only a title needed)', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/projects/p1': () => json(project()), 'PUT /api/v1/projects/p1': () => json(project({ title: 'Villa 2' })), 'GET /api/v1/projects': () => json({ items: [], page: 1, pageSize: 20, total: 0 }) });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/1', client);
    const title = await screen.findByLabelText('Project title *');
    await user.clear(title);
    await user.type(title, 'Villa 2');
    await user.click(screen.getByRole('button', { name: 'Save and exit' }));
    await screen.findByText(/You have no projects yet/);
    expect(calls.find((c) => c.method === 'PUT')!.body).toMatchObject({ title: 'Villa 2' });
  });

  it('adds a service and blocks Next while a design-required service has no design', async () => {
    const calls = mockApi({
      ...choices,
      'GET /api/v1/projects/p1': () => json(project()),
      'POST /api/v1/projects/p1/services': (c) => json(svc('s1', catalog[(c.body as { catalogServiceId: string }).catalogServiceId === 'cs-i1' ? 1 : 0]), 201),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/6', client);
    await user.click(await screen.findByRole('checkbox', { name: /Full fit-out/ }));
    expect(await screen.findByText('Selected services')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')!.body).toMatchObject({ catalogServiceId: 'cs-i1' });
    expect(calls.find((c) => c.method === 'POST')!.idempotency).toBeTruthy();
    await user.click(screen.getByRole('button', { name: /^Next/ }));
    expect(await screen.findByText('Choose how this service gets its design.')).toBeInTheDocument();
  });

  it('UAT-08: un-selecting a service removes it from the checkbox and the Selected list at once', async () => {
    const calls = mockApi({
      ...choices,
      'GET /api/v1/projects/p1': () => json(project({ services: [svc('s1', catalog[0])] })),
      'DELETE /api/v1/projects/p1/services/s1': () => empty(204),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/6', client);
    const box = await screen.findByRole('checkbox', { name: /Interior design/ });
    await waitFor(() => expect(box).toBeChecked());
    await user.click(box);
    await waitFor(() => expect(screen.getByRole('checkbox', { name: /Interior design/ })).not.toBeChecked());
    expect(screen.queryByRole('button', { name: /Remove.*Interior design/ })).not.toBeInTheDocument();
    expect(calls.filter((c) => c.method === 'DELETE')).toHaveLength(1);
  });

  it('UAT-09: two files chosen together are both listed', async () => {
    let n = 0;
    upload.mockImplementation(async (f: File) => ({ id: `f-${f.name}` }));
    mockApi({
      ...choices,
      'GET /api/v1/projects/p1': () => json(project()),
      'POST /api/v1/projects/p1/references': (c) => {
        const id = (c.body as { fileId: string }).fileId;
        return json({ id: `r${++n}`, kind: 'FILE', purpose: 'PROJECT_REFERENCE', fileId: id, fileName: id.slice(2), url: null, title: null, serviceId: null }, 201);
      },
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/5', client);
    await screen.findByText('No references yet');
    await user.upload(screen.getByTestId('upload-PROJECT_REFERENCE'), [
      new File(['x'], 'a.pdf', { type: 'application/pdf' }),
      new File(['y'], 'b.pdf', { type: 'application/pdf' }),
    ]);
    expect(await screen.findByText('a.pdf')).toBeInTheDocument();
    expect(await screen.findByText('b.pdf')).toBeInTheDocument();
  });

  it('shows an upload rejected by the scanner and keeps the file out of the list', async () => {
    const { ApiError } = await import('../api/client');
    upload.mockRejectedValue(new ApiError(422, { status: 422, code: 'file_infected', title: 'x' } as never));
    mockApi({ ...choices, 'GET /api/v1/projects/p1': () => json(project()) });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/5', client);
    await screen.findByText('No references yet');
    await user.upload(screen.getByTestId('upload-PROJECT_REFERENCE'), new File(['x'], 'bad.pdf', { type: 'application/pdf' }));
    expect(await screen.findByText(/bad\.pdf: The file was rejected by the security scan/)).toBeInTheDocument();
    expect(screen.getByText('No references yet')).toBeInTheDocument();
  });

  it('adds a link reference and rejects a non-https link', async () => {
    const calls = mockApi({
      ...choices,
      'GET /api/v1/projects/p1': () => json(project()),
      'POST /api/v1/projects/p1/references': () => json({ id: 'r1', purpose: 'PROJECT_REFERENCE', serviceId: null, kind: 'LINK', fileId: null, fileName: null, url: 'https://x.com/a', title: 'Mood', note: null }, 201),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/5', client);
    await user.type(await screen.findByLabelText('Link title'), 'Mood');
    await user.type(screen.getByLabelText('Link (https://)'), 'http://x.com');
    await user.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByText('Enter a link that starts with https://')).toBeInTheDocument();
    await user.clear(screen.getByLabelText('Link (https://)'));
    await user.type(screen.getByLabelText('Link (https://)'), 'https://x.com/a');
    await user.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByText('Mood')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')!.body).toMatchObject({ url: 'https://x.com/a', title: 'Mood' });
  });

  const ready = () => project({ services: [svc('s1', catalog[0])] });

  it('submits with an Idempotency-Key', async () => {
    const calls = mockApi({ ...choices, 'GET /api/v1/projects/p1': () => json(ready()), 'POST /api/v1/projects/p1/submit': () => json(project({ status: 'ACTIVE' })) });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/7', client);
    await screen.findByText('What happens next');
    expect(screen.getByText('Interior design: Submitted')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Submit project' }));
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/projects/p1/submit')).toBe(true));
    const submit = calls.find((c) => c.path === '/api/v1/projects/p1/submit')!;
    expect(submit.method).toBe('POST');
    expect(submit.idempotency).toMatch(/[0-9a-f-]{36}/);
  });

  it('puts a server 400 on its step and uses a new key for the next attempt', async () => {
    let n = 0;
    const calls = mockApi({
      ...choices,
      'GET /api/v1/projects/p1': () => json(ready()),
      'POST /api/v1/projects/p1/submit': () => (++n === 1 ? problem(400, 'validation_failed', { totalAreaM2: ['range'] }) : json(project({ status: 'ACTIVE' }))),
    });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/7', client);
    await user.click(await screen.findByRole('button', { name: 'Submit project' }));
    expect(await screen.findByText('This value is out of range')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /7\. Review/ }));
    await user.click(await screen.findByRole('button', { name: 'Submit project' }));
    await waitFor(() => expect(calls.filter((c) => c.path.endsWith('/submit'))).toHaveLength(2));
    const keys = calls.filter((c) => c.path.endsWith('/submit')).map((c) => c.idempotency);
    expect(keys[0]).not.toBe(keys[1]);
  });

  it('shows a 409 on submit as a banner with its own message', async () => {
    mockApi({ ...choices, 'GET /api/v1/projects/p1': () => json(ready()), 'POST /api/v1/projects/p1/submit': () => problem(409, 'project_not_draft') });
    const user = userEvent.setup();
    renderApp('/client/projects/p1/wizard/7', client);
    await user.click(await screen.findByRole('button', { name: 'Submit project' }));
    expect(await screen.findByText('This project is no longer a draft')).toBeInTheDocument();
  });

  it('does not open a sent project in the wizard', async () => {
    mockApi({ ...choices, 'GET /api/v1/projects/p1': () => json(project({ status: 'ACTIVE' })) });
    renderApp('/client/projects/p1/wizard/1', client);
    expect(await screen.findByText(/already sent and cannot be edited/)).toBeInTheDocument();
  });

  it('renders in Arabic (RTL) with Arabic labels', async () => {
    await setLanguage('ar');
    mockApi({ ...choices });
    renderApp('/client/projects/new', { ...client, language: 'ar' });
    expect(await screen.findByLabelText('عنوان المشروع *')).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('rtl');
    const steps = screen.getByRole('list', { name: 'الخطوات' });
    expect(within(steps).getByText(/العقار/)).toBeInTheDocument();
    void empty;
  });
});
