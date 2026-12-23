import { useTranslation } from 'react-i18next';
import { ArrowRight } from 'lucide-react';
import type { TimelineEvent } from '../api/workflowApi';
import { formatDate } from '../../admin/ui';
import { toLanguage } from '../../../shared/lib/i18n';
import { ServiceStatusBadge } from './StatusBadge';

/**
 * Timeline of status changes and assignments, newest first (wireframe conventions).
 * Shows who, when, from -> to, and the reason. The API already shapes the list per role.
 */
export function Timeline({ events, showService = false }: { events: TimelineEvent[]; showService?: boolean }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  if (events.length === 0) return <p className="text-sm text-fg-secondary">{t('timeline.empty')}</p>;
  const sorted = [...events].sort((a, b) => b.occurredAt.localeCompare(a.occurredAt));
  return (
    <ol className="flex flex-col gap-3" aria-label={t('timeline.title')}>
      {sorted.map((e) => (
        <li key={e.id} className="rounded-lg border border-line bg-surface p-3 text-sm">
          <div className="flex flex-wrap items-center gap-2">
            {e.toStatus ? (
              <span className="inline-flex items-center gap-1">
                {e.fromStatus ? <ServiceStatusBadge status={e.fromStatus} /> : <span className="text-fg-secondary">{t('timeline.created')}</span>}
                {e.fromStatus && <ArrowRight size={14} aria-hidden="true" className="rtl:rotate-180" />}
                {e.fromStatus && <ServiceStatusBadge status={e.toStatus} />}
                {!e.fromStatus && <ServiceStatusBadge status={e.toStatus} />}
              </span>
            ) : (
              <span className="font-medium">{e.freelancerName ? t('timeline.assignedTo', { name: e.freelancerName }) : t(`timeline.kind.${e.kind === 'ASSIGNMENT' ? 'assignment' : 'status'}`)}</span>
            )}
            {showService && <span dir="ltr" className="text-xs text-fg-tertiary">{e.serviceReference}</span>}
          </div>
          <p className="mt-1 text-xs text-fg-secondary">
            <span>{formatDate(e.occurredAt, lng, true)}</span>
            {' · '}
            <span>{e.actorName ? t('timeline.by', { name: e.actorName }) : t('timeline.system')}</span>
          </p>
          {e.reason && (
            <p className="mt-1">
              <span className="text-fg-secondary">{t('timeline.reason')}: </span>
              <span dir="auto">{e.reason}</span>
            </p>
          )}
        </li>
      ))}
    </ol>
  );
}
