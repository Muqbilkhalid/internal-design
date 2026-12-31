import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui';
import { SelectField, formatDate } from './ui';

export interface LockFields {
  isLocked?: boolean;
  lockReason?: string | null;
  lockedUntil?: string | null;
  lockedAt?: string | null;
}

/** Reason text from the server's code (`too_many_wrong_codes`); unknown codes show as they are. */
export function useLockReason() {
  const { t, i18n } = useTranslation();
  return (code: string | null | undefined): string => {
    if (!code) return t('userLock.reason.unknown');
    const key = `userLock.reason.${code}`;
    return i18n.exists(key) ? t(key) : code;
  };
}

/** List badge: "Locked until <date time>", the reason as a tooltip. Renders nothing for an unlocked account. */
export function LockBadge({ user }: { user: LockFields }) {
  const { t, i18n } = useTranslation();
  const reason = useLockReason();
  if (!user.isLocked) return null;
  return (
    <span
      title={reason(user.lockReason)}
      className="mt-1 inline-block rounded-full bg-tone-warning-bg px-2 py-0.5 text-xs font-medium text-tone-warning-fg"
    >
      {user.lockedUntil ? t('userLock.badgeUntil', { when: formatDate(user.lockedUntil, i18n.language, true) }) : t('userLock.badge')}
    </span>
  );
}

/** Detail pages: reason, locked at, locked until. Renders nothing for an unlocked account. */
export function LockBlock({ user }: { user: LockFields }) {
  const { t, i18n } = useTranslation();
  const reason = useLockReason();
  if (!user.isLocked) return null;
  return (
    <Card>
      <h2 className="mb-2 font-semibold">{t('userLock.title')}</h2>
      <dl className="flex flex-col gap-1 text-sm">
        <div className="flex gap-4">
          <dt className="w-40 shrink-0 text-fg-secondary">{t('userLock.reasonLabel')}</dt>
          <dd>{reason(user.lockReason)}</dd>
        </div>
        <div className="flex gap-4">
          <dt className="w-40 shrink-0 text-fg-secondary">{t('userLock.lockedAt')}</dt>
          <dd>{formatDate(user.lockedAt, i18n.language, true)}</dd>
        </div>
        <div className="flex gap-4">
          <dt className="w-40 shrink-0 text-fg-secondary">{t('userLock.lockedUntil')}</dt>
          <dd>{formatDate(user.lockedUntil, i18n.language, true)}</dd>
        </div>
      </dl>
    </Card>
  );
}

/** The "Locked" filter of the user lists ('' = all, 'true', 'false'). */
export function LockedFilter({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const { t } = useTranslation();
  return (
    <SelectField label={t('userLock.filter')} value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">{t('admin.all')}</option>
      <option value="true">{t('userLock.filterLocked')}</option>
      <option value="false">{t('userLock.filterNotLocked')}</option>
    </SelectField>
  );
}
