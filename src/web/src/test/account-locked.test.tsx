import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import { AccountLockedMessage, authError } from '../features/auth/AccountLocked';
import { ApiError } from '../api/client';
import i18n from '../shared/lib/i18n';
import { setLanguage } from '../shared/lib/i18n';
import { json, mfaChallenge, mockApi, problem, renderApp } from './helpers';

const UNTIL = '2026-12-31T09:30:00Z';
/** The API's 403 body: lockedUntil and supportEmail are top-level members (ProblemDetails extensions). */
const lockedBody = (extra: Record<string, unknown> = { lockedUntil: UNTIL, supportEmail: 'support@masar-tech.io' }) =>
  new Response(JSON.stringify({ status: 403, code: 'account_locked', title: 'account_locked', ...extra }), {
    status: 403,
    headers: { 'Content-Type': 'application/problem+json' },
  });

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

async function expectLockedMessage(email = 'support@masar-tech.io') {
  const box = await screen.findByTestId('account-locked');
  expect(box).toHaveTextContent('Your account is locked, please contact support.');
  expect(box).toHaveTextContent(/Locked until .*2026/);
  const link = screen.getByRole('link', { name: email });
  expect(link).toHaveAttribute('href', `mailto:${email}`);
}

describe('AccountLockedMessage', () => {
  it('shows message, local date/time and a mailto link', () => {
    render(<AccountLockedMessage lockedUntil={UNTIL} supportEmail="help@example.com" />);
    expect(screen.getByText('Your account is locked, please contact support.')).toBeInTheDocument();
    expect(screen.getByText(/Locked until/)).toHaveTextContent(/2026/);
    expect(screen.getByRole('link', { name: 'help@example.com' })).toHaveAttribute('href', 'mailto:help@example.com');
  });

  it('falls back to the plain message without date or email', () => {
    render(<AccountLockedMessage />);
    expect(screen.getByText('Your account is locked, please contact support.')).toBeInTheDocument();
    expect(screen.queryByText(/Locked until/)).not.toBeInTheDocument();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
  });

  it('is in Arabic with Western digits', async () => {
    await setLanguage('ar');
    render(<AccountLockedMessage lockedUntil={UNTIL} supportEmail="help@example.com" />);
    expect(screen.getByText('حسابك مقفل، يرجى التواصل مع الدعم.')).toBeInTheDocument();
    expect(screen.getByText(/مقفل حتى/).textContent).toMatch(/2026/);
    expect(screen.getByText(/مقفل حتى/).textContent).not.toMatch(/[٠-٩]/);
  });

  it('authError renders it for account_locked (the path Google/Apple sign-in uses) and text for others', () => {
    const locked = new ApiError(403, { status: 403, code: 'account_locked', lockedUntil: UNTIL, supportEmail: 'a@b.sa' } as never);
    render(<div>{authError(locked, i18n.t.bind(i18n) as never)}</div>);
    expect(screen.getByTestId('account-locked')).toHaveTextContent('a@b.sa');
    expect(authError(new ApiError(429, { status: 429, code: 'rate_limited' } as never), i18n.t.bind(i18n) as never)).toBe('Too many attempts. Try again later');
  });
});

describe('account_locked in the sign-in flows', () => {
  it('password sign-in', async () => {
    mockApi({ 'POST /api/v1/auth/login/email': () => lockedBody() });
    const router = renderApp('/auth/sign-in', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Email'), 'sara@example.com');
    await user.type(screen.getByLabelText('Password'), 'Passw0rd1');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    await expectLockedMessage();
    expect(router.state.location.pathname).toBe('/auth/sign-in');
  });

  it('phone code verify', async () => {
    mockApi({
      'POST /api/v1/auth/otp/request': () => json({ codeLength: 6 }, 202),
      'POST /api/v1/auth/otp/verify': () => lockedBody(),
    });
    const router = renderApp('/auth/otp', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Mobile number'), '0512345678');
    await user.click(screen.getByRole('button', { name: 'Send code' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/otp/verify'));
    await user.type(await screen.findByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await expectLockedMessage();
  });

  it('admin MFA verify', async () => {
    mockApi({ 'POST /api/v1/auth/mfa/verify': () => lockedBody() });
    renderApp({ pathname: '/auth/mfa', state: { challenge: mfaChallenge } }, null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await expectLockedMessage();
  });

  it('email verification', async () => {
    mockApi({ 'POST /api/v1/auth/verify-email': () => lockedBody() });
    renderApp({ pathname: '/auth/verify-email', state: { email: 'sara@example.com' } }, null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await expectLockedMessage();
  });

  it('still shows the plain message when the API sends no date or email', async () => {
    mockApi({ 'POST /api/v1/auth/mfa/verify': () => lockedBody({}) });
    renderApp({ pathname: '/auth/mfa', state: { challenge: mfaChallenge } }, null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    const box = await screen.findByTestId('account-locked');
    expect(box).toHaveTextContent('Your account is locked, please contact support.');
    expect(within(box).queryByRole('link')).not.toBeInTheDocument();
  });
});

describe('otp_attempts_exceeded', () => {
  it('email verification: message, code cleared, "Send a new code" enabled and working', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/verify-email': () => problem(400, 'otp_attempts_exceeded'),
      'POST /api/v1/auth/verify-email/resend': () => json(null, 202),
    });
    renderApp({ pathname: '/auth/verify-email', state: { email: 'sara@example.com' } }, null);
    const user = userEvent.setup();
    const code = await screen.findByLabelText('Code');
    await user.type(code, '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many wrong attempts');
    await waitFor(() => expect(screen.getByLabelText('Code')).toHaveValue(''));
    const resend = screen.getByRole('button', { name: /Resend|Send a new code/ });
    expect(resend).toBeEnabled();
    await user.click(resend);
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/resend'))).toBe(true));
  });

  it('admin MFA: message, code cleared, resend enabled', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/mfa/verify': () => problem(400, 'otp_attempts_exceeded'),
      'POST /api/v1/auth/mfa/send': () => json({ ...mfaChallenge, mfaToken: 'mfa-token-2', resendAfterSeconds: 30 }, 202),
    });
    renderApp({ pathname: '/auth/mfa', state: { challenge: mfaChallenge } }, null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many wrong attempts');
    await waitFor(() => expect(screen.getByLabelText('Code')).toHaveValue(''));
    const resend = screen.getByRole('button', { name: /Resend|Send a new code/ });
    expect(resend).toBeEnabled();
    await user.click(resend);
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/auth/mfa/send')).toBe(true));
  });
});
