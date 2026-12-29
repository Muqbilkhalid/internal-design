import type { TFunction } from 'i18next';
import { z } from 'zod';

/** Same rules as the server (PasswordRules, SaudiMobile, sign-up validation) so errors show before sending. */

export function normalizeSaudiMobile(input: string): string | null {
  const latin = input.replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660)).replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x06f0));
  if (/[^\d\s\-().+]/.test(latin)) return null;
  let n = latin.replace(/[\s\-().+]/g, '');
  if (n.startsWith('00966')) n = n.slice(5);
  else if (n.startsWith('966')) n = n.slice(3);
  else if (n.startsWith('05')) n = n.slice(1);
  return /^5\d{8}$/.test(n) ? `+966${n}` : null;
}

export const emailRule = (t: TFunction) =>
  z.string().trim().min(1, t('auth.validation.emailRequired')).pipe(z.email(t('auth.validation.emailInvalid')));

export const newPasswordRule = (t: TFunction) =>
  z
    .string()
    .min(8, t('fieldErrors.too_short'))
    .max(128, t('fieldErrors.too_long'))
    .refine((v) => /\p{L}/u.test(v), t('fieldErrors.needs_letter'))
    .refine((v) => /\p{Nd}/u.test(v), t('fieldErrors.needs_digit'));

export const fullNameRule = (t: TFunction) =>
  z.string().trim().min(1, t('auth.validation.nameRequired')).max(200, t('fieldErrors.too_long'));

export const mobileRule = (t: TFunction) => z.string().refine((v) => normalizeSaudiMobile(v) !== null, t('fieldErrors.invalid_saudi_mobile'));

export const codeRule = (t: TFunction) => z.string().trim().regex(/^\d{6}$/, t('auth.validation.codeInvalid'));

/** Phone-OTP code: exactly `length` digits when the API told us (4–8), otherwise 4–8 digits. */
export const otpCodeRule = (t: TFunction, length?: number) =>
  z
    .string()
    .trim()
    .regex(length ? new RegExp(`^\\d{${length}}$`) : /^\d{4,8}$/, length ? t('auth.validation.otpCodeLength', { length }) : t('auth.validation.otpCodeAny'));

/** Reads `codeLength` from an OTP-request answer; anything outside 4–8 (or missing, from an old API) gives undefined. */
export function parseCodeLength(value: unknown): number | undefined {
  const n = typeof value === 'string' ? Number(value) : value;
  return typeof n === 'number' && Number.isInteger(n) && n >= 4 && n <= 8 ? n : undefined;
}

export const mustAccept = (t: TFunction) => z.boolean().refine((v) => v, t('fieldErrors.required'));
