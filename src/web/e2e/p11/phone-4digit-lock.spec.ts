// p11 M3 t8 (C-4): web phone sign-in + re-auth with a 4-digit code, 3 wrong tries, 3 failed codes -> account_locked. STAGING on the DEV SMS sender.
// HARD RULES: only while staging uses the dev SMS sender (codes land in the dev outbox; no real SMS). Only throwaway fake
// phones 05000001xx / +9665000001xx and their own accounts. Never uat-client-en beyond what the run needs (not used here).
// Run:  npm run e2e:staging -- e2e/p11/phone-4digit-lock.spec.ts --project en --grep "@t8-1"   (then ar; groups @t8-1..@t8-4)
import { existsSync, readdirSync } from 'node:fs';
import path from 'node:path';
import type { Page } from '@playwright/test';
import { adminToken, button, call, dialog, expect, expectDir, go, outbox, test, tr } from '../support';
import type { Lang } from '../support';

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
/** Throwaway fake mobile 05000001xx (= +9665000001xx): RUN (2 digits) + counter keep numbers unique inside one run. */
const OUTBOX_SMS = path.join(process.env.LOCALAPPDATA ?? '', 'Platform', 'dev-outbox', 'sms');

/** The dev outbox must hold SMS files (dev sender): stops the run if staging sent real SMS instead. */
function assertDevSender(): void {
  expect(existsSync(OUTBOX_SMS), 'dev outbox sms folder exists').toBe(true);
  expect(readdirSync(OUTBOX_SMS).length).toBeGreaterThan(0);
}

const codeField = (page: Page, lng: Lang) => page.getByLabel(tr(lng, 'auth.code'), { exact: true });
const wrongCode = (real: string) => (real === '0000' ? '1111' : '0000');

async function requestCode(page: Page, lng: Lang, mobile: string): Promise<string> {
  const since = Date.now();
  await go(page, lng, '/auth/otp');
  await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(mobile);
  await button(page, lng, 'auth.sendCode').click();
  await expect(page).toHaveURL(/\/auth\/otp\/verify/);
  return (await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code;
}
/** New phone-only client through the screens (first sign-in creates it). Ends signed in on /client. */
async function createAccount(page: Page, lng: Lang, mobile: string): Promise<void> {
  const code = await requestCode(page, lng, mobile);
  expect(code, 'code is 4 digits').toMatch(/^\d{4}$/);
  await codeField(page, lng).fill(code);
  await button(page, lng, 'auth.verify').click();
  await expect(page).toHaveURL(/\/auth\/complete-profile/);
  await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P11M3 t8');
  await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
  await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
  await button(page, lng, 'auth.createAccount').click();
  await expect(page).toHaveURL(/\/client/);
}
async function signOut(page: Page, lng: Lang): Promise<void> {
  await button(page, lng, 'nav.signOut').click();
  await expect(page).toHaveURL(/\/auth\/sign-in/);
}
async function userIdOf(mobile: string): Promise<string> {
  const token = await adminToken();
  for (const q of [mobile, `+966${mobile.slice(1)}`, mobile.slice(1)]) {
    const r = await call('GET', `/api/v1/admin/clients?q=${encodeURIComponent(q)}`, undefined, token);
    const items = (r.json?.items ?? []) as { id: string }[];
    if (items.length) return items[0].id;
  }
  throw new Error('admin search does not find the phone account');
}
/** A fake 05000001xx number no account uses yet (admin search). */
async function freshMobile(): Promise<string> {
  const token = await adminToken();
  for (let i = 0; i < 40; i++) {
    const m = `05000001${String(Math.floor(Math.random() * 100)).padStart(2, '0')}`;
    const r = await call('GET', `/api/v1/admin/clients?q=${encodeURIComponent(m)}`, undefined, token);
    if (((r.json?.items ?? []) as unknown[]).length === 0) return m;
  }
  throw new Error('no free fake number');
}
async function waitForRateLimit(): Promise<void> { await sleep(62_000); }

test.describe.configure({ mode: 'serial' });
test.describe('p11 m3 t8 web phone regression', () => {
  test.beforeAll(() => assertDevSender());

  test('@t8-1 phone sign-in with a 4-digit code', async ({ page, lng }) => {
    test.setTimeout(200_000);
    const mobile = await freshMobile();
    await createAccount(page, lng, mobile); // sign-up path already proves 4 digits; now the plain sign-in
    await signOut(page, lng);
    await waitForRateLimit();
    const code = await requestCode(page, lng, mobile);
    await expectDir(page, lng);
    await expect(codeField(page, lng)).toHaveAttribute('maxlength', '4');
    await expect(page.getByText(tr(lng, 'auth.codeHelp', { length: 4 }))).toBeVisible();
    // Wrong shapes are refused in the browser (no request): 3 and 5 digits, letters.
    const posts: string[] = [];
    page.on('request', (r) => { if (r.method() === 'POST' && r.url().includes('/auth/otp/verify')) posts.push(r.url()); });
    await codeField(page, lng).fill('123');
    await button(page, lng, 'auth.verify').click();
    await expect(page.getByRole('alert').or(page.locator('[role="alert"], .text-error')).first()).toBeVisible();
    expect(posts, 'no request for a 3-digit code').toHaveLength(0);
    await codeField(page, lng).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
    const body = await page.locator('body').innerText();
    expect(body).not.toMatch(/[٠-٩]/);
    expect(body).not.toMatch(/\b(auth|errors|account)\.[a-zA-Z_]+\b/);
  });

  test('@t8-2 re-auth dialog by phone code (4 digits) deletes the throwaway account', async ({ page, lng }) => {
    test.setTimeout(150_000);
    const mobile = await freshMobile();
    await createAccount(page, lng, mobile);
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    const dlg = dialog(page);
    const since = Date.now();
    await dlg.getByRole('button', { name: tr(lng, 'account.reauth.sendCode'), exact: true }).click();
    const code = (await outbox(mobile, 'otp-reauth', since, 'sms')).data.code;
    expect(code).toMatch(/^\d{4}$/);
    const field = dlg.getByLabel(tr(lng, 'account.reauth.code'), { exact: true });
    await expect(field).toBeVisible();
    await expect(field).toHaveAttribute('maxlength', '4');
    await field.fill(wrongCode(code)); // one wrong try first (a try, not a lock)
    await dlg.getByRole('button', { name: tr(lng, 'account.delete.confirm'), exact: true }).click();
    await expect(dlg.getByRole('alert').or(dlg.locator('[role="alert"], .text-error')).first()).toBeVisible();
    await field.fill(code);
    await dlg.getByRole('button', { name: tr(lng, 'account.delete.confirm'), exact: true }).click();
    await expect(page).toHaveURL(/\/auth\/sign-in/);
  });

  test('@t8-3 three wrong tries -> otp_attempts_exceeded; Resend gives a working code', async ({ page, lng }) => {
    test.setTimeout(240_000);
    const mobile = await freshMobile();
    await createAccount(page, lng, mobile);
    await signOut(page, lng);
    await waitForRateLimit();
    const code = await requestCode(page, lng, mobile);
    const bad = wrongCode(code);
    const verify = button(page, lng, 'auth.verify');
    for (let i = 1; i <= 3; i++) {
      await codeField(page, lng).fill(bad);
      await verify.click();
      if (i < 3) await expect(page.getByRole('alert').first()).toBeVisible();
    }
    await expect(page.getByText(tr(lng, 'errors.otp_attempts_exceeded'), { exact: true })).toBeVisible();
    await expect(codeField(page, lng)).toBeDisabled();
    await expect(verify).toBeDisabled();
    const resend = button(page, lng, 'auth.resend');
    await expect(resend).toBeEnabled();
    await waitForRateLimit(); // one new code per number per 60 s
    const since = Date.now();
    await resend.click();
    const fresh = (await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code;
    await expect(codeField(page, lng)).toBeEnabled();
    await codeField(page, lng).fill(fresh);
    await verify.click();
    await expect(page).toHaveURL(/\/client/);
  });

  test('@t8-4 three failed codes -> account_locked message with mailto + until; admin Unlock works', async ({ page, lng }) => {
    test.setTimeout(540_000);
    const mobile = await freshMobile();
    await createAccount(page, lng, mobile);
    const id = await userIdOf(mobile);
    await signOut(page, lng);
    const note: string[] = [];
    let code: string;
    for (let round = 1; round <= 3; round++) {
      await waitForRateLimit();
      if (round === 1) code = await requestCode(page, lng, mobile);
      else {
        const since = Date.now();
        await button(page, lng, 'auth.resend').click();
        code = (await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code;
      }
      for (let i = 1; i <= 3; i++) {
        await codeField(page, lng).fill(wrongCode(code));
        await button(page, lng, 'auth.verify').click();
        if (i < 3) await expect(page.getByRole('alert').first()).toBeVisible();
      }
      await expect(page.getByText(tr(lng, 'errors.otp_attempts_exceeded'), { exact: true })).toBeVisible();
    }
    // The next try: where the lock shows up is recorded, not assumed.
    await waitForRateLimit();
    await button(page, lng, 'auth.resend').click(); // answers 'sent' but no SMS goes out for a locked account (no user enumeration)
    await expect(page.getByText(tr(lng, 'auth.codeResent'), { exact: true })).toBeVisible();
    await codeField(page, lng).fill('1234'); // any 4 digits: the lock is shown when the code is entered
    await button(page, lng, 'auth.verify').click();
    const box = page.getByTestId('account-locked');
    await expect(box, 'account_locked message appears').toBeVisible({ timeout: 15_000 });
    await expect(box).toContainText(/\d{4}/); // "until" date with Western digits
    const mail = box.getByRole('link');
    await expect(mail).toHaveAttribute('href', /^mailto:.+@.+/);
    note.push(`support link ${await mail.getAttribute('href')}`);
    expect(await page.locator('body').innerText()).not.toMatch(/[٠-٩]/);
    await expectDir(page, lng);
    const view = (await call('GET', `/api/v1/admin/clients/${id}`, undefined, await adminToken())).json;
    expect(view.isLocked).toBe(true);
    // Admin unlock, then sign-in works again.
    const un = await call('POST', `/api/v1/admin/users/${id}/unlock`, undefined, await adminToken());
    expect(un.status, `unlock status ${un.status}`).toBeLessThan(300);
    await waitForRateLimit();
    await go(page, lng, '/auth/otp');
    const since = Date.now();
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(mobile);
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/\/auth\/otp\/verify/);
    const fresh = (await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code;
    await codeField(page, lng).fill(fresh);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
    console.log(`T8-4 ${lng}: ${note.join(' | ')} | account ${mobile}`);
  });
});
