// Browser checks without environment variables on the command line.
// Usage: npm run e2e:dev -- [playwright args]      e.g. npm run e2e:dev -- --grep @group1 --project ar
//        npm run e2e:staging -- --grep @group4 --project en
// 1. makes a fresh random admin password in memory, 2. sets it through Platform.DbTool set-password for the
// environment (child process, password in the child's env only), 3. runs Playwright with PW_* in the child's env only.
// The password is never printed, never written to a file, never on a command line. Each call sets a new one.
// Listing (--list) runs nothing, so the password step is skipped.
import { spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const ENVS = {
  dev: { web: 'http://localhost:5180', api: 'http://localhost:5189', secretsId: null },
  staging: { web: 'http://localhost:5301', api: 'http://localhost:5300', secretsId: 'dsr-platform-api-staging' },
};

const [envName, ...pwArgs] = process.argv.slice(2);
const e = ENVS[envName];
if (!e) {
  console.error('Usage: node scripts/e2e.mjs <dev|staging> [playwright args...]');
  process.exit(2);
}

const webDir = fileURLToPath(new URL('..', import.meta.url));
const dbTool = fileURLToPath(new URL('../../api/tools/Platform.DbTool/Platform.DbTool.csproj', import.meta.url));
const adminEmail = process.env.PW_ADMIN_EMAIL ?? 'admin@dsr.local';
const listOnly = pwArgs.includes('--list');

const env = {
  ...process.env,
  PW_BASE_URL: process.env.PW_BASE_URL ?? e.web,
  PW_API_URL: process.env.PW_API_URL ?? e.api,
  PW_ADMIN_EMAIL: adminEmail,
};

if (listOnly) {
  delete env.PW_ADMIN_PASSWORD;
} else {
  const password = `Pw!${randomBytes(12).toString('hex')}aZ9`;
  const dbEnv = { ...process.env, DSR_NEW_PASSWORD: password };
  if (e.secretsId) dbEnv.DSR_SECRETS_ID = e.secretsId;
  else delete dbEnv.DSR_SECRETS_ID;
  const r = spawnSync('dotnet', ['run', '--project', dbTool, '--', 'set-password', '--email', adminEmail], {
    env: dbEnv,
    encoding: 'utf8',
  });
  const last = `${r.stdout ?? ''}${r.stderr ?? ''}`.trim().split('\n').pop()?.replaceAll(password, '***');
  console.log(`set-password ${adminEmail} (${envName}): exit ${r.status} (${last})`);
  if (r.status !== 0) process.exit(1);
  env.PW_ADMIN_PASSWORD = password;
}

const cli = createRequire(import.meta.url).resolve('@playwright/test/cli');
const t = spawnSync(process.execPath, [cli, 'test', ...pwArgs], { cwd: webDir, stdio: 'inherit', env });
process.exit(t.status ?? 1);
