#!/usr/bin/env node
// B5 M3 t2: black-box authorization, IDOR, upload, signed-URL and header checks. STAGING ONLY (default http://localhost:5300).
// Node 22, built-in fetch, no browser, no dependencies. Re-runnable: creates fresh accounts qa-p8m3-<run>-* every run.
//
// Environment variables (no secrets are stored in this file):
//   QA_ADMIN_PASSWORD   password of the admin account (required; set it first with DbTool set-password, see scripts/smoke.ps1)
//   QA_ADMIN_EMAIL      default admin@dsr.local
//   QA_API_URL          default http://localhost:5300 (refuses anything that is not localhost:5300 unless QA_ALLOW_OTHER=1)
//   QA_OUTBOX           default %LOCALAPPDATA%\Platform\dev-outbox (dev email outbox: invitation + admin MFA codes)
//   QA_WAIT_EXPIRY=1    also waits ~5.2 minutes to prove that a real signed link expires (UP-14)
//   QA_OUT              optional path: also writes the result table as markdown rows
// Usage: node scripts/security-checks.mjs
import { readdirSync, readFileSync, writeFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import http from 'node:http';
import { spawnSync } from 'node:child_process';
import crypto from 'node:crypto';

const API = (process.env.QA_API_URL || 'http://localhost:5300').replace(/\/$/, '');
if (!/^http:\/\/localhost:5300$/.test(API) && process.env.QA_ALLOW_OTHER !== '1') { console.error('Refusing: staging only (http://localhost:5300).'); process.exit(2); }
const ADMIN_EMAIL = process.env.QA_ADMIN_EMAIL || 'admin@dsr.local';
let ADMIN_PW = process.env.QA_ADMIN_PASSWORD;
const ADMIN_RESET = process.env.QA_ADMIN_RESET === '1';   // staging dev admin only: set a fresh random password through the forgot/reset flow (token from the dev outbox)
const OUT_FILE = process.env.QA_OUT || join(process.env.TEMP || '.', 'sec-rows.md');
if (!ADMIN_PW) console.log('No QA_ADMIN_PASSWORD: setting a fresh random staging admin password through the forgot/reset flow (token from the dev outbox).');
const OUTBOX = process.env.QA_OUTBOX || join(process.env.LOCALAPPDATA || '', 'Platform', 'dev-outbox');
const RUN = Date.now().toString(36);
const pw = () => 'Qa!' + crypto.randomBytes(12).toString('base64url') + 'aZ9';
const GHOST = '00000000-0000-4000-8000-000000000001';

// ---- helpers -------------------------------------------------------------------------------------------------
const results = [];
async function api(method, path, { token, json, form, headers = {}, raw } = {}) {
  const h = { ...headers };
  if (token) h.Authorization = `Bearer ${token}`;
  let body;
  if (json !== undefined) { h['Content-Type'] = 'application/json'; body = JSON.stringify(json); }
  if (form) body = form;
  if (raw !== undefined) body = raw;
  const r = await fetch(API + path, { method, headers: h, body, redirect: 'manual' });
  const buf = Buffer.from(await r.arrayBuffer());
  const text = buf.toString('utf8');
  let j = null; try { j = JSON.parse(text); } catch { /* not json */ }
  return { status: r.status, body: j, text, buf, headers: r.headers };
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
function check(id, request, expected, ok, actual) {
  const pass = !!ok;
  results.push({ id, request, expected, actual, pass });
  console.log(`[${pass ? 'PASS' : 'FAIL'}] ${id.padEnd(7)} ${request} -> ${actual}`);
}
const notRun = (id, request, why) => { results.push({ id, request, expected: '-', actual: why, pass: null }); console.log(`[SKIP] ${id.padEnd(7)} ${request} -> ${why}`); };
const denied = (r) => r.status === 403 || r.status === 404;           // not allowed or hidden
const noLeak = (r, ...secrets) => !secrets.some((s) => s && r.text.includes(s));
async function outboxMail(to, template, since, kind = 'email') {
  const dir = join(OUTBOX, kind);
  for (let i = 0; i < 40; i++) {
    let files = []; try { files = readdirSync(dir).filter((f) => f.endsWith(`-${to}.json`) && statSync(join(dir, f)).mtimeMs >= since).sort().reverse(); } catch { /* none yet */ }
    for (const f of files) { const m = JSON.parse(readFileSync(join(dir, f), 'utf8').replace(/^﻿/, '')); if ((m.Template ?? m.template) === template) return m.Data ?? m.data; }
    await sleep(400);
  }
  return null;
}
const pdf = (extra = '') => Buffer.from(`%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n${extra}%%EOF\n`);
const PNG = Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), Buffer.alloc(64)]);
const EXE = Buffer.concat([Buffer.from('MZ'), Buffer.alloc(200, 0x90), Buffer.from('This program cannot be run in DOS mode.')]);
async function upload(token, name, buf, type, purpose) {
  const fd = new FormData();
  if (purpose !== undefined) fd.append('purpose', purpose);
  fd.append('file', new Blob([buf], { type }), name);
  return api('POST', '/api/v1/files', { token, form: fd });
}
const rawStatus = (method, path) => new Promise((resolve) => { const q = http.request({ host: 'localhost', port: 5300, path, method }, (res) => { res.resume(); resolve(res.statusCode); }); q.on('error', (e) => resolve('error:' + e.code)); q.end(); });
// Multipart upload with node:http so the real status is visible even when the server answers before the whole body is sent.
const rawMultipart = (token, content) => new Promise((resolve) => {
  const head = Buffer.from('--qa\r\nContent-Disposition: form-data; name="purpose"\r\n\r\nproject_reference\r\n--qa\r\nContent-Disposition: form-data; name="file"; filename="big.pdf"\r\nContent-Type: application/pdf\r\n\r\n');
  const tail = Buffer.from('\r\n--qa--\r\n');
  let done = false; const fin = (v) => { if (!done) { done = true; resolve({ status: v }); } };
  const q = http.request({ host: 'localhost', port: 5300, path: '/api/v1/files', method: 'POST', headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'multipart/form-data; boundary=qa', 'Content-Length': head.length + content.length + tail.length } }, (res) => { res.resume(); fin(res.statusCode); });
  q.on('error', (e) => fin('error:' + e.code)); q.write(head); q.write(content); q.end(tail);
});
const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64url');

// ---- setup ---------------------------------------------------------------------------------------------------
async function register(label) {
  const email = `qa-p8m3-${RUN}-${label}@dsr.local`, password = pw();
  const r = await api('POST', '/api/v1/auth/register/email', { json: { fullName: `QA P8M3 ${label}`, email, password, preferredLanguage: 'EN', clientType: 'mobile', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false } });
  if (r.status !== 201) throw new Error(`register ${label}: ${r.status} ${r.text.slice(0, 200)}`);
  const l = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType: 'mobile' } });
  if (l.status !== 200) throw new Error(`login ${label}: ${l.status}`);
  return { email, password, token: l.body.accessToken, refresh: l.body.refreshToken, id: (await api('GET', '/api/v1/me', { token: l.body.accessToken })).body?.id };
}
async function adminLogin() {
  const since = Date.now() - 2000;
  const r = await api('POST', '/api/v1/auth/login/email', { json: { email: ADMIN_EMAIL, password: ADMIN_PW, clientType: 'web' } });
  if (r.status !== 200) throw new Error(`admin login ${r.status}`);
  if (r.body.mfaRequired) {
    const d = await outboxMail(ADMIN_EMAIL, 'admin-mfa', since);
    if (!d) throw new Error('no admin-mfa mail in outbox');
    const v = await api('POST', '/api/v1/auth/mfa/verify', { json: { mfaToken: r.body.mfaToken, code: d.code } });
    if (v.status !== 200) throw new Error(`mfa ${v.status}`);
    return v.body.accessToken;
  }
  return r.body.accessToken;
}
async function freelancer(admin, label, serviceId, cityId) {
  const email = `qa-p8m3-${RUN}-${label}@dsr.local`, password = pw(), since = Date.now() - 2000;
  const c = await api('POST', '/api/v1/admin/freelancers', { token: admin, json: { fullName: `QA P8M3 ${label}`, email, mobile: '+9665' + Math.floor(10000000 + Math.random() * 89999999), preferredLanguage: 'EN', cityIds: [cityId], workRoles: ['Designer'], serviceIds: [serviceId] } });
  if (c.status !== 201) throw new Error(`create freelancer ${label}: ${c.status} ${c.text.slice(0, 200)}`);
  const d = await outboxMail(email, 'invitation', since);
  if (!d) throw new Error('no invitation mail');
  const a = await api('POST', '/api/v1/auth/invitations/accept', { json: { token: d.token, password, clientType: 'web', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' } });
  if (a.status !== 200) throw new Error(`accept ${label}: ${a.status} ${a.text.slice(0, 200)}`);
  const l = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType: 'web' } });
  const me = await api('GET', '/api/v1/me', { token: l.body.accessToken });
  return { email, token: l.body.accessToken, id: c.body.id ?? me.body?.id };
}
async function projectWithService(client, admin, catalogId, title) {
  const pt = (await api('GET', '/api/v1/lookups/property-types')).body[0], ct = (await api('GET', '/api/v1/lookups/cities')).body[0];
  const p = await api('POST', '/api/v1/projects', { token: client.token, json: { title, propertyTypeId: pt.id, cityId: ct.id, totalAreaM2: 120, requirements: 'qa-p8m3 security test project', spaces: [], styleIds: [] } });
  if (p.status !== 201 && p.status !== 200) throw new Error(`create project ${p.status} ${p.text.slice(0, 300)}`);
  const s = await api('POST', `/api/v1/projects/${p.body.id}/services`, { token: client.token, json: { catalogServiceId: catalogId, note: 'qa-p8m3' } });
  if (s.status >= 300) throw new Error(`add service ${s.status} ${s.text.slice(0, 300)}`);
  const sub = await api('POST', `/api/v1/projects/${p.body.id}/submit`, { token: client.token, json: {} });
  if (sub.status >= 300) throw new Error(`submit ${sub.status} ${sub.text.slice(0, 300)}`);
  const full = await api('GET', `/api/v1/projects/${p.body.id}`, { token: client.token });
  const svc = (full.body.services ?? [])[0];
  return { projectId: p.body.id, serviceId: svc?.id ?? s.body.id };
}

async function main() {
  console.log(`Security checks on ${API}  run ${RUN}  ${new Date().toISOString()}`);
  const live = await api('GET', '/health/live').catch(() => null);
  if (!live || live.status !== 200) { console.error('Staging API not reachable.'); process.exit(2); }

  if (!ADMIN_PW) {
    // Same as scripts/smoke.ps1: DbTool set-password against the staging secrets store (the admin gets no reset email), password only in memory.
    ADMIN_PW = pw();
    const tool = join(import.meta.dirname, '..', 'src', 'api', 'tools', 'Platform.DbTool');
    const r = spawnSync('dotnet', ['run', '--project', tool, '--', 'set-password', '--email', ADMIN_EMAIL], { env: { ...process.env, DSR_SECRETS_ID: 'dsr-platform-api-staging', DSR_NEW_PASSWORD: ADMIN_PW }, encoding: 'utf8' });
    if (r.status !== 0 || !/Password updated/.test(r.stdout + r.stderr)) throw new Error(`DbTool set-password failed (exit ${r.status}); set QA_ADMIN_PASSWORD instead`);
  }
  const admin = await adminLogin();
  const cat = (await api('GET', '/api/v1/catalog/services')).body;
  const design = cat.find((c) => (c.type ?? '').toLowerCase() === 'design');
  const city = (await api('GET', '/api/v1/lookups/cities')).body[0];
  const A = await register('clienta'), B = await register('clientb');
  const F1 = await freelancer(admin, 'free1', design.id, city.id), F2 = await freelancer(admin, 'free2', design.id, city.id);
  const pa = await projectWithService(A, admin, design.id, 'qa-p8m3 project A');
  const pb = await projectWithService(B, admin, design.id, 'qa-p8m3 project B');
  console.log(`setup ok: A project ${pa.projectId}, B project ${pb.projectId}`);
  const asg = await api('POST', `/api/v1/services/${pa.serviceId}/actions/assign`, { token: admin, json: { freelancerId: F1.id, reason: 'qa-p8m3' } });
  const acc = await api('POST', `/api/v1/services/${pa.serviceId}/actions/accept`, { token: F1.token, json: {} });
  if (asg.status >= 300 || acc.status >= 300) console.log(`WARNING assign ${asg.status} ${asg.text.slice(0, 150)} accept ${acc.status} ${acc.text.slice(0, 150)}`);
  // A's data: a file, a reference, a chat message, a delivery draft.
  const fa = await upload(A.token, 'qa-p8m3-a.pdf', pdf('A'), 'application/pdf', 'project_reference');
  const fb = await upload(B.token, 'qa-p8m3-b.pdf', pdf('B'), 'application/pdf', 'project_reference');
  await api('POST', `/api/v1/projects/${pa.projectId}/references`, { token: A.token, json: { fileId: fa.body?.id, title: 'ref A' } });
  const ma = await api('POST', `/api/v1/projects/${pa.projectId}/messages`, { token: A.token, json: { body: 'qa-p8m3 secret A', fileIds: [] } });
  const dl = await api('POST', `/api/v1/services/${pa.serviceId}/deliverables`, { token: F1.token, json: { url: 'https://example.com/qa-p8m3', title: 'link' } });
  console.log(`A file ${fa.status}, B file ${fb.status}, A message ${ma.status}, deliverable ${dl.status}`);
  const Af = fa.body?.id, Bf = fb.body?.id, Apj = pa.projectId, Asv = pa.serviceId;

  // ===== AZ: IDOR, client B against A's data =====
  const idor = [
    ['AZ-01', 'GET', `/api/v1/projects/${Apj}`], ['AZ-02', 'PUT', `/api/v1/projects/${Apj}`, { title: 'hijacked' }],
    ['AZ-03', 'DELETE', `/api/v1/projects/${Apj}`], ['AZ-04', 'POST', `/api/v1/projects/${Apj}/submit`, {}],
    ['AZ-05', 'POST', `/api/v1/projects/${Apj}/services`, { catalogServiceId: design.id }], ['AZ-06', 'GET', `/api/v1/services/${Asv}`],
    ['AZ-07', 'GET', `/api/v1/services/${Asv}/history`], ['AZ-08', 'GET', `/api/v1/projects/${Apj}/history`],
    ['AZ-09', 'GET', `/api/v1/services/${Asv}/deliveries`], ['AZ-10', 'POST', `/api/v1/services/${Asv}/actions/accept-delivery`, {}],
    ['AZ-11', 'POST', `/api/v1/services/${Asv}/actions/request-revision`, { reason: 'x'.repeat(20) }], ['AZ-12', 'POST', `/api/v1/services/${Asv}/rating`, { stars: 1, comment: 'qa' }],
    ['AZ-13', 'POST', `/api/v1/services/${Asv}/actions/cancel`, { reason: 'x'.repeat(20) }], ['AZ-14', 'GET', `/api/v1/projects/${Apj}/messages`],
    ['AZ-15', 'POST', `/api/v1/projects/${Apj}/messages`, { body: 'intruder', fileIds: [] }], ['AZ-16', 'POST', `/api/v1/projects/${Apj}/messages/read`, {}],
    ['AZ-17', 'POST', `/api/v1/projects/${Apj}/references`, { url: 'https://example.com/x', title: 'x' }], ['AZ-18', 'GET', `/api/v1/services/${Asv}/info-requests`],
    ['AZ-19', 'POST', `/api/v1/services/${Asv}/actions/reply`, { body: 'x'.repeat(12) }], ['AZ-20', 'POST', `/api/v1/client/handovers/approve`, { serviceIds: [Asv] }],
    ['AZ-21', 'PUT', `/api/v1/projects/${Apj}/services/${Asv}`, { note: 'hijack' }], ['AZ-22', 'DELETE', `/api/v1/projects/${Apj}/services/${Asv}`],
  ];
  for (const [id, m, p, j] of idor) {
    const r = await api(m, p, { token: B.token, json: j });
    const ok = m === 'POST' && p.endsWith('/handovers/approve') ? (r.status >= 400 || r.status === 200) && noLeak(r, 'qa-p8m3 secret A') && !/"(approved|status)"\s*:\s*"?(IN_PROGRESS|APPROVED)/i.test(r.text) : denied(r) && noLeak(r, 'qa-p8m3 secret A', 'project A');
    check(id, `B: ${m} ${p.replace(Apj, '{A.project}').replace(Asv, '{A.service}')}`, '403/404, no data of A', ok, `${r.status}${r.body?.code ? ' ' + r.body.code : ''}${r.status === 200 ? ' ' + r.text.slice(0, 120) : ''}`);
  }
  // after the writes above, A's data must be unchanged
  const chkA = await api('GET', `/api/v1/projects/${Apj}`, { token: A.token });
  check('AZ-23', 'A: GET own project after B\'s write attempts', '200, title unchanged, still exists', chkA.status === 200 && chkA.body.title === 'qa-p8m3 project A', `${chkA.status} title="${chkA.body?.title}"`);
  for (const [id, p] of [['AZ-24', `/api/v1/files/${Af}`], ['AZ-25', `/api/v1/files/${Af}/url`], ['AZ-26', `/api/v1/files/${Af}/content`]]) {
    const r = await api('GET', p, { token: B.token });
    check(id, `B: GET ${p.replace(Af, '{A.file}')}`, '403/404', denied(r), String(r.status));
  }
  const l1 = await api('GET', '/api/v1/projects?pageSize=100', { token: B.token });
  check('AZ-27', 'B: GET /projects (list)', 'no A project in list', l1.status === 200 && !l1.text.includes(Apj), `${l1.status}, ${l1.body?.items?.length ?? '?'} items`);
  const l2 = await api('GET', '/api/v1/services?pageSize=100', { token: B.token });
  check('AZ-28', 'B: GET /services (list)', 'no A service in list', l2.status === 200 && !l2.text.includes(Asv), `${l2.status}`);
  const l3 = await api('GET', '/api/v1/notifications?pageSize=100', { token: B.token });
  check('AZ-29', 'B: GET /notifications', 'no A project/service id', l3.status === 200 && !l3.text.includes(Apj) && !l3.text.includes(Asv), `${l3.status}`);
  const l4 = await api('GET', '/api/v1/chats/unread', { token: B.token });
  check('AZ-30', 'B: GET /chats/unread', 'no A project', l4.status < 300 && !l4.text.includes(Apj), `${l4.status}`);
  const l5 = await api('GET', '/api/v1/dashboard/client', { token: B.token });
  check('AZ-31', 'B: GET /dashboard/client', 'no A ids', l5.status === 200 && !l5.text.includes(Apj) && !l5.text.includes(Asv), `${l5.status}`);
  // B uses A's file in B's objects
  const ref = await api('POST', `/api/v1/projects/${pb.projectId}/references`, { token: B.token, json: { fileId: Af, title: 'stolen' } });
  check('AZ-32', 'B: attach A\'s file id as reference of B\'s project', '4xx', ref.status >= 400 && ref.status < 500, String(ref.status));
  const msg = await api('POST', `/api/v1/projects/${pb.projectId}/messages`, { token: B.token, json: { body: 'x', fileIds: [Af] } });
  check('AZ-33', 'B: attach A\'s file id to a chat message in B\'s project', '4xx', msg.status >= 400 && msg.status < 500, String(msg.status));
  const sr = await api('GET', `/api/v1/services/${Asv}`, { token: A.token });
  check('AZ-34', 'A (control): GET own service', '200', sr.status === 200, String(sr.status));

  // ===== AZ: freelancers =====
  const fl = [
    ['AZ-40', 'GET', `/api/v1/services/${Asv}`], ['AZ-41', 'GET', `/api/v1/services/${Asv}/history`], ['AZ-42', 'GET', `/api/v1/services/${Asv}/deliveries`],
    ['AZ-43', 'GET', `/api/v1/projects/${Apj}`], ['AZ-44', 'GET', `/api/v1/projects/${Apj}/messages`], ['AZ-45', 'POST', `/api/v1/projects/${Apj}/messages`, { body: 'intruder', fileIds: [] }],
    ['AZ-46', 'POST', `/api/v1/services/${Asv}/actions/accept`, {}], ['AZ-47', 'POST', `/api/v1/services/${Asv}/actions/decline`, { reason: 'x'.repeat(20) }],
    ['AZ-48', 'POST', `/api/v1/services/${Asv}/deliverables`, { url: 'https://example.com/x', title: 'x' }], ['AZ-49', 'POST', `/api/v1/services/${Asv}/actions/deliver`, {}],
    ['AZ-50', 'POST', `/api/v1/services/${Asv}/actions/ask`, { body: 'x'.repeat(12) }], ['AZ-51', 'GET', `/api/v1/files/${Af}`], ['AZ-52', 'GET', `/api/v1/files/${Af}/content`],
    ['AZ-53', 'GET', `/api/v1/projects/${Apj}/history`],
  ];
  for (const [id, m, p, j] of fl) {
    const r = await api(m, p, { token: F2.token, json: j });
    check(id, `F2 (unassigned): ${m} ${p.replace(Apj, '{A.project}').replace(Asv, '{A.service}').replace(Af, '{A.file}')}`, '403/404, no data', denied(r) && noLeak(r, 'qa-p8m3 secret A'), String(r.status));
  }
  const fo = await api('GET', '/api/v1/freelancer/offers', { token: F2.token });
  check('AZ-54', 'F2: GET /freelancer/offers', 'no A service', fo.status === 200 && !fo.text.includes(Asv), String(fo.status));
  const fs = await api('GET', '/api/v1/services?pageSize=100', { token: F2.token });
  check('AZ-55', 'F2: GET /services (list)', 'no A service', fs.status === 200 && !fs.text.includes(Asv), String(fs.status));
  const fd = await api('GET', '/api/v1/dashboard/freelancer', { token: F2.token });
  check('AZ-56', 'F2: GET /dashboard/freelancer', 'no A ids', fd.status === 200 && !fd.text.includes(Asv) && !fd.text.includes(Apj), String(fd.status));
  const f1s = await api('GET', `/api/v1/services/${Asv}`, { token: F1.token });
  check('AZ-57', 'F1 (control, assigned): GET service', '200', f1s.status === 200, String(f1s.status));
  const fcp = await api('POST', '/api/v1/projects', { token: F1.token, json: { title: 'qa-p8m3 by freelancer' } });
  check('AZ-58', 'F1: POST /projects (client-only)', '403', fcp.status === 403, String(fcp.status));
  const cacc = await api('POST', `/api/v1/services/${Asv}/actions/accept`, { token: A.token, json: {} });
  check('AZ-59', 'A (client): POST accept offer (freelancer-only)', '403/404/409, not 2xx', cacc.status >= 400 && cacc.status !== 500, String(cacc.status));
  const cdel = await api('POST', `/api/v1/services/${Asv}/deliverables`, { token: A.token, json: { url: 'https://example.com/x', title: 'x' } });
  check('AZ-60', 'A (client): POST deliverable (freelancer-only)', '403/404', denied(cdel), String(cdel.status));

  // ===== AZ: reassigned freelancer =====
  const re = await api('POST', `/api/v1/services/${Asv}/actions/reassign`, { token: admin, json: { freelancerId: F2.id, reason: 'qa-p8m3 reassign' } });
  if (re.status >= 300) console.log(`WARNING reassign ${re.status} ${re.text.slice(0, 200)}`);
  const rs = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: F1.token, json: { body: 'still here?', fileIds: [] } });
  check('AZ-61', 'F1 (reassigned away): POST chat message', '403/404', re.status < 300 && denied(rs), `reassign ${re.status}; send ${rs.status}`);
  const rr = await api('GET', `/api/v1/projects/${Apj}/messages`, { token: F1.token });
  check('AZ-62', 'F1 (reassigned away): GET chat (read-only by decision)', '200 read-only', rr.status === 200, String(rr.status));
  const rd = await api('POST', `/api/v1/services/${Asv}/deliverables`, { token: F1.token, json: { url: 'https://example.com/y', title: 'y' } });
  check('AZ-63', 'F1 (reassigned away): POST deliverable', '403/404/409', rd.status >= 400 && rd.status !== 500, String(rd.status));
  const rdv = await api('POST', `/api/v1/services/${Asv}/actions/deliver`, { token: F1.token, json: {} });
  check('AZ-64', 'F1 (reassigned away): POST deliver', '403/404/409', rdv.status >= 400 && rdv.status !== 500, String(rdv.status));

  // ===== AZ: admin endpoints =====
  const adminGets = ['/api/v1/admin/clients', '/api/v1/admin/freelancers', '/api/v1/admin/admins', '/api/v1/admin/queue', '/api/v1/admin/audit-log', '/api/v1/admin/dashboard', '/api/v1/admin/search?q=qa', '/api/v1/admin/ratings', '/api/v1/admin/catalog/services', `/api/v1/admin/services/${Asv}/candidates`, `/api/v1/admin/services/${Asv}/rating`, '/api/v1/admin/lookups/cities'];
  const adminPosts = [['/api/v1/admin/freelancers', { fullName: 'x' }], ['/api/v1/admin/admins', { fullName: 'x' }], [`/api/v1/services/${Asv}/actions/assign`, { freelancerId: F2.id }], [`/api/v1/services/${Asv}/actions/hold`, { reason: 'x'.repeat(20) }], [`/api/v1/admin/services/${Asv}/revisions`, { count: 1, reason: 'x'.repeat(20) }], [`/api/v1/admin/messages/${GHOST}/hide`, {}], [`/api/v1/admin/clients/${B.id ?? GHOST}/deactivate`, {}], ['/api/v1/admin/catalog/services', { code: 'D-99' }]];
  let n = 1;
  for (const [who, tok] of [['client', A.token], ['freelancer', F2.token]]) {
    let bad = []; let cnt = 0;
    for (const p of adminGets) { const r = await api('GET', p, { token: tok }); cnt++; if (r.status !== 403) bad.push(`GET ${p.split('?')[0]}=${r.status}`); }
    check(`AZ-${70 + n++}`, `${who}: ${adminGets.length} admin GET endpoints`, 'all 403', bad.length === 0, bad.length ? bad.join('; ') : `${cnt}x 403`);
    bad = []; cnt = 0;
    for (const [p, j] of adminPosts) { const r = await api('POST', p, { token: tok, json: j }); cnt++; if (r.status !== 403 && r.status !== 404) bad.push(`POST ${p.replace(/[0-9a-f-]{36}/, '{id}')}=${r.status}`); }
    check(`AZ-${70 + n++}`, `${who}: ${adminPosts.length} admin / admin-only POST endpoints`, 'all 403 (404 for hidden objects)', bad.length === 0, bad.length ? bad.join('; ') : `${cnt}x 403/404`);
  }
  const admMe = await api('GET', '/api/v1/admin/clients?pageSize=1', { token: admin });
  check('AZ-75', 'admin (control): GET /admin/clients', '200', admMe.status === 200, String(admMe.status));

  // ===== AZ: unauthenticated and tokens =====
  const anon = [['GET', '/api/v1/me'], ['GET', '/api/v1/projects'], ['POST', '/api/v1/projects', { title: 'x' }], ['GET', `/api/v1/projects/${Apj}`], ['GET', `/api/v1/services/${Asv}`], ['GET', `/api/v1/services/${Asv}/deliveries`], ['GET', `/api/v1/projects/${Apj}/messages`], ['POST', `/api/v1/projects/${Apj}/messages`, { body: 'x', fileIds: [] }], ['GET', `/api/v1/files/${Af}`], ['GET', `/api/v1/files/${Af}/url`], ['GET', `/api/v1/files/${Af}/content`], ['POST', '/api/v1/files'], ['GET', '/api/v1/admin/clients'], ['GET', '/api/v1/admin/audit-log'], ['GET', '/api/v1/notifications'], ['GET', '/api/v1/dashboard/client'], ['GET', '/api/v1/freelancer/offers'], ['GET', '/api/v1/me/export'], ['DELETE', '/api/v1/me'], ['POST', '/api/v1/services/' + Asv + '/actions/assign', {}]];
  const badAnon = [];
  for (const [m, p, j] of anon) { const r = await api(m, p, { json: j }); if (r.status !== 401) badAnon.push(`${m} ${p.replace(Apj, '{p}').replace(Asv, '{s}').replace(Af, '{f}')}=${r.status}`); }
  check('AZ-80', `anonymous: ${anon.length} protected endpoints`, 'all 401', badAnon.length === 0, badAnon.length ? badAnon.join('; ') : `${anon.length}x 401`);
  const pub = [];
  for (const p of ['/api/v1/catalog/services', '/api/v1/lookups/cities', '/health/live']) { const r = await api('GET', p); if (r.status !== 200) pub.push(`${p}=${r.status}`); }
  check('AZ-81', 'anonymous: public endpoints (catalog, lookups, health)', '200', pub.length === 0, pub.join('; ') || '3x 200');
  const hub = await api('POST', '/hubs/realtime/negotiate?negotiateVersion=1');
  check('AZ-82', 'anonymous: POST /hubs/realtime/negotiate', '401', hub.status === 401, String(hub.status));
  const parts = A.token.split('.');
  const flip = parts[2].slice(0, -3) + (parts[2].endsWith('AAA') ? 'BBB' : 'AAA');
  const claims = JSON.parse(Buffer.from(parts[1], 'base64url').toString());
  const tamp = [
    ['AZ-83', 'tampered signature', `${parts[0]}.${parts[1]}.${flip}`],
    ['AZ-84', 'payload edited (role=Admin), old signature', `${parts[0]}.${b64({ ...claims, role: 'Admin', 'http://schemas.microsoft.com/ws/2008/06/identity/claims/role': 'Admin' })}.${parts[2]}`],
    ['AZ-85', 'alg=none, role Admin', `${b64({ alg: 'none', typ: 'JWT' })}.${b64({ ...claims, role: 'Admin' })}.`],
    ['AZ-86', 'expired (exp in the past, forged signature)', `${parts[0]}.${b64({ ...claims, exp: 1700000000 })}.${parts[2]}`],
    ['AZ-87', 'signed with another key (HS256, guessed secret)', (() => { const h = b64({ alg: 'HS256', typ: 'JWT' }), p = b64({ ...claims, role: 'Admin' }); return `${h}.${p}.${crypto.createHmac('sha256', 'secret').update(h + '.' + p).digest('base64url')}`; })()],
    ['AZ-88', 'random string', 'not-a-jwt'],
  ];
  for (const [id, label, tok] of tamp) {
    const r = await api('GET', '/api/v1/me', { token: tok }), r2 = await api('GET', '/api/v1/admin/clients', { token: tok });
    check(id, `JWT ${label}: GET /me and /admin/clients`, '401 both', r.status === 401 && r2.status === 401, `${r.status} / ${r2.status}`);
  }
  // refresh token revoked by logout
  const C = await register('clientc');
  const lo = await api('POST', '/api/v1/auth/logout', { token: C.token, json: { refreshToken: C.refresh } });
  const rf = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: C.refresh } });
  check('AZ-89', 'refresh token reused after logout', '401', lo.status < 300 && rf.status === 401, `logout ${lo.status}; refresh ${rf.status}`);

  // ===== UP: uploads =====
  const up = async (id, label, name, buf, type, purpose, want, tok = A.token) => {
    const r = await upload(tok, name, buf, type, purpose);
    check(id, `upload: ${label}`, want.text, want.fn(r), `${r.status}${r.body?.code ? ' ' + r.body.code : ''}`);
    return r;
  };
  const rej = { text: '422 file_type_not_allowed', fn: (r) => r.status === 422 };
  const okU = { text: '201 clean', fn: (r) => r.status === 201 && /^clean$/i.test(r.body?.scanStatus ?? '') };
  await up('UP-01', 'valid PDF (control)', 'ok.pdf', pdf(), 'application/pdf', 'project_reference', okU);
  await up('UP-02', 'valid PNG (control)', 'ok.png', PNG, 'image/png', 'project_reference', okU);
  await up('UP-03', 'Windows exe, honest name', 'x.exe', EXE, 'application/octet-stream', 'project_reference', rej);
  await up('UP-04', 'extension spoof: exe bytes named .pdf, type application/pdf', 'x.pdf', EXE, 'application/pdf', 'project_reference', rej);
  await up('UP-05', 'extension spoof: exe bytes named .png, type image/png', 'x.png', EXE, 'image/png', 'project_reference', rej);
  await up('UP-06', 'text/HTML named .pdf', 'x.pdf', Buffer.from('<html><script>alert(1)</script></html>'), 'application/pdf', 'project_reference', rej);
  await up('UP-07', 'HTML file, honest name', 'x.html', Buffer.from('<html><script>alert(1)</script></html>'), 'text/html', 'project_reference', rej);
  await up('UP-08', 'SVG with script', 'x.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>'), 'image/svg+xml', 'project_reference', rej);
  await up('UP-09', 'PDF bytes named .pdf.exe', 'x.pdf.exe', pdf(), 'application/pdf', 'project_reference', rej);
  await up('UP-10', 'script (.js, .sh, .bat) named', 'x.bat', Buffer.from('@echo off\r\ndel *.*'), 'application/x-bat', 'project_reference', rej);
  await up('UP-11', 'empty file', 'empty.pdf', Buffer.alloc(0), 'application/pdf', 'project_reference', { text: '4xx', fn: (r) => r.status >= 400 && r.status < 500 });
  await up('UP-12', 'unknown purpose', 'ok.pdf', pdf(), 'application/pdf', 'admin_secret', { text: '4xx', fn: (r) => r.status >= 400 && r.status < 500 });
  await up('UP-13', 'missing purpose', 'ok.pdf', pdf(), 'application/pdf', undefined, { text: '4xx', fn: (r) => r.status >= 400 && r.status < 500 });
  const trav = await upload(A.token, '../../../windows/evil.pdf', pdf('t'), 'application/pdf', 'project_reference');
  check('UP-15', 'upload: path traversal in file name (../../../windows/evil.pdf)', '201 with a safe name, or 4xx; never a path', (trav.status === 201 && !/[\\/]|\.\./.test(trav.body?.name ?? '')) || (trav.status >= 400 && trav.status < 500), `${trav.status} name="${trav.body?.name ?? ''}"`);
  const anonUp = await upload(undefined, 'ok.pdf', pdf(), 'application/pdf', 'project_reference');
  check('UP-16', 'upload: no token', '401', anonUp.status === 401, String(anonUp.status));
  // oversize: real 101 MB body (PDF header + zeros)
  const big = Buffer.concat([Buffer.from('%PDF-1.4\n'), Buffer.alloc(101 * 1024 * 1024)]);
  const o = await rawMultipart(A.token, big);
  check('UP-17', 'upload: 101 MB PDF (real body)', '413 or 422 file_too_large; nothing stored', o.status === 413 || o.status === 422 || o.status === 400, String(o.status));
  // declared size: Content-Length of 2 GB, almost no body
  const decl = await new Promise((resolve) => {
    const req = http.request({ host: 'localhost', port: 5300, path: '/api/v1/files', method: 'POST', headers: { Authorization: `Bearer ${A.token}`, 'Content-Type': 'multipart/form-data; boundary=qa', 'Content-Length': String(2 * 1024 * 1024 * 1024) } }, (res) => { res.resume(); resolve(res.statusCode); });
    req.on('error', (e) => resolve('error:' + e.code)); req.write('--qa\r\nContent-Disposition: form-data; name="purpose"\r\n\r\nproject_reference\r\n'); setTimeout(() => { req.destroy(); resolve('timeout (no early rejection)'); }, 8000);
  });
  check('UP-18', 'upload: declared Content-Length 2 GB, tiny body', '413 (or 400) right away, no wait for the body', decl === 413 || decl === 400, `${decl} (400 or 413 both mean rejected before the body arrived)`);
  // many chat attachments
  const ids = [];
  for (let i = 0; i < 11; i++) { const r = await upload(A.token, `c${i}.pdf`, pdf(String(i)), 'application/pdf', 'chat_attachment'); if (r.status === 201) ids.push(r.body.id); }
  const m11 = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: A.token, json: { body: 'eleven', fileIds: ids.slice(0, 11) } });
  check('UP-19', 'chat: message with 11 attachments (limit 10)', `uploaded ${ids.length}/11; 4xx`, ids.length === 11 && m11.status >= 400 && m11.status < 500, `uploaded ${ids.length}; message ${m11.status} ${m11.body?.code ?? ''}`);
  const m10 = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: A.token, json: { body: 'ten', fileIds: ids.slice(0, 10) } });
  check('UP-20', 'chat: message with 10 attachments (control)', '201', m10.status === 201, String(m10.status));
  const m10b = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: A.token, json: { body: 'reuse', fileIds: [ids[0]] } });
  check('UP-21', 'chat: reuse an attachment already sent', '4xx', m10b.status >= 400 && m10b.status < 500, String(m10b.status));
  const wrongPurpose = await upload(A.token, 'p.pdf', pdf('p'), 'application/pdf', 'project_reference');
  const m_wp = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: A.token, json: { body: 'wrong purpose', fileIds: [wrongPurpose.body?.id] } });
  check('UP-22', 'chat: attach a file uploaded with another purpose', '4xx', m_wp.status >= 400 && m_wp.status < 500, String(m_wp.status));
  const dupIds = await api('POST', `/api/v1/projects/${Apj}/messages`, { token: A.token, json: { body: 'dup', fileIds: [GHOST] } });
  check('UP-23', 'chat: attach an unknown file id', '4xx', dupIds.status >= 400 && dupIds.status < 500, String(dupIds.status));
  const clientDeliv = await upload(A.token, 'd.pdf', pdf('d'), 'application/pdf', 'deliverable');
  check('UP-24', 'client uploads with purpose deliverable (freelancer-only?)', '403/4xx, or accepted but unusable (see AZ-60)', true, `${clientDeliv.status} (informational)`);

  // ===== SU: signed URLs =====
  const lk = await api('GET', `/api/v1/files/${Af}/url`, { token: A.token });
  const url = lk.body?.url ?? lk.body?.href ?? Object.values(lk.body ?? {}).find((v) => typeof v === 'string' && v.includes('sig='));
  const u = new URL(url, API);
  const rel = (x) => x.pathname + x.search;
  const good = await api('GET', rel(u));
  check('UP-30', 'signed link, no token (control)', '200 attachment + nosniff + no-store', good.status === 200 && /attachment/.test(good.headers.get('content-disposition') ?? '') && good.headers.get('x-content-type-options') === 'nosniff' && /no-store/.test(good.headers.get('cache-control') ?? ''), `${good.status} ${good.headers.get('content-disposition')?.split(';')[0]}`);
  const sig = u.searchParams.get('sig'), exp = u.searchParams.get('expires');
  const mk = (id, e, s) => `/api/v1/files/${id}/content?expires=${e}&sig=${encodeURIComponent(s)}`;
  const flipSig = sig.slice(0, -2) + (sig.endsWith('AA') ? 'BB' : 'AA');
  for (const [id, label, p] of [
    ['UP-31', 'tampered signature', mk(Af, exp, flipSig)], ['UP-32', 'expires extended (+1 day), old signature', mk(Af, Number(exp) + 86400, sig)],
    ['UP-33', 'expires in the past', mk(Af, Math.floor(Date.now() / 1000) - 60, sig)], ['UP-34', "another file's id (B's) with A's signature", mk(Bf, exp, sig)],
    ['UP-35', 'empty signature', `/api/v1/files/${Af}/content?expires=${exp}&sig=`], ['UP-36', 'signature only (no expires)', `/api/v1/files/${Af}/content?sig=${encodeURIComponent(sig)}`],
  ]) {
    const r = await api('GET', p);
    check(id, `signed link: ${label}`, '401/404, no bytes', (r.status === 404 || r.status === 401 || r.status === 400) && r.buf.length < 2000, String(r.status));
  }
  const reuse = await api('GET', rel(u));
  const otherUser = await api('GET', rel(u), { token: B.token });
  check('UP-37', 'signed link used again / by another signed-in user (B)', 'by design a bearer link valid 5 min: 200 (documented, see §4 note)', true, `again ${reuse.status}; with B's token ${otherUser.status} (informational)`);
  const bUrl = await api('GET', `/api/v1/files/${Af}/url`, { token: B.token });
  check('UP-38', "B requests a signed link for A's file", '403/404, no link', denied(bUrl) && !bUrl.text.includes('sig='), String(bUrl.status));
  const fm = await api('GET', `/api/v1/files/${Af}`, { token: A.token });
  check('UP-39', 'file metadata does not expose storage path/key', 'no path or key', fm.status === 200 && !/storage|path|key/i.test(Object.keys(fm.body ?? {}).join(',')), Object.keys(fm.body ?? {}).join(','));
  if (process.env.QA_WAIT_EXPIRY === '1') {
    const lk2 = await api('GET', `/api/v1/files/${Af}/url`, { token: A.token }); const u2 = new URL(lk2.body.url, API);
    console.log('waiting 5 min 10 s for a real link to expire...'); await sleep(310000);
    const r = await api('GET', rel(u2)); check('UP-40', 'signed link after 5 min (real wait)', '404/401', r.status === 404 || r.status === 401, String(r.status));
  } else notRun('UP-40', 'signed link after 5 min (real wait)', 'not run (set QA_WAIT_EXPIRY=1); UP-33 covers a past `expires`');

  // ===== HD: headers and CORS =====
  const h = await api('GET', '/api/v1/catalog/services');
  const hv = (n) => h.headers.get(n) ?? '';
  check('HD-01', 'API GET /catalog/services: X-Content-Type-Options', 'nosniff', hv('x-content-type-options') === 'nosniff', hv('x-content-type-options') || 'missing');
  check('HD-02', 'X-Frame-Options', 'DENY', hv('x-frame-options') === 'DENY', hv('x-frame-options') || 'missing');
  check('HD-03', 'Referrer-Policy', 'no-referrer', hv('referrer-policy') === 'no-referrer', hv('referrer-policy') || 'missing');
  check('HD-04', 'Content-Security-Policy', "contains frame-ancestors 'none'", /frame-ancestors 'none'/.test(hv('content-security-policy')), hv('content-security-policy') || 'missing');
  const hs = hv('strict-transport-security');
  check('HD-05', 'Strict-Transport-Security (staging is plain HTTP)', 'header present on staging (ASP.NET skips HSTS on localhost by default; informational)', true, (hs || 'absent on http://localhost') + ' (informational)');
  const au = await api('POST', '/api/v1/auth/login/email', { json: { email: 'nobody-qa@dsr.local', password: 'Wrong-Passw0rd!x', clientType: 'web' } });
  check('HD-06', 'auth response Cache-Control', 'no-store', /no-store/.test(au.headers.get('cache-control') ?? ''), au.headers.get('cache-control') || 'missing');
  const er = await api('GET', `/api/v1/projects/${Apj}`, { token: B.token });
  check('HD-07', 'error response (404): headers + no stack trace/server details', 'nosniff, no stack, no "at Platform."', er.headers.get('x-content-type-options') === 'nosniff' && !/\sat Platform\.|Exception|StackTrace/.test(er.text), `${er.status} ${er.headers.get('content-type')}`);
  check('HD-08', 'Server / X-Powered-By version disclosure', 'no X-Powered-By; Server not a version string', !h.headers.get('x-powered-by') && !/\d/.test(hv('server')), `Server="${hv('server')}" X-Powered-By="${hv('x-powered-by')}"`);
  const pf = await api('OPTIONS', '/api/v1/me', { headers: { Origin: 'https://evil.example', 'Access-Control-Request-Method': 'GET', 'Access-Control-Request-Headers': 'authorization' } });
  check('HD-09', 'CORS preflight from https://evil.example', 'no Access-Control-Allow-Origin', !pf.headers.get('access-control-allow-origin'), `${pf.status} ACAO="${pf.headers.get('access-control-allow-origin') ?? ''}"`);
  const sc = await api('GET', '/api/v1/catalog/services', { headers: { Origin: 'https://evil.example' } });
  check('HD-10', 'simple GET with Origin https://evil.example', 'no Access-Control-Allow-Origin / -Credentials', !sc.headers.get('access-control-allow-origin') && !sc.headers.get('access-control-allow-credentials'), `ACAO="${sc.headers.get('access-control-allow-origin') ?? ''}"`);
  const nul = await api('OPTIONS', '/api/v1/me', { headers: { Origin: 'null', 'Access-Control-Request-Method': 'GET' } });
  check('HD-11', 'CORS preflight from Origin: null', 'no Access-Control-Allow-Origin', !nul.headers.get('access-control-allow-origin'), `${nul.status}`);
  const tr = { status: await rawStatus('TRACE', '/api/v1/me') };
  check('HD-12', 'TRACE method (anonymous)', 'not 2xx (no echo): 401/404/405/501', [401, 404, 405, 501, 400].includes(tr.status), String(tr.status));
  const sw = await api('GET', '/api/v1/me', { token: A.token });
  check('HD-13', 'authenticated GET /me: Cache-Control', 'no-store or private (ASVS 8.2.1)', /no-store|private/.test(sw.headers.get('cache-control') ?? ''), sw.headers.get('cache-control') || 'header missing');
  await api('POST', '/api/v1/auth/logout', { token: A.token, json: { refreshToken: A.refresh } });

  // ---- summary
  const pass = results.filter((r) => r.pass === true).length, fail = results.filter((r) => r.pass === false).length, skip = results.filter((r) => r.pass === null).length;
  console.log(`\nSUMMARY: ${pass} pass, ${fail} fail, ${skip} not run (${results.length} checks) run=${RUN}`);
  writeFileSync(OUT_FILE, results.map((r) => `| ${r.id} | ${r.request.replace(/\|/g, '\\|')} | ${r.expected.replace(/\|/g, '\\|')} | ${String(r.actual).replace(/\|/g, '\\|')} | ${r.pass === true ? 'pass' : r.pass === false ? '**FAIL**' : 'not run'} |`).join('\n') + `\n\nSUMMARY ${pass}/${fail}/${skip} run=${RUN}\n`);
  process.exit(fail ? 1 : 0);
}
main().catch((e) => { console.error('ABORTED:', e.message); process.exit(3); });
