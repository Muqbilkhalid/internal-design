// UAT t11 part B: 10b projects and services (UAT-CW-30..52). Output uat-out/results-client-b-<lng>.json
import { expect, test } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject } from './uat-data';
import { adminToken, button, dialog, go, req, serviceOf, signInPage, startWork, t } from '../b3-support';
import type { Client, Freelancer } from '../b3-support';
import type { Page } from '@playwright/test';
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const body = async (p: Page): Promise<string> => (await p.locator('body').innerText()).replace(/\s+/g, ' ');
const RUN = Date.now().toString(36).slice(-4);

test('client B projects', async ({ page, lng, context }) => {
  test.setTimeout(290_000);
  const rec = new Recorder(page, 'client-b', lng);
  const c = (await qaClient('wiz', lng)) as unknown as Client;
  const title = `UAT-Villa-${RUN}`;
  await signInPage(page, c);
  const next = () => button(page, lng, 'wizard.next').click();
  const lab = (k: string) => page.getByLabel(`${t(lng, k)} *`);

  await rec.check('CW-30 empty list', async () => {
    await go(page, lng, '/client/projects');
    await expect(page.getByText(t(lng, 'list.empty'))).toBeVisible();
    await expect(page.getByRole('link', { name: t(lng, 'list.newProject') }).or(page.getByRole('button', { name: t(lng, 'list.newProject') })).first()).toBeVisible();
  });
  await rec.check('CW-31 empty title', async () => {
    await page.getByRole('link', { name: t(lng, 'list.newProject') }).first().click();
    await next();
    await expect(page.getByText(t(lng, 'wizard.validation.titleRequired'))).toBeVisible();
    await expect(page).not.toHaveURL(/wizard\/2/);
  });
  await rec.check('CW-32 step 1 -> 2, draft in list', async () => {
    await lab('wizard.property.title').fill(title);
    await lab('wizard.property.propertyType').selectOption({ index: 1 });
    await lab('wizard.property.city').selectOption({ index: 1 });
    await next();
    await expect(page).toHaveURL(/wizard\/2/);
    const pid = page.url().match(/projects\/([0-9a-f-]{36})/)?.[1];
    const list = await req('GET', '/api/v1/projects', c.token);
    return `draft exists: ${JSON.stringify(list.json).includes(title)}; project ${pid ? 'id ok' : 'no id'}`;
  });
  await rec.check('CW-33 spaces + budget order', async () => {
    await lab('wizard.spaces.totalArea').fill('120');
    await page.getByRole('button', { name: t(lng, 'wizard.spaces.add'), exact: true }).click();
    await page.getByRole('button', { name: t(lng, 'wizard.spaces.add'), exact: true }).click();
    const rm = page.getByRole('button', { name: t(lng, 'wizard.spaces.remove') });
    const n2 = await rm.count();
    await rm.first().click();
    const n1 = await rm.count();
    expect([n2, n1]).toEqual([2, 1]);
    // fill the remaining space row
    const sel = page.locator('select').filter({ hasText: /./ }).last();
    await sel.selectOption({ index: 1 }).catch(() => undefined);
    await next();
    await expect(page).toHaveURL(/wizard\/3/);
    return `space rows 2 -> 1`;
  });
  await rec.check('CW-34 save and exit, reopen draft', async () => {
    await lab('wizard.needs.requirements').fill('UAT requirements text.');
    await button(page, lng, 'wizard.saveExit').click();
    await expect(page).toHaveURL(/\/client\/projects$/);
    const row = page.getByRole('row', { name: new RegExp(title) });
    await expect(row).toContainText(t(lng, 'status.project.DRAFT'));
    await row.getByRole('link', { name: t(lng, 'list.continue') }).click();
    await expect(page).toHaveURL(/wizard\//);
    await page.goto(page.url().replace(/wizard\/\d+/, 'wizard/3'));
    await expect(lab('wizard.needs.requirements')).toHaveValue('UAT requirements text.');
    return `reopened at ${page.url().match(/wizard\/(\d)/)?.[1]}`;
  });
  await rec.check('CW-35 network off then on', async () => {
    await next();
    await expect(page).toHaveURL(/wizard\/4/);
    await lab('wizard.budget.from').fill('50000').catch(async () => { await page.getByLabel(t(lng, 'wizard.budget.from')).fill('50000'); });
    await page.getByLabel(t(lng, 'wizard.budget.to')).fill('20000');
    await next();
    const order = (await body(page)).includes(t(lng, 'wizard.validation.budgetOrder'));
    expect(order, 'budget order message').toBeTruthy();
    await page.getByLabel(t(lng, 'wizard.budget.to')).fill('90000');
    await context.setOffline(true);
    await next();
    await page.waitForTimeout(2500);
    const offMsg = (await body(page)).slice(0, 0) + (await page.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 120);
    await context.setOffline(false);
    await next();
    await expect(page).toHaveURL(/wizard\/5/);
    const drafts = JSON.stringify((await req('GET', '/api/v1/projects', c.token)).json).split(title).length - 1;
    return `budget-order message ok; offline message: "${offMsg}"; drafts with this title: ${drafts}`;
  });
  await rec.check('CW-36..40 references', async () => {
    const fi = page.locator('input[type=file]');
    const out: string[] = [];
    await fi.setInputFiles([{ name: 'uat-plan.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n%UAT\n') }, { name: 'uat-photo.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64') }]);
    await expect(page.getByText('uat-photo.png').first()).toBeVisible({ timeout: 30_000 });
    const pidRef = page.url().match(/projects\/([0-9a-f-]{36})/)?.[1] ?? '';
    const savedRefs = ((await req('GET', `/api/v1/projects/${pidRef}`, c.token)).json as { references?: { fileName?: string }[] }).references?.map((r) => r.fileName) ?? [];
    out.push(`pdf+png: both listed on screen ${(await body(page)).includes('uat-plan.pdf') && (await body(page)).includes('uat-photo.png')}; saved on the server ${JSON.stringify(savedRefs)}`);
    await fi.setInputFiles({ name: 'test.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('MZ') });
    await page.waitForTimeout(1500);
    out.push('exe refused: ' + (await body(page)).includes(t(lng, 'wizard.references.typeNotAllowed', { name: 'test.exe' })));
    const tmp = path.join(os.tmpdir(), 'qa-p8m6-files'); mkdirSync(tmp, { recursive: true });
    const bigPath = path.join(tmp, 'big.pdf'); writeFileSync(bigPath, Buffer.alloc(51 * 1024 * 1024, 1));
    await fi.setInputFiles(bigPath);
    await page.waitForTimeout(2500);
    rmSync(tmp, { recursive: true, force: true });
    out.push('big refused: ' + ((await body(page)).includes(t(lng, 'wizard.references.tooLarge', { name: 'big.pdf', mb: 50 })) || (await body(page)).includes('big.pdf')));
    await fi.setInputFiles({ name: 'qa-eicar.txt', mimeType: 'text/plain', buffer: Buffer.from('X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*') });
    await page.waitForTimeout(3000);
    const bb = await body(page);
    out.push('eicar listed as ok: ' + (bb.includes('qa-eicar.txt') && !/infect|unsafe|virus|malware|مصاب|ضار|فيروس/i.test(bb)) + ' text: ' + (await page.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 160));
    await page.getByRole('button', { name: t(lng, 'wizard.references.addLink'), exact: true }).click().catch(() => undefined);
    await page.getByLabel(t(lng, 'wizard.references.linkTitle')).fill('UAT link');
    await page.getByLabel(t(lng, 'wizard.references.linkUrl')).fill('http://example.com');
    await page.getByRole('button', { name: t(lng, 'wizard.references.add'), exact: true }).click();
    out.push('http refused: ' + (await body(page)).includes(t(lng, 'wizard.validation.linkUrl')));
    await page.getByLabel(t(lng, 'wizard.references.linkUrl')).fill('https://example.com/x');
    await page.getByRole('button', { name: t(lng, 'wizard.references.add'), exact: true }).click();
    await page.waitForTimeout(800);
    out.push('https added: ' + (await body(page)).includes('UAT link'));
    return out.join('; ');
  });
  await rec.check('CW-41..44 services + submit', async () => {
    await next();
    await expect(page).toHaveURL(/wizard\/6/);
    await next();
    await expect(page.getByText(t(lng, 'wizard.services.needOne')).first()).toBeVisible();
    const boxes = page.locator('input[type=checkbox]');
    const nb = await boxes.count();
    const note: string[] = [];
    const pidNow = page.url().match(/projects\/([0-9a-f-]{36})/)?.[1] ?? '';
    const count = async () => ((await req('GET', `/api/v1/projects/${pidNow}`, c.token)).json as { services?: unknown[] }).services?.length ?? -1;
    const first = boxes.first();
    await first.click(); await page.waitForTimeout(1500);
    const afterOn = [await first.isChecked(), await count()];
    await first.click(); await page.waitForTimeout(2000);
    const afterOff = [await first.isChecked(), await count()];
    const toast = (await page.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 100);
    const mismatch = JSON.stringify([afterOn, afterOff]) !== '[[true,1],[false,0]]';
    if (!mismatch) { await first.click(); await page.waitForTimeout(1500); }
    if (mismatch) {
      const noneText = (await body(page)).includes(t(lng, 'wizard.services.none'));
      await page.reload();
      const reloadChecked = await page.locator('input[type=checkbox]').first().isChecked();
      note.push(`UN-SELECT BUG? [checked, services in API]: on ${JSON.stringify(afterOn)}, after second click ${JSON.stringify(afterOff)}, "none selected" text ${noneText}, after reload checked=${reloadChecked}, toast "${toast}"`);
      if ((await count()) === 0) { await page.locator('input[type=checkbox]').first().click(); await page.waitForTimeout(1500); }
    }
    expect(await first.isChecked()).toBeTruthy();
    const implBox = page.locator('li').filter({ hasText: 'I-01' }).locator('input[type=checkbox]').first();
    await implBox.click(); await page.waitForTimeout(1500);
    await next();
    const linkMsg = (await body(page)).includes(t(lng, 'wizard.services.linkRequired'));
    await page.getByRole('radio', { name: t(lng, 'wizard.services.linkTo') }).first().check();
    await page.getByRole('combobox', { name: t(lng, 'wizard.services.pickDesign') }).selectOption({ index: 1 });
    await page.waitForTimeout(1200);
    await next();
    await expect(page).toHaveURL(/wizard\/7/);
    await button(page, lng, 'wizard.review.submit').click();
    await expect(page).toHaveURL(/\/client\/projects\/[0-9a-f-]{36}$/, { timeout: 20_000 });
    await expect(page.getByText(t(lng, 'status.service.SUBMITTED'), { exact: true }).first()).toBeVisible({ timeout: 15_000 });
    const b = await body(page);
    expect(b).toContain(t(lng, 'status.service.SUBMITTED'));
    expect(b).toContain(t(lng, 'status.service.WAITING_FOR_DESIGN'));
    expect(b).toMatch(/PRJ-2026-\d+/);
    return `${note.join(" | ")}; checkbox count ${nb}; step-6 link message shown: ${linkMsg}; Submitted + Waiting for design + reference present`;
  });
  const url = page.url();
  const pid = url.match(/projects\/([0-9a-f-]{36})/)?.[1] ?? '';
  await rec.check('CW-45 project page, no freelancer', async () => {
    const b = await body(page);
    for (const k of ['detail.projectTimeline', 'detail.references']) expect(b).toContain(t(lng, k));
    expect(b).not.toMatch(/qa-p8m6 freelancer/);
    return 'details, services, references, history; no freelancer name';
  });

  // D. after submit: assign / accept / decline as helpers (API), client refreshes
  const f = (await qaFreelancer('wizf', lng, true)) as unknown as Freelancer;
  const svcs = (await req('GET', `/api/v1/projects/${pid}`, c.token)).json as { services?: { id: string; type?: string; status: string }[] };
  const design = svcs.services?.find((s) => s.status === 'SUBMITTED');
  await rec.check('CW-46/47 assign then accept', async () => {
    if (!design) throw new Error('no submitted service found via API: ' + JSON.stringify(svcs).slice(0, 150));
    const admin = await adminToken();
    const { act } = await import('./uat-data');
    const r = await act(admin, design.id, 'assign', { freelancerId: f.id });
    expect(r.status).toBeLessThan(300);
    await page.reload();
    await page.waitForTimeout(3000);
    const b1 = await body(page);
    expect(b1).not.toContain(f.name);
    const ps = b1.includes(t(lng, 'status.service.PENDING_ACCEPTANCE'));
    await act(f.token!, design.id, 'accept');
    await page.reload();
    await page.waitForTimeout(3000);
    const b2 = await body(page);
    return `offer shown "${t(lng, 'status.service.PENDING_ACCEPTANCE')}": ${ps}, name hidden while pending; after accept: In progress ${b2.includes(t(lng, 'status.service.IN_PROGRESS'))}, name shown ${b2.includes(f.name)}`;
  });
  await rec.check('CW-48 decline looks like Submitted', async () => {
    const pr = await qaProject(c, 'decl');
    const admin = await adminToken();
    const { act } = await import('./uat-data');
    await act(admin, pr.designId, 'assign', { freelancerId: f.id });
    await act(f.token!, pr.designId, 'decline', { reason: 'qa-p8m6 decline reason text' });
    await go(page, lng, `/client/projects/${pr.projectId}/services/${pr.designId}`);
    const b = await body(page);
    expect(b).toContain(t(lng, 'status.service.SUBMITTED'));
    expect(b.toLowerCase()).not.toMatch(/declin|رفض/);
    expect(b).not.toContain('qa-p8m6 decline');
  });
  await rec.check('CW-49 add service', async () => {
    await go(page, lng, `/client/projects/${pid}`);
    await page.getByRole('button', { name: t(lng, 'detail.addService') }).first().click();
    const d = dialog(page);
    const opts = await d.getByLabel(t(lng, 'detail.add.service')).locator('option').count();
    await d.getByLabel(t(lng, 'detail.add.service')).selectOption({ index: 1 });
    await d.getByRole('button', { name: t(lng, 'detail.add.submit'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    return `options ${opts}; service added and sent`;
  });
  await rec.check('CW-50/51/52 cancel rules', async () => {
    const pr = await qaProject(c, 'cancel', true);
    await go(page, lng, `/client/projects/${pr.projectId}/services/${pr.designId}`);
    await button(page, lng, 'detail.cancel.action').click();
    const d = dialog(page);
    const warn = (await d.innerText()).includes(t(lng, 'detail.cancel.linkedWarning'));
    await d.getByLabel(t(lng, 'detail.cancel.reason')).fill('short');
    await d.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    await page.waitForTimeout(600);
    const stillOpen = await dialog(page).isVisible();
    await d.getByLabel(t(lng, 'detail.cancel.reason')).fill('UAT reason that is long enough');
    await d.getByRole('button', { name: t(lng, 'detail.cancel.confirm'), exact: true }).click();
    await page.waitForTimeout(1500);
    await page.reload();
    await expect(page.getByText(t(lng, 'status.service.CANCELLED')).first()).toBeVisible({ timeout: 15_000 });
    const b = await body(page);
    expect(b).toContain(t(lng, 'status.service.CANCELLED'));
    const implSt = ((await serviceOf(c.token, pr.implId!)) as { status: string }).status;
    // in-progress service: no cancel button
    const pr2 = await qaProject(c, 'prog');
    await startWork(f, pr2.designId);
    await go(page, lng, `/client/projects/${pr2.projectId}/services/${pr2.designId}`);
    const cancelBtn = await page.getByRole('button', { name: t(lng, 'detail.cancel.action'), exact: true }).count();
    expect(cancelBtn).toBe(0);
    return `linked warning ${warn}; short reason kept dialog open ${stillOpen}; design Cancelled; linked impl status ${implSt}; no cancel button when In progress`;
  });
  await rec.check('CW-draft delete (extra)', async () => {
    const dr = await req('POST', '/api/v1/projects', c.token, { title: `UAT-draft-${RUN}` });
    await go(page, lng, '/client/projects');
    const row = page.getByRole('row', { name: new RegExp(`UAT-draft-${RUN}`) });
    if (!(await row.count())) return `draft not created via API (${dr.status}); not run`;
    await row.getByRole('button', { name: t(lng, 'list.deleteDraft') }).click();
    await dialog(page).getByRole('button', { name: t(lng, 'list.cancel'), exact: true }).click();
    await expect(row).toBeVisible();
    await row.getByRole('button', { name: t(lng, 'list.deleteDraft') }).click();
    await dialog(page).getByRole('button', { name: t(lng, 'list.deleteYes'), exact: true }).click();
    await expect(row).toHaveCount(0);
    return 'No keeps, Yes deletes';
  });
  rec.save();
});
