import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';

type S = components['schemas'];
export type AdminDashboard = S['AdminDashboardDto'];
export type FreelancerDashboard = S['FreelancerDashboardDto'];
export type ClientDashboard = S['ClientDashboardDto'];
export type AdminSearch = S['AdminSearchDto'];
export type WorkloadItem = S['WorkloadItemDto'];

export const getAdminDashboard = async (): Promise<AdminDashboard> => unwrap(await api.GET('/api/v1/admin/dashboard'));
export const getFreelancerDashboard = async (): Promise<FreelancerDashboard> => unwrap(await api.GET('/api/v1/dashboard/freelancer'));
export const getClientDashboard = async (): Promise<ClientDashboard> => unwrap(await api.GET('/api/v1/dashboard/client'));

/** `GET /admin/search`: the query needs 2 to 100 characters. */
export const SEARCH_MIN = 2;
export const SEARCH_MAX = 100;
export async function adminSearch(q: string, limit = 10): Promise<AdminSearch> {
  return unwrap(await api.GET('/api/v1/admin/search', { params: { query: { q: q.trim(), limit } } }));
}
