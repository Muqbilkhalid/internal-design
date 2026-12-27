// UAT dry run t13 (part 4), 12-freelancer.md part A: FW-01..05, 10, 12, 14, 15, 19, 20, 25, 28, 30. Data prefix qa-p8m6-.
// Run: node scripts/uat-run.mjs e2e/uat/p4-fl-a --project <ar|en>
import { mkdirSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import type { Browser, Page } from '@playwright/test';
import { expect, test, uatSignIn } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject, qaEmail } from './uat-data';
import { adminToken, assignTo, bodyText, deliverApi, dialog, req, reviseApi, serviceOf } from '../b3-support';
import type { Client, Freelancer } from '../b3-support';
import { button, personPage, t } from '../b4-support';
import { call, outbox, qaPassword } from '../support';

const ADMIN = 'uat-admin@dsr.local';
const clean = (s: string) => s.replace(/\s+/g, ' ').trim();

async function blankPage(browser: Browser, lng: 'ar' | 'en', baseURL: string): Promise<Page> {
  const ctx = await browser.newContext({ baseURL, locale: lng === 'ar' ? 'ar-SA' : 'en-US' });
  await ctx.addInitScript((v) => { try { localStorage.setItem('masar.lang', v); localStorage.setItem('masar.lang.unsaved', v); } catch { /* blocked */ } }, lng);
  return ctx.newPage();
}
async function uiSignIn(page: Page, lng: 'ar' | 'en', email: string, pw: string): Promise<void> {
  await page.goto('/auth/sign-in');
  await page.getByLabel(t(lng, 'auth.email'), { exact: true }).fill(email);
  await page.getByLabel(t(lng, 'auth.password'), { exact: true }).fill(pw);
  await page.getByRole('button', { name: t(lng, 'auth.submit'), exact: true }).click();
}

test('UAT part 4: freelancer A', async ({ page, lng, browser, baseURL }) => {
  test.setTimeout(560_000);
  const R = new Recorder(page, 'p4-fl-a', lng);
  const cl = await qaClient('p4a', lng);
  const f = await qaFreelancer('p4fa', lng, true);
  const asC = cl as unknown as Client, asF = f as unknown as Freelancer;
  const adminPage = await blankPage(browser, lng, baseURL!);
  await uatSignIn(adminPage, lng, ADMIN);
  // implementer-only freelancer (for FW-15), created by the admin API
  const implEmail = qaEmail('p4impl');
  const cat = (await call('GET', '/api/v1/catalog/services')).json as { id: string; type: string }[];
  const cities = ((await call('GET', '/api/v1/lookups/cities')).json as { id: string }[]).slice(0, 1).map((c) => c.id);
  const implOnly = await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: `qa-p8m6 implementer only ${implEmail.slice(-12)}`, email: implEmail, mobile: `+9665${String(Math.floor(Math.random() * 1e8)).padStart(8, '0')}`,
    preferredLanguage: lng.toUpperCase(), bio: 'qa-p8m6', cityIds: cities, workRoles: ['Implementer'], serviceIds: cat.filter((s) => s.type === 'Implementation').map((s) => s.id),
  });
  const implOnlyName = `qa-p8m6 implementer only ${implEmail.slice(-12)}`;

  // ---- invitation (FW-01..05)
  const newEmail = qaEmail('p4newfl');
  const newName = `qa-p8m6 New FL p4 ${newEmail.slice(-14, -10)}`;
  let link = '';
  const fresh = await blankPage(browser, lng, baseURL!);
  await R.check('FW-01', async () => {
    const since = Date.now();
    await adminPage.goto('/admin/freelancers/new');
    const tb = adminPage.getByRole('textbox');
    await tb.nth(0).fill(newName); await tb.nth(1).fill(newEmail); await tb.nth(2).fill(`05${String(Math.floor(Math.random() * 1e8)).padStart(8, '0')}`);
    const cb = adminPage.getByRole('checkbox'); await cb.nth(0).check(); await cb.nth(2).check(); await cb.nth(3).check();
    const n = await cb.count(); await cb.nth(n - 25).check(); await cb.nth(n - 24).check();
    await adminPage.locator('main button[type=submit]').click(); await adminPage.waitForTimeout(1500);
    const mail = await outbox(newEmail, 'invitation', since);
    link = `/auth/invitation?token=${encodeURIComponent(mail.data.token)}`;
    return 'invitation file in dev-outbox';
  });
  await R.check('FW-02', async () => {
    await fresh.goto(link); await fresh.waitForTimeout(1500);
    const txt = clean(await bodyText(fresh));
    expect(fresh.url()).toContain('/auth/invitation');
    return `page: ${txt.slice(0, 200)}; shows email: ${txt.includes(newEmail)}; shows name: ${txt.includes(newName)}`;
  });
  await R.check('FW-03', async () => {
    const pw = fresh.locator('input[type=password]');
    for (const c of await fresh.getByRole('checkbox').all()) await c.check();
    await pw.nth(0).fill('abc'); await pw.nth(1).fill('abc');
    await fresh.locator('button[type=submit]').click(); await fresh.waitForTimeout(800);
    const m1 = clean(await bodyText(fresh)).slice(0, 400);
    await pw.nth(0).fill('Good-pass-1234'); await pw.nth(1).fill('Other-pass-1234');
    await fresh.locator('button[type=submit]').click(); await fresh.waitForTimeout(800);
    const mismatch = clean(await bodyText(fresh));
    expect(mismatch, 'mismatch message').toContain(t(lng, 'auth.validation.passwordMismatch'));
    const good = qaPassword();
    await pw.nth(0).fill(good); await pw.nth(1).fill(good);
    await fresh.locator('button[type=submit]').click();
    await expect(fresh).toHaveURL(/\/(freelancer|auth\/sign-in)/, { timeout: 15_000 });
    (globalThis as Record<string, unknown>).__p4pw = good;
    return `short password message region: ...${m1.slice(-160)}; mismatch ok; good password -> ${fresh.url().replace(/^https?:\/\/[^/]+/, '')}`;
  });
  await R.check('FW-04', async () => {
    const p2 = await blankPage(browser, lng, baseURL!);
    await p2.goto(link); await p2.waitForTimeout(2000);
    const onOpen = clean(await bodyText(p2));
    const shownOnOpen = onOpen.includes(t(lng, 'auth.invitationUsedTitle'));
    const pw = p2.locator('input[type=password]');
    for (const c of await p2.getByRole('checkbox').all()) await c.check();
    await pw.nth(0).fill('Another-pass-123'); await pw.nth(1).fill('Another-pass-123');
    await p2.locator('button[type=submit]').click(); await p2.waitForTimeout(2000);
    const afterSubmit = clean(await bodyText(p2));
    await p2.context().close();
    const tokenValue = decodeURIComponent(link.split('token=')[1]);
    const api = await call('POST', '/api/v1/auth/invitations/accept', { token: tokenValue, password: 'Another-pass-123', clientType: 'web', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' });
    const usedShown = afterSubmit.includes(t(lng, 'auth.invitationUsedTitle'));
    expect(usedShown, `after Activate the page says (API ${api.status} ${(api.json as { code?: string }).code}): ${afterSubmit.slice(0, 200)}`).toBeTruthy();
    return `"already used" shown when the link is opened: ${shownOnOpen}; shown after pressing Activate: ${usedShown}`;
  });
  await R.check('FW-05', async () => {
    await fresh.context().clearCookies();
    await uiSignIn(fresh, lng, newEmail, (globalThis as Record<string, unknown>).__p4pw as string);
    await expect(fresh).toHaveURL(/\/freelancer/, { timeout: 15_000 });
    await fresh.waitForTimeout(1500);
    const txt = clean(await bodyText(fresh));
    return `freelancer home; shows name: ${txt.includes(newName)}; ${txt.slice(0, 120)}`;
  });
  await fresh.context().close();

  // ---- FW-10 forgot password (a qa freelancer, not uat-implementer, so no demo account is locked)
  await R.check('FW-10', async () => {
    const p = await blankPage(browser, lng, baseURL!);
    await p.goto('/auth/forgot-password');
    await p.getByLabel(t(lng, 'auth.email'), { exact: true }).fill(f.email);
    const since = Date.now();
    await button(p, lng, 'auth.sendLink').click();
    await expect(p.getByText(t(lng, 'auth.forgotSent'))).toBeVisible();
    const token = (await outbox(f.email, 'password-reset', since)).data.token;
    const next = qaPassword();
    await p.goto(`/auth/reset-password?token=${encodeURIComponent(token)}`);
    await p.getByLabel(t(lng, 'auth.newPassword'), { exact: true }).fill(next);
    await p.getByLabel(t(lng, 'auth.confirmPassword'), { exact: true }).fill(next);
    await button(p, lng, 'auth.resetSubmit').click();
    await expect(p.getByRole('heading', { name: t(lng, 'auth.resetDoneTitle') })).toBeVisible();
    const login = await call('POST', '/api/v1/auth/login/email', { email: f.email, password: next, clientType: 'mobile' });
    expect(login.status).toBe(200);
    f.password = next; asF.password = next;
    await p.context().close();
    return 'reset link works, new password signs in';
  });

  // ---- FW-12 profile edit, FW-14 deactivation
  const fp = await personPage(browser, lng, asF, baseURL!);
  await R.check('FW-12', async () => {
    await fp.goto('/freelancer/account'); await fp.waitForTimeout(1500);
    const field = fp.getByLabel(t(lng, 'account.profile.fullName'), { exact: true });
    await field.fill(`${f.name} edited`);
    await fp.getByRole('button', { name: t(lng, 'account.profile.save'), exact: true }).click();
    await expect(fp.getByText(t(lng, 'account.profile.saved')).first()).toBeVisible();
    await field.fill('');
    await fp.getByRole('button', { name: t(lng, 'account.profile.save'), exact: true }).click(); await fp.waitForTimeout(800);
    const err = await fp.getByRole('alert').allInnerTexts();
    await fp.reload(); await fp.waitForTimeout(1200);
    expect(await field.inputValue(), 'empty name must not be saved').toBe(`${f.name} edited`);
    return `saved; empty refused: "${err.join(' / ').slice(0, 80)}"`;
  });
  await R.check('FW-14', async () => {
    const tok = await adminToken();
    const d = await req('POST', `/api/v1/admin/freelancers/${f.id}/deactivate`, tok, { reason: 'qa-p8m6 deactivate test' });
    expect(d.status).toBeLessThan(300);
    await fp.goto('/freelancer/offers'); await fp.waitForTimeout(2500);
    const afterLink = fp.url().replace(/^https?:\/\/[^/]+/, '');
    await uiSignIn(fp, lng, f.email, f.password); await fp.waitForTimeout(1800);
    const msg = clean(await bodyText(fp)).slice(0, 260);
    const re = await req('POST', `/api/v1/admin/freelancers/${f.id}/reactivate`, tok, {});
    expect(re.status).toBeLessThan(300);
    await uiSignIn(fp, lng, f.email, f.password);
    await expect(fp).toHaveURL(/\/freelancer/, { timeout: 15_000 });
    return `deactivated: next page -> ${afterLink}; sign-in says: ${msg}; after reactivation sign-in works`;
  });

  // ---- FW-15 assign list, FW-19/20 decline and name hiding
  const pa = await qaProject(cl, 'p4a-15');
  await R.check('FW-15', async () => {
    await adminPage.goto(`/admin/services/${pa.designId}`); await adminPage.waitForTimeout(1500);
    await adminPage.getByRole('button', { name: t(lng, 'adminSvc.action.assign'), exact: true }).click();
    const d = dialog(adminPage); await expect(d).toBeVisible();
    const opts = await d.locator('select option').allInnerTexts();
    expect(opts.some((o) => o.includes(f.name)), 'designer offered').toBeTruthy();
    expect(opts.some((o) => o.includes(implOnlyName)), 'implementer-only offered a design').toBeFalsy();
    await adminPage.keyboard.press('Escape');
    return `${opts.length} options; designer listed, implementer-only not (create status ${implOnly.status})`;
  });
  await R.check('FW-19/20', async () => {
    const cp = await personPage(browser, lng, asC, baseURL!);
    const url = `/client/projects/${pa.projectId}/services/${pa.designId}`;
    try {
      await assignTo(pa.designId, f.id);
      await cp.goto(url); await cp.waitForTimeout(2000);
      const pending = clean(await bodyText(cp));
      expect(pending, 'name shown before accept').not.toContain(f.name);
      await fp.goto(`/freelancer/offers/${pa.designId}`); await fp.waitForTimeout(1500);
      await button(fp, lng, 'freelancer.decline.action').click();
      const d = dialog(fp);
      await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('qa-p8m6 secret decline reason');
      await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
      await expect(dialog(fp)).toBeHidden();
      await cp.goto(url); await cp.waitForTimeout(2000);
      const after = clean(await bodyText(cp));
      expect(after).not.toContain('secret decline reason');
      expect((await serviceOf(cl.token, pa.designId)).status).toBe('SUBMITTED');
      await assignTo(pa.designId, f.id);
      await fp.goto(`/freelancer/offers/${pa.designId}`); await fp.waitForTimeout(1200);
      await button(fp, lng, 'freelancer.accept.action').click();
      await dialog(fp).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
      await expect(dialog(fp)).toBeHidden();
      await cp.goto(url); await cp.waitForTimeout(2000);
      const shown = clean(await bodyText(cp)).includes(f.name);
      return `before accept name hidden; decline reason not shown to client, service back to SUBMITTED; after accept name shown: ${shown}`;
    } finally { await cp.context().close(); }
  });

  // ---- FW-25 files
  await R.check('FW-25', async () => {
    const dir = path.join(os.tmpdir(), 'qa-p8m6-files'); mkdirSync(dir, { recursive: true });
    const big = path.join(dir, 'qa-big.pdf');
    writeFileSync(big, Buffer.alloc(51 * 1024 * 1024, 1));
    const eicar = path.join(dir, 'qa-eicar.pdf');
    writeFileSync(eicar, 'X5O!P%@AP[4\\PZX54(P^)7CC)7}$' + 'EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*');
    await fp.goto(`/freelancer/work/${pa.designId}`); await fp.waitForTimeout(2000);
    await fp.locator('input[type=file]').setInputFiles(big); await fp.waitForTimeout(4000);
    const bigShown = await fp.getByText('qa-big.pdf').count();
    const m1 = (await fp.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 140);
    await fp.locator('input[type=file]').setInputFiles(eicar).catch(() => undefined); await fp.waitForTimeout(6000);
    const eShown = await fp.getByText('qa-eicar.pdf').count();
    const m2 = (await fp.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 140);
    const state = clean(await bodyText(fp));
    return `big file listed: ${bigShown} (msg "${m1}"); eicar listed: ${eShown} (msg "${m2}"); page mentions rejected: ${/reject|infect|not allowed|مرفوض|غير مسموح/i.test(state)}`;
  });

  // ---- FW-28 revision + bell, FW-30 limit
  const pb = await qaProject(cl, 'p4a-28');
  await assignTo(pb.designId, f.id);
  const acc = await req('POST', `/api/v1/services/${pb.designId}/actions/accept`, f.token, { version: (await serviceOf(f.token, pb.designId)).version }, true);
  expect(acc.status).toBeLessThan(300);
  await R.check('FW-28', async () => {
    await deliverApi(asF, pb.designId, 'p4 round 1');
    await fp.goto('/freelancer'); await fp.waitForTimeout(2500);
    const bell = async () => (await fp.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell')) }).first().getAttribute('aria-label')) ?? '';
    const before = await bell();
    await reviseApi(asC, pb.designId, 'qa-p8m6 please change the colours');
    await fp.reload(); await fp.waitForTimeout(2500);
    const after = await bell();
    await fp.goto(`/freelancer/work/${pb.designId}`); await fp.waitForTimeout(2000);
    const txt = clean(await bodyText(fp));
    expect(txt).toContain('qa-p8m6 please change the colours');
    const num = (s: string) => Number(/\d+/.exec(s)?.[0] ?? 0);
    expect(num(after)).toBeGreaterThan(num(before));
    return `bell "${before}" -> "${after}"; status text shows the client's comment`;
  });
  await R.check('FW-30', async () => {
    await deliverApi(asF, pb.designId, 'p4 round 2'); await reviseApi(asC, pb.designId, 'qa-p8m6 second revision');
    await deliverApi(asF, pb.designId, 'p4 round 3'); await reviseApi(asC, pb.designId, 'qa-p8m6 third revision');
    await deliverApi(asF, pb.designId, 'p4 round 4');
    const cp = await personPage(browser, lng, asC, baseURL!);
    try {
      await cp.goto(`/client/projects/${pb.projectId}/services/${pb.designId}`); await cp.waitForTimeout(2500);
      const ct = clean(await bodyText(cp));
      const limit = /used all|استخدمت/i.test(ct);
      const reqBtn = await cp.getByRole('button', { name: /Request changes|طلب تعديلات/ }).count();
      const extra = await req('POST', `/api/v1/services/${pb.designId}/actions/request-revision`, cl.token, { version: (await serviceOf(cl.token, pb.designId)).version, reason: 'qa-p8m6 fourth revision' }, true);
      expect(extra.status, 'a 4th client revision must be refused').toBeGreaterThanOrEqual(400);
      await fp.goto(`/freelancer/work/${pb.designId}`); await fp.waitForTimeout(2000);
      const rounds = clean(await bodyText(fp));
      return `limit text shown to client: ${limit}; request-changes buttons: ${reqBtn}; 4th revision answer ${extra.status}; freelancer sees round 4: ${rounds.includes(t(lng, 'delivery.design.roundName', { n: 4 }))}`;
    } finally { await cp.context().close(); }
  });
  R.skip('FW-55..59', 'NVDA: not run (manual)');
  R.save();
  await fp.context().close(); await adminPage.context().close();
});
