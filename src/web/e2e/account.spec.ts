// Group "account": the account page (B1-WEB-16 to 22). About 1.5 min per language.
import { readFileSync } from 'node:fs';
import { adminCookieSignIn, button, call, createFreelancer, dialog, expect, expectCleanText, go, outbox, qaMobile, registerClient, signInCookie, test, tr } from './support';

test.describe('account page', { tag: '@group4' }, () => {
  test('B1-WEB-16 linked logins list and unlink guard', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'not run', description: 'link/unlink with a real Google/Apple account needs the client\'s Firebase/Apple projects' });
    const c = await registerClient('w16', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/client/account');
    await expect(page.getByRole('heading', { name: tr(lng, 'account.logins.title') })).toBeVisible();
    await expect(page.getByText(tr(lng, 'account.logins.notLinked'))).toHaveCount(2); // Google and Apple, none linked
    // With no provider IDs configured the link buttons are disabled or a "not configured" note is shown, never a crash.
    const notConfigured = page.getByText(tr(lng, 'account.logins.notConfigured'));
    const link = page.getByRole('button', { name: tr(lng, 'account.logins.link'), exact: true });
    expect((await notConfigured.count()) + (await link.count())).toBeGreaterThan(0);
    await expectCleanText(page);
  });

  test('B1-WEB-17 profile name: valid, empty, too long', async ({ page, lng }) => {
    const c = await registerClient('w17', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/client/account');
    const name = page.getByLabel(tr(lng, 'account.profile.fullName'), { exact: true });
    await name.fill('QA P3M7 renamed');
    await button(page, lng, 'account.profile.save').click();
    await expect(page.getByText(tr(lng, 'account.profile.saved'))).toBeVisible();
    await name.fill('');
    await button(page, lng, 'account.profile.save').click();
    await expect(page.getByText(tr(lng, 'auth.validation.nameRequired')).or(page.getByText(tr(lng, 'fieldErrors.required'))).first()).toBeVisible();
    await name.fill('x'.repeat(260));
    await button(page, lng, 'account.profile.save').click();
    const tooLong = page.getByText(tr(lng, 'fieldErrors.too_long'));
    const kept = (await name.inputValue()).length;
    if (!(await tooLong.count())) expect(kept, 'the field must cap the length or show a message').toBeLessThanOrEqual(200);
  });

  test('B1-WEB-18 download my data', async ({ page, lng }) => {
    const c = await registerClient('w18', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/client/account');
    const [download] = await Promise.all([page.waitForEvent('download'), button(page, lng, 'account.export.button').click()]);
    const file = await download.path();
    const text = readFileSync(file, 'utf8');
    const json = JSON.parse(text) as Record<string, unknown>;
    expect(Object.keys(json).length, `keys: ${Object.keys(json).join(',')}`).toBeGreaterThanOrEqual(6);
    expect(text).not.toMatch(/passwordHash|refreshToken|accessToken|"token"/i);
    await expect(page.getByText(tr(lng, 'account.export.done'))).toBeVisible();
  });

  test('B1-WEB-19 delete account: wrong password, then right password', async ({ page, lng }) => {
    const c = await registerClient('w19', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    const dlg = dialog(page);
    await expect(dlg.getByText(tr(lng, 'account.delete.confirmTitle'))).toBeVisible();
    const confirm = dlg.getByRole('button', { name: tr(lng, 'account.delete.confirm'), exact: true });
    await expect(confirm).toBeDisabled(); // nothing to confirm until the password is typed
    await dlg.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(`${c.password}-wrong`);
    await confirm.click();
    await expect(dlg.getByRole('alert').or(dlg.locator('[role="alert"], .text-error')).first()).toBeVisible();
    expect((await call('POST', '/api/v1/auth/login/email', { email: c.email, password: c.password, clientType: 'mobile' })).status).toBe(200); // nothing deleted
    await dlg.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(c.password);
    await confirm.click();
    await expect(page).toHaveURL(/\/auth\/sign-in/);
    expect((await call('POST', '/api/v1/auth/login/email', { email: c.email, password: c.password, clientType: 'mobile' })).status).toBe(401);
    const stored = await page.evaluate(() => JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }));
    expect(stored).not.toMatch(/eyJ[A-Za-z0-9_-]{10,}\./);
  });

  test('B1-WEB-20 delete an OTP-only account with the SMS code', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'partial', description: 'no_confirmed_mobile text is only checked in the locale files' });
    expect(tr(lng, 'errors.no_confirmed_mobile').length).toBeGreaterThan(0);
    // Create the account through the screens: new mobile, code, profile.
    const mobile = qaMobile();
    let since = Date.now();
    await go(page, lng, '/auth/otp');
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(mobile);
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/\/auth\/otp\/verify/);
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill((await outbox(mobile, 'otp-sign-in', since, 'sms')).data.code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/auth\/complete-profile/);
    await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w20');
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/\/client/);
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    const dlg = dialog(page);
    since = Date.now();
    await dlg.getByRole('button', { name: tr(lng, 'account.reauth.sendCode'), exact: true }).click();
    const code = (await outbox(mobile, 'otp-reauth', since, 'sms')).data.code;
    await dlg.getByLabel(tr(lng, 'account.reauth.code'), { exact: true }).fill(code);
    await dlg.getByRole('button', { name: tr(lng, 'account.delete.confirm'), exact: true }).click();
    await expect(page).toHaveURL(/\/auth\/sign-in/);
  });

  test('B1-WEB-21 freelancer and admin have no delete action', async ({ page, lng }) => {
    const fl = await createFreelancer('w21', lng);
    await signInCookie(page, fl.email, fl.password);
    await go(page, lng, '/freelancer/account');
    await expect(page.getByRole('heading', { name: tr(lng, 'account.title') })).toBeVisible();
    await expect(page.getByRole('button', { name: tr(lng, 'account.delete.button'), exact: true })).toHaveCount(0);
    await button(page, lng, 'nav.signOut').click();
    await expect(page).toHaveURL(/\/auth\/sign-in/);
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/account');
    await expect(page.getByRole('heading', { name: tr(lng, 'account.title') })).toBeVisible();
    await expect(page.getByRole('button', { name: tr(lng, 'account.delete.button'), exact: true })).toHaveCount(0);
  });

  test('B1-WEB-22 "cannot delete now" text exists in both languages', async ({ lng }) => {
    test.info().annotations.push({ type: 'carry-over B2', description: 'live check needs projects with services in progress' });
    expect(tr(lng, 'errors.account_has_active_services').length).toBeGreaterThan(10);
  });
});
