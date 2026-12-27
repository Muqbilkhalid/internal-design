// Group "auth-links": email links, codes and recovery (B1-WEB-03, 04, 07, 08, 11, 23, 24, 25). About 1.5 min per language.
import { adminToken, button, call, createFreelancer, e164, expect, expectCleanText, go, outbox, qaEmail, qaMobile, qaPassword, registerClient, registerUnverified, resendRe, test, tr } from './support';

test.describe('auth links and codes', { tag: '@group1' }, () => {
  test('B1-WEB-03 verification link: valid, used, invalid', async ({ page, lng }) => {
    const since = Date.now();
    const c = await registerUnverified('w03', lng);
    const token = (await outbox(c.email, 'email-verification', since)).data.token;
    await go(page, lng, `/auth/verify-email?token=${encodeURIComponent(token)}`);
    await expect(page.getByRole('heading', { name: tr(lng, 'auth.verifiedTitle') })).toBeVisible();
    await expect(page.getByText(tr(lng, 'auth.verifiedBody'))).toBeVisible();
    // Used link: a clear message and the form to ask for a new code.
    await go(page, lng, `/auth/verify-email?token=${encodeURIComponent(token)}`);
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible(); // API answers invalid_or_expired_code for the verify link
    await expect(button(page, lng, 'auth.resend')).toBeVisible();
    // Invalid link.
    await go(page, lng, '/auth/verify-email?token=not-a-real-token');
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    await expectCleanText(page);
  });

  test('B1-WEB-04 verify with the code: wrong code, resend countdown, later', async ({ page, lng }) => {
    // Sign up through the screens: lands on the verify-email prompt, signed in as client.
    const email = qaEmail('w04'), password = qaPassword();
    const since = Date.now();
    await go(page, lng, '/auth/sign-up/email');
    await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w04');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(password);
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/\/auth\/verify-email/);
    const code = (await outbox(email, 'email-verification', since)).data.code;
    // Wrong code: message, field keeps the value.
    const codeField = page.getByLabel(tr(lng, 'auth.code'), { exact: true });
    await codeField.fill(code === '000000' ? '111111' : '000000');
    await button(page, lng, 'auth.verify').click();
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    await expect(codeField).not.toHaveValue('');
    // Change email (needs the password; the API allows it 60 s after the last code, so before any resend):
    // new code to the new address.
    const email2 = qaEmail('w04b');
    test.setTimeout(150_000);
    await page.waitForTimeout(61_000); // the API limits a new code to one per 60 s (429 rate_limited otherwise)
    const since2 = Date.now();
    await button(page, lng, 'auth.changeEmail').click();
    await page.getByLabel(tr(lng, 'auth.newEmail'), { exact: true }).fill(email2);
    await page.getByLabel(tr(lng, 'auth.currentPassword'), { exact: true }).fill(password);
    await button(page, lng, 'auth.changeEmailSubmit').click();
    await expect(page.getByText(tr(lng, 'auth.emailChanged', { email: email2 }))).toBeVisible();
    await expectCleanText(page);
    // The resend button now shows the countdown.
    await expect(page.getByRole('button', { name: resendRe(lng) })).toBeDisabled();
    // The right code from the new address signs the user in (no password asked) and opens the client area.
    const code2 = (await outbox(email2, 'email-verification', since2)).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code2);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
    await expectCleanText(page);
  });

  test('P8M7-WEB-01 sign-in of an unverified sign-up opens the code screen; the code signs in', async ({ page, lng }) => {
    const c = await registerUnverified('p8a', lng);
    const since = Date.now();
    await go(page, lng, '/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(c.email);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(c.password);
    await button(page, lng, 'auth.submit').click();
    await expect(page).toHaveURL(/\/auth\/verify-email/);
    await expect(page.getByText(tr(lng, 'auth.verifyRequiredNote'))).toBeVisible();
    await expect(page.getByLabel(tr(lng, 'auth.email'), { exact: true })).toHaveValue(c.email);
    await expectCleanText(page);
    await page.getByRole('button', { name: tr(lng, 'auth.resend'), exact: true }).click();
    const code = (await outbox(c.email, 'email-verification', since)).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/client/);
  });

  test('P8M7-WEB-02 a wrong password of an unverified sign-up is a plain sign-in error (nothing leaks)', async ({ page, lng }) => {
    const c = await registerUnverified('p8b', lng);
    await go(page, lng, '/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(c.email);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(c.password + 'x');
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(tr(lng, 'auth.invalidCredentials'))).toBeVisible();
    await expect(page).toHaveURL(/\/auth\/sign-in/);
  });

  test('B1-WEB-07 mobile sign-in: existing number, new number', async ({ page, lng }) => {
    const fl = await createFreelancer('w07', lng); // accepted invitation, mobile 05xxxxxxxx
    // Existing number typed as 05xxxxxxxx.
    let since = Date.now();
    await go(page, lng, '/auth/otp');
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(fl.mobile!);
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/\/auth\/otp\/verify/);
    await expect(page.getByText(fl.mobile!.slice(-4)).first()).toBeVisible();
    await expect(page.getByRole('button', { name: resendRe(lng) })).toBeDisabled();
    let code = (await outbox(fl.mobile!, 'otp-sign-in', since, 'sms')).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/freelancer/);
    await button(page, lng, 'nav.signOut').click();
    // Wait until the sign-out has finished (the logout call revokes the cookie); a navigation too early restores the session.
    await expect(page).toHaveURL(/\/auth\//);
    // New number typed as +9665xxxxxxxx: needs name and consent.
    const fresh = qaMobile();
    since = Date.now();
    await go(page, lng, '/auth/otp');
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(e164(fresh));
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/\/auth\/otp\/verify/);
    code = (await outbox(fresh, 'otp-sign-in', since, 'sms')).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/auth\/complete-profile/);
    await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w07');
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await button(page, lng, 'auth.createAccount').click();
    await expect(page).toHaveURL(/\/client/);
  });

  test('B1-WEB-08 mobile code errors', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'not run', description: 'expired code (wait 5 min) is not waited for' });
    await go(page, lng, '/auth/otp');
    const mobile = page.getByLabel(tr(lng, 'auth.mobile'), { exact: true });
    await mobile.fill('12345');
    await button(page, lng, 'auth.sendCode').click();
    await expect(page.getByText(tr(lng, 'fieldErrors.invalid_saudi_mobile'))).toBeVisible();
    await expect(page).toHaveURL(/\/auth\/otp$/);
    const fresh = qaMobile();
    await mobile.fill(fresh);
    await button(page, lng, 'auth.sendCode').click();
    await expect(page).toHaveURL(/\/auth\/otp\/verify/);
    const codeField = page.getByLabel(tr(lng, 'auth.code'), { exact: true });
    await codeField.fill('000000');
    await button(page, lng, 'auth.verify').click();
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    await expect(page.getByRole('button', { name: resendRe(lng) })).toBeDisabled(); // resend waits
    await expectCleanText(page);
  });

  test('B1-WEB-11 Google and Apple buttons', async ({ page, lng }) => {
    const errors: string[] = [];
    page.on('pageerror', (e) => errors.push(e.message));
    for (const url of ['/auth/sign-in', '/auth/sign-up']) {
      await go(page, lng, url);
      await expect(page.getByText(tr(lng, 'auth.external.google')).or(page.getByText(tr(lng, 'auth.external.googleNotConfigured'))).first()).toBeVisible();
      await expect(page.getByText(tr(lng, 'auth.external.apple')).or(page.getByText(tr(lng, 'auth.external.appleNotConfigured'))).first()).toBeVisible();
    }
    expect(errors).toEqual([]);
  });

  test('B1-WEB-23 invitation link: mismatch, weak, valid, reused, no token', async ({ page, lng }) => {
    const fl = await createFreelancer('w23', lng, false);
    const link = `/auth/invitation?token=${encodeURIComponent(fl.token!)}`;
    await go(page, lng, link);
    const pw = page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true });
    const confirm = page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true });
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await pw.fill(fl.password);
    await confirm.fill(`${fl.password}x`);
    await button(page, lng, 'auth.invitationSubmit').click();
    await expect(page.getByText(tr(lng, 'auth.validation.passwordMismatch'))).toBeVisible();
    await pw.fill('abc');
    await confirm.fill('abc');
    await button(page, lng, 'auth.invitationSubmit').click();
    await expect(page.getByText(tr(lng, 'fieldErrors.too_short'))).toBeVisible();
    await pw.fill(fl.password);
    await confirm.fill(fl.password);
    await button(page, lng, 'auth.invitationSubmit').click();
    await expect(page).toHaveURL(/\/freelancer/);
    // Same link again and a link without a token: clear message, no crash.
    await go(page, lng, link);
    // The page shows the used/expired message after the form is submitted (the API checks the token then).
    await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).fill(fl.password);
    await page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true }).fill(fl.password);
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await button(page, lng, 'auth.invitationSubmit').click();
    await expect(page.getByRole('heading', { name: tr(lng, 'auth.invitationUsedTitle') }).or(page.getByRole('heading', { name: tr(lng, 'auth.invitationExpiredTitle') }))).toBeVisible();
    await go(page, lng, '/auth/invitation');
    await expect(page.getByRole('heading', { name: tr(lng, 'auth.invitationExpiredTitle') })).toBeVisible();
    await expectCleanText(page);
  });

  test('B1-WEB-24 invited admin: password, then the MFA screen', async ({ page, lng }) => {
    const email = qaEmail('w24'), password = qaPassword();
    let since = Date.now();
    const r = await call('POST', '/api/v1/admin/admins', { fullName: 'QA P3M7 w24', email, mobile: null, preferredLanguage: lng.toUpperCase() }, await adminToken());
    expect(r.status).toBe(201);
    const token = (await outbox(email, 'invitation', since)).data.token;
    await go(page, lng, `/auth/invitation?token=${encodeURIComponent(token)}`);
    await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).fill(password);
    await page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true }).fill(password);
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    since = Date.now();
    await button(page, lng, 'auth.invitationSubmit').click();
    // Either the invitation itself leads to the MFA step, or the admin signs in afterwards: both must show the MFA screen.
    if (!/\/auth\/mfa/.test(page.url())) {
      await page.waitForURL(/\/auth\/(mfa|sign-in)/);
      if (/sign-in/.test(page.url())) {
        await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
        await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(password);
        await button(page, lng, 'auth.submit').click();
      }
    }
    await expect(page).toHaveURL(/\/auth\/mfa/);
    const code = (await outbox(email, 'admin-mfa', since)).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/admin/);
  });

  test('B1-WEB-25 forgot and reset password', async ({ page, lng }) => {
    const c = await registerClient('w25', lng);
    for (const email of [c.email, qaEmail('w25-unknown')]) {
      await go(page, lng, '/auth/forgot-password');
      await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
      const since = Date.now();
      await button(page, lng, 'auth.sendLink').click();
      await expect(page.getByText(tr(lng, 'auth.forgotSent'))).toBeVisible(); // same text for both
      if (email === c.email) {
        const token = (await outbox(c.email, 'password-reset', since)).data.token;
        const next = qaPassword();
        const link = `/auth/reset-password?token=${encodeURIComponent(token)}`;
        await go(page, lng, link);
        await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).fill(next);
        await page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true }).fill(next);
        await button(page, lng, 'auth.resetSubmit').click();
        await expect(page.getByRole('heading', { name: tr(lng, 'auth.resetDoneTitle') })).toBeVisible();
        // Old link again: message and a way to ask for a new one.
        await go(page, lng, link);
        await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).fill(next);
        await page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true }).fill(next);
        await button(page, lng, 'auth.resetSubmit').click();
        await expect(page.getByRole('heading', { name: tr(lng, 'auth.resetExpiredTitle') })).toBeVisible();
        await expect(page.getByRole('link', { name: tr(lng, 'auth.requestNewLink') })).toBeVisible();
        // The new password signs in.
        const login = await call('POST', '/api/v1/auth/login/email', { email: c.email, password: next, clientType: 'mobile' });
        expect(login.status).toBe(200);
      }
    }
  });
});
