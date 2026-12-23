// B2 admin browser checks (p5 M3 T5): queue, candidates, assign, reassign, hold, resume, cancel (linkedAction unlink), unlink-design.
// Run: npm run e2e:b2:admin   (admin password is made by scripts/e2e.mjs; the MFA code is read from the dev outbox)
import type { Page } from '@playwright/test';
import { adminCookieSignIn, bodyText, dialog, esc, expect, expectCleanText, go, newClient, newFreelancer, req, seedProject, serviceOf, t, test } from './b2-support';
import type { Lang } from './b2-support';

const act = (lng: Lang, a: string): string => t(lng, `adminSvc.action.${a}`);
async function run(page: Page, lng: Lang, action: string, o: { freelancerId?: string; reason?: string; optional?: boolean; radio?: string } = {}): Promise<void> {
  await page.getByRole('button', { name: act(lng, action), exact: true }).click();
  const d = dialog(page);
  if (o.freelancerId) await d.getByLabel(t(lng, 'adminSvc.dialog.freelancer'), { exact: true }).selectOption(o.freelancerId);
  if (o.radio) await d.getByLabel(t(lng, o.radio)).check();
  if (o.reason) await d.getByLabel(t(lng, o.optional ? 'adminSvc.dialog.reasonOptional' : 'adminSvc.dialog.reason'), { exact: true }).fill(o.reason);
  await d.getByRole('button', { name: t(lng, `adminSvc.dialog.${action}.confirm`), exact: true }).click();
  await expect(dialog(page)).toBeHidden();
}

test.describe('B2 admin @b2admin', () => {
  test.setTimeout(180_000);

  test('queue, candidates, assign, reassign, hold, resume', async ({ page, lng }) => {
    const c = await newClient('adm', lng);
    const fa = await newFreelancer('a', lng);
    const fb = await newFreelancer('b', lng);
    const s = await seedProject(c, 'adm');
    await adminCookieSignIn(page);
    // Queue shows the submitted service
    await go(page, lng, '/admin/queue');
    await page.getByLabel(t(lng, 'queue.search'), { exact: true }).fill(s.reference);
    await page.getByRole('button', { name: t(lng, 'queue.apply'), exact: true }).click();
    const row = page.getByRole('row', { name: new RegExp(esc(s.title)) });
    await expect(row).toBeVisible();
    await expectCleanText(page);
    await row.getByRole('link', { name: t(lng, 'queue.open') }).click();
    await expect(page).toHaveURL(new RegExp(`/admin/services/${s.designId}`));
    // Candidates are listed, both freelancers qualify
    await expect(page.getByText(t(lng, 'adminSvc.candidates.title'))).toBeVisible();
    await expect(page.getByText(fa.name).first()).toBeVisible();
    await expect(page.getByText(fb.name).first()).toBeVisible();
    // Assign (reason optional)
    await run(page, lng, 'assign', { freelancerId: fa.id, reason: 'QA assign from the browser', optional: true });
    await expect(page.getByText(t(lng, 'status.service.PENDING_ACCEPTANCE')).first()).toBeVisible();
    // Reassign: a 9-character reason is refused, then it goes through
    await page.getByRole('button', { name: act(lng, 'reassign'), exact: true }).click();
    const d = dialog(page);
    await d.getByLabel(t(lng, 'adminSvc.dialog.freelancer'), { exact: true }).selectOption(fb.id);
    await d.getByLabel(t(lng, 'adminSvc.dialog.reason'), { exact: true }).fill('123456789');
    await d.getByRole('button', { name: t(lng, 'adminSvc.dialog.reassign.confirm'), exact: true }).click();
    await expect(d.getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
    await d.getByLabel(t(lng, 'adminSvc.dialog.reason'), { exact: true }).fill('QA reassign to another freelancer');
    await d.getByRole('button', { name: t(lng, 'adminSvc.dialog.reassign.confirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    expect((await serviceOf(c.token, s.designId)).status).toBe('PENDING_ACCEPTANCE');
    // The freelancer accepts (API), the admin reloads and puts the work on hold, then resumes
    const acc = await req('POST', `/api/v1/services/${s.designId}/actions/accept`, fb.token, { version: (await serviceOf(fb.token, s.designId)).version }, true);
    expect(acc.status).toBe(200);
    await page.reload();
    await expect(page.getByText(t(lng, 'status.service.IN_PROGRESS')).first()).toBeVisible();
    await run(page, lng, 'hold', { reason: 'QA hold from the browser' });
    await expect(page.getByText(t(lng, 'status.service.ON_HOLD')).first()).toBeVisible();
    await run(page, lng, 'resume', { reason: 'QA resume from the browser', optional: true });
    await expect(page.getByText(t(lng, 'status.service.IN_PROGRESS')).first()).toBeVisible();
    // Admin sees the name (the timeline carries the assignment lines)
    expect(await bodyText(page)).toContain(fb.name);
    await expectCleanText(page);
  });

  test('cancel a design with a waiting implementation (unlink them) and unlink-design', async ({ page, lng }) => {
    const c = await newClient('adm2', lng);
    const one = await seedProject(c, 'cancelunlink', true);
    const two = await seedProject(c, 'unlink', true);
    await adminCookieSignIn(page);
    // Cancel the design, keep the implementation: it is unlinked and goes to the queue (SUBMITTED)
    await go(page, lng, `/admin/services/${one.designId}`);
    await run(page, lng, 'cancel', { reason: 'QA admin cancel, unlink the rest', radio: 'adminSvc.dialog.linkedUnlink' });
    await expect(page.getByText(t(lng, 'status.service.CANCELLED')).first()).toBeVisible();
    const tok = (await req('GET', '/api/v1/me', c.token)).status; // client token still valid
    expect(tok).toBe(200);
    expect((await serviceOf(c.token, one.implId!)).status).toBe('SUBMITTED');
    // Unlink-design on the second implementation
    await go(page, lng, `/admin/services/${two.implId}`);
    await run(page, lng, 'unlink-design', { reason: 'QA unlink from the design' });
    expect((await serviceOf(c.token, two.implId!)).status).toBe('SUBMITTED');
    // Cancel with a 9-character reason is refused (inline)
    await go(page, lng, `/admin/services/${two.designId}`);
    await page.getByRole('button', { name: act(lng, 'cancel'), exact: true }).click();
    await dialog(page).getByLabel(t(lng, 'adminSvc.dialog.reason'), { exact: true }).fill('123456789');
    await dialog(page).getByRole('button', { name: t(lng, 'adminSvc.dialog.cancel.confirm'), exact: true }).click();
    await expect(dialog(page).getByText(t(lng, 'fieldErrors.length_10_1000')).first()).toBeVisible();
  });
});
