// UAT t11 part A: 10a account (UAT-CW-01..24b). Output uat-out/results-client-a-<lng>.json
import { expect, test, uatSignIn } from './uat-support';
import { Recorder, qaClient, qaEmail, qaFreelancer, qaProject } from './uat-data';
import { button, dialog, go, outbox, qaMobile, qaPassword, startWork, t } from '../b3-support';
import type { Page } from '@playwright/test';

const body = async (p: Page): Promise<string> => (await p.locator('body').innerText()).replace(/\s+/g, ' ');
const lbl = (p: Page, text: string) => p.getByLabel(text, { exact: true });

test('client A account', async ({ page, lng }) => {
  test.setTimeout(280_000);
  const rec = new Recorder(page, 'client-a', lng);
  const email = qaEmail('cwnew'), pw = qaPassword();
  const consent = async () => { await page.getByLabel(t(lng, 'auth.acceptTerms')).check(); await page.getByLabel(t(lng, 'auth.acceptPrivacy')).check(); };

  await rec.check('CW-01 sign-in page', async () => {
    await page.goto('/auth/sign-in');
    for (const k of ['auth.email', 'auth.password']) await expect(lbl(page, t(lng, k))).toBeVisible();
    await expect(page.getByRole('link', { name: t(lng, 'auth.forgotLink') })).toBeVisible();
    await expect(page.getByRole('link', { name: t(lng, 'auth.signUpLink') })).toBeVisible();
    const mob = await page.getByText(t(lng, 'auth.continueWithMobile')).count();
    return `mobile entry text count ${mob}; dir ${await page.locator('html').getAttribute('dir')}`;
  });
  await rec.check('CW-02 empty sign-up', async () => {
    await page.goto('/auth/sign-up/email');
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/sign-up\/email/);
    const b = await body(page);
    expect(b.includes(t(lng, 'auth.validation.nameRequired')) || b.includes(t(lng, 'auth.validation.emailRequired'))).toBeTruthy();
    return `name msg ${b.includes(t(lng, 'auth.validation.nameRequired'))}, email msg ${b.includes(t(lng, 'auth.validation.emailRequired'))}`;
  });
  await rec.check('CW-03 bad email / short password', async () => {
    await lbl(page, t(lng, 'auth.fullName')).fill('UAT x');
    await lbl(page, t(lng, 'auth.email')).fill('abc');
    await lbl(page, t(lng, 'auth.password')).fill('abc');
    await consent();
    await button(page, lng, 'auth.createAccount').click();
    await page.waitForTimeout(500);
    const b = await body(page);
    expect(b).toContain(t(lng, 'auth.validation.emailInvalid'));
    const conf = await page.getByLabel(t(lng, 'auth.confirmPassword')).count();
    return `confirm-password field count ${conf}; password help shown ${b.includes(t(lng, 'auth.passwordHelp'))}`;
  });
  await rec.check('CW-04 staff email', async () => {
    await lbl(page, t(lng, 'auth.email')).fill('uat-admin@dsr.local');
    await lbl(page, t(lng, 'auth.password')).fill(pw);
    await button(page, lng, 'auth.createAccount').click();
    await page.waitForTimeout(1500);
    const b = (await body(page)).toLowerCase();
    expect(b).not.toMatch(/admin/);
    const al = await page.getByRole('alert').allInnerTexts();
    return `still on sign-up: ${/sign-up/.test(page.url())}; alert: ${al.join(' / ').slice(0, 120)}`;
  });
  await rec.check('CW-05 sign up new', async () => {
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/verify-email/);
  });
  let code = '';
  await rec.check('CW-06 wrong code', async () => {
    code = (await outbox(email, 'email-verification', Date.now() - 120_000)).data.code;
    await lbl(page, t(lng, 'auth.code')).fill(code === '000000' ? '111111' : '000000');
    await button(page, lng, 'auth.verify').click();
    await expect(page.getByText(t(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    return page.url().includes('verify-email') ? 'stayed on page' : 'LEFT page';
  });
  await rec.check('CW-07 resend + right code', async () => {
    const since = Date.now();
    await page.getByRole('button', { name: t(lng, 'auth.resend'), exact: true }).click();
    await expect(page.getByRole('button', { name: new RegExp(t(lng, 'auth.resendIn', { seconds: '@@' }).replace('@@', '\\d+')) })).toBeDisabled();
    code = (await outbox(email, 'email-verification', since)).data.code;
    await lbl(page, t(lng, 'auth.code')).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/); // P8 M7: the right code signs the user in
    return '60 s wait not waited (countdown shown, new code used at once)';
  });
  await rec.check('CW-08 sign out and in', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    return `name shown on page: ${(await body(page)).includes('UAT x')}`;
  });
  await rec.check('CW-09 wrong password', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw + 'x');
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
    expect(await lbl(page, t(lng, 'auth.email')).inputValue()).toBe(email);
  });
  await rec.check('CW-10/11 forgot + reset + used link', async () => {
    await page.goto('/auth/forgot-password');
    await lbl(page, t(lng, 'auth.email')).fill(email);
    const since = Date.now();
    await button(page, lng, 'auth.sendLink').click();
    await expect(page.getByText(t(lng, 'auth.forgotSent'))).toBeVisible();
    const token = (await outbox(email, 'password-reset', since)).data.token;
    const next = qaPassword(), link = `/auth/reset-password?token=${encodeURIComponent(token)}`;
    await page.goto(link);
    await lbl(page, t(lng, 'auth.newPassword')).fill(next);
    await lbl(page, t(lng, 'auth.confirmPassword')).fill(next);
    await button(page, lng, 'auth.resetSubmit').click();
    await expect(page.getByRole('heading', { name: t(lng, 'auth.resetDoneTitle') })).toBeVisible();
    await page.goto(link);
    await lbl(page, t(lng, 'auth.newPassword')).fill(next);
    await lbl(page, t(lng, 'auth.confirmPassword')).fill(next);
    await button(page, lng, 'auth.resetSubmit').click();
    await expect(page.getByRole('heading', { name: t(lng, 'auth.resetExpiredTitle') })).toBeVisible();
    // old password refused
    await page.goto('/auth/sign-in');
    await lbl(page, t(lng, 'auth.email')).fill(email);
    await lbl(page, t(lng, 'auth.password')).fill(pw);
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
    await lbl(page, t(lng, 'auth.password')).fill(next);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    return 'new password works, old refused, used link says expired';
  });

  // B. mobile
  const mobile = qaMobile();
  await rec.check('CW-12..14 mobile sign-up', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await page.getByText(t(lng, 'auth.continueWithMobile')).click();
    await lbl(page, t(lng, 'auth.mobile')).fill(mobile);
    const since = Date.now();
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/otp\/verify/);
    const real = (await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code;
    await lbl(page, t(lng, 'auth.code')).fill(real === '000000' ? '111111' : '000000');
    await button(page, lng, 'auth.verify').click();
    await page.waitForTimeout(800);
    const wrongMsg = (await page.getByRole('alert').allInnerTexts()).join(' / ');
    await lbl(page, t(lng, 'auth.code')).fill(real);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/complete-profile/);
    await lbl(page, t(lng, 'auth.fullName')).fill('UAT mobile');
    await consent();
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/\/client/);
    return `wrong-code message: "${wrongMsg.slice(0, 80)}"; digits ${/[٠-٩]/.test(await body(page)) ? 'ARABIC-INDIC' : '0-9'}`;
  });
  await rec.check('CW-15 same number again', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await page.goto('/auth/otp');
    await page.waitForTimeout(70_000); // a second code for the same number within about a minute is refused (Too many attempts)
    await lbl(page, t(lng, 'auth.mobile')).fill(mobile);
    const since = Date.now();
    await button(page, lng, 'auth.sendCode').click();
    await lbl(page, t(lng, 'auth.code')).fill((await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
    return 'went straight to Home (no profile step) = same account';
  });
  rec.skip('CW-16 Google/Apple', 'not run: providers not configured (button/notes seen on Account page, CW-21)');

  // C. language, profile
  await rec.check('CW-17 language switch + reload', async () => {
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    const other = lng === 'ar' ? 'en' : 'ar';
    await page.getByRole('button', { name: lng === 'ar' ? 'English' : 'العربية', exact: true }).first().click();
    await page.waitForTimeout(500);
    const dir1 = await page.locator('html').getAttribute('dir');
    await page.reload();
    const dir2 = await page.locator('html').getAttribute('dir');
    expect(dir2).toBe(dir1);
    expect(dir2).toBe(other === 'ar' ? 'rtl' : 'ltr');
    await page.getByRole('button', { name: lng === 'ar' ? 'العربية' : 'English', exact: true }).first().click().catch(() => undefined);
    return `switched to ${other}, dir ${dir2}, kept after reload`;
  });
  await rec.check('CW-18/19/20 uat-client sign-in, profile', async () => {
    await uatSignIn(page, lng, lng === 'ar' ? 'uat-client-ar@dsr.local' : 'uat-client-en@dsr.local');
    const b = await body(page);
    expect(await page.locator('html').getAttribute('dir')).toBe(lng === 'ar' ? 'rtl' : 'ltr');
    expect(/[٠-٩]/.test(b)).toBeFalsy();
    await go(page, lng, '/client/account');
    const nameBox = lbl(page, t(lng, 'account.profile.fullName'));
    const before = await nameBox.inputValue();
    await nameBox.fill('');
    await button(page, lng, 'account.profile.save').click();
    await page.waitForTimeout(500);
    expect(await body(page)).toContain(t(lng, 'auth.validation.nameRequired'));
    expect(await page.locator('body').innerText()).not.toContain(t(lng, 'account.profile.saved'));
    await nameBox.fill(before); // unchanged
    return `empty name refused with "${t(lng, 'auth.validation.nameRequired')}"; uat account not changed`;
  });
  // CW-19 on a qa client (not the shared uat account)
  const qc = await qaClient('lang', lng);
  await rec.check('CW-19 profile name + language (qa client)', async () => {
    await page.goto('/auth/sign-in');
    await page.evaluate(() => { try { localStorage.clear(); } catch { /* */ } });
    await button(page, lng, 'nav.signOut').click().catch(() => undefined);
    await page.goto('/auth/sign-in');
    await lbl(page, t(lng, 'auth.email')).fill(qc.email);
    await lbl(page, t(lng, 'auth.password')).fill(qc.password);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    await go(page, lng, '/client/account');
    await lbl(page, t(lng, 'account.profile.fullName')).fill('UAT renamed');
    await button(page, lng, 'account.profile.save').click();
    await expect(page.getByText(t(lng, 'account.profile.saved'))).toBeVisible();
    const target = lng === 'ar' ? 'English' : 'العربية';
    await page.getByRole('button', { name: target, exact: true }).last().click();
    await page.waitForTimeout(1000);
    await button(page, lng, 'nav.signOut').click().catch(async () => { await page.getByRole('button', { name: /Sign out|تسجيل الخروج|خروج/ }).first().click(); });
    await expect(page).toHaveURL(/auth\/sign-in/);
    await lbl(page, lng === 'ar' ? 'Email' : 'البريد الإلكتروني').fill(qc.email).catch(async () => { await page.locator('input[type=email], input[name=email]').first().fill(qc.email); });
    await page.locator('input[type=password]').first().fill(qc.password);
    await page.locator('form button[type=submit]').first().click();
    await expect(page).toHaveURL(/\/client/);
    const dir = await page.locator('html').getAttribute('dir');
    expect(dir).toBe(lng === 'ar' ? 'ltr' : 'rtl');
    return `language switched to ${lng === 'ar' ? 'EN' : 'AR'}; after sign-out/in dir=${dir}`;
  });
  await rec.check('CW-21 linked logins', async () => {
    await go(page, lng, '/client/account');
    const b = await body(page);
    return `Google/Apple listed: ${b.includes('Google') && b.includes('Apple')}; not-linked text count ${(b.match(new RegExp(t('en', 'account.logins.notLinked') + '|' + t('ar','account.logins.notLinked'), 'g')) ?? []).length}`;
  });
  await rec.check('CW-22 admin on client sign-in, client on /admin', async () => {
    const p2 = await page.context().newPage();
    await uatSignIn(p2, lng, 'uat-admin@dsr.local');
    expect(p2.url()).toMatch(/\/admin/);
    await p2.close();
    await page.goto('/admin');
    await page.waitForTimeout(1000);
    expect(page.url()).not.toMatch(/\/admin/);
    return `client at /admin → ${page.url().replace(/^https?:\/\/[^/]+/, '')}`;
  });

  // D. deletion on a fresh qa client (the CW-05 account is used above; here a separate one so the active-service check is safe)
  await rec.check('CW-23/24 delete: cancel, wrong pw, right pw (CW-05 account)', async () => {
    await page.goto('/auth/sign-in');
    await button(page, lng, 'nav.signOut').click().catch(() => undefined);
    await page.goto('/auth/sign-in');
    // CW-05 account has the reset password: sign in through the forgot flow value is unknown here, so create via API instead
    const c = await qaClient('del', lng);
    await lbl(page, t(lng, 'auth.email')).fill(c.email);
    await lbl(page, t(lng, 'auth.password')).fill(c.password);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    const d = dialog(page);
    await expect(d.getByText(t(lng, 'account.delete.confirmTitle'))).toBeVisible();
    await d.getByRole('button', { name: t(lng, 'account.cancel'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await button(page, lng, 'account.delete.button').click();
    const confirm = dialog(page).getByRole('button', { name: t(lng, 'account.delete.confirm'), exact: true });
    const understand = await dialog(page).locator('input[type=checkbox]').count();
    await dialog(page).getByLabel(t(lng, 'auth.password'), { exact: true }).fill(c.password + 'x');
    await confirm.click();
    await expect(dialog(page).getByRole('alert').first()).toBeVisible();
    await dialog(page).getByLabel(t(lng, 'auth.password'), { exact: true }).fill(c.password);
    await confirm.click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await lbl(page, t(lng, 'auth.email')).fill(c.email);
    await lbl(page, t(lng, 'auth.password')).fill(c.password);
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
    return `"I understand" checkbox count in dialog: ${understand}; sign-in after deletion refused`;
  });
  await rec.check('CW-24b active service blocks deletion (qa client, not a uat account)', async () => {
    const c = await qaClient('delact', lng), f = await qaFreelancer('delact', lng);
    const pr = await qaProject(c, 'delact');
    await startWork(f as never, pr.designId);
    await page.goto('/auth/sign-in');
    await lbl(page, t(lng, 'auth.email')).fill(c.email);
    await lbl(page, t(lng, 'auth.password')).fill(c.password);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/client/);
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    await dialog(page).getByLabel(t(lng, 'auth.password'), { exact: true }).fill(c.password);
    await dialog(page).getByRole('button', { name: t(lng, 'account.delete.confirm'), exact: true }).click();
    await expect(page.getByText(t(lng, 'errors.account_has_active_services'))).toBeVisible();
    return 'message shown, account kept (uat-client-ar not used: a failing guard would delete a demo account)';
  });
  rec.save();
});
