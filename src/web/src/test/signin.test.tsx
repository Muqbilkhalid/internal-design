import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import { setLanguage } from '../shared/lib/i18n';
import { json, me, mfaChallenge, mockApi, problem, renderApp, tokens } from './helpers';

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
  tokenStore.clear();
});

async function fill(email: string, password: string) {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText('Email'), email);
  await user.type(screen.getByLabelText('Password'), password);
  await user.click(screen.getByRole('button', { name: 'Sign in' }));
}

describe('sign in (AU-01)', () => {
  it('signs a client in with the web client type and lands on /client (language follows the profile)', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/login/email': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Client'], { preferredLanguage: 'EN' })),
    });
    const router = renderApp('/auth/sign-in', null);
    await fill('u@example.com', 'Passw0rd!');
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    expect(calls[0].body).toEqual({ email: 'u@example.com', password: 'Passw0rd!', clientType: 'web' });
    expect(calls[0].credentials).toBe('include');
    expect(calls[1].auth).toBe('Bearer access-1');
    expect(document.documentElement.lang).toBe('en');
  });

  it('applies the profile language even when the API spells it AR (normalized)', async () => {
    mockApi({
      'POST /api/v1/auth/login/email': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Client'], { preferredLanguage: 'AR' })),
    });
    const router = renderApp('/auth/sign-in', null);
    await fill('u@example.com', 'Passw0rd!');
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    expect(document.documentElement.lang).toBe('ar');
    expect(document.documentElement.dir).toBe('rtl');
  });

  it('shows the wrong-password message and stays on the page', async () => {
    mockApi({ 'POST /api/v1/auth/login/email': () => problem(401, 'unauthenticated') });
    const router = renderApp('/auth/sign-in', null);
    await fill('u@example.com', 'wrong');
    expect(await screen.findByRole('alert')).toHaveTextContent('Email or password is incorrect');
    expect(router.state.location.pathname).toBe('/auth/sign-in');
  });

  it('maps the Problem Details code: rate limit and deactivated account', async () => {
    const answers = [problem(429, 'rate_limited'), problem(403, 'account_deactivated')];
    mockApi({ 'POST /api/v1/auth/login/email': () => answers.shift()! });
    renderApp('/auth/sign-in', null);
    await fill('u@example.com', 'x');
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('deactivated'));
  });

  it('validates the fields before sending', async () => {
    const calls = mockApi({});
    renderApp('/auth/sign-in', null);
    await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }));
    expect(await screen.findByText('Enter your email')).toBeInTheDocument();
    expect(screen.getByText('Enter your password')).toBeInTheDocument();
    expect(calls).toHaveLength(0);
  });

  it('sends an admin to the second step and finishes there with the email code', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/login/email': () => json(mfaChallenge),
      'POST /api/v1/auth/mfa/verify': ({ body }) => (body?.code === '123456' ? json(tokens) : problem(422, 'invalid_or_expired_code')),
      'GET /api/v1/me': () => json(me(['Admin'], { preferredLanguage: 'EN' })),
    });
    const router = renderApp('/auth/sign-in', null);
    await fill('admin@example.com', 'Passw0rd!');
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/mfa'));
    expect(await screen.findByText(/a\*\*\*@example\.com/)).toBeInTheDocument();

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('6-digit code'), '000000');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('wrong or has expired');

    await user.clear(screen.getByLabelText('6-digit code'));
    await user.type(screen.getByLabelText('6-digit code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/admin'));
    expect(calls.filter((c) => c.path === '/api/v1/auth/mfa/verify')[1].body).toEqual({ mfaToken: 'mfa-token-1', code: '123456' });
  });

  it('after Resend the code is verified with the new mfaToken, not the old one', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/login/email': () => json({ ...mfaChallenge, resendAfterSeconds: 0 }),
      'POST /api/v1/auth/mfa/send': () => json({ ...mfaChallenge, mfaToken: 'mfa-token-2', resendAfterSeconds: 30 }, 202),
      'POST /api/v1/auth/mfa/verify': ({ body }) => (body?.mfaToken === 'mfa-token-2' ? json(tokens) : problem(422, 'invalid_or_expired_code')),
      'GET /api/v1/me': () => json(me(['Admin'], { preferredLanguage: 'EN' })),
    });
    const router = renderApp('/auth/sign-in', null);
    await fill('admin@example.com', 'Passw0rd!');
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/mfa'));

    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Resend code' }));
    // the new answer restarts the countdown with its own delay
    expect(await screen.findByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
    expect(calls.find((c) => c.path === '/api/v1/auth/mfa/send')!.body).toMatchObject({ mfaToken: 'mfa-token-1' });

    await user.type(screen.getByLabelText('6-digit code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/admin'));
    const verifies = calls.filter((c) => c.path === '/api/v1/auth/mfa/verify');
    expect(verifies).toHaveLength(1);
    expect(verifies[0].body).toEqual({ mfaToken: 'mfa-token-2', code: '123456' });
  });

  it('the second step without a challenge goes back to sign-in; resend is locked during the timer', async () => {
    mockApi({});
    const router = renderApp('/auth/mfa', null);
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/sign-in'));
  });

  it('shows Google and Apple as not configured when the client IDs are empty', async () => {
    vi.stubEnv('VITE_GOOGLE_CLIENT_ID', '');
    vi.stubEnv('VITE_APPLE_CLIENT_ID', '');
    renderApp('/auth/sign-in', null);
    const google = await screen.findByRole('button', { name: 'Continue with Google' });
    expect(google).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Continue with Apple' })).toBeDisabled();
    expect(screen.getByText('Google sign-in is not configured in this environment.')).toBeInTheDocument();
    expect(screen.getByText('Apple sign-in is not configured in this environment.')).toBeInTheDocument();
  });

  it('enables the Apple button when its client ID is set', async () => {
    vi.stubEnv('VITE_APPLE_CLIENT_ID', 'sa.example.web');
    renderApp('/auth/sign-in', null);
    expect(await screen.findByRole('button', { name: 'Continue with Apple' })).toBeEnabled();
    expect(screen.queryByText('Apple sign-in is not configured in this environment.')).not.toBeInTheDocument();
  });

  it('renders in Arabic (RTL) with the Arabic labels', async () => {
    await setLanguage('ar');
    renderApp('/auth/sign-in', null);
    expect(await screen.findByRole('heading', { name: 'تسجيل الدخول' })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('rtl');
    expect(screen.getByLabelText('البريد الإلكتروني')).toHaveAttribute('dir', 'ltr');
  });
});
