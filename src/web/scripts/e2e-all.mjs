// Runs every browser-check group for one environment, one group x one language at a time, and writes a summary.
// Usage: npm run e2e:all:dev [-- --groups 2,3 --langs ar]     (same for e2e:all:staging)
// Each group goes through scripts/e2e.mjs (fresh admin password per group, never printed or written).
// Output: test-results/e2e-<env>/<env>-gN-<lang>.json (Playwright JSON), artifacts in test-results/e2e-<env>/gN-<lang>/,
//         summary test-results/e2e-<env>/summary.md and summary.json (gitignored folder).
import { spawnSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync, existsSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const args = process.argv.slice(2);
const envName = args[0];
if (!['dev', 'staging'].includes(envName)) {
  console.error('Usage: node scripts/e2e-all.mjs <dev|staging> [--groups 1,2] [--langs ar,en]');
  process.exit(2);
}
const opt = (name, def) => {
  const i = args.indexOf(name);
  return i > 0 && args[i + 1] ? args[i + 1].split(',') : def;
};
const groups = opt('--groups', ['1', '2', '3', '4', '5', '6', '7']);
const langs = opt('--langs', ['ar', 'en']);

const webDir = fileURLToPath(new URL('..', import.meta.url));
const runner = fileURLToPath(new URL('./e2e.mjs', import.meta.url));
const outDir = join(webDir, 'test-results', `e2e-${envName}`);
mkdirSync(outDir, { recursive: true });

const rows = [];
const collect = (suite, file, run) => {
  for (const s of suite.suites ?? []) collect(s, s.file ?? file, run);
  for (const spec of suite.specs ?? []) {
    for (const t of spec.tests ?? []) {
      const results = t.results ?? [];
      const last = results[results.length - 1] ?? {};
      const failed = results.find((r) => r.status !== 'passed' && r.status !== 'skipped');
      const id = (spec.title.match(/B1-WEB-\d+/) ?? [spec.title])[0];
      rows.push({
        run,
        id,
        title: spec.title,
        file: spec.file ?? file,
        lang: t.projectName,
        outcome: t.status, // expected | unexpected | flaky | skipped
        // eslint-disable-next-line no-control-regex
        error: failed?.error?.message?.split('\n').find((l) => l.trim())?.replace(/\u001b\[[0-9;]*m/g, '').slice(0, 220) ?? '',
        evidence: (last.attachments ?? failed?.attachments ?? []).filter((a) => a.path).map((a) => a.path),
      });
    }
  }
};

for (const g of groups) {
  for (const lang of langs) {
    const run = `g${g}-${lang}`;
    const json = join(outDir, `${envName}-${run}.json`);
    if (existsSync(json)) rmSync(json);
    const started = Date.now();
    const r = spawnSync(
      process.execPath,
      [runner, envName, '--grep', `@group${g}`, '--project', lang, '--reporter=json', '--output', join(outDir, run)],
      { cwd: webDir, encoding: 'utf8', env: { ...process.env, PLAYWRIGHT_JSON_OUTPUT_NAME: json }, maxBuffer: 64 * 1024 * 1024 },
    );
    const secs = Math.round((Date.now() - started) / 1000);
    if (!existsSync(json)) {
      rows.push({ run, id: `@group${g}`, title: 'run failed', lang, outcome: 'not-run', error: `${r.stdout ?? ''}${r.stderr ?? ''}`.trim().split('\n').slice(-2).join(' ').slice(0, 220), evidence: [] });
      console.log(`${run}: NOT RUN (exit ${r.status}, ${secs}s)`);
      continue;
    }
    const before = rows.length;
    collect(JSON.parse(readFileSync(json, 'utf8')), '', run);
    const mine = rows.slice(before);
    const bad = mine.filter((x) => x.outcome === 'unexpected').map((x) => x.id);
    const flaky = mine.filter((x) => x.outcome === 'flaky').map((x) => x.id);
    console.log(`${run}: ${mine.length - bad.length}/${mine.length} pass (${secs}s)${bad.length ? ' FAIL ' + bad.join(',') : ''}${flaky ? (flaky.length ? ' flaky ' + flaky.join(',') : '') : ''}`);
  }
}

const mark = (o) => ({ expected: 'P', flaky: 'P*', unexpected: 'F', skipped: 'S', 'not-run': 'NR' })[o] ?? o;
const lines = [`# e2e summary: ${envName} (${new Date().toISOString()})`, '', '| Check | Lang | Result | Run | Error | Evidence |', '|---|---|---|---|---|---|'];
for (const x of rows) lines.push(`| ${x.id} | ${x.lang} | ${mark(x.outcome)} | ${x.run} | ${x.error.replaceAll('|', '/')} | ${x.evidence.join('<br>')} |`);
const count = (o) => rows.filter((x) => x.outcome === o).length;
lines.push('', `Totals: ${count('expected')} pass, ${count('flaky')} pass after retry, ${count('unexpected')} fail, ${count('not-run')} runs not run, ${count('skipped')} skipped.`);
writeFileSync(join(outDir, 'summary.md'), lines.join('\n') + '\n');
writeFileSync(join(outDir, 'summary.json'), JSON.stringify(rows, null, 2));
console.log(lines.at(-1));
console.log(`summary: ${join(outDir, 'summary.md')}`);
process.exit(count('unexpected') + count('not-run') > 0 ? 1 : 0);
