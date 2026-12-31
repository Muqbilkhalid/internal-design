import { useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Link, useSearchParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../shared/ui';
import { ApiError } from '../../api/client';
import { applyFieldErrors } from '../../shared/lib/errors';
import { authError } from './AccountLocked';
import { acceptInvitation } from './authService';
import { AuthCard, AuthLink, Check, PasswordInput } from './components/parts';
import { mustAccept, newPasswordRule } from './validation';
import { useSchema } from './useSchema';
import { useAuthFlow } from './useAuthFlow';

const makeSchema = (t: Parameters<typeof newPasswordRule>[0]) =>
  z
    .object({ password: newPasswordRule(t), confirm: z.string(), acceptTerms: mustAccept(t), acceptPrivacy: mustAccept(t) })
    .refine((v) => v.password === v.confirm, { path: ['confirm'], message: t('auth.validation.passwordMismatch') });
type FormValues = { password: string; confirm: string; acceptTerms: boolean; acceptPrivacy: boolean };

/** AU-11: a freelancer or admin sets the first password from the invitation link (`?token=`, valid 7 days). */
export default function InvitationPage() {
  const { t } = useTranslation();
  const [params] = useSearchParams();
  const token = params.get('token') ?? '';
  const { finish } = useAuthFlow();
  const [state, setState] = useState<'form' | 'expired' | 'used'>(token ? 'form' : 'expired');
  const [formError, setFormError] = useState<ReactNode>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: { password: '', confirm: '', acceptTerms: false, acceptPrivacy: false } });

  const onSubmit = handleSubmit(async ({ password, acceptTerms, acceptPrivacy }) => {
    setFormError(null);
    try {
      // An admin gets the second-factor challenge here; a freelancer gets a session.
      await finish(await acceptInvitation({ token, password, acceptTerms, acceptPrivacy }));
    } catch (e) {
      if (e instanceof ApiError && e.code === 'invalid_or_expired_token') setState('expired');
      // UAT-06: 409 invitation_already_used (older builds: 422 invitation_already_accepted).
      else if (e instanceof ApiError && (e.code === 'invitation_already_used' || e.code === 'invitation_already_accepted')) setState('used');
      else if (!applyFieldErrors(e, setError, ['password', 'acceptTerms', 'acceptPrivacy'], t)) setFormError(authError(e, t));
    }
  });

  if (state === 'expired') {
    return (
      <AuthCard title={t('auth.invitationExpiredTitle')}>
        <Alert variant="warning">{t('auth.invitationExpiredBody')}</Alert>
        <AuthLink to="/auth/sign-in">{t('auth.backToSignIn')}</AuthLink>
      </AuthCard>
    );
  }
  if (state === 'used') {
    return (
      <AuthCard title={t('auth.invitationUsedTitle')}>
        <Alert variant="info">{t('auth.invitationUsedBody')}</Alert>
        <Link
          to="/auth/sign-in"
          className="inline-flex h-11 items-center justify-center rounded-md bg-primary px-4 font-medium text-on-action hover:bg-primary-hover"
        >
          {t('auth.signInLink')}
        </Link>
      </AuthCard>
    );
  }
  return (
    <AuthCard title={t('auth.invitationTitle')} lead={t('auth.invitationLead')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.newPassword')} helper={t('auth.passwordHelp')} error={errors.password?.message}>
          <PasswordInput autoComplete="new-password" disabled={isSubmitting} {...register('password')} />
        </Field>
        <Field label={t('auth.confirmPassword')} error={errors.confirm?.message}>
          <PasswordInput autoComplete="new-password" disabled={isSubmitting} {...register('confirm')} />
        </Field>
        <Check label={t('auth.acceptTerms')} error={errors.acceptTerms?.message} {...register('acceptTerms')} />
        <Check label={t('auth.acceptPrivacy')} error={errors.acceptPrivacy?.message} {...register('acceptPrivacy')} />
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.invitationSubmit')}
        </Button>
      </form>
    </AuthCard>
  );
}
