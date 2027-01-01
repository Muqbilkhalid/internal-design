import { act, render, screen, within } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { vi } from 'vitest';
import { AuthProvider } from '../features/auth/AuthContext';
import type { SessionUser } from '../features/auth/roles';
import { routes } from '../app/routes';

export const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
export const problem = (status: number, code: string, errors?: Record<string, string[]>) =>
  new Response(JSON.stringify({ status, code, title: code, errors }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });
export const empty = (status = 204) => new Response(null, { status });
/** 401 of an expired/missing access token: like the API's JWT challenge it carries WWW-Authenticate. */
export const expired = () =>
  new Response(JSON.stringify({ status: 401, code: 'token_expired', title: 'token_expired' }), {
    status: 401,
    headers: { 'Content-Type': 'application/problem+json', 'WWW-Authenticate': 'Bearer error="invalid_token", error_description="The token expired"' },
  });
/** Moves fake timers forward second by second, letting React render between the ticks (countdowns). */
export async function tick(seconds: number) {
  for (let i = 0; i < seconds; i++) await act(() => vi.advanceTimersByTimeAsync(1000));
}

export const tokens = { accessToken: 'access-1', expiresIn: 900, refreshToken: null, tokenType: 'Bearer' };
export const me = (roles: string[] = ['Client'], extra: Record<string, unknown> = {}) => ({
  id: '11111111-1111-1111-1111-111111111111',
  fullName: 'Test User',
  email: 'u@example.com',
  emailConfirmed: true,
  emailVerified: true,
  preferredLanguage: 'AR',
  status: 'ACTIVE',
  roles,
  ...extra,
});
export const mfaChallenge = {
  mfaRequired: true,
  mfaToken: 'mfa-token-1',
  channel: 'email',
  maskedTarget: 'a***@example.com',
  expiresInSeconds: 300,
  resendAfterSeconds: 60,
};

export interface Call {
  method: string;
  path: string;
  auth: string | null;
  credentials: string;
  reauth: string | null;
  idempotency: string | null;
  query: URLSearchParams;
  body: Record<string, unknown> | null;
}
type Handler = (call: Call) => Response | Promise<Response>;

/** Replaces fetch: `handlers` are keyed "METHOD /path". Unknown calls answer 404 and are recorded. */
export function mockApi(handlers: Record<string, Handler>): Call[] {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: Request) => {
      const text = await input.clone().text();
      const call: Call = {
        method: input.method,
        path: new URL(input.url).pathname,
        auth: input.headers.get('Authorization'),
        credentials: input.credentials,
        reauth: input.headers.get('X-Reauth-Token'),
        idempotency: input.headers.get('Idempotency-Key'),
        query: new URL(input.url).searchParams,
        body: text ? (JSON.parse(text) as Record<string, unknown>) : null,
      };
      calls.push(call);
      const handler = handlers[`${call.method} ${call.path}`];
      return handler ? handler(call) : problem(404, 'not_found');
    }),
  );
  return calls;
}

/** Renders the app at `path`. `user` undefined = restore the session with the refresh cookie. */
export function renderApp(path: string | { pathname: string; state?: unknown }, user?: SessionUser | null) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <AuthProvider initialUser={user}>
      <RouterProvider router={router} />
    </AuthProvider>,
  );
  return router;
}

/** The digits now shown in the code boxes. */
export function codeValue(): string {
  const group = screen.getByRole('group', { name: /^(Code|الرمز)/ });
  return within(group)
    .getAllByRole('textbox')
    .map((b) => (b as HTMLInputElement).value)
    .join('');
}

/** CR-6: the code boxes. Focuses the first box and types the digits; the last one sends the code (no Verify button). */
export async function typeCode(user: { click: (el: Element) => Promise<void>; keyboard: (keys: string) => Promise<void> }, code: string) {
  const group = await screen.findByRole('group', { name: /^(Code|الرمز)/ });
  await user.click(within(group).getAllByRole('textbox')[0]!);
  await user.keyboard(code);
}
