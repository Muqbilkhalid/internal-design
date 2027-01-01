import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import i18n from 'i18next';
import { setLanguage } from '../shared/lib/i18n';
import { parseCodeLength } from '../features/auth/validation';
import { json, me, mockApi, problem, renderApp, tick, tokens, typeCode, codeValue } from './helpers';

const allBoxes = () => within(screen.getByRole('group', { name: 'Code' })).getAllByRole('textbox');

const meEn = () => json(me(['Client'], { preferredLanguage: 'EN' }));

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

/** Opens the code step the way a user does: number step, then "Send code". */
async function openCodeStep(requestAnswer: () => Response, verify?: () => Response) {
  const calls = mockApi({
    'POST /api/v1/auth/otp/request': requestAnswer,
    'POST /api/v1/auth/otp/verify': verify ?? (() => json(tokens)),
    'GET /api/v1/me': meEn,
  });
  const router = renderApp('/auth/otp', null);
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText('Mobile number'), '0512345678');
  await user.click(screen.getByRole('button', { name: 'Send code' }));
  await waitFor(() => expect(router.state.location.pathname).toBe('/auth/otp/verify'));
  return { calls, router, user };
}

describe('parseCodeLength', () => {
  it('accepts 4–8, also as a string, and ignores anything else', () => {
    expect(parseCodeLength(4)).toBe(4);
    expect(parseCodeLength('6')).toBe(6);
    expect(parseCodeLength(8)).toBe(8);
    expect(parseCodeLength(3)).toBeUndefined();
    expect(parseCodeLength(9)).toBeUndefined();
    expect(parseCodeLength(undefined)).toBeUndefined();
    expect(parseCodeLength('abc')).toBeUndefined();
  });
});

describe('phone OTP code length', () => {
  const verifyCalls = (calls: { path: string; body: unknown }[]) => calls.filter((c) => c.path === '/api/v1/auth/otp/verify');

  it('shows 4 boxes when the API announced 4 digits and sends the code when the last box is filled', async () => {
    const { calls, user } = await openCodeStep(() => json({ expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 4 }, 202));
    const group = await screen.findByRole('group', { name: 'Code' });
    expect(within(group).getAllByRole('textbox')).toHaveLength(4);
    await user.keyboard('12');
    expect(verifyCalls(calls)).toHaveLength(0);
    await user.keyboard('34');
    await waitFor(() => expect(verifyCalls(calls)).toHaveLength(1));
    expect(verifyCalls(calls)[0]!.body).toMatchObject({ code: '1234' });
  });

  it('shows 6 boxes when the API says 6 and does not send a shorter code', async () => {
    const { calls, user } = await openCodeStep(() => json({ expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 6 }, 202));
    const group = await screen.findByRole('group', { name: 'Code' });
    expect(within(group).getAllByRole('textbox')).toHaveLength(6);
    await user.keyboard('1234');
    expect(verifyCalls(calls)).toHaveLength(0);
  });

  it('falls back to 6 boxes when the answer has no codeLength', async () => {
    await openCodeStep(() => json({ expiresInSeconds: 300, resendAfterSeconds: 60 }, 202));
    const group = await screen.findByRole('group', { name: 'Code' });
    expect(within(group).getAllByRole('textbox')).toHaveLength(6);
  });
});

describe('phone OTP lockout (otp_attempts_exceeded)', () => {
  // the 60 s resend countdown runs on fake timers that also tick in real time (waitFor keeps working)
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('shows the message, clears and locks the field, and moves focus to resend', async () => {
    const { calls, user } = await openCodeStep(
      () => json({ expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 4 }, 202),
      () => problem(400, 'otp_attempts_exceeded'),
    );
    await typeCode(user, '1111');

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many wrong attempts – request a new code.');
    expect(codeValue()).toBe('');
    expect(allBoxes().every((x) => (x as HTMLInputElement).disabled)).toBe(true);
    // L-1: right after the lockout Resend still follows the 60 s countdown (the API refuses earlier).
    const waiting = screen.getByRole('button', { name: /Resend in \d+ s/ });
    expect(waiting).toBeDisabled();
    await user.click(waiting);
    expect(calls.filter((c) => c.path === '/api/v1/auth/otp/request')).toHaveLength(1);
    await tick(61);
    const resend = await screen.findByRole('button', { name: 'Resend code' });
    expect(resend).toBeEnabled();
    await waitFor(() => expect(resend).toHaveFocus());

    // a new code unlocks the form again and restarts the countdown
    await user.click(resend);
    await waitFor(() => expect(allBoxes()[0]).toBeEnabled());
    // L-1: the code does not come back after Resend: boxes empty, first box has focus
    expect(codeValue()).toBe('');
    await waitFor(() => expect(allBoxes()[0]).toHaveFocus());
    expect(calls.filter((c) => c.path === '/api/v1/auth/otp/request')).toHaveLength(2);
    expect(screen.getByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
  });

  it('profile step: lockout goes back to the locked code page with the message and focus on resend', async () => {
    const { router, user } = await openCodeStep(
      () => json({ expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 4 }, 202),
      // first verify (no consent yet) = new number; the re-send with consent hits the limit
      () => problem(400, 'validation_failed', { acceptTerms: ['required'], acceptPrivacy: ['required'] }),
    );
    await typeCode(user, '1234');
    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/complete-profile'));

    mockApi({ 'POST /api/v1/auth/otp/verify': () => problem(400, 'otp_attempts_exceeded') });
    await user.type(await screen.findByLabelText('Full name'), 'Omar K');
    await user.click(screen.getByLabelText('I accept the terms of use'));
    await user.click(screen.getByLabelText('I accept the privacy policy'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));

    await waitFor(() => expect(router.state.location.pathname).toBe('/auth/otp/verify'));
    await screen.findByRole('group', { name: 'Code' });
    expect(allBoxes()[0]).toBeDisabled();
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many wrong attempts – request a new code.');
    expect(screen.queryByText(/Something went wrong/)).not.toBeInTheDocument();
    // L-1: the page starts a 60 s gap; Resend is disabled with the countdown until it is over.
    expect(screen.getByRole('button', { name: /Resend in \d+ s/ })).toBeDisabled();
    await tick(61);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Resend code' })).toHaveFocus());
  });

  it('has the Arabic message', async () => {
    await setLanguage('ar');
    expect(i18n.t('errors.otp_attempts_exceeded')).toBe('محاولات خاطئة كثيرة – اطلب رمزًا جديدًا.');
  });
});
