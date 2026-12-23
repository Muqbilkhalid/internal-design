// Helpers for the B3 (p6 M3) browser checks: delivery, revision, hand-over, rating. Builds on b2-support.ts.
// Seeding goes through the API with Idempotency-Keys; accounts are `qa-p6m3-<tag>-<run>-<n>@dsr.local` (the client removes
// them before go-live). No secrets: random passwords stay in memory (see scripts/e2e.mjs).
import { readFileSync } from 'node:fs';
import path from 'node:path';
import type { Locator, Page } from '@playwright/test';
import { activeServices, adminToken, api, cityIds, e164, outbox, qaMobile, qaPassword, serviceList, nameOf } from './b2-support';
import type { ApiResult, Client, Freelancer, Lang } from './b2-support';
import { expect, key, must, req, serviceOf } from './b2-support';

export * from './b2-support';
export { nameOf, serviceList };

// ---------------------------------------------------------------- texts: all locale groups, B3 ones included -------
const GROUPS = ['common', 'b2', 'detail', 'queue', 'freelancer', 'delivery', 'clientDelivery', 'adminDelivery'];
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
/** Text of any locale key (all groups merged, B3 included), `{{name}}` filled in. Western digits, as the app shows them. */
export function t(lng: Lang, k: string, vars: Record<string, string | number> = {}): string {
  let node: unknown = merged[lng];
  for (const part of k.split('.')) node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== 'string') throw new Error(`Missing locale key ${lng}:${k}`);
  return node.replace(/\{\{(\w+)\}\}/g, (_, n: string) => String(vars[n] ?? ''));
}
/** Button by exact text of any locale key. */
export const button = (page: Page, lng: Lang, k: string, vars?: Record<string, string | number>): Locator =>
  page.getByRole('button', { name: t(lng, k, vars), exact: true });

export const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64');
export const png = (name: string): { name: string; mimeType: string; buffer: Buffer } => ({ name, mimeType: 'image/png', buffer: PNG });

// ---------------------------------------------------------------- people (qa-p6m3-) ---------------------------------
let seq = 0;
const RUN = Date.now().toString(36).slice(-5);
const email = (tag: string): string => `qa-p6m3-${tag}-${RUN}-${++seq}@dsr.local`;

export async function newClient3(tag: string, lng: Lang): Promise<Client> {
  const e = email(tag), password = qaPassword(), name = `QA P6M3 ${tag}`;
  const r = await (await api()).post('/api/v1/auth/register/email', {
    data: { fullName: name, email: e, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false },
  });
  if (r.status() !== 201) throw new Error(`register ${tag}: ${r.status()}`);
  const token = ((await r.json()) as { accessToken: string }).accessToken;
  const me = await req('GET', '/api/v1/me', token);
  return { id: me.json.id as string, email: e, password, name, token };
}

/** Freelancer with the Designer and Implementer roles (so design hand-over goes to them) or Designer only. */
export async function newFreelancer3(tag: string, lng: Lang, implementer = true): Promise<Freelancer> {
  const e = email(tag), mobile = qaMobile(), password = qaPassword(), name = `Qa6m3 ${tag}${RUN}${seq}`;
  const cat = await activeServices();
  const since = Date.now();
  const r = must(await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: name, email: e, mobile: e164(mobile), preferredLanguage: lng.toUpperCase(), bio: 'QA bio',
    cityIds: (await cityIds()).slice(0, 1),
    workRoles: implementer ? ['Designer', 'Implementer'] : ['Designer'],
    serviceIds: cat.filter((s) => s.type === 'Design' || implementer).map((s) => s.id),
  }), `create freelancer ${tag}`);
  const invite = (await outbox(e, 'invitation', since)).data.token;
  const a = await (await api()).post('/api/v1/auth/invitations/accept', {
    data: { token: invite, password, clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' },
  });
  if (a.status() >= 300) throw new Error(`accept invitation ${tag}: ${a.status()}`);
  const token = ((await a.json()) as { accessToken: string }).accessToken;
  return { id: r.json.id as string, email: e, password, mobile, name, token };
}

// ---------------------------------------------------------------- projects ------------------------------------------
export interface Pair { designId: string; implId: string; designName: string; implName: string }
export interface SeededPairs { projectId: string; title: string; pairs: Pair[] }

/** Submitted project with `n` design services, each with an implementation waiting for it (different catalog entries). */
export async function seedPairs(c: Client, tag: string, n: number, lng: Lang): Promise<SeededPairs> {
  const look = async (type: string) => (await req('GET', `/api/v1/lookups/${type}`, c.token)).json as { id: string }[];
  const cat = await serviceList();
  const designs = cat.filter((s) => s.type === 'Design'), impls = cat.filter((s) => s.type === 'Implementation');
  if (designs.length < n || impls.length < n) throw new Error('catalog has too few active services');
  const title = `QA P6M3 ${tag} ${RUN}${++seq}`;
  const p = must(await req('POST', '/api/v1/projects', c.token, {
    title, propertyTypeId: (await look('property-types'))[0].id, cityId: (await cityIds())[0],
    totalAreaM2: 120, floors: 1, requirements: 'QA requirements for the browser checks.',
  }), 'create project');
  const projectId = p.json.id as string;
  const pairs: Pair[] = [];
  for (let i = 0; i < n; i++) {
    const d = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: designs[i].id, note: 'QA design note' }, true), 'add design');
    const m = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: impls[i].id, linkedDesignServiceId: d.json.id }, true), 'add implementation');
    pairs.push({ designId: d.json.id as string, implId: m.json.id as string, designName: nameOf(designs[i], lng), implName: nameOf(impls[i], lng) });
  }
  must(await req('POST', `/api/v1/projects/${projectId}/submit`, c.token, undefined, true), 'submit project');
  return { projectId, title, pairs };
}

// ---------------------------------------------------------------- workflow through the API --------------------------
/** One service action with the current version and an Idempotency-Key. Returns the raw result (use `must` when it has to work). */
export async function act(token: string, serviceId: string, action: string, body: Record<string, unknown> = {}): Promise<ApiResult> {
  const svc = await serviceOf(token, serviceId);
  return req('POST', `/api/v1/services/${serviceId}/actions/${action}`, token, { version: svc.version, ...body }, true);
}
const ok = async (p: Promise<ApiResult>, what: string): Promise<ApiResult> => must(await p, what);

/** Admin assigns, the freelancer accepts: the service is IN_PROGRESS. */
export async function startWork(f: Freelancer, serviceId: string): Promise<void> {
  const admin = await adminToken();
  await ok(act(admin, serviceId, 'assign', { freelancerId: f.id }), 'assign');
  await ok(act(f.token!, serviceId, 'accept'), 'accept');
}
export async function addLinkItem(f: Freelancer, serviceId: string, title = 'QA link'): Promise<void> {
  must(await req('POST', `/api/v1/services/${serviceId}/deliverables`, f.token!, { url: `https://example.com/${title.replaceAll(' ', '-')}`, title }, true), 'add link');
}
/** A link in the draft round, then Deliver. */
export async function deliverApi(f: Freelancer, serviceId: string, title = 'QA link', note = 'QA delivery note'): Promise<void> {
  await addLinkItem(f, serviceId, title);
  await ok(act(f.token!, serviceId, 'deliver', { note }), 'deliver');
}
export const askApi = (f: Freelancer, id: string, question = 'QA question: which colour do you prefer?'): Promise<ApiResult> => ok(act(f.token!, id, 'ask', { question }), 'ask');
export const replyApi = (c: Client, id: string, text = 'QA answer: the light one'): Promise<ApiResult> => ok(act(c.token, id, 'reply', { text }), 'reply');
export const reviseApi = (c: Client, id: string, reason = 'QA revision: please change the colours'): Promise<ApiResult> => ok(act(c.token, id, 'request-revision', { reason }), 'request revision');
export const acceptApi = (c: Client, id: string): Promise<ApiResult> => ok(act(c.token, id, 'accept-delivery'), 'accept delivery');
export const rateApi = (c: Client, id: string, stars: number, comment: string | null): Promise<ApiResult> =>
  req('POST', `/api/v1/services/${id}/rating`, c.token, { stars, comment }, true).then((r) => must(r, 'rate'));

/** Design in progress -> delivered -> accepted by the client. A freelancer with both roles then gets the hand-over offer. */
export async function finishDesign(c: Client, f: Freelancer, designId: string): Promise<void> {
  await startWork(f, designId);
  await deliverApi(f, designId, 'QA design');
  await acceptApi(c, designId);
}
/** For each pair: finish the design and let the freelancer accept the hand-over offer (waits for the client: PENDING_CLIENT_APPROVAL). */
export async function handoverOffers(c: Client, f: Freelancer, s: SeededPairs): Promise<void> {
  for (const p of s.pairs) {
    await finishDesign(c, f, p.designId);
    await ok(act(f.token!, p.implId, 'accept'), 'accept hand-over offer');
    expect((await serviceOf(c.token, p.implId)).status).toBe('PENDING_CLIENT_APPROVAL');
  }
}
/** Client approves one hand-over through the API: the implementation is IN_PROGRESS. */
export const approveHandoverApi = (c: Client, implId: string): Promise<ApiResult> => ok(act(c.token, implId, 'approve-handover'), 'approve hand-over');

/** Whole flow for one pair up to a COMPLETED implementation (site hand-over accepted), ready to rate. */
export async function completeImplementation(c: Client, f: Freelancer, s: SeededPairs, i = 0): Promise<string> {
  const p = s.pairs[i];
  await finishDesign(c, f, p.designId);
  await ok(act(f.token!, p.implId, 'accept'), 'accept hand-over offer');
  await approveHandoverApi(c, p.implId);
  await deliverApi(f, p.implId, 'QA site hand-over');
  await acceptApi(c, p.implId);
  expect((await serviceOf(c.token, p.implId)).status).toBe('COMPLETED');
  return p.implId;
}

export const workUrl = (id: string): string => `/freelancer/work/${id}`;
export const serviceUrl = (projectId: string, id: string): string => `/client/projects/${projectId}/services/${id}`;
export const handoverUrl = (projectId: string): string => `/client/projects/${projectId}/handover`;
export { expect, key, req, must, serviceOf };
