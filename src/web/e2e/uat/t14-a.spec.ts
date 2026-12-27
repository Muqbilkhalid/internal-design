// UAT t14: re-run of 10a CW-07..11, 17, 22 (the "Continue" after "Email verified" is a link). Output uat-out/results-t14-a-<lng>.json
import { expect, test, uatSignIn } from './uat-support';
import { Recorder, qaClient, qaEmail } from './uat-data';
import { button, outbox, qaPassword, t } from '../b3-support';
import type { Page } from '@playwright/test';

const lbl = (p: Page, text: string) => p.getByLabel(text, { exact: true });

test('t14 client A re-run', async ({ page, lng, browser, baseURL }) => {
  test.setTimeout(240_000);
  const rec = new Recorder(page, 't14-a', lng);
  const email = qaEmail('t14a'), pw = qaPassword();
  await page.goto('/auth/sign-up/email');
  await lbl(page, t(lng, 'auth.fullName')).fill('UAT x');
  await lbl(page, t(lng, 'auth.email')).fill(email);
  await lbl(page, t(lng, 'auth.password')).fill(pw);
  await page.getByLabel(t(lng, 'auth.acceptTerms')).check();
  await page.getByLabel(t(lng, 'auth.acceptPrivacy')).check();
  await button(page, lng, 'auth.createAccount').click();
  await expect(page).toHaveURL(/verify-email/);

  await rec.check('CW-07 resend + right code + Continue', async () => {
    const since = Date.now();
    await page.getByRole('button', { name: t(lng, 'auth.resend'), exact: true }).click();
    await expect(page.getByRole('button', { name: new RegExp(t(lng, 'auth.resendIn', { seconds: '@@' }).replace('@@', '\\d+')) })).toBeDisabled();
    const code = (await outbox(email, 'email-verification', since)).data.code;
    await lbl(page, t(lng, 'auth.code')).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
    return 'resend countdown shown; new code accepted; Continue (a link) opens the client Home';
  });
  await rec.check('CW-08 sign out and in', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    await page.goto('/client/account');
    await expect(lbl(page, t(lng, 'account.profile.fullName'))).toHaveValue('UAT x');
    return 'Home does not show the name; the Account page does';
  });
  await rec.check('CW-09 wrong password', async () => {
    await button(page, lng, 'nav.signOut').click();
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw + 'x');
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
    expect(await lbl(page, t(lng, 'auth.email')).inputValue()).toBe(email);
  });
  await rec.check('CW-10/11 forgot, reset, used link, old password', async () => {
    await page.goto('/auth/forgot-password');
    await lbl(page, t(lng, 'auth.email')).fill(email);
    const since = Date.now();
    await button(page, lng, 'auth.sendLink').click();
    await expect(page.getByText(t(lng, 'auth.forgotSent'))).toBeVisible();
    const token = (await outbox(email, 'password-reset', since)).data.token;
    const next = qaPassword(), link = `/auth/reset-password?token=${encodeURIComponent(token)}`;
    for (const expectDone of [true, false]) {
      await page.goto(link);
      await lbl(page, t(lng, 'auth.newPassword')).fill(next);
      await lbl(page, t(lng, 'auth.confirmPassword')).fill(next);
      await button(page, lng, 'auth.resetSubmit').click();
      await expect(page.getByRole('heading', { name: t(lng, expectDone ? 'auth.resetDoneTitle' : 'auth.resetExpiredTitle') })).toBeVisible();
    }
    await page.goto('/auth/sign-in');
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw);
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
    await lbl(page, t(lng, 'auth.password')).fill(next);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
  });
  await rec.check('CW-17 language switch + reload (sign-in page)', async () => {
    // clean browser context: the test fixture re-sets the language on every load, which would hide what a real visitor sees
    const ctx = await browser.newContext({ baseURL: baseURL! });
    const p = await ctx.newPage();
    await p.goto('/auth/sign-in');
    const startDir = await p.locator('html').getAttribute('dir');
    await p.getByRole('button', { name: startDir === 'rtl' ? 'English' : 'العربية', exact: true }).first().click();
    await p.waitForTimeout(600);
    const want = startDir === 'rtl' ? 'ltr' : 'rtl';
    expect(await p.locator('html').getAttribute('dir')).toBe(want);
    await p.reload();
    const after = await p.locator('html').getAttribute('dir');
    await ctx.close();
    expect(after).toBe(want);
    return `clean browser starts ${startDir}; switched to ${want}; kept after reload`;
  });
  await rec.check('CW-22 admin sign-in goes to /admin; client on /admin is sent away', async () => {
    const ctx2 = await browser.newContext({ baseURL: baseURL!, locale: lng === 'ar' ? 'ar-SA' : 'en-US' });
    await ctx2.addInitScript((v) => { try { localStorage.setItem('masar.lang', v); } catch { /* blocked */ } }, lng);
    const p2 = await ctx2.newPage();
    await uatSignIn(p2, lng, 'uat-admin@dsr.local');
    expect(p2.url()).toMatch(/\/admin/);
    await ctx2.close();
    const c = await qaClient('t14c', lng);
    const ctx3 = await browser.newContext({ baseURL: baseURL! });
    const p3 = await ctx3.newPage();
    await p3.goto('/auth/sign-in');
    await p3.locator('input[type=email], input[name=email]').first().fill(c.email);
    await p3.locator('input[type=password]').first().fill(c.password);
    await p3.locator('form button[type=submit]').first().click();
    await expect(p3).toHaveURL(/\/client/);
    await p3.goto('/admin');
    await p3.waitForTimeout(1200);
    const where = p3.url().replace(/^https?:\/\/[^/]+/, '');
    expect(where).not.toMatch(/^\/admin/);
    await ctx3.close();
    return 'admin lands on /admin; client at /admin is sent to ' + where;
  });
  rec.save();
});
