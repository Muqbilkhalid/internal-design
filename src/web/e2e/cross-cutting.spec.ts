// Group "cross-cutting": layout sweep and network/storage checks (B1-WEB-43, 44). About 1 min per language.
import { adminCookieSignIn, button, dialog, expect, expectCleanText, go, qaEmail, qaPassword, registerClient, signInCookie, test, tr } from './support';

const SIZES = [{ width: 360, height: 740 }, { width: 768, height: 1000 }, { width: 1366, height: 800 }];

test.describe('layout, network and storage', { tag: '@group7' }, () => {
  test('B1-WEB-43 layout sweep at 360, 768 and 1366 px', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'manual', description: 'mirroring of icons, back/close side and long Arabic names need an eye on the screenshots in test-results/ (taken at each size)' });
    const publicPages = ['/auth/sign-in', '/auth/sign-up', '/auth/sign-up/email', '/auth/otp', '/auth/forgot-password'];
    const adminPages = ['/admin', '/admin/freelancers', '/admin/freelancers/new', '/admin/clients', '/admin/admins', '/admin/catalog', '/admin/lookups', '/admin/audit-log', '/admin/account'];
    const noOverflow = async (where: string) => {
      const o = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(o, `horizontal page overflow on ${where}`).toBeLessThanOrEqual(1);
      // Tab moves focus into the page. A lazy page may still be loading right after the navigation, so retry for a few seconds.
      await expect.poll(async () => {
        await page.keyboard.press('Tab');
        return page.evaluate(() => document.activeElement?.tagName);
      }, { message: `focus moves on ${where}`, timeout: 5000 }).not.toBe('BODY');
    };
    for (const size of SIZES) {
      await page.setViewportSize(size);
      for (const url of publicPages) {
        await go(page, lng, url);
        await expectCleanText(page);
        await noOverflow(`${url} @${size.width}`);
      }
    }
    await adminCookieSignIn(page);
    for (const size of SIZES) {
      await page.setViewportSize(size);
      for (const url of adminPages) {
        await go(page, lng, url);
        await expect(page.getByRole('status', { name: tr(lng, 'states.loading') })).toHaveCount(0, { timeout: 15_000 });
        await expectCleanText(page);
        await noOverflow(`${url} @${size.width}`);
      }
      await page.screenshot({ path: `test-results/web-43-${lng}-${size.width}.png`, fullPage: true });
    }
    // Dialogs close with Esc.
    await page.setViewportSize(SIZES[0]);
    await go(page, lng, '/admin/catalog');
    await page.getByRole('button', { name: tr(lng, 'admin.catalog.add'), exact: true }).click();
    await expect(dialog(page)).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
  });

  test('B1-WEB-44 server unreachable, double submit, storage and cookie flags', async ({ page, context, lng }) => {
    test.info().annotations.push({ type: 'not run', description: '(d) real 15-minute token expiry is not waited for; use the unit test of the refresh flow' });
    // (a) API unreachable on sign-in: a message, no blank page.
    // Only the API (/api/v1/): the Vite dev server also serves source files under /src/api/, which must keep loading.
    await page.route('**/api/v1/**', (route) => route.abort('connectionrefused'));
    await go(page, lng, '/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill('x@dsr.local');
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill('Whatever1');
    await button(page, lng, 'auth.submit').click();
    await expect(page.getByText(tr(lng, 'errors.network'))).toBeVisible();
    await expect(page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true })).toBeEnabled();
    await page.unroute('**/api/v1/**');

    // (b) slow network and a double click: one request only, the button is disabled while sending.
    let posts = 0;
    await page.route('**/api/v1/auth/register/email', async (route) => {
      posts++;
      await new Promise((r) => setTimeout(r, 1500));
      await route.continue();
    });
    await go(page, lng, '/auth/sign-up/email');
    await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w44');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(qaEmail('w44'));
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(qaPassword());
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await button(page, lng, 'auth.createAccount').dblclick();
    await expect(page).toHaveURL(/\/auth\/verify-email/, { timeout: 20_000 });
    expect(posts).toBe(1);
    await page.unroute('**/api/v1/auth/register/email');
    await context.clearCookies();

    // (c) storage and cookie: no token in the web storage; rt is HttpOnly + SameSite=Strict (Secure is recorded).
    const c = await registerClient('w44c', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/client');
    await expect(page).toHaveURL(/\/client/);
    const stored = await page.evaluate(() => JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }));
    expect(stored).not.toMatch(/eyJ[A-Za-z0-9_-]{10,}\./);
    const rt = (await context.cookies()).find((k) => k.name === 'rt');
    expect(rt, 'the refresh cookie rt exists').toBeTruthy();
    expect(rt?.httpOnly).toBe(true);
    expect(rt?.sameSite).toBe('Strict');
    test.info().annotations.push({ type: 'recorded', description: `rt Secure flag: ${String(rt?.secure)}` });
  });
});
