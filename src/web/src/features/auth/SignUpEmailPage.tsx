import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { applyFieldErrors, errorMessage } from '../../shared/lib/errors';
import { setLanguage, toLanguage } from '../../shared/lib/i18n';
import { useAuth } from './AuthContext';
import { registerEmail } from './authService';
import { AuthCard, AuthLink, Check, PasswordInput } from './components/parts';
import { emailRule, fullNameRule, mustAccept, newPasswordRule } from './validation';
import { useSchema } from './useSchema';

const makeSchema = (t: Parameters<typeof emailRule>[0]) =>
  z.object({
    fullName: fullNameRule(t),
    email: emailRule(t),
    password: newPasswordRule(t),
    language: z.enum(['ar', 'en']),
    acceptTerms: mustAccept(t),
    acceptPrivacy: mustAccept(t),
    marketingOptIn: z.boolean(),
  });
type FormValues = z.infer<ReturnType<typeof makeSchema>>;

/** AU-03: email sign-up (clients only). The API returns a session; the user then verifies the email. */
export default function SignUpEmailPage() {
  const { t, i18n } = useTranslation();
  const { completeSignIn } = useAuth();
  const navigate = useNavigate();
  const [formError, setFormError] = useState<string | null>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: { fullName: '', email: '', password: '', language: toLanguage(i18n.language), acceptTerms: false, acceptPrivacy: false, marketingOptIn: false },
  });

  const onSubmit = handleSubmit(async ({ email, password, language, fullName, acceptTerms, acceptPrivacy, marketingOptIn }) => {
    setFormError(null);
    try {
      const tokens = await registerEmail({ email, password, profile: { fullName, language, acceptTerms, acceptPrivacy, marketingOptIn } });
      await completeSignIn(tokens);
      await navigate('/auth/verify-email', { replace: true, state: { email: email.trim() } });
    } catch (e) {
      if (!applyFieldErrors(e, setError, ['fullName', 'email', 'password', 'acceptTerms', 'acceptPrivacy'], t)) {
        setFormError(errorMessage(e, t));
      }
    }
  });

  return (
    <AuthCard title={t('auth.signUpEmailTitle')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.fullName')} error={errors.fullName?.message}>
          <Input autoComplete="name" disabled={isSubmitting} {...register('fullName')} />
        </Field>
        <Field label={t('auth.email')} error={errors.email?.message}>
          <Input type="email" autoComplete="email" ltr disabled={isSubmitting} {...register('email')} />
        </Field>
        <Field label={t('auth.password')} helper={t('auth.passwordHelp')} error={errors.password?.message}>
          <PasswordInput autoComplete="new-password" disabled={isSubmitting} {...register('password')} />
        </Field>
        <Field label={t('auth.language')}>
          <select
            className="h-10 w-full rounded-md border border-line-strong bg-surface px-3"
            {...register('language', { onChange: (e: { target: { value: string } }) => void setLanguage(toLanguage(e.target.value)) })}
          >
            <option value="ar">{t('auth.languageAr')}</option>
            <option value="en">{t('auth.languageEn')}</option>
          </select>
        </Field>
        <Check label={t('auth.acceptTerms')} error={errors.acceptTerms?.message} {...register('acceptTerms')} />
        <Check label={t('auth.acceptPrivacy')} error={errors.acceptPrivacy?.message} {...register('acceptPrivacy')} />
        <Check label={t('auth.marketing')} {...register('marketingOptIn')} />
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.createAccount')}
        </Button>
      </form>
      <p className="text-sm">
        {t('auth.haveAccount')} <AuthLink to="/auth/sign-in">{t('auth.signInLink')}</AuthLink>
      </p>
    </AuthCard>
  );
}
