import { useEffect, useMemo, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Navigate, useLocation, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { ApiError } from '../../api/client';
import { errorMessage, needsProfile } from '../../shared/lib/errors';
import { authError } from './AccountLocked';
import { toLanguage } from '../../shared/lib/i18n';
import { requestOtp, verifyOtp } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { otpCodeRule, parseCodeLength } from './validation';
import { useCooldown } from './useCooldown';
import { useAuthFlow } from './useAuthFlow';

export const OTP_RESEND_SECONDS = 60;
const makeSchema = (length: number | undefined) => (t: Parameters<typeof otpCodeRule>[0]) => z.object({ code: otpCodeRule(t, length) });

/**
 * AU-05: the SMS code (length from the API, 4–8; 4–8 digits if unknown) with a 60 s resend timer.
 * A new number continues to the profile step. After 3 wrong tries the API answers `otp_attempts_exceeded`:
 * the field is cleared and locked until a new code is requested.
 */
export default function OtpVerifyPage() {
  const { t, i18n } = useTranslation();
  const location = useLocation();
  const navigate = useNavigate();
  const { finish } = useAuthFlow();
  const state = location.state as { mobile?: string; codeLength?: number; locked?: boolean } | null;
  const mobile = state?.mobile;
  const [codeLength, setCodeLength] = useState<number | undefined>(parseCodeLength(state?.codeLength));
  // `locked` arrives from the profile step when its re-sent code hit the 3-try limit.
  const [formError, setFormError] = useState<ReactNode>(state?.locked ? t('errors.otp_attempts_exceeded') : null);
  const [locked, setLocked] = useState(state?.locked === true);
  const [resent, setResent] = useState(false);
  const resendRef = useRef<HTMLButtonElement>(null);
  const { left, restart } = useCooldown(OTP_RESEND_SECONDS);
  const schema = useMemo(() => makeSchema(codeLength)(t), [t, i18n.language, codeLength]); // eslint-disable-line react-hooks/exhaustive-deps
  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<{ code: string }>({ resolver: zodResolver(schema), defaultValues: { code: '' } });

  // Resend always follows the 60 s gap (the API applies it after a lockout too). After a lockout the
  // button takes focus as soon as it is enabled.
  const canResend = left <= 0;
  useEffect(() => {
    if (locked && canResend) resendRef.current?.focus();
  }, [locked, canResend]);

  if (!mobile) return <Navigate to="/auth/otp" replace />;

  const onSubmit = handleSubmit(async ({ code }) => {
    setFormError(null);
    setResent(false);
    try {
      await finish(await verifyOtp(mobile, code.trim()));
    } catch (e) {
      if (needsProfile(e)) await navigate('/auth/complete-profile', { replace: true, state: { kind: 'otp', mobile, code: code.trim(), codeLength } });
      else {
        setFormError(authError(e, t));
        if (e instanceof ApiError && e.code === 'otp_attempts_exceeded') {
          setLocked(true);
          reset({ code: '' });
        }
      }
    }
  });

  async function resend() {
    setFormError(null);
    try {
      const { codeLength: length } = await requestOtp(mobile!, toLanguage(i18n.language));
      if (length) setCodeLength(length);
      setLocked(false);
      reset({ code: '' });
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
        <Field
          label={t('auth.code')}
          helper={codeLength ? t('auth.codeHelp', { length: codeLength }) : undefined}
          error={errors.code?.message}
        >
          <Input
            inputMode="numeric"
            autoComplete="one-time-code"
            maxLength={codeLength ?? 8}
            ltr
            disabled={isSubmitting || locked}
            {...register('code')}
          />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting} disabled={locked}>
          {t('auth.verify')}
        </Button>
      </form>
      <Button ref={resendRef} variant="tertiary" disabled={!canResend} onClick={() => void resend()}>
        {!canResend ? t('auth.resendIn', { seconds: left }) : t('auth.resend')}
      </Button>
      <AuthLink to="/auth/otp">{t('auth.changeNumber')}</AuthLink>
    </AuthCard>
  );
}
