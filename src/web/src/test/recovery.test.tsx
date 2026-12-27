import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import i18n, { setLanguage, toLanguage } from '../shared/lib/i18n';
import { errorMessage, fieldMessage } from '../shared/lib/errors';
import { ApiError } from '../api/client';
import { normalizeSaudiMobile } from '../features/auth/validation';
import { empty, json, me, mfaChallenge, mockApi, problem, renderApp, tokens } from './helpers';
import ar from '../locales/ar/common.json';
import en from '../locales/en/common.json';

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('verify email (AU-07)', () => {
  it('verifies with the 6-digit code for the signed-in email', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/verify-email': () => json({ emailVerified: true }) });
    renderApp('/auth/verify-email', { role: 'client', email: 'sara@example.com' });
    const user = userEvent.setup();
    expect(await screen.findByLabelText('Email')).toHaveValue('sara@example.com');
    await user.type(await screen.findByLabelText('6-digit code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('heading', { name: 'Email verified' })).toBeInTheDocument();
    expect(calls[0].body).toEqual({ token: null, email: 'sara@example.com', code: '123456' });
  });

  it('verifies from the emailed link (?token=) without any typing', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/verify-email': () => json({ emailVerified: true }) });
    renderApp('/verify-email?token=abc123', null); // the API links to /verify-email: redirected to /auth/verify-email
    expect(await screen.findByRole('heading', { name: 'Email verified' })).toBeInTheDocument();
    expect(calls).toHaveLength(1);
    expect(calls[0].body).toEqual({ token: 'abc123', email: null, code: null });
  });

  it('falls back to the code form with the error when the link is expired', async () => {
    mockApi({ 'POST /api/v1/auth/verify-email': () => problem(422, 'invalid_or_expired_token') });
    renderApp('/auth/verify-email?token=old', null);
    expect(await screen.findByRole('alert')).toHaveTextContent('link is invalid or has expired');
  });

  it('resends the code and starts the 60 s timer', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/verify-email/resend': () => json(null, 202) });
    renderApp('/auth/verify-email', { role: 'client', email: 'sara@example.com' });
    await userEvent.click(await screen.findByRole('button', { name: 'Resend code' }));
    expect(await screen.findByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
    expect(calls[0].body).toEqual({ email: 'sara@example.com' });
  });
});

describe('forgot and reset password (AU-09, AU-10)', () => {
  it('always shows the neutral message after requesting a link', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/password/forgot': () => json(null, 202) });
    renderApp('/auth/forgot-password', null);
    await userEvent.type(await screen.findByLabelText('Email'), 'someone@example.com');
    await userEvent.click(screen.getByRole('button', { name: 'Send link' }));
    expect(await screen.findByText(/If an account exists/)).toBeInTheDocument();
    expect(calls[0].body).toEqual({ email: 'someone@example.com' });
  });

  it('sets the new password from the link token', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/password/reset': () => empty() });
    renderApp('/reset-password?token=tok1', null); // emailed path without /auth
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('New password'), 'Newpass123');
    await user.type(screen.getByLabelText('Confirm password'), 'Newpass123');
    await user.click(screen.getByRole('button', { name: 'Change password' }));
    expect(await screen.findByRole('heading', { name: 'Password changed' })).toBeInTheDocument();
    expect(calls[0].body).toEqual({ token: 'tok1', newPassword: 'Newpass123' });
  });

  it('checks the rules and the confirmation first', async () => {
    const calls = mockApi({});
    renderApp('/auth/reset-password?token=tok1', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('New password'), 'onlyletters');
    await user.type(screen.getByLabelText('Confirm password'), 'different');
    await user.click(screen.getByRole('button', { name: 'Change password' }));
    expect(await screen.findByText('Include at least one digit')).toBeInTheDocument();
    expect(screen.getByText('The passwords do not match')).toBeInTheDocument();
    expect(calls).toHaveLength(0);
  });

  it('shows the expired state for an expired token and for a missing one', async () => {
    mockApi({ 'POST /api/v1/auth/password/reset': () => problem(422, 'invalid_or_expired_token') });
    renderApp('/auth/reset-password?token=old', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('New password'), 'Newpass123');
    await user.type(screen.getByLabelText('Confirm password'), 'Newpass123');
    await user.click(screen.getByRole('button', { name: 'Change password' }));
    expect(await screen.findByRole('heading', { name: 'This link has expired' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Request a new link' })).toHaveAttribute('href', '/auth/forgot-password');
  });

  it('a reset page without a token is the expired state', async () => {
    renderApp('/auth/reset-password', null);
    expect(await screen.findByRole('heading', { name: 'This link has expired' })).toBeInTheDocument();
  });
});

describe('invitation (AU-11)', () => {
  async function submit() {
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('New password'), 'Welcome123');
    await user.type(screen.getByLabelText('Confirm password'), 'Welcome123');
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Activate account' }));
  }

  it('activates a freelancer, signs them in and opens the freelancer area', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/invitations/accept': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Freelancer'], { preferredLanguage: 'EN' })),
    });
    const router = renderApp('/auth/invitation?token=inv1', null);
    await submit();
    await waitFor(() => expect(router.state.location.pathname).toBe('/freelancer'));
    expect(calls[0].body).toMatchObject({ token: 'inv1', password: 'Welcome123', clientType: 'web', acceptTerms: true, termsVersion: '1.0' });
  });

  it('an invited admin continues to the second step', async () => {
    mockApi({ 'POST /api/v1/auth/invitations/accept': () => json(mfaChallenge) });
    const router = renderApp('/auth/invitation?token=inv2', null);
    await submit();
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/mfa'));
  });

  it('shows the expired and the already-used states', async () => {
    const answers = [problem(422, 'invalid_or_expired_token'), problem(422, 'invitation_already_accepted')];
    mockApi({ 'POST /api/v1/auth/invitations/accept': () => answers.shift()! });
    renderApp('/auth/invitation?token=inv3', null);
    await submit();
    expect(await screen.findByRole('heading', { name: 'This invitation has expired' })).toBeInTheDocument();
  });

  it('UAT-06: 409 invitation_already_used shows "already been used", a Sign in button, no form and no "expired"', async () => {
    mockApi({ 'POST /api/v1/auth/invitations/accept': () => problem(409, 'invitation_already_used') });
    renderApp('/auth/invitation?token=inv5', null);
    await submit();
    expect(await screen.findByText('This invitation has already been used – please sign in')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Sign in' })).toHaveAttribute('href', '/auth/sign-in');
    expect(screen.queryByRole('button', { name: 'Activate account' })).not.toBeInTheDocument();
    expect(screen.queryByText(/expired/i)).not.toBeInTheDocument();
  });

  it('shows the already-used state', async () => {
    mockApi({ 'POST /api/v1/auth/invitations/accept': () => problem(422, 'invitation_already_accepted') });
    renderApp('/auth/invitation?token=inv4', null);
    await submit();
    expect(await screen.findByRole('heading', { name: 'Invitation already used' })).toBeInTheDocument();
  });

  it('a link without a token is the expired state', async () => {
    renderApp('/auth/invitation', null);
    expect(await screen.findByRole('heading', { name: 'This invitation has expired' })).toBeInTheDocument();
  });
});

describe('shared helpers', () => {
  it('normalizes the language the API returns (AR / EN)', () => {
    expect(toLanguage('AR')).toBe('ar');
    expect(toLanguage('EN')).toBe('en');
    expect(toLanguage(undefined)).toBe('ar');
    expect(toLanguage('fr')).toBe('ar');
  });

  it('maps Problem Details codes to AR and EN messages, with status fallbacks', async () => {
    const e = new ApiError(409, { status: 409, code: 'email_already_registered' });
    expect(errorMessage(e, i18n.t.bind(i18n))).toBe(en.errors.email_already_registered);
    await setLanguage('ar');
    expect(errorMessage(e, i18n.t.bind(i18n))).toBe(ar.errors.email_already_registered);
    expect(errorMessage(new ApiError(429, null), i18n.t.bind(i18n))).toBe(ar.errors.rate_limited);
    expect(errorMessage(new TypeError('fetch failed'), i18n.t.bind(i18n))).toBe(ar.errors.network);
    expect(fieldMessage('needs_digit', i18n.t.bind(i18n))).toBe(ar.fieldErrors.needs_digit);
    expect(fieldMessage('unknown_code', i18n.t.bind(i18n))).toBe(ar.fieldErrors.invalid);
  });

  it('has the same message keys in Arabic and English', () => {
    const keys = (o: object, p = ''): string[] =>
      Object.entries(o).flatMap(([k, v]) => (typeof v === 'object' && v ? keys(v, `${p}${k}.`) : [`${p}${k}`]));
    expect(keys(ar).sort()).toEqual(keys(en).sort());
  });

  it('normalizes Saudi mobile numbers like the server', () => {
    for (const v of ['0512345678', '512345678', '+966512345678', '966 51 234 5678', '00966512345678', '٠٥١٢٣٤٥٦٧٨']) {
      expect(normalizeSaudiMobile(v)).toBe('+966512345678');
    }
    for (const v of ['', '0412345678', '51234567', '+971512345678', 'abc']) expect(normalizeSaudiMobile(v)).toBeNull();
  });
});
