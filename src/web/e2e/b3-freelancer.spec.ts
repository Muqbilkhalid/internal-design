// B3 freelancer browser checks (p6 M3 T4): ask the client, files + link, deliver, revision, deliver again,
// hand-over offer accept, site hand-over with a photo. Seeds through the API. Run: npm run e2e:b3:freelancer
import { acceptApi, act, approveHandoverApi, bodyText, button, dialog, expect, expectCleanText, finishDesign, go, must, newClient3, newFreelancer3, png, replyApi, req, reviseApi, seedPairs, serviceOf, signInPage, startWork, t, test, workUrl } from './b3-support';

test.describe('B3 freelancer @b3freelancer', () => {
  test.setTimeout(240_000);

  test('ask the client, add a file and a link, deliver, revision, deliver again, accepted', async ({ page, lng }) => {
    const c = await newClient3('flc', lng); // not 'fl': the project title "QA P6M3 fl …" would contain the client's name
    const f = await newFreelancer3('fl', lng, false);
    const s = await seedPairs(c, 'fl', 1, lng);
    const id = s.pairs[0].designId;
    await startWork(f, id);
    await signInPage(page, f);
    await go(page, lng, workUrl(id));

    // Ask: an empty question is refused, then it goes; the status becomes "awaiting client"
    await button(page, lng, 'delivery.ask.action').click();
    const d = dialog(page);
    await d.getByRole('button', { name: t(lng, 'delivery.ask.send'), exact: true }).click();
    await expect(d.getByRole('alert').first()).toBeVisible();
    await d.getByLabel(t(lng, 'delivery.ask.question')).fill('QA question: which colour do you prefer?');
    await d.getByRole('button', { name: t(lng, 'delivery.ask.send'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('AWAITING_CLIENT');
    await expect(page.getByText(t(lng, 'status.service.AWAITING_CLIENT')).first()).toBeVisible();
    await expect(button(page, lng, 'delivery.ask.action')).toHaveCount(0);

    // The client answers (API); the answer shows under "Questions to the client"
    await replyApi(c, id, 'QA answer: the light one');
    await page.reload();
    await expect(page.getByText('QA answer: the light one')).toBeVisible();
    await expect(page.getByText(t(lng, 'status.service.IN_PROGRESS')).first()).toBeVisible();

    // Draft: Deliver is refused while the draft is empty; a file and a link are added
    await expect(button(page, lng, 'delivery.design.deliverAction')).toBeDisabled();
    await page.locator('input[type=file]').setInputFiles(png('qa-p6m3-design.png'));
    await expect(page.getByText('qa-p6m3-design.png').first()).toBeVisible({ timeout: 30_000 });
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('http://example.com/not-https');
    await page.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA board');
    await button(page, lng, 'delivery.addLinkAction').click();
    // An http:// link is refused on the client: nothing is added
    await expect(page.getByText('QA board')).toHaveCount(0);
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/qa-board');
    await button(page, lng, 'delivery.addLinkAction').click();
    await expect(page.getByText('QA board').first()).toBeVisible();

    // Deliver with a note: the warning about removal is shown; the round is frozen afterwards
    await button(page, lng, 'delivery.design.deliverAction').click();
    const dd = dialog(page);
    await expect(dd.getByText(t(lng, 'delivery.frozenWarning'))).toBeVisible();
    await dd.getByLabel(t(lng, 'delivery.note')).fill('QA delivery note');
    await dd.getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('DELIVERED');
    await expect(page.getByText(t(lng, 'status.service.DELIVERED')).first()).toBeVisible();
    await expect(button(page, lng, 'delivery.remove')).toHaveCount(0);
    await expectCleanText(page);

    // The client asks for changes (API): the comment shows, a new draft opens; deliver again
    await reviseApi(c, id, 'QA revision: please change the colours');
    await page.reload();
    await expect(page.getByText('QA revision: please change the colours').first()).toBeVisible();
    await expect(page.getByText(t(lng, 'status.service.REVISION')).first()).toBeVisible();
    await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/qa-board-2');
    await page.getByLabel(t(lng, 'delivery.linkTitle')).fill('QA board v2');
    await button(page, lng, 'delivery.addLinkAction').click();
    await expect(page.getByText('QA board v2').first()).toBeVisible();
    await button(page, lng, 'delivery.design.deliverAction').click();
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('DELIVERED');

    // The client accepts (API): the freelancer sees a completed service, read-only, and never the rating
    await acceptApi(c, id);
    await page.reload();
    await expect(page.getByText(t(lng, 'status.service.COMPLETED')).first()).toBeVisible();
    await expect(button(page, lng, 'delivery.design.deliverAction')).toHaveCount(0);
    expect(await bodyText(page)).not.toContain(c.name);
  });

  test('hand-over offer: accept leaves it waiting for the client; site hand-over with a photo', async ({ page, lng }) => {
    const c = await newClient3('fl2', lng);
    const f = await newFreelancer3('fl2', lng, true);
    const s = await seedPairs(c, 'fl2', 1, lng);
    const { designId, implId } = s.pairs[0];
    await finishDesign(c, f, designId);
    expect((await serviceOf(f.token!, implId)).status).toBe('PENDING_ACCEPTANCE');

    // Accept the hand-over offer in the browser (1st acceptance)
    await signInPage(page, f);
    await go(page, lng, `/freelancer/offers/${implId}`);
    await button(page, lng, 'freelancer.accept.action').click();
    await dialog(page).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
    await expect.poll(async () => (await serviceOf(c.token, implId)).status).toBe('PENDING_CLIENT_APPROVAL');
    await go(page, lng, workUrl(implId));
    await expect(page.getByText(t(lng, 'status.service.PENDING_CLIENT_APPROVAL')).first()).toBeVisible();
    await expect(button(page, lng, 'delivery.impl.deliverAction')).toHaveCount(0);

    // A second accept is refused by the API (409), as a stale page would show
    const again = await act(f.token!, implId, 'accept');
    expect(again.status).toBe(409);

    // The client approves (API); site hand-over wording appears; a photo and Submit
    await approveHandoverApi(c, implId);
    await page.reload();
    await expect(page.getByText(t(lng, 'status.service.IN_PROGRESS')).first()).toBeVisible();
    await page.locator('input[type=file]').setInputFiles(png('qa-p6m3-site.png'));
    await expect(page.getByText('qa-p6m3-site.png').first()).toBeVisible({ timeout: 30_000 });
    await button(page, lng, 'delivery.impl.deliverAction').click();
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.impl.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, implId)).status).toBe('DELIVERED');

    // Snag list (API) -> REVISION -> deliver again -> accepted
    await reviseApi(c, implId, 'QA snag list: fix the paint in the hall');
    await page.reload();
    await expect(page.getByText('QA snag list: fix the paint in the hall').first()).toBeVisible();
    must(await req('POST', `/api/v1/services/${implId}/deliverables`, f.token!, { url: 'https://example.com/snag-fixed', title: 'QA snag fixed' }, true), 'add link');
    await page.reload();
    await button(page, lng, 'delivery.impl.deliverAction').click();
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.impl.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await acceptApi(c, implId);
    expect((await serviceOf(c.token, implId)).status).toBe('COMPLETED');
  });
});
