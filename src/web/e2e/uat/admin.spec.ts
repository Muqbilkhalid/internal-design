// UAT dry run t8: docs/testing/uat/13-admin.md (UAT-AW-xx) on staging, AR + EN. Data prefix qa-p8m6-.
import { expect, test, tr, uatSignIn, password, snap, saveSnaps, type Snap } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject, qaEmail, act } from './uat-data';
import { t } from '../b2-support';
import { outbox, call, signInApi, qaPassword, e164, qaMobile } from '../support';

const ADMIN = 'uat-admin@dsr.local';
const dlg = (p: import('@playwright/test').Page) => p.getByRole('dialog');
const alertText = async (p: import('@playwright/test').Page) => (await p.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 160);

test.describe.configure({ mode: 'serial' });
test('UAT admin 13-admin.md', async ({ page, lng, browser, baseURL }) => {
  test.setTimeout(540_000);
  const R = new Recorder(page, 'admin', lng);
  const snaps: Snap[] = [];
  const ar = lng === 'ar';
  const CODE = `D-${700 + Math.floor(Math.random() * 299)}`;

  // ---- 2. Sign-in and access
  await R.check('AW-03', async () => {
    await page.goto('/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(ADMIN);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill('Wrong-password-1');
    await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click();
    await expect(page.getByText(tr(lng, 'auth.invalidCredentials'))).toBeVisible();
  });
  await R.check('AW-01/02', async () => {
    const since = Date.now();
    await page.goto('/auth/sign-in');
    await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(ADMIN);
    await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(password(ADMIN));
    await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click();
    await expect(page).toHaveURL(/\/auth\/mfa/);
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill('000000');
    await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
    await expect(page).toHaveURL(/\/auth\/mfa/);
    const wrongMsg = await alertText(page);
    const mail = await outbox(ADMIN, 'admin-mfa', since);
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(mail.data.code);
    await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
    await expect(page).toHaveURL(/\/admin/);
    return `wrong-code message: "${wrongMsg}"`;
  });
  await R.check('AW-04', async () => {
    // Own context without the test's language init script, so a reload shows what the app itself keeps.
    const ctx = await browser.newContext({ baseURL: baseURL!, locale: 'en-US' });
    const p = await ctx.newPage();
    try {
      const { signInCookie } = await import('../support');
      await signInCookie(p, ADMIN, password(ADMIN));
      await p.goto('/admin'); await p.waitForTimeout(1500);
      await p.getByRole('button', { name: 'العربية', exact: true }).first().click();
      await expect(p.locator('html'), 'after the switch').toHaveAttribute('dir', 'rtl');
      await p.waitForTimeout(1500);
      await p.reload(); await p.waitForTimeout(2000);
      const after = await p.locator('html').getAttribute('dir');
      await p.getByRole('button', { name: 'English', exact: true }).first().click().catch(() => undefined);
      await p.waitForTimeout(1500);
      expect(after, 'Arabic kept after reload').toBe('rtl');
    } finally { await ctx.close(); }
  });
  await R.check('AW-05', async () => {
    const ctx = await browser.newContext({ baseURL: baseURL!, locale: ar ? 'ar-SA' : 'en-US' });
    const p = await ctx.newPage();
    const r = await p.request.post('/api/v1/auth/login/email', { data: { email: 'uat-client-en@dsr.local', password: password('uat-client-en@dsr.local'), clientType: 'web' } });
    expect(r.status()).toBe(200);
    await p.goto('/admin');
    await p.waitForTimeout(1500);
    const url = p.url(); const body = (await p.locator('body').innerText()).slice(0, 120).replace(/\s+/g, ' ');
    await ctx.close();
    expect(url).not.toMatch(/\/admin\/?$/);
    return `client at /admin -> ${url.replace(/^https?:\/\/[^/]+/, '')} (${body})`;
  });

  // ---- 3. Users
  const flEmail = qaEmail('newfl');
  const fillFreelancer = async (email: string, pickCities: boolean, pickServices: boolean) => {
    await page.goto('/admin/freelancers/new');
    const tb = page.getByRole('textbox');
    await tb.nth(0).fill('qa-p8m6 New FL'); await tb.nth(1).fill(email); await tb.nth(2).fill(`05${String(Math.floor(Math.random() * 1e8)).padStart(8, '0')}`);
    const cb = page.getByRole('checkbox');
    await cb.nth(0).check();
    if (pickServices) { await cb.nth(2).check(); await cb.nth(3).check(); }
    const n = await cb.count();
    if (pickCities) { await cb.nth(n - 25).check(); await cb.nth(n - 24).check(); }
  };
  await R.check('AW-20', async () => {
    const since = Date.now();
    await fillFreelancer(flEmail, true, true);
    await page.locator('main button[type=submit]').click();
    await page.waitForTimeout(1500);
    await outbox(flEmail, 'invitation', since);
    await page.goto('/admin/freelancers');
    await page.getByRole('searchbox').or(page.getByRole('textbox').first()).first().fill(flEmail);
    await page.keyboard.press('Enter');
    await page.waitForTimeout(1000);
    const row = page.locator('main').locator('tr, li, article').filter({ hasText: 'qa-p8m6 New FL' }).first();
    await expect(row).toBeVisible();
    const txt = (await row.innerText()).replace(/\s+/g, ' ');
    expect(txt, 'list shows Invited').toContain(tr(lng, 'admin.status.INVITED'));
    return `row text: ${txt.slice(0, 120)}`;
  });
  await R.check('AW-21', async () => {
    await fillFreelancer(qaEmail('nocity'), false, false);
    await page.locator('main button[type=submit]').click();
    await page.waitForTimeout(1200);
    await expect(page).toHaveURL(/\/freelancers\/new/);
    return `message: ${(await page.locator('[role=alert], .text-danger, [class*=error]').allInnerTexts()).join(' / ').slice(0, 200)}`;
  });
  await R.check('AW-22', async () => {
    await fillFreelancer('uat-client-en@dsr.local', true, true);
    await page.locator('main button[type=submit]').click();
    await page.waitForTimeout(1500);
    const m1 = await alertText(page);
    await expect(page).toHaveURL(/\/freelancers\/new/);
    await fillFreelancer(flEmail, true, true);
    await page.locator('main button[type=submit]').click();
    await page.waitForTimeout(1500);
    const m2 = await alertText(page);
    await expect(page).toHaveURL(/\/freelancers\/new/);
    return `client email: "${m1}"; duplicate: "${m2}"`;
  });
  let fl = { id: '', email: '' };
  await R.check('AW-23', async () => {
    const f = await qaFreelancer('fl23', lng);
    fl = { id: f.id, email: f.email };
    await page.goto('/admin/freelancers');
    await page.getByRole('textbox').first().fill(f.email); await page.keyboard.press('Enter');
    const row = page.locator('tr, li, article').filter({ hasText: f.name }).first();
    await expect(row).toBeVisible();
    return `row: ${(await row.innerText()).replace(/\s+/g, ' ').slice(0, 100)}`;
  });
  await R.check('AW-24', async () => {
    await page.goto(`/admin/freelancers/${fl.id}`);
    const cb = page.getByRole('checkbox'); await expect(cb.first()).toBeVisible();
    const n = await cb.count(); await cb.nth(n - 3).click();
    await page.locator('main button[type=submit]').click();
    await page.waitForTimeout(1200);
    return `after save: ${await alertText(page)}`;
  });
  await R.check('AW-25', async () => {
    await page.goto('/admin/freelancers');
    await page.getByRole('textbox').first().fill(fl.email); await page.keyboard.press('Enter');
    const row = page.locator('tr, li, article').filter({ hasText: 'qa-p8m6 freelancer fl23' }).first();
    await row.getByRole('button').first().click();
    const d = dlg(page); await expect(d).toBeVisible();
    await d.getByRole('textbox').fill('qa-p8m6 dry run deactivate');
    await d.getByRole('button').last().click();
    await page.waitForTimeout(1200);
    const bad = await call('POST', '/api/v1/auth/login/email', { email: fl.email, password: 'x', clientType: 'mobile' });
    const row2 = page.locator('tr, li, article').filter({ hasText: 'qa-p8m6 freelancer fl23' }).first();
    const t2 = (await row2.innerText()).replace(/\s+/g, ' ');
    await row2.getByRole('button').first().click();
    if (await dlg(page).isVisible().catch(() => false)) await dlg(page).getByRole('button').last().click();
    await page.waitForTimeout(1000);
    return `after deactivate: ${t2.slice(0, 90)}; bad-login api ${bad.status}`;
  });
  await R.check('AW-26', async () => {
    await page.goto('/admin/admins');
    const own = page.locator('tr, li, article').filter({ hasText: ADMIN }).first();
    await expect(own).toBeVisible();
    const buttons = await own.getByRole('button').allInnerTexts();
    return `buttons on own row: [${buttons.join(', ')}] (none = hidden; script says "Refused")`;
  });
  await R.check('AW-27', async () => {
    await page.goto('/admin/clients');
    const box = page.getByRole('textbox').first();
    const out: string[] = [];
    for (const q of ['UAT Client', 'uat-client-en', 'UAT-CLIENT-EN@DSR', 'u']) {
      await box.fill(q); await page.keyboard.press('Enter'); await page.waitForTimeout(900);
      out.push(`${q}:${await page.locator('tbody tr, li').count()}`);
    }
    return out.join(' ');
  });
  await R.check('AW-28', async () => {
    const c = await qaClient('cl28', lng);
    await page.goto('/admin/clients');
    await page.getByRole('textbox').first().fill(c.email); await page.keyboard.press('Enter');
    const row = page.locator('tr, li, article').filter({ hasText: c.name }).first();
    await expect(row).toBeVisible();
    await row.getByRole('button').first().click();
    if (await dlg(page).isVisible().catch(() => false)) { await dlg(page).getByRole('textbox').fill('qa-p8m6 dry run deactivate').catch(() => undefined); await dlg(page).getByRole('button').last().click(); }
    await page.waitForTimeout(1200);
    const r = await call('POST', '/api/v1/auth/login/email', { email: c.email, password: c.password, clientType: 'mobile' });
    return `inactive client login api: ${r.status}`;
  });
  await R.check('AW-29', async () => {
    const since = Date.now(); const e = qaEmail('admin2');
    await page.goto('/admin/admins');
    await page.locator('button').filter({ hasText: tr(lng, 'admin.admins.invite') }).first().click().catch(async () => { await page.getByRole('button').nth(3).click(); });
    const d = dlg(page); const form = (await d.count()) ? d : page;
    const tb = form.getByRole('textbox'); await tb.nth(0).fill('qa-p8m6 Admin2'); await tb.nth(1).fill(e);
    await form.locator('button[type=submit]').last().click();
    await outbox(e, 'invitation', since);
  });

  // ---- 4. Catalog and lookups
  await R.check('AW-30', async () => {
    await page.goto('/admin/catalog'); await page.waitForTimeout(800);
    const txt = await page.locator('main').innerText();
    for (const c of ['D-01', 'D-08', 'I-01', 'I-08']) expect(txt).toContain(c);
    const qa = (txt.match(/QA P3M7/g) ?? []).length;
    return `real codes present; ${qa} QA entries shown (inactive)`;
  });
  const addCatalog = async (code: string) => {
    await page.goto('/admin/catalog');
    await page.getByRole('button').filter({ hasText: tr(lng, 'admin.catalog.add') }).first().click();
    const d = dlg(page); await expect(d).toBeVisible();
    const tb = d.getByRole('textbox');
    await tb.nth(0).fill(code); await tb.nth(1).fill('خدمة اختبار qa-p8m6'); await tb.nth(2).fill('qa-p8m6 test service');
    await d.locator('button[type=submit]').click();
    await page.waitForTimeout(1200);
    return { open: await d.isVisible().catch(() => false), msg: (await d.innerText().catch(() => '')).replace(/\s+/g, ' ').slice(-200) };
  };
  await R.check('AW-31', async () => {
    const a = await addCatalog(CODE); const b = await addCatalog('X-01'); const bMsg = b.msg;
    if (b.open) await page.keyboard.press('Escape');
    const c = await addCatalog(CODE);
    return `D-09 dialog open after: ${a.open}; X-01 open: ${b.open} [${bMsg.slice(-110)}]; repeat open: ${c.open} [${c.msg.slice(-110)}]`;
  });
  await R.check('AW-32', async () => {
    await page.keyboard.press('Escape');
    await page.goto('/admin/catalog');
    const row = page.locator('tr').filter({ hasText: CODE }).first();
    await row.getByRole('button').first().click();
    const d = dlg(page); await expect(d).toBeVisible();
    const codeField = d.getByRole('textbox').nth(0);
    const dis = await codeField.isDisabled() || (await codeField.getAttribute('readonly')) !== null;
    await d.getByRole('textbox').nth(2).fill('qa-p8m6 test service edited');
    await d.locator('button[type=submit]').click(); await page.waitForTimeout(1000);
    expect(dis, 'code is read-only').toBeTruthy();
  });
  await R.check('AW-33', async () => {
    await page.goto('/admin/catalog');
    const row = page.locator('tr').filter({ hasText: CODE }).first();
    const labels = await row.getByRole('button').allInnerTexts();
    await row.getByRole('button').nth(1).click();
    if (await dlg(page).isVisible().catch(() => false)) await dlg(page).getByRole('button').last().click();
    await page.waitForTimeout(1000);
    const t = (await page.locator('tr').filter({ hasText: CODE }).first().innerText()).replace(/\s+/g, ' ');
    return `row buttons were [${labels.join(', ')}]; after: ${t.slice(0, 90)}`;
  });
  await R.check('AW-34', async () => {
    await page.goto('/admin/lookups');
    await page.getByRole('button').filter({ hasText: tr(lng, 'admin.lookups.add') }).first().click();
    const d = dlg(page); await expect(d).toBeVisible();
    const tb = d.getByRole('textbox');
    await tb.nth(0).fill(`QA_P8M6_${CODE.slice(2)}`); await tb.nth(1).fill('مدينة qa-p8m6'); await tb.nth(2).fill('qa-p8m6 City');
    await d.locator('button[type=submit]').click(); await page.waitForTimeout(1200);
    return `dialog open after save: ${await d.isVisible().catch(() => false)}`;
  });
  await R.check('AW-35', async () => {
    await page.goto('/admin/lookups');
    await page.getByRole('button').filter({ hasText: tr(lng, 'admin.lookups.add') }).first().click();
    const d = dlg(page); const tb = d.getByRole('textbox');
    await tb.nth(0).fill('QA_P8M6_EMPTY'); await tb.nth(1).fill(''); await tb.nth(2).fill('qa-p8m6 empty');
    await d.locator('button[type=submit]').click(); await page.waitForTimeout(800);
    await expect(d).toBeVisible();
    return (await d.innerText()).replace(/\s+/g, ' ').slice(-120);
  });
  await page.keyboard.press('Escape').catch(() => undefined);

  // ---- 5. Queue, search, assign (data: qa client + 2 projects)
  const cl = await qaClient('cl36', lng);
  const p1 = await qaProject(cl, 'AD-1', true);
  const p2 = await qaProject(cl, 'AD-2');
  const des = await qaFreelancer('des', lng);
  const des2 = await qaFreelancer('des2', lng);
  await R.check('AW-36/37/38', async () => {
    await page.goto('/admin/queue');
    await page.getByRole('textbox').first().fill(p1.reference); await page.keyboard.press('Enter'); await page.waitForTimeout(1200);
    const txt = await page.locator('main').innerText();
    expect(txt).toContain(p1.reference);
    await page.goto('/admin/queue?status=zzz'); await page.waitForTimeout(1200);
    const bad = (await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 160);
    return `search by reference finds it. status=zzz shows: "${bad}"`;
  });
  await R.check('AW-39', async () => {
    const out: string[] = [];
    for (const q of [p1.reference, 'qa-p8m6 AD-1', cl.email.slice(0, 14), 'qa-p8m6 client', 'x']) {
      await page.goto(`/admin/search?q=${encodeURIComponent(q)}`); await page.waitForTimeout(1200);
      out.push(`${q.slice(0, 16)} -> ${(await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(-70)}`);
    }
    return out.join(' || ');
  });
  await R.check('AW-40/41', async () => {
    await page.goto(`/admin/services/${p1.designId}`); await page.waitForTimeout(800);
    const cand = await page.locator('main').innerText();
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.assign'), exact: true }).click().catch(() => undefined);
    const d = dlg(page); await expect(d).toBeVisible();
    const title = await d.locator('h2,h1,h3').first().innerText();
    const sel = d.locator('select');
    if (await sel.count()) await sel.selectOption({ label: des.name }); else await d.getByRole('radio').first().check().catch(() => undefined);
    const optionTxt = (await d.innerText()).replace(/\s+/g, ' ').slice(0, 160);
    await d.locator('button[type=submit], button').last().click(); await page.waitForTimeout(1500);
    return `candidates listed: ${cand.includes(des.name)}; dialog: ${title}; ${optionTxt.slice(0, 100)}`;
  });
  await R.check('AW-42', async () => {
    const r = await act(des.token, p1.designId, 'accept');
    expect(r.status).toBeLessThan(300);
    await page.goto(`/admin/services/${p1.designId}`);
    await page.waitForTimeout(800);
    return `status text: ${(await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 220)}`;
  });
  await R.check('AW-43', async () => {
    await page.goto(`/admin/services/${p2.designId}`); await page.waitForTimeout(800);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.assign'), exact: true }).click();
    const d = dlg(page); await expect(d).toBeVisible();
    const sel = d.locator('select');
    if (await sel.count()) await sel.selectOption({ label: des2.name });
    await d.locator('button').last().click(); await page.waitForTimeout(1500);
    const dec = await act(des2.token, p2.designId, 'decline', { reason: 'qa-p8m6 declined in the dry run' });
    await page.reload(); await page.waitForTimeout(1000);
    const hist = await page.locator('main').innerText();
    expect(dec.status).toBeLessThan(300);
    return `history shows reason: ${hist.includes('qa-p8m6 declined')}`;
  });
  R.skip('AW-44', 'two simultaneous tabs: covered by version check in the API tests (B2 results); not repeated');
  R.skip('AW-45', 'no offer older than 48 h can be created now; dashboard tile "Offers waiting over 48 h" exists (0)');

  // ---- 6. Hold, resume, reassign, cancel, unlink, extra revisions
  await R.check('AW-46/47', async () => {
    await page.goto(`/admin/services/${p1.designId}`); await page.waitForTimeout(800);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.hold'), exact: true }).click();
    const d = dlg(page); await expect(d).toBeVisible();
    await d.getByRole('textbox').fill('12345');
    await d.getByRole('button').last().click(); await page.waitForTimeout(700);
    await expect(d).toBeVisible();
    const short = (await d.innerText()).replace(/\s+/g, ' ').slice(-90);
    await d.getByRole('textbox').fill('qa-p8m6 on hold for the dry run');
    await d.getByRole('button').last().click(); await page.waitForTimeout(1500);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.resume'), exact: true }).click();
    await dlg(page).getByRole('button').last().click(); await page.waitForTimeout(1500);
    return `short reason message: "${short}"`;
  });
  await R.check('AW-48', async () => {
    await page.goto(`/admin/services/${p1.designId}`); await page.waitForTimeout(800);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.reassign'), exact: true }).click();
    const d = dlg(page); await expect(d).toBeVisible();
    const sel = d.locator('select'); if (await sel.count()) await sel.selectOption({ label: des2.name });
    await d.getByRole('textbox').fill('qa-p8m6 reassign in the dry run');
    await d.getByRole('button').last().click(); await page.waitForTimeout(1500);
    const dst = await act(des2.token, p1.designId, 'accept');
    return `new freelancer sees offer (accept api ${dst.status})`;
  });
  await R.check('AW-49/50', async () => {
    await page.goto(`/admin/services/${p1.designId}`); await page.waitForTimeout(800);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.cancel'), exact: true }).click();
    const d = dlg(page); await expect(d).toBeVisible();
    const dtxt = (await d.innerText()).replace(/\s+/g, ' ');
    await d.getByRole('textbox').last().fill('qa-p8m6 cancel in the dry run');
    const radios = await d.getByRole('radio').count();
    await d.getByRole('button').last().click(); await page.waitForTimeout(1500);
    return `cancel dialog has ${radios} radios (linked action choice); ${dtxt.slice(0, 120)}`;
  });
  await R.check('AW-51', async () => {
    await page.goto(`/admin/services/${p2.designId}`); await page.waitForTimeout(800);
    const has = await page.getByRole('button').filter({ hasText: /extra revisions|مراجعات إضافية|جولات/ }).count();
    return `grant button present on a service without 3 used rounds: ${has} (needs a service in REVISION limit; API covered in B3 tests)`;
  });
  R.skip('AW-52', 'no accept-on-behalf action exists on the screen (checked: service page shows only the actions listed)');
  await R.check('AW-53/54', async () => {
    await page.goto('/admin/ratings'); await page.waitForTimeout(1200);
    const t = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
    const hide = await page.getByRole('button').filter({ hasText: /Hide comment|إخفاء/ }).count();
    return `ratings list loads; "hide comment" buttons: ${hide}; starts: ${t.slice(0, 120)}`;
  });
  await R.check('AW-55', async () => {
    const f = await call('GET', '/api/v1/admin/ratings', undefined, des.token);
    const c = await call('GET', '/api/v1/admin/ratings', undefined, cl.token);
    expect(f.status).toBe(403); expect(c.status).toBe(403);
    return 'freelancer 403, client 403';
  });

  // ---- 7. Audit log, history, chat, dashboard
  await R.check('AW-60', async () => {
    await page.goto('/admin/audit-log'); await page.waitForTimeout(1000);
    const t = await page.locator('main').innerText();
    return `rows with FREELANCER_/CATALOG_: ${(t.match(/FREELANCER_|CATALOG_|LOOKUP_/g) ?? []).length}; filter fields: ${(await page.getByRole('textbox').count())} text boxes (Actor is a user id)`;
  });
  await R.check('AW-61', async () => {
    await page.goto(`/admin/services/${p1.designId}`); await page.waitForTimeout(1000);
    const t = await page.locator('main').innerText();
    return `history section present: ${/Service history|سجل الخدمة|history/i.test(t)}`;
  });
  await R.check('AW-62/63', async () => {
    await page.goto(`/admin/projects/${p1.projectId}/chat`); await page.waitForTimeout(1500);
    await page.getByRole('textbox').last().fill('qa-p8m6 admin note'); await page.keyboard.press('Enter'); await page.waitForTimeout(1200);
    const t = await page.locator('main').innerText();
    expect(t).toContain('qa-p8m6 admin note');
    return `posted; role label near message: ${/Admin|مشرف|مسؤول|المشرف/.test(t)}`;
  });
  await R.check('AW-64', async () => {
    await page.goto('/admin'); await page.waitForTimeout(1200);
    const tiles = await page.locator('a').filter({ hasText: /\d/ }).count();
    const before = page.url();
    await page.locator('a').filter({ hasText: /\d/ }).nth(2).click().catch(() => undefined);
    await page.waitForTimeout(800);
    return `${tiles} tile links; click -> ${page.url().replace(/^https?:\/\/[^/]+/, '')} (from ${before.replace(/^https?:\/\/[^/]+/, '')})`;
  });
  await R.check('AW-65', async () => {
    const res: string[] = [];
    for (const u of ['/admin', '/admin/queue', '/admin/catalog', '/admin/audit-log']) {
      await page.goto(u); await snap(page, lng, 'admin-pass', u.replace(/\W+/g, '_'), snaps);
    }
    const bad = snaps.filter((s) => s.rawKey || (ar && s.arabicDigits) || s.dir !== (ar ? 'rtl' : 'ltr'));
    expect(bad.map((b) => b.name + ' raw:' + b.rawKey + ' digits:' + b.arabicDigits + ' dir:' + b.dir)).toEqual([]);
    return res.join('');
  });
  await R.check('AW-66', async () => {
    await page.goto('/admin'); await page.waitForTimeout(1500); await page.keyboard.press('Tab');
    const focus = await page.evaluate(() => document.activeElement?.textContent?.trim() ?? '');
    return `first Tab focuses: "${focus.slice(0, 40)}"`;
  });
  await R.check('AW-67', async () => {
    await page.goto(`/admin/services/${p2.designId}`); await page.waitForTimeout(800);
    await page.getByRole('button', { name: t(lng, 'adminSvc.action.assign'), exact: true }).focus();
    await page.keyboard.press('Enter');
    const d = dlg(page); await expect(d).toBeVisible();
    for (let i = 0; i < 12; i++) await page.keyboard.press('Tab');
    const inside = await page.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
    await page.keyboard.press('Escape'); await expect(d).toBeHidden();
    const back = await page.evaluate(() => document.activeElement?.textContent?.trim() ?? '');
    expect(inside, 'focus stays inside the dialog').toBeTruthy();
    return `focus after Esc: "${back.slice(0, 30)}"`;
  });
  R.skip('AW-68', 'optional: 200% zoom not run in the dry run (see 10d)');
  R.skip('AW-69', 'not run (manual): NVDA');
  R.skip('AW-70', 'not run (manual): NVDA');
  R.save(); saveSnaps('admin-pass', lng, snaps);
  await uatSignIn; // keep import used
  void signInApi; void qaPassword; void e164; void qaMobile;
});
