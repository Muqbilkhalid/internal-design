// UAT dry run t8: step recorder and qa-p8m6- test data (API seeding; the checks themselves go through the screens).
import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import type { Page } from '@playwright/test';
import { activeServices, api, cityIds, e164, outbox, qaMobile, qaPassword, registerVerified } from '../support';
import { adminToken, must, req } from '../b2-support';
import type { ApiResult } from '../support';
import { OUT, type Lang } from './uat-support';

export interface Row { id: string; result: 'PASS' | 'FAIL' | 'NOT RUN'; note: string }
export class Recorder {
  rows: Row[] = [];
  constructor(private page: Page, private group: string, private lng: Lang) {}
  /** Runs one script step; an error marks FAIL with the first lines of the message and a screenshot. */
  async check(id: string, fn: () => Promise<string | void>): Promise<void> {
    try { const note = await fn(); this.rows.push({ id, result: 'PASS', note: note ?? '' }); } catch (e) {
      const msg = String((e as Error).message ?? e).split('\n').filter((l) => l.trim()).slice(0, 3).join(' ').slice(0, 300);
      this.rows.push({ id, result: 'FAIL', note: msg });
      mkdirSync(path.join(OUT, this.group), { recursive: true });
      await this.page.screenshot({ path: path.join(OUT, this.group, `FAIL-${id.replace(/\W+/g, '_')}-${this.lng}.png`) }).catch(() => undefined);
    }
  }
  skip(id: string, note: string): void { this.rows.push({ id, result: 'NOT RUN', note }); }
  save(): void { mkdirSync(OUT, { recursive: true }); writeFileSync(path.join(OUT, `results-${this.group}-${this.lng}.json`), JSON.stringify(this.rows, null, 1)); }
}

const RUN = Date.now().toString(36).slice(-5);
let seq = 0;
export const qaEmail = (tag: string): string => `qa-p8m6-${tag}-${RUN}-${++seq}@dsr.local`;
const consents = { acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' };

export interface QaPerson { id: string; email: string; password: string; name: string; token: string }
export async function qaClient(tag: string, lng: Lang): Promise<QaPerson> {
  const email = qaEmail(tag), password = qaPassword(), name = `qa-p8m6 client ${tag} ${RUN}`;
  const token = await registerVerified({ fullName: name, email, password, preferredLanguage: lng.toUpperCase(), clientType: 'mobile', ...consents, marketingOptIn: false });
  const me = await req('GET', '/api/v1/me', token);
  return { id: me.json.id as string, email, password, name, token };
}
export async function qaFreelancer(tag: string, lng: Lang, implementer = false): Promise<QaPerson> {
  const email = qaEmail(tag), password = qaPassword(), name = `qa-p8m6 freelancer ${tag} ${RUN}`; // unique: a same-named older user would be picked by the select
  const cat = await activeServices();
  const since = Date.now();
  const r = must(await req('POST', '/api/v1/admin/freelancers', await adminToken(), {
    fullName: name, email, mobile: e164(qaMobile()), preferredLanguage: lng.toUpperCase(), bio: 'qa-p8m6',
    cityIds: (await cityIds()).slice(0, 2), workRoles: implementer ? ['Designer', 'Implementer'] : ['Designer'],
    serviceIds: cat.filter((s) => implementer || s.type === 'Design').map((s) => s.id),
  }), `create freelancer ${tag}`);
  const invite = (await outbox(email, 'invitation', since)).data.token;
  const a = await (await api()).post('/api/v1/auth/invitations/accept', { data: { token: invite, password, clientType: 'mobile', ...consents } });
  if (a.status() >= 300) throw new Error(`accept invitation ${tag}: ${a.status()}`);
  return { id: r.json.id as string, email, password, name, token: ((await a.json()) as { accessToken: string }).accessToken };
}
export interface QaProject { projectId: string; designId: string; implId?: string; reference: string; title: string }
export async function qaProject(c: QaPerson, tag: string, withImpl = false): Promise<QaProject> {
  const look = async (type: string) => (await req('GET', `/api/v1/lookups/${type}`, c.token)).json as { id: string }[];
  const cat = await activeServices();
  const design = cat.find((s) => s.code === 'D-01') ?? cat.find((s) => s.type === 'Design')!, impl = cat.find((s) => s.code === 'I-01') ?? cat.find((s) => s.type === 'Implementation')!;
  const title = `qa-p8m6 ${tag} ${RUN}${++seq}`;
  const p = must(await req('POST', '/api/v1/projects', c.token, { title, propertyTypeId: (await look('property-types'))[0].id, cityId: (await cityIds())[0], totalAreaM2: 120, floors: 1, requirements: 'qa-p8m6 requirements for the UAT dry run.' }), 'create project');
  const projectId = p.json.id as string;
  const d = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: design.id, note: 'qa-p8m6' }, true), 'add design');
  let implId: string | undefined;
  if (withImpl) implId = must(await req('POST', `/api/v1/projects/${projectId}/services`, c.token, { catalogServiceId: impl.id, linkedDesignServiceId: d.json.id }, true), 'add impl').json.id as string;
  const s = must(await req('POST', `/api/v1/projects/${projectId}/submit`, c.token, undefined, true), 'submit');
  return { projectId, designId: d.json.id as string, implId, reference: (s.json.reference ?? p.json.reference) as string, title };
}
/** Service action as a given person (freelancer accept/decline, client accept-delivery ...). */
export async function act(token: string, serviceId: string, action: string, body: Record<string, unknown> = {}): Promise<ApiResult> {
  const svc = (await req('GET', `/api/v1/services/${serviceId}`, token)).json as { version: number | string };
  return req('POST', `/api/v1/services/${serviceId}/actions/${action}`, token, { version: svc.version, ...body }, true);
}
