// B4 freelancer browser checks (p7 M4 t4): bell + list + mark read + link, reassigned freelancer reads the chat only,
// dashboard without any rating, Past tab and a list filter in the URL. Seeds through the API.
// Run: npm run e2e:b4:freelancer
import { acceptApi, adminAction, assignTo, bodyText, button, chatUrl, deliverApi, eventually, expect, expectCleanText, go, messages, newClient4, newFreelancer4, seedProject4, sendApi, serviceOf, signInPage, startWork, t, test } from './b4-support';

test.describe('B4 freelancer @b4freelancer', () => {
  test.setTimeout(300_000);

  test('bell shows the unread count, the list marks one read, an item opens its page', async ({ page, lng }) => {
    const c = await newClient4('bell', lng);
    const f = await newFreelancer4('bell', lng);
    const s = await seedProject4(c, 'bell');
    await signInPage(page, f);
    await go(page, lng, '/freelancer');
    await expect(page.getByTestId('bell-badge')).toHaveCount(0);
    // An admin assignment creates a notification (offer); the bell picks it up (hub or the 60 s poll, so one reload is allowed)
    await assignTo(s.designId, f.id);
    await eventually(page, async () => { await expect(page.getByTestId('bell-badge')).toBeVisible({ timeout: 15_000 }); });
    await page.getByRole('link', { name: new RegExp(t(lng, 'notifications.bell')) }).first().click();
    await expect(page).toHaveURL(/\/freelancer\/notifications$/);
    const items = page.locator('li[data-unread]');
    await expect(items.first()).toBeVisible();
    const unreadBefore = await page.locator('li[data-unread="true"]').count();
    expect(unreadBefore).toBeGreaterThan(0);
    // Mark one as read: it loses its dot and button; the unread filter shows one less
    await page.getByRole('button', { name: t(lng, 'notifications.markRead'), exact: true }).first().click();
    await expect(page.locator('li[data-unread="true"]')).toHaveCount(unreadBefore - 1);
    await button(page, lng, 'notifications.unreadOnly').click();
    await expect(page.locator('li[data-unread="false"]')).toHaveCount(0);
    // A chat message makes a chat notification; clicking an item opens the matching page and marks it read
    await sendApi(c.token, s.projectId, 'QA bell chat message');
    await button(page, lng, 'notifications.all').click();
    await page.reload();
    // An offered freelancer has no chat access, so the chat notice may not exist: open the first item
    await page.locator('li[data-unread]').first().getByRole('button').first().click();
    await expect(page).toHaveURL(/\/freelancer\/(offers|work|projects)\//);
    await expectCleanText(page);
    // Mark all read: nothing unread is left and the badge is gone
    await go(page, lng, '/freelancer/notifications');
    const all = page.getByRole('button', { name: t(lng, 'notifications.markAll'), exact: true });
    if (await all.isEnabled()) await all.click();
    await expect(page.locator('li[data-unread="true"]')).toHaveCount(0);
    await expect(page.getByTestId('bell-badge')).toHaveCount(0);
  });

  test('a reassigned freelancer reads the chat but cannot write', async ({ page, lng }) => {
    const c = await newClient4('rea', lng);
    const f = await newFreelancer4('rea-a', lng);
    const g = await newFreelancer4('rea-b', lng);
    const s = await seedProject4(c, 'rea');
    await startWork(f, s.designId);
    await sendApi(f.token!, s.projectId, 'QA message before the reassignment');
    // Writing works while assigned
    await signInPage(page, f);
    await go(page, lng, chatUrl('freelancer', s.projectId));
    await expect(page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true })).toBeVisible();
    // Admin reassigns the service to another freelancer
    const r = await adminAction(s.designId, 'reassign', { freelancerId: g.id, reason: 'QA reassign: the first designer is unavailable' });
    expect(r.status).toBeLessThan(300);
    await page.reload();
    await expect(page.getByText(t(lng, 'chat.readOnly'))).toBeVisible();
    await expect(messages(page).filter({ hasText: 'QA message before the reassignment' })).toBeVisible();
    await expect(page.getByRole('textbox', { name: t(lng, 'chat.messageLabel'), exact: true })).toHaveCount(0);
    await expect(button(page, lng, 'chat.send')).toHaveCount(0);
    expect((await serviceOf(g.token!, s.designId)).status).toBe('PENDING_ACCEPTANCE');
    await expectCleanText(page);
  });

  test('freelancer dashboard has no rating; Past tab and a list filter are kept in the URL', async ({ page, lng }) => {
    const c = await newClient4('dash', lng);
    const f = await newFreelancer4('dash', lng);
    const s = await seedProject4(c, 'dash');
    await startWork(f, s.designId);
    await signInPage(page, f);
    await go(page, lng, '/freelancer');
    await expect(page.getByTestId('tile').first()).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.freelancer.active'))).toBeVisible();
    const text = await bodyText(page);
    expect(text, 'a rating or stars shown to the freelancer').not.toContain(t(lng, 'dash.admin.rating'));
    expect(text).not.toMatch(/★|☆/);
    await expectCleanText(page);
    // Active work tile opens the filtered My work list
    await page.getByTestId('tile').filter({ hasText: t(lng, 'dash.freelancer.active') }).click();
    await expect(page).toHaveURL(/\/freelancer\/work/);
    await expect(page.getByText(s.title).first()).toBeVisible();

    // Finish the work: it moves to the Past tab (Completed + Past)
    await deliverApi(f, s.designId, 'QA board');
    await acceptApi(c, s.designId);
    await go(page, lng, '/freelancer/work');
    await page.getByRole('tab', { name: t(lng, 'freelancer.work.tabs.past'), exact: true }).click();
    await expect(page).toHaveURL(/tab=past/);
    await expect(page.getByText(s.title).first()).toBeVisible();
    // Type filter: Design keeps it, Implementation hides it; the choice is in the URL and survives a reload
    await page.getByLabel(t(lng, 'filters.type')).selectOption('IMPLEMENTATION');
    await expect(page).toHaveURL(/type=IMPLEMENTATION/);
    await expect(page.getByText(s.title)).toHaveCount(0);
    await page.reload();
    await expect(page.getByLabel(t(lng, 'filters.type'))).toHaveValue('IMPLEMENTATION');
    await page.getByLabel(t(lng, 'filters.type')).selectOption('DESIGN');
    await expect(page).toHaveURL(/type=DESIGN/);
    await expect(page.getByText(s.title).first()).toBeVisible();
    // Projects list: Current / Past tabs
    await go(page, lng, '/freelancer/projects');
    await page.getByRole('tab', { name: t(lng, 'freelancer.projects.tabs.past'), exact: true }).click();
    await expect(page).toHaveURL(/tab=past/);
    await expect(page.getByRole('tab', { name: t(lng, 'freelancer.projects.tabs.past'), exact: true })).toHaveAttribute('aria-selected', 'true');
    await expectCleanText(page);
  });
});
