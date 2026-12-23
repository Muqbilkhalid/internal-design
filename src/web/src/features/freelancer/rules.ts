import { useTranslation } from 'react-i18next';
import { formatNumber } from '../../shared/lib/i18n';
import type { ServiceSummary } from '../projects/api/projectsApi';

/** "5 h" / "3 d" in the interface language (same wording as the admin queue). */
export function useAge() {
  const { t } = useTranslation();
  return (hours: number) => {
    if (hours < 1) return t('queue.lessThanHour');
    if (hours < 48) return t('queue.hours', { n: formatNumber(Math.floor(hours)) });
    return t('queue.days', { n: formatNumber(Math.floor(hours / 24)) });
  };
}

export const offerAgeHours = (s: ServiceSummary, now = Date.now()): number =>
  Math.max(0, (now - new Date(s.offerSentAt ?? s.updatedAt).getTime()) / 3_600_000);

/** The 48 h hint: the API flags it (`reminderDue`) or the offer has waited longer. Offers never expire. */
export const offerIsOld = (s: ServiceSummary, now = Date.now()): boolean => s.reminderDue || offerAgeHours(s, now) > 48;

export const canAccept = (s: ServiceSummary) => s.allowedActions.includes('accept');
export const canDecline = (s: ServiceSummary) => s.allowedActions.includes('decline');

/** Tabs of "My work" (FW-04): the statuses each one asks the API for. */
export const WORK_TABS = {
  active: ['IN_PROGRESS', 'REVISION', 'AWAITING_CLIENT', 'DELIVERED', 'PENDING_CLIENT_APPROVAL'],
  onHold: ['ON_HOLD'],
  completed: ['COMPLETED'],
} as const;
/** The Past tab asks the API for `past=true` (completed or cancelled services, also of a reassigned freelancer). */
export const WORK_TAB_KEYS = ['active', 'onHold', 'completed', 'past'] as const;
export type WorkTab = (typeof WORK_TAB_KEYS)[number];

export const serviceName = (s: ServiceSummary, lng: string) => (lng.startsWith('en') ? s.catalogService.nameEn : s.catalogService.nameAr);
