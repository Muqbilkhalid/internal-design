import { useEffect, useId, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, CodeInput } from '../../shared/ui';
import { ApiError } from '../../api/client';
import { errorMessage, needsProfile } from '../../shared/lib/errors';
import { authError } from './AccountLocked';
import { toLanguage } from '../../shared/lib/i18n';
import { requestOtp, verifyOtp } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { parseCodeLength } from './validation';
import { useCooldown } from './useCooldown';
import { useAuthFlow } from './useAuthFlow';

export const OTP_RESEND_SECONDS = 60;
/** Boxes shown when the API did not announce a length (the server default). */
const DEFAULT_LENGTH = 6;

/**
 * AU-05: the SMS code in one box per digit (length from the API, 4–8) with a 60 s resend timer.
 * The code is sent as soon as the last box is filled (CR-6: no Verify button; a wrong code clears the boxes).
 * A new number continues to the profile step. After 3 wrong tries the API answers `otp_attempts_exceeded`:
 * the boxes are cleared and locked until a new code is requested.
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
  const [code, setCode] = useState('');
  const [busy, setBusy] = useState(false);
  const errorId = useId();
  const resendRef = useRef<HTMLButtonElement>(null);
  const { left, restart } = useCooldown(OTP_RESEND_SECONDS);

  // Resend always follows the 60 s gap (the API applies it after a lockout too). After a lockout the
  // button takes focus as soon as it is enabled.
  const canResend = left <= 0;
  useEffect(() => {
    if (locked && canResend) resendRef.current?.focus();
  }, [locked, canResend]);

  if (!mobile) return <Navigate to="/auth/otp" replace />;

  // Called once, when the last box is filled. The boxes stay locked while the call runs.
  async function submit(full: string) {
    setFormError(null);
    setResent(false);
    setBusy(true);
    try {
      await finish(await verifyOtp(mobile!, full));
    } catch (e) {
      setCode('');
      if (needsProfile(e)) await navigate('/auth/complete-profile', { replace: true, state: { kind: 'otp', mobile, code: full, codeLength } });
      else {
        setFormError(authError(e, t));
        if (e instanceof ApiError && e.code === 'otp_attempts_exceeded') setLocked(true);
      }
    } finally {
      setBusy(false);
    }
  }

  async function resend() {
    setFormError(null);
    try {
      const { codeLength: length } = await requestOtp(mobile!, toLanguage(i18n.language));
      if (length) setCodeLength(length);
      setLocked(false);
      setCode('');
      setResent(true);
      restart(OTP_RESEND_SECONDS);
    } catch (e) {
      setFormError(errorMessage(e, t));
    }
  }

  return (
    <AuthCard title={t('auth.otpVerifyTitle')} lead={t('auth.otpVerifyLead', { mobile })}>
      <div className="flex flex-col gap-4">
        <div id={errorId}>{formError && <Alert variant="error">{formError}</Alert>}</div>
        {resent && <Alert variant="success">{t('auth.codeResent')}</Alert>}
        <CodeInput
          label={t('auth.code')}
          helper={codeLength ? t('auth.codeHelp', { length: codeLength }) : undefined}
          length={codeLength ?? DEFAULT_LENGTH}
          value={code}
          onChange={setCode}
          onComplete={(full) => void submit(full)}
          errorId={formError ? errorId : undefined}
          invalid={Boolean(formError)}
          disabled={busy || locked}
          autoFocus
        />
      </div>
      <Button ref={resendRef} variant="tertiary" disabled={!canResend} onClick={() => void resend()}>
        {!canResend ? t('auth.resendIn', { seconds: left }) : t('auth.resend')}
      </Button>
      <AuthLink to="/auth/otp">{t('auth.changeNumber')}</AuthLink>
    </AuthCard>
  );
}
