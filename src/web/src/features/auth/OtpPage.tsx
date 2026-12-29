import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { applyFieldErrors, errorMessage } from '../../shared/lib/errors';
import { toLanguage } from '../../shared/lib/i18n';
import { requestOtp } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { mobileRule, normalizeSaudiMobile } from './validation';
import { useSchema } from './useSchema';

const makeSchema = (t: Parameters<typeof mobileRule>[0]) => z.object({ mobile: mobileRule(t) });

/** AU-04: Saudi mobile number; the API sends the 6-digit code by SMS. */
export default function OtpPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const [formError, setFormError] = useState<string | null>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<{ mobile: string }>({ resolver: zodResolver(schema), defaultValues: { mobile: '' } });

  const onSubmit = handleSubmit(async ({ mobile }) => {
    setFormError(null);
    const e164 = normalizeSaudiMobile(mobile)!;
    try {
      const { codeLength } = await requestOtp(e164, toLanguage(i18n.language));
      await navigate('/auth/otp/verify', { state: { mobile: e164, codeLength } });
    } catch (e) {
      if (!applyFieldErrors(e, setError, ['mobile'], t)) setFormError(errorMessage(e, t));
    }
  });

  return (
    <AuthCard title={t('auth.otpTitle')} lead={t('auth.otpLead')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.mobile')} helper={t('auth.mobileHelp')} error={errors.mobile?.message}>
          <Input type="tel" inputMode="tel" autoComplete="tel" placeholder="05XXXXXXXX" ltr disabled={isSubmitting} {...register('mobile')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.sendCode')}
        </Button>
      </form>
      <AuthLink to="/auth/sign-in">{t('auth.backToSignIn')}</AuthLink>
    </AuthCard>
  );
}
