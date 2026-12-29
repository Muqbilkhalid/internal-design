import { api, ApiError, ensureOk, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';
import { tokenStore } from '../../api/tokens';
import { toApiLanguage, toLanguage } from '../../shared/lib/i18n';
import type { Role, SessionUser } from './roles';
import { parseCodeLength } from './validation';
import { roleFromApi } from './roles';

export type AuthTokens = components['schemas']['AuthTokens'];
export type MfaChallenge = components['schemas']['MfaChallenge'];

/** Versions of the documents the user accepts (stored with the consent record). Assumption: 1.0 until legal sets them. */
export const TERMS_VERSION = '1.0';
export const PRIVACY_VERSION = '1.0';

/** Web clients get the refresh token in an HttpOnly cookie, never in the body. */
const CLIENT_TYPE = 'web';

export interface Profile {
  fullName: string;
  language: 'ar' | 'en';
  acceptTerms: boolean;
  acceptPrivacy: boolean;
  marketingOptIn: boolean;
}

/** A sign-in either ends with tokens or, for an admin, asks for the second factor. */
export type SignInOutcome = { kind: 'tokens'; tokens: AuthTokens } | { kind: 'mfa'; challenge: MfaChallenge };

function outcome(body: unknown): SignInOutcome {
  const b = body as Partial<MfaChallenge & AuthTokens>;
  if (b.mfaRequired === true && b.mfaToken) return { kind: 'mfa', challenge: b as MfaChallenge };
  return { kind: 'tokens', tokens: b as AuthTokens };
}

const consentFields = (p?: Profile) => ({
  fullName: p?.fullName.trim() || null,
  preferredLanguage: p ? toApiLanguage(p.language) : null,
  acceptTerms: p?.acceptTerms ?? false,
  acceptPrivacy: p?.acceptPrivacy ?? false,
  termsVersion: TERMS_VERSION,
  privacyVersion: PRIVACY_VERSION,
  marketingOptIn: p?.marketingOptIn ?? false,
});

export async function loginEmail(email: string, password: string): Promise<SignInOutcome> {
  return outcome(unwrap(await api.POST('/api/v1/auth/login/email', { body: { email, password, clientType: CLIENT_TYPE } })));
}

/** Sign-up gives no session: the email must be verified with a code first (P8 M7). */
export async function registerEmail(input: { email: string; password: string; profile: Profile }): Promise<{ email: string }> {
  const { fullName, language, acceptTerms, acceptPrivacy, marketingOptIn } = input.profile;
  const res = unwrap(
    await api.POST('/api/v1/auth/register/email', {
      body: {
        fullName: fullName.trim(),
        email: input.email.trim(),
        password: input.password,
        preferredLanguage: toApiLanguage(language),
        clientType: CLIENT_TYPE,
        acceptTerms,
        acceptPrivacy,
        termsVersion: TERMS_VERSION,
        privacyVersion: PRIVACY_VERSION,
        marketingOptIn,
      },
    }),
  );
  return { email: res.email || input.email.trim() };
}

export async function requestOtp(mobile: string, language: 'ar' | 'en'): Promise<{ codeLength?: number }> {
  const result = await api.POST('/api/v1/auth/otp/request', { body: { mobile, language: toApiLanguage(language) } });
  ensureOk(result);
  return { codeLength: parseCodeLength((result.data as { codeLength?: unknown } | null | undefined)?.codeLength) };
}

/** Without `profile` the API signs an existing user in, and answers 400 (consent keys) for a new number. */
export async function verifyOtp(mobile: string, code: string, profile?: Profile): Promise<SignInOutcome> {
  return outcome(
    unwrap(await api.POST('/api/v1/auth/otp/verify', { body: { mobile, code, clientType: CLIENT_TYPE, ...consentFields(profile) } })),
  );
}

export type ExternalProvider = 'google' | 'apple';

export async function signInExternal(
  provider: ExternalProvider,
  input: { idToken: string; nonce: string },
  profile?: Profile,
): Promise<SignInOutcome> {
  const path = provider === 'google' ? '/api/v1/auth/external/google' : '/api/v1/auth/external/apple';
  return outcome(unwrap(await api.POST(path, { body: { ...input, clientType: CLIENT_TYPE, ...consentFields(profile) } })));
}

/** Sends a new code. The answer holds a NEW `mfaToken` (the old one stops working), the expiry and the resend delay. */
export async function mfaSend(mfaToken: string): Promise<MfaChallenge> {
  return unwrap(await api.POST('/api/v1/auth/mfa/send', { body: { mfaToken, channel: 'email' } }));
}

export async function mfaVerify(mfaToken: string, code: string): Promise<AuthTokens> {
  return unwrap(await api.POST('/api/v1/auth/mfa/verify', { body: { mfaToken, code } }));
}

/**
 * Either the link `token`, or the `email` with the 6-digit `code`. With `signIn` (web client) the API answers
 * with the token pair of a client/freelancer account; otherwise (link, admin) there are no tokens.
 */
export async function verifyEmail(input: { token?: string; email?: string; code?: string; signIn?: boolean }): Promise<AuthTokens | null> {
  const body = unwrap(
    await api.POST('/api/v1/auth/verify-email', {
      body: { token: input.token ?? null, email: input.email ?? null, code: input.code ?? null, ...(input.signIn ? { clientType: CLIENT_TYPE } : {}) },
    }),
  ) as Partial<AuthTokens> | null | undefined;
  return body?.accessToken ? (body as AuthTokens) : null;
}

/** Sign-up email correction: needs the password; the new code goes to `newEmail`. */
export async function changeSignUpEmail(input: { email: string; password: string; newEmail: string }): Promise<void> {
  ensureOk(await api.POST('/api/v1/auth/verify-email/change-email', { body: input }));
}

export async function resendVerification(email: string): Promise<void> {
  ensureOk(await api.POST('/api/v1/auth/verify-email/resend', { body: { email } }));
}

export async function forgotPassword(email: string): Promise<void> {
  ensureOk(await api.POST('/api/v1/auth/password/forgot', { body: { email } }));
}

export async function resetPassword(token: string, newPassword: string): Promise<void> {
  ensureOk(await api.POST('/api/v1/auth/password/reset', { body: { token, newPassword } }));
}

export async function acceptInvitation(input: {
  token: string;
  password: string;
  acceptTerms: boolean;
  acceptPrivacy: boolean;
}): Promise<SignInOutcome> {
  return outcome(
    unwrap(
      await api.POST('/api/v1/auth/invitations/accept', {
        body: { ...input, clientType: CLIENT_TYPE, termsVersion: TERMS_VERSION, privacyVersion: PRIVACY_VERSION },
      }),
    ),
  );
}

export async function loadMe(): Promise<SessionUser> {
  const me = unwrap(await api.GET('/api/v1/me'));
  const role: Role | null = roleFromApi(me.roles);
  if (!role) throw new ApiError(403, { code: 'forbidden', status: 403, title: 'No supported role' });
  return { role, id: me.id, name: me.fullName, email: me.email, emailVerified: me.emailVerified, language: toLanguage(me.preferredLanguage) };
}

/** Revokes the refresh-token family (the cookie is sent and cleared by the API) and forgets the access token. */
export async function logout(): Promise<void> {
  tokenStore.clear();
  try {
    await api.POST('/api/v1/auth/logout', { body: {} as never });
  } catch {
    /* offline: the access token is dropped locally anyway */
  }
}
