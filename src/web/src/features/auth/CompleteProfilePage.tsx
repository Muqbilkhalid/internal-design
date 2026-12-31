import { useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Navigate, useLocation, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { authError } from './AccountLocked';
import { setLanguage, toLanguage } from '../../shared/lib/i18n';
import { signInExternal, verifyOtp } from './authService';
import type { ExternalProvider } from './authService';
import { AuthCard, Check } from './components/parts';
import { fullNameRule, mustAccept } from './validation';
import { useSchema } from './useSchema';
import { useAuthFlow } from './useAuthFlow';

type Pending =
  | { kind: 'otp'; mobile: string; code: string; codeLength?: number }
  | { kind: ExternalProvider; idToken: string; nonce: string };

const makeSchema = (t: Parameters<typeof fullNameRule>[0]) =>
  z.object({
    fullName: fullNameRule(t),
    language: z.enum(['ar', 'en']),
    acceptTerms: mustAccept(t),
    acceptPrivacy: mustAccept(t),
    marketingOptIn: z.boolean(),
  });
type FormValues = z.infer<ReturnType<typeof makeSchema>>;

/** AU-06: first-time profile (name, language, consent) for a new account from mobile, Google or Apple. */
export default function CompleteProfilePage() {
  const { t, i18n } = useTranslation();
  const location = useLocation();
  const navigate = useNavigate();
  const { finish } = useAuthFlow();
  const pending = location.state as Pending | null;
  const [formError, setFormError] = useState<ReactNode>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: { fullName: '', language: toLanguage(i18n.language), acceptTerms: false, acceptPrivacy: false, marketingOptIn: false },
  });

  if (!pending?.kind) return <Navigate to="/auth/sign-in" replace />;

  const onSubmit = handleSubmit(async (profile) => {
    setFormError(null);
    try {
      const outcome =
        pending.kind === 'otp'
          ? await verifyOtp(pending.mobile, pending.code, profile)
          : await signInExternal(pending.kind, { idToken: pending.idToken, nonce: pending.nonce }, profile);
      await finish(outcome);
    } catch (e) {
      setFormError(authError(e, t));
      // 3 wrong tries: back to the code page, locked, with the message and focus on "Resend code".
      if (pending.kind === 'otp' && (e as { code?: string }).code === 'otp_attempts_exceeded') {
        await navigate('/auth/otp/verify', { replace: true, state: { mobile: pending.mobile, codeLength: pending.codeLength, locked: true } });
        return;
      }
      // A used or expired code / token cannot be retried here: go back to the start of that method.
      if (pending.kind === 'otp' && (e as { code?: string }).code === 'invalid_or_expired_code') {
        await navigate('/auth/otp', { replace: true });
      }
    }
  });

  return (
    <AuthCard title={t('auth.profileTitle')} lead={t('auth.profileLead')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.fullName')} error={errors.fullName?.message}>
          <Input autoComplete="name" disabled={isSubmitting} {...register('fullName')} />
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
    </AuthCard>
  );
}
