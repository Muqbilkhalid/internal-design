import { useEffect, useId, useRef, useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Apple } from 'lucide-react';
import { Alert, Button, Field, Input, useDialogFocus } from '../../shared/ui';
import { ApiError } from '../../api/client';
import { errorMessage } from '../../shared/lib/errors';
import { toLanguage } from '../../shared/lib/i18n';
import { appleClientId, appleSignIn, googleClientId, renderGoogleButton } from '../auth/externalProviders';
import { PasswordInput } from '../auth/components/parts';
import { useCooldown } from '../auth/useCooldown';
import { reauth, requestReauthOtp } from './accountService';
import type { LoginMethods, Provider, ReauthProof } from './accountService';

/** The API refuses a new code earlier than this after the last one (also after a lockout). */
const RESEND_SECONDS = 60;

type Method ='password' | 'otp' | Provider;

/** The code has the announced length (4–8 digits when the API did not say). */
function otpShapeOk(code: string, length?: number): boolean {
  return (length ? new RegExp(`^\\d{${length}}$`) : /^\d{4,8}$/).test(code.trim());
}

/** The ways this account can prove itself: password, SMS code to the confirmed mobile, a linked provider that is configured. */
export function availableMethods(m: LoginMethods): Method[] {
  const out: Method[] = [];
  if (m.password) out.push('password');
  if (m.mobile) out.push('otp');
  for (const l of m.logins) {
    if (l.provider === 'google' && googleClientId()) out.push('google');
    if (l.provider === 'apple' && appleClientId()) out.push('apple');
  }
  return out;
}

interface Props {
  methods: LoginMethods;
  title: string;
  description: ReactNode;
  confirmLabel: string;
  danger?: boolean;
  /** Runs the sensitive call with the fresh re-authentication token; throw to show the error here. */
  onConfirm: (reauthToken: string) => Promise<void>;
  onClose: () => void;
}

/** Modal that asks for re-authentication, then runs the action (unlink a login, delete the account). */
export function ReauthDialog({ methods, title, description, confirmLabel, danger = false, onConfirm, onClose }: Props) {
  const { t, i18n } = useTranslation();
  const available = availableMethods(methods);
  const [method, setMethod] = useState<Method | undefined>(available[0]);
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [codeSent, setCodeSent] = useState(false);
  const [codeLength, setCodeLength] = useState<number | undefined>(undefined);
  const [locked, setLocked] = useState(false);
  const { left, restart } = useCooldown(0);
  const sendRef = useRef<HTMLButtonElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const titleId = useId();
  const dialogRef = useDialogFocus<HTMLDivElement>();
  const googleRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && !busy && onClose();
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [busy, onClose]);

  // After a lockout the "send a new code" button takes focus.
  useEffect(() => {
    if (locked && !busy && left <= 0) sendRef.current?.focus();
  }, [locked, busy, left]);

  async function run(proof: ReauthProof) {
    setError(null);
    setBusy(true);
    try {
      await onConfirm(await reauth(proof));
    } catch (e) {
      setError(errorMessage(e, t));
      setBusy(false);
      if (proof.kind === 'otp' && e instanceof ApiError && e.code === 'otp_attempts_exceeded') {
        setLocked(true);
        setCode('');
      }
    }
  }

  async function sendCode() {
    setError(null);
    setBusy(true);
    try {
      const { codeLength: length } = await requestReauthOtp();
      if (length) setCodeLength(length);
      setLocked(false);
      setCode('');
      setCodeSent(true);
      restart(RESEND_SECONDS);
    } catch (e) {
      setError(errorMessage(e, t));
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    const el = googleRef.current;
    if (method !== 'google' || !el) return;
    renderGoogleButton(el, {
      text: 'signin_with',
      locale: toLanguage(i18n.language),
      onToken: (idToken, nonce) => void run({ kind: 'provider', provider: 'google', idToken, nonce }),
    }).catch(() => setError(t('auth.external.loadFailed')));
    // run only uses stable setters and the props at click time; render the button again per method/language.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [method, i18n.language]);

  async function onApple() {
    setError(null);
    try {
      const { idToken, nonce } = await appleSignIn();
      await run({ kind: 'provider', provider: 'apple', idToken, nonce });
    } catch {
      setError(t('auth.external.loadFailed'));
    }
  }

  function onSubmit(e: FormEvent) {
    e.preventDefault();
    if (method === 'password') void run({ kind: 'password', password });
    else if (method === 'otp') void run({ kind: 'otp', code: code.trim() });
  }

  const label = (m: Method) => t(`account.reauth.methods.${m}`);

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
      <div ref={dialogRef} role="dialog" aria-modal="true" aria-labelledby={titleId} className="flex w-full max-w-md flex-col gap-4 rounded-lg bg-surface p-6 shadow-lg">
        <h2 id={titleId} className="text-lg font-semibold">
          {title}
        </h2>
        <div className="text-sm text-fg-secondary">{description}</div>
        {error && <Alert variant="error">{error}</Alert>}
        {available.length === 0 ? (
          <Alert variant="warning">{t('account.reauth.noMethod')}</Alert>
        ) : (
          <>
            {available.length > 1 && (
              <div role="group" aria-label={t('account.reauth.choose')} className="flex flex-wrap gap-2">
                {available.map((m) => (
                  <Button key={m} size="sm" variant={m === method ? 'primary' : 'secondary'} aria-pressed={m === method} disabled={busy} onClick={() => setMethod(m)}>
                    {label(m)}
                  </Button>
                ))}
              </div>
            )}
            <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3">
              {method === 'password' && (
                <Field label={t('auth.password')}>
                  <PasswordInput autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} disabled={busy} />
                </Field>
              )}
              {method === 'otp' && (
                <>
                  <p className="text-sm">{t('account.reauth.otpHint', { mobile: methods.mobile })}</p>
                  <Button ref={sendRef} variant="secondary" loading={busy && !codeSent} disabled={busy || left > 0} onClick={() => void sendCode()}>
                    {left > 0 ? t('auth.resendIn', { seconds: left }) : codeSent ? t('account.reauth.resendCode') : t('account.reauth.sendCode')}
                  </Button>
                  {codeSent && (
                    <Field label={t('account.reauth.code')} helper={codeLength ? t('auth.codeHelp', { length: codeLength }) : undefined}>
                      <Input
                        inputMode="numeric"
                        autoComplete="one-time-code"
                        maxLength={codeLength ?? 8}
                        ltr
                        value={code}
                        onChange={(e) => setCode(e.target.value)}
                        disabled={busy || locked}
                      />
                    </Field>
                  )}
                </>
              )}
              {method === 'google' && <div ref={googleRef} className="flex justify-center" />}
              {method === 'apple' && (
                <Button variant="secondary" icon={<Apple size={20} aria-hidden="true" />} disabled={busy} onClick={() => void onApple()}>
                  {t('auth.external.apple')}
                </Button>
              )}
              {(method === 'password' || (method === 'otp' && codeSent)) && (
                <Button type="submit" variant={danger ? 'danger' : 'primary'} loading={busy} disabled={method === 'password' ? !password : locked || !otpShapeOk(code, codeLength)}>
                  {confirmLabel}
                </Button>
              )}
            </form>
          </>
        )}
        <Button variant="tertiary" disabled={busy} onClick={onClose}>
          {t('account.cancel')}
        </Button>
      </div>
    </div>
  );
}
