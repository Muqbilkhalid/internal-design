import { api, ensureOk, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';
import { toApiLanguage, toLanguage } from '../../shared/lib/i18n';
import type { Language } from '../../shared/lib/i18n';
import { parseCodeLength } from '../auth/validation';

export type LoginMethods = components['schemas']['LoginMethodsResponse'];
export type PersonalDataExport = components['schemas']['PersonalDataExport'];
export type Provider = 'google' | 'apple';

/** What the user proves to the API before a sensitive action (G9). */
export type ReauthProof =
  | { kind: 'password'; password: string }
  | { kind: 'otp'; code: string }
  | { kind: 'provider'; provider: Provider; idToken: string; nonce: string };

const reauthHeader = (token: string) => ({ 'X-Reauth-Token': token });

export async function updateProfile(input: { fullName: string; language: Language }): Promise<{ fullName: string; language: Language }> {
  const me = unwrap(
    await api.PATCH('/api/v1/me', { body: { fullName: input.fullName.trim(), preferredLanguage: toApiLanguage(input.language) } }),
  );
  return { fullName: me.fullName, language: toLanguage(me.preferredLanguage) };
}

export async function loadLogins(): Promise<LoginMethods> {
  return unwrap(await api.GET('/api/v1/me/logins'));
}

/** Returns a short-lived token (5 min) that sensitive calls send as X-Reauth-Token. */
export async function reauth(proof: ReauthProof): Promise<string> {
  const body = {
    password: proof.kind === 'password' ? proof.password : null,
    otpCode: proof.kind === 'otp' ? proof.code : null,
    provider: proof.kind === 'provider' ? proof.provider : null,
    idToken: proof.kind === 'provider' ? proof.idToken : null,
    nonce: proof.kind === 'provider' ? proof.nonce : null,
  };
  return unwrap(await api.POST('/api/v1/me/reauth', { body })).reauthToken;
}

/** Sends a code by SMS to the confirmed mobile (for accounts that can prove themselves that way). */
export async function requestReauthOtp(): Promise<{ codeLength?: number }> {
  const res = unwrap(await api.POST('/api/v1/me/reauth/otp'));
  return { codeLength: parseCodeLength((res as { codeLength?: unknown } | null)?.codeLength) };
}

export async function linkLogin(provider: Provider, input: { idToken: string; nonce: string }, reauthToken?: string): Promise<LoginMethods> {
  return unwrap(
    await api.POST('/api/v1/me/logins/{provider}', {
      params: { path: { provider }, header: reauthToken ? reauthHeader(reauthToken) : {} },
      body: input,
    }),
  );
}

export async function unlinkLogin(provider: Provider, reauthToken: string): Promise<void> {
  ensureOk(await api.DELETE('/api/v1/me/logins/{provider}', { params: { path: { provider }, header: reauthHeader(reauthToken) } }));
}

export async function deleteAccount(reauthToken: string): Promise<void> {
  ensureOk(await api.DELETE('/api/v1/me', { params: { header: reauthHeader(reauthToken) } }));
}

export async function exportData(): Promise<PersonalDataExport> {
  return unwrap(await api.GET('/api/v1/me/export'));
}

/** Saves the export as a JSON file in the browser. */
export function downloadJson(data: unknown, filename: string): void {
  const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
