// B2 client browser checks (p5 M3 T5): wizard with an upload, list, project and service pages, privacy, add a service, cancel.
// Run: npm run e2e:b2:client   (needs the dev API :5189 and Vite :5180; see docs/build/p5-m3-verification.md)
import { activeServices, bodyText, button, dialog, esc, expect, expectCleanText, go, assignTo, newClient, newFreelancer, req, seedProject, serviceOf, signInPage, t, test } from './b2-support';

test.describe('B2 client @b2client', () => {
  test.setTimeout(120_000);

  test('wizard: draft with an upload, save, reopen, finish and submit', async ({ page, lng }) => {
    const c = await newClient('wiz', lng);
    await signInPage(page, c);
    await go(page, lng, '/client/projects/new');
    const title = `QA P5M3 wizard ${Date.now().toString(36)}`;
    // Step 1: property
    await page.getByLabel(`${t(lng, 'wizard.property.title')} *`).fill(title);
    await page.getByLabel(`${t(lng, 'wizard.property.propertyType')} *`).selectOption({ index: 1 });
    await page.getByLabel(`${t(lng, 'wizard.property.city')} *`).selectOption({ index: 1 });
    await button(page, lng, 'wizard.next').click();
    await expect(page).toHaveURL(/\/wizard\/2/);
    // Step 2: spaces
    await page.getByLabel(`${t(lng, 'wizard.spaces.totalArea')} *`).fill('120');
    await button(page, lng, 'wizard.next').click();
    // Step 3: needs, then save and exit (the draft is reopened below)
    await page.getByLabel(`${t(lng, 'wizard.needs.requirements')} *`).fill('QA requirements for the wizard check.');
    await button(page, lng, 'wizard.saveExit').click();
    await expect(page).toHaveURL(/\/client\/projects$/);
    await expectCleanText(page);
    // Reopen the draft from the list
    await page.getByRole('row', { name: new RegExp(esc(title)) }).getByRole('link', { name: t(lng, 'list.continue') }).click();
    await expect(page).toHaveURL(/\/wizard\//);
    await expect(page.getByLabel(`${t(lng, 'wizard.property.title')} *`).or(page.getByLabel(`${t(lng, 'wizard.needs.requirements')} *`))).toBeVisible();
    // Go straight to step 5 (references) and upload a small PNG
    await page.goto(page.url().replace(/\/wizard\/\d+/, '/wizard/5'));
    const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64');
    await page.locator('input[type=file]').setInputFiles({ name: 'qa-p5m3.png', mimeType: 'image/png', buffer: png });
    await expect(page.getByText('qa-p5m3.png').first()).toBeVisible({ timeout: 30_000 });
    await button(page, lng, 'wizard.next').click();
    // Step 6: services (first catalog entry, a design)
    // Controlled checkbox: the state flips after the API call, so click and then wait for it
    await page.locator('input[type=checkbox]').first().click();
    await expect(page.locator('input[type=checkbox]').first()).toBeChecked();
    await button(page, lng, 'wizard.next').click();
    // Step 7: review and submit
    await button(page, lng, 'wizard.review.submit').click();
    await expect(page).toHaveURL(/\/client\/projects(\/[0-9a-f-]{36})?$/);
    await go(page, lng, '/client/projects');
    await expect(page.getByRole('row', { name: new RegExp(esc(title)) })).toContainText(t(lng, 'status.project.ACTIVE'));
  });

  test('list, project page, service page and timeline; the offered freelancer stays hidden', async ({ page, lng }) => {
    const c = await newClient('view', lng);
    const f = await newFreelancer('view', lng);
    const s = await seedProject(c, 'view');
    await signInPage(page, c);
    await go(page, lng, '/client/projects');
    await expect(page.getByRole('row', { name: new RegExp(esc(s.title)) })).toBeVisible();
    await expectCleanText(page);
    await page.getByRole('row', { name: new RegExp(esc(s.title)) }).getByRole('link').first().click();
    await expect(page).toHaveURL(new RegExp(s.projectId));
    await expect(page.getByText(t(lng, 'detail.projectTimeline'))).toBeVisible();
    await expect(page.getByText(t(lng, 'status.service.SUBMITTED')).first()).toBeVisible();
    // Admin offers the service to the freelancer (API); the client reloads
    await assignTo(s.designId, f.id);
    expect((await serviceOf(c.token, s.designId)).status).toBe('PENDING_ACCEPTANCE');
    await page.reload();
    await expect(page.getByText(t(lng, 'status.service.PENDING_ACCEPTANCE')).first()).toBeVisible();
    expect(await bodyText(page), 'project page leaks the offered name').not.toContain(f.name);
    await page.getByRole('link', { name: t(lng, 'detail.openService') }).first().click();
    await expect(page.getByText(t(lng, 'detail.offeredHidden'))).toBeVisible();
    await expect(page.getByText(t(lng, 'detail.serviceTimeline'))).toBeVisible();
    const text = await bodyText(page);
    expect(text, 'service page leaks the offered name').not.toContain(f.name);
    // The API the page used must not carry the name either
    const raw = JSON.stringify((await req('GET', `/api/v1/services/${s.designId}`, c.token)).json) + JSON.stringify((await req('GET', `/api/v1/services/${s.designId}/history`, c.token)).json);
    expect(raw, 'API leaks the offered name to the client').not.toContain(f.name);
    await expectCleanText(page);
  });

  test('add a service to the ACTIVE project', async ({ page, lng }) => {
    const c = await newClient('add', lng);
    const s = await seedProject(c, 'add');
    const design2 = (await activeServices()).filter((x) => x.type === 'Design')[1];
    await signInPage(page, c);
    await go(page, lng, `/client/projects/${s.projectId}`);
    await page.getByRole('button', { name: t(lng, 'detail.addService') }).first().click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'detail.add.service')).selectOption(design2.id);
    await d.getByRole('button', { name: t(lng, 'detail.add.submit'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect(page.getByRole('link', { name: t(lng, 'detail.openService') })).toHaveCount(2);
  });

  test('cancel a SUBMITTED service, then a design with a waiting implementation (linkedAction cancel)', async ({ page, lng }) => {
    const c = await newClient('cancel', lng);
    const one = await seedProject(c, 'cancel1');
    const two = await seedProject(c, 'cancel2', true);
    await signInPage(page, c);
    // 1) single SUBMITTED service; a 9-character reason is refused first
    await go(page, lng, `/client/projects/${one.projectId}/services/${one.designId}`);
    await page.getByRole('button', { name: t(lng, 'detail.cancel.action') }).first().click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'detail.cancel.reason')).fill('123456789');
    await d.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'fieldErrors.length_10_1000'))).toBeVisible();
    await d.getByLabel(t(lng, 'detail.cancel.reason')).fill('QA cancel of a submitted service');
    await d.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    await expect(page.getByText(t(lng, 'status.service.CANCELLED')).first()).toBeVisible();
    await expect.poll(async () => (await serviceOf(c.token, one.designId)).status).toBe('CANCELLED');
    // 2) a design with a waiting implementation: the dialog lists it and cancels both
    await go(page, lng, `/client/projects/${two.projectId}/services/${two.designId}`);
    await page.getByRole('button', { name: t(lng, 'detail.cancel.action') }).first().click();
    const d2 = dialog(page);
    await expect(d2.getByText(t(lng, 'detail.cancel.linkedWarning'))).toBeVisible();
    await d2.getByLabel(t(lng, 'detail.cancel.reason')).fill('QA cancel of a design with a waiting implementation');
    await d2.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    await expect(page.getByText(t(lng, 'status.service.CANCELLED')).first()).toBeVisible();
    await expect.poll(async () => (await serviceOf(c.token, two.designId)).status).toBe('CANCELLED');
    await expect.poll(async () => (await serviceOf(c.token, two.implId!)).status).toBe('CANCELLED');
  });

  test('409: acting on a stale page shows the conflict text and reloads', async ({ page, lng }) => {
    const c = await newClient('stale', lng);
    const f = await newFreelancer('stale', lng);
    const s = await seedProject(c, 'stale');
    await signInPage(page, c);
    await go(page, lng, `/client/projects/${s.projectId}/services/${s.designId}`);
    await expect(page.getByRole('button', { name: t(lng, 'detail.cancel.action') }).first()).toBeVisible();
    // Someone else changes the service (admin offers it), then the stale page tries to cancel
    await assignTo(s.designId, f.id);
    await page.getByRole('button', { name: t(lng, 'detail.cancel.action') }).first().click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'detail.cancel.reason')).fill('QA stale page cancel attempt');
    // The freelancer accepts (work starts) behind the open dialog's back
    const v = (await serviceOf(f.token, s.designId)).version;
    const acc = await req('POST', `/api/v1/services/${s.designId}/actions/accept`, f.token, { version: v }, true);
    expect(acc.status, JSON.stringify(acc.json)).toBe(200);
    await d.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    // 409: the dialog closes, a conflict toast shows and the page reloads with the new status
    await expect(dialog(page)).toBeHidden();
    await expect(page.getByText(t(lng, 'errors.status_changed')).or(page.getByText(t(lng, 'errors.cancel_not_allowed_after_work_started'))).or(page.getByText(t(lng, 'detail.cancel.reloaded'))).first()).toBeVisible();
    await expect(page.getByText(t(lng, 'status.service.IN_PROGRESS')).first()).toBeVisible();
    // The same call straight to the API answers 409
    const cur = (await serviceOf(c.token, s.designId)).version;
    const stale = await req('POST', `/api/v1/services/${s.designId}/actions/cancel`, c.token, { version: cur, reason: 'QA cancel after work started' }, true);
    expect(stale.status, JSON.stringify(stale.json)).toBe(409);
  });
});
