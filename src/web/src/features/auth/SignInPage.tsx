import { useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Link, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { applyFieldErrors } from '../../shared/lib/errors';
import { authError } from './AccountLocked';
import { ApiError } from '../../api/client';
import { loginEmail } from './authService';
import { AuthCard, AuthLink, Divider, PasswordInput } from './components/parts';
import { ExternalSignIn } from './components/ExternalSignIn';
import { emailRule } from './validation';
import { useSchema } from './useSchema';
import { useAuthFlow } from './useAuthFlow';

const makeSchema = (t: Parameters<typeof emailRule>[0]) =>
  z.object({ email: emailRule(t), password: z.string().min(1, t('auth.validation.passwordRequired')) });
type FormValues = { email: string; password: string };

export default function SignInPage() {
  const { t } = useTranslation();
  const { finish } = useAuthFlow();
  const navigate = useNavigate();
  const [formError, setFormError] = useState<ReactNode>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: { email: '', password: '' } });

  const onSubmit = handleSubmit(async ({ email, password }) => {
    setFormError(null);
    try {
      await finish(await loginEmail(email.trim(), password));
    } catch (e) {
      if (e instanceof ApiError && e.status === 403 && e.code === 'email_not_verified') {
        await navigate('/auth/verify-email', { replace: true, state: { email: email.trim(), notVerified: true } });
      } else if (e instanceof ApiError && e.status === 401) setFormError(t('auth.invalidCredentials'));
      else if (!applyFieldErrors(e, setError, ['email', 'password'], t)) setFormError(authError(e, t));
    }
  });

  return (
    <AuthCard title={t('auth.signInTitle')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.email')} error={errors.email?.message}>
          <Input type="email" autoComplete="username" ltr disabled={isSubmitting} {...register('email')} />
        </Field>
        <Field label={t('auth.password')} error={errors.password?.message}>
          <PasswordInput autoComplete="current-password" disabled={isSubmitting} {...register('password')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.submit')}
        </Button>
        <AuthLink to="/auth/forgot-password">{t('auth.forgotLink')}</AuthLink>
      </form>
      <Divider label={t('auth.or')} />
      <Button asChild variant="secondary" size="lg">
        <Link to="/auth/otp">{t('auth.continueWithMobile')}</Link>
      </Button>
      <ExternalSignIn mode="signIn" />
      <p className="text-sm">
        {t('auth.noAccount')} <AuthLink to="/auth/sign-up">{t('auth.signUpLink')}</AuthLink>
      </p>
    </AuthCard>
  );
}
