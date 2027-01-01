import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { empty, json, me, mockApi, problem, renderApp, tick } from './helpers';

const client: SessionUser = { role: 'client', name: 'Sara Ali', email: 'sara@example.com', language: 'en' };
const logins = (over: Record<string, unknown> = {}) => ({
  password: true,
  mobile: '+966501234567',
  logins: [{ provider: 'google', email: 'sara@gmail.com', emailVerified: true, linkedAt: '2026-12-01T00:00:00Z' }],
  ...over,
});
const profile = (over: Record<string, unknown> = {}) => me(['Client'], { fullName: 'Sara Ali', preferredLanguage: 'EN', ...over });

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
  tokenStore.clear();
});

describe('account page', () => {
  it('shows the profile and the linked logins, with the not-configured state for Apple', async () => {
    mockApi({ 'GET /api/v1/me/logins': () => json(logins()) });
    renderApp('/client/account', client);
    expect(await screen.findByDisplayValue('Sara Ali')).toBeInTheDocument();
    expect(await screen.findByDisplayValue('+966501234567')).toBeInTheDocument();
    expect(screen.getByText('Linked as sara@gmail.com')).toBeInTheDocument();
    // Apple is not linked and has no client id in tests: no link button, only the state text.
    expect(screen.getAllByText('Not configured in this environment').length).toBeGreaterThan(0);
    expect(screen.queryByRole('button', { name: 'Link' })).toBeNull();
  });

  it('edits the name with PATCH /me and keeps the current language', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'PATCH /api/v1/me': () => json(profile({ fullName: 'Sara Omar' })),
    });
    renderApp('/client/account', client);
    const user = userEvent.setup();
    const name = await screen.findByLabelText('Full name');
    await user.clear(name);
    await user.type(name, 'Sara Omar');
    await user.click(screen.getByRole('button', { name: 'Save changes' }));
    expect(await screen.findByText('Your changes were saved')).toBeInTheDocument();
    const patch = calls.find((c) => c.method === 'PATCH');
    expect(patch?.body).toEqual({ fullName: 'Sara Omar', preferredLanguage: 'EN' });
  });

  it('validates the name before sending', async () => {
    const calls = mockApi({ 'GET /api/v1/me/logins': () => json(logins()) });
    renderApp('/client/account', client);
    const user = userEvent.setup();
    await user.clear(await screen.findByLabelText('Full name'));
    await user.click(screen.getByRole('button', { name: 'Save changes' }));
    // Unchanged-and-empty form: the button is enabled only when dirty; an empty name is shown as an error.
    expect(await screen.findByText(/name/i, { selector: 'p' })).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'PATCH')).toBe(false);
  });

  it('saves the language on the server, then applies it and flips to RTL', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'PATCH /api/v1/me': () => json(profile({ preferredLanguage: 'AR' })),
    });
    renderApp('/client/account', client);
    await userEvent.setup().click(await screen.findByRole('button', { name: 'العربية', pressed: false }));
    await waitFor(() => expect(document.documentElement.dir).toBe('rtl'));
    expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({ fullName: 'Sara Ali', preferredLanguage: 'AR' });
    expect(await screen.findByText('حسابي', { selector: 'h1' })).toBeInTheDocument();
  });

  it('keeps the language when the server refuses', async () => {
    mockApi({ 'GET /api/v1/me/logins': () => json(logins()), 'PATCH /api/v1/me': () => problem(500, 'internal_error') });
    renderApp('/client/account', client);
    await userEvent.setup().click(await screen.findByRole('button', { name: 'العربية', pressed: false }));
    expect(await screen.findByText('The server had a problem. Try again later')).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('ltr');
  });
});

describe('linked logins', () => {
  it('unlinks Google after re-authentication with the password (token sent as X-Reauth-Token)', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'POST /api/v1/me/reauth': () => json({ reauthToken: 'rt-1', expiresInSeconds: 300 }),
      'DELETE /api/v1/me/logins/google': () => empty(),
    });
    renderApp('/client/account', client);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Unlink' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Password'), 'Secret123');
    await user.click(within(dialog).getByRole('button', { name: 'Unlink' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.find((c) => c.path === '/api/v1/me/reauth')?.body).toMatchObject({ password: 'Secret123', provider: null });
    expect(calls.find((c) => c.method === 'DELETE')?.reauth).toBe('rt-1');
    expect(screen.getAllByText('Not linked').length).toBeGreaterThan(0);
  });

  it('shows the error and keeps the login when the password is wrong', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'POST /api/v1/auth/refresh': () => json({ accessToken: 'access-2', expiresIn: 900, refreshToken: null, tokenType: 'Bearer' }),
      'POST /api/v1/me/reauth': () => problem(401, 'unauthenticated'),
    });
    renderApp('/client/account', client);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Unlink' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Password'), 'wrong');
    await user.click(within(dialog).getByRole('button', { name: 'Unlink' }));
    expect(await within(dialog).findByRole('alert')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);
    // L-2: a 401 without WWW-Authenticate is a wrong proof, not an expired token: no refresh, no second try
    expect(calls.filter((c) => c.path === '/api/v1/me/reauth')).toHaveLength(1);
    expect(calls.some((c) => c.path === '/api/v1/auth/refresh')).toBe(false);
  });

  it('still refreshes and retries a 401 that carries WWW-Authenticate', async () => {
    let first = true;
    const calls = mockApi({
      'GET /api/v1/me/logins': () => {
        if (first) {
          first = false;
          return new Response(null, { status: 401, headers: { 'WWW-Authenticate': 'Bearer error="invalid_token"' } });
        }
        return json(logins());
      },
      'POST /api/v1/auth/refresh': () => json({ accessToken: 'access-2', expiresIn: 900, refreshToken: null, tokenType: 'Bearer' }),
    });
    renderApp('/client/account', client);
    expect(await screen.findByRole('button', { name: 'Unlink' })).toBeInTheDocument();
    expect(calls.filter((c) => c.path === '/api/v1/auth/refresh')).toHaveLength(1);
    expect(calls.filter((c) => c.path === '/api/v1/me/logins')).toHaveLength(2);
  });

  it('SMS re-auth: the resend button counts down 60 s after a code was sent', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const calls = mockApi({
        'GET /api/v1/me/logins': () => json(logins({ password: false })),
        'POST /api/v1/me/reauth/otp': () => json({ expiresInSeconds: 300, resendAfterSeconds: 60 }),
      });
      renderApp('/client/account', client);
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
      await user.click(await screen.findByRole('button', { name: 'Unlink' }));
      const dialog = await screen.findByRole('dialog');
      await user.click(within(dialog).getByRole('button', { name: 'Send code' }));
      const waiting = await within(dialog).findByRole('button', { name: /Resend in \d+ s/ });
      expect(waiting).toBeDisabled();
      await tick(61);
      const again = await within(dialog).findByRole('button', { name: 'Send a new code' });
      expect(again).toBeEnabled();
      await user.click(again);
      await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/me/reauth/otp')).toHaveLength(2));
      expect(await within(dialog).findByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
    } finally {
      vi.useRealTimers();
    }
  });

  it('can re-authenticate with an SMS code when the account has no password', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins({ password: false })),
      'POST /api/v1/me/reauth/otp': () => json({ expiresInSeconds: 300, resendAfterSeconds: 60 }),
      'POST /api/v1/me/reauth': () => json({ reauthToken: 'rt-2', expiresInSeconds: 300 }),
      'DELETE /api/v1/me/logins/google': () => empty(),
    });
    renderApp('/client/account', client);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Unlink' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Send code' }));
    await user.type(await within(dialog).findByLabelText('Code'), '123456');
    await user.click(within(dialog).getByRole('button', { name: 'Unlink' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.find((c) => c.path === '/api/v1/me/reauth')?.body).toMatchObject({ otpCode: '123456', password: null });
  });

  it('disables unlinking the only sign-in method', async () => {
    mockApi({ 'GET /api/v1/me/logins': () => json(logins({ password: false, mobile: null })) });
    renderApp('/client/account', client);
    expect(await screen.findByRole('button', { name: 'Unlink' })).toBeDisabled();
    expect(screen.getByText(/only sign-in method/)).toBeInTheDocument();
  });

  it('shows an error with a retry when the list cannot be loaded', async () => {
    mockApi({ 'GET /api/v1/me/logins': () => problem(500, 'internal_error') });
    renderApp('/client/account', client);
    expect(await screen.findByText('The server had a problem. Try again later')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });
});

describe('delete account', () => {
  const confirmDelete = async () => {
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Delete my account' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Password'), 'Secret123');
    await user.click(within(dialog).getByRole('button', { name: 'Yes, delete my account' }));
    return dialog;
  };

  it('is offered to clients only', async () => {
    mockApi({ 'GET /api/v1/me/logins': () => json(logins()) });
    renderApp('/freelancer/account', { role: 'freelancer', name: 'F', language: 'en' });
    expect(await screen.findByText('Linked sign-in accounts')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete my account' })).toBeNull();
  });

  it('re-authenticates, deletes with the token, then signs out to the sign-in page', async () => {
    const calls = mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'POST /api/v1/me/reauth': () => json({ reauthToken: 'rt-3', expiresInSeconds: 300 }),
      'DELETE /api/v1/me': () => empty(),
      'POST /api/v1/auth/logout': () => empty(),
    });
    const router = renderApp('/client/account', client);
    await confirmDelete();
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/sign-in'));
    expect(calls.find((c) => c.method === 'DELETE')?.reauth).toBe('rt-3');
    expect(calls.some((c) => c.path === '/api/v1/auth/logout')).toBe(true);
    expect(tokenStore.access).toBeNull();
  });

  it('explains when active services block the deletion and stays signed in', async () => {
    mockApi({
      'GET /api/v1/me/logins': () => json(logins()),
      'POST /api/v1/me/reauth': () => json({ reauthToken: 'rt-4', expiresInSeconds: 300 }),
      'DELETE /api/v1/me': () => problem(409, 'account_has_active_services'),
    });
    const router = renderApp('/client/account', client);
    const dialog = await confirmDelete();
    expect(await within(dialog).findByText(/while a service is in progress/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/client/account');
  });
});

describe('data export', () => {
  it('downloads the personal data as a JSON file', async () => {
    const data = { generatedAt: '2026-12-20T10:00:00Z', profile: { fullName: 'Sara Ali' } };
    mockApi({ 'GET /api/v1/me/logins': () => json(logins()), 'GET /api/v1/me/export': () => json(data) });
    const createUrl = vi.fn(() => 'blob:x');
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: createUrl, revokeObjectURL: vi.fn() }));
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    renderApp('/client/account', client);
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Download my data' }));
    expect(await screen.findByText('Your data file was downloaded')).toBeInTheDocument();
    expect(createUrl).toHaveBeenCalledOnce();
    expect(click).toHaveBeenCalledOnce();
    click.mockRestore();
  });
});

describe('Arabic', () => {
  it('renders the account page in Arabic (RTL) for a user whose language is ar', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/me/logins': () => json(logins()) });
    renderApp('/client/account', { ...client, language: 'ar' });
    expect(await screen.findByRole('heading', { name: 'حسابي' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'تنزيل بياناتي' })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('rtl');
  });
});
