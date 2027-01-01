import { useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { Alert, Button, Card, Field, Input } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { errorMessage } from '../../shared/lib/errors';
import { formatNumber } from '../../shared/lib/i18n';
import { DRAFT_FIELDS, PROVIDERS, getSmsSettings, renderTemplate, saveSmsSettings, sendTestSms, toDraft } from './smsSettingsService';
import type { SmsDraft, SmsSettingsView } from './smsSettingsService';
import { LoadState, Modal, PageHeader, Select, formatDate, useLoad } from './ui';

type Errors = Partial<Record<keyof SmsDraft, string>>;
const textarea = 'min-h-20 w-full rounded-md border bg-surface p-2 text-base text-fg focus:outline-2 focus:outline-focus';

/** Rule code from the server -> text, with a clearer text for the production refusals on their field. */
function useRuleText() {
  const { t, i18n } = useTranslation();
  return (field: string, code: string): string => {
    const specific = `smsSettings.ruleField.${field}.${code}`;
    if (i18n.exists(specific)) return t(specific);
    const generic = `smsSettings.rule.${code}`;
    return i18n.exists(generic) ? t(generic) : t('fieldErrors.invalid');
  };
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Card>
      <h2 className="mb-3 text-lg font-semibold">{title}</h2>
      <div className="flex flex-col gap-3">{children}</div>
    </Card>
  );
}

function SendTestDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const [phone, setPhone] = useState('');
  const [language, setLanguage] = useState<'AR' | 'EN'>('AR');
  const [busy, setBusy] = useState(false);
  const [phoneError, setPhoneError] = useState<string | undefined>();
  const [result, setResult] = useState<{ ok: boolean; text: string } | null>(null);

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setPhoneError(undefined);
    setResult(null);
    if (!phone.trim()) {
      setPhoneError(t('fieldErrors.required'));
      return;
    }
    setBusy(true);
    try {
      const r = await sendTestSms(phone, language);
      setResult({ ok: true, text: t('smsSettings.test.sent', { to: r.toMasked, language: r.language, length: formatNumber(Number(r.codeLength)) }) });
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && e.fieldErrors.phone?.length) setPhoneError(t('fieldErrors.invalid_saudi_mobile'));
      else if (e instanceof ApiError && e.status === 429) setResult({ ok: false, text: t('smsSettings.test.rate_limited') });
      else if (e instanceof ApiError && e.status === 422 && e.code === 'sms_test_failed') {
        const raw = e.fieldErrors.reason?.[0] ?? '';
        const key = `smsSettings.test.reason.${raw}`;
        const reason = raw && t(key, { defaultValue: '' }) ? t(key) : t('smsSettings.test.reason.generic');
        setResult({ ok: false, text: t('smsSettings.test.failed', { reason }) });
      } else setResult({ ok: false, text: errorMessage(e, t) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal title={t('smsSettings.test.title')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-3">
        <p className="text-sm text-fg-secondary">{t('smsSettings.test.note')}</p>
        <Field label={t('smsSettings.test.phone')} helper={t('smsSettings.test.phoneHelp')} error={phoneError}>
          <Input ltr inputMode="tel" autoComplete="off" value={phone} onChange={(e) => setPhone(e.target.value)} />
        </Field>
        <Field label={t('smsSettings.test.language')}>
          <Select value={language} onChange={(e) => setLanguage(e.target.value === 'EN' ? 'EN' : 'AR')}>
            <option value="AR">العربية</option>
            <option value="EN">English</option>
          </Select>
        </Field>
        {result && <Alert variant={result.ok ? 'success' : 'error'}>{result.text}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('smsSettings.test.close')}
          </Button>
          <Button type="submit" loading={busy}>
            {t('smsSettings.test.send')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function SettingsForm({ initial, onReload }: { initial: SmsSettingsView; onReload: () => void }) {
  const { t, i18n } = useTranslation();
  const toast = useToast();
  const ruleText = useRuleText();
  const [view, setView] = useState(initial);
  const [d, setD] = useState<SmsDraft>(() => toDraft(initial));
  const [errors, setErrors] = useState<Errors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [testOpen, setTestOpen] = useState(false);
  const set = (patch: Partial<SmsDraft>) => setD((x) => ({ ...x, ...patch }));

  const length = Number(d.otpCodeLength);
  const lockMin = Number(d.lockMinutes);
  const balanceError = view.balanceError;

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setFormError(null);
    setErrors({});
    const local: Errors = {};
    const intIn = (v: string, lo: number, hi: number) => /^\d+$/.test(v.trim()) && Number(v) >= lo && Number(v) <= hi;
    if (!d.senderName.trim()) local.senderName = ruleText('senderName', 'required');
    if (!d.supportEmail.trim()) local.supportEmail = ruleText('supportEmail', 'required');
    if (!d.otpTemplateAr.includes('{code}')) local.otpTemplateAr = ruleText('otpTemplateAr', 'must_contain_code');
    if (!d.otpTemplateEn.includes('{code}')) local.otpTemplateEn = ruleText('otpTemplateEn', 'must_contain_code');
    if (!intIn(d.otpCodeLength, 4, 8)) local.otpCodeLength = ruleText('otpCodeLength', 'out_of_range');
    if (!intIn(d.wrongTriesPerCode, 1, 10)) local.wrongTriesPerCode = ruleText('wrongTriesPerCode', 'out_of_range');
    if (!intIn(d.failedCodesBeforeLock, 1, 10)) local.failedCodesBeforeLock = ruleText('failedCodesBeforeLock', 'out_of_range');
    if (!intIn(d.lockMinutes, 1, 43200)) local.lockMinutes = ruleText('lockMinutes', 'out_of_range');
    if (Object.keys(local).length > 0) {
      setErrors(local);
      return;
    }
    setBusy(true);
    try {
      const saved = await saveSmsSettings(d, Number(view.version));
      setView(saved);
      setD(toDraft(saved));
      setConflict(false);
      toast.show(t('smsSettings.saved'), 'success');
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.code === 'concurrency_conflict') setConflict(true);
      else if (e instanceof ApiError && e.status === 400 && Object.keys(e.fieldErrors).length > 0) {
        const placed: Errors = {};
        for (const [key, codes] of Object.entries(e.fieldErrors)) {
          const field = DRAFT_FIELDS.find((f) => f.toLowerCase() === key.toLowerCase());
          if (field && codes.length > 0) placed[field] = ruleText(field, codes[0]);
        }
        if (Object.keys(placed).length > 0) setErrors(placed);
        else setFormError(errorMessage(e, t));
      } else setFormError(errorMessage(e, t));
    } finally {
      setBusy(false);
    }
  }

  const balanceText =
    view.balance !== null && view.balance !== undefined
      ? formatNumber(Number(view.balance), { maximumFractionDigits: 2 })
      : balanceError
        ? t(`smsSettings.balanceError.${balanceError}`, { defaultValue: t('smsSettings.balanceError.generic') })
        : t('smsSettings.balanceNone');

  return (
    <form onSubmit={(e) => void submit(e)} noValidate className="flex max-w-3xl flex-col gap-4">
      {conflict && (
        <Alert variant="warning">
          <p>{t('smsSettings.conflict')}</p>
          <Button variant="secondary" size="sm" onClick={onReload}>
            {t('smsSettings.reload')}
          </Button>
        </Alert>
      )}
      {formError && <Alert variant="error">{formError}</Alert>}
      {view.testSenderOverride && (
        <div data-testid="test-sender-override">
          <Alert variant="warning">
            <p className="font-semibold">{t('smsSettings.testSenderOverrideTitle')}</p>
            <p>{t('smsSettings.testSenderOverrideBody')}</p>
          </Alert>
        </div>
      )}
      {view.productionMode && !view.testSenderOverride && <Alert variant="info">{t('smsSettings.productionNotice')}</Alert>}

      <Section title={t('smsSettings.sections.provider')}>
        <Field label={t('smsSettings.provider')} error={errors.provider}>
          <Select value={d.provider} onChange={(e) => set({ provider: e.target.value })}>
            {PROVIDERS.map((p) => (
              <option key={p} value={p}>
                {t(`smsSettings.providers.${p}`)}
              </option>
            ))}
          </Select>
        </Field>
        <Field label={t('smsSettings.senderName')} helper={t('smsSettings.senderHelp')} error={errors.senderName}>
          <Input ltr maxLength={60} value={d.senderName} onChange={(e) => set({ senderName: e.target.value })} />
        </Field>
        <Field label={t('smsSettings.templateAr')} helper={t('smsSettings.templateHelp')} error={errors.otpTemplateAr}>
          <textarea
            className={textarea}
            dir="rtl"
            aria-invalid={errors.otpTemplateAr ? true : undefined}
            value={d.otpTemplateAr}
            onChange={(e) => set({ otpTemplateAr: e.target.value })}
          />
        </Field>
        <p className="rounded-md bg-subtle p-2 text-sm" dir="rtl" data-testid="preview-ar">
          <span className="text-fg-secondary" dir={i18n.dir()}>
            {t('smsSettings.preview')}:{' '}
          </span>
          {renderTemplate(d.otpTemplateAr, length)}
        </p>
        <Field label={t('smsSettings.templateEn')} helper={t('smsSettings.templateHelp')} error={errors.otpTemplateEn}>
          <textarea
            className={textarea}
            dir="ltr"
            aria-invalid={errors.otpTemplateEn ? true : undefined}
            value={d.otpTemplateEn}
            onChange={(e) => set({ otpTemplateEn: e.target.value })}
          />
        </Field>
        <p className="rounded-md bg-subtle p-2 text-sm" dir="ltr" data-testid="preview-en">
          <span className="text-fg-secondary">{t('smsSettings.preview')}: </span>
          {renderTemplate(d.otpTemplateEn, length)}
        </p>
      </Section>

      <Section title={t('smsSettings.sections.codes')}>
        <Field label={t('smsSettings.codeLength')} helper={t('smsSettings.codeLengthHelp')} error={errors.otpCodeLength}>
          <Input ltr inputMode="numeric" value={d.otpCodeLength} onChange={(e) => set({ otpCodeLength: e.target.value })} />
        </Field>
        <Field label={t('smsSettings.wrongTries')} helper={t('smsSettings.wrongTriesHelp')} error={errors.wrongTriesPerCode}>
          <Input ltr inputMode="numeric" value={d.wrongTriesPerCode} onChange={(e) => set({ wrongTriesPerCode: e.target.value })} />
        </Field>
        <Field label={t('smsSettings.failedCodes')} helper={t('smsSettings.failedCodesHelp')} error={errors.failedCodesBeforeLock}>
          <Input ltr inputMode="numeric" value={d.failedCodesBeforeLock} onChange={(e) => set({ failedCodesBeforeLock: e.target.value })} />
        </Field>
        <Field
          label={t('smsSettings.lockMinutes')}
          helper={`${t('smsSettings.lockMinutesHelp')}${Number.isFinite(lockMin) && lockMin > 0 ? ` ${t('smsSettings.lockHours', { hours: formatNumber(Math.round((lockMin / 60) * 10) / 10) })}` : ''}`}
          error={errors.lockMinutes}
        >
          <Input ltr inputMode="numeric" value={d.lockMinutes} onChange={(e) => set({ lockMinutes: e.target.value })} />
        </Field>
        <Field label={t('smsSettings.supportEmail')} helper={t('smsSettings.supportEmailHelp')} error={errors.supportEmail}>
          <Input ltr type="email" maxLength={254} value={d.supportEmail} onChange={(e) => set({ supportEmail: e.target.value })} />
        </Field>
      </Section>

      <Section title={t('smsSettings.sections.status')}>
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          <dt className="text-fg-secondary">{t('smsSettings.credentials')}</dt>
          <dd data-testid="credentials">{view.credentialsSet ? t('smsSettings.credentialsSet') : t('smsSettings.credentialsMissing')}</dd>
          <dt className="text-fg-secondary">{t('smsSettings.balance')}</dt>
          <dd data-testid="balance">{balanceText}</dd>
        </dl>
        <p className="text-xs text-fg-tertiary">{t('smsSettings.credentialsNote')}</p>
        <p className="text-xs text-fg-tertiary">
          {view.updatedByName
            ? t('smsSettings.updatedBy', { when: formatDate(view.updatedAt, i18n.language, true), who: view.updatedByName })
            : t('smsSettings.updatedSystem', { when: formatDate(view.updatedAt, i18n.language, true) })}
        </p>
      </Section>

      <div className="flex flex-wrap justify-end gap-2">
        <Button variant="secondary" onClick={() => setTestOpen(true)}>
          {t('smsSettings.test.open')}
        </Button>
        <Button type="submit" loading={busy}>
          {t('smsSettings.save')}
        </Button>
      </div>
      {testOpen && <SendTestDialog onClose={() => setTestOpen(false)} />}
    </form>
  );
}

/** /admin/settings/sms: provider, texts with live preview, code length, tries and lock rules (CR-2, CR-3). */
export default function SmsSettingsPage() {
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad(getSmsSettings, 'sms-settings');
  return (
    <div>
      <PageHeader title={t('smsSettings.title')} />
      <p className="mb-4 text-fg-secondary">{t('smsSettings.intro')}</p>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && <SettingsForm key={`${data.version}-${String(data.updatedAt)}`} initial={data} onReload={reload} />}
      </LoadState>
    </div>
  );
}
