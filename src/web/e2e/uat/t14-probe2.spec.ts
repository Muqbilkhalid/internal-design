// t14 probe 2 (temporary): wording of delivery links, the revision limit text, notification filter and project search.
import { writeFileSync } from 'node:fs';
import { test } from './uat-support';
import { qaClient, qaFreelancer, qaProject } from './uat-data';
import { bodyText, deliverApi, go, reviseApi, serviceUrl, signInPage, startWork } from '../b4-support';
import type { Client, Freelancer } from '../b4-support';

test('t14 probe2', async ({ page, lng }) => {
  const out: Record<string, unknown> = {};
  const c = (await qaClient('pr2', lng)) as unknown as Client, f = (await qaFreelancer('pr2', lng)) as unknown as Freelancer;
  const p = await qaProject(c as never, 'pr2');
  await startWork(f, p.designId);
  await deliverApi(f, p.designId, 'qa-p8m6 board');
  await signInPage(page, c);
  await go(page, lng, serviceUrl(p.projectId, p.designId));
  out.links = await page.locator('a').evaluateAll((as) => as.map((a) => `${(a as HTMLAnchorElement).textContent?.trim()} -> ${a.getAttribute('href')} [${a.getAttribute('target')}]`));
  for (let i = 0; i < 3; i++) { await reviseApi(c, p.designId, `qa-p8m6 revision ${i} please`); await deliverApi(f, p.designId, `qa-p8m6 board r${i}`); }
  await page.reload();
  await page.waitForTimeout(2000);
  out.limitText = (await bodyText(page)).replace(/\s+/g, ' ').slice(0, 900);
  await go(page, lng, '/client/notifications');
  out.notifButtons = await page.getByRole('button').allInnerTexts();
  out.notifLinks = await page.getByRole('link').allInnerTexts();
  out.notifInputs = await page.locator('input,select').evaluateAll((is) => is.map((i) => `${i.tagName} ${i.getAttribute('type')} ${i.getAttribute('aria-label')} ${i.getAttribute('placeholder')}`));
  await go(page, lng, '/client/projects');
  out.listInputs = await page.locator('input,select').evaluateAll((is) => is.map((i) => `${i.tagName} ${i.getAttribute('type')} ${i.getAttribute('aria-label')} ${i.getAttribute('placeholder')}`));
  writeFileSync(`uat-out/t14-probe2-${lng}.json`, JSON.stringify(out, null, 1));
});
