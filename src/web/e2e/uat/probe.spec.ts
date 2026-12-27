// UAT dry run t8: follow-up probe of three uncertain admin results (invited status, catalog add, assign dialog).
import { test, expect, uatSignIn, tr } from './uat-support';
import { qaClient, qaFreelancer, qaProject, qaEmail } from './uat-data';
import { adminToken, req, t } from '../b2-support';
import { writeFileSync } from 'node:fs';

test('probe', async ({ page, lng }) => {
  test.setTimeout(200_000);
  const out: string[] = [];
  const tok = await adminToken();
  // 1. invited freelancer: API status vs list
  const email = qaEmail('inv');
  const cities = (await req('GET', '/api/v1/lookups/cities', tok)).json as { id: string }[];
  const svc = (await req('GET', '/api/v1/catalog/services', tok)).json as { id: string; type: string }[];
  const c = await req('POST', '/api/v1/admin/freelancers', tok, { fullName: 'qa-p8m6 invited probe', email, mobile: '+9665' + String(Math.floor(Math.random() * 1e8)).padStart(8, '0'), preferredLanguage: 'EN', bio: 'x', cityIds: [cities[0].id], workRoles: ['Designer'], serviceIds: svc.filter((s) => s.type === 'Design').slice(0, 1).map((s) => s.id) }, true);
  out.push(`create invited: ${c.status} status field: ${JSON.stringify(c.json).slice(0, 160)}`);
  await uatSignIn(page, lng, 'uat-admin@dsr.local');
  await page.goto('/admin/freelancers'); await page.getByRole('textbox').first().fill(email); await page.keyboard.press('Enter'); await page.waitForTimeout(1500);
  out.push(`list row: ${(await page.locator('main tbody tr').first().innerText().catch(() => 'no row')).replace(/\s+/g, ' ')}`);
  // 2. catalog add
  await page.goto('/admin/catalog');
  await page.getByRole('button', { name: tr(lng, 'admin.catalog.add') }).click();
  const d = page.getByRole('dialog'); const tb = d.getByRole('textbox');
  const code = `D-${700 + Math.floor(Math.random() * 299)}`;
  await tb.nth(0).fill(code); await tb.nth(1).fill('خدمة qa-p8m6'); await tb.nth(2).fill('qa-p8m6 probe');
  await d.locator('button[type=submit]').click(); await page.waitForTimeout(2000);
  out.push(`catalog add ${code}: dialog open=${await d.isVisible()} text=${(await d.innerText().catch(() => '')).replace(/\s+/g, ' ').slice(0, 300)}`);
  await page.screenshot({ path: 'uat-out/probe-catalog.png' });
  await page.keyboard.press('Escape');
  // 3. assign dialog structure
  const cl = await qaClient('probe', lng); const p = await qaProject(cl, 'probe'); const f = await qaFreelancer('probe', lng);
  await page.goto(`/admin/services/${p.designId}`); await page.waitForTimeout(1000);
  await page.getByRole('button', { name: t(lng, 'adminSvc.action.assign'), exact: true }).click();
  const ad = page.getByRole('dialog'); await expect(ad).toBeVisible();
  out.push(`assign dialog html: ${(await ad.innerHTML()).replace(/\s+/g, ' ').replace(/class="[^"]*"/g, '').slice(0, 900)}`);
  await page.screenshot({ path: 'uat-out/probe-assign.png' });
  void f;
  writeFileSync('uat-out/probe.txt', out.join('\n'));
});
