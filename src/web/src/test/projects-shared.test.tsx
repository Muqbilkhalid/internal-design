import { render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import i18n, { setLanguage } from '../shared/lib/i18n';
import { ApiError } from '../api/client';
import { describeProblem, isStatusChanged } from '../shared/lib/apiProblem';
import { PROJECT_STATUSES, SERVICE_STATUSES, StatusBadge } from '../features/projects/components/StatusBadge';
import { Timeline } from '../features/projects/components/Timeline';
import { checkFile } from '../features/projects/api/filesApi';
import { emptyForm, toRequest, validateForm, normalizeServerField, stepOfField } from '../features/projects/wizard/model';

const t = i18n.t.bind(i18n);
const err = (status: number, code?: string, errors?: Record<string, string[]>) => new ApiError(status, { status, code, errors } as never);

beforeEach(() => setLanguage('en'));
afterEach(() => setLanguage('ar'));

describe('describeProblem (API error mapping)', () => {
  it('maps 400 validation_failed to fields, with the text of each rule code', () => {
    const p = describeProblem(err(400, 'validation_failed', { budgetToSar: ['below_from'], 'spaces[0].count': ['range_1_100'] }), t);
    expect(p.kind).toBe('validation');
    expect(p.fields.budgetToSar).toBe('The maximum budget must be at least the minimum');
    expect(p.fields['spaces[0].count']).toBe('Enter a number from 1 to 100');
  });
  it('gives each 409 code its own message and flags status_changed', () => {
    const e = err(409, 'status_changed');
    expect(describeProblem(e, t)).toMatchObject({ kind: 'conflict', code: 'status_changed' });
    expect(isStatusChanged(e)).toBe(true);
    expect(describeProblem(err(409, 'transition_not_allowed'), t).message).toBe('This action is not allowed in the current status');
    expect(describeProblem(err(409, 'cancel_not_allowed_after_work_started'), t).message).toContain('after work has started');
    expect(isStatusChanged(err(409, 'offer_not_pending'))).toBe(false);
  });
  it('maps 403, 422, 503 and network failures', () => {
    expect(describeProblem(err(403), t)).toMatchObject({ kind: 'forbidden', message: 'You do not have access to this' });
    expect(describeProblem(err(422, 'file_infected'), t)).toMatchObject({ kind: 'unprocessable', message: expect.stringContaining('security scan') });
    expect(describeProblem(err(503, 'scanner_unavailable'), t).kind).toBe('unavailable');
    expect(describeProblem(new TypeError('x'), t).kind).toBe('network');
  });
  it('maps 404 to notFound (an offer reassigned to someone else: the dialogs close and the page reloads)', () => {
    expect(describeProblem(err(404, 'not_found'), t).kind).toBe('notFound');
  });
  it('has an Arabic text for every B2 code', async () => {
    await setLanguage('ar');
    for (const code of ['status_changed', 'offer_not_pending', 'design_link_invalid', 'file_too_large', 'same_freelancer']) {
      expect(i18n.exists(`errors.${code}`)).toBe(true);
      expect(describeProblem(err(409, code), i18n.t.bind(i18n)).message).not.toBe(i18n.t('errors.generic'));
    }
  });
});

describe('StatusBadge', () => {
  it('has a label for all 12 service and 4 project statuses in both languages', async () => {
    for (const lng of ['en', 'ar'] as const) {
      await setLanguage(lng);
      for (const s of SERVICE_STATUSES) expect(i18n.exists(`status.service.${s}`)).toBe(true);
      for (const s of PROJECT_STATUSES) expect(i18n.exists(`status.project.${s}`)).toBe(true);
    }
  });
  it('shows the hand-over tag only on PENDING_ACCEPTANCE', () => {
    const { rerender } = render(<StatusBadge kind="service" status="PENDING_ACCEPTANCE" handover />);
    expect(screen.getByText('Pending acceptance')).toBeInTheDocument();
    expect(screen.getByText('Hand-over')).toBeInTheDocument();
    rerender(<StatusBadge kind="service" status="IN_PROGRESS" handover />);
    expect(screen.queryByText('Hand-over')).toBeNull();
  });
});

describe('Timeline', () => {
  const ev = (id: string, at: string, from: string | null, to: string, reason: string | null = null) => ({
    id, kind: 'STATUS' as const, occurredAt: at, serviceId: 's1', serviceReference: 'SRV-1', transitionCode: 'T-03', eventType: null,
    fromStatus: from, toStatus: to, actorType: 'USER', actorRole: 'Admin', actorName: 'Admin A', reason, freelancerId: null, freelancerName: null, assignmentType: null, triggerEvent: null,
  });
  it('lists newest first with actor and reason', () => {
    render(<Timeline events={[ev('1', '2026-12-01T10:00:00Z', null, 'SUBMITTED'), ev('2', '2026-12-02T10:00:00Z', 'SUBMITTED', 'ON_HOLD', 'waiting for the client')]} />);
    const items = screen.getAllByRole('listitem');
    expect(items).toHaveLength(2);
    expect(items[0]).toHaveTextContent('On hold');
    expect(items[0]).toHaveTextContent('waiting for the client');
    expect(items[0]).toHaveTextContent('by Admin A');
    expect(items[1]).toHaveTextContent('Submitted');
  });
  it('shows the empty text', () => {
    render(<Timeline events={[]} />);
    expect(screen.getByText('No events yet')).toBeInTheDocument();
  });
});

describe('wizard model and file checks', () => {
  it('a draft needs only a title; sending needs property type, city, area and requirements', () => {
    expect(validateForm(emptyForm(), false)).toEqual({ title: 'titleRequired' });
    expect(Object.keys(validateForm({ ...emptyForm(), title: 'A' }, true)).sort()).toEqual(['cityId', 'propertyTypeId', 'requirements', 'totalAreaM2']);
  });
  it('mirrors the API rules: budget order, future date, floors, space rows', () => {
    const f = { ...emptyForm(), title: 'A', budgetFrom: '500', budgetTo: '100', expectedDate: '2020-01-01', floors: '0', spaces: [{ spaceTypeId: '', count: '0', areaM2: '', notes: '' }] };
    expect(validateForm(f, false)).toMatchObject({
      budgetToSar: 'budgetOrder',
      expectedCompletionDate: 'dateFuture',
      floors: 'floorsInvalid',
      'spaces.0.spaceTypeId': 'spaceType',
      'spaces.0.count': 'spaceCount',
    });
  });
  it('builds the request body and maps server keys to steps', () => {
    const body = toRequest({ ...emptyForm(), title: ' T ', totalAreaM2: '120', district: ' ', cityId: 'c1' });
    expect(body).toMatchObject({ title: 'T', totalAreaM2: 120, district: null, cityId: 'c1', spaces: [], styleIds: [] });
    expect(normalizeServerField('spaces[2].count')).toBe('spaces.2.count');
    expect(stepOfField('budgetToSar')).toBe('budget');
    expect(stepOfField('spaces.1.count')).toBe('spaces');
    expect(stepOfField('services')).toBe('services');
  });
  it('rejects unsupported types and files over the limit before upload', () => {
    expect(checkFile(new File(['x'], 'a.exe'))).toBe('typeNotAllowed');
    expect(checkFile(new File(['x'], 'plan.DWG'))).toBeNull();
    const big = new File(['x'], 'a.pdf');
    Object.defineProperty(big, 'size', { value: 51 * 1024 * 1024 });
    expect(checkFile(big)).toBe('tooLarge');
  });
});
