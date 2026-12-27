// B5 M4 t1: WCAG 2.1 AA audit (axe + keyboard), AR and EN, staging. Data prefix qa-p8m4-.
// Run: npm run e2e:staging -- b5-a11y --grep @a11y-<public|client|freelancer|admin|kb> --project <ar|en>
// Results are written to a11y-out/a11y-<group>-<lng>.json (kept out of git: add a11y-out/ to .gitignore, Tech Lead); docs/testing/b5-a11y.md summarises them.
import AxeBuilder from '@axe-core/playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import type { Browser, Page } from '@playwright/test';
import { adminCookieSignIn, assignTo, expect, newClient, newFreelancer, seedProject, signInPage, tr, test } from './b2-support';
import type { Lang } from './support';

const TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];
interface Row { page: string; lng: Lang; rule: string; impact: string; selector: string; help: string; count: number }
const out: Record<string, Row[]> = {};
const done: Record<string, string[]> = {};

async function scan(page: Page, lng: Lang, name: string, group: string): Promise<void> {
  await page.waitForLoadState('networkidle').catch(() => undefined);
  await page.waitForTimeout(400);
  const html = page.locator('html');
  const dir = await html.getAttribute('dir'), lang = await html.getAttribute('lang');
  const r = await new AxeBuilder({ page }).withTags(TAGS).analyze();
  const rows = (out[group] ??= []);
  (done[group] ??= []).push(`${name}|${lng}|${dir}|${lang}|${page.url().replace(/^https?:\/\/[^/]+/, '')}`);
  for (const v of r.violations) rows.push({ page: name, lng, rule: v.id, impact: v.impact ?? '', help: v.help, count: v.nodes.length, selector: v.nodes.slice(0, 2).map((n) => n.target.join(' ')).join(' ; ') });
}
function save(group: string, lng: Lang): void {
  mkdirSync('a11y-out', { recursive: true });
  writeFileSync(`a11y-out/a11y-${group}-${lng}.json`, JSON.stringify({ pages: done[group] ?? [], findings: out[group] ?? [] }, null, 1));
}
async function person(browser: Browser, lng: Lang, baseURL: string) {
  const ctx = await browser.newContext({ baseURL, locale: lng === 'ar' ? 'ar-SA' : 'en-US', viewport: { width: 1366, height: 800 } });
  await ctx.addInitScript((v) => { try { localStorage.setItem('masar.lang', v); localStorage.setItem('masar.lang.unsaved', v); } catch { /* storage blocked */ } }, lng);
  return { ctx, page: await ctx.newPage() };
}
async function visit(page: Page, lng: Lang, name: string, url: string, group: string): Promise<void> {
  try { await page.goto(url); await scan(page, lng, name, group); } catch (e) {
    (out[group] ??= []).push({ page: name, lng, rule: 'SCAN-ERROR', impact: 'n/a', selector: '', help: String(e).slice(0, 150), count: 0 });
  }
}

test.describe('B5 a11y', () => {
  test.setTimeout(280_000);

  test('public @a11y-public', async ({ page, lng }) => {
    for (const [n, u] of [['sign-in', '/auth/sign-in'], ['sign-up', '/auth/sign-up'], ['sign-up-email', '/auth/sign-up/email'], ['forgot-password', '/auth/forgot-password'], ['otp', '/auth/otp']])
      await visit(page, lng, n, u, 'public');
    save('public', lng);
  });

  test('client @a11y-client', async ({ browser, lng, baseURL }) => {
    const c = await newClient('p8m4c', lng); const s = await seedProject(c, 'p8m4c');
    const { ctx, page } = await person(browser, lng, baseURL!);
    await signInPage(page, c);
    for (const [n, u] of [['dashboard', '/client'], ['projects', '/client/projects'], ['project-new', '/client/projects/new'], ['project-detail', `/client/projects/${s.projectId}`],
      ['service-detail', `/client/projects/${s.projectId}/services/${s.designId}`], ['chat', `/client/projects/${s.projectId}/chat`], ['notifications', '/client/notifications'],
      ['notification-prefs', '/client/notifications/preferences'], ['account', '/client/account']]) await visit(page, lng, `client ${n}`, u, 'client');
    save('client', lng); await ctx.close();
  });

  test('freelancer @a11y-freelancer', async ({ browser, lng, baseURL }) => {
    const c = await newClient('p8m4f', lng); const f = await newFreelancer('p8m4f', lng); const s = await seedProject(c, 'p8m4f');
    await assignTo(s.designId, f.id);
    const { ctx, page } = await person(browser, lng, baseURL!);
    await signInPage(page, f);
    for (const [n, u] of [['dashboard', '/freelancer'], ['offers', '/freelancer/offers'], ['offer-detail', `/freelancer/offers/${s.designId}`], ['work', '/freelancer/work'],
      ['projects', '/freelancer/projects'], ['notifications', '/freelancer/notifications'], ['account', '/freelancer/account']]) await visit(page, lng, `freelancer ${n}`, u, 'freelancer');
    await visit(page, lng, 'freelancer work-detail', `/freelancer/work/${s.designId}`, 'freelancer');
    await visit(page, lng, 'freelancer project', `/freelancer/projects/${s.projectId}`, 'freelancer');
    await visit(page, lng, 'freelancer chat', `/freelancer/projects/${s.projectId}/chat`, 'freelancer');
    save('freelancer', lng); await ctx.close();
  });

  test('admin @a11y-admin', async ({ page, lng }) => {
    const c = await newClient('p8m4a', lng); const s = await seedProject(c, 'p8m4a');
    await adminCookieSignIn(page);
    for (const [n, u] of [['dashboard', '/admin'], ['queue', '/admin/queue'], ['assignment', `/admin/services/${s.designId}`], ['chat', `/admin/projects/${s.projectId}/chat`],
      ['search', '/admin/search'], ['freelancers', '/admin/freelancers'], ['freelancer-new', '/admin/freelancers/new'], ['clients', '/admin/clients'], ['admins', '/admin/admins'],
      ['catalog', '/admin/catalog'], ['lookups', '/admin/lookups'], ['ratings', '/admin/ratings'], ['audit-log', '/admin/audit-log'], ['notifications', '/admin/notifications'], ['account', '/admin/account']])
      await visit(page, lng, `admin ${n}`, u, 'admin');
    save('admin', lng);
  });

  test('keyboard @a11y-kb', async ({ browser, lng, baseURL }) => {
    const res: { id: string; check: string; ok: boolean; note: string }[] = [];
    const rec = (id: string, check: string, ok: boolean, note = '') => res.push({ id, check, ok, note });
    const { ctx, page } = await person(browser, lng, baseURL!);
    await page.goto('/auth/sign-in'); await page.waitForLoadState('networkidle');
    const info = async () => page.evaluate(() => {
      const e = document.activeElement as HTMLElement; const cs = getComputedStyle(e);
      return { tag: e.tagName, type: (e as HTMLInputElement).type ?? '', text: (e.textContent ?? '').trim().slice(0, 30), href: e.getAttribute('href') ?? '',
        outline: cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0, shadow: cs.boxShadow !== 'none', body: e === document.body };
    });
    await page.keyboard.press('Tab');
    const first = await info();
    rec('KB-01', 'Skip-to-content link is the first Tab stop', first.tag === 'A' && first.href.startsWith('#'), `first stop: ${first.tag} "${first.text}"`);
    const seq: string[] = []; let allVisible = true; const bad: string[] = [];
    for (let i = 0; i < 12; i++) {
      const x = await info(); if (x.body) break;
      seq.push(`${x.tag}${x.type ? ':' + x.type : ''}`);
      if (!x.outline && !x.shadow) { allVisible = false; bad.push(`${x.tag} "${x.text}"`); }
      await page.keyboard.press('Tab');
    }
    rec('KB-02', 'Sign-in: every Tab stop shows a visible focus indicator', allVisible, allVisible ? seq.join(' > ') : `no indicator on: ${bad.join(', ')}`);
    rec('KB-03', 'Sign-in: tab order reaches email, then password, then submit', seq.indexOf('INPUT:password') > 0 && seq.lastIndexOf('BUTTON:submit') > seq.indexOf('INPUT:password'), seq.join(' > '));
    await page.goto('/auth/sign-in');
    await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click(); await page.waitForTimeout(500);
    const err = await page.evaluate(() => {
      const inv = [...document.querySelectorAll('input[aria-invalid="true"]')] as HTMLInputElement[];
      const desc = inv.filter((i) => { const d = i.getAttribute('aria-describedby'); return !!d && !!document.getElementById(d.split(' ')[0])?.textContent?.trim(); });
      return { invalid: inv.length, described: desc.length, live: document.querySelectorAll('[role="alert"],[aria-live]').length };
    });
    rec('KB-04', 'Empty submit: invalid fields have aria-invalid + aria-describedby pointing at the message', err.invalid > 0 && err.described === err.invalid, JSON.stringify(err));
    rec('KB-05', 'Empty submit: error text sits in a live region (role=alert / aria-live)', err.live > 0, JSON.stringify(err));
    const lm = await page.evaluate(() => ({ main: document.querySelectorAll('main').length, h1: document.querySelectorAll('h1').length, title: document.title }));
    rec('KB-06', 'Sign-in has one main landmark, an h1 and a page title', lm.main === 1 && lm.h1 >= 1 && !!lm.title, JSON.stringify(lm));
    const c = await newClient('p8m4k', lng); await signInPage(page, c);
    await page.goto('/client/account'); await page.waitForLoadState('networkidle');
    const label = tr(lng, 'account.delete.button');
    const opener = page.getByRole('button', { name: label, exact: true });
    if (await opener.count()) {
      await opener.first().focus(); await page.keyboard.press('Enter'); await page.waitForTimeout(400);
      const dlg = page.getByRole('dialog');
      const opened = (await dlg.count()) > 0;
      const named = opened && !!((await dlg.first().getAttribute('aria-labelledby')) ?? (await dlg.first().getAttribute('aria-label')));
      rec('KB-07', 'Dialog opens by keyboard, is role=dialog and has an accessible name', opened && named, `dialogs ${await dlg.count()}, named ${named}`);
      if (opened) {
        const inside = async () => dlg.first().evaluate((d) => d.contains(document.activeElement));
        rec('KB-08', 'Focus moves into the dialog on open', await inside());
        let trapped = true;
        for (let i = 0; i < 8; i++) { await page.keyboard.press('Tab'); if (!(await inside())) { trapped = false; break; } }
        rec('KB-09', 'Tab (8 presses) stays inside the dialog (trap)', trapped);
        await page.keyboard.press('Escape'); await page.waitForTimeout(500);
        rec('KB-10', 'Escape closes the dialog', (await dlg.count()) === 0);
        const back = await page.evaluate(() => (document.activeElement?.textContent ?? '').trim());
        rec('KB-11', 'Focus returns to the button that opened the dialog', back === label, `focus on "${back.slice(0, 30)}"`);
      }
    } else rec('KB-07', 'Dialog check (account delete)', false, 'opener button not found');
    await page.goto('/client/account'); await page.waitForLoadState('networkidle');
    const unnamed = await page.evaluate(() => [...document.querySelectorAll('input:not([type=hidden]),select,textarea,button')]
      .filter((e) => !(e.getAttribute('aria-label') || e.getAttribute('aria-labelledby') || (e as HTMLInputElement).labels?.length || (e.textContent ?? '').trim() || e.getAttribute('title'))).length);
    rec('KB-12', 'Account page: every control has an accessible name', unnamed === 0, `${unnamed} unnamed`);
    mkdirSync('a11y-out', { recursive: true });
    writeFileSync(`a11y-out/a11y-kb-${lng}.json`, JSON.stringify(res, null, 1));
    await ctx.close();
    expect(res.length).toBeGreaterThan(8);
  });
});
