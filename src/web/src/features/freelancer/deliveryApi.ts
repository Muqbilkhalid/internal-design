import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';
import type { ServiceSummary } from '../projects/api/projectsApi';

export type InfoRequest = components['schemas']['InfoRequestDto'];
export type DeliveryRound = components['schemas']['DeliveryRoundDto'];
export type Deliverable = components['schemas']['DeliverableDto'];
export type AddDeliverableBody = components['schemas']['AddDeliverableRequest'];

/** `POST /services/{id}/actions/ask` (T-11): IN_PROGRESS or REVISION becomes AWAITING_CLIENT. */
export async function askClient(id: string, question: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(
    await api.POST('/api/v1/services/{id}/actions/ask', {
      params: { path: { id } },
      body: { question, version },
      headers: { 'Idempotency-Key': key },
    }),
  );
}

/** `GET /services/{id}/info-requests`: the questions and the client's answers, oldest first. */
export async function listInfoRequests(id: string): Promise<InfoRequest[]> {
  return unwrap(await api.GET('/api/v1/services/{id}/info-requests', { params: { path: { id } } }));
}

/** `GET /services/{id}/deliveries`: the rounds the caller may see (the draft only for its freelancer). */
export async function listDeliveries(id: string): Promise<DeliveryRound[]> {
  return unwrap(await api.GET('/api/v1/services/{id}/deliveries', { params: { path: { id } } }));
}

/** `POST /services/{id}/deliverables`: add a file (`fileId`, uploaded with purpose DELIVERABLE) or a link (`url`, https) to the draft round. */
export async function addDeliverable(id: string, body: AddDeliverableBody): Promise<DeliveryRound> {
  return unwrap(await api.POST('/api/v1/services/{id}/deliverables', { params: { path: { id } }, body }));
}

/** `DELETE /services/{id}/deliverables/{deliverableId}`: only while the round is a draft (FR-47). */
export async function removeDeliverable(id: string, deliverableId: string): Promise<void> {
  unwrap(await api.DELETE('/api/v1/services/{id}/deliverables/{deliverableId}', { params: { path: { id, deliverableId } } }));
}

/** `POST /services/{id}/actions/deliver` (T-13 / T-15). Needs >= 1 file or link in the draft (BR-16). */
export async function deliverRound(id: string, note: string | null, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(
    await api.POST('/api/v1/services/{id}/actions/deliver', {
      params: { path: { id } },
      body: { note, version },
      headers: { 'Idempotency-Key': key },
    }),
  );
}
