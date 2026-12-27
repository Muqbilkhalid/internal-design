// M3 live sign-in check. Usage: npm run verify:signin [-- http://localhost:5189]
// Needs the API running on dsr_dev. Sets fresh random passwords for the seeded admin and a test client
// (through Platform.DbTool set-password / the register endpoint) and passes them to the live Vitest test
// through environment variables only. Passwords are never printed or written to a file.
import { spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';

const base = (process.argv[2] ?? 'http://localhost:5189').replace(/\/$/, '');
const webDir = fileURLToPath(new URL('..', import.meta.url));
const dbTool = fileURLToPath(new URL('../../api/tools/Platform.DbTool/Platform.DbTool.csproj', import.meta.url));
const adminEmail = process.env.VERIFY_ADMIN_EMAIL ?? 'admin@dsr.local';
const clientEmail = process.env.VERIFY_CLIENT_EMAIL ?? 'm3-verify-client@dsr.local';
const newPassword = () => `Vf!${randomBytes(12).toString('hex')}aZ9`;

async function setPassword(email, password) {
  const r = spawnSync('dotnet', ['run', '--project', dbTool, '--', 'set-password', '--email', email], {
    env: { ...process.env, DSR_NEW_PASSWORD: password },
    encoding: 'utf8',
  });
  const out = `${r.stdout}${r.stderr}`.trim().split('\n').pop();
  console.log(`set-password ${email}: exit ${r.status} (${out})`);
  if (r.status !== 0) process.exit(1);
}

const health = await fetch(`${base}/health/live`).catch(() => null);
console.log(`GET ${base}/health/live -> ${health?.status ?? 'unreachable'}`);
if (!health?.ok) process.exit(1);

const adminPassword = newPassword();
await setPassword(adminEmail, adminPassword);

const clientPassword = newPassword();
const reg = await fetch(`${base}/api/v1/auth/register/email`, {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({
    fullName: 'M3 Verify Client', email: clientEmail, password: clientPassword, preferredLanguage: 'AR',
    clientType: 'web', acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0',
    marketingOptIn: false,
  }),
});
console.log(`POST /api/v1/auth/register/email ${clientEmail} -> ${reg.status}`);
if (reg.status !== 201) await setPassword(clientEmail, clientPassword); // already registered: reset its password
await ensureVerified(clientEmail, clientPassword, Date.now() - 5000);

// p8 M7: an email sign-up can't sign in before its 6-digit code is verified. The code is read from the dev outbox
// (%LOCALAPPDATA%\Platform\dev-outbox\email, dev/staging only); it is never printed.
async function ensureVerified(email, password, since) {
  const post = (path, body) => fetch(`${base}/api/v1/auth/${path}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  const probe = await post('login/email', { email, password, clientType: 'mobile' });
  if (probe.status !== 403) return;
  if (reg.status !== 201) await post('verify-email/resend', { email });
  const { readdirSync, readFileSync, statSync } = await import('node:fs');
  const { join } = await import('node:path');
  const dir = join(process.env.LOCALAPPDATA ?? '', 'Platform', 'dev-outbox', 'email');
  for (let i = 0; i < 40; i++) {
    const files = readdirSync(dir).filter((f) => f.endsWith(`-${email}.json`))
      .map((f) => join(dir, f)).filter((f) => statSync(f).mtimeMs >= since).sort().reverse();
    for (const f of files) {
      const m = JSON.parse(readFileSync(f, 'utf8'));
      if (m.Template === 'email-verification') {
        const v = await post('verify-email', { email, code: m.Data.code });
        console.log(`POST /api/v1/auth/verify-email ${email} -> ${v.status}`);
        return;
      }
    }
    await new Promise((r) => setTimeout(r, 400));
  }
  console.log(`no verification email for ${email} in the dev outbox`);
  process.exit(1);
}

const t = spawnSync('npx', ['vitest', 'run', 'src/test/live-signin.test.tsx', '--reporter=verbose'], {
  cwd: webDir,
  shell: true,
  stdio: 'inherit',
  env: {
    ...process.env,
    VERIFY_API_URL: base,
    VITE_API_BASE_URL: base,
    VERIFY_ADMIN_EMAIL: adminEmail,
    VERIFY_ADMIN_PASSWORD: adminPassword,
    VERIFY_CLIENT_EMAIL: clientEmail,
    VERIFY_CLIENT_PASSWORD: clientPassword,
  },
});
process.exit(t.status ?? 1);
