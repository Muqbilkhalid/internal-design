// B4 client browser checks (p7 M4 t4): live chat client <-> freelancer with an attachment and unread badges, client dashboard
// with a tile opening the filtered list, notification preferences saved after reload. Seeds through the API.
// Run: npm run e2e:b4:client
import { button, chatUrl, eventually, expect, expectCleanText, go, messages, newClient4, newFreelancer4, personPage, png, projectUrl, req, seedProject4, sendApi, signInPage, startWork, t, test } from './b4-support';

test.describe('B4 client @b4client', () => {
  test.setTimeout(300_000);

  test('chat is live between client and freelancer, with an attachment; unread badge appears and clears', async ({ page, browser, baseURL, lng }) => {
    const c = await newClient4('chat', lng);
    const f = await newFreelancer4('chat', lng);
    const s = await seedProject4(c, 'chat');
    await startWork(f, s.designId);
    await signInPage(page, c);
    const fp = await personPage(browser, lng, f, baseURL ?? '');
    try {
      // The freelancer waits on the project page: a message from the client raises the unread badge there
      await go(fp, lng, projectUrl('freelancer', s.projectId));
      await go(page, lng, chatUrl('client', s.projectId));
      await expect(page.getByText(t(lng, 'chat.empty'))).toBeVisible();
      await page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).fill('QA hello from the client');
      await page.getByTestId('chat-file-input').setInputFiles({ name: 'qa-plan.png', mimeType: 'image/png', buffer: png('qa-plan.png').buffer });
      await expect(page.getByRole('list', { name: t(lng, 'chat.attached') }).getByText('qa-plan.png')).toBeVisible();
      await expect(button(page, lng, 'chat.send')).toBeEnabled({ timeout: 30_000 });
      await button(page, lng, 'chat.send').click();
      await expect(messages(page).filter({ hasText: 'QA hello from the client' }).getByText('qa-plan.png')).toBeVisible();

      await eventually(fp, async () => { await expect(fp.getByTestId('chat-unread')).toBeVisible({ timeout: 15_000 }); });
      await fp.getByRole('link', { name: new RegExp(t(lng, 'chat.open')) }).first().click();
      // Second browser sees the message and the attachment without a reload; the badge clears once read
      await expect(fp).toHaveURL(new RegExp(`/freelancer/projects/${s.projectId}/chat`));
      await expect(messages(fp).filter({ hasText: 'QA hello from the client' }).getByText('qa-plan.png')).toBeVisible();

      // Freelancer answers in the open chat; the client sees it live (no reload)
      await fp.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true }).fill('QA answer from the freelancer');
      await button(fp, lng, 'chat.send').click();
      await expect(messages(fp).filter({ hasText: 'QA answer from the freelancer' })).toBeVisible({ timeout: 15_000 });
      await expect(messages(page).filter({ hasText: 'QA answer from the freelancer' })).toBeVisible({ timeout: 15_000 });

      // Client leaves the chat and a new message arrives from the freelancer: badge on the client's project page, then cleared
      await go(page, lng, projectUrl('client', s.projectId));
      await expect(page.getByTestId('chat-unread')).toHaveCount(0);
      await sendApi(f.token!, s.projectId, 'QA second answer');
      await eventually(page, async () => { await expect(page.getByTestId('chat-unread')).toBeVisible({ timeout: 15_000 }); });
      await page.getByRole('link', { name: new RegExp(t(lng, 'chat.open')) }).first().click();
      await expect(messages(page).filter({ hasText: 'QA second answer' })).toBeVisible();
      // Back through the breadcrumb, which shows the project's title (not the 'chat.backToProject' fallback)
      await page.getByRole('main').getByRole('link', { name: /QA P7M4 chat/ }).first().click();
      await expect(page).toHaveURL(new RegExp(`/client/projects/${s.projectId}$`));
      await expect(page.getByTestId('chat-unread')).toHaveCount(0);
      await expectCleanText(page);
    } finally {
      await fp.context().close();
    }
  });

  test('client dashboard loads and a tile opens the filtered project list', async ({ page, lng }) => {
    const c = await newClient4('dash', lng);
    const s = await seedProject4(c, 'dash');
    await signInPage(page, c);
    await go(page, lng, '/client');
    await expect(page.getByTestId('tile').first()).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.client.activeProjects'))).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.client.byStatus'))).toBeVisible();
    await expectCleanText(page);
    // Services in progress: the tile links to the project list with a filter in the URL
    await page.getByTestId('tile').filter({ hasText: t(lng, 'dash.client.activeProjects') }).click();
    await expect(page).toHaveURL(/\/client\/projects\?.*status=/);
    await expect(page.getByText(s.title).first()).toBeVisible();
    // The unread-chat filter lives in the URL too
    await go(page, lng, '/client/projects?unread=true');
    await expect(page.getByLabel(t(lng, 'filters.unread'))).toBeChecked();
    await expectCleanText(page);
  });

  test('notification preferences are saved and kept after a reload', async ({ page, lng }) => {
    const c = await newClient4('pref', lng);
    await signInPage(page, c);
    await go(page, lng, '/client/notifications/preferences');
    const sw = page.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.CHAT_MESSAGES')) });
    await expect(sw).toBeVisible();
    // The workflow switch is locked on
    await expect(page.getByRole('switch', { name: new RegExp(t(lng, 'notifications.cat.WORKFLOW')) })).toBeDisabled();
    const before = await sw.isChecked();
    await sw.click();
    await expect(page.getByText(t(lng, 'notifications.prefsSaved'))).toBeVisible();
    const saved = await req('GET', '/api/v1/me/notification-preferences', c.token);
    expect(saved.status).toBe(200);
    await page.reload();
    if (before) await expect(sw).not.toBeChecked(); else await expect(sw).toBeChecked();
    // Back again: saved once more
    await sw.click();
    await expect(page.getByText(t(lng, 'notifications.prefsSaved'))).toBeVisible();
    await page.reload();
    if (before) await expect(sw).toBeChecked(); else await expect(sw).not.toBeChecked();
    await expectCleanText(page);
  });
});
