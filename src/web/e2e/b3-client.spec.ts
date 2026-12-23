// B3 client browser checks (p6 M3 T4): answer a question, review a delivery, ask for changes (revisions left), accept,
// hand-over approval (single, batch of 2 with one decline), site hand-over accepted, rate once. Seeds through the API.
// Run: npm run e2e:b3:client
import { act, approveHandoverApi, askApi, bodyText, button, deliverApi, dialog, expect, expectCleanText, finishDesign, go, handoverOffers, handoverUrl, must, newClient3, newFreelancer3, req, seedPairs, serviceOf, serviceUrl, signInPage, startWork, t, test } from './b3-support';

test.describe('B3 client @b3client', () => {
  test.setTimeout(300_000);

  test('answer a question, review, ask for changes (revisions left shown), accept the design', async ({ page, lng }) => {
    const c = await newClient3('cl', lng);
    const f = await newFreelancer3('cl', lng, false);
    const s = await seedPairs(c, 'cl', 1, lng);
    const id = s.pairs[0].designId;
    await startWork(f, id);
    await askApi(f, id, 'QA question: which colour do you prefer?');
    await signInPage(page, c);
    await go(page, lng, serviceUrl(s.projectId, id));

    // Reply: the open question is shown, an empty reply is refused
    await expect(page.getByText(t(lng, 'clientDelivery.next.reply'))).toBeVisible();
    await button(page, lng, 'clientDelivery.reply.action').click();
    const d = dialog(page);
    await expect(d.getByText('QA question: which colour do you prefer?')).toBeVisible();
    await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
    await expect(d.getByRole('alert').first()).toBeVisible();
    await d.getByLabel(t(lng, 'clientDelivery.reply.label')).fill('QA answer: the light one');
    await d.getByRole('button', { name: t(lng, 'clientDelivery.reply.send'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('IN_PROGRESS');
    await expect(page.getByText('QA answer: the light one').first()).toBeVisible();

    // Delivery 1: review shows the link and the revisions left (3 of 3)
    await deliverApi(f, id, 'QA board');
    await page.reload();
    await expect(page.getByText(t(lng, 'clientDelivery.next.review'))).toBeVisible();
    await expect(page.getByText(t(lng, 'clientDelivery.review.title', { n: 1 }))).toBeVisible();
    await expect(page.getByText('QA board').first()).toBeVisible();
    await expect(page.getByText(t(lng, 'clientDelivery.review.left', { n: 3 })).first()).toBeVisible();

    // Request changes: 9 characters are refused, 10+ go through
    await button(page, lng, 'clientDelivery.revision.action').click();
    const r = dialog(page);
    await r.getByLabel(t(lng, 'clientDelivery.revision.label')).fill('123456789');
    await r.getByRole('button', { name: t(lng, 'clientDelivery.revision.send'), exact: true }).click();
    await expect(r.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
    await r.getByLabel(t(lng, 'clientDelivery.revision.label')).fill('QA revision: please change the colours');
    await r.getByRole('button', { name: t(lng, 'clientDelivery.revision.send'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('REVISION');
    await expect(page.getByText(t(lng, 'status.service.REVISION')).first()).toBeVisible();

    // Delivery 2: 2 revisions left; accept (the confirmation says it can't be undone)
    await deliverApi(f, id, 'QA board v2');
    await page.reload();
    await expect(page.getByText(t(lng, 'clientDelivery.review.title', { n: 2 }))).toBeVisible();
    await expect(page.getByText(t(lng, 'clientDelivery.review.left', { n: 2 })).first()).toBeVisible();
    await button(page, lng, 'clientDelivery.accept.action').click();
    await expect(dialog(page).getByText(t(lng, 'clientDelivery.accept.lead'))).toBeVisible();
    await dialog(page).getByRole('button', { name: t(lng, 'clientDelivery.accept.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, id)).status).toBe('COMPLETED');
    await expect(page.getByText(t(lng, 'status.service.COMPLETED')).first()).toBeVisible();
    await expectCleanText(page);
  });

  test('hand-over approval: one service, then a batch of two with one declined', async ({ page, lng }) => {
    const c = await newClient3('ho', lng);
    const f = await newFreelancer3('ho', lng, true);
    // Single: one pending hand-over
    const one = await seedPairs(c, 'ho1', 1, lng);
    await handoverOffers(c, f, one);
    await signInPage(page, c);
    await go(page, lng, `/client/projects/${one.projectId}`);
    await expect(page.getByText(t(lng, 'clientDelivery.handover.banner', { n: 1 }))).toBeVisible();
    await page.getByRole('link', { name: t(lng, 'clientDelivery.handover.review') }).click();
    await expect(page).toHaveURL(new RegExp(`/client/projects/${one.projectId}/handover`));
    // Nothing is chosen by default: the submit button is off
    await expect(button(page, lng, 'clientDelivery.handover.submit', { n: 1 })).toBeDisabled();
    expect(await bodyText(page)).toContain(f.name);
    await page.getByRole('radiogroup', { name: t(lng, 'clientDelivery.handover.decision', { name: one.pairs[0].implName }) }).getByLabel(t(lng, 'clientDelivery.handover.approve')).check();
    await button(page, lng, 'clientDelivery.handover.submit', { n: 1 }).click();
    await expect(page.getByText(t(lng, 'clientDelivery.handover.resultApproved'))).toBeVisible();
    expect((await serviceOf(c.token, one.pairs[0].implId)).status).toBe('IN_PROGRESS');

    // Batch of 2 approved + 1 declined (a 9-character reason is refused first)
    const three = await seedPairs(c, 'ho3', 3, lng);
    await handoverOffers(c, f, three);
    await go(page, lng, handoverUrl(three.projectId));
    const group = (i: number) => page.getByRole('radiogroup', { name: t(lng, 'clientDelivery.handover.decision', { name: three.pairs[i].implName }) });
    await group(0).getByLabel(t(lng, 'clientDelivery.handover.approve')).check();
    await group(1).getByLabel(t(lng, 'clientDelivery.handover.approve')).check();
    await group(2).getByLabel(t(lng, 'clientDelivery.handover.decline')).check();
    // The app keeps submit disabled until every decision is valid and shows the length error inline
    await expect(button(page, lng, 'clientDelivery.handover.submit', { n: 3 })).toBeDisabled();
    await page.getByLabel(t(lng, 'clientDelivery.handover.reason')).fill('123456789');
    await expect(page.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
    await expect(button(page, lng, 'clientDelivery.handover.submit', { n: 3 })).toBeDisabled();
    await page.getByLabel(t(lng, 'clientDelivery.handover.reason')).fill('QA decline: I prefer another implementer');
    await button(page, lng, 'clientDelivery.handover.submit', { n: 3 }).click();
    await expect(page.getByText(t(lng, 'clientDelivery.handover.resultApproved'))).toHaveCount(2);
    await expect(page.getByText(t(lng, 'clientDelivery.handover.resultDeclined'))).toHaveCount(1);
    expect((await serviceOf(c.token, three.pairs[0].implId)).status).toBe('IN_PROGRESS');
    expect((await serviceOf(c.token, three.pairs[1].implId)).status).toBe('IN_PROGRESS');
    const declined = (await serviceOf(c.token, three.pairs[2].implId)).status;
    expect(['PENDING_CLIENT_APPROVAL', 'IN_PROGRESS'], 'declined hand-over must leave the freelancer').not.toContain(declined);
    await expectCleanText(page);
  });

  test('site hand-over is accepted, then the client rates once', async ({ page, lng }) => {
    const c = await newClient3('rt', lng);
    const f = await newFreelancer3('rt', lng, true);
    const s = await seedPairs(c, 'rt', 1, lng);
    const { implId } = s.pairs[0];
    // Everything up to a delivered site hand-over through the API
    await finishDesign(c, f, s.pairs[0].designId);
    must(await act(f.token!, implId, 'accept'), 'accept hand-over');
    await approveHandoverApi(c, implId);
    await deliverApi(f, implId, 'QA site hand-over');
    await signInPage(page, c);
    await go(page, lng, serviceUrl(s.projectId, implId));
    // Site hand-over wording; accept
    await expect(page.getByText(t(lng, 'clientDelivery.review.titleImpl', { n: 1 }))).toBeVisible();
    await button(page, lng, 'clientDelivery.accept.actionImpl').click();
    await dialog(page).getByRole('button', { name: t(lng, 'clientDelivery.accept.confirmImpl'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect.poll(async () => (await serviceOf(c.token, implId)).status).toBe('COMPLETED');

    // Rate: no stars is refused; 4 stars + comment; a second step says the rating is final
    await button(page, lng, 'clientDelivery.rate.action').click();
    const d = dialog(page);
    await expect(d.getByText(t(lng, 'clientDelivery.rate.privacy'))).toBeVisible();
    // The app keeps the button off until a star is chosen
    await expect(d.getByRole('button', { name: t(lng, 'clientDelivery.rate.submit'), exact: true })).toBeDisabled();
    await d.getByRole('radio', { name: t(lng, 'clientDelivery.rate.starLabel', { n: 4 }) }).click();
    await d.getByLabel(t(lng, 'clientDelivery.rate.comment')).fill('QA comment: neat and on time');
    await d.getByRole('button', { name: t(lng, 'clientDelivery.rate.submit'), exact: true }).click();
    await expect(d.getByText(t(lng, 'clientDelivery.rate.final'))).toBeVisible();
    await d.getByRole('button', { name: t(lng, 'clientDelivery.rate.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    // The form is gone for good
    await expect(page.getByText(t(lng, 'clientDelivery.rate.rated'))).toBeVisible();
    await expect(button(page, lng, 'clientDelivery.rate.action')).toHaveCount(0);
    await page.reload();
    await expect(page.getByText(t(lng, 'clientDelivery.rate.rated'))).toBeVisible();
    // A second rating is refused by the API (409 already_rated), and the freelancer never sees it
    const again = await req('POST', `/api/v1/services/${implId}/rating`, c.token, { stars: 5, comment: null }, true);
    expect(again.status).toBe(409);
    const asFreelancer = await req('GET', `/api/v1/admin/ratings`, f.token!);
    expect(asFreelancer.status).toBe(403);
    await expectCleanText(page);
  });
});
