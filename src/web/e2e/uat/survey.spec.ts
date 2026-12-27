// UAT dry run t8: survey of every screen the web UAT scripts use (what the live screens call things).
import { test, uatSignIn, snap, saveSnaps, type Snap } from './uat-support';

const SETS: Record<string, { email: string; pages: [string, string][] }> = {
  admin: { email: 'uat-admin@dsr.local', pages: [['home', '/admin'], ['queue', '/admin/queue'], ['freelancers', '/admin/freelancers'], ['freelancer-new', '/admin/freelancers/new'],
    ['clients', '/admin/clients'], ['admins', '/admin/admins'], ['catalog', '/admin/catalog'], ['lookups', '/admin/lookups'], ['ratings', '/admin/ratings'],
    ['audit', '/admin/audit-log'], ['search', '/admin/search'], ['notifications', '/admin/notifications'], ['account', '/admin/account']] },
  freelancer: { email: 'uat-designer@dsr.local', pages: [['home', '/freelancer'], ['offers', '/freelancer/offers'], ['work', '/freelancer/work'], ['projects', '/freelancer/projects'],
    ['notifications', '/freelancer/notifications'], ['prefs', '/freelancer/notifications/preferences'], ['account', '/freelancer/account']] },
  client: { email: 'uat-client-ar@dsr.local', pages: [['home', '/client'], ['projects', '/client/projects'], ['project-new', '/client/projects/new'],
    ['notifications', '/client/notifications'], ['prefs', '/client/notifications/preferences'], ['account', '/client/account']] },
};
test.describe.configure({ mode: 'serial' });
for (const [group, set] of Object.entries(SETS)) {
  test(`survey ${group}`, async ({ page, lng }) => {
    test.setTimeout(150_000);
    const res: Snap[] = [];
    await uatSignIn(page, lng, set.email);
    await snap(page, lng, group, 'after-sign-in', res);
    for (const [n, u] of set.pages) { await page.goto(u); await snap(page, lng, group, n, res); }
    const first = async (list: string, prefix: string): Promise<string | null> => {
      await page.goto(list); await page.waitForTimeout(1000);
      return page.locator(`a[href^="${prefix}"]`).first().getAttribute('href', { timeout: 3000 }).catch(() => null);
    };
    if (group === 'admin') { const h = await first('/admin/queue', '/admin/services/'); if (h) { await page.goto(h); await snap(page, lng, group, 'service-detail', res); } }
    if (group === 'freelancer') {
      for (const [n, p] of [['offer-detail', '/freelancer/offers/'], ['work-detail', '/freelancer/work/'], ['project-detail', '/freelancer/projects/']] as const) {
        const h = await first(p.slice(0, -1), p); if (h) { await page.goto(h); await snap(page, lng, group, n, res); }
      }
    }
    if (group === 'client') {
      await page.goto('/client/projects'); await page.waitForTimeout(1000);
      const hrefs = await page.locator('a[href^="/client/projects/"]').evaluateAll((as) => as.map((a) => a.getAttribute('href') ?? ''));
      const uniq = [...new Set(hrefs.filter((h) => /\/client\/projects\/[0-9a-f-]{36}$/.test(h)))].slice(0, 3);
      for (let i = 0; i < uniq.length; i++) { await page.goto(uniq[i]); await snap(page, lng, group, `project-${i + 1}`, res); }
    }
    saveSnaps(group, lng, res);
  });
}
