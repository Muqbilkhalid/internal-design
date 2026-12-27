#!/usr/bin/env node
// B5 M3 t3: seeds qa-p8m3-load-* accounts and data on STAGING (http://localhost:5300) for the k6 scripts.
// Writes accounts + tokens to a file OUTSIDE the repo (default %TEMP%\qa-p8m3-load.json). Nothing secret is stored in the repo.
// Env: QA_ADMIN_PASSWORD (or leave empty: set through DbTool like scripts/smoke.ps1), QA_ADMIN_EMAIL (default admin@dsr.local),
//      QA_LOAD_CLIENTS (default 5), QA_PROJECTS (projects per client, default 4), QA_LOAD_OUT.
// Usage: node tests/load/seed.mjs
import { readdirSync, readFileSync, writeFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import crypto from 'node:crypto';

const API = 'http://localhost:5300';
const ADMIN_EMAIL = process.env.QA_ADMIN_EMAIL || 'admin@dsr.local';
let ADMIN_PW = process.env.QA_ADMIN_PASSWORD;
const OUTBOX = join(process.env.LOCALAPPDATA || '', 'Platform', 'dev-outbox');
const OUT = process.env.QA_LOAD_OUT || join(process.env.TEMP || '.', 'qa-p8m4-load.json');
const NC = +(process.env.QA_LOAD_CLIENTS || 5), NP = +(process.env.QA_PROJECTS || 4);
const RUN = Date.now().toString(36);
const PFX = process.env.QA_PREFIX || 'qa-p8m4'; // test-data prefix (p8 M3 used qa-p8m3)
const pw = () => 'Qa!' + crypto.randomBytes(12).toString('base64url') + 'aZ9';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function api(method, path, { token, json } = {}) {
  const h = {}; if (token) h.Authorization = `Bearer ${token}`; if (json !== undefined) h['Content-Type'] = 'application/json';
  const r = await fetch(API + path, { method, headers: h, body: json !== undefined ? JSON.stringify(json) : undefined });
  const text = await r.text(); let body = null; try { body = JSON.parse(text); } catch { /* */ }
  return { status: r.status, body, text };
}
async function outboxMail(to, template, since) {
  for (let i = 0; i < 40; i++) {
    let files = []; try { files = readdirSync(join(OUTBOX, 'email')).filter((f) => f.endsWith(`-${to}.json`) && statSync(join(OUTBOX, 'email', f)).mtimeMs >= since).sort().reverse(); } catch { /* */ }
    for (const f of files) { const m = JSON.parse(readFileSync(join(OUTBOX, 'email', f), 'utf8').replace(/^﻿/, '')); if ((m.Template ?? m.template) === template) return m.Data ?? m.data; }
    await sleep(400);
  }
  return null;
}
async function client(i) {
  const email = `${PFX}-load-${RUN}-c${i}@dsr.local`, password = pw();
  const r = await api('POST', '/api/v1/auth/register/email', { json: { fullName: `QA P8M3 load c${i}`, email, password, preferredLanguage: 'EN', clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false } });
  if (r.status !== 201) throw new Error(`register ${r.status} ${r.text.slice(0, 150)}`);
  const l = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType: 'mobile' } });
  return { email, password, token: l.body.accessToken, clientType: 'mobile', projects: [] };
}
async function main() {
  if (!ADMIN_PW) {
    ADMIN_PW = pw();
    const tool = join(import.meta.dirname, '..', '..', 'src', 'api', 'tools', 'Platform.DbTool');
    const r = spawnSync('dotnet', ['run', '--project', tool, '--', 'set-password', '--email', ADMIN_EMAIL], { env: { ...process.env, DSR_SECRETS_ID: 'dsr-platform-api-staging', DSR_NEW_PASSWORD: ADMIN_PW }, encoding: 'utf8' });
    if (!/Password updated/.test(r.stdout + r.stderr)) throw new Error('DbTool set-password failed; set QA_ADMIN_PASSWORD');
  }
  let since = Date.now() - 2000;
  const al = await api('POST', '/api/v1/auth/login/email', { json: { email: ADMIN_EMAIL, password: ADMIN_PW, clientType: 'web' } });
  let adminToken = al.body.accessToken;
  if (al.body.mfaRequired) {
    const d = await outboxMail(ADMIN_EMAIL, 'admin-mfa', since); if (!d) throw new Error('no admin-mfa mail');
    adminToken = (await api('POST', '/api/v1/auth/mfa/verify', { json: { mfaToken: al.body.mfaToken, code: d.code } })).body.accessToken;
  }
  const cat = (await api('GET', '/api/v1/catalog/services')).body;
  const design = cat.find((c) => (c.type ?? '').toLowerCase() === 'design');
  const city = (await api('GET', '/api/v1/lookups/cities')).body[0], pt = (await api('GET', '/api/v1/lookups/property-types')).body[0];
  // freelancer
  const fe = `${PFX}-load-${RUN}-f1@dsr.local`, fpw = pw(); since = Date.now() - 2000;
  const c = await api('POST', '/api/v1/admin/freelancers', { token: adminToken, json: { fullName: 'QA P8M3 load f1', email: fe, mobile: '+9665' + Math.floor(10000000 + Math.random() * 89999999), preferredLanguage: 'EN', cityIds: [city.id], workRoles: ['Designer'], serviceIds: [design.id] } });
  if (c.status !== 201) throw new Error(`freelancer ${c.status} ${c.text.slice(0, 150)}`);
  const inv = await outboxMail(fe, 'invitation', since);
  await api('POST', '/api/v1/auth/invitations/accept', { json: { token: inv.token, password: fpw, clientType: 'web', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' } });
  const fl = await api('POST', '/api/v1/auth/login/email', { json: { email: fe, password: fpw, clientType: 'web' } });
  const freelancer = { email: fe, password: fpw, token: fl.body.accessToken, clientType: 'web', id: c.body.id };
  // clients with projects; every project's service is assigned to the freelancer and accepted, so the chat is usable by both sides
  const clients = [];
  for (let i = 0; i < NC; i++) {
    const cl = await client(i);
    for (let k = 0; k < NP; k++) {
      const p = await api('POST', '/api/v1/projects', { token: cl.token, json: { title: `${PFX}-load project ${i}-${k}`, propertyTypeId: pt.id, cityId: city.id, totalAreaM2: 120, requirements: `${PFX} load test`, spaces: [], styleIds: [] } });
      const s = await api('POST', `/api/v1/projects/${p.body.id}/services`, { token: cl.token, json: { catalogServiceId: design.id, note: PFX } });
      await api('POST', `/api/v1/projects/${p.body.id}/submit`, { token: cl.token, json: {} });
      const full = await api('GET', `/api/v1/projects/${p.body.id}`, { token: cl.token });
      const sid = full.body.services?.[0]?.id ?? s.body.id;
      await api('POST', `/api/v1/services/${sid}/actions/assign`, { token: adminToken, json: { freelancerId: freelancer.id, reason: PFX } });
      await api('POST', `/api/v1/services/${sid}/actions/accept`, { token: freelancer.token, json: {} });
      await api('POST', `/api/v1/projects/${p.body.id}/messages`, { token: cl.token, json: { body: `${PFX} first message`, fileIds: [] } });
      cl.projects.push(p.body.id);
    }
    clients.push(cl);
  }
  writeFileSync(OUT, JSON.stringify({ api: API, admin: { email: ADMIN_EMAIL, token: adminToken }, freelancer, clients, created: new Date().toISOString() }));
  console.log(`seeded ${clients.length} clients x ${NP} projects, 1 freelancer -> ${OUT} (outside the repo; delete after the run)`);
}
main().catch((e) => { console.error(e.message); process.exit(1); });
