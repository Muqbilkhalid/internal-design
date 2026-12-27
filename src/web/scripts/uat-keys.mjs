// UAT dry run helper: prints locale keys/texts. Usage: node scripts/uat-keys.mjs <en|ar> <file> [filter-regex] [max]
import { readFileSync } from 'node:fs';
const [lng, file, filter, max] = process.argv.slice(2);
const o = JSON.parse(readFileSync(`src/locales/${lng}/${file}.json`, 'utf8'));
const flat = (x, p = '') => Object.entries(x).flatMap(([k, v]) => (typeof v === 'object' && v ? flat(v, p + k + '.') : [[p + k, v]]));
const re = filter ? new RegExp(filter, 'i') : null;
console.log(flat(o).filter(([k, v]) => !re || re.test(k) || re.test(String(v))).map(([k, v]) => `${k}=${v}`).join('\n').slice(0, Number(max ?? 6000)));
