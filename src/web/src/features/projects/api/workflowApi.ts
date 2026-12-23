import { api, unwrap } from '../../../api/client';
import type { components } from '../../../api/generated/schema';
import { paged } from './projectsApi';
import type { Paged, ServiceSummary } from './projectsApi';

export type TimelineEvent = components['schemas']['TimelineEventDto'];
export type Candidate = components['schemas']['CandidateDto'];
export type ActionBody = components['schemas']['ServiceActionRequest'];

/** Actions on a service: the path segment after `/actions/`. */
export type ServiceAction = 'assign' | 'reassign' | 'hold' | 'resume' | 'unlink-design' | 'cancel' | 'accept' | 'decline';

export interface ServiceFilters {
  status?: string[];
  projectId?: string;
  catalogServiceType?: string;
  catalogServiceId?: string;
  cityId?: string;
  isHandoverOffer?: boolean;
  reminderDue?: boolean;
  freelancerId?: string;
  past?: boolean;
  revisionLimit?: boolean;
  /** Dates as yyyy-mm-dd. */
  updatedFrom?: string;
  updatedTo?: string;
  q?: string;
  sort?: string;
  page?: number;
  pageSize?: number;
}
function toQuery(f: ServiceFilters) {
  return {
    Status: f.status?.length ? f.status : undefined,
    ProjectId: f.projectId || undefined,
    CatalogServiceType: f.catalogServiceType || undefined,
    CatalogServiceId: f.catalogServiceId || undefined,
    CityId: f.cityId || undefined,
    IsHandoverOffer: f.isHandoverOffer,
    ReminderDue: f.reminderDue,
    FreelancerId: f.freelancerId || undefined,
    Past: f.past,
    RevisionLimit: f.revisionLimit,
    UpdatedFrom: f.updatedFrom ? `${f.updatedFrom}T00:00:00Z` : undefined,
    UpdatedTo: f.updatedTo ? `${f.updatedTo}T23:59:59Z` : undefined,
    Q: f.q?.trim() || undefined,
    Sort: f.sort || undefined,
    Page: f.page,
    PageSize: f.pageSize,
  };
}

/** `GET /services` (any role, shaped by role). */
export async function listServices(f: ServiceFilters = {}): Promise<Paged<ServiceSummary>> {
  return paged(unwrap(await api.GET('/api/v1/services', { params: { query: toQuery(f) } })));
}
export async function getService(id: string): Promise<ServiceSummary> {
  return unwrap(await api.GET('/api/v1/services/{id}', { params: { path: { id } } }));
}
export async function getServiceHistory(id: string): Promise<TimelineEvent[]> {
  return unwrap(await api.GET('/api/v1/services/{id}/history', { params: { path: { id } } }));
}
export async function getProjectHistory(id: string): Promise<TimelineEvent[]> {
  return unwrap(await api.GET('/api/v1/projects/{id}/history', { params: { path: { id } } }));
}
/** `GET /admin/queue` (Admin). */
export async function getAdminQueue(f: ServiceFilters = {}): Promise<Paged<ServiceSummary>> {
  return paged(unwrap(await api.GET('/api/v1/admin/queue', { params: { query: toQuery(f) } })));
}
export async function getCandidates(serviceId: string): Promise<Candidate[]> {
  return unwrap(await api.GET('/api/v1/admin/services/{id}/candidates', { params: { path: { id: serviceId } } }));
}
/** `GET /freelancer/offers` (Freelancer). */
export async function getOffers(f: { page?: number; pageSize?: number } = {}): Promise<Paged<ServiceSummary>> {
  return paged(unwrap(await api.GET('/api/v1/freelancer/offers', { params: { query: { page: f.page, pageSize: f.pageSize } } })));
}

/**
 * `POST /services/{id}/actions/{action}`. Send the `version` read with the service (a stale one gives 409 `status_changed`)
 * and one `key` per user action, reused when the same call is retried.
 */
export async function runServiceAction(id: string, action: ServiceAction, body: ActionBody, key: string): Promise<ServiceSummary> {
  const common = { params: { path: { id } }, body, headers: { 'Idempotency-Key': key } };
  switch (action) {
    case 'assign': return unwrap(await api.POST('/api/v1/services/{id}/actions/assign', common));
    case 'reassign': return unwrap(await api.POST('/api/v1/services/{id}/actions/reassign', common));
    case 'hold': return unwrap(await api.POST('/api/v1/services/{id}/actions/hold', common));
    case 'resume': return unwrap(await api.POST('/api/v1/services/{id}/actions/resume', common));
    case 'unlink-design': return unwrap(await api.POST('/api/v1/services/{id}/actions/unlink-design', common));
    case 'cancel': return unwrap(await api.POST('/api/v1/services/{id}/actions/cancel', common));
    case 'accept': return unwrap(await api.POST('/api/v1/services/{id}/actions/accept', common));
    case 'decline': return unwrap(await api.POST('/api/v1/services/{id}/actions/decline', common));
  }
}
