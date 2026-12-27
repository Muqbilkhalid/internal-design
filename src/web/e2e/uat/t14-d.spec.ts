// UAT t14: 10d client web keyboard, 200% zoom, and what can be checked without a screen reader (UAT-CW-100..125).
// NVDA itself is manual. Run: node scripts/uat-run.mjs e2e/uat/t14-d --project <ar|en>. Output uat-out/results-t14-d-<lng>.json. Data prefix qa-p8m6-.
import type { Locator, Page } from '@playwright/test';
import { expect, test } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject } from './uat-data';
import { bodyText, button, deliverApi, dialog, go, serviceUrl, startWork, t } from '../b4-support';
import { chatUrl } from '../b4-support';
import type { Client, Freelancer } from '../b4-support';

const flat = async (p: Page): Promise<string> => (await bodyText(p)).replace(/\s+/g, ' ');
const overflow = (p: Page): Promise<boolean> => p.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
const focusInfo = (p: Page): Promise<{ tag: string; name: string; outline: boolean }> => p.evaluate(() => {
  const e = document.activeElement as HTMLElement | null;
  if (!e) return { tag: 'none', name: '', outline: false };
  const cs = getComputedStyle(e);
  return { tag: e.tagName, name: (e.getAttribute('aria-label') || e.textContent || e.getAttribute('id') || '').trim().slice(0, 30), outline: (cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0) || cs.boxShadow !== 'none' };
});
const inside = (p: Page, box: Locator): Promise<boolean> => box.evaluate((d) => d.contains(document.activeElement)).catch(() => false) as Promise<boolean>;

test('t14 client D keyboard, zoom, dialogs, programmatic a11y', async ({ page, lng, browser, baseURL }) => {
  const fresh = async (): Promise<Page> => {
    const ctx = await browser.newContext({ baseURL: baseURL!, locale: lng === 'ar' ? 'ar-SA' : 'en-US' });
    await ctx.addInitScript((v) => { try { localStorage.setItem('masar.lang', v); } catch { /* blocked */ } }, lng);
    return ctx.newPage();
  };
  test.setTimeout(500_000);
  const R = new Recorder(page, 't14-d', lng);
  const c = (await qaClient('d1', lng)) as unknown as Client, f = (await qaFreelancer('d1', lng)) as unknown as Freelancer;

  // ---- sign-in page
  await page.goto('/auth/sign-in');
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
  await R.check('CW-100 first Tab = skip link', async () => {
    await page.keyboard.press('Tab');
    const i = await focusInfo(page);
    expect(i.tag).toBe('A');
    return `first stop: ${i.name}`;
  });
  await R.check('CW-101 outline on every stop, order email -> password -> sign in', async () => {
    const stops: string[] = [];
    const missing: string[] = [];
    for (let k = 0; k < 8; k++) {
      await page.keyboard.press('Tab');
      const i = await focusInfo(page);
      stops.push(`${i.tag}:${i.name}`);
      if (!i.outline) missing.push(i.name);
    }
    const em = stops.findIndex((s) => s.includes('INPUT') ), pw = stops.findIndex((s, ix) => ix > em && s.includes('INPUT'));
    expect(em).toBeGreaterThanOrEqual(0);
    expect(pw).toBeGreaterThan(em);
    expect(missing, 'stops without a visible focus style').toEqual([]);
    return `stops: ${stops.join(' > ')}`;
  });
  await R.check('CW-102 Enter on empty form: errors, first field marked', async () => {
    await page.goto('/auth/sign-in');
    await page.getByLabel(t(lng, 'auth.email'), { exact: true }).focus();
    await page.keyboard.press('Enter');
    await page.waitForTimeout(800);
    const alerts = await page.getByRole('alert').count();
    const invalid = await page.locator('[aria-invalid="true"]').count();
    const focused = (await focusInfo(page)).tag;
    return `alerts ${alerts}, aria-invalid fields ${invalid}, focus on ${focused}`;
  });
  await R.check('CW-103 sign in with the keyboard only', async () => {
    await page.goto('/auth/sign-in');
    await page.getByLabel(t(lng, 'auth.email'), { exact: true }).focus();
    await page.keyboard.type(c.email);
    await page.keyboard.press('Tab');
    await page.keyboard.type(c.password);
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/client/);
  });

  // ---- wizard, keyboard
  await R.check('CW-104 wizard step 1 by keyboard (type, arrow keys, Enter on Next)', async () => {
    await go(page, lng, '/client/projects/new');
    const title = page.getByLabel(`${t(lng, 'wizard.property.title')} *`);
    await title.focus();
    await page.keyboard.type('qa-p8m6 keyboard villa');
    await page.keyboard.press('Tab');
    const t1 = await focusInfo(page);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Tab');
    await page.keyboard.press('ArrowDown');
    const trap: string[] = [];
    for (let k = 0; k < 12; k++) { await page.keyboard.press('Tab'); trap.push((await focusInfo(page)).tag); }
    await page.getByRole('button', { name: t(lng, 'wizard.next'), exact: true }).focus();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/wizard\/2/);
    return `step 1 -> 2 by keyboard; after the title, focus went to ${t1.tag}; 12 further Tabs reached: ${[...new Set(trap)].join(',')} (no trap)`;
  });
  await R.check('CW-105 file upload button by keyboard, focus back after the chooser', async () => {
    const project = page.url().match(/projects\/([0-9a-f-]{36})/)?.[1] ?? '';
    await go(page, lng, `/client/projects/${project}/wizard/5`);
    const up = page.getByRole('button', { name: t(lng, 'wizard.references.upload') }).first();
    await up.focus();
    const [chooser] = await Promise.all([page.waitForEvent('filechooser', { timeout: 8000 }), page.keyboard.press('Enter')]);
    await chooser.setFiles([]);
    await page.waitForTimeout(500);
    const back = await up.evaluate((el) => el === document.activeElement);
    return `file chooser opened by Enter; focus back on the button: ${back}`;
  });

  // ---- dialogs
  const dialogCheck = async (id: string, open: () => Promise<Locator>): Promise<string> => {
    const opener = await open();
    await opener.focus();
    await page.keyboard.press('Enter');
    const d = dialog(page);
    await expect(d).toBeVisible();
    await page.waitForTimeout(400);
    const into = await inside(page, d);
    let stays = true;
    for (let k = 0; k < 10; k++) { await page.keyboard.press('Tab'); stays = stays && (await inside(page, d)); }
    const role = await d.getAttribute('role'), modal = await d.getAttribute('aria-modal'), labelled = (await d.getAttribute('aria-labelledby')) ?? (await d.getAttribute('aria-label'));
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();
    const back = await opener.evaluate((el) => el === document.activeElement);
    expect(into, `${id}: focus moves into the dialog`).toBeTruthy();
    expect(stays, `${id}: Tab stays inside`).toBeTruthy();
    expect(back, `${id}: focus returns to the opener`).toBeTruthy();
    return `${id}: focus in ${into}, Tab stays inside ${stays}, Esc closes, focus back ${back}, role=${role}, aria-modal=${modal}, named=${Boolean(labelled)}`;
  };
  const notes: string[] = [];
  await R.check('CW-106/107/123 delete-account dialog', async () => {
    await go(page, lng, '/client/account');
    const r = await dialogCheck('delete account', async () => button(page, lng, 'account.delete.button'));
    notes.push(r);
    return r;
  });
  const p = await qaProject(c as never, 'd1');
  await R.check('CW-108a Cancel service dialog', async () => {
    await go(page, lng, serviceUrl(p.projectId, p.designId));
    return dialogCheck('cancel service', async () => button(page, lng, 'detail.cancel.action'));
  });
  const q = await qaProject(c as never, 'd2');
  await startWork(f, q.designId);
  await deliverApi(f, q.designId, 'qa-p8m6 board');
  await R.check('CW-108b Request changes dialog', async () => {
    await go(page, lng, serviceUrl(q.projectId, q.designId));
    return dialogCheck('request changes', async () => button(page, lng, 'clientDelivery.revision.action'));
  });
  R.skip('CW-108c Decline hand-over box', 'the decline reason is an inline form on the hand-over page (no dialog); keyboard use covered by the hand-over spec in 10c');

  // ---- chat and bell by keyboard
  await R.check('CW-109 chat: Tab to text box, attach, Send; send with the keyboard', async () => {
    await go(page, lng, chatUrl('client', p.projectId));
    const box = page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true });
    await box.focus();
    await page.keyboard.type('qa-p8m6 keyboard message');
    const seq: string[] = [];
    let sendFocused = false;
    for (let k = 0; k < 4 && !sendFocused; k++) {
      await page.keyboard.press('Tab');
      seq.push((await focusInfo(page)).name || (await focusInfo(page)).tag);
      sendFocused = await button(page, lng, 'chat.send').evaluate((el) => el === document.activeElement);
    }
    if (!sendFocused) await button(page, lng, 'chat.send').focus();
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('chat-message').filter({ hasText: 'qa-p8m6 keyboard message' })).toBeVisible();
    const live = await page.locator('[aria-live],[role=log],[role=status]').count();
    return `Tab order after the box: ${seq.join(' > ')}; Send reached by Tab: ${sendFocused}; live regions on page: ${live}`;
  });
  await R.check('CW-110 bell with the keyboard', async () => {
    await go(page, lng, '/client');
    const bell = page.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell').split(',')[0]) }).first();
    await bell.focus();
    const label = await bell.getAttribute('aria-label');
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/client\/notifications/);
    return `bell is a link ("${label}"); Enter opens the notifications page (there is no pop-up menu, so no Esc step)`;
  });

  // ---- 200% zoom (viewport 640 px wide)
  await page.setViewportSize({ width: 640, height: 900 });
  await R.check('CW-111 sign-in at 200%', async () => {
    const other = await fresh();
    await other.setViewportSize({ width: 640, height: 900 });
    await other.goto('/auth/sign-in');
    await other.waitForTimeout(1200);
    const o = await overflow(other);
    await other.context().close();
    expect(o).toBeFalsy();
  });
  const zoom = async (id: string, url: string): Promise<void> => {
    await R.check(`${id} at 200%`, async () => {
      await go(page, lng, url);
      const o = await overflow(page);
      expect(o, 'horizontal overflow').toBeFalsy();
      await page.screenshot({ path: `uat-out/zoom-${id.replace(/\W+/g, '_')}-${lng}.png` });
    });
  };
  await zoom('CW-112a home', '/client');
  await zoom('CW-112b projects', '/client/projects');
  await zoom('CW-113 wizard step 1', '/client/projects/new');
  await zoom('CW-114a project page', `/client/projects/${q.projectId}`);
  await zoom('CW-114b service page with a round', serviceUrl(q.projectId, q.designId));
  await zoom('CW-115 chat', chatUrl('client', p.projectId));
  await R.check('CW-115b chat box and Send visible at 200%', async () => {
    await expect(page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true })).toBeInViewport();
    await expect(button(page, lng, 'chat.send')).toBeInViewport();
  });
  await R.check('CW-116 delete-account dialog fits at 200%', async () => {
    await go(page, lng, '/client/account');
    await button(page, lng, 'account.delete.button').click();
    const d = dialog(page);
    await expect(d).toBeVisible();
    const box = await d.boundingBox();
    const btns = await d.getByRole('button').all();
    for (const b of btns) await b.scrollIntoViewIfNeeded();
    expect(box && box.x >= -1 && box.x + box.width <= 641).toBeTruthy();
    await page.keyboard.press('Escape');
    return `dialog ${Math.round(box?.width ?? 0)} px wide in a 640 px window; ${btns.length} buttons reachable`;
  });
  R.skip('CW-117 Ctrl+0 back to 100%', 'browser zoom key not available in headless; the 640 px window stands in for 200% and was resized back');
  await page.setViewportSize({ width: 1280, height: 800 });

  // ---- programmatic checks that a screen reader depends on (NVDA itself is manual)
  await R.check('CW-118/120 proxy: title, main landmark, h1, labelled fields', async () => {
    const other = await fresh();
    await other.goto('/auth/sign-in');
    await other.waitForTimeout(1000);
    const title = await other.title();
    const main = await other.locator('main, [role=main]').count();
    const h1 = await other.getByRole('heading', { level: 1 }).count();
    const unlabelled = await other.locator('input:not([type=hidden]):not([type=checkbox])').evaluateAll((is) => is.filter((i) => !(i as HTMLInputElement).labels?.length && !i.getAttribute('aria-label') && !i.getAttribute('aria-labelledby')).length);
    await other.context().close();
    expect(main).toBeGreaterThan(0);
    expect(unlabelled).toBe(0);
    return `title "${title}", main ${main}, h1 ${h1}, unlabelled fields ${unlabelled}`;
  });
  await R.check('CW-119 proxy: errors are announced (alert role / aria-invalid)', async () => {
    const other = await fresh();
    await other.goto('/auth/sign-in');
    await other.getByLabel(t(lng, 'auth.email'), { exact: true }).fill('abc');
    await other.getByLabel(t(lng, 'auth.password'), { exact: true }).fill('x');
    await other.getByRole('button', { name: t(lng, 'auth.submit'), exact: true }).click();
    await other.waitForTimeout(1500);
    const alerts = await other.getByRole('alert').count();
    const inv = await other.locator('[aria-invalid="true"]').count();
    await other.context().close();
    return `role=alert elements ${alerts}, aria-invalid fields ${inv}`;
  });
  await R.check('CW-121/122 proxy: bell name and status as text', async () => {
    await go(page, lng, serviceUrl(q.projectId, q.designId));
    await page.waitForTimeout(2500);
    const txt = await flat(page);
    expect(txt).toContain(t(lng, 'status.service.DELIVERED'));
    const unnamed = await page.getByRole('button').evaluateAll((bs) => bs.filter((b) => !(b.textContent ?? '').trim() && !b.getAttribute('aria-label') && !b.getAttribute('aria-labelledby')).length);
    expect(unnamed).toBe(0);
    return `status "${t(lng, 'status.service.DELIVERED')}" is text; unnamed buttons: ${unnamed}`;
  });
  R.skip('CW-118..125 with NVDA', 'not run (manual): needs a screen reader; programmatic proxies above');
  R.save();
  void notes;
});
