import { api, unwrap } from '../../../api/client';
import type { components } from '../../../api/generated/schema';
import type { ServiceSummary } from '../api/projectsApi';

export type BatchResult = components['schemas']['BatchApproveResultDto'];
export type BatchItem = components['schemas']['BatchApproveItemDto'];
export type RatingReceipt = components['schemas']['RatingReceiptDto'];

const keyHeader = (key: string) => ({ 'Idempotency-Key': key });

/** `POST /services/{id}/actions/reply` (T-12): AWAITING_CLIENT becomes IN_PROGRESS or REVISION. */
export async function replyToQuestion(id: string, text: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/services/{id}/actions/reply', { params: { path: { id } }, body: { text, version }, headers: keyHeader(key) }));
}

/** `POST .../request-revision` (T-14): the comment (10-1000) is mandatory. */
export async function requestRevision(id: string, reason: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/services/{id}/actions/request-revision', { params: { path: { id } }, body: { reason, version }, headers: keyHeader(key) }));
}

/** `POST .../accept-delivery` (T-16): completes the service; a linked implementation may start (T-06/T-07). */
export async function acceptDelivery(id: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/services/{id}/actions/accept-delivery', { params: { path: { id } }, body: { version }, headers: keyHeader(key) }));
}

/** `POST .../approve-handover` (T-09): the second acceptance of a hand-over offer. */
export async function approveHandover(id: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/services/{id}/actions/approve-handover', { params: { path: { id } }, body: { version }, headers: keyHeader(key) }));
}

/** `POST .../decline-handover` (T-10): the reason (10-1000) is mandatory; the platform team picks someone else. */
export async function declineHandover(id: string, reason: string, version: string, key: string): Promise<ServiceSummary> {
  return unwrap(await api.POST('/api/v1/services/{id}/actions/decline-handover', { params: { path: { id } }, body: { reason, version }, headers: keyHeader(key) }));
}

/** `POST /client/handovers/approve` (1-50 services): each one is judged on its own; the answer lists the result per service. */
export async function approveHandoversBatch(serviceIds: string[]): Promise<BatchResult> {
  return unwrap(await api.POST('/api/v1/client/handovers/approve', { body: { serviceIds } }));
}

/** `POST /services/{id}/rating`: 1-5 stars and an optional comment (<= 2000). Final. */
export async function rateService(id: string, stars: number, comment: string | null): Promise<RatingReceipt> {
  return unwrap(await api.POST('/api/v1/services/{id}/rating', { params: { path: { id } }, body: { stars, comment } }));
}
