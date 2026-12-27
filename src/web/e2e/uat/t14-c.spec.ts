// UAT t14: 10c client web delivery, hand-over, rating, chat, notifications, dashboard (UAT-CW-60..96).
// Run: node scripts/uat-run.mjs e2e/uat/t14-c --project <ar|en>. Output uat-out/results-t14-c<n>-<lng>.json. Data prefix qa-p8m6-.
import type { Page } from '@playwright/test';
import { expect, test } from './uat-support';
import { Recorder, qaClient, qaFreelancer, qaProject } from './uat-data';
import { act, acceptApi, adminToken, askApi, bodyText, deliverApi, dialog, finishDesign, go, handoverUrl, personPage, png, req, reviseApi, seedPairs, serviceOf, serviceUrl, signInPage, startWork, button, t } from '../b4-support';
import { chatUrl, messages, projectUrl, sendApi } from '../b4-support';
import type { Client, Freelancer } from '../b4-support';

const flat = async (p: Page): Promise<string> => (await bodyText(p)).replace(/\s+/g, ' ');

test.describe('t14 client C', () => {
  test.setTimeout(500_000);

  test('C1 questions, delivery, revisions, accept, rating (CW-60..73)', async ({ page, lng, browser, baseURL, context }) => {
    const R = new Recorder(page, 't14-c1', lng);
    const c = (await qaClient('c1', lng)) as unknown as Client, f = (await qaFreelancer('c1', lng)) as unknown as Freelancer;
    const p = await qaProject(c as never, 'c1');
    const id = p.designId, url = serviceUrl(p.projectId, id);
    await startWork(f, id);
    await askApi(f, id, 'qa-p8m6 question: which colour?');
    await signInPage(page, c);
    await go(page, lng, url);
    await R.check('CW-60 question card, Awaiting client, bell', async () => {
      await expect(page.getByText(t(lng, 'clientDelivery.next.reply'))).toBeVisible();
      const txt = await flat(page);
      expect(txt).toContain(t(lng, 'status.service.AWAITING_CLIENT'));
      const bell = await page.getByRole('button', { name: new RegExp(t(lng, 'notifications.bell').split(',')[0]) }).first().getAttribute('aria-label').catch(() => null);
      return `bell label: ${bell}`;
    });
    await R.check('CW-61 reply: empty refused, then sent', async () => {
      await button(page, lng, 'clientDelivery.reply.action').click();
      const d = dialog(page);
      await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
      await expect(d.getByRole('alert').first()).toBeVisible();
      await d.getByLabel(t(lng, 'clientDelivery.reply.label')).fill('qa-p8m6 answer: the light one');
      await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('IN_PROGRESS');
    });
    await R.check('CW-62 reply offline then online: one answer', async () => {
      await askApi(f, id, 'qa-p8m6 second question?');
      await page.reload();
      await button(page, lng, 'clientDelivery.reply.action').click();
      const d = dialog(page);
      await d.getByLabel(t(lng, 'clientDelivery.reply.label')).fill('qa-p8m6 offline answer');
      await context.setOffline(true);
      await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
      await page.waitForTimeout(2000);
      const msg = (await page.getByRole('alert').allInnerTexts()).join(' / ').slice(0, 120);
      const kept = await d.getByLabel(t(lng, 'clientDelivery.reply.label')).inputValue();
      await context.setOffline(false);
      await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('IN_PROGRESS');
      await page.reload();
      await page.waitForTimeout(2500);
      const count = (await flat(page)).split('qa-p8m6 offline answer').length - 1;
      expect(kept).toBe('qa-p8m6 offline answer');
      expect(count).toBe(1);
      return `offline message: "${msg}"; text kept; saved once`;
    });
    await R.check('CW-63/64 delivery 1, link opens in a new tab', async () => {
      await deliverApi(f, id, 'qa-p8m6 board');
      await page.reload();
      await expect(page.getByText(t(lng, 'clientDelivery.next.review'))).toBeVisible();
      await expect(page.getByText(t(lng, 'clientDelivery.review.title', { n: 1 }))).toBeVisible();
      const open = page.getByRole('button', { name: t(lng, 'freelancer.brief.openLink') }).or(page.getByRole('link', { name: t(lng, 'freelancer.brief.openLink') })).first();
      await expect(open).toBeVisible();
      const [popup] = await Promise.all([page.context().waitForEvent('page', { timeout: 8000 }).catch(() => null), open.click()]);
      const where = popup ? popup.url() : 'no new tab';
      await popup?.close();
      expect(page.url()).toContain('/client/projects/');
      return 'Open link opens: ' + where + '; the platform page stays open; file deliverable not seeded (link only)';
    });
    await R.check('CW-65/66 revision: short refused, valid sent, 2 left', async () => {
      await button(page, lng, 'clientDelivery.revision.action').click();
      const r = dialog(page);
      await r.getByLabel(t(lng, 'clientDelivery.revision.label')).fill('12345');
      await r.getByRole('button', { name: t(lng, 'clientDelivery.revision.send'), exact: true }).click();
      await expect(r.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
      await r.getByLabel(t(lng, 'clientDelivery.revision.label')).fill('qa-p8m6 please change the colours');
      await r.getByRole('button', { name: t(lng, 'clientDelivery.revision.send'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('REVISION');
      await deliverApi(f, id, 'qa-p8m6 board v2');
      await page.reload();
      await expect(page.getByText(t(lng, 'clientDelivery.review.left', { n: 2 })).first()).toBeVisible();
    });
    await R.check('CW-67 round 2 listed first', async () => {
      await reviseApi(c, id, 'qa-p8m6 revision two please');
      await deliverApi(f, id, 'qa-p8m6 board v3');
      await page.reload();
      await page.waitForTimeout(2000);
      const txt = await flat(page);
      const i3 = txt.indexOf('qa-p8m6 board v3'), i1 = txt.indexOf('qa-p8m6 board v2');
      return `newest (v3) at ${i3}, older (v2) at ${i1}: ${i3 >= 0 && i1 >= 0 && i3 < i1 ? 'newest first' : 'CHECK ORDER'}`;
    });
    await R.check('CW-68 after 3 revisions: no Request changes, Accept only', async () => {
      await reviseApi(c, id, 'qa-p8m6 revision three please');
      await deliverApi(f, id, 'qa-p8m6 board v4');
      await page.reload();
      await page.waitForTimeout(2000);
      expect(await button(page, lng, 'clientDelivery.revision.action').count()).toBe(0);
      await expect(button(page, lng, 'clientDelivery.accept.action')).toBeVisible();
      return 'limit text on the page: ' + (await flat(page)).match(/(used all[^.]*\.|none left)/)?.[0];
    });
    await R.check('CW-69 admin grants 1 extra revision', async () => {
      const g = await req('POST', `/api/v1/admin/services/${id}/revisions`, await adminToken(), { count: 1, reason: 'qa-p8m6 extra revision granted' }, true);
      expect(g.status).toBeLessThan(300);
      await page.reload();
      await expect(button(page, lng, 'clientDelivery.revision.action')).toBeVisible();
      await expect(page.getByText(t(lng, 'clientDelivery.review.left', { n: 1 })).first()).toBeVisible();
    });
    await R.check('CW-70 accept the design', async () => {
      await button(page, lng, 'clientDelivery.accept.action').click();
      await dialog(page).getByRole('button', { name: t(lng, 'clientDelivery.accept.confirm'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('COMPLETED');
    });
    await R.check('CW-71/72 rate once (1-5 + comment), no stars shown back', async () => {
      await page.reload();
      await button(page, lng, 'clientDelivery.rate.action').click();
      const d = dialog(page);
      await expect(d.getByRole('button', { name: t(lng, 'clientDelivery.rate.submit'), exact: true })).toBeDisabled();
      await d.getByRole('radio', { name: t(lng, 'clientDelivery.rate.starLabel', { n: 4 }) }).click();
      await d.getByLabel(t(lng, 'clientDelivery.rate.comment')).fill('qa-p8m6 comment: neat and on time');
      await d.getByRole('button', { name: t(lng, 'clientDelivery.rate.submit'), exact: true }).click();
      await expect(d.getByText(t(lng, 'clientDelivery.rate.final'))).toBeVisible();
      await d.getByRole('button', { name: t(lng, 'clientDelivery.rate.confirm'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await page.reload();
      await expect(page.getByText(t(lng, 'clientDelivery.rate.rated'))).toBeVisible();
      expect(await button(page, lng, 'clientDelivery.rate.action').count()).toBe(0);
      const again = await req('POST', `/api/v1/services/${id}/rating`, c.token, { stars: 5, comment: null }, true);
      expect(again.status).toBe(409);
      return 'second rating 409; "rated" note shown';
    });
    await R.check('CW-73 freelancer sees no rating', async () => {
      const fp = await personPage(browser, lng, f, baseURL!);
      await go(fp, lng, `/freelancer/work/${id}`);
      const txt = await flat(fp);
      const adm = await req('GET', '/api/v1/admin/ratings', f.token!);
      await fp.context().close();
      expect(txt).not.toMatch(/★|⭐|qa-p8m6 comment: neat/);
      expect(adm.status).toBe(403);
      return 'no stars/comment on the freelancer page; admin ratings API 403';
    });
    R.save();
  });

  test('C2 hand-over, implementation, history (CW-74..82)', async ({ page, lng }) => {
    const R = new Recorder(page, 't14-c2', lng);
    const c = (await qaClient('c2', lng)) as unknown as Client, f = (await qaFreelancer('c2', lng, true)) as unknown as Freelancer;
    const one = await seedPairs(c, 'c2a', 1, lng);
    await finishDesign(c, f, one.pairs[0].designId);
    const impl = one.pairs[0].implId;
    await signInPage(page, c);
    await R.check('CW-75 name hidden while the offer is pending', async () => {
      await go(page, lng, serviceUrl(one.projectId, impl));
      const txt = await flat(page);
      expect(txt).not.toContain(f.name);
      return 'freelancer name not on the page';
    });
    await R.check('CW-74 accepted by the freelancer: Pending client approval, banner', async () => {
      expect((await act(f.token!, impl, 'accept')).status).toBeLessThan(300);
      await go(page, lng, `/client/projects/${one.projectId}`);
      await expect(page.getByText(t(lng, 'clientDelivery.handover.banner', { n: 1 }))).toBeVisible();
      const st = (await serviceOf(c.token, impl)).status;
      expect(st).toBe('PENDING_CLIENT_APPROVAL');
    });
    await R.check('CW-76 decline: short refused, valid accepted', async () => {
      await go(page, lng, handoverUrl(one.projectId));
      const grp = page.getByRole('radiogroup', { name: t(lng, 'clientDelivery.handover.decision', { name: one.pairs[0].implName }) });
      await grp.getByLabel(t(lng, 'clientDelivery.handover.decline')).check();
      await page.getByLabel(t(lng, 'clientDelivery.handover.reason')).fill('12345');
      const disabled = await button(page, lng, 'clientDelivery.handover.submit', { n: 1 }).isDisabled();
      await page.getByLabel(t(lng, 'clientDelivery.handover.reason')).fill('qa-p8m6 I prefer another implementer');
      await button(page, lng, 'clientDelivery.handover.submit', { n: 1 }).click();
      await expect(page.getByText(t(lng, 'clientDelivery.handover.resultDeclined'))).toBeVisible();
      const st = (await serviceOf(c.token, impl)).status;
      expect(['PENDING_CLIENT_APPROVAL', 'IN_PROGRESS']).not.toContain(st);
      return `short reason: submit disabled ${disabled}; service now ${st}`;
    });
    const three = await seedPairs(c, 'c2b', 3, lng);
    for (const pr of three.pairs) { await finishDesign(c, f, pr.designId); expect((await act(f.token!, pr.implId, 'accept')).status).toBeLessThan(300); }
    await R.check('CW-77/78/79 approve two + decline one in one go, each alone', async () => {
      await go(page, lng, handoverUrl(three.projectId));
      const g = (i: number) => page.getByRole('radiogroup', { name: t(lng, 'clientDelivery.handover.decision', { name: three.pairs[i].implName }) });
      await g(0).getByLabel(t(lng, 'clientDelivery.handover.approve')).check();
      await g(1).getByLabel(t(lng, 'clientDelivery.handover.approve')).check();
      await g(2).getByLabel(t(lng, 'clientDelivery.handover.decline')).check();
      await page.getByLabel(t(lng, 'clientDelivery.handover.reason')).fill('qa-p8m6 decline the third one');
      await button(page, lng, 'clientDelivery.handover.submit', { n: 3 }).click();
      await expect(page.getByText(t(lng, 'clientDelivery.handover.resultApproved'))).toHaveCount(2);
      await expect(page.getByText(t(lng, 'clientDelivery.handover.resultDeclined'))).toHaveCount(1);
      expect((await serviceOf(c.token, three.pairs[0].implId)).status).toBe('IN_PROGRESS');
      return 'approved 2 (In progress), declined 1; only the decline needed a reason; "approve all when one is already approved elsewhere" not run';
    });
    await R.check('CW-80/81 site hand-over accepted, project Completed', async () => {
      const impl0 = three.pairs[0].implId;
      await deliverApi(f, impl0, 'qa-p8m6 site hand-over');
      await go(page, lng, serviceUrl(three.projectId, impl0));
      await expect(page.getByText(t(lng, 'clientDelivery.review.titleImpl', { n: 1 }))).toBeVisible();
      await button(page, lng, 'clientDelivery.accept.actionImpl').click();
      await dialog(page).getByRole('button', { name: t(lng, 'clientDelivery.accept.confirmImpl'), exact: true }).click();
      await expect(dialog(page)).toBeHidden();
      await expect.poll(async () => (await serviceOf(c.token, impl0)).status).toBe('COMPLETED');
      return 'implementation Completed; whole-project Completed not run (the project still has open services)';
    });
    await R.check('CW-82 project history: dates, no other freelancer names', async () => {
      await go(page, lng, `/client/projects/${three.projectId}`);
      const txt = await flat(page);
      return `history heading present: ${txt.includes(t(lng, 'detail.projectTimeline'))}; the declined freelancer's name shown to the client: ${txt.includes(f.name)} (accepted hand-overs: expected yes after acceptance); other-freelancer names need two freelancers on one project: not run`;
    });
    R.save();
  });

  test('C3 chat, notifications, dashboard, search (CW-83..96)', async ({ page, lng, browser, baseURL }) => {
    const R = new Recorder(page, 't14-c3', lng);
    const c = (await qaClient('c3', lng)) as unknown as Client, f = (await qaFreelancer('c3', lng)) as unknown as Freelancer;
    const p = await qaProject(c as never, 'c3');
    await startWork(f, p.designId);
    await signInPage(page, c);
    const box = page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true });
    await R.check('CW-83 send a message, newest at the bottom', async () => {
      await go(page, lng, chatUrl('client', p.projectId));
      await box.fill('qa-p8m6 hello');
      await button(page, lng, 'chat.send').click();
      await expect(messages(page).filter({ hasText: 'qa-p8m6 hello' })).toBeVisible();
    });
    await R.check('CW-84 empty and 4001 characters refused', async () => {
      await box.fill('');
      const emptyDisabled = await button(page, lng, 'chat.send').isDisabled();
      if (!emptyDisabled) { await button(page, lng, 'chat.send').click(); await page.waitForTimeout(500); }
      const emptyMsg = (await flat(page)).includes(t(lng, 'chat.compose.empty'));
      await box.fill('x'.repeat(4001));
      const longVal = (await box.inputValue()).length;
      if (!(await button(page, lng, 'chat.send').isDisabled())) { await button(page, lng, 'chat.send').click(); await page.waitForTimeout(500); }
      const longMsg = (await flat(page)).includes(t(lng, 'chat.compose.tooLong', { max: 4000 }));
      await box.fill('');
      expect(emptyDisabled || emptyMsg).toBeTruthy();
      expect(longVal <= 4000 || longMsg).toBeTruthy();
      return `empty: disabled ${emptyDisabled}, message ${emptyMsg}; 4001 chars: box keeps ${longVal}, message ${longMsg}`;
    });
    await R.check('CW-85 2 files sent, 12 refused', async () => {
      const fi = page.getByTestId('chat-file-input');
      await fi.setInputFiles([png('qa-a.png'), png('qa-b.png')]);
      await expect(page.getByRole('list', { name: t(lng, 'chat.attached') }).getByText('qa-b.png')).toBeVisible();
      await expect(button(page, lng, 'chat.send')).toBeEnabled({ timeout: 30_000 });
      await button(page, lng, 'chat.send').click();
      await expect(messages(page).filter({ hasText: 'qa-b.png' })).toBeVisible();
      await fi.setInputFiles(Array.from({ length: 12 }, (_, i) => png(`qa-m${i}.png`)));
      await page.waitForTimeout(2500);
      const txt = await flat(page);
      return `12 files: "at most 10" text ${txt.includes(t(lng, 'chat.tooMany', { max: 10 })) || txt.includes(t(lng, 'chat.compose.tooMany'))}`;
    });
    await R.check('CW-86 freelancer message arrives live, once', async () => {
      await go(page, lng, chatUrl('client', p.projectId));
      await sendApi(f.token!, p.projectId, 'qa-p8m6 live from the freelancer');
      await expect(messages(page).filter({ hasText: 'qa-p8m6 live from the freelancer' })).toHaveCount(1, { timeout: 20_000 });
    });
    await R.check('CW-87 unread badge on the project page, cleared by opening the chat', async () => {
      await go(page, lng, projectUrl('client', p.projectId));
      await sendApi(f.token!, p.projectId, 'qa-p8m6 unread one');
      await sendApi(f.token!, p.projectId, 'qa-p8m6 unread two');
      await expect(page.getByTestId('chat-unread')).toBeVisible({ timeout: 20_000 });
      await page.getByRole('link', { name: new RegExp(t(lng, 'chat.open')) }).first().click();
      await expect(messages(page).filter({ hasText: 'qa-p8m6 unread two' })).toBeVisible();
      await go(page, lng, projectUrl('client', p.projectId));
      await expect(page.getByTestId('chat-unread')).toHaveCount(0);
    });
    R.skip('CW-88 hidden message', 'covered by admin AW-62/63 in t13 (client sees the placeholder, no reason)');
    await R.check('CW-89 chat direction and digits', async () => {
      await go(page, lng, chatUrl('client', p.projectId));
      const dir = await page.locator('html').getAttribute('dir');
      const txt = await flat(page);
      expect(dir).toBe(lng === 'ar' ? 'rtl' : 'ltr');
      expect(/[٠-٩]/.test(txt)).toBeFalsy();
      return `dir ${dir}, digits 0-9`;
    });
    await R.check('CW-91/92 bell count, list newest first, open one, Mark all read', async () => {
      await go(page, lng, '/client/notifications');
      await page.waitForTimeout(1500);
      const before = await page.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell').split(',')[0]) }).first().getAttribute('aria-label').catch(() => null);
      await button(page, lng, 'notifications.markAll').click();
      await page.waitForTimeout(1500);
      const after = await page.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell').split(',')[0]) }).first().getAttribute('aria-label').catch(() => null);
      const unreadList = await page.getByRole('button', { name: t(lng, 'notifications.unreadOnly'), exact: true }).first().click().then(async () => { await page.waitForTimeout(1500); return flat(page); }).catch(() => '');
      return `bell before: ${before}; after Mark all: ${after}; Unread filter shows empty text: ${unreadList.includes(t(lng, 'notifications.emptyUnread'))}`;
    });
    await R.check('CW-93 chat e-mail switch kept, workflow locked', async () => {
      await go(page, lng, '/client/notifications/preferences');
      const sw = page.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.CHAT_MESSAGES')) });
      const was = await sw.isChecked();
      await sw.click();
      await expect(page.getByText(t(lng, 'notifications.prefsSaved'))).toBeVisible();
      await page.reload();
      expect(await sw.isChecked()).toBe(!was);
      await expect(page.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.WORKFLOW')) })).toBeDisabled();
    });
    await R.check('CW-94 dashboard tiles open a filtered list', async () => {
      await go(page, lng, '/client');
      await expect(page.getByTestId('tile').first()).toBeVisible();
      const n = await page.getByTestId('tile').count();
      await page.getByTestId('tile').filter({ hasText: t(lng, 'dash.client.activeProjects') }).click();
      await expect(page).toHaveURL(/\/client\/projects\?.*status=/);
      return `${n} tiles; tile opened ${page.url().replace(/^https?:\/\/[^/]+/, '')}`;
    });
    await R.check('CW-95 project search: no result, one character, match', async () => {
      await go(page, lng, '/client/projects');
      const s = page.getByPlaceholder(t(lng, 'list.search'));
      await s.fill('zzzzqq');
      await s.press('Enter');
      await page.waitForTimeout(2500);
      const none = await flat(page);
      await s.fill('q');
      await page.waitForTimeout(1200);
      const one = await flat(page);
      const results = async (): Promise<string> => (await flat(page)).match(/(\d+)\s+(results?|نتيجة|نتائج)/)?.[0] ?? '?';
      const oneRes = await results();
      await s.fill(p.reference);
      await s.press('Enter');
      await page.waitForTimeout(2500);
      const byRef = [await results(), (await flat(page)).includes(p.reference)];
      await s.fill(p.title.slice(0, 14));
      await s.press('Enter');
      await page.waitForTimeout(2500);
      const byTitle = [await results(), (await flat(page)).includes(p.reference)];
      await s.fill('');
      await s.press('Enter');
      return `no-result: "${none.slice(-60)}"; 1 char "${oneRes}" (project shown ${one.includes(p.reference)}); by reference ${JSON.stringify(byRef)}; by title start ${JSON.stringify(byTitle)}`;
    });
    await R.check('CW-96 client on /admin is sent away', async () => {
      await page.goto('/admin');
      await page.waitForTimeout(1200);
      expect(page.url()).not.toMatch(/\/admin/);
    });
    await R.check('CW-90 chat of a completed project stays open', async () => {
      const done = await qaProject(c as never, 'c3done');
      await startWork(f, done.designId);
      await deliverApi(f, done.designId, 'qa-p8m6 final');
      await acceptApi(c, done.designId);
      await go(page, lng, chatUrl('client', done.projectId));
      await expect(box).toBeVisible();
      await box.fill('qa-p8m6 after completion');
      await button(page, lng, 'chat.send').click();
      await expect(messages(page).filter({ hasText: 'qa-p8m6 after completion' })).toBeVisible();
    });
    void browser; void baseURL;
    R.save();
  });
});
