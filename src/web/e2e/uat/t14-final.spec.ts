// UAT dry run t14 final: re-test UAT-06 (used invitation link) and UAT-10 (reassign reason hidden). Data prefix qa-p8m6-.
// Run: node scripts/uat-run.mjs e2e/uat/t14-final --project <ar|en>
import { expect, test, tr } from './uat-support';
import { Recorder, qaClient, qaEmail, qaFreelancer, qaProject, act } from './uat-data';
import { activeServices, cityIds, e164, outbox, qaMobile, qaPassword } from '../support';
import { adminAction, assignTo, bodyText, deliverApi, req } from '../b3-support';
import { adminToken, must } from '../b2-support';
import type { Freelancer } from '../b3-support';
import { personPage } from '../b4-support';

const clean = (s: string) => s.replace(/\s+/g, ' ').trim();

test('t14 final UAT-06 + UAT-10', async ({ lng, browser, baseURL, page }) => {
  test.setTimeout(280_000);
  const R = new Recorder(page, 't14-final', lng);

  // ---- UAT-06
  const email = qaEmail('t14i'), pw = qaPassword();
  const since = Date.now();
  must(await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: `qa-p8m6 invitee ${Date.now()}`, email, mobile: e164(qaMobile()), preferredLanguage: lng.toUpperCase(), bio: 'qa-p8m6',
    cityIds: (await cityIds()).slice(0, 1), workRoles: ['Designer'], serviceIds: (await activeServices()).filter((s) => s.type === 'Design').map((s) => s.id),
  }), 'invite');
  const token = (await outbox(email, 'invitation', since)).data.token as string;
  const link = `/auth/invitation?token=${encodeURIComponent(token)}`;
  const fill = async () => {
    await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).fill(pw);
    await page.getByLabel(tr(lng, 'auth.confirmPassword'), { exact: true }).fill(pw);
    await page.getByLabel(tr(lng, 'auth.acceptTerms')).check();
    await page.getByLabel(tr(lng, 'auth.acceptPrivacy')).check();
    await page.getByRole('button', { name: tr(lng, 'auth.invitationSubmit'), exact: true }).click();
  };
  await page.goto(link); await page.waitForTimeout(1200);
  await R.check('UAT-06 first activation', async () => { await fill(); await expect(page).toHaveURL(/\/freelancer/); });
  await page.context().clearCookies();
  await page.evaluate(() => { localStorage.clear(); sessionStorage.clear(); });
  await R.check('UAT-06 same link again: already used + sign-in button', async () => {
    await page.goto(link); await page.waitForTimeout(1200);
    await fill();
    await expect(page.getByRole('heading', { name: tr(lng, 'auth.invitationUsedTitle') })).toBeVisible();
    const txt = clean(await bodyText(page));
    expect(txt).toContain(tr(lng, 'auth.invitationUsedBody'));
    expect(txt).not.toContain(tr(lng, 'auth.invitationExpiredTitle'));
    expect(await page.getByLabel(tr(lng, 'auth.newPassword'), { exact: true }).count()).toBe(0);
    expect(await page.getByRole('button', { name: tr(lng, 'auth.invitationSubmit'), exact: true }).count()).toBe(0);
    const si = page.getByRole('link', { name: tr(lng, 'auth.signInLink') }).or(page.getByRole('button', { name: tr(lng, 'auth.signInLink') })).first();
    await si.click();
    await expect(page).toHaveURL(/sign-in/);
    return `heading + body shown; sign-in goes to ${page.url().replace(/^https?:\/\/[^/]+/, '')}; text: ${txt.slice(0, 110)}`;
  });
  await R.check('UAT-06 invalid token still expired', async () => {
    await page.goto('/auth/invitation?token=not-a-real-token-qa'); await page.waitForTimeout(1200);
    await fill();
    await expect(page.getByRole('heading', { name: tr(lng, 'auth.invitationExpiredTitle') })).toBeVisible();
    expect(clean(await bodyText(page))).not.toContain(tr(lng, 'auth.invitationUsedTitle'));
  });

  // ---- UAT-10
  const cl = await qaClient('t14fa', lng);
  const f = await qaFreelancer('t14ff', lng, true), n = await qaFreelancer('t14fn', lng, true);
  const asF = f as unknown as Freelancer, asN = n as unknown as Freelancer;
  const w = await qaProject(cl, 't14-fin');
  await assignTo(w.designId, f.id);
  expect((await act(f.token!, w.designId, 'accept')).status).toBeLessThan(300);
  await deliverApi(asF, w.designId, 'round one link');
  const HOLD = 'qa-p8m6 hold reason visible', REAS = 'qa-p8m6 reassign secret reason';
  const h = await adminAction(w.designId, 'hold', { reason: HOLD });
  const ra = await adminAction(w.designId, 'reassign', { freelancerId: n.id, reason: REAS });
  expect(ra.status, `hold ${h.status}`).toBeLessThan(300);
  const fp = await personPage(browser, lng, asF, baseURL!);
  const np = await personPage(browser, lng, asN, baseURL!);
  const hist = async (tok: string) => req('GET', `/api/v1/services/${w.designId}/history`, tok);
  await R.check('UAT-10 replaced freelancer: no reason (page + API)', async () => {
    const a1 = await hist(f.token!);
    expect(a1.status).toBe(200);
    expect(JSON.stringify(a1.json)).not.toContain(REAS);
    expect(JSON.stringify(a1.json)).not.toContain(n.name);
    await fp.goto(`/freelancer/work/${w.designId}`); await fp.waitForTimeout(2000);
    const txt = clean(await bodyText(fp));
    expect(txt).not.toContain(REAS);
    expect(txt).not.toContain(n.name);
    return `history API ${a1.status}; page ${txt.length} chars; reason and new name absent; hold reason on page: ${txt.includes(HOLD)}`;
  });
  await R.check('UAT-10 admin sees reason', async () => {
    expect(JSON.stringify((await hist(await adminToken())).json)).toContain(REAS);
    return 'admin history API contains the reason';
  });
  await R.check('UAT-10 new freelancer sees hold reason, not other names', async () => {
    const b = JSON.stringify((await hist(n.token!)).json);
    expect(b).toContain(HOLD);
    expect(b).not.toContain(f.name);
    await np.goto(`/freelancer/work/${w.designId}`); await np.waitForTimeout(2000);
    const txt = clean(await bodyText(np));
    expect(txt).toContain(HOLD);
    expect(txt).not.toContain(f.name);
    return `hold reason shown (API + page); former name hidden; reassign reason on page: ${txt.includes(REAS)}`;
  });
  R.save();
});
