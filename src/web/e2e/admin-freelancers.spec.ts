// Group "admin-freelancers": sign-in of deactivated users and the freelancer screens
// (B1-WEB-30, 31, 32, 33, 34, 35, 37). About 1.5 min per language.
import { adminCookieSignIn, adminToken, button, call, cityList, createAdmin, createFreelancer, dialog, expect, expectCleanText, go, nameOf, outbox, qaEmail, qaMobile, qaPassword, registerClient, serviceList, setStatus, signInUi, test, tr } from './support';

test.describe('admin freelancers', { tag: '@group5' }, () => {
  test('B1-WEB-30 deactivated client, freelancer and admin cannot sign in', async ({ page, lng }) => {
    const client = await registerClient('w30c', lng);
    const freelancer = await createFreelancer('w30f', lng);
    const admin = await createAdmin('w30a', lng);
    expect(await setStatus('clients', client.id, 'deactivate', 'qa')).toBeLessThan(300);
    expect(await setStatus('freelancers', freelancer.id, 'deactivate', 'qa')).toBeLessThan(300);
    expect(await setStatus('admins', admin.id, 'deactivate', 'qa')).toBeLessThan(300);
    for (const who of [client, freelancer, admin]) {
      await signInUi(page, lng, who.email, who.password);
      await expect(page.getByText(tr(lng, 'errors.account_deactivated'))).toBeVisible();
      await expect(page.getByText(tr(lng, 'auth.invalidCredentials'))).toHaveCount(0);
      await expect(page).toHaveURL(/\/auth\/sign-in/);
    }
  });

  test('B1-WEB-31 freelancer list: columns, search, filters, empty, clear', async ({ page, lng }) => {
    test.info().annotations.push({ type: 'finding', description: 'the list has no services, cities or rating columns (case text expects them); paging needs more than one page of data' });
    const run = Date.now().toString(36); // unique names: earlier runs leave their freelancers behind
    const a = await createFreelancer('w31a', lng, true, `QA P3M7 Alpha31 ${run}`);
    await createFreelancer('w31b', lng, false, `QA P3M7 Beta31 ${run}`);
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/freelancers');
    for (const key of ['admin.name', 'admin.contact', 'admin.freelancers.workRole', 'admin.statusLabel', 'admin.freelancers.workload']) {
      await expect(page.getByRole('columnheader', { name: tr(lng, key), exact: true })).toBeVisible();
    }
    const search = page.getByLabel(tr(lng, 'admin.search'), { exact: true });
    await search.fill(`Alpha31 ${run}`);
    await button(page, lng, 'admin.searchButton').click();
    await expect(page.getByRole('link', { name: a.name })).toBeVisible();
    await expect(page.getByRole('link', { name: `QA P3M7 Beta31 ${run}` })).toHaveCount(0);
    // Status filter combines with the search.
    await page.getByLabel(tr(lng, 'admin.statusLabel'), { exact: true }).selectOption('INVITED');
    await expect(page.getByText(tr(lng, 'admin.freelancers.empty'))).toBeVisible();
    // Empty result, then clear the filters.
    await search.fill('zzz-no-such-freelancer');
    await button(page, lng, 'admin.searchButton').click();
    await expect(page.getByText(tr(lng, 'admin.freelancers.empty'))).toBeVisible();
    await page.getByLabel(tr(lng, 'admin.statusLabel'), { exact: true }).selectOption('');
    await search.fill(`Beta31 ${run}`);
    await button(page, lng, 'admin.searchButton').click();
    await expect(page.getByRole('cell', { name: tr(lng, 'admin.status.INVITED'), exact: true }).first()).toBeVisible();
    await expectCleanText(page);
  });

  test('B1-WEB-32 new freelancer: empty submit, invalid fields, role-driven services, valid', async ({ page, lng }) => {
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/freelancers/new');
    await button(page, lng, 'admin.freelancers.createAndInvite').click();
    await expect(page.getByText(tr(lng, 'admin.freelancers.rolesRequired'))).toBeVisible();
    // Services and cities (exact: the roles message "Choose at least one work role" contains the same words).
    await expect(page.getByText(tr(lng, 'fieldErrors.at_least_one'), { exact: true })).toHaveCount(2);
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill('not-an-email');
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill('123');
    await button(page, lng, 'admin.freelancers.createAndInvite').click();
    await expect(page.getByText(tr(lng, 'fieldErrors.invalid_saudi_mobile'))).toBeVisible();
    // The service picker follows the role: Designer shows only design services.
    const services = await serviceList();
    const design = services.find((s) => s.type === 'Design')!;
    const impl = services.find((s) => s.type === 'Implementation')!;
    await page.getByLabel(tr(lng, 'admin.workRole.Designer'), { exact: true }).check();
    await expect(page.getByLabel(nameOf(design, lng), { exact: true })).toBeVisible();
    await expect(page.getByLabel(nameOf(impl, lng), { exact: true })).toHaveCount(0);
    // Valid data.
    const email = qaEmail('w32');
    await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w32');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
    await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(qaMobile());
    await page.getByLabel(nameOf(design, lng), { exact: true }).check();
    await page.getByLabel(nameOf((await cityList())[0], lng), { exact: true }).check();
    await button(page, lng, 'admin.freelancers.createAndInvite').click();
    await expect(page).toHaveURL(/\/admin\/freelancers\/[0-9a-f-]{36}/);
    await expect(page.getByText(tr(lng, 'admin.freelancers.created'))).toBeVisible();
    // The edit page shows the status as a badge (no table).
    await expect(page.getByText(tr(lng, 'admin.status.INVITED'), { exact: true }).first()).toBeVisible();
  });

  test('B1-WEB-33 duplicate email and mobile', async ({ page, lng }) => {
    const client = await registerClient('w33c', lng);
    const existing = await createFreelancer('w33f', lng);
    const services = await serviceList();
    const design = services.find((s) => s.type === 'Design')!;
    await adminCookieSignIn(page);
    await go(page, lng, '/admin/freelancers/new');
    const fill = async (email: string, mobile: string) => {
      await page.getByLabel(tr(lng, 'auth.fullName'), { exact: true }).fill('QA P3M7 w33');
      await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
      await page.getByLabel(tr(lng, 'auth.mobile'), { exact: true }).fill(mobile);
      await page.getByLabel(tr(lng, 'admin.workRole.Designer'), { exact: true }).check();
      await page.getByLabel(nameOf(design, lng), { exact: true }).check();
      await page.getByLabel(nameOf((await cityList())[0], lng), { exact: true }).check();
      await button(page, lng, 'admin.freelancers.createAndInvite').click();
    };
    await fill(client.email, qaMobile());
    await expect(page.getByText(tr(lng, 'errors.admin_email_already_registered')).first()).toBeVisible();
    await expect(page.getByLabel(tr(lng, 'auth.fullName'), { exact: true })).toHaveValue('QA P3M7 w33'); // data kept
    await fill(qaEmail('w33-new'), existing.mobile!);
    await expect(page.getByText(tr(lng, 'errors.mobile_already_registered')).first()).toBeVisible();
    await fill(existing.email, qaMobile());
    await expect(page.getByText(tr(lng, 'errors.admin_email_already_registered')).first()).toBeVisible();
  });

  test('B1-WEB-34 edit keeps the bio and persists changes', async ({ page, lng }) => {
    const fl = await createFreelancer('w34', lng);
    await adminCookieSignIn(page);
    await go(page, lng, `/admin/freelancers/${fl.id}`);
    const name = page.getByLabel(tr(lng, 'auth.fullName'), { exact: true });
    await expect(name).toHaveValue(fl.name);
    await name.fill(`${fl.name} edited`);
    await button(page, lng, 'account.profile.save').or(page.getByRole('button', { name: tr(lng, 'admin.freelancers.createAndInvite') })).first().click();
    await expect(page.getByText(tr(lng, 'admin.saved'))).toBeVisible();
    await page.reload();
    await expect(page.getByLabel(tr(lng, 'auth.fullName'), { exact: true })).toHaveValue(`${fl.name} edited`);
    const after = await call('GET', `/api/v1/admin/freelancers/${fl.id}`, undefined, await adminToken());
    expect(after.json.bio, 'PUT is a full replace: the bio must be sent back').toBe('QA bio');
    expect((after.json.serviceIds ?? after.json.services ?? []).length).toBeGreaterThan(0);
    expect((after.json.cityIds ?? after.json.cities ?? []).length).toBeGreaterThan(0);
  });

  test('B1-WEB-35 deactivate with a reason and reactivate', async ({ page, lng }) => {
    const fl = await createFreelancer('w35', lng);
    await adminCookieSignIn(page);
    await go(page, lng, `/admin/freelancers/${fl.id}`);
    await button(page, lng, 'admin.deactivate').click();
    const dlg = dialog(page);
    await dlg.getByLabel(tr(lng, 'admin.reason'), { exact: true }).fill('qa reason');
    await dlg.getByRole('button', { name: tr(lng, 'admin.deactivate'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'admin.status.DEACTIVATED'), { exact: true }).first()).toBeVisible();
    await expect(button(page, lng, 'admin.reactivate')).toBeVisible();
    expect((await call('POST', '/api/v1/auth/login/email', { email: fl.email, password: fl.password, clientType: 'mobile' })).status).not.toBe(200);
    await button(page, lng, 'admin.reactivate').click();
    await expect(page.getByText(tr(lng, 'admin.status.ACTIVE'), { exact: true }).first()).toBeVisible();
    expect((await call('POST', '/api/v1/auth/login/email', { email: fl.email, password: fl.password, clientType: 'mobile' })).status).toBe(200);
  });

  test('B1-WEB-37 resend invitation only for INVITED, once', async ({ page, lng }) => {
    const invited = await createFreelancer('w37i', lng, false);
    const active = await createFreelancer('w37a', lng, true);
    await adminCookieSignIn(page);
    await go(page, lng, `/admin/freelancers/${active.id}`);
    await expect(button(page, lng, 'admin.deactivate')).toBeVisible();
    await expect(page.getByRole('button', { name: tr(lng, 'admin.resendInvitation'), exact: true })).toHaveCount(0);
    await go(page, lng, `/admin/freelancers/${invited.id}`);
    const since = Date.now();
    const resend = page.getByRole('button', { name: tr(lng, 'admin.resendInvitation'), exact: true });
    await resend.dblclick(); // a second click while sending must not send twice
    await expect(page.getByText(tr(lng, 'admin.invitationSent'))).toHaveCount(1);
    const fresh = (await outbox(invited.email, 'invitation', since)).data.token;
    expect(fresh).not.toBe(invited.token);
    const old = await call('POST', '/api/v1/auth/invitations/accept', { token: invited.token, password: qaPassword(), clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' });
    expect(old.status).toBeGreaterThanOrEqual(400); // the old link stops working
  });
});
