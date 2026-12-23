import type { ServiceSummary } from '../../projects/api/projectsApi';
import type { ServiceAction } from '../../projects/api/workflowApi';
import { REASON_MAX, reasonProblem } from '../../projects/detail/rules';

export const REMINDER_HOURS = 48;
export const QUEUE_STATUSES = ['SUBMITTED', 'PENDING_ACCEPTANCE', 'ON_HOLD'] as const;
/** Admin actions in the order the buttons are shown. */
export const ADMIN_ACTIONS: ServiceAction[] = ['assign', 'reassign', 'hold', 'resume', 'cancel', 'unlink-design'];

/** Hours the service has waited in its current status (an offer counts from `offerSentAt`). */
export function waitingHours(s: ServiceSummary, now = Date.now()): number {
  const since = new Date((s.status === 'PENDING_ACCEPTANCE' && s.offerSentAt) || s.updatedAt).getTime();
  return Math.max(0, (now - since) / 3_600_000);
}

/** An offer waiting over 48 hours gets the reminder badge. Offers never expire. */
export const isReminderDue = (s: ServiceSummary, now = Date.now()): boolean =>
  s.status === 'PENDING_ACCEPTANCE' && (s.reminderDue || waitingHours(s, now) > REMINDER_HOURS);

export interface ActionRule {
  needsFreelancer: boolean;
  reason: 'required' | 'optional';
}
/** Reason and freelancer rules per action (SRS T-03, T-17..T-22: only assign and resume take no mandatory reason). */
export const ACTION_RULES: Partial<Record<ServiceAction, ActionRule>> = {
  assign: { needsFreelancer: true, reason: 'optional' },
  reassign: { needsFreelancer: true, reason: 'required' },
  hold: { needsFreelancer: false, reason: 'required' },
  resume: { needsFreelancer: false, reason: 'optional' },
  cancel: { needsFreelancer: false, reason: 'required' },
  'unlink-design': { needsFreelancer: false, reason: 'required' },
};

/** `null` when fine, else the `fieldErrors.*` code. An optional reason may be empty or short, never over 1,000. */
export function reasonCheck(reason: string, mode: 'required' | 'optional'): 'required' | 'length_10_1000' | null {
  if (mode === 'required') return reasonProblem(reason);
  return reason.trim().length > REASON_MAX ? 'length_10_1000' : null;
}

/** The admin may only run an action the API lists in `allowedActions`. */
export const adminActionsOf = (s: ServiceSummary): ServiceAction[] =>
  ADMIN_ACTIONS.filter((a) => s.allowedActions.includes(a));
