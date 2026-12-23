import type { ServiceSummary } from '../api/projectsApi';

export const REASON_MIN = 10;
export const REASON_MAX = 1000;

/** The client may cancel only when the API lists `cancel` in `allowedActions` (T-19: before work starts). */
export const canCancel = (s: ServiceSummary): boolean => s.allowedActions.includes('cancel');

/**
 * The name to show the client. BR-28: an offered freelancer stays hidden until they accept, so in
 * PENDING_ACCEPTANCE nothing is shown even if a name were present. Otherwise only what the API returns.
 */
export function visibleFreelancerName(s: ServiceSummary): string | null {
  if (s.status === 'PENDING_ACCEPTANCE') return null;
  return s.currentFreelancer?.displayName?.trim() || null;
}

/** Implementations that wait for this design (they need `linkedAction` when the design is cancelled). */
export function waitingImplementations(design: ServiceSummary, all: ServiceSummary[]): ServiceSummary[] {
  if (design.catalogService.type !== 'Design') return [];
  return all.filter((x) => x.linkedDesignServiceId === design.id && x.status === 'WAITING_FOR_DESIGN');
}

/** Designs of the project a new service can follow: design services that are not cancelled. */
export const linkableDesigns = (all: ServiceSummary[]): ServiceSummary[] =>
  all.filter((x) => x.catalogService.type === 'Design' && x.status !== 'CANCELLED');

/** `null` when the reason is fine, else the field-error code for `fieldErrors.*`. */
export function reasonProblem(reason: string): 'required' | 'length_10_1000' | null {
  const r = reason.trim();
  if (!r) return 'required';
  return r.length < REASON_MIN || r.length > REASON_MAX ? 'length_10_1000' : null;
}
