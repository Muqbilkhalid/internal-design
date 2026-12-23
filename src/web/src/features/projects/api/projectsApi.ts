import { api, ensureOk, unwrap } from '../../../api/client';
import type { components, paths } from '../../../api/generated/schema';

type S = components['schemas'];
export type ProjectSummary = S['ProjectSummaryDto'];
export type ProjectDetail = S['ProjectDetailDto'];
export type ProjectRequest = S['ProjectRequest'];
export type ServiceSummary = S['ServiceSummaryDto'];
export type ReferenceItem = S['ReferenceDto'];
export type AddServiceRequest = S['AddServiceRequest'];
export type AddReferenceRequest = S['AddReferenceRequest'];
export type UpdateServiceRequest = S['UpdateServiceRequest'];
export type PublicLookup = S['PublicLookupDto'];
export type PublicService = S['PublicCatalogServiceDto'];

export const PROJECT_PAGE_SIZE = 20;

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}
export function paged<T>(r: { items: T[]; page: number | string; pageSize: number | string; total: number | string }): Paged<T> {
  return { items: r.items, page: Number(r.page), pageSize: Number(r.pageSize), total: Number(r.total) };
}

/** A fresh key for one user action (submit, add service, workflow action). Reuse it when the same call is retried. */
export const newIdempotencyKey = (): string => globalThis.crypto.randomUUID();
const withKey = (key?: string) => (key ? { 'Idempotency-Key': key } : undefined);

export interface ProjectFilters {
  status: string;
  q: string;
  page: number;
  past?: boolean;
  serviceStatus?: string[];
  type?: string;
  catalogServiceId?: string;
  cityId?: string;
  freelancerId?: string;
  /** Dates as yyyy-mm-dd. */
  updatedFrom?: string;
  updatedTo?: string;
  hasUnread?: boolean;
  sort?: string;
}
/** yyyy-mm-dd -> ISO instant at the start / end of that day (UTC). */
export const dayStart = (d?: string) => (d ? `${d}T00:00:00Z` : undefined);
export const dayEnd = (d?: string) => (d ? `${d}T23:59:59Z` : undefined);
export async function listProjects(f: ProjectFilters): Promise<Paged<ProjectSummary>> {
  const query: NonNullable<paths['/api/v1/projects']['get']['parameters']['query']> = { Page: f.page, PageSize: PROJECT_PAGE_SIZE };
  if (f.status) query.Status = f.status;
  if (f.q.trim()) query.Q = f.q.trim();
  if (f.past !== undefined) query.Past = f.past;
  if (f.serviceStatus?.length) query.ServiceStatus = f.serviceStatus;
  if (f.type) query.Type = f.type;
  if (f.catalogServiceId) query.CatalogServiceId = f.catalogServiceId;
  if (f.cityId) query.CityId = f.cityId;
  if (f.freelancerId) query.FreelancerId = f.freelancerId;
  if (f.updatedFrom) query.UpdatedFrom = dayStart(f.updatedFrom);
  if (f.updatedTo) query.UpdatedTo = dayEnd(f.updatedTo);
  if (f.hasUnread !== undefined) query.HasUnread = f.hasUnread;
  if (f.sort) query.Sort = f.sort;
  return paged(unwrap(await api.GET('/api/v1/projects', { params: { query } })));
}
export async function getProject(id: string): Promise<ProjectDetail> {
  return unwrap(await api.GET('/api/v1/projects/{id}', { params: { path: { id } } }));
}
export async function createProject(body: ProjectRequest): Promise<ProjectDetail> {
  return unwrap(await api.POST('/api/v1/projects', { body }));
}
export async function updateProject(id: string, body: ProjectRequest): Promise<ProjectDetail> {
  return unwrap(await api.PUT('/api/v1/projects/{id}', { params: { path: { id } }, body }));
}
export async function deleteProject(id: string): Promise<void> {
  ensureOk(await api.DELETE('/api/v1/projects/{id}', { params: { path: { id } } }));
}
/** Sends the draft (T-01 / T-02 for every draft service). Send the same `key` when retrying. */
export async function submitProject(id: string, key: string): Promise<ProjectDetail> {
  return unwrap(await api.POST('/api/v1/projects/{id}/submit', { params: { path: { id } }, headers: withKey(key) }));
}

export async function addService(projectId: string, body: AddServiceRequest, key?: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/projects/{id}/services', { params: { path: { id: projectId } }, body, headers: withKey(key) }));
}
export async function updateService(projectId: string, serviceId: string, body: UpdateServiceRequest): Promise<ServiceSummary> {
  return unwrap(await api.PUT('/api/v1/projects/{id}/services/{serviceId}', { params: { path: { id: projectId, serviceId } }, body }));
}
export async function removeService(projectId: string, serviceId: string): Promise<void> {
  ensureOk(await api.DELETE('/api/v1/projects/{id}/services/{serviceId}', { params: { path: { id: projectId, serviceId } } }));
}

export async function addReference(projectId: string, body: AddReferenceRequest): Promise<ReferenceItem> {
  return unwrap(await api.POST('/api/v1/projects/{id}/references', { params: { path: { id: projectId } }, body }));
}
export async function removeReference(projectId: string, referenceId: string): Promise<void> {
  ensureOk(await api.DELETE('/api/v1/projects/{id}/references/{referenceId}', { params: { path: { id: projectId, referenceId } } }));
}

export interface WizardChoices {
  propertyTypes: PublicLookup[];
  cities: PublicLookup[];
  spaceTypes: PublicLookup[];
  styles: PublicLookup[];
  services: PublicService[];
}
/** The public lists the wizard needs (active values only). */
export async function loadWizardChoices(): Promise<WizardChoices> {
  const look = async (type: 'property-types' | 'cities' | 'space-types' | 'styles') =>
    unwrap(await api.GET('/api/v1/lookups/{type}', { params: { path: { type } } }));
  const [propertyTypes, cities, spaceTypes, styles, services] = await Promise.all([
    look('property-types'),
    look('cities'),
    look('space-types'),
    look('styles'),
    api.GET('/api/v1/catalog/services').then(unwrap),
  ]);
  return { propertyTypes, cities, spaceTypes, styles, services };
}
