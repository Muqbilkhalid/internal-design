// UAT dry run t13 (part 4): re-test UAT-01/02/03/05 and the admin steps that were "Test?". Data prefix qa-p8m6-.
// Run: node scripts/uat-run.mjs e2e/uat/p4-admin --project <ar|en>
import type { Page } from '@playwright/test';
import { expect, test, uatSignIn } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject, qaEmail, act } from './uat-data';
import { acceptApi, adminAction, assignTo, bodyText, deliverApi, dialog, png, rateApi, reviseApi, signInPage } from '../b3-support';
import type { Client, Freelancer } from '../b3-support';
import { button, chatUrl, messages, personPage, sendApi, t } from '../b4-support';
import { outbox } from '../support';

const ADMIN = 'uat-admin@dsr.local';
const alertText = async (p: Page) => (await p.getByRole('alert').allInnerTexts()).join(' / ').replace(/\s+/g, ' ').slice(0, 220);

test('UAT part 4: admin re-tests', async ({ page, lng, browser, baseURL }) => {
  test.setTimeout(560_000);
  const R = new Recorder(page, 'p4-admin', lng);
  const ar = lng === 'ar';
  await uatSignIn(page, lng, ADMIN);
  await page.goto('/admin/catalog'); await page.waitForTimeout(1500);
  for (let i = 0; i < 6; i++) { // leave no active qa-p8m6 test service from an earlier run
    const stop = page.locator('tr').filter({ hasText: 'qa-p8m6 test service' }).getByRole('button', { name: t(lng, 'admin.catalog.stop'), exact: true }).first();
    if (!(await stop.count())) break;
    await stop.click(); await page.waitForTimeout(1200);
  }
  const used = await page.locator('main').innerText();
  let CODE = '';
  do { CODE = `D-${(ar ? 700 : 850) + Math.floor(Math.random() * 140)}`; } while (new RegExp(`${CODE}(?!\\d)`).test(used));

  const cl = await qaClient('p4cl', lng);
  const des = await qaFreelancer('p4des', lng);
  const des2 = await qaFreelancer('p4des2', lng);
  const asC = cl as unknown as Client, asF = des as unknown as Freelancer;

  // ---------------- re-tests
  await R.check('UAT-01', async () => {
    await page.goto('/admin/queue?status=zzz'); await page.waitForTimeout(1500);
    const main = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    expect(main, 'raw key shown').not.toContain('status.service.zzz');
    const opts = await page.locator('main select').first().evaluate((s) => [...(s as HTMLSelectElement).selectedOptions].map((o) => o.textContent));
    await page.goto('/admin/queue?status=SUBMITTED'); await page.waitForTimeout(1500);
    const known = await page.locator('main select').evaluateAll((ss) => ss.map((s) => [...(s as HTMLSelectElement).selectedOptions].map((o) => o.textContent).join('')));
    return `zzz -> selected "${opts.join('')}"; SUBMITTED -> selects: ${known.join(' | ')}`;
  });
  await R.check('UAT-02', async () => {
    await page.goto(`/admin/search?q=${encodeURIComponent('qa-p8m6 client p4cl')}`); await page.waitForTimeout(2000);
    const txt = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    expect(txt).toContain('qa-p8m6 client p4cl');
    expect(txt, 'raw enum').not.toMatch(/\b(ACTIVE|DEACTIVATED)\b/);
    await page.goto(`/admin/search?q=${encodeURIComponent('qa-p8m6 freelancer p4des')}`); await page.waitForTimeout(2000);
    const t2 = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    expect(t2, 'raw enum (freelancer)').not.toMatch(/\b(ACTIVE|DEACTIVATED)\b/);
    return `client row: ${txt.slice(0, 160)} || freelancer: ${t2.slice(0, 140)}`;
  });
  await R.check('UAT-03', async () => {
    await page.goto('/admin/freelancers/new');
    const tb = page.getByRole('textbox');
    await tb.nth(0).fill('qa-p8m6 New FL p4'); await tb.nth(1).fill(cl.email); await tb.nth(2).fill(`05${String(Math.floor(Math.random() * 1e8)).padStart(8, '0')}`);
    const cb = page.getByRole('checkbox'); await cb.nth(0).check(); await cb.nth(2).check();
    const n = await cb.count(); await cb.nth(n - 25).check();
    await page.locator('main button[type=submit]').click(); await page.waitForTimeout(1800);
    const m = await alertText(page);
    expect(m, 'wrong advice "sign in"').not.toMatch(/Sign in instead|سجّل الدخول/);
    expect(m.length).toBeGreaterThan(5);
    return `message: "${m}"`;
  });
  const proj = await qaProject(cl, 'p4-05');
  await assignTo(proj.designId, des.id);
  await act(des.token, proj.designId, 'accept');
  await R.check('UAT-05', async () => {
    const { req } = await import('../b3-support');
    await req('POST', `/api/v1/services/${proj.designId}/deliverables`, des.token, { url: 'https://example.com/p4', title: 'p4 link' }, true);
    await act(des.token, proj.designId, 'deliver', { note: 'qa-p8m6' });
    const cp = await personPage(browser, lng, asC, baseURL!);
    try {
      await cp.goto(`/client/projects/${proj.projectId}/services/${proj.designId}`); await cp.waitForTimeout(2500);
      const txt = (await cp.locator('main').innerText()).replace(/\s+/g, ' ');
      expect(txt, 'Deliveries card says nothing delivered').not.toContain(t(lng, 'delivery.noRounds'));
      return `delivered service page: ${txt.slice(0, 260)}`;
    } finally { await cp.context().close(); }
  });

  // ---------------- catalog and lookups (AW-32/33/34)
  const openCatalog = async () => { await page.goto('/admin/catalog'); await page.waitForTimeout(1000); };
  await R.check('AW-31b', async () => {
    await openCatalog();
    await page.getByRole('button').filter({ hasText: t(lng, 'admin.catalog.add') }).first().click();
    const d = dialog(page); const tb = d.getByRole('textbox');
    await tb.nth(0).fill(CODE); await tb.nth(1).fill(`خدمة اختبار qa-p8m6 ${CODE}`); await tb.nth(2).fill(`qa-p8m6 test service ${CODE}`);
    await d.locator('button[type=submit]').click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    return `added ${CODE}`;
  });
  await R.check('AW-32', async () => {
    await openCatalog();
    const row = page.locator('tr').filter({ hasText: CODE }).first();
    await expect(row).toBeVisible();
    await row.getByRole('button').first().click();
    const d = dialog(page); await expect(d).toBeVisible();
    const code = d.getByRole('textbox').nth(0);
    const ro = (await code.isDisabled()) || (await code.getAttribute('readonly')) !== null;
    await d.getByRole('textbox').nth(2).fill(`qa-p8m6 service edited ${CODE}`);
    await d.locator('button[type=submit]').click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    await openCatalog();
    expect(await page.locator('tr').filter({ hasText: CODE }).first().innerText()).toContain('service edited');
    expect(ro, 'code is read-only').toBeTruthy();
    return 'name saved, code read-only';
  });
  await R.check('AW-33', async () => {
    await openCatalog();
    const row = () => page.locator('tr').filter({ hasText: CODE }).first();
    await row().getByRole('button', { name: t(lng, 'admin.catalog.stop'), exact: true }).click();
    await page.waitForTimeout(1200);
    const after = (await row().innerText()).replace(/\s+/g, ' ');
    expect(after).toContain(t(lng, 'admin.reactivate'));
    // client wizard: catalog the client sees must not list it
    const list = await (await import('../b3-support')).req('GET', '/api/v1/catalog/services', cl.token);
    const inWizard = JSON.stringify(list.json).includes(CODE);
    await row().getByRole('button', { name: t(lng, 'admin.reactivate'), exact: true }).click();
    await page.waitForTimeout(1200);
    const list2 = await (await import('../b3-support')).req('GET', '/api/v1/catalog/services', cl.token);
    const back = JSON.stringify(list2.json).includes(CODE);
    await row().getByRole('button', { name: t(lng, 'admin.catalog.stop'), exact: true }).click(); // leave the test service inactive
    await page.waitForTimeout(1000);
    expect(inWizard, 'stopped service still in client catalog').toBe(false);
    expect(back, 'reactivated service back in client catalog').toBe(true);
    return `stopped: row says "${after.slice(-40)}"; client catalog without it, and with it after Reactivate`;
  });
  await R.check('AW-34', async () => {
    await page.goto('/admin/lookups'); await page.waitForTimeout(800);
    const key = `QA_P8M6_${CODE.slice(2)}`;
    await page.getByRole('button').filter({ hasText: t(lng, 'admin.lookups.add') }).first().click();
    let d = dialog(page); let tb = d.getByRole('textbox');
    await tb.nth(0).fill(key); await tb.nth(1).fill(`مدينة qa-p8m6 ${CODE}`); await tb.nth(2).fill(`qa-p8m6 City ${CODE}`);
    await d.locator('button[type=submit]').click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    const row = () => page.locator('tr').filter({ hasText: `qa-p8m6 City ${CODE}` }).first();
    await expect(row()).toBeVisible();
    await row().getByRole('button').first().click();
    d = dialog(page); tb = d.getByRole('textbox');
    await tb.nth(2).fill(`qa-p8m6 CityR ${CODE}`);
    await d.locator('button[type=submit]').click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    await expect(page.locator('tr').filter({ hasText: `qa-p8m6 CityR ${CODE}` }).first()).toBeVisible();
    await page.locator('tr').filter({ hasText: `qa-p8m6 CityR ${CODE}` }).first().getByRole('button', { name: t(lng, 'admin.deactivate'), exact: true }).click();
    await page.waitForTimeout(1200);
    const cities = JSON.stringify((await (await import('../b3-support')).req('GET', '/api/v1/lookups/cities', cl.token)).json);
    expect(cities, 'inactive city still offered to clients').not.toContain(`qa-p8m6 CityR ${CODE}`);
    return 'added, renamed, deactivated; hidden from the client list (API lookups/cities)';
  });

  // ---------------- AW-43 decline reason in admin history
  const p2 = await qaProject(cl, 'p4-43');
  await R.check('AW-43', async () => {
    await assignTo(p2.designId, des2.id);
    const dec = await act(des2.token, p2.designId, 'decline', { reason: 'qa-p8m6 declined in part 4' });
    expect(dec.status).toBeLessThan(300);
    await page.goto(`/admin/services/${p2.designId}`); await page.waitForTimeout(2000);
    const hist = await bodyText(page);
    expect(hist, 'decline reason in the admin history').toContain('qa-p8m6 declined in part 4');
    const cp = await personPage(browser, lng, asC, baseURL!);
    try {
      await cp.goto(`/client/projects/${p2.projectId}/services/${p2.designId}`); await cp.waitForTimeout(2000);
      expect(await bodyText(cp), 'client sees the decline reason').not.toContain('qa-p8m6 declined');
    } finally { await cp.context().close(); }
    return 'admin history shows the reason; client page does not';
  });

  // ---------------- AW-51 grant extra revisions
  const p3 = await qaProject(cl, 'p4-51');
  await assignTo(p3.designId, des.id); await act(des.token, p3.designId, 'accept');
  for (let i = 1; i <= 3; i++) { await deliverApi(asF, p3.designId, `p4 round ${i}`); await reviseApi(asC, p3.designId, `qa-p8m6 revision number ${i}`); }
  await deliverApi(asF, p3.designId, 'p4 round 4');
  await R.check('AW-51', async () => {
    await page.goto(`/admin/services/${p3.designId}`); await page.waitForTimeout(1500);
    await button(page, lng, 'adminDelivery.grant.button').click();
    const d = dialog(page);
    const grant = async (n: string, reason: string) => {
      await d.getByLabel(t(lng, 'adminDelivery.grant.count')).fill(n);
      await d.getByLabel(t(lng, 'adminDelivery.grant.reason'), { exact: true }).fill(reason);
      await d.getByRole('button', { name: t(lng, 'adminDelivery.grant.confirm'), exact: true }).click();
      await page.waitForTimeout(700);
    };
    await grant('0', 'qa-p8m6 grant reason ok'); await expect(d.getByText(t(lng, 'adminDelivery.grant.countRange'))).toBeVisible();
    await grant('6', 'qa-p8m6 grant reason ok'); await expect(d.getByText(t(lng, 'adminDelivery.grant.countRange'))).toBeVisible();
    await grant('3', ''); await expect(d).toBeVisible();
    await grant('3', 'qa-p8m6 the client lost time');
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    await page.reload(); await page.waitForTimeout(1500);
    const txt = await bodyText(page);
    expect(txt).toContain(t(lng, 'adminSvc.revisionsUsed', { used: 3, allowed: 6 }));
    return 'valid grant of 3 -> 3 of 6 rounds';
  });

  // ---------------- AW-53/54 ratings, AW-62/63 chat
  const p4 = await qaProject(cl, 'p4-53');
  await assignTo(p4.designId, des.id); await act(des.token, p4.designId, 'accept');
  await deliverApi(asF, p4.designId, 'p4 final'); await acceptApi(asC, p4.designId);
  await rateApi(asC, p4.designId, 4, 'qa-p8m6 rating comment to hide');
  await R.check('AW-53/54', async () => {
    await page.goto('/admin/ratings'); await page.waitForTimeout(2000);
    const item = page.locator('main').locator('tr, li, article').filter({ hasText: 'qa-p8m6 rating comment to hide' }).first();
    await expect(item).toBeVisible();
    const before = (await item.innerText()).replace(/\s+/g, ' ');
    await item.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hide'), exact: true }).click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'adminDelivery.ratings.hideReason')).fill('short');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hideConfirm'), exact: true }).click(); await page.waitForTimeout(700);
    await expect(d).toBeVisible();
    await d.getByLabel(t(lng, 'adminDelivery.ratings.hideReason')).fill('qa-p8m6 hiding the comment in part 4');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hideConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    await page.reload(); await page.waitForTimeout(2000);
    const txt = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    expect(txt, 'hidden comment still shown').not.toContain('qa-p8m6 rating comment to hide');
    return `stars row before hide: ${before.slice(0, 120)}; after reload comment gone`;
  });
  await R.check('AW-62/63', async () => {
    await sendApi(des.token, p4.projectId, 'qa-p8m6 freelancer message to hide');
    await page.goto(chatUrl('admin', p4.projectId)); await page.waitForTimeout(2000);
    await page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).fill('qa-p8m6 admin note');
    await button(page, lng, 'chat.send').click();
    const mine = messages(page).filter({ hasText: 'qa-p8m6 admin note' });
    await expect(mine).toBeVisible({ timeout: 10_000 });
    const role = (await mine.innerText()).replace(/\s+/g, ' ');
    const target = messages(page).filter({ hasText: 'qa-p8m6 freelancer message to hide' });
    await target.getByRole('button', { name: t(lng, 'chat.hide'), exact: true }).click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'chat.hideReasonLabel')).fill('qa-p8m6 hide in part 4');
    await d.getByRole('button', { name: t(lng, 'chat.hideConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden({ timeout: 8000 });
    const cp = await personPage(browser, lng, asC, baseURL!);
    try {
      await cp.goto(chatUrl('client', p4.projectId)); await cp.waitForTimeout(2500);
      const ct = await bodyText(cp);
      expect(ct).toContain(t(lng, 'chat.hiddenPlaceholder'));
      expect(ct, 'reason leaks to the client').not.toContain('qa-p8m6 hide in part 4');
      expect(ct).not.toContain('qa-p8m6 freelancer message to hide');
    } finally { await cp.context().close(); }
    return `admin message shows: "${role.slice(0, 80)}"; hidden message seen by client as placeholder without reason`;
  });

  // ---------------- AW-67 keyboard, AW-68 zoom 200%
  const p5 = await qaProject(cl, 'p4-67');
  await assignTo(p5.designId, des.id); await act(des.token, p5.designId, 'accept');
  await R.check('AW-67', async () => {
    const out: string[] = [];
    await page.goto(`/admin/services/${p5.designId}`); await page.waitForTimeout(1500);
    for (const k of ['adminSvc.action.hold', 'adminSvc.action.cancel', 'adminSvc.action.reassign']) {
      const b = page.getByRole('button', { name: t(lng, k), exact: true });
      await b.focus(); await page.keyboard.press('Enter');
      const d = dialog(page); await expect(d).toBeVisible();
      for (let i = 0; i < 14; i++) await page.keyboard.press('Tab');
      const inside = await page.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
      await page.keyboard.press('Escape'); await expect(d).toBeHidden();
      const back = await page.evaluate(() => document.activeElement?.textContent?.trim() ?? '');
      expect(inside, `${k}: focus escaped the dialog`).toBeTruthy();
      out.push(`${k.split('.').pop()}: inside ${inside}, focus back on "${back.slice(0, 20)}"`);
    }
    await openCatalog();
    await page.getByRole('button').filter({ hasText: t(lng, 'admin.catalog.add') }).first().focus(); await page.keyboard.press('Enter');
    const d = dialog(page); await expect(d).toBeVisible();
    for (let i = 0; i < 14; i++) await page.keyboard.press('Tab');
    const inside = await page.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
    await page.keyboard.press('Escape'); await expect(d).toBeHidden();
    expect(inside, 'catalog dialog: focus escaped').toBeTruthy();
    out.push(`catalog: inside ${inside}, back on "${(await page.evaluate(() => document.activeElement?.textContent?.trim() ?? '')).slice(0, 20)}"`);
    return out.join('; ');
  });
  await R.check('AW-68', async () => {
    await page.setViewportSize({ width: 640, height: 400 }); // 1280 px at 200% zoom
    const res: string[] = [];
    for (const u of ['/admin', '/admin/queue', `/admin/services/${p5.designId}`, '/admin/catalog', '/admin/audit-log']) {
      await page.goto(u); await page.waitForTimeout(1200);
      const o = await page.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth }));
      res.push(`${u.replace(p5.designId, ':id')} ${o.sw > o.cw + 1 ? 'OVERFLOW ' + o.sw + '>' + o.cw : 'ok'}`);
    }
    await page.screenshot({ path: `uat-out/p4-admin/zoom200-${lng}.png`, fullPage: false }).catch(() => undefined);
    await page.setViewportSize({ width: 1280, height: 720 });
    expect(res.filter((r) => r.includes('OVERFLOW')), 'page wider than 200% viewport').toEqual([]);
    return res.join('; ');
  });
  R.skip('AW-69', 'not run (manual): NVDA');
  R.skip('AW-70', 'not run (manual): NVDA');
  R.save();
  void ar; void png; void signInPage; void adminAction; void qaEmail; void outbox;
});
