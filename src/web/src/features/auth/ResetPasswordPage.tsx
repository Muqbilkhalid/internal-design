import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useSearchParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../shared/ui';
import { ApiError } from '../../api/client';
import { applyFieldErrors, errorMessage } from '../../shared/lib/errors';
import { resetPassword } from './authService';
import { AuthCard, AuthLink, PasswordInput } from './components/parts';
import { newPasswordRule } from './validation';
import { useSchema } from './useSchema';

const makeSchema = (t: Parameters<typeof newPasswordRule>[0]) =>
  z
    .object({ password: newPasswordRule(t), confirm: z.string() })
    .refine((v) => v.password === v.confirm, { path: ['confirm'], message: t('auth.validation.passwordMismatch') });
type FormValues = { password: string; confirm: string };

/** AU-10: new password from the emailed link (`?token=`), with the expired-link state. */
export default function ResetPasswordPage() {
  const { t } = useTranslation();
  const [params] = useSearchParams();
  const token = params.get('token') ?? '';
  const [state, setState] = useState<'form' | 'done' | 'expired'>(token ? 'form' : 'expired');
  const [formError, setFormError] = useState<string | null>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: { password: '', confirm: '' } });

  const onSubmit = handleSubmit(async ({ password }) => {
    setFormError(null);
    try {
      await resetPassword(token, password);
      setState('done');
    } catch (e) {
      if (e instanceof ApiError && e.code === 'invalid_or_expired_token') setState('expired');
      else if (!applyFieldErrors(e, setError, ['password'], t)) setFormError(errorMessage(e, t));
    }
  });

  if (state === 'expired') {
    return (
      <AuthCard title={t('auth.resetExpiredTitle')}>
        <Alert variant="warning">{t('auth.resetExpiredBody')}</Alert>
        <AuthLink to="/auth/forgot-password">{t('auth.requestNewLink')}</AuthLink>
      </AuthCard>
    );
  }
  if (state === 'done') {
    return (
      <AuthCard title={t('auth.resetDoneTitle')}>
        <Alert variant="success">{t('auth.resetDoneBody')}</Alert>
        <AuthLink to="/auth/sign-in">{t('auth.signInLink')}</AuthLink>
      </AuthCard>
    );
  }
  return (
    <AuthCard title={t('auth.resetTitle')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.newPassword')} helper={t('auth.passwordHelp')} error={errors.password?.message}>
          <PasswordInput autoComplete="new-password" disabled={isSubmitting} {...register('password')} />
        </Field>
        <Field label={t('auth.confirmPassword')} error={errors.confirm?.message}>
          <PasswordInput autoComplete="new-password" disabled={isSubmitting} {...register('confirm')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.resetSubmit')}
        </Button>
      </form>
    </AuthCard>
  );
}
