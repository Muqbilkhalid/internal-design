import { api, ensureOk, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';

type S = components['schemas'];
export type FreelancerListItem = S['FreelancerListItem'];
export type FreelancerDetail = S['FreelancerDetail'];
export type FreelancerRequest = S['FreelancerRequest'];
export type AdminUserItem = S['AdminUserItem'];
export type ClientDetail = S['ClientDetail'];
export type CatalogService = S['CatalogServiceDto'];
export type Lookup = S['LookupDto'];
export type AuditItem = S['AuditLogItem'];
export type PublicLookup = S['PublicLookupDto'];
export type PublicService = S['PublicCatalogServiceDto'];

export const PAGE_SIZE = 20;
export const LOOKUP_TYPES = ['property-types', 'styles', 'space-types', 'cities'] as const;
export type LookupType = (typeof LOOKUP_TYPES)[number];
export const WORK_ROLES = ['Designer', 'Implementer'] as const;
export const USER_STATUSES = ['ACTIVE', 'INVITED', 'DEACTIVATED'] as const;

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}
const num = (v: number | string): number => Number(v);
function paged<T>(r: { items: T[]; page: number | string; pageSize: number | string; total: number | string }): Paged<T> {
  return { items: r.items, page: num(r.page), pageSize: num(r.pageSize), total: num(r.total) };
}
/** Empty filter values are left out of the query. */
const clean = <T extends object>(o: T): T =>
  Object.fromEntries(Object.entries(o).filter(([, v]) => v !== '' && v !== undefined && v !== null)) as T;

// ---- freelancers
export interface FreelancerFilters {
  status: string;
  role: string;
  q: string;
  page: number;
  /** '' = all, 'true' = only locked, 'false' = only not locked. */
  locked?: string;
}
/** The `locked` query parameter of the three user lists (omitted when empty). */
const lockedParam = (v: string | undefined): boolean | undefined => (v === 'true' ? true : v === 'false' ? false : undefined);
export async function listFreelancers(f: FreelancerFilters): Promise<Paged<FreelancerListItem>> {
  const query = clean({ status: f.status, q: f.q.trim(), page: f.page, pageSize: PAGE_SIZE, role: f.role ? [f.role] : undefined, locked: lockedParam(f.locked) });
  return paged(unwrap(await api.GET('/api/v1/admin/freelancers', { params: { query } })));
}
export async function getFreelancer(id: string): Promise<FreelancerDetail> {
  return unwrap(await api.GET('/api/v1/admin/freelancers/{id}', { params: { path: { id } } }));
}
export async function createFreelancer(body: FreelancerRequest): Promise<FreelancerDetail> {
  return unwrap(await api.POST('/api/v1/admin/freelancers', { body }));
}
/** PUT replaces the record: the caller sends every field. */
export async function updateFreelancer(id: string, body: FreelancerRequest): Promise<FreelancerDetail> {
  return unwrap(await api.PUT('/api/v1/admin/freelancers/{id}', { params: { path: { id } }, body }));
}
export async function resendInvitation(kind: 'freelancers' | 'admins', id: string): Promise<void> {
  const params = { params: { path: { id } } };
  ensureOk(
    kind === 'freelancers'
      ? await api.POST('/api/v1/admin/freelancers/{id}/resend-invitation', params)
      : await api.POST('/api/v1/admin/admins/{id}/resend-invitation', params),
  );
}

// ---- deactivate / reactivate (freelancers, admins, clients)
export type UserKind = 'freelancers' | 'admins' | 'clients';
export async function setActive(kind: UserKind, id: string, active: boolean, reason?: string): Promise<AdminUserItem> {
  const params = { params: { path: { id } } };
  if (kind === 'freelancers') {
    return unwrap(
      active
        ? await api.POST('/api/v1/admin/freelancers/{id}/reactivate', params)
        : await api.POST('/api/v1/admin/freelancers/{id}/deactivate', { ...params, body: { reason: reason || null } }),
    );
  }
  if (kind === 'admins') {
    return unwrap(
      active ? await api.POST('/api/v1/admin/admins/{id}/reactivate', params) : await api.POST('/api/v1/admin/admins/{id}/deactivate', params),
    );
  }
  return unwrap(
    active ? await api.POST('/api/v1/admin/clients/{id}/reactivate', params) : await api.POST('/api/v1/admin/clients/{id}/deactivate', params),
  );
}

/** Lifts a lock now (any role; idempotent: an unlocked account answers 200 unchanged). */
export async function unlockUser(id: string): Promise<AdminUserItem> {
  return unwrap(await api.POST('/api/v1/admin/users/{id}/unlock', { params: { path: { id } } }));
}

// ---- admins and clients
export interface UserFilters {
  status: string;
  q: string;
  page: number;
  locked?: string;
}
export async function listAdmins(f: UserFilters): Promise<Paged<AdminUserItem>> {
  const query = clean({ status: f.status, q: f.q.trim(), page: f.page, pageSize: PAGE_SIZE, locked: lockedParam(f.locked) });
  return paged(unwrap(await api.GET('/api/v1/admin/admins', { params: { query } })));
}
export async function inviteAdmin(body: S['AdminInviteRequest']): Promise<AdminUserItem> {
  return unwrap(await api.POST('/api/v1/admin/admins', { body }));
}
export async function listClients(f: UserFilters): Promise<Paged<AdminUserItem>> {
  const query = clean({ status: f.status, q: f.q.trim(), page: f.page, pageSize: PAGE_SIZE, locked: lockedParam(f.locked) });
  return paged(unwrap(await api.GET('/api/v1/admin/clients', { params: { query } })));
}
export async function getClient(id: string): Promise<ClientDetail> {
  return unwrap(await api.GET('/api/v1/admin/clients/{id}', { params: { path: { id } } }));
}

// ---- catalog and lookups
export async function listCatalog(type: string): Promise<Paged<CatalogService>> {
  const query = clean({ type, pageSize: 100 });
  return paged(unwrap(await api.GET('/api/v1/admin/catalog/services', { params: { query } })));
}
export async function saveCatalog(id: string | null, body: S['CatalogServiceRequest']): Promise<CatalogService> {
  return id
    ? unwrap(await api.PUT('/api/v1/admin/catalog/services/{id}', { params: { path: { id } }, body }))
    : unwrap(await api.POST('/api/v1/admin/catalog/services', { body }));
}
export async function setCatalogActive(id: string, active: boolean): Promise<CatalogService> {
  const params = { params: { path: { id } } };
  return unwrap(
    active ? await api.POST('/api/v1/admin/catalog/services/{id}/reactivate', params) : await api.POST('/api/v1/admin/catalog/services/{id}/stop', params),
  );
}
export async function listLookups(type: LookupType): Promise<Paged<Lookup>> {
  return paged(unwrap(await api.GET('/api/v1/admin/lookups/{type}', { params: { path: { type }, query: { pageSize: 100 } } })));
}
export async function saveLookup(type: LookupType, id: string | null, body: S['LookupRequest']): Promise<Lookup> {
  return id
    ? unwrap(await api.PUT('/api/v1/admin/lookups/{type}/{id}', { params: { path: { type, id } }, body }))
    : unwrap(await api.POST('/api/v1/admin/lookups/{type}', { params: { path: { type } }, body }));
}
export async function setLookupActive(type: LookupType, id: string, active: boolean): Promise<Lookup> {
  const params = { params: { path: { type, id } } };
  return unwrap(
    active
      ? await api.POST('/api/v1/admin/lookups/{type}/{id}/reactivate', params)
      : await api.POST('/api/v1/admin/lookups/{type}/{id}/deactivate', params),
  );
}
/** Active services and cities for the freelancer form (public endpoints). */
export async function loadChoices(): Promise<{ services: PublicService[]; cities: PublicLookup[] }> {
  const [services, cities] = await Promise.all([
    api.GET('/api/v1/catalog/services'),
    api.GET('/api/v1/lookups/{type}', { params: { path: { type: 'cities' } } }),
  ]);
  return { services: unwrap(services), cities: unwrap(cities) };
}

// ---- audit log
export interface AuditFilters {
  actorId: string;
  entityType: string;
  action: string;
  from: string;
  to: string;
  page: number;
}
export async function listAudit(f: AuditFilters): Promise<Paged<AuditItem>> {
  const query = clean({
    actorId: f.actorId.trim(),
    entityType: f.entityType.trim(),
    action: f.action.trim(),
    from: f.from ? new Date(f.from + 'T00:00:00').toISOString() : '',
    to: f.to ? new Date(f.to + 'T23:59:59.999').toISOString() : '',
    page: f.page,
    pageSize: PAGE_SIZE,
  });
  return paged(unwrap(await api.GET('/api/v1/admin/audit-log', { params: { query } })));
}
