// B2 freelancer browser checks (p5 M3 T5): offers, offer detail, decline with a reason, accept, My work, Projects.
// Run: npm run e2e:b2:freelancer
import { assignTo, bodyText, button, dialog, esc, expect, expectCleanText, go, newClient, newFreelancer, req, seedProject, serviceOf, signInPage, t, test } from './b2-support';

test.describe('B2 freelancer @b2freelancer', () => {
  test.setTimeout(150_000);

  test('offers list, offer detail, decline with a reason, accept another offer, My work and Projects', async ({ page, lng }) => {
    const c = await newClient('fl', lng);
    const f = await newFreelancer('fl', lng);
    const one = await seedProject(c, 'decl');
    const two = await seedProject(c, 'acc');
    await assignTo(one.designId, f.id);
    await assignTo(two.designId, f.id);
    // The offered (not yet accepted) freelancer can read the project: record the API answer
    const proj = await req('GET', `/api/v1/projects/${one.projectId}`, f.token);
    expect(proj.status, 'GET /projects/{id} for an offered freelancer').toBe(200);
    expect(JSON.stringify(proj.json), 'client name or address leaked to the offered freelancer').not.toContain(c.name);

    await signInPage(page, f);
    await go(page, lng, '/freelancer/offers');
    await expect(page.getByRole('row', { name: new RegExp(esc(one.title)) })).toBeVisible();
    await expect(page.getByRole('row', { name: new RegExp(esc(two.title)) })).toBeVisible();
    await expectCleanText(page);

    // Offer detail + decline: 9 characters are refused, 10+ go through
    await page.getByRole('row', { name: new RegExp(esc(one.title)) }).getByRole('link', { name: t(lng, 'freelancer.offers.view') }).click();
    await expect(page).toHaveURL(new RegExp(`/freelancer/offers/${one.designId}`));
    await expect(page.getByText(t(lng, 'freelancer.brief.title'))).toBeVisible();
    expect(await bodyText(page), 'client name shown to the offered freelancer').not.toContain(c.name);
    await button(page, lng, 'freelancer.decline.action').click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('123456789');
    await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
    await d.getByLabel(t(lng, 'freelancer.decline.reason')).fill('QA decline: not available this month');
    await d.getByRole('button', { name: t(lng, 'freelancer.decline.confirm'), exact: true }).click();
    await expect(page).toHaveURL(/\/freelancer\/offers$/);
    await expect(page.getByRole('row', { name: new RegExp(esc(one.title)) })).toHaveCount(0);
    expect((await serviceOf(c.token, one.designId)).status).toBe('SUBMITTED');

    // Accept the other offer
    await page.getByRole('row', { name: new RegExp(esc(two.title)) }).getByRole('link', { name: t(lng, 'freelancer.offers.view') }).click();
    await button(page, lng, 'freelancer.accept.action').click();
    await dialog(page).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/freelancer/work/${two.designId}`));
    expect((await serviceOf(c.token, two.designId)).status).toBe('IN_PROGRESS');

    // My work and Projects
    await go(page, lng, '/freelancer/work');
    await expect(page.getByRole('row', { name: new RegExp(esc(two.title)) })).toBeVisible();
    await go(page, lng, '/freelancer/projects');
    await expect(page.getByText(two.title).first()).toBeVisible();
    await page.getByRole('row', { name: new RegExp(esc(two.title)) }).getByRole('link', { name: t(lng, 'freelancer.work.open'), exact: true }).click();
    await expect(page.getByText(t(lng, 'freelancer.projects.myServices'))).toBeVisible();
    await expectCleanText(page);
  });

  test('409: accepting an offer that was reassigned meanwhile', async ({ page, lng }) => {
    const c = await newClient('fl2', lng);
    const f = await newFreelancer('fl2', lng);
    const g = await newFreelancer('fl3', lng);
    const s = await seedProject(c, 'conf');
    await assignTo(s.designId, f.id);
    await signInPage(page, f);
    await go(page, lng, `/freelancer/offers/${s.designId}`);
    await expect(button(page, lng, 'freelancer.accept.action')).toBeVisible();
    // The admin reassigns while the page is open (stale version)
    const { adminAction } = await import('./b2-support');
    const r = await adminAction(s.designId, 'reassign', { freelancerId: g.id, reason: 'QA reassign while page open' });
    expect(r.status).toBe(200);
    await button(page, lng, 'freelancer.accept.action').click();
    await dialog(page).getByRole('button', { name: t(lng, 'freelancer.accept.confirm'), exact: true }).click();
    // The dialog closes with a conflict/forbidden toast and the offer is gone or reloaded; the service is not IN_PROGRESS for f
    await expect(dialog(page)).toBeHidden();
    expect((await serviceOf(c.token, s.designId)).status).toBe('PENDING_ACCEPTANCE');
    await expect(page.getByText(t(lng, 'freelancer.offer.gone')).or(page.getByText(t(lng, 'freelancer.reloaded'))).or(page.getByText(t(lng, 'errors.status_changed'))).first()).toBeVisible();
  });
});
