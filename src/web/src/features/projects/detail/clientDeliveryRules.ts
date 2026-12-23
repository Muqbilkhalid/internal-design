import type { DeliveryRound } from '../../freelancer/deliveryApi';
import type { ServiceSummary } from '../api/projectsApi';
import type { BatchItem } from './clientDeliveryApi';

export const REPLY_MAX = 5000;
export const COMMENT_MAX = 2000;

const has = (s: ServiceSummary, a: string) => s.allowedActions.includes(a);
export const canReply = (s: ServiceSummary) => has(s, 'reply');
export const canAccept = (s: ServiceSummary) => has(s, 'accept-delivery');
export const canRequestRevision = (s: ServiceSummary) => has(s, 'request-revision');
export const canReview = (s: ServiceSummary) => canAccept(s) || canRequestRevision(s);
export const canApproveHandover = (s: ServiceSummary) => has(s, 'approve-handover');
export const canDeclineHandover = (s: ServiceSummary) => has(s, 'decline-handover');
/** The rating form shows only with `rate`; once `rated` is true the API drops `rate`, and "rated" is shown instead. */
export const canRate = (s: ServiceSummary) => has(s, 'rate') && !s.rated;

/** Revisions left; never below 0. */
export const revisionsLeft = (s: ServiceSummary): number => Math.max(0, Number(s.revisionsAllowed) - Number(s.revisionsUsed));
/** The limit state: the review is open but `request-revision` is gone and no revision is left. */
export const revisionLimitReached = (s: ServiceSummary): boolean => canAccept(s) && !canRequestRevision(s) && revisionsLeft(s) === 0;

/** The round the client is reviewing: the newest one in DELIVERED status. */
export const roundToReview = (rounds: DeliveryRound[]): DeliveryRound | undefined =>
  rounds.filter((r) => r.status === 'DELIVERED').sort((a, b) => Number(b.roundNo) - Number(a.roundNo))[0];

export const replyProblem = (text: string): 'required' | 'length_1_5000' | null => {
  const v = text.trim();
  if (!v) return 'required';
  return v.length > REPLY_MAX ? 'length_1_5000' : null;
};

export const commentProblem = (text: string): 'max_2000' | null => (text.trim().length > COMMENT_MAX ? 'max_2000' : null);
export const starsProblem = (stars: number): 'range_1_5' | null => (Number.isInteger(stars) && stars >= 1 && stars <= 5 ? null : 'range_1_5');

/** The services waiting for the client's second acceptance, that the API allows to approve. */
export const pendingHandovers = (all: ServiceSummary[]): ServiceSummary[] =>
  all.filter((s) => s.status === 'PENDING_CLIENT_APPROVAL' && canApproveHandover(s));

export type Choice = 'approve' | 'decline' | undefined;
export interface Decision {
  choice: Choice;
  reason: string;
}
/** Submit needs a choice on every card and a valid reason (10-1000) on each declined one. */
export function decisionsReady(items: Record<string, Decision>, ids: string[]): boolean {
  return ids.length > 0 && ids.every((id) => {
    const d = items[id];
    if (!d?.choice) return false;
    if (d.choice === 'decline') {
      const r = d.reason.trim().length;
      return r >= 10 && r <= 1000;
    }
    return true;
  });
}

/** Split the batch answer: approved ids and failed items with their error code. */
export function splitBatch(items: BatchItem[]): { ok: BatchItem[]; failed: BatchItem[] } {
  return { ok: items.filter((i) => i.approved), failed: items.filter((i) => !i.approved) };
}
