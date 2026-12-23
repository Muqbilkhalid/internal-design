// B3 admin browser checks (p6 M3 T4): grant extra revision rounds, ratings list, hide a comment, freelancer average in the
// candidates list. Seeds through the API. Run: npm run e2e:b3:admin   (the admin password is made by scripts/e2e.mjs)
import { adminCookieSignIn, adminToken, bodyText, button, completeImplementation, deliverApi, dialog, esc, expect, expectCleanText, go, newClient3, newFreelancer3, rateApi, req, reviseApi, seedPairs, serviceOf, startWork, t, test } from './b3-support';

test.describe('B3 admin @b3admin', () => {
  test.setTimeout(300_000);

  test('grant extra revision rounds: reason and count are checked, the grant is audited', async ({ page, lng }) => {
    const c = await newClient3('ad', lng);
    const f = await newFreelancer3('ad', lng, false);
    const s = await seedPairs(c, 'ad', 1, lng);
    const id = s.pairs[0].designId;
    // Before work starts there is no grant button
    await adminCookieSignIn(page);
    await go(page, lng, `/admin/services/${id}`);
    await expect(button(page, lng, 'adminDelivery.grant.button')).toHaveCount(0);
    // Work started: all 3 rounds used (deliver + revise three times) so the client has none left
    await startWork(f, id);
    for (let i = 1; i <= 3; i++) {
      await deliverApi(f, id, `QA round ${i}`);
      await reviseApi(c, id, `QA revision number ${i} please`);
    }
    await deliverApi(f, id, 'QA round 4');
    await page.reload();
    await expect(page.getByText(t(lng, 'adminSvc.revisionsUsed', { used: 3, allowed: 3 }))).toBeVisible();

    await button(page, lng, 'adminDelivery.grant.button').click();
    const d = dialog(page);
    await expect(d.getByText(t(lng, 'adminDelivery.grant.current', { used: 3, allowed: 3 }))).toBeVisible();
    // Count 6 and a 9-character reason are refused on the client
    await d.getByLabel(t(lng, 'adminDelivery.grant.count')).fill('6');
    await d.getByLabel(t(lng, 'adminDelivery.grant.reason'), { exact: true }).fill('123456789');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.grant.confirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'adminDelivery.grant.countRange'))).toBeVisible();
    await expect(d.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
    // Valid grant of 2 rounds
    await d.getByLabel(t(lng, 'adminDelivery.grant.count')).fill('2');
    await d.getByLabel(t(lng, 'adminDelivery.grant.reason'), { exact: true }).fill('QA grant: the client lost time in a trip');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.grant.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect(page.getByText(t(lng, 'adminSvc.revisionsUsed', { used: 3, allowed: 5 }))).toBeVisible();
    expect(Number((await serviceOf(c.token, id) as unknown as { revisionsAllowed: number | string }).revisionsAllowed)).toBe(5);
    // The audit log has the grant (reason included)
    const audit = await req('GET', '/api/v1/admin/audit-log?action=EXTRA_REVISIONS_GRANTED&pageSize=5', await adminToken());
    expect(audit.status).toBe(200);
    expect(JSON.stringify(audit.json)).toContain('QA grant: the client lost time in a trip');
    // A freelancer cannot grant (403)
    const forbidden = await req('POST', `/api/v1/admin/services/${id}/revisions`, f.token!, { count: 1, reason: 'QA freelancer must not grant' }, true);
    expect(forbidden.status).toBe(403);
    await expectCleanText(page);
  });

  test('ratings list, hide a comment (reason checked), the average in candidates', async ({ page, lng }) => {
    const c = await newClient3('ar', lng);
    const f = await newFreelancer3('ar', lng, true);
    const s = await seedPairs(c, 'ar', 2, lng);
    const implId = await completeImplementation(c, f, s, 0);
    await rateApi(c, implId, 4, 'QA comment: neat and on time');
    const ref = (await serviceOf(c.token, implId)) as unknown as { reference: string };

    await adminCookieSignIn(page);
    await go(page, lng, '/admin/ratings');
    await page.getByLabel(t(lng, 'adminDelivery.ratings.filterFreelancer')).fill(f.id);
    await button(page, lng, 'adminDelivery.ratings.apply').click();
    const row = page.getByRole('row', { name: new RegExp(esc(f.name)) });
    await expect(row).toBeVisible();
    await expect(row.getByText('QA comment: neat and on time')).toBeVisible();
    await expect(row.getByRole('img', { name: t(lng, 'adminDelivery.ratings.starsValue', { n: 4 }) })).toBeVisible();
    await expect(row.getByRole('link', { name: ref.reference })).toBeVisible();
    await expect(row.getByText(t(lng, 'adminDelivery.ratings.visible'))).toBeVisible();
    // An invalid id is refused before any call
    await page.getByLabel(t(lng, 'adminDelivery.ratings.filterFreelancer')).fill('not-an-id');
    await button(page, lng, 'adminDelivery.ratings.apply').click();
    await expect(page.getByText(t(lng, 'adminDelivery.ratings.filterInvalid'))).toBeVisible();
    await page.getByLabel(t(lng, 'adminDelivery.ratings.filterFreelancer')).fill(f.id);
    await button(page, lng, 'adminDelivery.ratings.apply').click();

    // The average shows in the candidates list of another service (4.0 from 1 rating)
    await go(page, lng, `/admin/services/${s.pairs[1].designId}`);
    const cand = page.getByRole('row', { name: new RegExp(esc(f.name)) });
    await expect(cand).toBeVisible();
    await expect(cand.getByText(t(lng, 'adminSvc.candidates.ratingValue', { avg: '4.0', count: 1 }))).toBeVisible();

    // Hide the comment: 9 characters refused, then it goes; hidden shows as hidden, no hide button
    await go(page, lng, '/admin/ratings');
    await page.getByLabel(t(lng, 'adminDelivery.ratings.filterFreelancer')).fill(f.id);
    await button(page, lng, 'adminDelivery.ratings.apply').click();
    await page.getByRole('row', { name: new RegExp(esc(f.name)) }).getByRole('button', { name: t(lng, 'adminDelivery.ratings.hide'), exact: true }).click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'adminDelivery.ratings.hideReason'), { exact: true }).fill('123456789');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hideConfirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'adminDelivery.ratings.reasonLength'))).toBeVisible();
    await d.getByLabel(t(lng, 'adminDelivery.ratings.hideReason'), { exact: true }).fill('QA hide: contains a phone number');
    await d.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hideConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    const after = page.getByRole('row', { name: new RegExp(esc(f.name)) });
    await expect(after.getByText(t(lng, 'adminDelivery.ratings.hidden'))).toBeVisible();
    await expect(after.getByText('QA comment: neat and on time')).toHaveCount(0);
    await expect(after.getByRole('button', { name: t(lng, 'adminDelivery.ratings.hide'), exact: true })).toHaveCount(0);
    // The stars still count in the average
    await go(page, lng, `/admin/services/${s.pairs[1].designId}`);
    await expect(page.getByRole('row', { name: new RegExp(esc(f.name)) }).getByText(t(lng, 'adminSvc.candidates.ratingValue', { avg: '4.0', count: 1 }))).toBeVisible();
    // Hiding again is a 409 (already_hidden); a freelancer and a client cannot read ratings (403)
    const list = await req('GET', `/api/v1/admin/ratings?freelancerId=${f.id}`, await adminToken());
    const id = (list.json.items as { id: string }[])[0].id;
    expect((await req('POST', `/api/v1/admin/ratings/${id}/hide-comment`, await adminToken(), { reason: 'QA hide again please' })).status).toBe(409);
    expect((await req('GET', '/api/v1/admin/ratings', c.token)).status).toBe(403);
    expect((await req('GET', '/api/v1/admin/ratings', f.token!)).status).toBe(403);
    expect(await bodyText(page)).not.toContain('QA comment: neat and on time');
    await expectCleanText(page);
  });
});
