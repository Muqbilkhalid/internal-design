// Helpers for the B2 (p5 M3) browser checks. Builds on support.ts; no secrets (random passwords in memory only).
// Accounts are named `qa-p5m3-<tag>-<run>-<n>@dsr.local`; the client removes them before go-live.
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { api, activeServices, adminToken, cityIds, e164, expect, outbox, qaMobile, qaPassword } from './support';
import type { ApiResult, Lang, Person } from './support';

export * from './support';

// ---------------------------------------------------------------- texts: every locale file of the app, merged -----
const GROUPS = ['common', 'b2', 'detail', 'queue', 'freelancer'];
const merged: Record<Lang, Record<string, unknown>> = { ar: {}, en: {} };
function deepMerge(a: Record<string, unknown>, b: Record<string, unknown>): void {
  for (const [k, v] of Object.entries(b)) {
    if (v && typeof v === 'object' && !Array.isArray(v) && a[k] && typeof a[k] === 'object') deepMerge(a[k] as Record<string, unknown>, v as Record<string, unknown>);
    else a[k] = v;
  }
}
for (const lng of ['ar', 'en'] as Lang[]) {
  for (const g of GROUPS) {
    deepMerge(merged[lng], JSON.parse(readFileSync(path.join(process.cwd(), 'src', 'locales', lng, `${g}.json`), 'utf8')) as Record<string, unknown>);
  }
}
/** Text of any locale key (all groups merged), `{{name}}` filled in. */
export function t(lng: Lang, key: string, vars: Record<string, string | number> = {}): string {
  let node: unknown = merged[lng];
  for (const part of key.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== 'string') throw new Error(`Missing locale key ${lng}:${key}`);
  return node.replace(/\{\{(\w+)\}\}/g, (_, n: string) => String(vars[n] ?? ''));
}
export const esc = (s: string): string => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

// ---------------------------------------------------------------- API with extra headers ---------------------------
let seq = 0;
const RUN = Date.now().toString(36).slice(-5);
const email = (tag: string): string => `qa-p5m3-${tag}-${RUN}-${++seq}@dsr.local`;
export const key = (): string => crypto.randomUUID();

export async function req(method: 'GET' | 'POST' | 'PUT' | 'DELETE', url: string, token: string, body?: unknown, idem = false): Promise<ApiResult> {
  const r = await (await api()).fetch(url, {
    method,
    data: body === undefined ? undefined : body,
    headers: { Authorization: `Bearer ${token}`, ...(idem ? { 'Idempotency-Key': key() } : {}) },
  });
  const text = await r.text();
  let json: unknown = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: r.status(), json };
}
export const must = (r: ApiResult, what: string, ok: number[] = [200, 201, 204]): ApiResult => {
  if (!ok.includes(r.status)) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.json)}`);
  return r;
};

// ---------------------------------------------------------------- people ---------------------------------------------
export interface Client extends Person { token: string }
export async function newClient(tag: string, lng: Lang): Promise<Client> {
  const e = email(tag), password = qaPassword(), name = `QA P5M3 ${tag}`;
  const r = await (await api()).post('/api/v1/auth/register/email', {
    data: { fullName: name, email: e, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false },
  });
  if (r.status() !== 201) throw new Error(`register ${tag}: ${r.status()}`);
  const token = ((await r.json()) as { accessToken: string }).accessToken;
  const me = await req('GET', '/api/v1/me', token);
  return { id: me.json.id as string, email: e, password, name, token };
}

export interface Freelancer extends Person { token: string }
/**
 * Admin creates a Designer (+ optionally Implementer) freelancer with the first city and the wanted services, then the
 * invitation is accepted through the API. Display name is unique so the privacy check can search the page text for it.
 */
export async function newFreelancer(tag: string, lng: Lang, opts: { implementer?: boolean } = {}): Promise<Freelancer> {
  const e = email(tag), mobile = qaMobile(), password = qaPassword(), name = `Qa5m3 ${tag}${RUN}${seq}`;
  const cat = await activeServices();
  const since = Date.now();
  const r = must(await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: name, email: e, mobile: e164(mobile), preferredLanguage: lng.toUpperCase(), bio: 'QA bio',
    cityIds: (await cityIds()).slice(0, 1),
    workRoles: opts.implementer ? ['Designer', 'Implementer'] : ['Designer'],
    serviceIds: cat.filter((s) => s.type === 'Design' || opts.implementer).map((s) => s.id),
  }), `create freelancer ${tag}`);
  const invite = (await outbox(e, 'invitation', since)).data.token;
  const a = await (await api()).post('/api/v1/auth/invitations/accept', {
    data: { token: invite, password, clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' },
  });
  if (a.status() >= 300) throw new Error(`accept invitation ${tag}: ${a.status()}`);
  const token = ((await a.json()) as { accessToken: string }).accessToken;
  return { id: r.json.id as string, email: e, password, mobile, name, token };
}

// ---------------------------------------------------------------- projects through the API (seeding) ---------------
export interface Seeded { projectId: string; designId: string; implId?: string; reference: string; title: string }
/** Active project of the client with a design service (and optionally an implementation waiting for it). Submitted. */
export async function seedProject(c: Client, tag: string, withImpl = false): Promise<Seeded> {
  const look = async (type: string) => (await req('GET', `/api/v1/lookups/${type}`, c.token)).json as { id: string }[];
  const cat = await activeServices();
  const design = cat.find((s) => s.type === 'Design')!;
  const impl = cat.find((s) => s.type === 'Implementation')!;
  const title = `QA P5M3 ${tag} ${RUN}${++seq}`;
  const p = must(await req('POST', '/api/v1/projects', c.token, {
    title, propertyTypeId: (await look('property-types'))[0].id, cityId: (await cityIds())[0],
    totalAreaM2: 120, floors: 1, requirements: 'QA requirements for the browser checks.',
  }), 'create project');
  const projectId = p.json.id as string;
  const d = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: design.id, note: 'QA design note' }, true), 'add design');
  let implId: string | undefined;
  if (withImpl) {
    const i = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: impl.id, linkedDesignServiceId: d.json.id }, true), 'add implementation');
    implId = i.json.id as string;
  }
  const s = must(await req('POST', `/api/v1/projects/${projectId}/submit`, c.token, undefined, true), 'submit project');
  return { projectId, designId: d.json.id as string, implId, reference: (s.json.reference ?? p.json.reference) as string, title };
}
export async function serviceOf(token: string, id: string): Promise<{ id: string; status: string; version: number | string }> {
  return must(await req('GET', `/api/v1/services/${id}`, token), 'get service').json;
}
/** Admin action through the API (seeding or a stale-page check). */
export async function adminAction(id: string, action: string, body: Record<string, unknown> = {}): Promise<ApiResult> {
  const tok = await adminToken();
  const svc = await serviceOf(tok, id);
  return req('POST', `/api/v1/services/${id}/actions/${action}`, tok, { version: svc.version, ...body }, true);
}
export const assignTo = async (serviceId: string, freelancerId: string): Promise<ApiResult> => must(await adminAction(serviceId, 'assign', { freelancerId }), 'assign');

/** Opens a signed-in page for a client or freelancer: the refresh cookie is set through the web origin. */
export async function signInPage(page: import('@playwright/test').Page, p: Person): Promise<void> {
  const r = await page.request.post('/api/v1/auth/login/email', { data: { email: p.email, password: p.password, clientType: 'web' } });
  expect(r.status()).toBe(200);
}
/** Button by exact text of any locale key (all groups merged). Replaces support.ts `button`, which reads common.json only. */
export const button = (page: import('@playwright/test').Page, lng: Lang, k: string, vars?: Record<string, string | number>): import('@playwright/test').Locator =>
  page.getByRole('button', { name: t(lng, k, vars), exact: true });
/** Text of the whole page body (for privacy assertions). */
export const bodyText = (page: import('@playwright/test').Page): Promise<string> => page.locator('body').innerText();
