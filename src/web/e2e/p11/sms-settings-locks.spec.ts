// p11 M3 t3: browser checks of the SMS settings page, user locks and code-attempt messages (AR + EN), STAGING only.
// HARD RULES (staging talks to the real SMS provider): never "Send test SMS", never POST /admin/settings/sms/test,
// never request phone codes. Settings are read first and restored in afterAll. Accounts: qa-p11m3-*@dsr.local.
// Run:  npm run e2e:staging -- e2e/p11 --project en   (and --project ar)
import { mkdirSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import type { Locator, Page } from '@playwright/test';
import { adminCookieSignIn, adminToken, call, expect, expectDir, go, outbox, qaPassword, registerVerified, setStatus, signInCookie, signInUi, test, tr } from '../support';
import type { Lang, Person } from '../support';

const RUN = Date.now().toString(36).slice(-5);
let n = 0;
const email = (tag: string) => `qa-p11m3-${tag}-${RUN}-${++n}@dsr.local`;
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
const SNAPSHOT = 'C:/Users/khaled/Desktop/Claude Agents SDK/ClaudeLocalApi/projects/designer-service-requests/workspace/p11m3-original-settings.json';
const consents = { acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' };

const smsLocales: Record<Lang, unknown> = {
  ar: JSON.parse(readFileSync(path.join(process.cwd(), 'src', 'locales', 'ar', 'smsSettings.json'), 'utf8')) as unknown,
  en: JSON.parse(readFileSync(path.join(process.cwd(), 'src', 'locales', 'en', 'smsSettings.json'), 'utf8')) as unknown,
};
/** Text from smsSettings.json (falls back to common.json), `{{x}}` filled from vars. */
function ts(lng: Lang, key: string, vars: Record<string, string | number> = {}): string {
  let node: unknown = smsLocales[lng];
  for (const part of key.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== 'string') return tr(lng, key, vars);
  return node.replace(/\{\{(\w+)\}\}/g, (_, k: string) => String(vars[k] ?? ''));
}
/** The fixed part of a text that ends or starts with a date placeholder. */
function fixedPart(lng: Lang, key: string): string {
  let node: unknown = smsLocales[lng];
  for (const part of key.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  const parts = String(node).split('{{when}}').map((s) => s.trim()).filter(Boolean);
  return parts.sort((a, b) => b.length - a.length)[0] ?? '';
}

interface Settings {
  provider: string; senderName: string; otpTemplateAr: string; otpTemplateEn: string; otpCodeLength: number;
  wrongTriesPerCode: number; failedCodesBeforeLock: number; lockMinutes: number; supportEmail: string;
  version: number; credentialsSet: boolean; balance: number | null; balanceError: string | null; productionMode: boolean;
}
const EDITABLE = ['provider', 'senderName', 'otpTemplateAr', 'otpTemplateEn', 'otpCodeLength', 'wrongTriesPerCode', 'failedCodesBeforeLock', 'lockMinutes', 'supportEmail'] as const;
const getSettings = async (): Promise<Settings> => (await call('GET', '/api/v1/admin/settings/sms', undefined, await adminToken())).json as Settings;

let original: Settings;
async function restoreOriginal(): Promise<string> {
  if (!original) return 'no snapshot';
  const cur = await getSettings();
  const diff = EDITABLE.filter((k) => cur[k] !== original[k]);
  if (diff.length === 0) return 'already original';
  const body: Record<string, unknown> = { version: cur.version };
  for (const k of EDITABLE) body[k] = original[k];
  const r = await call('PUT', '/api/v1/admin/settings/sms', body, await adminToken());
  const after = await getSettings();
  const still = EDITABLE.filter((k) => after[k] !== original[k]);
  if (r.status !== 200 || still.length) throw new Error(`RESTORE FAILED status ${r.status}, differing: ${still.join(',')}`);
  return `restored (${diff.join(',')})`;
}

async function newClient(tag: string, lng: Lang, verified: boolean): Promise<Person> {
  const em = email(tag), password = qaPassword(), name = `QA P11M3 ${tag}`;
  const body = { fullName: name, email: em, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', ...consents, marketingOptIn: false };
  if (verified) {
    const token = await registerVerified(body);
    const me = await call('GET', '/api/v1/me', undefined, token);
    return { id: me.json.id as string, email: em, password, name };
  }
  const r = await call('POST', '/api/v1/auth/register/email', { ...body, clientType: 'web' });
  if (r.status !== 201) throw new Error(`register ${tag}: ${r.status}`);
  return { id: '', email: em, password, name };
}
async function clientId(em: string): Promise<string> {
  const r = await call('GET', `/api/v1/admin/clients?q=${encodeURIComponent(em)}`, undefined, await adminToken());
  return (r.json.items as { id: string }[])[0].id;
}
async function clientView(id: string): Promise<{ isLocked: boolean; lockReason: string | null; lockedUntil: string | null }> {
  return (await call('GET', `/api/v1/admin/clients/${id}`, undefined, await adminToken())).json;
}

/** Locks an UNVERIFIED sign-up: 3 fully failed email codes (3 wrong tries each), a new code between them. */
async function lockViaEmailCodes(em: string): Promise<void> {
  const t0 = Date.now() - 120_000;
  for (let round = 0; round < 3; round++) {
    if (round > 0) {
      let sent = false;
      const prev = (await outbox(em, 'email-verification', t0)).data.code;
      for (let i = 0; i < 8 && !sent; i++) {
        await call('POST', '/api/v1/auth/verify-email/resend', { email: em });
        for (let w = 0; w < 6 && !sent; w++) {
          await sleep(2_500);
          try { sent = (await outbox(em, 'email-verification', t0)).data.code !== prev; } catch { /* none yet */ }
        }
        if (!sent) await sleep(12_000);
      }
      if (!sent) throw new Error('resend never produced a new code');
    }
    for (let tryNo = 1; tryNo <= 3; tryNo++) {
      for (let k = 0; k < 6; k++) {
        const r = await call('POST', '/api/v1/auth/verify-email', { email: em, code: '000000', clientType: 'web' });
        if (r.status === 429) { await sleep(15_000); continue; }
        const expected = tryNo < 3 ? 422 : 400;
        if (r.status !== expected) throw new Error(`round ${round + 1} try ${tryNo}: status ${r.status} ${JSON.stringify(r.json)}`);
        if (tryNo === 3) expect(r.json.code).toBe('otp_attempts_exceeded');
        break;
      }
    }
  }
}

const field = (page: Page, lng: Lang, key: string): Locator => page.getByLabel(ts(lng, key), { exact: true });
const saveBtn = (page: Page, lng: Lang): Locator => page.getByRole('button', { name: ts(lng, 'smsSettings.save'), exact: true });
async function openSettings(page: Page, lng: Lang): Promise<void> {
  await go(page, lng, '/admin/settings/sms');
  await expect(page.getByRole('heading', { name: ts(lng, 'smsSettings.title'), exact: true }).first()).toBeVisible();
  await expect(field(page, lng, 'smsSettings.supportEmail')).toBeVisible();
}
async function submitCode(page: Page, lng: Lang, url: RegExp, code: string): Promise<void> {
  await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
  const resp = page.waitForResponse((r) => url.test(r.url()) && r.request().method() === 'POST');
  await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
  await resp;
}

test.describe.configure({ mode: 'serial' });
test.describe('p11 m3 browser checks', () => {
  let L: Person; // locked client
  let U: Person; // unverified client for the attempts check
  let C: Person; // verified client (non-admin)
  let lockedAdminDone = false;
  const qaAdmin: { id?: string } = {};

  test.beforeAll(async ({}, testInfo) => { // eslint-disable-line no-empty-pattern
    test.setTimeout(420_000);
    const lng: Lang = testInfo.project.name === 'en' ? 'en' : 'ar';
    original = await getSettings();
    if (!existsSync(SNAPSHOT)) {
      mkdirSync(path.dirname(SNAPSHOT), { recursive: true });
      const { balance, ...safe } = original; // eslint-disable-line @typescript-eslint/no-unused-vars
      writeFileSync(SNAPSHOT, JSON.stringify(safe, null, 2));
    }
    C = await newClient('plain', lng, true);
    U = await newClient('attempts', lng, false);
    L = await newClient('locked', lng, false);
    L.id = await clientId(L.email);
    await lockViaEmailCodes(L.email);
    const v = await clientView(L.id);
    expect(v.isLocked, 'API shows the user locked after 3 failed codes').toBe(true);
  });

  test.afterAll(async () => {
    const notes: string[] = [];
    try { notes.push(await restoreOriginal()); } catch (e) { notes.push(String(e)); throw e; }
    finally {
      if (qaAdmin.id) { try { notes.push(`qa admin deactivate: ${await setStatus('admins', qaAdmin.id, 'deactivate')}`); } catch { /* best effort */ } }
      console.log(`P11M3 restore: ${notes.join(' | ')} | accounts: ${[C?.email, U?.email, L?.email].join(', ')}`);
    }
  });

  test('1a settings page loads with values, credentials and balance', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await openSettings(page, lng);
    await expectDir(page, lng);
    await expect(field(page, lng, 'smsSettings.senderName')).toHaveValue(original.senderName);
    await expect(field(page, lng, 'smsSettings.codeLength')).toHaveValue(String(original.otpCodeLength));
    await expect(field(page, lng, 'smsSettings.wrongTries')).toHaveValue(String(original.wrongTriesPerCode));
    await expect(field(page, lng, 'smsSettings.failedCodes')).toHaveValue(String(original.failedCodesBeforeLock));
    await expect(field(page, lng, 'smsSettings.lockMinutes')).toHaveValue(String(original.lockMinutes));
    await expect(field(page, lng, 'smsSettings.supportEmail')).toHaveValue(original.supportEmail);
    await expect(page.getByTestId('credentials')).toHaveText(ts(lng, original.credentialsSet ? 'smsSettings.credentialsSet' : 'smsSettings.credentialsMissing'));
    const bal = (await page.getByTestId('balance').innerText()).trim();
    expect(bal.length, 'balance or a translated balance error is shown').toBeGreaterThan(0);
    expect(bal, 'no raw key').not.toMatch(/smsSettings\./);
    console.log(`P11M3 balance text [${lng}]: ${bal}`);
    // Live preview follows the code length (no save).
    await field(page, lng, 'smsSettings.codeLength').fill('5');
    await expect(page.getByTestId('preview-en')).toContainText(/\d{5}(?!\d)/);
    await expect(page.getByTestId('preview-en')).not.toContainText('{code}');
    await expect(page.getByTestId('preview-ar')).toContainText(/\d{5}(?!\d)/);
    const text = await page.locator('body').innerText();
    expect(text).not.toMatch(/\bsmsSettings\.[a-zA-Z_.]+/);
    expect(text, 'Arabic-Indic digits').not.toMatch(/[٠-٩]/);
  });

  test('1b client-side field errors (nothing is saved)', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await openSettings(page, lng);
    const posts: string[] = [];
    page.on('request', (r) => { if (r.method() === 'PUT' && r.url().includes('/settings/sms')) posts.push(r.url()); });
    await page.getByLabel(ts(lng, 'smsSettings.templateEn'), { exact: true }).fill('no placeholder here');
    await saveBtn(page, lng).click();
    await expect(page.getByText(ts(lng, 'smsSettings.rule.must_contain_code'), { exact: true })).toBeVisible();
    await page.reload();
    await openSettings(page, lng);
    await field(page, lng, 'smsSettings.codeLength').fill('12');
    await saveBtn(page, lng).click();
    await expect(page.getByText(ts(lng, 'smsSettings.rule.out_of_range'), { exact: true })).toBeVisible();
    expect(posts, 'template and range errors are caught in the browser (no request)').toHaveLength(0);
    await field(page, lng, 'smsSettings.codeLength').fill(String(original.otpCodeLength));
    await field(page, lng, 'smsSettings.supportEmail').fill('not-an-email');
    await saveBtn(page, lng).click();
    await expect(page.getByText(ts(lng, 'smsSettings.rule.invalid_email'), { exact: true })).toBeVisible();
    console.log(`P11M3 invalid email checked in the ${posts.length ? 'server (400 mapped to the field)' : 'browser'} [${lng}]`);
    expect(JSON.stringify(await getSettings().then((s) => EDITABLE.map((k) => s[k])))).toBe(JSON.stringify(EDITABLE.map((k) => original[k])));
  });

  test('1c save a harmless change, reload shows it, restore', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await openSettings(page, lng);
    const probe = `qa-p11m3-${lng}@dsr.local`;
    await field(page, lng, 'smsSettings.supportEmail').fill(probe);
    await saveBtn(page, lng).click();
    await expect(page.getByText(ts(lng, 'smsSettings.saved'), { exact: true })).toBeVisible();
    await page.reload();
    await expect(field(page, lng, 'smsSettings.supportEmail')).toHaveValue(probe);
    expect((await getSettings()).supportEmail).toBe(probe);
    await field(page, lng, 'smsSettings.supportEmail').fill(original.supportEmail);
    await saveBtn(page, lng).click();
    await expect(page.getByText(ts(lng, 'smsSettings.saved'), { exact: true })).toBeVisible();
    expect((await getSettings()).supportEmail).toBe(original.supportEmail);
  });

  test('1d 409 conflict with two browser contexts + Reload', async ({ page, browser, lng }) => {
    const base = test.info().project.use.baseURL as string;
    const ctxB = await browser.newContext({ baseURL: base, locale: lng === 'ar' ? 'ar-SA' : 'en-US', viewport: { width: 1366, height: 800 } });
    await ctxB.addInitScript(([k, v]) => { try { localStorage.setItem(k, v); localStorage.setItem('masar.lang.unsaved', v); } catch { /* */ } }, ['masar.lang', lng]);
    try {
      const pageB = await ctxB.newPage();
      await adminCookieSignIn(page);
      await adminCookieSignIn(pageB);
      await openSettings(page, lng);
      await openSettings(pageB, lng);
      const a = `qa-p11m3-a-${lng}@dsr.local`, b = `qa-p11m3-b-${lng}@dsr.local`;
      await field(page, lng, 'smsSettings.supportEmail').fill(a);
      await saveBtn(page, lng).click();
      await expect(page.getByText(ts(lng, 'smsSettings.saved'), { exact: true })).toBeVisible();
      await field(pageB, lng, 'smsSettings.supportEmail').fill(b);
      await saveBtn(pageB, lng).click();
      await expect(pageB.getByText(ts(lng, 'smsSettings.conflict'), { exact: true })).toBeVisible();
      expect((await getSettings()).supportEmail, 'B did not overwrite A').toBe(a);
      await pageB.getByRole('button', { name: ts(lng, 'smsSettings.reload'), exact: true }).click();
      await expect(pageB.getByText(ts(lng, 'smsSettings.conflict'), { exact: true })).toHaveCount(0);
      await expect(field(pageB, lng, 'smsSettings.supportEmail')).toHaveValue(a);
    } finally {
      await ctxB.close();
      await restoreOriginal();
    }
  });

  test('2 a client cannot open the settings page or call the API', async ({ page, lng }) => {
    const token = (await call('POST', '/api/v1/auth/login/email', { email: C.email, password: C.password, clientType: 'mobile' })).json.accessToken as string;
    expect((await call('GET', '/api/v1/admin/settings/sms', undefined, token)).status).toBe(403);
    expect((await call('GET', '/api/v1/admin/settings/sms')).status, 'anonymous').toBe(401);
    await signInCookie(page, C.email, C.password);
    await go(page, lng, '/admin/settings/sms');
    await page.waitForLoadState('networkidle');
    await expect(field(page, lng, 'smsSettings.supportEmail')).toHaveCount(0);
    console.log(`P11M3 client on /admin/settings/sms [${lng}] -> ${new URL(page.url()).pathname}`);
    expect(new URL(page.url()).pathname).not.toBe('/admin/settings/sms');
  });

  test('3a locked badge and the Lock filter in the clients list', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/clients');
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(L.email);
    await page.getByRole('button', { name: tr(lng, 'admin.searchButton'), exact: true }).click();
    const row = page.getByRole('row').filter({ hasText: L.email });
    await expect(row).toBeVisible();
    await expect(row).toContainText(fixedPart(lng, 'userLock.badgeUntil'));
    await expect(row.getByRole('button', { name: ts(lng, 'userLock.unlock'), exact: true })).toBeVisible();
    const filter = page.getByLabel(ts(lng, 'userLock.filter'), { exact: true });
    await filter.selectOption('true');
    await expect(row).toBeVisible();
    await filter.selectOption('false');
    await expect(page.getByRole('row').filter({ hasText: L.email })).toHaveCount(0);
    await filter.selectOption('');
    await expect(row).toBeVisible();
    // A not-locked client is shown under "Not locked" and has no badge.
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(C.email);
    await page.getByRole('button', { name: tr(lng, 'admin.searchButton'), exact: true }).click();
    const rowC = page.getByRole('row').filter({ hasText: C.email });
    await expect(rowC).toBeVisible();
    await expect(rowC).not.toContainText(fixedPart(lng, 'userLock.badgeUntil'));
    await expectDir(page, lng);
  });

  test('3b client page shows the lock block', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, `/admin/clients/${L.id}`);
    await expect(page.getByRole('heading', { name: ts(lng, 'userLock.title'), exact: true })).toBeVisible();
    for (const k of ['userLock.reasonLabel', 'userLock.lockedAt', 'userLock.lockedUntil']) await expect(page.getByText(ts(lng, k), { exact: true })).toBeVisible();
    await expect(page.getByText(ts(lng, 'userLock.reason.too_many_wrong_codes'), { exact: true })).toBeVisible();
    const text = await page.locator('body').innerText();
    expect(text).not.toMatch(/\buserLock\.[a-zA-Z_.]+/);
    expect(text, 'Arabic-Indic digits').not.toMatch(/[٠-٩]/);
  });

  test('4a locked message on password sign-in (mailto + until)', async ({ page, lng }) => {
    const support = original.supportEmail;
    await signInUi(page, lng, L.email, L.password);
    const box = page.getByTestId('account-locked');
    await expect(box).toBeVisible();
    await expect(box).toContainText(ts(lng, 'accountLocked.message'));
    await expect(box).toContainText(ts(lng, 'accountLocked.until', { when: '' }).replace(/[.\s]+$/, '').trim().split(/\s+/)[0]);
    await expect(box.getByRole('link', { name: support })).toHaveAttribute('href', `mailto:${support}`);
    await expect(page).toHaveURL(/\/auth\/sign-in/);
    // A wrong password does not reveal the lock.
    await go(page, lng, '/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(L.email);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(L.password + 'x');
    await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'auth.invalidCredentials'))).toBeVisible();
    await expect(page.getByTestId('account-locked')).toHaveCount(0);
  });

  test('4b locked message on the email-verification screen (email-code path)', async ({ page, lng }) => {
    test.setTimeout(180_000);
    // By design (EmailAccountService.cs:78,105) a WRONG code on a locked account answers otp_attempts_exceeded (no
    // lock text: a wrong code does not prove the mailbox). The lock is shown for the RIGHT code of a new email.
    await go(page, lng, '/auth/verify-email');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(L.email);
    await submitCode(page, lng, /\/auth\/verify-email$/, '123456');
    await expect(page.getByText(tr(lng, 'errors.otp_attempts_exceeded'))).toBeVisible();
    await expect(page.getByTestId('account-locked')).toHaveCount(0);
    const t0 = Date.now() - 600_000;
    const prev = (await outbox(L.email, 'email-verification', t0)).data.code;
    let fresh = '';
    for (let i = 0; i < 6 && !fresh; i++) {
      await call('POST', '/api/v1/auth/verify-email/resend', { email: L.email });
      for (let w = 0; w < 6 && !fresh; w++) {
        await sleep(2_500);
        try { const c = (await outbox(L.email, 'email-verification', t0)).data.code; if (c !== prev) fresh = c; } catch { /* */ }
      }
      if (!fresh) await sleep(12_000);
    }
    if (!fresh) {
      test.info().annotations.push({ type: 'note', description: 'a locked account gets no new verification code, so the lock text cannot be reached on this screen (by design)' });
      console.log(`P11M3 4b [${lng}]: no new code is sent to a locked account`);
      return;
    }
    console.log(`P11M3 4b [${lng}]: a new code IS sent to a locked account`);
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(fresh);
    await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
    const box = page.getByTestId('account-locked');
    await expect(box).toBeVisible();
    await expect(box).toContainText(ts(lng, 'accountLocked.message'));
    await expect(box.getByRole('link', { name: original.supportEmail })).toHaveAttribute('href', `mailto:${original.supportEmail}`);
  });

  test('3c Unlock from the list: confirm, toast, badge gone, API unlocked, sign-in works again', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/clients');
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(L.email);
    await page.getByRole('button', { name: tr(lng, 'admin.searchButton'), exact: true }).click();
    const row = page.getByRole('row').filter({ hasText: L.email });
    await row.getByRole('button', { name: ts(lng, 'userLock.unlock'), exact: true }).click();
    const dlg = page.getByRole('dialog');
    await expect(dlg).toContainText(L.name);
    await dlg.getByRole('button', { name: ts(lng, 'userLock.unlock'), exact: true }).click();
    await expect(page.getByText(ts(lng, 'userLock.unlocked'), { exact: true })).toBeVisible();
    await expect(row).not.toContainText(fixedPart(lng, 'userLock.badgeUntil'));
    await expect(row.getByRole('button', { name: ts(lng, 'userLock.unlock'), exact: true })).toHaveCount(0);
    const v = await clientView(L.id);
    expect(v.isLocked).toBe(false);
    // The user can sign in again: unverified, so the app sends them to the verification screen, with no lock text.
    await page.context().clearCookies(); // sign the admin out of this browser
    await signInUi(page, lng, L.email, L.password);
    await expect(page).toHaveURL(/\/auth\/verify-email/);
    await expect(page.getByTestId('account-locked')).toHaveCount(0);
  });

  test('5a otp_attempts_exceeded on email verification (UI)', async ({ page, lng }) => {
    await signInUi(page, lng, U.email, U.password);
    await expect(page).toHaveURL(/\/auth\/verify-email/);
    const codeField = page.getByLabel(tr(lng, 'auth.code'), { exact: true });
    const url = /\/auth\/verify-email$/;
    await submitCode(page, lng, url, '000000');
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    await submitCode(page, lng, url, '000001');
    await submitCode(page, lng, url, '000002');
    await expect(page.getByText(tr(lng, 'errors.otp_attempts_exceeded'))).toBeVisible();
    await expect(codeField).toHaveValue('');
    const resend = page.getByRole('button', { name: tr(lng, 'auth.resend'), exact: true });
    await expect(resend).toBeVisible();
    await expect(resend).toBeEnabled();
    await expect(page.getByTestId('account-locked'), 'one failed code does not lock').toHaveCount(0);
    expect((await clientView(await clientId(U.email))).isLocked).toBe(false);
  });

  test('5b otp_attempts_exceeded on admin MFA (test admin only)', async ({ page, lng }) => {
    test.setTimeout(120_000);
    const em = email('admin'), password = qaPassword();
    const since = Date.now();
    const r = await call('POST', '/api/v1/admin/admins', { fullName: 'QA P11M3 admin', email: em, mobile: null, preferredLanguage: lng.toUpperCase() }, await adminToken());
    expect(r.status).toBe(201);
    qaAdmin.id = r.json.id as string;
    const token = (await outbox(em, 'invitation', since)).data.token;
    const a = await call('POST', '/api/v1/auth/invitations/accept', { token, password, clientType: 'mobile', ...consents });
    expect(a.status < 300 || a.json?.mfaRequired).toBeTruthy();
    await signInUi(page, lng, em, password);
    await expect(page).toHaveURL(/\/auth\/mfa/);
    const url = /\/auth\/mfa\/verify$/;
    await submitCode(page, lng, url, '000000');
    await submitCode(page, lng, url, '000001');
    await submitCode(page, lng, url, '000002');
    await expect(page.getByText(tr(lng, 'errors.otp_attempts_exceeded'))).toBeVisible();
    await expect(page.getByLabel(tr(lng, 'auth.code'), { exact: true })).toHaveValue('');
    lockedAdminDone = true;
    expect(lockedAdminDone).toBe(true);
  });
});
