// Shared helpers for the B1 browser checks (docs/testing/playwright-howto.md).
// No secrets here: the admin password comes from PW_ADMIN_PASSWORD, test accounts get random passwords in memory only.
import { test as base, expect, request } from '@playwright/test';
import type { APIRequestContext, Locator, Page } from '@playwright/test';
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import path from 'node:path';

export { expect };
export type Lang = 'ar' | 'en';

export const API_URL = (process.env.PW_API_URL ?? 'http://localhost:5189').replace(/\/$/, '');
export const ADMIN_EMAIL = process.env.PW_ADMIN_EMAIL ?? 'admin@dsr.local';
const OUTBOX = process.env.PW_OUTBOX_DIR ?? path.join(process.env.LOCALAPPDATA ?? '', 'Platform', 'dev-outbox');
const LANGUAGE_KEY = 'masar.lang';

// ---------------------------------------------------------------- texts (same JSON files as the app) --------------
const locales: Record<Lang, unknown> = {
  ar: JSON.parse(readFileSync(path.join(process.cwd(), 'src', 'locales', 'ar', 'common.json'), 'utf8')) as unknown,
  en: JSON.parse(readFileSync(path.join(process.cwd(), 'src', 'locales', 'en', 'common.json'), 'utf8')) as unknown,
};

/** Text of a locale key in the given language, with `{{name}}` values filled in (kept as a regex-safe string). */
export function tr(lng: Lang, key: string, vars: Record<string, string | number> = {}): string {
  let node: unknown = locales[lng];
  for (const part of key.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== 'string') throw new Error(`Missing locale key ${lng}:${key}`);
  return node.replace(/\{\{(\w+)\}\}/g, (_, n: string) => String(vars[n] ?? ''));
}

// ---------------------------------------------------------------- fixtures ----------------------------------------
export const test = base.extend<{ lng: Lang }>({
  lng: async ({}, use, testInfo) => { // eslint-disable-line no-empty-pattern
    await use(testInfo.project.name === 'en' ? 'en' : 'ar');
  },
  // The language is the user's pick on this device (localStorage), set before any page script runs. It is marked
  // as not yet saved, so it wins over the account's language and is saved to it (P3M7-1: the last pick wins).
  context: async ({ context, lng }, use) => {
    await context.addInitScript(([key, value]) => {
      try {
        localStorage.setItem(key, value);
        localStorage.setItem('masar.lang.unsaved', value);
      } catch { /* storage blocked */ }
    }, [LANGUAGE_KEY, lng]);
    await use(context);
  },
});

/** Opens a path and checks `<html lang dir>` follows the project language (rtl for ar, ltr for en). */
export async function go(page: Page, lng: Lang, url: string): Promise<void> {
  await page.goto(url);
  await expectDir(page, lng);
}
export async function expectDir(page: Page, lng: Lang): Promise<void> {
  const html = page.locator('html');
  await expect(html).toHaveAttribute('dir', lng === 'ar' ? 'rtl' : 'ltr');
  await expect(html).toHaveAttribute('lang', lng);
}
/** No raw translation key (e.g. `auth.signInTitle`) and no Arabic-Indic digits are visible on the page. */
export async function expectCleanText(page: Page): Promise<void> {
  const text = await page.locator('body').innerText();
  expect(text, 'untranslated key visible').not.toMatch(/\b(auth|admin|account|errors|fieldErrors|states|nav|home)\.[a-zA-Z_]+(\.[a-zA-Z_]+)*\b/);
  expect(text, 'Arabic-Indic digits visible').not.toMatch(/[٠-٩]/);
}

// ---------------------------------------------------------------- run ids and accounts ----------------------------
const RUN = Date.now().toString(36).slice(-5);
let counter = 0;
const rnd = (n: number) => Array.from({ length: n }, () => Math.floor(Math.random() * 10)).join('');
/** Unique QA account: `qa-p3m7-<tag>-<run>-<n>@dsr.local`. */
export function qaEmail(tag: string): string { return `qa-p3m7-${tag}-${RUN}-${++counter}@dsr.local`; }
export function qaMobile(): string { return `05${rnd(8)}`; }
export function e164(mobile: string): string { return `+966${mobile.replace(/^0/, '')}`; }
export function qaPassword(): string { return `Pw!${rnd(4)}${Math.random().toString(36).slice(2, 10)}Zz9`; }

// ---------------------------------------------------------------- dev outbox ---------------------------------------
export interface OutboxMail { template: string; data: Record<string, string>; subject?: string }

function readMessages(kind: 'email' | 'sms', needle: string, since: number): OutboxMail[] {
  const dir = path.join(OUTBOX, kind);
  if (!existsSync(dir)) return [];
  return readdirSync(dir)
    .filter((f) => f.endsWith('.json') && f.toLowerCase().includes(needle.toLowerCase()))
    .map((f) => path.join(dir, f))
    .filter((f) => statSync(f).mtimeMs >= since)
    .sort()
    .reverse()
    .map((f) => {
      const raw = JSON.parse(readFileSync(f, 'utf8')) as Record<string, unknown>;
      const pick = (k: string) => raw[k] ?? raw[k.charAt(0).toLowerCase() + k.slice(1)];
      return { template: String(pick('Template') ?? ''), data: (pick('Data') ?? {}) as Record<string, string>, subject: pick('Subject') as string | undefined };
    });
}
/** Newest outbox message to `to` with `template`, written since `since` (ms). Polls up to ~20 s. SMS match on the last 9 digits. */
export async function outbox(to: string, template: string, since: number, kind: 'email' | 'sms' = 'email'): Promise<OutboxMail> {
  const needle = kind === 'sms' ? to.replace(/\D/g, '').slice(-9) : to;
  for (let i = 0; i < 50; i++) {
    const hit = readMessages(kind, needle, since - 1500).find((m) => m.template === template);
    if (hit) return hit;
    await new Promise((r) => setTimeout(r, 400));
  }
  throw new Error(`No ${kind} "${template}" for ${to} in ${OUTBOX}`);
}

// ---------------------------------------------------------------- API calls (seeding and checks, not the screens) ---
let ctx: APIRequestContext | undefined;
export async function api(): Promise<APIRequestContext> {
  return (ctx ??= await request.newContext({ baseURL: API_URL }));
}
export interface ApiResult { status: number; json: any } // eslint-disable-line @typescript-eslint/no-explicit-any
export async function call(method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE', url: string, body?: unknown, token?: string): Promise<ApiResult> {
  const r = await (await api()).fetch(url, {
    method,
    data: body === undefined ? undefined : body,
    headers: token ? { Authorization: `Bearer ${token}` } : undefined,
  });
  const text = await r.text();
  let json: unknown = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: r.status(), json };
}

/** Password sign-in through the API with the admin MFA step done from the outbox. `mobile` clientType returns the tokens in the body. */
export async function signInApi(email: string, password: string): Promise<string> {
  const since = Date.now();
  const r = await call('POST', '/api/v1/auth/login/email', { email, password, clientType: 'mobile' });
  if (r.status !== 200) throw new Error(`Sign-in of ${email} failed: ${r.status}`);
  if (r.json?.mfaRequired) {
    const mail = await outbox(email, 'admin-mfa', since);
    const v = await call('POST', '/api/v1/auth/mfa/verify', { mfaToken: r.json.mfaToken, code: mail.data.code });
    if (v.status !== 200) throw new Error(`MFA of ${email} failed: ${v.status}`);
    return v.json.accessToken as string;
  }
  return r.json.accessToken as string;
}

let adminCache: { token: string; at: number } | undefined;
/** Access token of the seeded admin (PW_ADMIN_PASSWORD required), cached for 10 minutes. */
export async function adminToken(): Promise<string> {
  const pw = process.env.PW_ADMIN_PASSWORD;
  if (!pw) throw new Error('Set PW_ADMIN_PASSWORD (and PW_ADMIN_EMAIL if not admin@dsr.local). See docs/testing/playwright-howto.md');
  if (!adminCache || Date.now() - adminCache.at > 10 * 60_000) adminCache = { token: await signInApi(ADMIN_EMAIL, pw), at: Date.now() };
  return adminCache.token;
}
export const adminPassword = (): string => process.env.PW_ADMIN_PASSWORD ?? '';

export interface Catalog { id: string; code: string; type: 'Design' | 'Implementation' }
export async function activeServices(): Promise<Catalog[]> {
  return (await call('GET', '/api/v1/catalog/services')).json as Catalog[];
}
export async function cityIds(): Promise<string[]> {
  return ((await call('GET', '/api/v1/lookups/cities')).json as { id: string }[]).map((c) => c.id);
}

export interface Person { id: string; email: string; password: string; mobile?: string; name: string; token?: string }

/** Matches the "Resend in N s" countdown text in the project language. */
export const resendRe = (lng: Lang): RegExp => new RegExp(tr(lng, 'auth.resendIn', { seconds: '@@' }).replace(/[.*+?^${}()|[\]\\]/g, '\\$&').replace('@@', '\\d+'));
const consents = { acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' };

/**
 * P8 M7: an email sign-up has no session until the email is verified. Registers, reads the 6-digit code from the
 * outbox (dev outbox / staging test-support) and verifies it with `clientType` mobile, which answers with the tokens.
 * `body` is the sign-up request; returns the access token. Fails when the sign-up is not answered with 201.
 */
export async function registerVerified(body: Record<string, unknown>): Promise<string> {
  const since = Date.now();
  const r = await (await api()).post('/api/v1/auth/register/email', { data: body });
  if (r.status() !== 201) throw new Error(`register ${String(body.email)}: ${r.status()}`);
  const code = (await outbox(String(body.email), 'email-verification', since)).data.code;
  const v = await (await api()).post('/api/v1/auth/verify-email', { data: { email: body.email, code, clientType: 'mobile' } });
  if (v.status() !== 200) throw new Error(`verify ${String(body.email)}: ${v.status()}`);
  return ((await v.json()) as { accessToken: string }).accessToken;
}

/** An email sign-up that is NOT verified yet (no session): for the verification-gate and code checks. */
export async function registerUnverified(tag: string, lng: Lang): Promise<Person> {
  const email = qaEmail(tag), password = qaPassword(), name = `QA P3M7 ${tag}`;
  const r = await call('POST', '/api/v1/auth/register/email', { fullName: name, email, password, preferredLanguage: lng.toUpperCase(), clientType: 'web', ...consents, marketingOptIn: false });
  if (r.status !== 201) throw new Error(`register ${tag}: ${r.status}`);
  return { id: '', email, password, name };
}

export async function registerClient(tag: string, lng: Lang): Promise<Person> {
  const email = qaEmail(tag), password = qaPassword(), name = `QA P3M7 ${tag}`;
  const accessToken = await registerVerified({ fullName: name, email, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', ...consents, marketingOptIn: false });
  const me = await call('GET', '/api/v1/me', undefined, accessToken);
  return { id: me.json.id as string, email, password, name };
}

/** Admin creates a freelancer (Designer, with one design service and one city); `accept` also completes the invitation. */
export async function createFreelancer(tag: string, lng: Lang, accept = true, displayName?: string): Promise<Person> {
  const email = qaEmail(tag), mobile = qaMobile(), password = qaPassword(), name = displayName ?? `QA P3M7 ${tag}`;
  const services = await activeServices();
  const design = services.find((s) => s.type === 'Design');
  const since = Date.now();
  const r = await call('POST', '/api/v1/admin/freelancers', {
    fullName: name, email, mobile: e164(mobile), preferredLanguage: lng.toUpperCase(), bio: 'QA bio',
    cityIds: (await cityIds()).slice(0, 1), workRoles: ['Designer'], serviceIds: design ? [design.id] : [],
  }, await adminToken());
  if (r.status !== 201) throw new Error(`create freelancer ${tag}: ${r.status} ${JSON.stringify(r.json)}`);
  const token = (await outbox(email, 'invitation', since)).data.token;
  if (accept) {
    const a = await call('POST', '/api/v1/auth/invitations/accept', { token, password, clientType: 'mobile', ...consents });
    if (a.status !== 200 && a.status !== 201) throw new Error(`accept invitation ${tag}: ${a.status}`);
  }
  return { id: r.json.id as string, email, password, mobile, name, token };
}

/** Admin invites another admin and the invitation is accepted through the API (no MFA step is done here). */
export async function createAdmin(tag: string, lng: Lang, accept = true): Promise<Person> {
  const email = qaEmail(tag), password = qaPassword(), name = `QA P3M7 ${tag}`;
  const since = Date.now();
  const r = await call('POST', '/api/v1/admin/admins', { fullName: name, email, mobile: null, preferredLanguage: lng.toUpperCase() }, await adminToken());
  if (r.status !== 201) throw new Error(`invite admin ${tag}: ${r.status} ${JSON.stringify(r.json)}`);
  const token = (await outbox(email, 'invitation', since)).data.token;
  if (accept) {
    const a = await call('POST', '/api/v1/auth/invitations/accept', { token, password, clientType: 'mobile', ...consents });
    if (a.status >= 300 && !a.json?.mfaRequired) throw new Error(`accept admin invitation ${tag}: ${a.status}`);
  }
  return { id: r.json.id as string, email, password, name, token };
}
/** Status change through the API: kind is freelancers, admins or clients; action deactivate or reactivate. */
export async function setStatus(kind: 'freelancers' | 'admins' | 'clients', id: string, action: 'deactivate' | 'reactivate', reason?: string): Promise<number> {
  return (await call('POST', `/api/v1/admin/${kind}/${id}/${action}`, { reason: reason ?? null }, await adminToken())).status;
}
export interface Named { id: string; nameAr: string; nameEn: string }
export const nameOf = (x: Named, lng: Lang): string => (lng === 'ar' ? x.nameAr : x.nameEn);
export async function serviceList(): Promise<(Catalog & Named)[]> {
  return (await call('GET', '/api/v1/catalog/services')).json as (Catalog & Named)[];
}
export async function cityList(): Promise<Named[]> {
  return (await call('GET', '/api/v1/lookups/cities')).json as Named[];
}

// ---------------------------------------------------------------- screens ---------------------------------------
/** Fills the sign-in form and submits; the caller checks the result. */
export async function signInUi(page: Page, lng: Lang, email: string, password: string): Promise<void> {
  await go(page, lng, '/auth/sign-in');
  await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
  await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(password);
  await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click();
}
/** Admin sign-in through the screens: password, then the MFA code read from the outbox. */
export async function adminSignInUi(page: Page, lng: Lang): Promise<void> {
  const since = Date.now();
  await signInUi(page, lng, ADMIN_EMAIL, adminPassword());
  await expect(page).toHaveURL(/\/auth\/mfa/);
  const mail = await outbox(ADMIN_EMAIL, 'admin-mfa', since);
  await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(mail.data.code);
  await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
  await expect(page).toHaveURL(/\/admin/);
}
/**
 * Signs in without the form: the API call goes through the web origin so the refresh cookie (`rt`) lands in the
 * browser; the app then restores the session on load. For an admin the MFA code comes from the outbox.
 */
export async function signInCookie(page: Page, email: string, password: string): Promise<string | undefined> {
  const since = Date.now();
  const r = await page.request.post('/api/v1/auth/login/email', { data: { email, password, clientType: 'web' } });
  expect(r.status()).toBe(200);
  const body = (await r.json()) as { mfaRequired?: boolean; mfaToken?: string };
  if (body.mfaRequired) {
    const mail = await outbox(email, 'admin-mfa', since);
    const v = await page.request.post('/api/v1/auth/mfa/verify', { data: { mfaToken: body.mfaToken, code: mail.data.code } });
    expect(v.status()).toBe(200);
    return ((await v.json()) as { accessToken?: string }).accessToken;
  }
  return (body as { accessToken?: string }).accessToken;
}
export async function adminCookieSignIn(page: Page): Promise<void> {
  const token = await signInCookie(page, ADMIN_EMAIL, adminPassword());
  // The app applies the account's saved language when a session is restored (P3M7-1), so the test admin's
  // account language follows the project language; otherwise the Arabic runs would show English.
  const lang = test.info().project.name === 'en' ? 'EN' : 'AR';
  const r = await page.request.patch('/api/v1/me', { data: { preferredLanguage: lang }, headers: { Authorization: `Bearer ${token}` } });
  expect(r.status(), 'set the admin account language').toBeLessThan(300);
}

export const button = (page: Page, lng: Lang, key: string, vars?: Record<string, string | number>): Locator =>
  page.getByRole('button', { name: tr(lng, key, vars), exact: true });
export const dialog = (page: Page): Locator => page.getByRole('dialog');
export const fieldError = (page: Page, text: string): Locator => page.getByText(text, { exact: true });
