// B4 strict live checks (p7 M6 t3): WebSocket upgrade on /hubs/realtime, chat and bell updates with NO reload and NO
// fallback, and an answered question is read-only (P6M2-5). Accounts qa-p7m6-*. Run: npm run e2e:staging -- b4-live.spec.ts
import { askApi, button, chatUrl, dialog, expect, go, messages, newClient4, newFreelancer4, personPage, projectUrl, sendApi, seedProject4, serviceUrl, signInPage, startWork, t, test } from './b4-support';

test.describe('B4 live @b4live', () => {
  test.setTimeout(240_000);

  test('chat and bell are live over a WebSocket without any reload', async ({ page, browser, baseURL, lng }) => {
    const c = await newClient4('live', lng);
    const f = await newFreelancer4('live', lng);
    const s = await seedProject4(c, 'live');
    await startWork(f, s.designId);
    const sockets: string[] = [];
    page.on('websocket', (ws) => sockets.push(ws.url()));
    let reloads = 0;
    page.on('framenavigated', (fr) => { if (fr === page.mainFrame()) reloads++; });
    await signInPage(page, c);
    const fp = await personPage(browser, lng, f, baseURL ?? '');
    const fsock: string[] = [];
    fp.on('websocket', (ws) => fsock.push(ws.url()));
    try {
      await go(page, lng, chatUrl('client', s.projectId));
      await go(fp, lng, chatUrl('freelancer', s.projectId));
      await expect.poll(() => sockets.some((u) => u.includes('/hubs/realtime')), { timeout: 20_000 }).toBe(true);
      await expect.poll(() => fsock.some((u) => u.includes('/hubs/realtime')), { timeout: 20_000 }).toBe(true);
      const navBefore = reloads;
      // client -> freelancer, then freelancer -> client, via the UI, no reload
      await page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).fill('QA live one');
      await button(page, lng, 'chat.send').click();
      await expect(messages(fp).filter({ hasText: 'QA live one' })).toBeVisible({ timeout: 10_000 });
      await fp.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).fill('QA live two');
      await button(fp, lng, 'chat.send').click();
      await expect(messages(page).filter({ hasText: 'QA live two' })).toBeVisible({ timeout: 10_000 });
      // a message sent through the API (other device) also arrives live
      await sendApi(f.token!, s.projectId, 'QA live three');
      await expect(messages(page).filter({ hasText: 'QA live three' })).toBeVisible({ timeout: 10_000 });
      expect(reloads).toBe(navBefore);

      // Bell: client sits on the dashboard; a freelancer message raises the bell badge live (no reload, no wait for the 60 s poll)
      await go(page, lng, '/client');
      const badge = page.getByTestId('bell-badge');
      await expect(badge).toBeVisible();
      await page.waitForTimeout(2000);
      const before = Number(((await badge.textContent()) ?? '0').replace(/\D/g, '') || '0');
      const navBell = reloads;
      await sendApi(f.token!, s.projectId, 'QA live bell');
      await expect.poll(async () => Number(((await badge.textContent()) ?? '0').replace(/\D/g, '') || '0'), { timeout: 20_000 }).toBeGreaterThan(before);
      expect(reloads).toBe(navBell);
    } finally {
      await fp.context().close();
    }
  });

  test('an answered question is read-only (P6M2-5)', async ({ page, lng }) => {
    const c = await newClient4('ans', lng);
    const f = await newFreelancer4('ans', lng);
    const s = await seedProject4(c, 'ans');
    await startWork(f, s.designId);
    await askApi(f, s.designId, 'QA question: which colour do you prefer?');
    await signInPage(page, c);
    await go(page, lng, serviceUrl(s.projectId, s.designId));
    await button(page, lng, 'clientDelivery.reply.action').click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'clientDelivery.reply.label')).fill('QA answer: the light one');
    await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect(page.getByText('QA answer: the light one').first()).toBeVisible();
    for (const reload of [false, true]) {
      if (reload) await page.reload();
      await expect(button(page, lng, 'clientDelivery.reply.action')).toHaveCount(0);
      await expect(page.getByText('QA answer: the light one').first()).toBeVisible();
      await expect(page.locator('textarea')).toHaveCount(0);
    }
    void projectUrl;
  });
});
