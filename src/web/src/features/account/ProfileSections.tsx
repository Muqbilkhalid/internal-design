import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Card, Field, Input } from '../../shared/ui';
import { applyFieldErrors, errorMessage } from '../../shared/lib/errors';
import { setLanguage } from '../../shared/lib/i18n';
import type { Language } from '../../shared/lib/i18n';
import { useAuth } from '../auth/AuthContext';
import { fullNameRule } from '../auth/validation';
import { useSchema } from '../auth/useSchema';
import { updateProfile } from './accountService';

const makeSchema = (t: Parameters<typeof fullNameRule>[0]) => z.object({ fullName: fullNameRule(t) });
type FormValues = { fullName: string };

/** Name (editable), email and mobile (read-only: changing them is not part of this release). */
export function ProfileSection({ mobile }: { mobile?: string | null }) {
  const { t } = useTranslation();
  const { user, updateUser } = useAuth();
  const schema = useSchema(makeSchema);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting, isDirty },
    reset,
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: { fullName: user?.name ?? '' } });

  const onSubmit = handleSubmit(async ({ fullName }) => {
    setMessage(null);
    try {
      const saved = await updateProfile({ fullName, language: user?.language ?? 'ar' });
      updateUser({ name: saved.fullName, language: saved.language });
      reset({ fullName: saved.fullName });
      setMessage({ ok: true, text: t('account.profile.saved') });
    } catch (e) {
      if (!applyFieldErrors(e, setError, ['fullName'], t)) setMessage({ ok: false, text: errorMessage(e, t) });
    }
  });

  return (
    <Card>
      <h2 className="mb-4 text-lg font-semibold">{t('account.profile.title')}</h2>
      <form onSubmit={onSubmit} noValidate className="flex max-w-md flex-col gap-4">
        {message && <Alert variant={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
        <Field label={t('account.profile.fullName')} error={errors.fullName?.message}>
          <Input autoComplete="name" disabled={isSubmitting} {...register('fullName')} />
        </Field>
        <Field label={t('auth.email')}>
          <Input ltr readOnly value={user?.email ?? '—'} />
        </Field>
        <Field label={t('account.profile.mobile')}>
          <Input ltr readOnly value={mobile ?? '—'} />
        </Field>
        <Button type="submit" loading={isSubmitting} disabled={!isDirty} className="self-start">
          {t('account.profile.save')}
        </Button>
      </form>
    </Card>
  );
}

/** Saves the language on the server (PATCH /me preferredLanguage), then applies it to the UI. */
export function LanguageSection() {
  const { t } = useTranslation();
  const { user, updateUser } = useAuth();
  const [busy, setBusy] = useState<Language | null>(null);
  const [error, setError] = useState<string | null>(null);
  const current = user?.language ?? 'ar';

  async function choose(language: Language) {
    if (language === current || !user) return;
    setError(null);
    setBusy(language);
    try {
      const saved = await updateProfile({ fullName: user.name ?? '', language });
      updateUser({ language: saved.language });
      await setLanguage(saved.language);
    } catch (e) {
      setError(errorMessage(e, t));
    } finally {
      setBusy(null);
    }
  }

  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">{t('account.language.title')}</h2>
      <p className="mb-4 text-sm text-fg-secondary">{t('account.language.help')}</p>
      {error && (
        <div className="mb-3">
          <Alert variant="error">{error}</Alert>
        </div>
      )}
      <div role="group" aria-label={t('account.language.title')} className="flex gap-2">
        {(['ar', 'en'] as const).map((lng) => (
          <Button
            key={lng}
            lang={lng}
            variant={lng === current ? 'primary' : 'secondary'}
            aria-pressed={lng === current}
            loading={busy === lng}
            disabled={busy !== null}
            onClick={() => void choose(lng)}
          >
            {lng === 'ar' ? 'العربية' : 'English'}
          </Button>
        ))}
      </div>
    </Card>
  );
}
