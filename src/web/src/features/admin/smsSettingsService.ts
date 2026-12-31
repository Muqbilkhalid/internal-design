import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';

type S = components['schemas'];
export type SmsSettingsView = S['SmsSettingsView'];
export type SmsTestResult = S['SmsTestResult'];

export const PROVIDERS = ['Msegat', 'Dev'] as const;

/** The editable fields, as the form keeps them (numbers as text while typing). */
export interface SmsDraft {
  provider: string;
  senderName: string;
  otpTemplateAr: string;
  otpTemplateEn: string;
  otpCodeLength: string;
  wrongTriesPerCode: string;
  failedCodesBeforeLock: string;
  lockMinutes: string;
  supportEmail: string;
}
export const DRAFT_FIELDS = [
  'provider',
  'senderName',
  'otpTemplateAr',
  'otpTemplateEn',
  'otpCodeLength',
  'wrongTriesPerCode',
  'failedCodesBeforeLock',
  'lockMinutes',
  'supportEmail',
] as const;

export const toDraft = (v: SmsSettingsView): SmsDraft => ({
  provider: v.provider,
  senderName: v.senderName,
  otpTemplateAr: v.otpTemplateAr,
  otpTemplateEn: v.otpTemplateEn,
  otpCodeLength: String(v.otpCodeLength),
  wrongTriesPerCode: String(v.wrongTriesPerCode),
  failedCodesBeforeLock: String(v.failedCodesBeforeLock),
  lockMinutes: String(v.lockMinutes),
  supportEmail: v.supportEmail,
});

export async function getSmsSettings(): Promise<SmsSettingsView> {
  return unwrap(await api.GET('/api/v1/admin/settings/sms'));
}

/** PUT replaces the settings; `version` is the one from the last GET (409 `concurrency_conflict` when stale). */
export async function saveSmsSettings(d: SmsDraft, version: number): Promise<SmsSettingsView> {
  return unwrap(
    await api.PUT('/api/v1/admin/settings/sms', {
      body: {
        provider: d.provider,
        senderName: d.senderName.trim(),
        otpTemplateAr: d.otpTemplateAr,
        otpTemplateEn: d.otpTemplateEn,
        otpCodeLength: Number(d.otpCodeLength),
        wrongTriesPerCode: Number(d.wrongTriesPerCode),
        failedCodesBeforeLock: Number(d.failedCodesBeforeLock),
        lockMinutes: Number(d.lockMinutes),
        supportEmail: d.supportEmail.trim(),
        version,
      },
    }),
  );
}

export async function sendTestSms(phone: string, language: 'AR' | 'EN'): Promise<SmsTestResult> {
  return unwrap(await api.POST('/api/v1/admin/settings/sms/test', { body: { phone: phone.trim(), language } }));
}

/** A sample code of the chosen length (1234, 123456, ...) for the live preview. */
export function sampleCode(length: number): string {
  const n = Number.isInteger(length) && length >= 1 && length <= 12 ? length : 4;
  return '1234567890123'.slice(0, n);
}

/** The template as the user will read it; `{minutes}` (optional) shows a sample too. */
export const renderTemplate = (template: string, length: number): string =>
  template.split('{code}').join(sampleCode(length)).split('{minutes}').join('5');
