import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import { setLanguage } from '../shared/lib/i18n';
import { json, me, mockApi, problem, renderApp, tokens } from './helpers';

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

const start = (email = 'sara@example.com') => ({ pathname: '/auth/verify-email', state: { email } });

describe('verify email after sign-up (P8 M7)', () => {
  it('sends the code with the web client type and signs in with the tokens it gets', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/verify-email': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Client'], { preferredLanguage: 'EN' })),
    });
    const router = renderApp(start(), null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('6-digit code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    expect(calls[0].body).toMatchObject({ email: 'sara@example.com', code: '123456', clientType: 'web' });
  });

  it('shows the wrong-code message and stays on the screen', async () => {
    mockApi({ 'POST /api/v1/auth/verify-email': () => problem(422, 'invalid_or_expired_code') });
    const router = renderApp(start(), null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('6-digit code'), '000000');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('wrong or has expired');
    expect(router.state.location.pathname).toBe('/auth/verify-email');
  });

  it('changes the sign-up email with the password, then shows the new address', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/verify-email/change-email': () => json(null, 202) });
    renderApp(start(), null);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Wrong email? Change it' }));
    await user.type(screen.getByLabelText('New email'), 'new@example.com');
    await user.type(screen.getByLabelText('Your password'), 'Passw0rd1');
    await user.click(screen.getByRole('button', { name: 'Send a new code' }));
    expect(await screen.findByText(/We sent a 6-digit code to new@example\.com/)).toBeInTheDocument();
    expect(calls[0].body).toEqual({ email: 'sara@example.com', password: 'Passw0rd1', newEmail: 'new@example.com' });
  });

  it('shows the taken-email error on the change form', async () => {
    mockApi({ 'POST /api/v1/auth/verify-email/change-email': () => problem(409, 'email_already_registered') });
    renderApp(start(), null);
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: 'Wrong email? Change it' }));
    await user.type(screen.getByLabelText('New email'), 'taken@example.com');
    await user.type(screen.getByLabelText('Your password'), 'Passw0rd1');
    await user.click(screen.getByRole('button', { name: 'Send a new code' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('already registered');
  });
});

describe('sign-in answers (P8 M7)', () => {
  async function signIn() {
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Email'), 'sara@example.com');
    await user.type(screen.getByLabelText('Password'), 'Passw0rd1');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
  }

  it('403 email_not_verified opens the code screen with the email filled in', async () => {
    mockApi({ 'POST /api/v1/auth/login/email': () => problem(403, 'email_not_verified') });
    const router = renderApp('/auth/sign-in', null);
    await signIn();
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/verify-email'));
    expect(await screen.findByText(/sara@example\.com/)).toBeInTheDocument();
    expect(screen.getByLabelText('Email')).toHaveValue('sara@example.com');
  });

  it('a wrong password stays a plain invalid-credentials error', async () => {
    mockApi({ 'POST /api/v1/auth/login/email': () => problem(401, 'unauthenticated') });
    const router = renderApp('/auth/sign-in', null);
    await signIn();
    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/auth/sign-in');
  });
});
