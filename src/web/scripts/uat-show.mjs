// UAT dry run helper: prints the recorded text of some pages. Usage: node scripts/uat-show.mjs admin en page1,page2 [maxChars]
import { readFileSync } from 'node:fs';
const [group, lng, names, max] = process.argv.slice(2);
const r = JSON.parse(readFileSync(`test-results/uat/survey-${group}-${lng}.json`, 'utf8'));
for (const n of names.split(',')) {
  const p = r.find((x) => x.name === n);
  if (!p) { console.log(`## ${n}: (none)`); continue; }
  console.log(`## ${n} ${p.url} ${p.dir}/${p.lang}${p.rawKey ? ' RAWKEY' : ''}${lng === 'ar' && p.arabicDigits ? ' AR-DIGITS' : ''}`);
  if (max) console.log(p.text.slice(0, Number(max)));
  else console.log(' H:', p.h.join(' | '), '\n B:', [...new Set(p.buttons)].slice(0, 20).join(' | '));
}
