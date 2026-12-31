import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Apple } from 'lucide-react';
import { Alert, Button } from '../../../shared/ui';
import { needsProfile } from '../../../shared/lib/errors';
import { authError } from '../AccountLocked';
import { toLanguage } from '../../../shared/lib/i18n';
import { signInExternal } from '../authService';
import type { ExternalProvider } from '../authService';
import { appleClientId, appleSignIn, googleClientId, renderGoogleButton } from '../externalProviders';
import { useAuthFlow } from '../useAuthFlow';

/** Google and Apple buttons. An unknown account is sent to the profile step (name + consent) first. */
export function ExternalSignIn({ mode }: { mode: 'signIn' | 'signUp' }) {
  const { t, i18n } = useTranslation();
  const { finish } = useAuthFlow();
  const navigate = useNavigate();
  const [error, setError] = useState<ReactNode>(null);
  const [busy, setBusy] = useState(false);
  const googleRef = useRef<HTMLDivElement>(null);
  const googleConfigured = googleClientId() !== '';
  const appleConfigured = appleClientId() !== '';

  async function handleToken(provider: ExternalProvider, idToken: string, nonce: string) {
    setError(null);
    setBusy(true);
    try {
      await finish(await signInExternal(provider, { idToken, nonce }));
    } catch (e) {
      if (needsProfile(e)) {
        await navigate('/auth/complete-profile', { state: { kind: provider, idToken, nonce } });
      } else {
        setError(authError(e, t));
      }
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    const el = googleRef.current;
    if (!el || !googleClientId()) return;
    renderGoogleButton(el, {
      text: mode === 'signIn' ? 'signin_with' : 'signup_with',
      locale: toLanguage(i18n.language),
      onToken: (idToken, nonce) => void handleToken('google', idToken, nonce),
    }).catch(() => setError(t('auth.external.loadFailed')));
    // handleToken only uses stable setters and hooks; the button is rendered again when the language changes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mode, i18n.language]);

  async function onApple() {
    setError(null);
    try {
      const { idToken, nonce } = await appleSignIn();
      await handleToken('apple', idToken, nonce);
    } catch (e) {
      // The user closing Apple's popup is not an error worth showing.
      const closed = typeof e === 'object' && e !== null && 'error' in e && (e as { error: string }).error === 'popup_closed_by_user';
      if (!closed) setError(t('auth.external.loadFailed'));
    }
  }

  return (
    <div className="flex flex-col gap-3" aria-busy={busy || undefined}>
      {googleConfigured ? (
        <div ref={googleRef} className="flex justify-center" />
      ) : (
        <Button variant="secondary" size="lg" disabled aria-describedby="google-not-configured">
          {t('auth.external.google')}
        </Button>
      )}
      {appleConfigured ? (
        <Button variant="secondary" size="lg" icon={<Apple size={20} aria-hidden="true" />} loading={busy} onClick={() => void onApple()}>
          {t('auth.external.apple')}
        </Button>
      ) : (
        <Button variant="secondary" size="lg" icon={<Apple size={20} aria-hidden="true" />} disabled aria-describedby="apple-not-configured">
          {t('auth.external.apple')}
        </Button>
      )}
      {!googleConfigured && (
        <p id="google-not-configured" className="text-xs text-fg-tertiary">
          {t('auth.external.googleNotConfigured')}
        </p>
      )}
      {!appleConfigured && (
        <p id="apple-not-configured" className="text-xs text-fg-tertiary">
          {t('auth.external.appleNotConfigured')}
        </p>
      )}
      {error && <Alert variant="error">{error}</Alert>}
    </div>
  );
}
