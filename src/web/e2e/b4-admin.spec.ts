// B4 admin browser checks (p7 M4 t4): hide a chat message (others see the placeholder), admin dashboard with a tile opening the
// filtered queue, global search by reference and by client name. Seeds through the API.
// Run: npm run e2e:b4:admin   (the admin password is made by scripts/e2e.mjs)
import { adminCookieSignIn, chatUrl, dialog, expect, expectCleanText, go, messages, newClient4, newFreelancer4, personPage, seedProject4, sendApi, startWork, t, test } from './b4-support';

test.describe('B4 admin @b4admin', () => {
  test.setTimeout(300_000);

  test('admin hides a message with a reason; client and freelancer see the placeholder only', async ({ page, browser, baseURL, lng }) => {
    const c = await newClient4('hide', lng);
    const f = await newFreelancer4('hide', lng);
    const s = await seedProject4(c, 'hide');
    await startWork(f, s.designId);
    await sendApi(c.token, s.projectId, 'QA keep this message');
    await sendApi(c.token, s.projectId, 'QA secret text to hide');
    await adminCookieSignIn(page);
    await go(page, lng, chatUrl('admin', s.projectId));
    const target = messages(page).filter({ hasText: 'QA secret text to hide' });
    await expect(target).toBeVisible();
    // Only the unhidden messages have the Hide button; a short reason is refused, a valid one is accepted
    await target.getByRole('button', { name: t(lng, 'chat.hide'), exact: true }).click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'chat.hideReasonLabel')).fill('abc');
    await d.getByRole('button', { name: t(lng, 'chat.hideConfirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'chat.hideReason.tooShort', { min: 5 }))).toBeVisible();
    await d.getByLabel(t(lng, 'chat.hideReasonLabel')).fill('QA reason: shares contact details');
    await d.getByRole('button', { name: t(lng, 'chat.hideConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    // Admin still sees the placeholder, the text and the reason
    await expect(target.getByText(t(lng, 'chat.hiddenPlaceholder'))).toBeVisible();
    await expect(target.getByText(t(lng, 'chat.hiddenReason', { reason: 'QA reason: shares contact details' }))).toBeVisible();
    await expect(messages(page).filter({ hasText: 'QA keep this message' }).getByRole('button', { name: t(lng, 'chat.hide'), exact: true })).toBeVisible();

    // The client and the freelancer (own browsers) see the placeholder, never the text or the reason
    for (const [who, role] of [[c, 'client'], [f, 'freelancer']] as const) {
      const p = await personPage(browser, lng, who, baseURL ?? '');
      try {
        await go(p, lng, chatUrl(role, s.projectId));
        await expect(p.getByText(t(lng, 'chat.hiddenPlaceholder'))).toBeVisible();
        await expect(p.getByText('QA keep this message')).toBeVisible();
        const body = await p.locator('body').innerText();
        expect(body).not.toContain('QA secret text to hide');
        expect(body).not.toContain('shares contact details');
        await expect(p.getByRole('button', { name: t(lng, 'chat.hide'), exact: true })).toHaveCount(0);
      } finally {
        await p.context().close();
      }
    }
    await expectCleanText(page);
  });

  test('admin dashboard loads and a tile opens the filtered queue', async ({ page, lng }) => {
    const c = await newClient4('adash', lng);
    await seedProject4(c, 'adash');
    await adminCookieSignIn(page);
    await go(page, lng, '/admin');
    await expect(page.getByTestId('tile').first()).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.admin.submittedWaiting'))).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.admin.byStatus'))).toBeVisible();
    await expect(page.getByText(t(lng, 'dash.admin.workload'))).toBeVisible();
    // Not expectCleanText on the whole page: the workload table shows other runs' QA freelancer names, which contain
    // Arabic-Indic digits as user data (B1 edge-case accounts). Check the app's own numbers (tiles) instead.
    for (const tileText of await page.getByTestId('tile').allInnerTexts()) expect(tileText, 'Arabic-Indic digits in a tile').not.toMatch(/[٠-٩]/);
    await page.getByTestId('tile').filter({ hasText: t(lng, 'dash.admin.submittedWaiting') }).click();
    await expect(page).toHaveURL(/\/admin\/queue/);
    // The queue lists QA data with Arabic-Indic digits in names (see above): check only for untranslated keys.
    expect(await page.locator('main').innerText()).not.toMatch(/\b(dash|queue|admin|states|nav)\.[a-zA-Z_]+(\.[a-zA-Z_]+)*\b/);
    // Offers over 48 h: another tile, a filter in the URL
    await go(page, lng, '/admin');
    await page.getByTestId('tile').filter({ hasText: t(lng, 'dash.admin.offers48') }).click();
    await expect(page).toHaveURL(/reminderDue=true/);
  });

  test('global search finds a project by reference and a client by name', async ({ page, lng }) => {
    const c = await newClient4('srch', lng);
    const s = await seedProject4(c, 'srch');
    await adminCookieSignIn(page);
    await go(page, lng, '/admin');
    const box = page.getByRole('search').first().getByRole('searchbox').or(page.getByRole('search').first().getByRole('textbox'));
    // One character is refused on the results page
    await go(page, lng, '/admin/search?q=a');
    await expect(page.getByText(t(lng, 'search.tooShort', { min: 2 }))).toBeVisible();
    // By reference (header box): the project row links to the queue filtered by the reference
    await go(page, lng, '/admin');
    await box.fill(s.reference);
    await box.press('Enter');
    await expect(page).toHaveURL(/\/admin\/search\?q=/);
    await expect(page.getByRole('heading', { name: t(lng, 'search.projects') })).toBeVisible();
    await expect(page.getByText(s.title).first()).toBeVisible();
    await page.getByRole('link', { name: new RegExp(s.title) }).first().click();
    await expect(page).toHaveURL(/\/admin\/queue/);
    // By client name
    await go(page, lng, `/admin/search?q=${encodeURIComponent(c.name)}`);
    await expect(page.getByRole('heading', { name: t(lng, 'search.clients') })).toBeVisible();
    await expect(page.getByText(c.name).first()).toBeVisible();
    // Nothing found
    await go(page, lng, '/admin/search?q=qa-p7m4-no-such-thing-zz');
    await expect(page.getByText(t(lng, 'search.none', { q: 'qa-p7m4-no-such-thing-zz' }))).toBeVisible();
    await expectCleanText(page);
  });
});
