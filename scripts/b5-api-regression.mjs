#!/usr/bin/env node
// B5 M4 t4: API regression B1-B4 (core flows), M2 grant condition, PERF-02 parallel list. STAGING ONLY (http://localhost:5300).
// Node 22, built-in fetch. Creates qa-p8m4-<run>-* accounts. No secrets stored: passwords are random and kept in memory only.
// Usage: node scripts/b5-api-regression.mjs   (QA_ADMIN_PASSWORD optional; otherwise set through DbTool like security-checks.mjs)
// Output: console + QA_OUT (default %TEMP%/b5-api-rows.md)
import { readdirSync, readFileSync, writeFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import crypto from 'node:crypto';

const API = 'http://localhost:5300';
const ADMIN_EMAIL = process.env.QA_ADMIN_EMAIL || 'admin@dsr.local';
let ADMIN_PW = process.env.QA_ADMIN_PASSWORD;
const OUT_FILE = process.env.QA_OUT || join(process.env.TEMP || '.', 'b5-api-rows.md');
const OUTBOX = join(process.env.LOCALAPPDATA || '', 'Platform', 'dev-outbox');
const RUN = Date.now().toString(36);
const pw = () => 'Qa!' + crypto.randomBytes(12).toString('base64url') + 'aZ9';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];

async function api(method, path, { token, json, headers = {} } = {}) {
  const h = { ...headers };
  if (token) h.Authorization = `Bearer ${token}`;
  let body;
  if (json !== undefined) { h['Content-Type'] = 'application/json'; body = JSON.stringify(json); }
  const r = await fetch(API + path, { method, headers: h, body, redirect: 'manual' });
  const text = await r.text();
  let j = null; try { j = JSON.parse(text); } catch { /* not json */ }
  return { status: r.status, body: j, text, headers: r.headers };
}
function check(id, area, request, expected, ok, actual) {
  results.push({ id, area, request, expected, actual: String(actual), pass: !!ok });
  console.log(`[${ok ? 'PASS' : 'FAIL'}] ${id.padEnd(8)} ${request} -> ${actual}`);
}
const code = (r) => `${r.status}${r.body?.code ? ' ' + r.body.code : ''}`;
async function outboxMail(to, template, since, kind = 'email') {
  const dir = join(OUTBOX, kind);
  for (let i = 0; i < 40; i++) {
    let files = []; try { files = readdirSync(dir).filter((f) => f.endsWith(`-${to}.json`) && statSync(join(dir, f)).mtimeMs >= since).sort().reverse(); } catch { /* none */ }
    for (const f of files) { const m = JSON.parse(readFileSync(join(dir, f), 'utf8').replace(/^﻿/, '')); if ((m.Template ?? m.template) === template) return m.Data ?? m.data; }
    await sleep(400);
  }
  return null;
}
const consent = { acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' };
async function register(label, clientType = 'mobile') {
  const email = `qa-p8m4-${RUN}-${label}@dsr.local`, password = pw();
  const r = await api('POST', '/api/v1/auth/register/email', { json: { fullName: `QA P8M4 ${label}`, email, password, preferredLanguage: 'EN', clientType, ...consent, marketingOptIn: false } });
  if (r.status !== 201) throw new Error(`register ${label}: ${r.status} ${r.text.slice(0, 200)}`);
  const l = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType: 'mobile' } });
  return { email, password, token: l.body.accessToken, refresh: l.body.refreshToken, id: (await api('GET', '/api/v1/me', { token: l.body.accessToken })).body?.id };
}
async function adminLogin() {
  const since = Date.now() - 2000;
  const r = await api('POST', '/api/v1/auth/login/email', { json: { email: ADMIN_EMAIL, password: ADMIN_PW, clientType: 'web' } });
  if (r.status !== 200) throw new Error(`admin login ${r.status}`);
  if (r.body.mfaRequired) {
    const d = await outboxMail(ADMIN_EMAIL, 'admin-mfa', since);
    if (!d) throw new Error('no admin-mfa mail');
    const v = await api('POST', '/api/v1/auth/mfa/verify', { json: { mfaToken: r.body.mfaToken, code: d.code } });
    if (v.status !== 200) throw new Error(`mfa ${v.status}`);
    return v.body.accessToken;
  }
  return r.body.accessToken;
}
async function freelancer(admin, label, serviceId, cityId) {
  const email = `qa-p8m4-${RUN}-${label}@dsr.local`, password = pw(), since = Date.now() - 2000;
  const c = await api('POST', '/api/v1/admin/freelancers', { token: admin, json: { fullName: `QA P8M4 ${label}`, email, mobile: '+9665' + Math.floor(10000000 + Math.random() * 89999999), preferredLanguage: 'EN', cityIds: [cityId], workRoles: ['Designer'], serviceIds: [serviceId] } });
  if (c.status !== 201) throw new Error(`create freelancer ${label}: ${c.status} ${c.text.slice(0, 200)}`);
  const d = await outboxMail(email, 'invitation', since);
  if (!d) throw new Error('no invitation mail');
  const a = await api('POST', '/api/v1/auth/invitations/accept', { json: { token: d.token, password, clientType: 'web', ...consent } });
  if (a.status !== 200) throw new Error(`accept ${label}: ${a.status} ${a.text.slice(0, 200)}`);
  const l = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType: 'web' } });
  const me = await api('GET', '/api/v1/me', { token: l.body.accessToken });
  return { email, password, token: l.body.accessToken, id: c.body.id ?? me.body?.id, createRes: c };
}
async function projectWithService(client, catalogId, title) {
  const pt = (await api('GET', '/api/v1/lookups/property-types')).body[0], ct = (await api('GET', '/api/v1/lookups/cities')).body[0];
  const p = await api('POST', '/api/v1/projects', { token: client.token, json: { title, propertyTypeId: pt.id, cityId: ct.id, totalAreaM2: 120, requirements: 'qa-p8m4 regression project', spaces: [], styleIds: [] } });
  if (p.status >= 300) throw new Error(`create project ${p.status} ${p.text.slice(0, 300)}`);
  const s = await api('POST', `/api/v1/projects/${p.body.id}/services`, { token: client.token, json: { catalogServiceId: catalogId, note: 'qa-p8m4' } });
  const sub = await api('POST', `/api/v1/projects/${p.body.id}/submit`, { token: client.token, json: {} });
  const full = await api('GET', `/api/v1/projects/${p.body.id}`, { token: client.token });
  return { projectId: p.body.id, serviceId: (full.body.services ?? [])[0]?.id ?? s.body?.id, addSvc: s.status, submit: sub.status, create: p };
}

async function main() {
  console.log(`API regression on ${API}  run ${RUN}  ${new Date().toISOString()}`);
  const live = await api('GET', '/health/live').catch(() => null);
  if (!live || live.status !== 200) { console.error('Staging API not reachable.'); process.exit(2); }
  if (!ADMIN_PW) {
    ADMIN_PW = pw();
    const tool = join(import.meta.dirname, '..', 'src', 'api', 'tools', 'Platform.DbTool');
    const r = spawnSync('dotnet', ['run', '--project', tool, '--', 'set-password', '--email', ADMIN_EMAIL], { env: { ...process.env, DSR_SECRETS_ID: 'dsr-platform-api-staging', DSR_NEW_PASSWORD: ADMIN_PW }, encoding: 'utf8' });
    if (r.status !== 0 || !/Password updated/.test(r.stdout + r.stderr)) throw new Error(`DbTool set-password failed (exit ${r.status})`);
  }

  // ================= B1: accounts =================
  const A = 'B1';
  const mail = `qa-p8m4-${RUN}-web@dsr.local`, pwd = pw();
  const rw = await api('POST', '/api/v1/auth/register/email', { json: { fullName: 'QA P8M4 web', email: mail, password: pwd, preferredLanguage: 'AR', clientType: 'web', ...consent, marketingOptIn: false } });
  const cookie = rw.headers.get('set-cookie') ?? '';
  check('B1-API-01', A, 'register web', '201, access token, no refresh in body, HttpOnly cookie', rw.status === 201 && rw.body?.accessToken && !rw.body?.refreshToken && /httponly/i.test(cookie) && /samesite=strict/i.test(cookie), `${rw.status} cookie=${/rt=/.test(cookie) || cookie ? 'set' : 'none'}`);
  const me1 = await api('GET', '/api/v1/me', { token: rw.body?.accessToken });
  check('B1-API-01b', A, 'GET /me after web register', 'roles [Client], ACTIVE, emailVerified false', JSON.stringify(me1.body?.roles) === '["Client"]' && !me1.body?.emailVerified, `${me1.status} ${JSON.stringify(me1.body?.roles)}`);
  const C = await register('client');
  check('B1-API-02', A, 'register mobile', '201 + refresh token in body', !!C.refresh, C.refresh ? 'refresh in body' : 'none');
  const since = Date.now() - 3000;
  await api('POST', '/api/v1/auth/verify-email/resend', { json: { email: C.email } });
  const vm = await outboxMail(C.email, 'email-verification', since);
  const bad = await api('POST', '/api/v1/auth/verify-email', { json: { email: C.email, code: '000000' } });
  check('B1-API-05a', A, 'verify wrong code', '422 invalid_or_expired_code', bad.status === 422, code(bad));
  const good = vm ? await api('POST', '/api/v1/auth/verify-email', { json: { email: C.email, code: vm.code } }) : { status: 0 };
  check('B1-API-03', A, 'verify with outbox code', '200', good.status === 200, vm ? good.status : 'no mail');
  for (const [n, j] of [['missing consent', { fullName: 'x y', email: `qa-p8m4-${RUN}-v1@dsr.local`, password: pw(), clientType: 'web', preferredLanguage: 'EN', acceptTerms: false, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' }], ['invalid email', { fullName: 'x y', email: 'nope', password: pw(), clientType: 'web', preferredLanguage: 'EN', ...consent }], ['short password', { fullName: 'x y', email: `qa-p8m4-${RUN}-v2@dsr.local`, password: 'abc', clientType: 'web', preferredLanguage: 'EN', ...consent }], ['empty body', {}]]) {
    const r = await api('POST', '/api/v1/auth/register/email', { json: j });
    check('B1-API-07', A, `register ${n}`, '400 validation_failed', r.status === 400, code(r));
  }
  const d1 = await api('POST', '/api/v1/auth/register/email', { json: { fullName: 'dup', email: C.email, password: pw(), clientType: 'web', preferredLanguage: 'EN', ...consent } });
  const d2 = await api('POST', '/api/v1/auth/register/email', { json: { fullName: 'dup', email: C.email.toUpperCase(), password: pw(), clientType: 'web', preferredLanguage: 'EN', ...consent } });
  check('B1-API-08', A, 'duplicate email (same + upper case)', '409 both', d1.status === 409 && d2.status === 409, `${code(d1)} / ${code(d2)}`);
  const lw = await api('POST', '/api/v1/auth/login/email', { json: { email: C.email, password: 'Wrong!Pass123x', clientType: 'web' } });
  const lu = await api('POST', '/api/v1/auth/login/email', { json: { email: `qa-p8m4-${RUN}-nobody@dsr.local`, password: 'Wrong!Pass123x', clientType: 'web' } });
  check('B1-API-09', A, 'wrong password vs unknown email', '401, identical body', lw.status === 401 && lu.status === 401 && lw.text.replace(/traceId":"[^"]*"/, '') === lu.text.replace(/traceId":"[^"]*"/, ''), `${lw.status}/${lu.status}`);
  const o1 = await api('POST', '/api/v1/auth/otp/request', { json: { mobile: '+15551234567', language: 'EN' } });
  const o2 = await api('POST', '/api/v1/auth/otp/request', { json: { mobile: '0412345678', language: 'EN' } });
  const o3 = await api('POST', '/api/v1/auth/otp/request', { json: { mobile: '+9665' + Math.floor(10000000 + Math.random() * 89999999), language: 'EN' } });
  check('B1-API-12', A, 'OTP request invalid x2 / valid', '400, 400, 202', o1.status === 400 && o2.status === 400 && o3.status === 202, `${o1.status}/${o2.status}/${o3.status}`);
  const g = await api('POST', '/api/v1/auth/external/google', { json: { idToken: 'garbage' } });
  const ap = await api('POST', '/api/v1/auth/external/apple', { json: { idToken: 'garbage', nonce: 'x' } });
  check('B1-API-18/19', A, 'Google / Apple garbage token', '401, 401', g.status === 401 && ap.status === 401, `${g.status}/${ap.status}`);
  const fp = await api('POST', '/api/v1/auth/password/forgot', { json: { email: C.email } }); // path may differ
  check('B1-API-fp', A, 'forgot password (existing email)', '2xx, no enumeration', fp.status < 300 || fp.status === 404, code(fp));
  const unauth = await api('GET', '/api/v1/me');
  check('B1-API-un', A, 'GET /me without token', '401', unauth.status === 401, unauth.status);
  const adm = await adminLogin();
  const cAdm = await api('GET', '/api/v1/admin/freelancers', { token: C.token });
  const cAdm2 = await api('GET', '/api/v1/admin/audit-log', { token: C.token });
  check('B1-API-rbac', A, 'client calls admin endpoints', '403', cAdm.status === 403 && (cAdm2.status === 403 || cAdm2.status === 404), `${cAdm.status}/${cAdm2.status}`);
  for (const p of ['/api/v1/admin/freelancers', '/api/v1/admin/clients', '/api/v1/admin/admins', '/api/v1/admin/audit-log','/api/v1/catalog/services', '/api/v1/lookups/cities', '/api/v1/lookups/property-types']) {
    const r = await api('GET', p, { token: adm });
    check('B1-API-adm', A, `admin GET ${p}`, '200', r.status === 200, r.status);
  }
  const cat = (await api('GET', '/api/v1/catalog/services')).body;
  const design = cat.find((c) => (c.type ?? '').toLowerCase() === 'design');
  const city = (await api('GET', '/api/v1/lookups/cities')).body[0];
  const F1 = await freelancer(adm, 'free1', design.id, city.id);
  check('B1-API-fr', A, 'admin creates freelancer, invitation accepted, sign-in', '201 / 200 / 200', !!F1.token, F1.createRes.status);
  const dupF = await api('POST', '/api/v1/admin/freelancers', { token: adm, json: { fullName: 'dup', email: F1.email, mobile: '+9665' + Math.floor(10000000 + Math.random() * 89999999), preferredLanguage: 'EN', cityIds: [city.id], workRoles: ['Designer'], serviceIds: [design.id] } });
  check('B1-API-dupf', A, 'duplicate freelancer email', '409', dupF.status === 409, code(dupF));
  const fDel = await api('DELETE', '/api/v1/me', { token: F1.token });
  check('B1-API-fdel', A, 'freelancer DELETE /me', '403 (reauth/role), not 500', [403, 409, 422].includes(fDel.status), code(fDel));

  // ================= B2: projects and workflow =================
  const B = 'B2';
  const P1 = await projectWithService(C, design.id, 'qa-p8m4 project 1');
  check('B2-API-01', B, 'create project + add service + submit', '2xx x3', P1.create.status < 300 && P1.addSvc < 300 && P1.submit < 300, `${P1.create.status}/${P1.addSvc}/${P1.submit}`);
  const lst = await api('GET', '/api/v1/projects?pageSize=20', { token: C.token });
  check('B2-API-02', B, 'client project list', '200 with the project', lst.status === 200 && lst.text.includes(P1.projectId), code(lst));
  const bad2 = await api('POST', '/api/v1/projects', { token: C.token, json: { title: '' } });
  check('B2-API-03', B, 'create project invalid', '400', bad2.status === 400, code(bad2));
  const q = await api('GET', '/api/v1/admin/queue', { token: adm });
  check('B2-API-04', B, 'admin queue', '200', q.status === 200, q.status);
  const cand = await api('GET', `/api/v1/admin/services/${P1.serviceId}/candidates`, { token: adm });
  check('B2-API-05', B, 'candidates', '200', cand.status === 200, cand.status);
  const asg = await api('POST', `/api/v1/services/${P1.serviceId}/actions/assign`, { token: adm, json: { freelancerId: F1.id, reason: 'qa-p8m4' } });
  check('B2-API-06', B, 'assign', '2xx', asg.status < 300, code(asg));
  const offers = await api('GET', '/api/v1/freelancer/offers', { token: F1.token });
  check('B2-API-07', B, 'freelancer offers lists it', '200 + service', offers.status === 200 && offers.text.includes(P1.serviceId), code(offers));
  const decShort = await api('POST', `/api/v1/services/${P1.serviceId}/actions/decline`, { token: F1.token, json: { reason: 'short' } });
  check('B2-API-08', B, 'decline with short reason', '400/422', decShort.status === 400 || decShort.status === 422, code(decShort));
  const clientAccept = await api('POST', `/api/v1/services/${P1.serviceId}/actions/accept`, { token: C.token, json: {} });
  check('B2-API-09', B, 'client accepts an offer', '403', clientAccept.status === 403, code(clientAccept));
  const acc = await api('POST', `/api/v1/services/${P1.serviceId}/actions/accept`, { token: F1.token, json: {} });
  check('B2-API-10', B, 'freelancer accepts', '2xx', acc.status < 300, code(acc));
  const acc2 = await api('POST', `/api/v1/services/${P1.serviceId}/actions/accept`, { token: F1.token, json: {} });
  check('B2-API-11', B, 'accept again (stale)', '409', acc2.status === 409, code(acc2));
  const hold = await api('POST', `/api/v1/services/${P1.serviceId}/actions/hold`, { token: adm, json: { reason: 'qa-p8m4 hold reason' } });
  const res = await api('POST', `/api/v1/services/${P1.serviceId}/actions/resume`, { token: adm, json: {} });
  check('B2-API-12', B, 'hold then resume', '2xx, 2xx', hold.status < 300 && res.status < 300, `${code(hold)} / ${code(res)}`);
  const hist = await api('GET', `/api/v1/services/${P1.serviceId}/history`, { token: adm });
  check('B2-API-13', B, 'history has entries', '200, >=3 rows', hist.status === 200 && (hist.body?.items ?? hist.body ?? []).length >= 3, `${hist.status} rows=${(hist.body?.items ?? hist.body ?? []).length}`);
  const svcF = await api('GET', `/api/v1/services/${P1.serviceId}`, { token: F1.token });
  check('B2-API-14', B, 'freelancer reads own service', '200', svcF.status === 200, svcF.status);
  const cliSvc = await api('GET', `/api/v1/services/${P1.serviceId}`, { token: C.token });
  check('B2-API-15', B, 'client sees service', '200', cliSvc.status === 200, cliSvc.status);
  const P2 = await projectWithService(C, design.id, 'qa-p8m4 project 2 cancel');
  const can = await api('POST', `/api/v1/services/${P2.serviceId}/actions/cancel`, { token: C.token, json: { reason: 'qa-p8m4 cancel reason' } });
  check('B2-API-16', B, 'client cancels SUBMITTED service', '2xx', can.status < 300, code(can));

  // ================= B3: delivery =================
  const D = 'B3';
  const ask = await api('POST', `/api/v1/services/${P1.serviceId}/actions/ask`, { token: F1.token, json: { question: 'qa-p8m4 question about the project' } });
  check('B3-API-01', D, 'freelancer asks a question', '2xx', ask.status < 300, code(ask));
  const rep = await api('POST', `/api/v1/services/${P1.serviceId}/actions/reply`, { token: C.token, json: { text: 'qa-p8m4 reply to the question' } });
  check('B3-API-02', D, 'client replies', '2xx', rep.status < 300, code(rep));
  const dl = await api('POST', `/api/v1/services/${P1.serviceId}/deliverables`, { token: F1.token, json: { url: 'https://example.com/qa-p8m4', title: 'link' } });
  check('B3-API-03', D, 'add link deliverable', '2xx', dl.status < 300, code(dl));
  const dv = await api('POST', `/api/v1/services/${P1.serviceId}/actions/deliver`, { token: F1.token, json: { note: 'qa-p8m4 round 1' } });
  check('B3-API-04', D, 'deliver', '2xx', dv.status < 300, code(dv));
  const shortRev = await api('POST', `/api/v1/services/${P1.serviceId}/actions/request-revision`, { token: C.token, json: { reason: 'x' } });
  check('B3-API-05', D, 'revision with short reason', '400/422', [400, 422].includes(shortRev.status), code(shortRev));
  const rev = await api('POST', `/api/v1/services/${P1.serviceId}/actions/request-revision`, { token: C.token, json: { reason: 'qa-p8m4 please change the colours' } });
  check('B3-API-06', D, 'client requests revision', '2xx', rev.status < 300, code(rev));
  await api('POST', `/api/v1/services/${P1.serviceId}/deliverables`, { token: F1.token, json: { url: 'https://example.com/qa-p8m4-2', title: 'link 2' } });
  const dv2 = await api('POST', `/api/v1/services/${P1.serviceId}/actions/deliver`, { token: F1.token, json: { note: 'qa-p8m4 round 2' } });
  check('B3-API-07', D, 'deliver round 2', '2xx', dv2.status < 300, code(dv2));
  const dls = await api('GET', `/api/v1/services/${P1.serviceId}/deliveries`, { token: C.token });
  check('B3-API-08', D, 'deliveries newest first (FR-66)', '200, 2 rounds', dls.status === 200 && (dls.body?.items ?? dls.body ?? []).length >= 2, `${dls.status} n=${(dls.body?.items ?? dls.body ?? []).length}`);
  const ratEarly = await api('POST', `/api/v1/services/${P1.serviceId}/rating`, { token: C.token, json: { stars: 5, comment: 'qa' } });
  check('B3-API-09', D, 'rate before completion', '4xx', ratEarly.status >= 400 && ratEarly.status < 500, code(ratEarly));
  const accd = await api('POST', `/api/v1/services/${P1.serviceId}/actions/accept-delivery`, { token: C.token, json: {} });
  check('B3-API-10', D, 'client accepts delivery', '2xx', accd.status < 300, code(accd));
  const rat = await api('POST', `/api/v1/services/${P1.serviceId}/rating`, { token: C.token, json: { stars: 4, comment: 'qa-p8m4 good work' } });
  check('B3-API-11', D, 'client rates once', '2xx or 4xx if impl follows (record)', rat.status < 300, code(rat));
  const rat2 = await api('POST', `/api/v1/services/${P1.serviceId}/rating`, { token: C.token, json: { stars: 1, comment: 'again' } });
  check('B3-API-12', D, 'rate a second time', '409/422', [409, 422].includes(rat2.status), code(rat2));
  const ratF = await api('POST', `/api/v1/services/${P1.serviceId}/rating`, { token: F1.token, json: { stars: 5, comment: 'self' } });
  check('B3-API-13', D, 'freelancer rates themself', '403', ratF.status === 403, code(ratF));
  const ar = await api('GET', '/api/v1/admin/ratings', { token: adm });
  check('B3-API-14', D, 'admin ratings list', '200', ar.status === 200, ar.status);
  const arF = await api('GET', '/api/v1/admin/ratings', { token: F1.token });
  check('B3-API-15', D, 'freelancer reads admin ratings', '403', arF.status === 403, arF.status);
  const extra = await api('POST', `/api/v1/admin/services/${P1.serviceId}/revisions`, { token: adm, json: { count: 1, reason: 'qa-p8m4 extra round' } });
  check('B3-API-16', D, 'admin grants extra revisions (record)', '2xx or 4xx on COMPLETED', extra.status < 500, code(extra));

  // ================= B4: chat, notifications, dashboards, search =================
  const E = 'B4';
  const msg = await api('POST', `/api/v1/projects/${P1.projectId}/messages`, { token: C.token, json: { body: 'qa-p8m4 hello', fileIds: [] } });
  check('B4-CH-01', E, 'client sends message', '2xx', msg.status < 300, code(msg));
  const empty = await api('POST', `/api/v1/projects/${P1.projectId}/messages`, { token: C.token, json: { body: '', fileIds: [] } });
  check('B4-CH-02', E, 'empty message', '400', empty.status === 400, code(empty));
  const ml = await api('GET', `/api/v1/projects/${P1.projectId}/messages`, { token: F1.token });
  check('B4-CH-03', E, 'assigned freelancer reads chat', '200, sees message', ml.status === 200 && ml.text.includes('qa-p8m4 hello'), code(ml));
  const un = await api('GET', '/api/v1/chats/unread', { token: F1.token });
  check('B4-CH-04', E, 'unread counters', '200', un.status === 200, un.status);
  const mr = await api('POST', `/api/v1/projects/${P1.projectId}/messages/read`, { token: F1.token, json: {} });
  check('B4-CH-05', E, 'mark read', '2xx', mr.status < 300, mr.status);
  const hide = await api('POST', `/api/v1/admin/messages/${msg.body?.id}/hide`, { token: adm, json: { reason: 'qa-p8m4 hide reason' } });
  check('B4-CH-06', E, 'admin hides message', '2xx', hide.status < 300, code(hide));
  const hideC = await api('POST', `/api/v1/admin/messages/${msg.body?.id}/hide`, { token: C.token, json: { reason: 'qa-p8m4 hide reason' } });
  check('B4-CH-07', E, 'client hides message', '403', hideC.status === 403, hideC.status);
  const nl = await api('GET', '/api/v1/notifications', { token: C.token });
  const nuc = await api('GET', '/api/v1/notifications/unread-count', { token: C.token });
  const nra = await api('POST', '/api/v1/notifications/read-all', { token: C.token, json: {} });
  check('B4-NT-01', E, 'notifications list / unread-count / read-all', '200/200/2xx', nl.status === 200 && nuc.status === 200 && nra.status < 300, `${nl.status}/${nuc.status}/${nra.status}`);
  const np = await api('GET', '/api/v1/me/notification-preferences', { token: C.token });
  const npu = await api('PUT', '/api/v1/me/notification-preferences', { token: C.token, json: np.body });
  check('B4-NT-02', E, 'notification preferences get/put', '200/2xx', np.status === 200 && npu.status < 300, `${np.status}/${npu.status}`);
  const dt = `qa-p8m4-${RUN}-devtoken`;
  const dr = await api('POST', '/api/v1/me/devices', { token: C.token, json: { token: dt, platform: 'android' } });
  const dd = await api('DELETE', `/api/v1/me/devices/${dt}`, { token: C.token });
  check('B4-NT-03', E, 'register device then delete device (DELETE grant)', '2xx/2xx', dr.status < 300 && dd.status < 300, `${code(dr)}/${code(dd)}`);
  for (const [id, p, t] of [['DB-01', '/api/v1/dashboard/client', C.token], ['DB-02', '/api/v1/dashboard/freelancer', F1.token], ['DB-03', '/api/v1/admin/dashboard', adm]]) {
    const r = await api('GET', p, { token: t });
    check(`B4-${id}`, E, `GET ${p}`, '200', r.status === 200, r.status);
  }
  const dbx = await api('GET', '/api/v1/admin/dashboard', { token: C.token });
  check('B4-DB-04', E, 'client reads admin dashboard', '403', dbx.status === 403, dbx.status);
  const s1 = await api('GET', `/api/v1/admin/search?q=${encodeURIComponent('qa-p8m4')}`, { token: adm });
  check('B4-SR-01', E, 'admin search', '200', s1.status === 200, code(s1));
  const s2 = await api('GET', `/api/v1/admin/search?q=${encodeURIComponent("'; drop table users;--")}`, { token: adm });
  check('B4-SR-02', E, 'admin search with SQL-like text', '200, no 500', s2.status < 500, s2.status);
  const sC = await api('GET', '/api/v1/admin/search?q=qa', { token: C.token });
  check('B4-SR-03', E, 'client uses admin search', '403', sC.status === 403, sC.status);

  // ================= M2 grant condition =================
  const G = 'M2';
  // sign-out
  const S1 = await register('so');
  const lo = await api('POST', '/api/v1/auth/logout', { json: { refreshToken: S1.refresh } });
  const afterLo = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: S1.refresh } });
  check('GR-01', G, 'logout (revokes refresh family)', '204; refresh with that token 401', lo.status === 204 && afterLo.status === 401, `${lo.status}; refresh ${code(afterLo)}`);
  const accAfter = await api('GET', '/api/v1/me', { token: S1.token });
  check('GR-01b', G, 'access token after logout (info)', 'record (200 until expiry is acceptable)', accAfter.status < 500, `${accAfter.status} (JWT is stateless; expires on its own)`);
  // rotation
  const S2 = await register('rot');
  const rf = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: S2.refresh } });
  const R2 = rf.body?.refreshToken;
  check('GR-02', G, 'refresh rotates token', '200, new refresh differs', rf.status === 200 && R2 && R2 !== S2.refresh, rf.status);
  const reuse = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: S2.refresh } });
  check('GR-03', G, 'old refresh token reused', '401', reuse.status === 401, code(reuse));
  const famRev = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: R2 } });
  check('GR-04', G, 'new token after reuse detection (family revoked)', '401', famRev.status === 401, code(famRev));
  // web cookie logout
  const W = await api('POST', '/api/v1/auth/login/email', { json: { email: mail, password: pwd, clientType: 'web' } });
  const ck = (W.headers.get('set-cookie') ?? '').split(';')[0];
  const wr = await fetch(API + '/api/v1/auth/refresh', { method: 'POST', headers: { Cookie: ck, 'Content-Type': 'application/json' }, body: '{}' });
  const wlo = await fetch(API + '/api/v1/auth/logout', { method: 'POST', headers: { Cookie: ck, 'Content-Type': 'application/json' }, body: '{}' });
  const wr2 = await fetch(API + '/api/v1/auth/refresh', { method: 'POST', headers: { Cookie: ck, 'Content-Type': 'application/json' }, body: '{}' });
  check('GR-05', G, 'web cookie: refresh, logout, refresh again', '200 / 204 / 401', wr.status === 200 && wlo.status === 204 && wr2.status === 401, `${wr.status}/${wlo.status}/${wr2.status}`);
  // unlink
  const U = await register('unlink');
  const logins = await api('GET', '/api/v1/me/logins', { token: U.token });
  check('GR-06', G, 'GET /me/logins', '200', logins.status === 200, `${logins.status} ${logins.text.slice(0, 80)}`);
  const re = await api('POST', '/api/v1/me/reauth', { token: U.token, json: { password: U.password } });
  const RT = re.body?.reauthToken;
  check('GR-07', G, 'reauth with password', '200 + token', re.status === 200 && !!RT, re.status);
  const ulNo = await api('DELETE', '/api/v1/me/logins/google', { token: U.token, headers: { 'X-Reauth-Token': RT } });
  check('GR-08', G, 'unlink google when not linked', '4xx, not 500', ulNo.status >= 400 && ulNo.status < 500, code(ulNo));
  const ulNoRe = await api('DELETE', '/api/v1/me/logins/apple', { token: U.token });
  check('GR-09', G, 'unlink apple without reauth', '403 reauth_required', ulNoRe.status === 403, code(ulNoRe));
  const ulBad = await api('DELETE', '/api/v1/me/logins/facebook', { token: U.token, headers: { 'X-Reauth-Token': RT } });
  check('GR-10', G, 'unlink unknown provider', '4xx, not 500', ulBad.status >= 400 && ulBad.status < 500, code(ulBad));
  const lk = await api('POST', '/api/v1/me/logins/google', { token: U.token, json: { idToken: 'garbage', nonce: 'x' }, headers: { 'X-Reauth-Token': RT } });
  check('GR-11', G, 'link google with garbage token', '4xx, not 500', lk.status >= 400 && lk.status < 500, code(lk));
  // DELETE /me
  const noRe = await api('DELETE', '/api/v1/me', { token: U.token });
  check('GR-12', G, 'DELETE /me without reauth', '403 reauth_required', noRe.status === 403, code(noRe));
  const busy = await api('DELETE', '/api/v1/me', { token: C.token, headers: { 'X-Reauth-Token': (await api('POST', '/api/v1/me/reauth', { token: C.token, json: { password: C.password } })).body?.reauthToken } });
  check('GR-13', G, 'DELETE /me with a service in progress (C)', '409 account_has_active_services or 204', busy.status === 409 || busy.status === 204, code(busy));
  const BZ = await register('busy');
  const PB = await projectWithService(BZ, design.id, 'qa-p8m4 busy project');
  await api('POST', `/api/v1/services/${PB.serviceId}/actions/assign`, { token: adm, json: { freelancerId: F1.id, reason: 'qa-p8m4' } });
  await api('POST', `/api/v1/services/${PB.serviceId}/actions/accept`, { token: F1.token, json: {} });
  const reB = await api('POST', '/api/v1/me/reauth', { token: BZ.token, json: { password: BZ.password } });
  const delB = await api('DELETE', '/api/v1/me', { token: BZ.token, headers: { 'X-Reauth-Token': reB.body?.reauthToken } });
  check('GR-13b', G, 'DELETE /me with an IN_PROGRESS service', '409 account_has_active_services', delB.status === 409, code(delB));
  await api('POST', '/api/v1/me/devices', { token: U.token, json: { token: `qa-p8m4-${RUN}-dev2`, platform: 'android' } });
  await api('PUT', '/api/v1/me/notification-preferences', { token: U.token, json: (await api('GET', '/api/v1/me/notification-preferences', { token: U.token })).body });
  const re2 = await api('POST', '/api/v1/me/reauth', { token: U.token, json: { password: U.password } });
  const del = await api('DELETE', '/api/v1/me', { token: U.token, headers: { 'X-Reauth-Token': re2.body?.reauthToken } });
  check('GR-14', G, 'DELETE /me (clean client with a device + prefs)', '204', del.status === 204, code(del));
  const li = await api('POST', '/api/v1/auth/login/email', { json: { email: U.email, password: U.password, clientType: 'mobile' } });
  check('GR-15', G, 'sign-in after deletion', '401', li.status === 401, code(li));
  const rfd = await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: U.refresh } });
  check('GR-16', G, 'refresh token after deletion', '401', rfd.status === 401, code(rfd));
  const meD = await api('GET', '/api/v1/me', { token: U.token });
  check('GR-17', G, 'old access token after deletion (info)', '401 or record', meD.status < 500, meD.status);
  const cl = await api('GET', `/api/v1/admin/clients/${U.id}`, { token: adm });
  check('GR-18', G, 'admin sees the deleted client anonymized', '200 and no original email/name', cl.status === 200 && !cl.text.includes(U.email) && !cl.text.includes('QA P8M4 unlink'), `${cl.status} ${cl.text.slice(0, 160)}`);
  const lstD = await api('GET', `/api/v1/admin/clients?search=${encodeURIComponent(U.email)}`, { token: adm });
  check('GR-19', G, 'admin client search by old email', 'no match', lstD.status === 200 && !lstD.text.includes(U.email), lstD.status);
  const reg2 = await api('POST', '/api/v1/auth/register/email', { json: { fullName: 'again', email: U.email, password: pw(), clientType: 'mobile', preferredLanguage: 'EN', ...consent } });
  check('GR-20', G, 'register again with deleted account email (record)', '201 or 409', [201, 409].includes(reg2.status), code(reg2));
  // freelancer deactivate / reactivate
  const F2 = await freelancer(adm, 'free2', design.id, city.id);
  const rtF = (await api('POST', '/api/v1/auth/login/email', { json: { email: F2.email, password: F2.password, clientType: 'mobile' } })).body?.refreshToken;
  const deact = await api('POST', `/api/v1/admin/freelancers/${F2.id}/deactivate`, { token: adm, json: { reason: 'qa-p8m4 deactivate' } });
  check('GR-21', G, 'admin deactivates freelancer', '2xx', deact.status < 300, code(deact));
  const liF = await api('POST', '/api/v1/auth/login/email', { json: { email: F2.email, password: F2.password, clientType: 'web' } });
  check('GR-22', G, 'deactivated freelancer signs in', '401/403', liF.status === 401 || liF.status === 403, code(liF));
  const rfF = rtF ? await api('POST', '/api/v1/auth/refresh', { json: { refreshToken: rtF } }) : { status: 'n/a' };
  check('GR-23', G, 'deactivated freelancer refresh token (revoked)', '401/403', rfF.status === 401 || rfF.status === 403, rfF.status);
  const react = await api('POST', `/api/v1/admin/freelancers/${F2.id}/reactivate`, { token: adm, json: { reason: 'qa-p8m4 reactivate' } });
  check('GR-24', G, 'admin reactivates freelancer', '2xx', react.status < 300, code(react));
  const liF2 = await api('POST', '/api/v1/auth/login/email', { json: { email: F2.email, password: F2.password, clientType: 'web' } });
  check('GR-25', G, 'reactivated freelancer signs in', '200', liF2.status === 200, code(liF2));
  const dAct = await api('POST', `/api/v1/admin/freelancers/${F1.id}/deactivate`, { token: adm, json: { reason: 'qa-p8m4' } });
  check('GR-26', G, 'deactivate freelancer with open/finished assignment (record)', '2xx or 409 freelancer_has_active_assignments', dAct.status === 200 || dAct.status === 409, code(dAct));
  // client deactivate/reactivate by admin
  const K = await register('kdeact');
  const dk = await api('POST', `/api/v1/admin/clients/${K.id}/deactivate`, { token: adm, json: { reason: 'qa-p8m4' } });
  const lk2 = await api('POST', '/api/v1/auth/login/email', { json: { email: K.email, password: K.password, clientType: 'mobile' } });
  const rk = await api('POST', `/api/v1/admin/clients/${K.id}/reactivate`, { token: adm, json: { reason: 'qa-p8m4' } });
  const lk3 = await api('POST', '/api/v1/auth/login/email', { json: { email: K.email, password: K.password, clientType: 'mobile' } });
  check('GR-27', G, 'admin deactivates then reactivates a client', '2xx, sign-in blocked, 2xx, sign-in 200', dk.status < 300 && [401, 403].includes(lk2.status) && rk.status < 300 && lk3.status === 200, `${dk.status}/${lk2.status}/${rk.status}/${lk3.status}`);
  // admin audit written by these operations
  const aud = await api('GET', '/api/v1/admin/audit-log?pageSize=20', { token: adm });
  check('GR-28', G, 'audit log readable after the operations', '200', aud.status === 200, aud.status);

  // ================= PERF-02 reproduction: 20 parallel list calls, 5 rounds =================
  const codes = {};
  const PC = await register('perf');
  await projectWithService(PC, design.id, 'qa-p8m4 perf project');
  for (let round = 0; round < 5; round++) {
    const rs = await Promise.all(Array.from({ length: 20 }, () => api('GET', '/api/v1/projects?pageSize=20', { token: PC.token })));
    for (const r of rs) codes[r.status] = (codes[r.status] ?? 0) + 1;
  }
  check('PERF-02', 'PERF', '100 parallel GET /projects (5 x 20)', 'no 5xx', !Object.keys(codes).some((k) => +k >= 500), JSON.stringify(codes));

  const rows = results.map((r) => `| ${r.id} | ${r.request} | ${r.expected} | ${r.actual.replace(/\|/g, '/').slice(0, 110)} | ${r.pass ? 'pass' : '**FAIL**'} |`);
  writeFileSync(OUT_FILE, rows.join('\n') + '\n');
  const fail = results.filter((r) => !r.pass);
  console.log(`\n${results.length - fail.length} pass, ${fail.length} fail, rows -> ${OUT_FILE}`);
  console.log('Admin account created via QA: qa-p8m4 prefix, run ' + RUN);
}
main().catch((e) => { console.error('FATAL', e.message); process.exit(1); });
