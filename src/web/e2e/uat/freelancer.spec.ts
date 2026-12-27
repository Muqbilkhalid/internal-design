// UAT dry run t10: docs/testing/uat/12-freelancer.md (UAT-FW-xx), core flow, AR + EN. Data: QA P6M3 style helpers (b3-support) with a
// qa-p8m6 project title; uat-designer used read-only for sign-in/profile steps.
import { expect, test, uatSignIn } from './uat-support';
import { Recorder } from './uat-data';
import { acceptApi, act, bodyText, button, dialog, go, newClient3, newFreelancer3, png, replyApi, reviseApi, seedPairs, serviceOf, signInPage, t, workUrl, assignTo } from '../b3-support';

test('UAT freelancer 12-freelancer.md', async ({ page, lng }) => {
  test.setTimeout(420_000);
  const R = new Recorder(page, 'freelancer', lng);
  const c = await newClient3('p8m6c', lng);
  const f = await newFreelancer3('p8m6f', lng, true);
  const s = await seedPairs(c, 'p8m6fw', 2, lng);
  const [a, b] = s.pairs;

  await R.check('FW-06', async () => {
    await page.goto('/auth/sign-in');
    await page.getByLabel(t(lng, 'auth.email'), { exact: true }).fill('uat-designer@dsr.local');
    await page.getByLabel(t(lng, 'auth.password'), { exact: true }).fill('Wrong-password-1');
    await page.getByRole('button', { name: t(lng, 'auth.submit'), exact: true }).click();
    await expect(page.getByText(t(lng, 'auth.invalidCredentials'))).toBeVisible();
  });
  await R.check('FW-07/08/09/11/13', async () => {
    await uatSignIn(page, lng, 'uat-designer@dsr.local');
    await expect(page).toHaveURL(/\/freelancer/);
    const d = await page.locator('html').getAttribute('dir'); expect(d).toBe(lng === 'ar' ? 'rtl' : 'ltr');
    expect(/[٠-٩]/.test(await bodyText(page))).toBe(false);
    await page.goto('/admin'); await page.waitForTimeout(800);
    const away = !/\/admin$/.test(page.url());
    await page.goto('/projects/new'); await page.waitForTimeout(800);
    await page.goto('/freelancer/account'); await page.waitForTimeout(1000);
    const txt = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    const del = await page.getByRole('button', { name: t(lng, 'account.delete.button') }).count();
    return `/admin left: ${away}; account page: ${txt.slice(0, 200)}; delete button count ${del}`;
  });
  await R.check('FW-60', async () => {
    await page.getByRole('button', { name: t(lng, 'nav.signOut') }).first().click();
    await expect(page).toHaveURL(/auth\/sign-in/);
    await page.goBack(); await page.waitForTimeout(800);
    return `after back: ${page.url()}`;
  });

  await assignTo(a.designId, f.id);
  await assignTo(b.designId, f.id);
  await signInPage(page, f);
  await R.check('FW-16', async () => {
    await go(page, lng, '/freelancer/offers');
    const txt = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    expect(txt).not.toContain(c.name);
    return txt.slice(0, 160);
  });
  await R.check('FW-17', async () => {
    await go(page, lng, `/freelancer/offers/${b.designId}`);
    await button(page, lng, 'freelancer.decline.action').click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('short');
    await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
    await expect(d).toBeVisible();
    const m1 = (await d.innerText()).replace(/\s+/g, ' ').slice(-90);
    await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('');
    await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
    await expect(d).toBeVisible();
    await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('qa-p8m6 declining in the dry run');
    await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    expect((await serviceOf(c.token, b.designId)).status).toBe('SUBMITTED');
    return `short-reason message: ${m1}`;
  });
  await R.check('FW-18', async () => {
    await go(page, lng, `/freelancer/offers/${a.designId}`);
    await button(page, lng, 'freelancer.accept.action').click();
    await dialog(page).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, a.designId)).status).toBe('IN_PROGRESS');
  });
  await R.check('FW-21', async () => {
    const again = await act(f.token!, a.designId, 'accept');
    expect(again.status).toBe(409);
    return 'second accept 409';
  });
  await R.check('FW-22/23', async () => {
    await go(page, lng, workUrl(a.designId));
    await button(page, lng, 'delivery.ask.action').click();
    const d = dialog(page);
    await d.getByRole('button', { name: t(lng, 'delivery.ask.send'), exact: true }).click();
    await expect(d.getByRole('alert').first()).toBeVisible();
    await d.getByLabel(t(lng, 'delivery.ask.question')).fill('qa-p8m6 question');
    await d.getByRole('button', { name: t(lng, 'delivery.ask.send'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, a.designId)).status).toBe('AWAITING_CLIENT');
    await replyApi(c, a.designId, 'qa-p8m6 answer');
    await page.reload();
    await expect(page.getByText('qa-p8m6 answer')).toBeVisible();
  });
  await R.check('FW-24/27', async () => {
    await expect(button(page, lng, 'delivery.design.deliverAction')).toBeDisabled();
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('http://example.com/x');
    await page.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA http');
    await button(page, lng, 'delivery.addLinkAction').click();
    const http = await page.getByText('QA http').count();
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/x');
    await page.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA https');
    await button(page, lng, 'delivery.addLinkAction').click();
    await expect(page.getByText('QA https').first()).toBeVisible();
    await page.locator('input[type=file]').setInputFiles({ name: 'bad.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('MZ') });
    await page.waitForTimeout(1500);
    const exe = await page.getByText('bad.exe').count();
    await page.locator('input[type=file]').setInputFiles(png('qa-p8m6.png'));
    await expect(page.getByText('qa-p8m6.png').first()).toBeVisible({ timeout: 30_000 });
    return `http link shown: ${http}; exe shown: ${exe}`;
  });
  await R.check('FW-26/29', async () => {
    await button(page, lng, 'delivery.design.deliverAction').click();
    await dialog(page).getByLabel(t(lng, 'delivery.note')).fill('qa-p8m6 note');
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, a.designId)).status).toBe('DELIVERED');
    await reviseApi(c, a.designId, 'qa-p8m6 please change');
    await page.reload();
    await expect(page.getByText('qa-p8m6 please change').first()).toBeVisible();
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/v2');
    await page.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA v2');
    await button(page, lng, 'delivery.addLinkAction').click();
    await button(page, lng, 'delivery.design.deliverAction').click();
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await page.reload();
    const txt = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    return `rounds: ${txt.indexOf(t(lng, 'delivery.design.roundName', { n: 2 })) < txt.indexOf(t(lng, 'delivery.design.roundName', { n: 1 })) ? 'round 2 first' : 'order differs'}`;
  });
  await R.check('FW-31/32/33/34', async () => {
    await acceptApi(c, a.designId);
    await page.reload();
    const txt = await bodyText(page);
    expect(txt).not.toMatch(/★|⭐/);
    await go(page, lng, `/freelancer/offers/${a.implId}`);
    await button(page, lng, 'freelancer.accept.action').click();
    await dialog(page).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
    await expect.poll(async () => (await serviceOf(c.token, a.implId)).status).toBe('PENDING_CLIENT_APPROVAL');
  });
  await R.check('FW-48/50', async () => {
    await go(page, lng, '/freelancer');
    const home = (await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 220);
    await page.getByRole('button', { name: new RegExp(t(lng, 'notifications.bell')) }).first().click();
    await page.waitForTimeout(800);
    const mark = await page.getByRole('button', { name: t(lng, 'notifications.markAll') }).count();
    return `home: ${home}; markAll buttons: ${mark}`;
  });
  R.skip('FW-55..59', 'NVDA: not run (manual)');
  R.save();
});
