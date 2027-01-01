import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { json, mockApi, problem, renderApp } from './helpers';
import type { Call } from './helpers';

const admin: SessionUser = { role: 'admin', name: 'Root Admin', email: 'root@example.com', language: 'en' };
const PATH = '/api/v1/admin/settings/sms';
const view = (over: Record<string, unknown> = {}) => ({
  provider: 'Msegat',
  senderName: 'Masar',
  otpTemplateAr: 'رمز التحقق: {code}',
  otpTemplateEn: 'Your code: {code}',
  otpCodeLength: 6,
  wrongTriesPerCode: 3,
  failedCodesBeforeLock: 3,
  lockMinutes: 1440,
  supportEmail: 'support@masar-tech.io',
  updatedAt: '2026-12-29T10:00:00Z',
  updatedBy: null,
  updatedByName: 'Omar Admin',
  version: 7,
  credentialsSet: true,
  balance: 125.5,
  balanceError: null,
  productionMode: false,
  ...over,
});
const lastCall = (calls: Call[], method: string, path: string) => [...calls].reverse().find((c) => c.method === method && c.path === path);
const open = () => renderApp('/admin/settings/sms', admin);

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('Admin SMS settings', () => {
  it('loads the settings, shows status and updates the preview with the code length', async () => {
    mockApi({ [`GET ${PATH}`]: () => json(view()) });
    open();
    expect(await screen.findByRole('heading', { name: 'SMS settings', level: 1 })).toBeInTheDocument();
    expect(await screen.findByLabelText('Sender name')).toHaveValue('Masar');
    expect(screen.getByTestId('credentials')).toHaveTextContent('Set');
    expect(screen.getByTestId('balance')).toHaveTextContent('125.5');
    expect(screen.getByTestId('preview-en')).toHaveTextContent('Your code: 123456');
    expect(screen.getByTestId('preview-ar')).toHaveTextContent('رمز التحقق: 123456');
    fireEvent.change(screen.getByLabelText('Code length'), { target: { value: '4' } });
    expect(screen.getByTestId('preview-en')).toHaveTextContent('Your code: 1234');
    fireEvent.change(screen.getByLabelText('English text'), { target: { value: 'PIN {code}!' } });
    expect(screen.getByTestId('preview-en')).toHaveTextContent('PIN 1234!');
  });

  it('shows a translated balance error and the production notice', async () => {
    mockApi({ [`GET ${PATH}`]: () => json(view({ balance: null, balanceError: 'ip_not_allowed', credentialsSet: false, productionMode: true })) });
    open();
    expect(await screen.findByTestId('balance')).toHaveTextContent("does not allow this server's address");
    expect(screen.getByTestId('credentials')).toHaveTextContent('Not set');
    expect(screen.getByText(/Production mode:/)).toBeInTheDocument();
  });

  it('shows the free-test sender warning when testSenderOverride is true and hides the production notice', async () => {
    mockApi({ [`GET ${PATH}`]: () => json(view({ productionMode: true, testSenderOverride: true, otpCodeLength: 4 })) });
    open();
    const banner = await screen.findByTestId('test-sender-override');
    expect(banner).toHaveTextContent('Free-test SMS sender allowed');
    expect(banner).toHaveTextContent('auth-mseg');
    expect(banner).toHaveTextContent('about 10 SMS a day');
    expect(screen.queryByText(/Production mode:/)).not.toBeInTheDocument();
    expect(screen.getByLabelText('Code length')).toHaveValue('4');
  });

  it.each([false, undefined])('hides the warning when testSenderOverride is %s', async (v) => {
    mockApi({ [`GET ${PATH}`]: () => json(view({ productionMode: true, testSenderOverride: v })) });
    open();
    await screen.findByLabelText('Code length');
    expect(screen.queryByTestId('test-sender-override')).not.toBeInTheDocument();
    expect(screen.getByText(/Production mode:/)).toBeInTheDocument();
  });

  it('renders the warning in Arabic inside an RTL page', async () => {
    await setLanguage('ar');
    mockApi({ [`GET ${PATH}`]: () => json(view({ productionMode: true, testSenderOverride: true })) });
    open();
    const banner = await screen.findByTestId('test-sender-override');
    expect(banner).toHaveTextContent('مرسل الرسائل التجريبي المجاني مسموح');
    expect(banner).toHaveTextContent('auth-mseg');
    expect(document.documentElement.dir).toBe('rtl');
  });

  it('saves with the version and refreshes the form with the new version', async () => {
    const calls = mockApi({
      [`GET ${PATH}`]: () => json(view()),
      [`PUT ${PATH}`]: () => json(view({ otpCodeLength: 8, version: 8 })),
    });
    open();
    await screen.findByLabelText('Code length');
    fireEvent.change(screen.getByLabelText('Code length'), { target: { value: '8' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('SMS settings saved');
    const body = lastCall(calls, 'PUT', PATH)?.body;
    expect(body).toMatchObject({ version: 7, otpCodeLength: 8, lockMinutes: 1440, provider: 'Msegat', supportEmail: 'support@masar-tech.io' });
    // a second save uses the new version
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(calls.filter((c) => c.method === 'PUT')).toHaveLength(2));
    expect(lastCall(calls, 'PUT', PATH)?.body).toMatchObject({ version: 8 });
  });

  it('blocks a template without {code} before calling the API', async () => {
    const calls = mockApi({ [`GET ${PATH}`]: () => json(view()) });
    open();
    await screen.findByLabelText('English text');
    fireEvent.change(screen.getByLabelText('English text'), { target: { value: 'No placeholder' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('The text must contain {code}')).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'PUT')).toBe(false);
  });

  it('maps server field errors, including production refusals, next to their fields', async () => {
    mockApi({
      [`GET ${PATH}`]: () => json(view({ productionMode: true })),
      [`PUT ${PATH}`]: () =>
        problem(400, 'validation_failed', {
          otpCodeLength: ['not_allowed_in_production'],
          provider: ['not_allowed_in_production'],
          supportEmail: ['invalid_email'],
          senderName: ['too_long'],
        }),
    });
    open();
    await screen.findByLabelText('Code length');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Production needs a code of at least 6 digits')).toBeInTheDocument();
    expect(screen.getByText('Production needs the Msegat provider with credentials set')).toBeInTheDocument();
    expect(screen.getByText('Enter a valid email address')).toBeInTheDocument();
    expect(screen.getByText('This is too long')).toBeInTheDocument();
    expect(screen.getByLabelText('Code length')).toHaveAttribute('aria-invalid', 'true');
  });

  it('shows the conflict banner on 409 and reloads the latest values', async () => {
    let gets = 0;
    mockApi({
      [`GET ${PATH}`]: () => json(++gets === 1 ? view() : view({ senderName: 'Newer', version: 9 })),
      [`PUT ${PATH}`]: () => problem(409, 'concurrency_conflict'),
    });
    open();
    await screen.findByLabelText('Sender name');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText(/Someone else changed these settings/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(screen.getByLabelText('Sender name')).toHaveValue('Newer'));
    expect(screen.queryByText(/Someone else changed these settings/)).not.toBeInTheDocument();
  });

  describe('test SMS dialog (mocked, nothing is sent)', () => {
    const TEST = `${PATH}/test`;
    async function openDialog() {
      open();
      await screen.findByLabelText('Code length');
      await userEvent.click(screen.getByRole('button', { name: 'Send test SMS' }));
      return screen.findByRole('dialog');
    }

    it('sends phone + language and shows the masked number', async () => {
      const calls = mockApi({
        [`GET ${PATH}`]: () => json(view()),
        [`POST ${TEST}`]: () => json({ toMasked: '+9665****5678', language: 'EN', codeLength: 6 }),
      });
      await openDialog();
      await userEvent.type(screen.getByLabelText('Saudi mobile number'), '0551235678');
      await userEvent.selectOptions(screen.getByLabelText('Language of the text'), 'EN');
      await userEvent.click(screen.getByRole('button', { name: 'Send' }));
      expect(await screen.findByText(/\+9665\*\*\*\*5678/)).toBeInTheDocument();
      expect(lastCall(calls, 'POST', TEST)?.body).toEqual({ phone: '0551235678', language: 'EN' });
    });

    it('shows invalid_saudi_mobile on the phone field', async () => {
      mockApi({ [`GET ${PATH}`]: () => json(view()), [`POST ${TEST}`]: () => problem(400, 'validation_failed', { phone: ['invalid_saudi_mobile'] }) });
      await openDialog();
      await userEvent.type(screen.getByLabelText('Saudi mobile number'), '123');
      await userEvent.click(screen.getByRole('button', { name: 'Send' }));
      expect(await screen.findByText('Enter a valid Saudi mobile number')).toBeInTheDocument();
    });

    it('explains the 429 limit', async () => {
      mockApi({ [`GET ${PATH}`]: () => json(view()), [`POST ${TEST}`]: () => problem(429, 'rate_limited') });
      await openDialog();
      await userEvent.type(screen.getByLabelText('Saudi mobile number'), '0551235678');
      await userEvent.click(screen.getByRole('button', { name: 'Send' }));
      expect(await screen.findByText(/reached 5 test messages/)).toBeInTheDocument();
    });

    it('translates the provider reason of a 422 sms_test_failed (and falls back for unknown ones)', async () => {
      let reason = 'insufficient_balance';
      mockApi({
        [`GET ${PATH}`]: () => json(view()),
        [`POST ${TEST}`]: () => problem(422, 'sms_test_failed', { reason: [reason] }),
      });
      await openDialog();
      await userEvent.type(screen.getByLabelText('Saudi mobile number'), '0551235678');
      await userEvent.click(screen.getByRole('button', { name: 'Send' }));
      expect(await screen.findByText(/the balance is empty/)).toBeInTheDocument();
      reason = 'something_new';
      await userEvent.click(screen.getByRole('button', { name: 'Send' }));
      expect(await screen.findByText(/unknown reason/)).toBeInTheDocument();
    });
  });

  it('is in Arabic when the language is Arabic', async () => {
    await setLanguage('ar');
    mockApi({ [`GET ${PATH}`]: () => json(view({ balance: null, balanceError: 'timeout' })) });
    renderApp('/admin/settings/sms', { ...admin, language: 'ar' });
    expect(await screen.findByRole('heading', { name: 'إعدادات الرسائل النصية', level: 1 })).toBeInTheDocument();
    expect(await screen.findByTestId('balance')).toHaveTextContent('لم يرد المزوّد');
  });

  it('keeps clients out of the route', async () => {
    mockApi({ [`GET ${PATH}`]: () => json(view()) });
    const router = renderApp('/admin/settings/sms', { role: 'client', name: 'C', email: 'c@example.com', language: 'en' });
    await waitFor(() => expect(router.state.location.pathname).not.toBe('/admin/settings/sms'));
  });
});
