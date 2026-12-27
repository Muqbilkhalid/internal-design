// UAT dry run (p8 M6 t8). No secrets here: the passwords are read at run time from the local file
// %LOCALAPPDATA%\dsr\uat\uat-accounts.md (outside the repo). Data created by these specs starts with qa-p8m6-.
// Run: npm run e2e:staging -- uat/ --project en   (staging API :5300, web :5301)
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import type { Page } from '@playwright/test';
import { expect, outbox, tr } from '../support';
import type { Lang } from '../support';
export { expect, tr, test } from '../support';
export type { Lang };

// Kept outside test-results/ (Playwright empties that folder on every run). Not for git: add uat-out/ to .gitignore (Tech Lead).
export const OUT = 'uat-out';

export function password(email: string): string {
  const f = path.join(process.env.LOCALAPPDATA ?? '', 'dsr', 'uat', 'uat-accounts.md');
  const line = readFileSync(f, 'utf8').split('\n').find((l) => l.includes(email));
  const cell = line?.split('|').map((c) => c.trim().replace(/`/g, ''))[2];
  if (!cell) throw new Error(`No password for ${email} in the local UAT file`);
  return cell;
}

/** Sign in through the screens (admin: with the email code from the dev outbox). */
export async function uatSignIn(page: Page, lng: Lang, email: string): Promise<void> {
  const since = Date.now();
  await page.goto('/auth/sign-in');
  await page.getByLabel(tr(lng, 'auth.email'), { exact: true }).fill(email);
  await page.getByLabel(tr(lng, 'auth.password'), { exact: true }).fill(password(email));
  await page.getByRole('button', { name: tr(lng, 'auth.submit'), exact: true }).click();
  if (email.includes('admin')) {
    await expect(page).toHaveURL(/\/auth\/mfa/);
    const mail = await outbox(email, 'admin-mfa', since);
    await page.getByLabel(tr(lng, 'auth.code'), { exact: true }).fill(mail.data.code);
    await page.getByRole('button', { name: tr(lng, 'auth.verify'), exact: true }).click();
  }
  await expect(page).toHaveURL(/\/(admin|client|freelancer)/);
}

export interface Snap { name: string; url: string; dir: string | null; lang: string | null; h: string[]; buttons: string[]; links: string[]; text: string; rawKey: boolean; arabicDigits: boolean }
/** Records what a screen shows (headings, buttons, links, text) and a screenshot, for the wording check. */
export async function snap(page: Page, lng: Lang, group: string, name: string, results: Snap[]): Promise<void> {
  await page.waitForLoadState('networkidle').catch(() => undefined);
  await page.waitForTimeout(500);
  const info = await page.evaluate(() => {
    const vis = (e: Element) => !!((e as HTMLElement).offsetWidth || (e as HTMLElement).offsetHeight);
    const txt = (e: Element) => (e.textContent ?? '').replace(/\s+/g, ' ').trim();
    return {
      dir: document.documentElement.getAttribute('dir'), lang: document.documentElement.getAttribute('lang'),
      h: [...document.querySelectorAll('h1,h2,h3')].filter(vis).map(txt),
      buttons: [...document.querySelectorAll('button,[role=button],[role=tab]')].filter(vis).map((e) => txt(e) || e.getAttribute('aria-label') || '').filter(Boolean),
      links: [...document.querySelectorAll('a')].filter(vis).map(txt).filter(Boolean),
      text: document.body.innerText.replace(/\s+/g, ' ').slice(0, 1800),
    };
  });
  const body = await page.locator('body').innerText();
  results.push({ name, url: page.url().replace(/^https?:\/\/[^/]+/, ''), ...info, rawKey: /\b(auth|admin|account|errors|fieldErrors|states|nav|home)\.[a-zA-Z_]+(\.[a-zA-Z_]+)*\b/.test(body), arabicDigits: /[٠-٩]/.test(body) });
  mkdirSync(path.join(OUT, group), { recursive: true });
  await page.screenshot({ path: path.join(OUT, group, `${name.replace(/[^\w-]+/g, '_')}-${lng}.png`) }).catch(() => undefined);
}
export function saveSnaps(group: string, lng: Lang, results: Snap[]): void {
  mkdirSync(OUT, { recursive: true });
  writeFileSync(path.join(OUT, `survey-${group}-${lng}.json`), JSON.stringify(results, null, 1));
}
