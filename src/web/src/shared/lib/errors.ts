import type { TFunction } from 'i18next';
import type { FieldValues, Path, UseFormSetError } from 'react-hook-form';
import { ApiError } from '../../api/client';
import i18n from './i18n';

/**
 * Message for any failure, from the Problem Details `code` (locales `errors.<code>`).
 * Falls back to the HTTP status, then to a generic text. Network failures get their own text.
 */
export function errorMessage(e: unknown, t: TFunction): string {
  if (e instanceof ApiError) {
    if (e.code && i18n.exists(`errors.${e.code}`)) return t(`errors.${e.code}`);
    if (e.status === 429) return t('errors.rate_limited');
    if (e.status === 401) return t('errors.unauthenticated');
    if (e.status === 403) return t('errors.forbidden');
    return t('errors.generic');
  }
  if (e instanceof TypeError) return t('errors.network');
  return t('errors.generic');
}

/** Like `errorMessage`, but for an admin creating an account for someone else: "sign in instead" would be wrong advice (UAT-03). */
export function adminErrorMessage(e: unknown, t: TFunction): string {
  if (e instanceof ApiError && e.code === 'email_already_registered') return t('errors.admin_email_already_registered');
  return errorMessage(e, t);
}

/** Text for one server field code (`required`, `too_short`, `needs_digit`, ...). */
export function fieldMessage(code: string, t: TFunction): string {
  return i18n.exists(`fieldErrors.${code}`) ? t(`fieldErrors.${code}`) : t('fieldErrors.invalid');
}

/**
 * Puts the server's field errors (400 `validation_failed`, keys in any casing) on the matching form
 * fields. Returns true when at least one was placed; otherwise the caller shows `errorMessage`.
 */
export function applyFieldErrors<T extends FieldValues>(
  e: unknown,
  setError: UseFormSetError<T>,
  fields: readonly Path<T>[],
  t: TFunction,
): boolean {
  if (!(e instanceof ApiError) || e.status !== 400) return false;
  let placed = false;
  for (const [key, codes] of Object.entries(e.fieldErrors)) {
    const field = fields.find((f) => f.toLowerCase() === key.toLowerCase());
    if (field && codes.length > 0) {
      setError(field, { type: 'server', message: fieldMessage(codes[0], t) });
      placed = true;
    }
  }
  return placed;
}

/**
 * Same as `applyFieldErrors` for forms that keep their own state: returns the messages by field name
 * (matched to `fields` ignoring case), or null when the answer has no field errors.
 */
export function fieldMessages(e: unknown, t: TFunction, fields: readonly string[]): Record<string, string> | null {
  if (!(e instanceof ApiError) || e.status !== 400) return null;
  const out: Record<string, string> = {};
  for (const [key, codes] of Object.entries(e.fieldErrors)) {
    const field = fields.find((f) => f.toLowerCase() === key.toLowerCase());
    if (field && codes.length > 0) out[field] = fieldMessage(codes[0], t);
  }
  return Object.keys(out).length > 0 ? out : null;
}

/** True when the server asks for the first-time profile (name and consent) of a new account. */
export function needsProfile(e: unknown): boolean {
  if (!(e instanceof ApiError) || e.status !== 400) return false;
  return Object.keys(e.fieldErrors).some((k) => ['acceptterms', 'acceptprivacy', 'fullname'].includes(k.toLowerCase()));
}
