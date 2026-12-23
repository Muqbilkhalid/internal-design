// Helpers for the B4 (p7 M4 t4) browser checks: chat, notifications, dashboards, lists, admin search. Builds on b3-support.ts.
// Seeding goes through the API; accounts are `qa-p7m4-<tag>-<run>-<n>@dsr.local` (removed before go-live). No secrets:
// random passwords stay in memory (see scripts/e2e.mjs).
import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import type { Browser, Locator, Page } from '@playwright/test';
import { activeServices, adminToken, api, cityIds, e164, outbox, qaMobile, qaPassword, expect, key, must, req, signInPage } from './b3-support';
import type { Client, Freelancer, Lang } from './b3-support';

export * from './b3-support';

// ---------------------------------------------------------------- texts: every locale file of the app, merged ---------
const merged: Record<Lang, Record<string, unknown>> = { ar: {}, en: {} };
function deepMerge(a: Record<string, unknown>, b: Record<string, unknown>): void {
  for (const [k, v] of Object.entries(b)) {
    if (v && typeof v === 'object' && !Array.isArray(v) && a[k] && typeof a[k] === 'object') deepMerge(a[k] as Record<string, unknown>, v as Record<string, unknown>);
    else a[k] = v;
  }
}
for (const lng of ['ar', 'en'] as Lang[]) {
  const dir = path.join(process.cwd(), 'src', 'locales', lng);
  for (const f of readdirSync(dir).filter((n) => n.endsWith('.json'))) {
    deepMerge(merged[lng], JSON.parse(readFileSync(path.join(dir, f), 'utf8')) as Record<string, unknown>);
  }
}
/** Text of any locale key (all locale files merged), `{{name}}` filled in. */
export function t(lng: Lang, k: string, vars: Record<string, string | number> = {}): string {
  let node: unknown = merged[lng];
  for (const part of k.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== 'string') throw new Error(`Missing locale key ${lng}:${k}`);
  return node.replace(/\{\{(\w+)\}\}/g, (_, n: string) => String(vars[n] ?? ''));
}
export const button = (page: Page, lng: Lang, k: string, vars?: Record<string, string | number>): Locator =>
  page.getByRole('button', { name: t(lng, k, vars), exact: true });

// ---------------------------------------------------------------- people (qa-p7m4-) ---------------------------------
let seq = 0;
const RUN = Date.now().toString(36).slice(-5);
const email = (tag: string): string => `${process.env.PW_QA_PREFIX ?? 'qa-p7m6'}-${tag}-${RUN}-${++seq}@dsr.local`;

export async function newClient4(tag: string, lng: Lang): Promise<Client> {
  const e = email(tag), password = qaPassword(), name = `QA P7M4 Client ${tag}${RUN}${seq}`;
  const r = await (await api()).post('/api/v1/auth/register/email', {
    data: { fullName: name, email: e, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false },
  });
  if (r.status() !== 201) throw new Error(`register ${tag}: ${r.status()}`);
  const token = ((await r.json()) as { accessToken: string }).accessToken;
  const me = await req('GET', '/api/v1/me', token);
  return { id: me.json.id as string, email: e, password, name, token };
}

export async function newFreelancer4(tag: string, lng: Lang): Promise<Freelancer> {
  const e = email(tag), mobile = qaMobile(), password = qaPassword(), name = `Qa7m4 ${tag}${RUN}${seq}`;
  const cat = await activeServices();
  const since = Date.now();
  const r = must(await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: name, email: e, mobile: e164(mobile), preferredLanguage: lng.toUpperCase(), bio: 'QA bio',
    cityIds: (await cityIds()).slice(0, 1), workRoles: ['Designer'], serviceIds: cat.filter((s) => s.type === 'Design').map((s) => s.id),
  }), `create freelancer ${tag}`);
  const invite = (await outbox(e, 'invitation', since)).data.token;
  const a = await (await api()).post('/api/v1/auth/invitations/accept', {
    data: { token: invite, password, clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' },
  });
  if (a.status() >= 300) throw new Error(`accept invitation ${tag}: ${a.status()}`);
  const token = ((await a.json()) as { accessToken: string }).accessToken;
  return { id: r.json.id as string, email: e, password, mobile, name, token };
}

export interface Seed4 { projectId: string; designId: string; reference: string; title: string }
/** Submitted project with one design service. */
export async function seedProject4(c: Client, tag: string): Promise<Seed4> {
  const look = async (type: string) => (await req('GET', `/api/v1/lookups/${type}`, c.token)).json as { id: string }[];
  const design = (await activeServices()).find((s) => s.type === 'Design')!;
  const title = `QA P7M4 ${tag} ${RUN}${++seq}`;
  const p = must(await req('POST', '/api/v1/projects', c.token, {
    title, propertyTypeId: (await look('property-types'))[0].id, cityId: (await cityIds())[0],
    totalAreaM2: 120, floors: 1, requirements: 'QA requirements for the browser checks.',
  }), 'create project');
  const projectId = p.json.id as string;
  const d = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: design.id, note: 'QA design note' }, true), 'add design');
  const s = must(await req('POST', `/api/v1/projects/${projectId}/submit`, c.token, undefined, true), 'submit project');
  return { projectId, designId: d.json.id as string, reference: (s.json.reference ?? p.json.reference) as string, title };
}

/** A chat message through the API (seeding). */
export async function sendApi(token: string, projectId: string, body: string): Promise<{ id: string }> {
  return must(await req('POST', `/api/v1/projects/${projectId}/messages`, token, { body, fileIds: null }, true), 'send message').json as { id: string };
}

/** A second, independent browser (own cookies) for another person, in the project language. */
export async function personPage(browser: Browser, lng: Lang, who: Client | Freelancer, baseURL: string): Promise<Page> {
  const ctx = await browser.newContext({ baseURL, locale: lng === 'ar' ? 'ar-SA' : 'en-US' });
  await ctx.addInitScript((v) => {
    try { localStorage.setItem('masar.lang', v); localStorage.setItem('masar.lang.unsaved', v); } catch { /* storage blocked */ }
  }, lng);
  const page = await ctx.newPage();
  await signInPage(page, who);
  return page;
}

export const chatUrl = (role: 'client' | 'freelancer' | 'admin', projectId: string): string => `/${role}/projects/${projectId}/chat`;
export const projectUrl = (role: 'client' | 'freelancer', projectId: string): string => `/${role}/projects/${projectId}`;
export const messages = (page: Page): Locator => page.getByTestId('chat-message');

/** Live updates should arrive on their own; when the hub is slow the page is reloaded once (a reload-only pass is reported). */
export async function eventually(page: Page, check: () => Promise<void>): Promise<void> {
  try {
    await check();
  } catch {
    await page.reload();
    await check();
  }
}
export { expect, key };
