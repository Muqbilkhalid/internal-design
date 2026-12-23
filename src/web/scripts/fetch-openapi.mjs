// Refreshes openapi.json from a running API (Development only exposes it).
// Usage: npm run api:fetch   (API_URL defaults to http://localhost:5189)
import { writeFile } from 'node:fs/promises';

const base = (process.argv[2] ?? process.env.API_URL ?? 'http://localhost:5189').replace(/\/$/, '');
const res = await fetch(`${base}/openapi/v1.json`);
if (!res.ok) {
  console.error(`GET ${base}/openapi/v1.json -> ${res.status}`);
  process.exit(1);
}
const doc = await res.json();
await writeFile(new URL('../openapi.json', import.meta.url), JSON.stringify(doc, null, 2) + '\n');
console.log(`openapi.json updated from ${base}`);
