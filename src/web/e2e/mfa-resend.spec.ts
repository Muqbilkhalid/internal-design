// Group "mfa-resend": B1-WEB-26 alone, because the resend countdown makes it last about 75 s per language.
import { ADMIN_EMAIL, adminPassword, button, expect, expectCleanText, outbox, resendRe, signInUi, test, tr } from './support';

test.describe('admin MFA resend', { tag: '@group2' }, () => {
  test('B1-WEB-26 admin sign-in: MFA screen, wrong code, resend (new code works), right code', async ({ page, lng }) => {
    test.setTimeout(150_000);
    let since = Date.now();
    await signInUi(page, lng, ADMIN_EMAIL, adminPassword());
    await expect(page).toHaveURL(/\/auth\/mfa/);
    // Masked target shown (the lead text with a masked address, never the full email).
    await expect(page.locator('body')).toContainText(/[*•●]/);
    await expect(page.locator('body')).not.toContainText(ADMIN_EMAIL);
    const first = (await outbox(ADMIN_EMAIL, 'admin-mfa', since)).data.code;

    // Wrong code: message, the field keeps the typed value.
    const codeField = page.getByLabel(tr(lng, 'auth.code'), { exact: true });
    const wrong = first === '000000' ? '111111' : '000000';
    await codeField.fill(wrong);
    await button(page, lng, 'auth.verify').click();
    await expect(page.getByText(tr(lng, 'errors.invalid_or_expired_code'))).toBeVisible();
    await expect(codeField).toHaveValue(wrong);

    // Resend waits: disabled with the countdown, then works and replaces the challenge (P3M6-10).
    await expect(page.getByRole('button', { name: resendRe(lng) })).toBeDisabled();
    since = Date.now();
    await expect(page.getByRole('button', { name: tr(lng, 'auth.resend'), exact: true })).toBeEnabled({ timeout: 90_000 });
    await page.getByRole('button', { name: tr(lng, 'auth.resend'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'auth.codeResent'))).toBeVisible();
    const second = (await outbox(ADMIN_EMAIL, 'admin-mfa', since)).data.code;
    await codeField.fill(second);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/admin/);
    await expectCleanText(page);
  });
});
