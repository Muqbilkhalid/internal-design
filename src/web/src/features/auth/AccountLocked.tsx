import type { ReactNode } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { errorMessage } from '../../shared/lib/errors';
import { INTL_LOCALE, toLanguage } from '../../shared/lib/i18n';

/** True for 403 `account_locked` (too many wrong codes; p11). */
export const isAccountLocked = (e: unknown): e is ApiError => e instanceof ApiError && e.status === 403 && e.code === 'account_locked';

/** Local date and time, Western digits; '' when the value is missing or not a date. */
function localDateTime(iso: string | null | undefined, lng: string): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  return new Intl.DateTimeFormat(INTL_LOCALE[toLanguage(lng)], { dateStyle: 'medium', timeStyle: 'short' }).format(d);
}

/**
 * Shared "Account locked" message: contact support (mailto link) and, when the API says so, until when.
 * Both extras are optional: without them the plain message is shown.
 */
export function AccountLockedMessage({ lockedUntil, supportEmail }: { lockedUntil?: string | null; supportEmail?: string | null }) {
  const { t, i18n } = useTranslation();
  const when = localDateTime(lockedUntil, i18n.language);
  const email = supportEmail?.trim();
  return (
    <div className="flex flex-col gap-1" data-testid="account-locked">
      <p className="font-medium">{t('accountLocked.message')}</p>
      {when && <p>{t('accountLocked.until', { when })}</p>}
      {email && (
        <p>
          {t('accountLocked.contact')}{' '}
          <a className="underline" dir="ltr" href={`mailto:${email}`}>
            {email}
          </a>
        </p>
      )}
    </div>
  );
}

/** The sign-in flows' error: the rich locked message for `account_locked`, the usual text for anything else. */
export function authError(e: unknown, t: TFunction): ReactNode {
  if (isAccountLocked(e)) {
    const p = e.problem as { lockedUntil?: string | null; supportEmail?: string | null } | null;
    return <AccountLockedMessage lockedUntil={p?.lockedUntil} supportEmail={p?.supportEmail} />;
  }
  return errorMessage(e, t);
}

/** 400 `otp_attempts_exceeded`: the code is used up, a new one is needed. */
export const isAttemptsExceeded = (e: unknown): boolean => e instanceof ApiError && e.code === 'otp_attempts_exceeded';
