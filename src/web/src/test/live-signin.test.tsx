/**
 * Live sign-in check against a running API (M3 done-when): a seeded admin and a client sign in
 * through the real sign-in page and land on their role's home, in Arabic (RTL) and English (LTR).
 * Skipped unless VERIFY_API_URL is set. Run it with `npm run verify:signin` (scripts/verify-signin.mjs),
 * which prepares the users and passes the credentials as environment variables only.
 */
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, describe, expect, it } from 'vitest';
import i18n, { setLanguage } from '../shared/lib/i18n';
import { AuthProvider } from '../features/auth/AuthContext';
import { tokenStore } from '../api/tokens';
import { routes } from '../app/routes';
import ar from '../locales/ar/common.json';
import en from '../locales/en/common.json';

const env = process.env;
const live = !!env.VERIFY_API_URL;

const allUsers = [
  { role: 'admin', email: env.VERIFY_ADMIN_EMAIL ?? '', password: env.VERIFY_ADMIN_PASSWORD ?? '', home: '/admin' },
  { role: 'client', email: env.VERIFY_CLIENT_EMAIL ?? '', password: env.VERIFY_CLIENT_PASSWORD ?? '', home: '/client' },
  { role: 'freelancer', email: env.VERIFY_FREELANCER_EMAIL ?? '', password: env.VERIFY_FREELANCER_PASSWORD ?? '', home: '/freelancer' },
];
// The freelancer case runs only when the caller (scripts/smoke.ps1) created one.
const users = allUsers.filter((u) => u.role !== 'freelancer' || (u.email && u.password));

/** File names start with yyyyMMddTHHmmssfff (UTC). */
function fileTime(name: string): number {
  const m = /^(\d{4})(\d{2})(\d{2})T(\d{2})(\d{2})(\d{2})(\d{3})/.exec(name);
  return m ? Date.UTC(+m[1], +m[2] - 1, +m[3], +m[4], +m[5], +m[6], +m[7]) : 0;
}

/** Newest admin-mfa email code sent to `to` since `since` (ms), from the dev outbox (VERIFY_OUTBOX or the default folder). */
async function outboxCode(to: string, since: number): Promise<string> {
  const dir = join(env.VERIFY_OUTBOX ?? join(env.LOCALAPPDATA ?? '', 'Platform', 'dev-outbox'), 'email');
  for (let i = 0; i < 40; i++) {
    if (existsSync(dir)) {
      const files = readdirSync(dir).filter((f) => f.endsWith(`-${to}.json`)).sort().reverse();
      for (const f of files) {
        if (fileTime(f) < since) break;
        const m = JSON.parse(readFileSync(join(dir, f), 'utf8')) as { Template?: string; Data?: { code?: string } };
        if (m.Template === 'admin-mfa' && m.Data?.code) return m.Data.code;
      }
    }
    await new Promise((r) => setTimeout(r, 400));
  }
  throw new Error(`no admin-mfa email for ${to} in the outbox`);
}

const langs = [
  { lng: 'ar', dir: 'rtl', labels: ar.auth },
  { lng: 'en', dir: 'ltr', labels: en.auth },
] as const;

afterEach(() => {
  cleanup();
  tokenStore.clear();
});

describe.skipIf(!live)('live sign-in against the API', () => {
  for (const { lng, dir, labels } of langs) {
    for (const u of users) {
      it(`${u.role} signs in (${lng}) and lands on ${u.home}`, async () => {
        await setLanguage(lng);
        expect(document.documentElement.lang).toBe(lng);
        expect(document.documentElement.dir).toBe(dir);
        expect(i18n.t('auth.submit')).toBe(labels.submit);

        const router = createMemoryRouter(routes, { initialEntries: ['/auth/sign-in'] });
        render(
          <AuthProvider>
            <RouterProvider router={router} />
          </AuthProvider>,
        );
        const user = userEvent.setup();
        await user.type(await screen.findByLabelText(labels.email), u.email);
        await user.type(screen.getByLabelText(labels.password), u.password);
        const clickedAt = Date.now() - 2000;
        await user.click(screen.getByRole('button', { name: labels.submit }));

        if (u.role === 'admin') {
          // Admin sign-in has a second step: the code arrives by email (dev outbox).
          await waitFor(() => expect(router.state.location.pathname).toBe('/auth/mfa'), { timeout: 15000 });
          const code = await outboxCode(u.email, clickedAt);
          await user.type(await screen.findByLabelText(labels.code), code);
          await user.click(screen.getByRole('button', { name: labels.verify }));
        }

        await waitFor(() => expect(router.state.location.pathname).toBe(u.home), { timeout: 15000 });
        expect(tokenStore.access).toBeTruthy();
        // dir is the sign-in page's; after sign-in the app switches to the account's preferred language (B1), so the end language is logged separately.
        console.log(`LIVE ${u.role} ${lng} dir=${dir} -> ${router.state.location.pathname} (UI after sign-in: ${document.documentElement.lang} ${document.documentElement.dir})`);
      }, 30000);
    }
  }
});
