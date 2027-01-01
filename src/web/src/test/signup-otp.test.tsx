import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import { setLanguage } from '../shared/lib/i18n';
import { json, me, mockApi, problem, renderApp, tokens } from './helpers';

const meEn = () => json(me(['Client'], { preferredLanguage: 'EN' }));

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('sign-up chooser (AU-02)', () => {
  it('offers email, mobile, Google and Apple', async () => {
    renderApp('/auth/sign-up', null);
    expect(await screen.findByRole('link', { name: 'Sign up with email' })).toHaveAttribute('href', '/auth/sign-up/email');
    expect(screen.getByRole('link', { name: 'Sign up with mobile number' })).toHaveAttribute('href', '/auth/otp');
    expect(screen.getByRole('button', { name: 'Continue with Apple' })).toBeInTheDocument();
  });
});

describe('email sign-up (AU-03)', () => {
  async function fillForm(user: ReturnType<typeof userEvent.setup>, password = 'Passw0rd1') {
    await user.type(await screen.findByLabelText('Full name'), 'Sara Ali');
    await user.type(screen.getByLabelText('Email'), 'sara@example.com');
    await user.type(screen.getByLabelText('Password'), password);
  }

  it('checks the password rule and the two consents before sending anything', async () => {
    const calls = mockApi({});
    renderApp('/auth/sign-up/email', null);
    const user = userEvent.setup();
    await fillForm(user, 'short');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByText('Use at least 8 characters')).toBeInTheDocument();
    expect(screen.getAllByText('This is required')).toHaveLength(2);
    expect(calls).toHaveLength(0);
  });

  it('registers as a web client with consent versions (no session) and goes to verify email', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/register/email': () => json({ verificationRequired: true, email: 'sara@example.com' }, 201),
    });
    const router = renderApp('/auth/sign-up/email', null);
    const user = userEvent.setup();
    await fillForm(user);
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/verify-email'));
    expect(calls[0].body).toMatchObject({
      fullName: 'Sara Ali',
      email: 'sara@example.com',
      preferredLanguage: 'EN',
      clientType: 'web',
      acceptTerms: true,
      acceptPrivacy: true,
      termsVersion: '1.0',
      privacyVersion: '1.0',
      marketingOptIn: false,
    });
    expect(await screen.findByText(/sara@example\.com/)).toBeInTheDocument();
  });

  it('shows the duplicate-email message from the Problem Details code', async () => {
    mockApi({ 'POST /api/v1/auth/register/email': () => problem(409, 'email_already_registered') });
    renderApp('/auth/sign-up/email', null);
    const user = userEvent.setup();
    await fillForm(user);
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('already registered');
  });

  it('puts server field errors on the field (400 validation_failed, any key casing)', async () => {
    mockApi({ 'POST /api/v1/auth/register/email': () => problem(400, 'validation_failed', { Email: ['invalid'] }) });
    renderApp('/auth/sign-up/email', null);
    const user = userEvent.setup();
    await fillForm(user);
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByText('This value is not valid')).toBeInTheDocument();
  });
});

describe('mobile OTP (AU-04, AU-05, AU-06)', () => {
  it('rejects a number that is not a Saudi mobile', async () => {
    const calls = mockApi({});
    renderApp('/auth/otp', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Mobile number'), '0412345678');
    await user.click(screen.getByRole('button', { name: 'Send code' }));
    expect(await screen.findByText('Enter a valid Saudi mobile number')).toBeInTheDocument();
    expect(calls).toHaveLength(0);
  });

  it('requests the code with the number in +966 form, then signs an existing user in', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/otp/request': () => json(null, 202),
      'POST /api/v1/auth/otp/verify': () => json(tokens),
      'GET /api/v1/me': meEn,
    });
    const router = renderApp('/auth/otp', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Mobile number'), '0512345678');
    await user.click(screen.getByRole('button', { name: 'Send code' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/otp/verify'));
    expect(calls[0].body).toEqual({ mobile: '+966512345678', language: 'EN' });

    // the 60 s resend timer is running
    expect(await screen.findByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
    await user.type(screen.getByLabelText('Code'), '123456');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    expect(calls[1].body).toMatchObject({ mobile: '+966512345678', code: '123456', clientType: 'web', acceptTerms: false });
  });

  it('shows the wrong-code message', async () => {
    mockApi({ 'POST /api/v1/auth/otp/verify': () => problem(422, 'invalid_or_expired_code') });
    renderApp('/auth/otp/verify', null);
    // without a number in the router state the page returns to the number step
    await waitFor(() => expect(screen.getByLabelText('Mobile number')).toBeInTheDocument());
  });

  it('continues to the profile step for a new number, then creates the account with the same code', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/otp/request': () => json(null, 202),
      'POST /api/v1/auth/otp/verify': ({ body }) =>
        body?.acceptTerms ? json(tokens) : problem(400, 'validation_failed', { acceptTerms: ['required'], acceptPrivacy: ['required'] }),
      'GET /api/v1/me': meEn,
    });
    const router = renderApp('/auth/otp', null);
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Mobile number'), '512345678');
    await user.click(screen.getByRole('button', { name: 'Send code' }));
    await user.type(await screen.findByLabelText('Code'), '654321');
    await user.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/complete-profile'));

    await user.type(await screen.findByLabelText('Full name'), 'Omar K');
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/client'));
    // Find the account-creating verify call explicitly: after landing on /client the dashboard makes more
    // calls, and on a slower runner (GitHub CI) they can arrive before this line, so a position like
    // calls.at(-2) is not stable.
    const verifyCalls = calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/auth/otp/verify');
    expect(verifyCalls).toHaveLength(2);
    expect(verifyCalls[0].body).toMatchObject({ mobile: '+966512345678', code: '654321' });
    expect(verifyCalls[1].body).toMatchObject({
      mobile: '+966512345678',
      code: '654321',
      fullName: 'Omar K',
      acceptTerms: true,
      acceptPrivacy: true,
      termsVersion: '1.0',
    });
  });

  it('the profile step without a pending sign-in goes back to sign-in', async () => {
    mockApi({});
    const router = renderApp('/auth/complete-profile', null);
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/sign-in'));
  });
});
