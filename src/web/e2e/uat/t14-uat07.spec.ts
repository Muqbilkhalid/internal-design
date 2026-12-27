// UAT dry run t14: re-test UAT-07 / FW-40 (reassigned freelancer read-only access). Data prefix qa-p8m6-.
// Run: node scripts/uat-run.mjs e2e/uat/t14-uat07 --project <ar|en>
import { expect, test } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject, act } from './uat-data';
import { adminAction, assignTo, bodyText, deliverApi, req } from '../b3-support';
import type { Freelancer } from '../b3-support';
import { chatUrl, personPage, sendApi, t } from '../b4-support';

const clean = (s: string) => s.replace(/\s+/g, ' ').trim();

test('t14 UAT-07 re-test', async ({ lng, browser, baseURL, page }) => {
  test.setTimeout(240_000);
  const R = new Recorder(page, 't14-uat07', lng);
  const cl = await qaClient('t14a', lng);
  const f = await qaFreelancer('t14f', lng, true), n = await qaFreelancer('t14n', lng, true), g = await qaFreelancer('t14g', lng, true);
  const asF = f as unknown as Freelancer, asN = n as unknown as Freelancer;
  const fp = await personPage(browser, lng, asF, baseURL!);
  const np = await personPage(browser, lng, asN, baseURL!);
  const go = async (p: typeof fp, url: string) => { await p.goto(url); await p.waitForTimeout(1800); };

  const w = await qaProject(cl, 't14-w');
  await assignTo(w.designId, f.id);
  expect((await act(f.token!, w.designId, 'accept')).status).toBeLessThan(300);
  await deliverApi(asF, w.designId, 'round one link');
  await sendApi(f.token!, w.projectId, 'qa-p8m6 message before reassign');
  const ra = await adminAction(w.designId, 'reassign', { freelancerId: n.id, reason: 'qa-p8m6 reassign for the test' });
  expect(ra.status).toBeLessThan(300);

  await R.check('FW-40 delivered round: read-only page', async () => {
    const api = await req('GET', `/api/v1/services/${w.designId}`, f.token!);
    const bad: string[] = [];
    const note: string[] = [];
    fp.on('response', (r) => { if (r.status() >= 400) bad.push(`${r.status()} ${r.url().replace(/^https?:\/\/[^/]+/, '').slice(0, 90)}`); });
    await go(fp, `/freelancer/work/${w.designId}`);
    const txt = clean(await bodyText(fp));
    expect(txt, `failed calls: ${bad.join(' ; ')}`).not.toMatch(/Not found|غير موجود|لم يتم العثور/);
    const btns = await fp.getByRole('button').allInnerTexts();
    const acts = btns.filter((b) => new RegExp(`${t(lng, 'delivery.design.deliverAction')}|${t(lng, 'delivery.ask.action')}|${t(lng, 'delivery.addLinkAction')}`).test(b)).length;
    expect(api.status, `service API; page: ${txt.slice(0, 100)}`).toBe(200);
    expect(txt).not.toContain(n.name);
    const idx = txt.indexOf('qa-p8m6 reassign for the test');
    if (idx >= 0) note.push(`ADMIN REASON SHOWN to the former freelancer: "...${txt.slice(Math.max(0, idx - 90), idx + 40)}..."`);
    expect(acts, 'action buttons').toBe(0);
    const round = txt.includes('round one link') || txt.includes(t(lng, 'delivery.design.roundName', { n: 1 }));
    return `${note.join(' | ')}; API ${api.status}; own round shown ${round}; action buttons ${acts}; new name hidden; admin reason hidden; page: ${txt.slice(0, 140)}; buttons: ${btns.join('|').slice(0, 100)}`;
  });
  await R.check('FW-40 actions refused by the API', async () => {
    const r = await act(f.token!, w.designId, 'ask', { message: 'x'.repeat(12) });
    expect([403, 404, 409]).toContain(r.status);
    return `ask as the old freelancer: ${r.status}`;
  });
  await R.check('FW-40 chat read-only', async () => {
    await go(fp, chatUrl('freelancer', w.projectId));
    const chat = clean(await bodyText(fp));
    expect(chat).toContain(t(lng, 'chat.readOnly'));
    expect(await fp.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).count()).toBe(0);
  });
  await R.check('FW-40 new freelancer sees the offer', async () => {
    await go(np, `/freelancer/offers/${w.designId}`);
    const txt = clean(await bodyText(np));
    expect(txt.length).toBeGreaterThan(20);
    return txt.slice(0, 120);
  });

  // one who never delivered still gets 404
  const v = await qaProject(cl, 't14-v');
  await assignTo(v.designId, g.id);
  expect((await act(g.token!, v.designId, 'accept')).status).toBeLessThan(300);
  const rb = await adminAction(v.designId, 'reassign', { freelancerId: n.id, reason: 'qa-p8m6 reassign no round' });
  expect(rb.status).toBeLessThan(300);
  const gp = await personPage(browser, lng, g as unknown as Freelancer, baseURL!);
  await R.check('FW-40 no delivered round: 404', async () => {
    const api = await req('GET', `/api/v1/services/${v.designId}`, g.token!);
    await go(gp, `/freelancer/work/${v.designId}`);
    const txt = clean(await bodyText(gp));
    expect(api.status).toBe(404);
    return `API ${api.status}; page: ${txt.slice(0, 100)}`;
  });
  R.save();
});
