import { api, ApiError, unwrap } from '../../api/client';
import { getProject, loadWizardChoices } from '../projects/api/projectsApi';
import type { ProjectDetail, ServiceSummary, WizardChoices } from '../projects/api/projectsApi';
import { getService } from '../projects/api/workflowApi';

/** `GET /files/{id}/url`: a short-lived signed link (5 minutes). Never build a download URL by hand. */
export async function getFileLink(id: string): Promise<{ url: string; expiresAt: string }> {
  return unwrap(await api.GET('/api/v1/files/{id}/url', { params: { path: { id } } }));
}

export interface OfferView {
  service: ServiceSummary;
  project: ProjectDetail;
  choices: WizardChoices;
}

/** The offer, its project and the lookups. `null` when the offer is gone (404: reassigned, cancelled or not yours). */
export async function loadOffer(serviceId: string): Promise<OfferView | null> {
  try {
    const service = await getService(serviceId);
    const [project, choices] = await Promise.all([getProject(service.projectId), loadWizardChoices()]);
    return { service, project, choices };
  } catch (e) {
    if (e instanceof ApiError && e.status === 404) return null;
    throw e;
  }
}
