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
