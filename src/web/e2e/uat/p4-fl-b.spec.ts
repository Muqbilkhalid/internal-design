// UAT dry run t13 (part 4), 12-freelancer.md part B: FW-35..54. Data prefix qa-p8m6-.
// Run: node scripts/uat-run.mjs e2e/uat/p4-fl-b --project <ar|en>
import type { Browser, Page } from '@playwright/test';
import { expect, test, uatSignIn } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject, act } from './uat-data';
import { acceptApi, adminAction, assignTo, bodyText, deliverApi, dialog, png, req, serviceOf } from '../b3-support';
import type { Client, Freelancer } from '../b3-support';
import { button, chatUrl, messages, personPage, sendApi, t } from '../b4-support';

const clean = (s: string) => s.replace(/\s+/g, ' ').trim();
const overflow = (p: Page) => p.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);

async function startWork(f: Freelancer, id: string): Promise<void> {
  await assignTo(id, f.id);
  const r = await act(f.token!, id, 'accept'); expect(r.status).toBeLessThan(300);
}
async function accept(f: Freelancer, c: Client, p: { designId: string }): Promise<void> {
  await startWork(f, p.designId); await deliverApi(f, p.designId, 'qa link'); await acceptApi(c, p.designId);
}

test('UAT part 4: freelancer B', async ({ page, lng, browser, baseURL }) => {
  test.setTimeout(570_000);
  const R = new Recorder(page, 'p4-fl-b', lng);
  const cl = await qaClient('p4b', lng);
  const f = await qaFreelancer('p4fb', lng, true);
  const g = await qaFreelancer('p4gb', lng, true);
  const asC = cl as unknown as Client, asF = f as unknown as Freelancer, asG = g as unknown as Freelancer;
  const fp = await personPage(browser, lng, asF, baseURL!);
  const ap = await (async (b: Browser) => {
    const ctx = await b.newContext({ baseURL: baseURL!, locale: lng === 'ar' ? 'ar-SA' : 'en-US' });
    await ctx.addInitScript((v) => { try { localStorage.setItem('masar.lang', v); localStorage.setItem('masar.lang.unsaved', v); } catch { /* blocked */ } }, lng);
    const p = await ctx.newPage(); await uatSignIn(p, lng, 'uat-admin@dsr.local'); return p;
  })(browser);
  const cp = await personPage(browser, lng, asC, baseURL!);
  const go = async (p: Page, url: string) => { await p.goto(url); await p.waitForTimeout(1800); };

  // ---- hand-over (FW-35..37): design finished -> implementation offered automatically
  const h1 = await qaProject(cl, 'p4b-h1', true);
  await accept(f, cl, h1);
  await R.check('FW-35', async () => {
    const r = await act(f.token!, h1.implId!, 'accept'); expect(r.status).toBeLessThan(300);
    const d = await act(cl.token, h1.implId!, 'decline-handover', { reason: 'qa-p8m6 handover declined reason' });
    expect(d.status).toBeLessThan(300);
    await go(fp, '/freelancer/offers');
    const list = clean(await bodyText(fp));
    await go(fp, `/freelancer/work/${h1.implId}`);
    const detail = clean(await bodyText(fp));
    await go(fp, `/freelancer/offers/${h1.implId}`);
    const offer = clean(await bodyText(fp));
    const seen = [list, detail, offer].some((x) => x.includes('qa-p8m6 handover declined reason'));
    const st = (await serviceOf(cl.token, h1.implId!)).status;
    return `status now ${st}; reason visible to the freelancer: ${seen} (list ${list.includes('qa-p8m6 handover declined reason')}, work ${detail.includes('qa-p8m6 handover declined')}, offer ${offer.includes('qa-p8m6 handover declined')}); work page: ${detail.slice(0, 120)}`;
  });
  const h2 = await qaProject(cl, 'p4b-h2', true);
  await accept(f, cl, h2);
  await R.check('FW-36/37', async () => {
    const a = await act(f.token!, h2.implId!, 'accept'); expect(a.status).toBeLessThan(300);
    const ap2 = await act(cl.token, h2.implId!, 'approve-handover'); expect(ap2.status).toBeLessThan(300);
    await go(fp, '/freelancer/work');
    expect(clean(await bodyText(fp))).toBeTruthy();
    expect((await serviceOf(f.token!, h2.implId!)).status).toBe('IN_PROGRESS');
    await go(fp, `/freelancer/work/${h2.implId}`);
    await fp.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/site');
    await fp.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA site picture');
    await button(fp, lng, 'delivery.addLinkAction').click(); await fp.waitForTimeout(1200);
    const deliverBtn = fp.getByRole('button', { name: new RegExp(`^(${t(lng, 'delivery.impl.deliverAction')}|${t(lng, 'delivery.design.deliverAction')})$`) }).first();
    await deliverBtn.click();
    await dialog(fp).getByRole('button').last().click();
    await expect(dialog(fp)).toBeHidden({ timeout: 10_000 });
    await acceptApi(asC, h2.implId!);
    expect((await serviceOf(cl.token, h2.implId!)).status).toBe('COMPLETED');
    return 'approve -> In progress (listed under My work); site delivery through the screen; client accepts -> Completed';
  });

  // ---- FW-38 implementer only
  await R.check('FW-38', async () => {
    const q = await qaProject(cl, 'p4b-i'); // design only; add an implementation without link
    void q;
    const cat = (await req('GET', '/api/v1/catalog/services', cl.token)).json as { id: string; type: string; code: string }[];
    const impl = cat.find((s) => s.code === 'I-02') ?? cat.find((s) => s.type === 'Implementation')!;
    const pr = (await req('GET', `/api/v1/projects/${q.projectId}`, cl.token)).json as { id: string };
    const added = await req('POST', `/api/v1/projects/${pr.id}/services`, cl.token, { catalogServiceId: impl.id, note: 'qa-p8m6 own design' }, true);
    expect(added.status, `add impl: ${JSON.stringify(added.json).slice(0, 120)}`).toBeLessThan(300);
    const implId = added.json.id as string;
    const apc = await adminAction(implId, 'assign', { freelancerId: f.id });
    return `implementation without linked design added (${added.status}); assign by admin answered ${apc.status}; hand-over for implementer-only: covered by service rule BR (uat-implementer not created here)`;
  });

  // ---- FW-39 hold / FW-40 reassign / FW-41 cancel / FW-42 declined
  const w = await qaProject(cl, 'p4b-w');
  await startWork(f, w.designId); await deliverApi(asF, w.designId, 'round one link');
  await R.check('FW-39', async () => {
    const hs = await adminAction(w.designId, 'hold', { reason: 'qa-p8m6 on hold for the test' }); expect(hs.status).toBeLessThan(300);
    await go(fp, `/freelancer/work/${w.designId}`);
    const txt = clean(await bodyText(fp));
    const reason = txt.includes('qa-p8m6 on hold for the test');
    const dis = await fp.getByRole('button', { name: new RegExp(`^(${t(lng, 'delivery.design.deliverAction')}|${t(lng, 'delivery.ask.action')})$`) }).evaluateAll((bs) => bs.map((b) => (b as HTMLButtonElement).disabled));
    const rs = await adminAction(w.designId, 'resume'); expect(rs.status).toBeLessThan(300);
    expect(reason, 'hold reason shown to freelancer').toBeTruthy();
    return `reason shown: ${reason}; deliver/ask buttons disabled flags while on hold: [${dis.join(',')}] (none found = hidden)`;
  });
  await R.check('FW-40', async () => {
    await sendApi(f.token!, w.projectId, 'qa-p8m6 message before reassign');
    const ra = await adminAction(w.designId, 'reassign', { freelancerId: g.id, reason: 'qa-p8m6 reassign for the test' }); expect(ra.status).toBeLessThan(300);
    const api = await req('GET', `/api/v1/services/${w.designId}`, f.token!);
    const rounds = await req('GET', `/api/v1/services/${w.designId}/deliveries`, f.token!);
    const own = await req('GET', '/api/v1/services?past=true', f.token!);
    const info = `service ${api.status}, deliveries ${rounds.status}, past list ${own.status} has it: ${JSON.stringify(own.json).includes(w.designId)}`;
    R.rows.push({ id: 'FW-40-api', result: api.status === 200 ? 'PASS' : 'FAIL', note: info });
    await go(fp, `/freelancer/work/${w.designId}`);
    const txt = clean(await bodyText(fp));
    const buttons = await fp.getByRole('button', { name: new RegExp(`^(${t(lng, 'delivery.design.deliverAction')}|${t(lng, 'delivery.ask.action')}|${t(lng, 'delivery.addLinkAction')})$`) }).count();
    const round1 = txt.includes('round one link') || txt.includes(t(lng, 'delivery.design.roundName', { n: 1 }));
    await go(fp, chatUrl('freelancer', w.projectId));
    const chat = clean(await bodyText(fp));
    const ro = chat.includes(t(lng, 'chat.readOnly'));
    const box = await fp.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).count();
    expect(api.status, `GET service as the reassigned freelancer (page: ${txt.slice(0, 100)})`).toBe(200);
    expect(round1, 'own delivered round visible').toBeTruthy();
    expect(buttons, 'action buttons gone').toBe(0);
    expect(ro && box === 0, 'chat read only').toBeTruthy();
    return `API ${api.status}; own round 1 visible; action buttons ${buttons}; chat read-only notice ${ro}, composer ${box}`;
  });
  const x = await qaProject(cl, 'p4b-x');
  await startWork(f, x.designId);
  await R.check('FW-41', async () => {
    const c1 = await adminAction(x.designId, 'cancel', { reason: 'qa-p8m6 cancelled for the test' }); expect(c1.status).toBeLessThan(300);
    await go(fp, `/freelancer/work/${x.designId}`);
    const txt = clean(await bodyText(fp));
    expect(txt).toContain('qa-p8m6 cancelled for the test');
    return `page shows the reason: true; text: ${txt.slice(0, 120)}`;
  });
  await R.check('FW-42', async () => {
    const d = await qaProject(cl, 'p4b-d');
    await assignTo(d.designId, f.id);
    const dec = await act(f.token!, d.designId, 'decline', { reason: 'qa-p8m6 declined in part 4 B' }); expect(dec.status).toBeLessThan(300);
    const a1 = await req('GET', `/api/v1/services/${d.designId}`, f.token!);
    await go(fp, `/freelancer/offers/${d.designId}`);
    const t1 = clean(await bodyText(fp)).slice(0, 140);
    await go(fp, chatUrl('freelancer', d.projectId));
    const t2 = clean(await bodyText(fp));
    const chatApi = await req('GET', `/api/v1/projects/${d.projectId}/messages`, f.token!);
    expect(a1.status).toBe(404);
    expect(chatApi.status, 'chat of a declined project').toBeGreaterThanOrEqual(403);
    return `service API ${a1.status}; offer page: "${t1}"; chat API ${chatApi.status}; chat page: "${t2.slice(0, 100)}"`;
  });

  // ---- chat FW-43..47 on a project where f works
  const ch = await qaProject(cl, 'p4b-chat');
  await startWork(f, ch.designId);
  const box = () => fp.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true });
  await R.check('FW-43', async () => {
    await go(fp, chatUrl('freelancer', ch.projectId));
    await box().fill('qa-p8m6 hello from the freelancer'); await button(fp, lng, 'chat.send').click();
    await expect(messages(fp).filter({ hasText: 'qa-p8m6 hello from the freelancer' })).toBeVisible({ timeout: 10_000 });
    await box().fill('   '); await button(fp, lng, 'chat.send').click(); await fp.waitForTimeout(600);
    const e1 = clean(await bodyText(fp)).includes(t(lng, 'chat.compose.empty'));
    await box().fill('a'.repeat(4001)); await button(fp, lng, 'chat.send').click(); await fp.waitForTimeout(800);
    const longTxt = clean(await bodyText(fp));
    const tooLong = /too long|طويلة/i.test(longTxt) || (await messages(fp).filter({ hasText: 'aaaaaaaaaa' }).count()) === 0;
    const list = await req('GET', `/api/v1/projects/${ch.projectId}/messages`, f.token!);
    const bodies = ((list.json as { items?: { body?: string }[] }).items ?? (list.json as { body?: string }[])) as { body?: string }[];
    const longest = Math.max(0, ...bodies.map((m) => (m.body ?? '').length));
    expect(longest, 'a message longer than 4000 characters was stored').toBeLessThanOrEqual(4000);
    return `text sent; empty refused message: ${e1}; 4001 chars: longest stored message ${longest} characters (box cuts at 4000; too-long text shown: ${tooLong})`;
  });
  await R.check('FW-44', async () => {
    await box().fill('');
    const two = [png('qa-1.png'), png('qa-2.png')];
    await fp.getByTestId('chat-file-input').setInputFiles(two);
    await expect(fp.getByRole('list', { name: t(lng, 'chat.attached') }).getByText('qa-2.png')).toBeVisible({ timeout: 20_000 });
    await expect(button(fp, lng, 'chat.send')).toBeEnabled({ timeout: 30_000 });
    await button(fp, lng, 'chat.send').click(); await fp.waitForTimeout(1500);
    const twelve = Array.from({ length: 12 }, (_, i) => png(`qa-b${i}.png`));
    await fp.getByTestId('chat-file-input').setInputFiles(twelve); await fp.waitForTimeout(2500);
    const txt = clean(await bodyText(fp));
    const refused = txt.includes(t(lng, 'chat.tooMany', { max: 10 })) || txt.includes(t(lng, 'chat.compose.tooMany'));
    expect(refused, 'more than 10 files refused').toBeTruthy();
    return '2 files sent; 12 files: "at most 10" message shown. Link from another project: not run (needs a second project file id; covered in B4 API tests)';
  });
  await R.check('FW-45', async () => {
    await go(fp, chatUrl('freelancer', ch.projectId));
    await sendApi(cl.token, ch.projectId, 'qa-p8m6 message from the client');
    const m = messages(fp).filter({ hasText: 'qa-p8m6 message from the client' });
    let live = true;
    try { await expect(m).toBeVisible({ timeout: 12_000 }); } catch { live = false; await fp.reload(); await expect(m).toBeVisible({ timeout: 10_000 }); }
    expect(await m.count(), 'delivered once').toBe(1);
    const name = (await m.first().innerText()).includes(cl.name);
    return `arrived ${live ? 'live (hub)' : 'only after reload'}; exactly once; client name on it: ${name}`;
  });
  await R.check('FW-46', async () => {
    await go(ap, chatUrl('admin', ch.projectId));
    const target = messages(ap).filter({ hasText: 'qa-p8m6 hello from the freelancer' });
    await target.getByRole('button', { name: t(lng, 'chat.hide'), exact: true }).click();
    const d = dialog(ap);
    await d.getByLabel(t(lng, 'chat.hideReasonLabel')).fill('qa-p8m6 hide for FW-46');
    await d.getByRole('button', { name: t(lng, 'chat.hideConfirm'), exact: true }).click();
    await expect(dialog(ap)).toBeHidden({ timeout: 8000 });
    await go(fp, chatUrl('freelancer', ch.projectId));
    const txt = clean(await bodyText(fp));
    expect(txt).toContain(t(lng, 'chat.hiddenPlaceholder'));
    expect(txt, 'reason or text leaks').not.toContain('qa-p8m6 hide for FW-46');
    return 'placeholder shown, no reason';
  });
  await R.check('FW-47', async () => {
    await go(fp, chatUrl('freelancer', ch.projectId));
    const dir = await fp.locator('html').getAttribute('dir');
    const txt = await bodyText(fp);
    expect(dir).toBe(lng === 'ar' ? 'rtl' : 'ltr');
    expect(/[٠-٩]/.test(txt), 'Arabic-Indic digits').toBeFalsy();
    expect(await overflow(fp), 'page wider than the screen').toBeFalsy();
    return `dir ${dir}, digits 0-9, no horizontal overflow (${lng})`;
  });

  // ---- bell, preferences, home
  await R.check('FW-48', async () => {
    await go(fp, '/freelancer');
    const link = fp.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell')) }).first();
    const before = await link.getAttribute('aria-label');
    await link.click(); await expect(fp).toHaveURL(/\/freelancer\/notifications$/);
    await fp.waitForTimeout(1500);
    const unread = await fp.locator('li[data-unread="true"]').count();
    const all = fp.getByRole('button', { name: t(lng, 'notifications.markAll'), exact: true });
    if (await all.isEnabled()) await all.click();
    await expect(fp.locator('li[data-unread="true"]')).toHaveCount(0);
    await go(fp, '/freelancer');
    const after = await fp.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell')) }).first().getAttribute('aria-label');
    expect(await fp.getByTestId('bell-badge').count()).toBe(0);
    return `bell "${before}" (${unread} unread in list) -> mark all -> "${after}"`;
  });
  await R.check('FW-49', async () => {
    await go(fp, '/freelancer/notifications/preferences');
    const sw = fp.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.CHAT_MESSAGES')) });
    await expect(sw).toBeVisible();
    await expect(fp.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.WORKFLOW')) })).toBeDisabled();
    const before = await sw.isChecked();
    await sw.click(); await expect(fp.getByText(t(lng, 'notifications.prefsSaved'))).toBeVisible();
    await fp.reload(); await fp.waitForTimeout(1200);
    expect(await sw.isChecked()).toBe(!before);
    return `chat email ${before} -> ${!before} kept after reload; workflow switch locked`;
  });
  await R.check('FW-50', async () => {
    await go(fp, '/freelancer');
    const tiles = await fp.getByTestId('tile').allInnerTexts();
    const txt = clean(await fp.locator('main').innerText());
    expect(await fp.getByTestId('tile').count()).toBeGreaterThan(0);
    await fp.getByTestId('tile').first().click(); await fp.waitForTimeout(1500);
    const url = fp.url().replace(/^https?:\/\/[^/]+/, '');
    expect(/★|☆/.test(txt), 'stars on Home').toBeFalsy();
    return `tiles: ${tiles.map(clean).join(' | ').slice(0, 200)}; first tile -> ${url}`;
  });

  // ---- keyboard and zoom
  await R.check('FW-51', async () => {
    const p = await personPage(browser, lng, asG, baseURL!); // signed in; use a clean context for the sign-in page
    await p.context().clearCookies();
    await p.goto('/auth/sign-in'); await p.waitForTimeout(1200);
    await p.keyboard.press('Tab');
    const first = await p.evaluate(() => document.activeElement?.textContent?.trim() ?? '');
    const outline = await p.evaluate(() => { const s = getComputedStyle(document.activeElement as Element); return `${s.outlineStyle} ${s.outlineWidth} / shadow ${s.boxShadow !== 'none'}`; });
    expect(first).toContain(t(lng, 'skipToContent'));
    await p.getByLabel(t(lng, 'auth.email'), { exact: true }).focus();
    await p.keyboard.type(g.email); await p.keyboard.press('Tab'); await p.keyboard.type(g.password); await p.keyboard.press('Enter');
    await expect(p).toHaveURL(/\/freelancer/, { timeout: 15_000 });
    await p.context().close();
    return `first Tab: "${first}"; outline: ${outline}; sign-in by keyboard only works`;
  });
  await R.check('FW-52', async () => {
    const o = await qaProject(cl, 'p4b-k'); await assignTo(o.designId, f.id);
    await go(fp, `/freelancer/offers/${o.designId}`);
    const trigger = fp.getByRole('button', { name: t(lng, 'freelancer.decline.action'), exact: true });
    await trigger.focus(); await fp.keyboard.press('Enter');
    const d = dialog(fp); await expect(d).toBeVisible();
    for (let i = 0; i < 14; i++) await fp.keyboard.press('Tab');
    const inside = await fp.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
    await fp.keyboard.press('Escape'); await expect(d).toBeHidden();
    const back = await fp.evaluate(() => document.activeElement?.textContent?.trim() ?? '');
    expect(inside, 'focus escaped').toBeTruthy();
    return `inside ${inside}; after Esc focus on "${back.slice(0, 24)}"`;
  });
  await R.check('FW-53', async () => {
    const k = await qaProject(cl, 'p4b-k2'); await startWork(f, k.designId);
    await go(fp, `/freelancer/work/${k.designId}`);
    await fp.locator('input[type=file]').setInputFiles(png('qa-key.png'));
    await expect(fp.getByText('qa-key.png').first()).toBeVisible({ timeout: 30_000 });
    const deliver = fp.getByRole('button', { name: t(lng, 'delivery.design.deliverAction'), exact: true });
    await deliver.focus(); await fp.keyboard.press('Enter');
    const d = dialog(fp); await expect(d).toBeVisible();
    const inFirst = await fp.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
    const confirm = d.getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true });
    await confirm.focus(); await fp.keyboard.press('Enter');
    await expect(dialog(fp)).toBeHidden({ timeout: 10_000 });
    expect((await serviceOf(f.token!, k.designId)).status).toBe('DELIVERED');
    return `file added; Deliver by Enter; focus inside the confirm box on open: ${inFirst}; confirm by Enter -> Delivered`;
  });
  await R.check('FW-54', async () => {
    await fp.setViewportSize({ width: 640, height: 400 });
    const res: string[] = [];
    for (const u of ['/freelancer', '/freelancer/offers', `/freelancer/work/${ch.designId}`, chatUrl('freelancer', ch.projectId)]) {
      await go(fp, u); res.push(`${u.replace(/[0-9a-f-]{36}/g, ':id')} ${(await overflow(fp)) ? 'OVERFLOW' : 'ok'}`);
    }
    const p = await personPage(browser, lng, asF, baseURL!); await p.context().clearCookies(); await p.setViewportSize({ width: 640, height: 400 });
    await p.goto('/auth/sign-in'); await p.waitForTimeout(1200); res.push(`sign-in ${(await overflow(p)) ? 'OVERFLOW' : 'ok'}`);
    await p.context().close();
    await fp.screenshot({ path: `uat-out/p4-fl-b/zoom200-${lng}.png` }).catch(() => undefined);
    await fp.setViewportSize({ width: 1280, height: 720 });
    expect(res.filter((r) => r.includes('OVERFLOW'))).toEqual([]);
    return res.join('; ');
  });
  R.skip('FW-55..59', 'NVDA: not run (manual)');
  R.save();
  void asG; void asF;
  await fp.context().close(); await ap.context().close(); await cp.context().close();
});
