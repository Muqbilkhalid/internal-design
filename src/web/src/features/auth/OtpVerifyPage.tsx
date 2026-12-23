import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Navigate, useLocation, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { errorMessage, needsProfile } from '../../shared/lib/errors';
import { toLanguage } from '../../shared/lib/i18n';
import { requestOtp, verifyOtp } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { codeRule } from './validation';
import { useSchema } from './useSchema';
import { useCooldown } from './useCooldown';
import { useAuthFlow } from './useAuthFlow';

export const OTP_RESEND_SECONDS = 60;
const makeSchema = (t: Parameters<typeof codeRule>[0]) => z.object({ code: codeRule(t) });

/** AU-05: the 6-digit code with a 60 s resend timer. A new number continues to the profile step. */
export default function OtpVerifyPage() {
  const { t, i18n } = useTranslation();
  const location = useLocation();
  const navigate = useNavigate();
  const { finish } = useAuthFlow();
  const mobile = (location.state as { mobile?: string } | null)?.mobile;
  const [formError, setFormError] = useState<string | null>(null);
  const [resent, setResent] = useState(false);
  const { left, restart } = useCooldown(OTP_RESEND_SECONDS);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<{ code: string }>({ resolver: zodResolver(schema), defaultValues: { code: '' } });

  if (!mobile) return <Navigate to="/auth/otp" replace />;

  const onSubmit = handleSubmit(async ({ code }) => {
    setFormError(null);
    setResent(false);
    try {
      await finish(await verifyOtp(mobile, code.trim()));
    } catch (e) {
      if (needsProfile(e)) await navigate('/auth/complete-profile', { replace: true, state: { kind: 'otp', mobile, code: code.trim() } });
      else setFormError(errorMessage(e, t));
    }
  });

  async function resend() {
    setFormError(null);
    try {
      await requestOtp(mobile!, toLanguage(i18n.language));
      setResent(true);
      restart(OTP_RESEND_SECONDS);
    } catch (e) {
      setFormError(errorMessage(e, t));
    }
  }

  return (
    <AuthCard title={t('auth.otpVerifyTitle')} lead={t('auth.otpVerifyLead', { mobile })}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        {resent && <Alert variant="success">{t('auth.codeResent')}</Alert>}
        <Field label={t('auth.code')} error={errors.code?.message}>
          <Input inputMode="numeric" autoComplete="one-time-code" maxLength={6} ltr disabled={isSubmitting} {...register('code')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.verify')}
        </Button>
      </form>
      <Button variant="tertiary" disabled={left > 0} onClick={() => void resend()}>
        {left > 0 ? t('auth.resendIn', { seconds: left }) : t('auth.resend')}
      </Button>
      <AuthLink to="/auth/otp">{t('auth.changeNumber')}</AuthLink>
    </AuthCard>
  );
}
