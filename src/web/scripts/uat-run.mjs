// UAT dry run helper: runs Playwright against local staging (web :5301, API :5300).
// The uat-admin password is read from the local UAT file at run time and given to the child process only
// (never printed, never written). Usage: node scripts/uat-run.mjs e2e/uat/survey --project en
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const webDir = fileURLToPath(new URL('..', import.meta.url));
const file = path.join(process.env.LOCALAPPDATA ?? '', 'dsr', 'uat', 'uat-accounts.md');
const line = readFileSync(file, 'utf8').split('\n').find((l) => l.includes('uat-admin@dsr.local'));
const adminPw = line?.split('|').map((c) => c.trim().replace(/`/g, ''))[2] ?? '';
const env = { ...process.env, PW_BASE_URL: 'http://localhost:5301', PW_API_URL: 'http://localhost:5300', PW_ADMIN_EMAIL: 'uat-admin@dsr.local', PW_ADMIN_PASSWORD: adminPw };
const r = spawnSync('npx', ['playwright', 'test', '--reporter=line', ...process.argv.slice(2)], { cwd: webDir, env, stdio: 'inherit', shell: true });
process.exit(r.status ?? 1);
