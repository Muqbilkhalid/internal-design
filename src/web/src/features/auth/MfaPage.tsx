import { useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Navigate, useLocation } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { authError, isAttemptsExceeded } from './AccountLocked';
import { mfaSend, mfaVerify } from './authService';
import type { MfaChallenge } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { codeRule } from './validation';
import { useSchema } from './useSchema';
import { useCooldown } from './useCooldown';
import { useAuthFlow } from './useAuthFlow';

const makeSchema = (t: Parameters<typeof codeRule>[0]) => z.object({ code: codeRule(t) });

/** AU-08: admin second factor. The challenge lives in the router state only (a reload starts over). */
export default function MfaPage() {
  const { t } = useTranslation();
  const location = useLocation();
  const { finish } = useAuthFlow();
  const initial = (location.state as { challenge?: MfaChallenge } | null)?.challenge;
  // A resend returns a new challenge (new mfaToken, expiry, delay); the old token is dead, so replace it.
  const [sent, setSent] = useState<MfaChallenge | null>(null);
  const challenge = sent ?? initial;
  const [formError, setFormError] = useState<ReactNode>(null);
  const [resent, setResent] = useState(false);
  const { left, restart } = useCooldown(Number(challenge?.resendAfterSeconds ?? 60));
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<{ code: string }>({ resolver: zodResolver(schema), defaultValues: { code: '' } });

  if (!challenge) return <Navigate to="/auth/sign-in" replace />;

  const onSubmit = handleSubmit(async ({ code }) => {
    setFormError(null);
    setResent(false);
    try {
      await finish({ kind: 'tokens', tokens: await mfaVerify(challenge.mfaToken, code.trim()) });
    } catch (e) {
      setFormError(authError(e, t));
      if (isAttemptsExceeded(e)) {
        // The code is used up: clear the field and let "send a new code" work at once.
        reset({ code: '' });
        restart(0);
      }
    }
  });

  async function resend() {
    setFormError(null);
    try {
      const next = await mfaSend(challenge!.mfaToken);
      setSent({ ...challenge!, ...next });
      setResent(true);
      restart(Number(next.resendAfterSeconds ?? 60));
    } catch (e) {
      setFormError(authError(e, t));
    }
  }

  return (
    <AuthCard title={t('auth.mfaTitle')} lead={t('auth.mfaLead', { target: challenge.maskedTarget })}>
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
      <AuthLink to="/auth/sign-in">{t('auth.backToSignIn')}</AuthLink>
    </AuthCard>
  );
}
