import fs from 'node:fs';
for (const lng of ['en', 'ar']) {
  const target = `src/locales/${lng}/common.json`;
  const base = JSON.parse(fs.readFileSync(target, 'utf8'));
  const add = JSON.parse(fs.readFileSync(`scripts/admin-${lng}.tmp.json`, 'utf8'));
  base.errors = { ...base.errors, ...add.errors };
  base.admin = add.admin;
  fs.writeFileSync(target, JSON.stringify(base, null, 2) + '\n');
}
