import { api, unwrap } from '../../../api/client';
import type { PublicService } from './projectsApi';

/** `GET /catalog/services`: the active catalog services (public list). */
export async function listCatalog(): Promise<PublicService[]> {
  return unwrap(await api.GET('/api/v1/catalog/services'));
}
