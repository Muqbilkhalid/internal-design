// UAT dry run t8: deactivates the catalog service and lookup items the dry run created (names contain qa-p8m6).
import { test, expect } from '@playwright/test';
import { adminToken, req } from '../b2-support';

test('cleanup qa-p8m6 catalog and lookups', async () => {
  const tok = await adminToken();
  const items = (j: any): any[] => (Array.isArray(j) ? j : j?.items ?? j?.data ?? []); // eslint-disable-line @typescript-eslint/no-explicit-any
  const act = (s: any): boolean => !(s.isActive === false || s.active === false || /inactive|deactivated/i.test(String(s.status ?? ''))); // eslint-disable-line @typescript-eslint/no-explicit-any
  const log: string[] = [];
  const cat = await req('GET', '/api/v1/admin/catalog/services?active=true&pageSize=100', tok);
  log.push(`catalog ${cat.status} keys ${Object.keys(cat.json ?? {}).join(',')} n=${items(cat.json).length} sample ${JSON.stringify(items(cat.json)[0] ?? {}).slice(0, 200)}`);
  for (const s of items(cat.json)) if (JSON.stringify(s).includes('qa-p8m6') && act(s)) {
    const r = await req('POST', `/api/v1/admin/catalog/services/${s.id}/stop`, tok, {}, true); log.push(`stop ${s.code}: ${r.status}`);
  }
  for (const type of ['property-types', 'styles', 'space-types', 'cities']) {
    const l = await req('GET', `/api/v1/admin/lookups/${type}?active=true&pageSize=100`, tok);
    log.push(`${type} ${l.status} n=${items(l.json).length}`);
    for (const s of items(l.json)) if (JSON.stringify(s).includes('qa-p8m6') && act(s)) {
      const r = await req('POST', `/api/v1/admin/lookups/${type}/${s.id}/deactivate`, tok, {}, true); log.push(`deactivate ${type} ${s.code}: ${r.status}`);
    }
  }
  console.log(log.join('\n'));
  expect(true).toBe(true);
});
