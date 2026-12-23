import { useTranslation } from 'react-i18next';
import clsx from 'clsx';

export const SERVICE_STATUSES = [
  'DRAFT', 'WAITING_FOR_DESIGN', 'SUBMITTED', 'PENDING_ACCEPTANCE', 'PENDING_CLIENT_APPROVAL', 'IN_PROGRESS',
  'AWAITING_CLIENT', 'DELIVERED', 'REVISION', 'ON_HOLD', 'COMPLETED', 'CANCELLED',
] as const;
export const PROJECT_STATUSES = ['DRAFT', 'ACTIVE', 'COMPLETED', 'CANCELLED'] as const;

// Full class names so Tailwind finds them (design-system 7.11 tones).
const tones = {
  neutral: 'bg-tone-neutral-bg text-tone-neutral-fg',
  info: 'bg-tone-info-bg text-tone-info-fg',
  warning: 'bg-tone-warning-bg text-tone-warning-fg',
  client: 'bg-tone-client-bg text-tone-client-fg',
  progress: 'bg-tone-progress-bg text-tone-progress-fg',
  revision: 'bg-tone-revision-bg text-tone-revision-fg',
  paused: 'bg-tone-paused-bg text-tone-paused-fg',
  success: 'bg-tone-success-bg text-tone-success-fg',
  danger: 'bg-tone-danger-bg text-tone-danger-fg',
} as const;
type Tone = keyof typeof tones;

const serviceTone: Record<string, Tone> = {
  DRAFT: 'neutral', WAITING_FOR_DESIGN: 'neutral', SUBMITTED: 'info', PENDING_ACCEPTANCE: 'warning',
  PENDING_CLIENT_APPROVAL: 'client', IN_PROGRESS: 'progress', AWAITING_CLIENT: 'client', DELIVERED: 'info',
  REVISION: 'revision', ON_HOLD: 'paused', COMPLETED: 'success', CANCELLED: 'danger',
};
const projectTone: Record<string, Tone> = { DRAFT: 'neutral', ACTIVE: 'progress', COMPLETED: 'success', CANCELLED: 'danger' };

interface Props {
  kind: 'service' | 'project';
  status: string;
  /** Adds the "Hand-over" tag next to PENDING_ACCEPTANCE. */
  handover?: boolean;
}

/** One badge label per status for every role (design-system 7.11). Unknown codes show as they are. */
export function StatusBadge({ kind, status, handover }: Props) {
  const { t } = useTranslation();
  const code = status.toUpperCase();
  const tone = (kind === 'service' ? serviceTone : projectTone)[code] ?? 'neutral';
  return (
    <span className="inline-flex items-center gap-1">
      <span className={clsx('inline-block rounded-full px-2 py-0.5 text-xs font-medium', tones[tone])}>
        {t(`status.${kind}.${code}`, { defaultValue: status })}
      </span>
      {handover && code === 'PENDING_ACCEPTANCE' && (
        <span className="rounded-full bg-tone-info-bg px-2 py-0.5 text-xs text-tone-info-fg">{t('status.handover')}</span>
      )}
    </span>
  );
}
export const ProjectStatusBadge = ({ status }: { status: string }) => <StatusBadge kind="project" status={status} />;
export const ServiceStatusBadge = ({ status, handover }: { status: string; handover?: boolean }) => (
  <StatusBadge kind="service" status={status} handover={handover} />
);
