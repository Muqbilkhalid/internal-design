import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';
import { paged } from '../projects/api/projectsApi';
import type { Paged, ServiceSummary } from '../projects/api/projectsApi';

export type Rating = components['schemas']['RatingDto'];

export const GRANT_MAX = 5;
export const HIDE_REASON_MIN = 10;
export const HIDE_REASON_MAX = 500;
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Statuses where work has started and is not final: extra rounds may be granted (the API answers 409 otherwise). */
const GRANT_STATUSES = ['IN_PROGRESS', 'AWAITING_CLIENT', 'DELIVERED', 'REVISION', 'ON_HOLD'];
export const canGrantRevisions = (s: Pick<ServiceSummary, 'status' | 'allowedActions'>): boolean =>
  s.allowedActions.includes('grant-revisions') || GRANT_STATUSES.includes(s.status);

/** `null` when fine, else the `fieldErrors.*` code. */
export function countProblem(n: number): 'range_1_5' | null {
  return Number.isInteger(n) && n >= 1 && n <= GRANT_MAX ? null : 'range_1_5';
}
export function hideReasonProblem(reason: string): 'required' | 'length' | null {
  const n = reason.trim().length;
  if (n === 0) return 'required';
  return n < HIDE_REASON_MIN || n > HIDE_REASON_MAX ? 'length' : null;
}
export const isUuid = (v: string): boolean => UUID.test(v.trim());

/** `POST /admin/services/{id}/revisions` (count 1-5, reason 10-1000). */
export async function grantRevisions(id: string, count: number, reason: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/admin/services/{id}/revisions', {
    params: { path: { id } },
    body: { count, reason, version },
    headers: { 'Idempotency-Key': key },
  }));
}

export async function listRatings(f: { freelancerId?: string; page?: number; pageSize?: number } = {}): Promise<Paged<Rating>> {
  return paged(unwrap(await api.GET('/api/v1/admin/ratings', {
    params: { query: { freelancerId: f.freelancerId || undefined, page: f.page, pageSize: f.pageSize } },
  })));
}

/** `POST /admin/ratings/{id}/hide-comment` (reason 10-500). */
export async function hideComment(id: string, reason: string): Promise<Rating> {
  return unwrap(await api.POST('/api/v1/admin/ratings/{id}/hide-comment', { params: { path: { id } }, body: { reason } }));
}
