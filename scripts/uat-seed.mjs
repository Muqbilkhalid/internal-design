#!/usr/bin/env node
// p8 M6 t1: seeds the UAT demo accounts and projects on LOCAL STAGING (http://localhost:5300) through the API.
// Re-runnable: existing accounts are kept, missing ones are created, projects are created only for a client that has none.
// Passwords are generated here and written ONLY to %LOCALAPPDATA%\dsr\uat\uat-accounts.md (outside the repo). Nothing secret is printed.
// Usage: node scripts/uat-seed.mjs        (optional env: QA_ADMIN_PASSWORD for admin@dsr.local; otherwise set through DbTool, staging secrets id)
//        node scripts/uat-seed.mjs --reset-passwords   (new passwords for every uat- account that already exists, through DbTool)
import { readdirSync, readFileSync, writeFileSync, statSync, mkdirSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import crypto from 'node:crypto';

const API = 'http://localhost:5300';
const BOOT_ADMIN = process.env.QA_ADMIN_EMAIL || 'admin@dsr.local';
const OUTBOX = join(process.env.LOCALAPPDATA || '', 'Platform', 'dev-outbox');
const DIR = join(process.env.LOCALAPPDATA || '', 'dsr', 'uat');
const FILE = join(DIR, 'uat-accounts.md');
const RESET = process.argv.includes('--reset-passwords');
const pw = () => 'Uat!' + crypto.randomBytes(12).toString('base64url') + 'aZ9';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const consent = { acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0' };
const mobile = () => '+9665' + Math.floor(10000000 + Math.random() * 89999999);

const ACCOUNTS = [
  { email: 'uat-admin@dsr.local', role: 'Admin', lang: 'EN', name: 'UAT Admin' },
  { email: 'uat-client-ar@dsr.local', role: 'Client', lang: 'AR', name: 'عميل تجريبي' },
  { email: 'uat-client-en@dsr.local', role: 'Client', lang: 'EN', name: 'UAT Client EN' },
  { email: 'uat-designer@dsr.local', role: 'Freelancer (Designer + Implementer)', lang: 'AR', name: 'UAT Designer' },
  { email: 'uat-implementer@dsr.local', role: 'Freelancer (Implementer)', lang: 'EN', name: 'UAT Implementer' },
];

async function api(method, path, { token, json } = {}) {
  const h = {}; let body;
  if (token) h.Authorization = `Bearer ${token}`;
  if (json !== undefined) { h['Content-Type'] = 'application/json'; body = JSON.stringify(json); }
  const r = await fetch(API + path, { method, headers: h, body });
  const text = await r.text(); let j = null; try { j = JSON.parse(text); } catch { /* not json */ }
  return { status: r.status, body: j, text };
}
async function outboxMail(to, template, since, kind = 'email') {
  const dir = join(OUTBOX, kind);
  for (let i = 0; i < 40; i++) {
    let files = []; try { files = readdirSync(dir).filter((f) => f.endsWith(`-${to}.json`) && statSync(join(dir, f)).mtimeMs >= since).sort().reverse(); } catch { /* none */ }
    for (const f of files) { const m = JSON.parse(readFileSync(join(dir, f), 'utf8').replace(/^﻿/, '')); if ((m.Template ?? m.template) === template) return m.Data ?? m.data; }
    await sleep(400);
  }
  return null;
}
function setPasswordWithTool(email, password) {
  const tool = join(import.meta.dirname, '..', 'src', 'api', 'tools', 'Platform.DbTool');
  const r = spawnSync('dotnet', ['run', '--project', tool, '--', 'set-password', '--email', email], { env: { ...process.env, DSR_SECRETS_ID: 'dsr-platform-api-staging', DSR_NEW_PASSWORD: password }, encoding: 'utf8' });
  if (r.status !== 0 || !/Password updated/.test(r.stdout + r.stderr)) throw new Error(`DbTool set-password failed for ${email} (exit ${r.status})`);
}
function readPasswords() {
  const m = {}; if (!existsSync(FILE)) return m;
  for (const line of readFileSync(FILE, 'utf8').split('\n')) { const c = line.split('|').map((s) => s.trim()); if (c.length > 4 && c[1].startsWith('uat-')) m[c[1]] = c[2]; }
  return m;
}
function writePasswords(pws) {
  mkdirSync(DIR, { recursive: true });
  const rows = ACCOUNTS.map((a) => `| ${a.email} | ${pws[a.email] ?? ''} | ${a.role} | ${a.lang} |`).join('\n');
  writeFileSync(FILE, `# UAT accounts (local staging) - SECRET, never copy into the repo or docs\n\nWeb: http://localhost:5301  -  API: http://localhost:5300\nAdmin sign-in asks for an email code: open the newest file in %LOCALAPPDATA%\\Platform\\dev-outbox\\email (see docs/testing/uat/01-setup.md).\n\n| Email | Password | Role | Language |\n|---|---|---|---|\n${rows}\n`);
}
async function login(email, password, clientType = 'web') {
  const since = Date.now() - 2000;
  const r = await api('POST', '/api/v1/auth/login/email', { json: { email, password, clientType } });
  if (r.status !== 200) return null;
  if (r.body.mfaRequired) {
    const d = await outboxMail(email, 'admin-mfa', since);
    if (!d) throw new Error(`no admin-mfa mail for ${email}`);
    const v = await api('POST', '/api/v1/auth/mfa/verify', { json: { mfaToken: r.body.mfaToken, code: d.code } });
    return v.status === 200 ? v.body.accessToken : null;
  }
  return r.body.accessToken;
}

async function main() {
  const live = await api('GET', '/health/live').catch(() => null);
  if (!live || live.status !== 200) { console.error('Staging API not reachable on :5300.'); process.exit(2); }
  const pws = readPasswords();
  const exists = {};
  for (const a of ACCOUNTS) {
    // an unknown account answers 401 for any password; with a stored password a 200 proves it exists
    exists[a.email] = !!pws[a.email] && !!(await login(a.email, pws[a.email]));
  }
  const missing = ACCOUNTS.filter((a) => !exists[a.email]);

  // ---- admin ----
  const uatAdmin = ACCOUNTS[0];
  let adm = exists[uatAdmin.email] ? await login(uatAdmin.email, pws[uatAdmin.email]) : null;
  if (!adm) {
    let bp = process.env.QA_ADMIN_PASSWORD;
    if (!bp) { bp = pw(); setPasswordWithTool(BOOT_ADMIN, bp); }
    const boot = await login(BOOT_ADMIN, bp);
    if (!boot) throw new Error('bootstrap admin sign-in failed');
    const since = Date.now() - 2000;
    const inv = await api('POST', '/api/v1/admin/admins', { token: boot, json: { fullName: uatAdmin.name, email: uatAdmin.email, mobile: mobile(), preferredLanguage: 'EN' } });
    if (inv.status === 201) {
      const d = await outboxMail(uatAdmin.email, 'invitation', since);
      if (!d) throw new Error('no invitation mail for uat-admin');
      const p = pw();
      const a = await api('POST', '/api/v1/auth/invitations/accept', { json: { token: d.token, password: p, clientType: 'web', ...consent } });
      if (a.status !== 200) throw new Error(`admin invitation accept ${a.status} ${a.text.slice(0, 150)}`);
      pws[uatAdmin.email] = p;
    } else if (inv.status === 409) { // exists, password unknown: reset
      pws[uatAdmin.email] = pw(); setPasswordWithTool(uatAdmin.email, pws[uatAdmin.email]);
    } else throw new Error(`invite admin ${inv.status} ${inv.text.slice(0, 150)}`);
    writePasswords(pws);
    adm = await login(uatAdmin.email, pws[uatAdmin.email]);
    if (!adm) throw new Error('uat-admin sign-in failed');
    console.log('uat-admin ready');
  }

  // ---- lookups ----
  const cat = (await api('GET', '/api/v1/catalog/services')).body;
  const cities = (await api('GET', '/api/v1/lookups/cities')).body;
  const ptypes = (await api('GET', '/api/v1/lookups/property-types')).body;
  const isDesign = (c) => (c.type ?? '').toLowerCase() === 'design';
  const designs = cat.filter(isDesign), impls = cat.filter((c) => !isDesign(c));

  // ---- clients ----
  for (const a of ACCOUNTS.filter((x) => x.role === 'Client')) {
    if (exists[a.email]) continue;
    const password = pw(), since = Date.now() - 2000;
    const r = await api('POST', '/api/v1/auth/register/email', { json: { fullName: a.name, email: a.email, password, preferredLanguage: a.lang, clientType: 'web', ...consent, marketingOptIn: false } });
    if (r.status === 201) pws[a.email] = password;
    else if (r.status === 409) { pws[a.email] = password; setPasswordWithTool(a.email, password); }
    else throw new Error(`register ${a.email}: ${r.status} ${r.text.slice(0, 150)}`);
    writePasswords(pws);
    const m = await outboxMail(a.email, 'email-verification', since);
    if (m) await api('POST', '/api/v1/auth/verify-email', { json: { email: a.email, code: m.code } });
    console.log(`${a.email} ready`);
  }

  // ---- freelancers ----
  const fl = [
    [ACCOUNTS[3], ['Designer', 'Implementer'], cat.map((c) => c.id)],
    [ACCOUNTS[4], ['Implementer'], impls.map((c) => c.id)],
  ];
  for (const [a, roles, serviceIds] of fl) {
    if (exists[a.email]) continue;
    const since = Date.now() - 2000, password = pw();
    const c = await api('POST', '/api/v1/admin/freelancers', { token: adm, json: { fullName: a.name, email: a.email, mobile: mobile(), preferredLanguage: a.lang, cityIds: cities.slice(0, 2).map((x) => x.id), workRoles: roles, serviceIds } });
    if (c.status === 201) {
      const d = await outboxMail(a.email, 'invitation', since);
      if (!d) throw new Error(`no invitation mail for ${a.email}`);
      const acc = await api('POST', '/api/v1/auth/invitations/accept', { json: { token: d.token, password, clientType: 'web', ...consent } });
      if (acc.status !== 200) throw new Error(`accept ${a.email}: ${acc.status} ${acc.text.slice(0, 150)}`);
    } else if (c.status === 409) setPasswordWithTool(a.email, password);
    else throw new Error(`create ${a.email}: ${c.status} ${c.text.slice(0, 150)}`);
    pws[a.email] = password; writePasswords(pws);
    console.log(`${a.email} ready`);
  }

  if (RESET) {
    for (const a of ACCOUNTS) { if (exists[a.email]) { pws[a.email] = pw(); setPasswordWithTool(a.email, pws[a.email]); } }
    writePasswords(pws); console.log('passwords reset');
  }
  writePasswords(pws);
  void missing;

  // ---- demo projects for uat-client-ar ----
  const ar = ACCOUNTS[1], des = ACCOUNTS[3];
  const ct = await login(ar.email, pws[ar.email]), ft = await login(des.email, pws[des.email]);
  if (!ct || !ft) throw new Error('client or designer sign-in failed');
  const list = await api('GET', '/api/v1/projects', { token: ct });
  const have = (list.body?.items ?? list.body ?? []).length;
  if (have > 0) { console.log(`uat-client-ar already has ${have} project(s): projects not re-created`); return; }
  const meDes = (await api('GET', '/api/v1/me', { token: ft })).body;
  const mk = async (title, req, svcs, submit) => {
    const p = await api('POST', '/api/v1/projects', { token: ct, json: { title, propertyTypeId: ptypes[0].id, cityId: cities[0].id, totalAreaM2: 180, requirements: req, spaces: [], styleIds: [] } });
    if (p.status >= 300) throw new Error(`create project ${p.status} ${p.text.slice(0, 200)}`);
    for (const s of svcs) await api('POST', `/api/v1/projects/${p.body.id}/services`, { token: ct, json: { catalogServiceId: s.id, note: 'UAT demo' } });
    if (submit) { const s = await api('POST', `/api/v1/projects/${p.body.id}/submit`, { token: ct, json: {} }); if (s.status >= 300) throw new Error(`submit ${s.status} ${s.text.slice(0, 200)}`); }
    const full = await api('GET', `/api/v1/projects/${p.body.id}`, { token: ct });
    return { id: p.body.id, services: full.body.services ?? [] };
  };
  const assignAccept = async (sid) => {
    const a = await api('POST', `/api/v1/services/${sid}/actions/assign`, { token: adm, json: { freelancerId: meDes.id, reason: 'UAT demo' } });
    if (a.status >= 300) throw new Error(`assign ${a.status} ${a.text.slice(0, 200)}`);
    const c = await api('POST', `/api/v1/services/${sid}/actions/accept`, { token: ft, json: {} });
    if (c.status >= 300) throw new Error(`accept ${c.status} ${c.text.slice(0, 200)}`);
  };
  // 1) DRAFT
  await mk('UAT 1 - مسودة: فيلا حي النرجس', 'مشروع تجريبي: مسودة لم تُرسل بعد', [designs[0]], false);
  // 2) ACTIVE: one service in progress with uat-designer, one submitted and unassigned (admin queue)
  const p2 = await mk('UAT 2 - Active: Riyadh apartment', 'UAT demo: design in progress, one service waiting for assignment', [designs[0], designs[1] ?? designs[0]], true);
  await assignAccept(p2.services[0].id);
  // 3) DELIVERED: waiting for the client's review
  const p3 = await mk('UAT 3 - تسليم بانتظار العميل: مجلس', 'مشروع تجريبي: التصميم سُلّم وينتظر مراجعة العميل', [designs[2] ?? designs[0]], true);
  const s3 = p3.services[0].id;
  await assignAccept(s3);
  await api('POST', `/api/v1/services/${s3}/deliverables`, { token: ft, json: { url: 'https://example.com/uat-demo-design', title: 'UAT demo design link' } });
  const dv = await api('POST', `/api/v1/services/${s3}/actions/deliver`, { token: ft, json: { note: 'UAT demo round 1' } });
  if (dv.status >= 300) throw new Error(`deliver ${dv.status} ${dv.text.slice(0, 200)}`);
  console.log('3 demo projects created');
}
main().catch((e) => { console.error('UAT seed failed:', e.message); process.exit(1); });
