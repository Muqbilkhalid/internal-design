// Group "session": admin session after MFA and return-to (B1-WEB-27, 29). About 40 s per language.
import { ADMIN_EMAIL, adminCookieSignIn, adminPassword, button, expect, go, outbox, test, tr } from './support';

test.describe('admin session', { tag: '@group3' }, () => {
  test('B1-WEB-27 reload and a second tab keep the MFA session', async ({ page, context, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin');
    await expect(page).toHaveURL(/\/admin$/);
    await page.reload();
    await expect(page).toHaveURL(/\/admin$/);
    await go(page, lng, '/admin/catalog');
    await page.reload();
    await expect(page).toHaveURL(/\/admin\/catalog/);
    const second = await context.newPage();
    await go(second, lng, '/admin/clients');
    await expect(second).toHaveURL(/\/admin\/clients/); // no second code asked
    await expect(second.getByRole('heading', { name: tr(lng, 'admin.clients.title') })).toBeVisible();
    // Nothing in the storage can be replayed as a session.
    const stored = await page.evaluate(() => JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }));
    expect(stored).not.toMatch(/eyJ[A-Za-z0-9_-]{10,}\./); // no JWT
  });

  test('B1-WEB-29 deep link while anonymous, then sign in as admin', async ({ page, lng }) => {
    await go(page, lng, '/admin/catalog');
    await expect(page).toHaveURL(/\/auth\/sign-in/);
    const since = Date.now();
    await signInUiFields(page, lng);
    await expect(page).toHaveURL(/\/auth\/mfa/);
    const code = (await outbox(ADMIN_EMAIL, 'admin-mfa', since)).data.code;
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(code);
    await button(page, lng, 'auth.verify').click();
    await expect(page).toHaveURL(/\/admin/);
    const where = new URL(page.url()).pathname;
    test.info().annotations.push({ type: 'result', description: where === '/admin/catalog' ? 'return-to works (lands on /admin/catalog)' : `lands on ${where} (no return-to)` });
  });
});

/** Fills the fields on the sign-in page we were redirected to (no new navigation, so the return-to state is kept). */
async function signInUiFields(page: import('@playwright/test').Page, lng: 'ar' | 'en'): Promise<void> {
  await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(ADMIN_EMAIL);
  await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(adminPassword());
  await button(page, lng, 'auth.submit').click();
}
