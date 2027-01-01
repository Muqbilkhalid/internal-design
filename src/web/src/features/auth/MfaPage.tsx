import { useId, useState } from 'react';
import type { ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, CodeInput } from '../../shared/ui';
import { authError, isAttemptsExceeded } from './AccountLocked';
import { mfaSend, mfaVerify } from './authService';
import type { MfaChallenge } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { useCooldown } from './useCooldown';
import { useAuthFlow } from './useAuthFlow';

const CODE_LENGTH = 6;

/** AU-08: admin second factor (6 boxes, sent when the last one is filled). The challenge lives in the router state only (a reload starts over). */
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
  const [code, setCode] = useState('');
  const [busy, setBusy] = useState(false);
  const errorId = useId();
  const { left, restart } = useCooldown(Number(challenge?.resendAfterSeconds ?? 60));

  if (!challenge) return <Navigate to="/auth/sign-in" replace />;

  // Called once, when the last box is filled (CR-6: no Verify button).
  async function submit(full: string) {
    setFormError(null);
    setResent(false);
    setBusy(true);
    try {
      await finish({ kind: 'tokens', tokens: await mfaVerify(challenge!.mfaToken, full) });
    } catch (e) {
      setCode('');
      setFormError(authError(e, t));
      // The code is used up: "send a new code" works at once.
      if (isAttemptsExceeded(e)) restart(0);
    } finally {
      setBusy(false);
    }
  }

  async function resend() {
    setFormError(null);
    try {
      const next = await mfaSend(challenge!.mfaToken);
      setSent({ ...challenge!, ...next });
      setCode('');
      setResent(true);
      restart(Number(next.resendAfterSeconds ?? 60));
    } catch (e) {
      setFormError(authError(e, t));
    }
  }

  return (
    <AuthCard title={t('auth.mfaTitle')} lead={t('auth.mfaLead', { target: challenge.maskedTarget })}>
      <div className="flex flex-col gap-4">
        <div id={errorId}>{formError && <Alert variant="error">{formError}</Alert>}</div>
        {resent && <Alert variant="success">{t('auth.codeResent')}</Alert>}
        <CodeInput
          label={t('auth.code')}
          length={CODE_LENGTH}
          value={code}
          onChange={setCode}
          onComplete={(full) => void submit(full)}
          errorId={formError ? errorId : undefined}
          invalid={Boolean(formError)}
          disabled={busy}
          autoFocus
        />
      </div>
      <Button variant="tertiary" disabled={left > 0} onClick={() => void resend()}>
        {left > 0 ? t('auth.resendIn', { seconds: left }) : t('auth.resend')}
      </Button>
      <AuthLink to="/auth/sign-in">{t('auth.backToSignIn')}</AuthLink>
    </AuthCard>
  );
}
