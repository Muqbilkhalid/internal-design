// t14 probe: language switch on the sign-in page and the Home text of a client. Output uat-out/t14-probe-<lng>.json
import { writeFileSync } from 'node:fs';
import { test } from './uat-support';
import { qaClient } from './uat-data';

test('t14 probe', async ({ page, lng }) => {
  const out: Record<string, unknown> = {};
  await page.goto('/auth/sign-in');
  out.signInBtns = await page.getByRole('button').allInnerTexts();
  out.signInLinks = await page.getByRole('link').allInnerTexts();
  out.dir0 = await page.locator('html').getAttribute('dir');
  const target = lng === 'ar' ? 'English' : 'العربية';
  const cands = page.getByText(target, { exact: true });
  out.cands = await cands.count();
  if (out.cands) {
    await cands.first().click();
    await page.waitForTimeout(800);
    out.dir1 = await page.locator('html').getAttribute('dir');
    await page.reload();
    out.dir2 = await page.locator('html').getAttribute('dir');
  }
  const c = await qaClient('t14p', lng);
  await page.goto('/auth/sign-in');
  await page.locator('input[type=email]').first().fill(c.email);
  await page.locator('input[type=password]').first().fill(c.password);
  await page.locator('form button[type=submit]').first().click();
  await page.waitForTimeout(2500);
  out.home = (await page.locator('body').innerText()).replace(/\s+/g, ' ').slice(0, 300);
  writeFileSync(`uat-out/t14-probe-${lng}.json`, JSON.stringify(out, null, 1));
});
