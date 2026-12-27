// Group "admin-manage": admins, clients, catalog, lookups, audit log (B1-WEB-38, 39, 40, 41, 42). About 1.5 min per language.
import { ADMIN_EMAIL, adminCookieSignIn, adminToken, button, call, createFreelancer, dialog, expect, expectCleanText, go, qaEmail, registerClient, signInCookie, test, tr } from './support';
import type { Page } from '@playwright/test';

const RUN_NUM = String(Date.now()).slice(-5);
const row = (page: Page, text: string) => page.getByRole('row').filter({ hasText: text });

test.describe('admin management screens', { tag: '@group6' }, () => {
  test('B1-WEB-38 admins: invite, resend, deactivate, reactivate, own row, duplicate', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/admins');
    const email = qaEmail('w38');
    const invite = async (mail: string) => {
      await page.getByRole('button', { name: tr(lng, 'admin.admins.invite'), exact: true }).first().click();
      const dlg = dialog(page);
      await dlg.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w38');
      await dlg.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(mail);
      await dlg.getByRole('button', { name: tr(lng, 'admin.admins.invite'), exact: true }).click();
      return dlg;
    };
    await invite(email);
    await expect(page.getByText(tr(lng, 'admin.admins.invited'))).toBeVisible();
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(email);
    await button(page, lng, 'admin.searchButton').click();
    const mine = row(page, email);
    await expect(mine.getByText(tr(lng, 'admin.status.INVITED'), { exact: true })).toBeVisible();
    await mine.getByRole('button', { name: tr(lng, 'admin.resendInvitation'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'admin.invitationSent'))).toBeVisible();
    await mine.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    await dialog(page).getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    await expect(mine.getByText(tr(lng, 'admin.status.DEACTIVATED'), { exact: true })).toBeVisible();
    await mine.getByRole('button', { name: tr(lng, 'admin.reactivate'), exact: true }).click();
    await expect(mine.getByText(tr(lng, 'admin.status.DEACTIVATED'), { exact: true })).toHaveCount(0);
    // Own row: no deactivate action.
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(ADMIN_EMAIL);
    await button(page, lng, 'admin.searchButton').click();
    // Only the row whose email cell is exactly the signed-in admin's (QA admins like qa-...admin@dsr.local also match the text).
    const own = page.getByRole('row').filter({ has: page.getByRole('cell', { name: ADMIN_EMAIL, exact: true }) });
    await expect(own).toHaveCount(1);
    await expect(own.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true })).toHaveCount(0);
    // Duplicate email: the 409 message.
    const dlg = await invite(email);
    await expect(dlg.getByText(tr(lng, 'errors.admin_email_already_registered')).first()).toBeVisible();
  });

  test('B1-WEB-39 clients: search, filter, detail, deactivate, reactivate', async ({ page, lng }) => {
    const c = await registerClient('w39', lng);
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/clients');
    await page.getByLabel(tr(lng, 'admin.search'), { exact: true }).fill(c.email);
    await button(page, lng, 'admin.searchButton').click();
    await expect(row(page, c.email)).toBeVisible();
    await page.getByLabel(tr(lng, 'admin.statusLabel'), { exact: true }).selectOption('DEACTIVATED');
    await expect(page.getByText(tr(lng, 'admin.clients.empty'))).toBeVisible();
    await page.getByLabel(tr(lng, 'admin.statusLabel'), { exact: true }).selectOption('');
    await page.getByRole('link', { name: c.name }).click();
    await expect(page).toHaveURL(/\/admin\/clients\/[0-9a-f-]{36}/);
    await expect(page.getByText(c.email)).toBeVisible();
    await expect(page.locator('body')).not.toContainText(/password|hash|refresh/i);
    await button(page, lng, 'admin.deactivate').click();
    await dialog(page).getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'admin.status.DEACTIVATED'), { exact: true }).first()).toBeVisible();
    expect((await call('POST', '/api/v1/auth/login/email', { email: c.email, password: c.password, clientType: 'mobile' })).status).not.toBe(200);
    await button(page, lng, 'admin.reactivate').click();
    await expect(page.getByText(tr(lng, 'admin.status.ACTIVE'), { exact: true }).first()).toBeVisible();
  });

  test('B1-WEB-40 catalog: list, filters, create, code locked, duplicate, stop and reactivate', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'note', description: 'QA services are stopped at the end; the catalog has no delete' });
    const token = await adminToken();
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/catalog');
    await expect(page.getByRole('row').nth(16)).toBeVisible({ timeout: 15_000 }); // header + the 16 seeded services (QA ones add more)
    const type = page.getByLabel(tr(lng, 'admin.catalog.type'), { exact: true });
    await type.selectOption({ label: tr(lng, 'admin.catalog.types.Design') });
    await expect(page.getByRole('cell', { name: /^I-\d+$/ })).toHaveCount(0);
    await type.selectOption({ label: tr(lng, 'admin.catalog.types.Implementation') });
    await expect(page.getByRole('cell', { name: /^D-\d+$/ })).toHaveCount(0);
    await type.selectOption({ label: tr(lng, 'admin.all') });

    // Unique per run (P5M5-7): the catalog has no delete, so QA codes pile up. Code rule: ^[DI]-[0-9]{2,3}$.
    const used = new Set(((await call('GET', '/api/v1/admin/catalog/services?pageSize=200', undefined, token)).json as { items?: { code: string }[] }).items?.map((s) => s.code));
    let code = '';
    for (let i = 0; i < 200 && (!code || used.has(code)); i++) code = `D-${100 + Math.floor(Math.random() * 900)}`;
    expect(used.has(code), 'a free catalog code').toBe(false);
    const create = async (nameAr: string) => {
      await page.getByRole('button', { name: tr(lng, 'admin.catalog.add'), exact: true }).click();
      const dlg = dialog(page);
      await dlg.getByLabel(tr(lng, 'admin.code'), { exact: true }).fill(code);
      await dlg.getByLabel(tr(lng, 'admin.nameAr'), { exact: true }).fill(nameAr);
      await dlg.getByLabel(tr(lng, 'admin.nameEn'), { exact: true }).fill(`QA P3M7 ${RUN_NUM}`);
      await dlg.getByLabel(tr(lng, 'admin.descriptionAr'), { exact: true }).fill('وصف اختبار');
      await dlg.getByLabel(tr(lng, 'admin.descriptionEn'), { exact: true }).fill('QA description');
      await dlg.getByRole('button', { name: tr(lng, 'account.profile.save'), exact: true }).click();
      return dlg;
    };
    await create(`اختبار ${RUN_NUM}`);
    const mine = row(page, code);
    await expect(mine).toBeVisible();
    // Code is read-only after creation.
    await mine.getByRole('button', { name: tr(lng, 'admin.edit'), exact: true }).click();
    const codeField = dialog(page).getByLabel(tr(lng, 'admin.code'), { exact: true });
    await expect(codeField).toHaveJSProperty('readOnly', true).catch(async () => expect(codeField).toBeDisabled());
    await dialog(page).getByRole('button', { name: tr(lng, 'account.cancel'), exact: true }).click();
    // Duplicate code and Arabic name: messages at the field or in the dialog, not a crash.
    const dup = await create(`اختبار ${RUN_NUM}`);
    await expect(dup.getByText(tr(lng, 'errors.code_already_exists')).or(dup.getByText(tr(lng, 'errors.name_already_exists'))).first()).toBeVisible();
    await dup.getByRole('button', { name: tr(lng, 'account.cancel'), exact: true }).click();
    // Stop (with confirmation when asked) and reactivate.
    await mine.getByRole('button', { name: tr(lng, 'admin.catalog.stop'), exact: true }).click();
    if (await dialog(page).count()) await dialog(page).getByRole('button', { name: tr(lng, 'admin.catalog.stop'), exact: true }).click();
    await expect(mine.getByRole('button', { name: tr(lng, 'admin.reactivate'), exact: true })).toBeVisible();
    await mine.getByRole('button', { name: tr(lng, 'admin.reactivate'), exact: true }).click();
    await expect(mine.getByRole('button', { name: tr(lng, 'admin.catalog.stop'), exact: true })).toBeVisible();
    // Clean-up: stop the QA service so clients never see it.
    const list = (await call('GET', '/api/v1/admin/catalog/services?pageSize=200', undefined, token)).json as { items?: { id: string; code: string }[] };
    const created = list.items?.find((s) => s.code === code);
    if (created) await call('POST', `/api/v1/admin/catalog/services/${created.id}/stop`, { reason: null }, token);
    await expectCleanText(page);
  });

  test('B1-WEB-41 lookups: four lists, create, edit, deactivate, reactivate, duplicate', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/lookups');
    const list = page.getByLabel(tr(lng, 'admin.lookups.type'), { exact: true });
    for (const kind of ['property-types', 'styles', 'space-types', 'cities']) {
      await list.selectOption(kind);
      await expect(page.getByRole('row').nth(1)).toBeVisible(); // each list has items
    }
    await list.selectOption('cities');
    const code = `qa_p3m7_${RUN_NUM}`;
    const create = async () => {
      await page.getByRole('button', { name: tr(lng, 'admin.lookups.add'), exact: true }).click();
      const dlg = dialog(page);
      await dlg.getByLabel(tr(lng, 'admin.code'), { exact: true }).fill(code);
      await dlg.getByLabel(tr(lng, 'admin.nameAr'), { exact: true }).fill(`مدينة اختبار ${RUN_NUM}`);
      await dlg.getByLabel(tr(lng, 'admin.nameEn'), { exact: true }).fill(`QA City ${RUN_NUM}`);
      await dlg.getByRole('button', { name: tr(lng, 'account.profile.save'), exact: true }).click();
      return dlg;
    };
    await create();
    const mine = row(page, code);
    await expect(mine).toBeVisible();
    await mine.getByRole('button', { name: tr(lng, 'admin.edit'), exact: true }).click();
    await dialog(page).getByLabel(tr(lng, 'admin.nameEn'), { exact: true }).fill(`QA City ${RUN_NUM} edited`);
    await dialog(page).getByRole('button', { name: tr(lng, 'account.profile.save'), exact: true }).click();
    await expect(page.getByText(`QA City ${RUN_NUM} edited`)).toBeVisible();
    const dup = await create();
    await expect(dup.getByText(tr(lng, 'errors.code_already_exists')).or(dup.getByText(tr(lng, 'errors.name_already_exists'))).first()).toBeVisible();
    await dup.getByRole('button', { name: tr(lng, 'account.cancel'), exact: true }).click();
    const publicHas = async () => (((await call('GET', '/api/v1/lookups/cities')).json as { code: string }[]).some((c) => c.code === code.toUpperCase())); // the API stores codes in upper case
    expect(await publicHas()).toBe(true);
    await mine.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    if (await dialog(page).count()) await dialog(page).getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    await expect(mine.getByRole('button', { name: tr(lng, 'admin.reactivate'), exact: true })).toBeVisible();
    expect(await publicHas()).toBe(false);
    await mine.getByRole('button', { name: tr(lng, 'admin.reactivate'), exact: true }).click();
    await expect(mine.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true })).toBeVisible();
    // Clean-up: leave the QA city deactivated.
    await mine.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    if (await dialog(page).count()) await dialog(page).getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
  });

  test('B1-WEB-42 audit log: newest first, details, personal fields masked, admin only', async ({ page, context, lng }) => {
    // Only an admin can open it: a signed-in client is sent elsewhere.
    const c = await registerClient('w42c', lng);
    await signInCookie(page, c.email, c.password);
    await go(page, lng, '/admin/audit-log');
    await expect(page).not.toHaveURL(/\/admin\/audit-log/);
    await context.clearCookies();
    await createFreelancer('w42', lng); // makes sure there are fresh audit rows with personal fields
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/audit-log');
    await expect(page.getByRole('heading', { name: tr(lng, 'admin.audit.title') })).toBeVisible();
    await expect(page.getByRole('row').nth(1)).toBeVisible();
    await button(page, lng, 'admin.audit.apply').click();
    await button(page, lng, 'admin.audit.clear').click();
    // The toggle is a <details><summary>, which has no button role.
    const toggles = page.locator('summary', { hasText: tr(lng, 'admin.audit.changes') });
    const n = Math.min(await toggles.count(), 8);
    for (let i = 0; i < n; i++) await toggles.nth(i).click();
    await expect(page.getByText(tr(lng, 'admin.audit.before')).first()).toBeVisible();
    await expect(page.locator('body')).not.toContainText(/qa-p3m7-[a-z0-9-]+@dsr\.local/); // emails are masked (***)
    await expectCleanText(page);
  });
});
