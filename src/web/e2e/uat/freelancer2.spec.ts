// UAT t10 follow-up: exe upload, round order, hand-over accept (AR), bell. Output uat-out/t10-fw2-<lng>.txt
import { expect, test } from './uat-support';
import { acceptApi, button, dialog, go, newClient3, newFreelancer3, png, reviseApi, seedPairs, serviceOf, signInPage, startWork, t, workUrl } from '../b3-support';
import { mkdirSync, writeFileSync } from 'node:fs';

test('fw2', async ({ page, lng }) => {
  test.setTimeout(240_000);
  const out: string[] = []; mkdirSync('uat-out', { recursive: true });
  const c = await newClient3('p8m6c2', lng), f = await newFreelancer3('p8m6f2', lng, true);
  const s = await seedPairs(c, 'p8m6fw2', 1, lng); const { designId, implId } = s.pairs[0];
  await startWork(f, designId); await signInPage(page, f); await go(page, lng, workUrl(designId));
  await page.locator('input[type=file]').setInputFiles({ name: 'bad.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('MZ') });
  await page.waitForTimeout(2000);
  out.push('after exe: ' + (await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 600));
  const alerts = await page.getByRole('alert').allInnerTexts(); out.push('alerts: ' + alerts.join(' / '));
  await page.locator('input[type=file]').setInputFiles(png('qa-p8m6b.png'));
  await expect(page.getByText('qa-p8m6b.png').first()).toBeVisible({ timeout: 30_000 });
  for (const n of [1, 2]) {
    await button(page, lng, 'delivery.design.deliverAction').click();
    await dialog(page).getByRole('button', { name: t(lng, 'delivery.design.deliverConfirm'), exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    if (n === 1) { await reviseApi(c, designId, 'qa-p8m6 change'); await page.reload(); await page.getByLabel(t(lng, 'delivery.linkUrl')).fill('https://example.com/r2'); await button(page, lng, 'delivery.addLinkAction').click(); await page.waitForTimeout(800); }
  }
  await page.reload(); await page.waitForTimeout(1000);
  const tx = (await page.locator('main').innerText()).replace(/\s+/g, ' ');
  out.push(`rounds: want "${t(lng, 'delivery.design.roundName', { n: 2 })}" before "${t(lng, 'delivery.design.roundName', { n: 1 })}": idx2=${tx.indexOf(t(lng, 'delivery.design.roundName', { n: 2 }))} idx1=${tx.indexOf(t(lng, 'delivery.design.roundName', { n: 1 }))}`);
  out.push('main: ' + tx.slice(0, 700));
  await acceptApi(c, designId);
  await expect.poll(async () => (await serviceOf(f.token!, implId).catch(() => ({ status: '' }))).status, { timeout: 20_000 }).toBe('PENDING_ACCEPTANCE');
  await go(page, lng, `/freelancer/offers/${implId}`); await page.waitForTimeout(1500);
  out.push('handover offer buttons: ' + (await page.getByRole('button').allInnerTexts()).join(' | '));
  out.push('page: ' + (await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 300));
  out.push('bell label: ' + (await page.locator('header button, nav button').allInnerTexts()).join(' | ').slice(0, 200));
  out.push('aria: ' + (await page.locator('[aria-label]').evaluateAll((e) => e.map((x) => x.getAttribute('aria-label')).slice(0, 12))).join(' | '));
  writeFileSync(`uat-out/t10-fw2-${lng}.txt`, out.join('\n'));
});
