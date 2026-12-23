import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Apple } from 'lucide-react';
import { Alert, Button, Card } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { toLanguage } from '../../shared/lib/i18n';
import { appleClientId, appleSignIn, googleClientId, renderGoogleButton } from '../auth/externalProviders';
import { linkLogin, unlinkLogin } from './accountService';
import type { LoginMethods, Provider } from './accountService';
import { ReauthDialog } from './ReauthDialog';

const PROVIDERS: Provider[] = ['google', 'apple'];
const configured = (p: Provider) => (p === 'google' ? googleClientId() : appleClientId()) !== '';

interface Props {
  methods: LoginMethods;
  onChange: (m: LoginMethods) => void;
}

/** Linked Google / Apple logins: at most one per provider (P3M1-4). Unlinking asks for re-authentication. */
export function LoginsSection({ methods, onChange }: Props) {
  const { t, i18n } = useTranslation();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [unlinking, setUnlinking] = useState<Provider | null>(null);
  const googleRef = useRef<HTMLDivElement>(null);
  const linked = (p: Provider) => methods.logins.find((l) => l.provider.toLowerCase() === p);
  // Removing the only sign-in method would lock the user out; the API refuses it too (last_sign_in_method).
  const onlyMethod = !methods.password && !methods.mobile && methods.logins.length <= 1;

  async function link(provider: Provider, idToken: string, nonce: string) {
    setError(null);
    setBusy(true);
    try {
      onChange(await linkLogin(provider, { idToken, nonce }));
    } catch (e) {
      setError(errorMessage(e, t));
    } finally {
      setBusy(false);
    }
  }

  const needGoogleButton = configured('google') && !linked('google');
  useEffect(() => {
    const el = googleRef.current;
    if (!el || !needGoogleButton) return;
    renderGoogleButton(el, {
      text: 'signin_with',
      locale: toLanguage(i18n.language),
      onToken: (idToken, nonce) => void link('google', idToken, nonce),
    }).catch(() => setError(t('auth.external.loadFailed')));
    // link only uses stable setters; the button is rendered again when the language or link state changes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [needGoogleButton, i18n.language]);

  async function onApple() {
    setError(null);
    try {
      const { idToken, nonce } = await appleSignIn();
      await link('apple', idToken, nonce);
    } catch {
      setError(t('auth.external.loadFailed'));
    }
  }

  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">{t('account.logins.title')}</h2>
      <p className="mb-4 text-sm text-fg-secondary">{t('account.logins.help')}</p>
      {error && (
        <div className="mb-3">
          <Alert variant="error">{error}</Alert>
        </div>
      )}
      <ul className="flex flex-col divide-y divide-line">
        {PROVIDERS.map((p) => {
          const l = linked(p);
          return (
            <li key={p} className="flex flex-wrap items-center justify-between gap-3 py-3">
              <div>
                <p className="font-medium">{t(`account.logins.${p}`)}</p>
                <p className="text-sm text-fg-secondary">
                  {l ? (l.email ? t('account.logins.linkedAs', { email: l.email }) : t('account.logins.linked')) : t('account.logins.notLinked')}
                </p>
              </div>
              {l ? (
                <Button variant="danger-outline" size="sm" disabled={onlyMethod || busy} onClick={() => setUnlinking(p)}>
                  {t('account.logins.unlink')}
                </Button>
              ) : !configured(p) ? (
                <span className="text-sm text-fg-tertiary">{t('account.logins.notConfigured')}</span>
              ) : p === 'google' ? (
                <div ref={googleRef} />
              ) : (
                <Button variant="secondary" size="sm" icon={<Apple size={16} aria-hidden="true" />} loading={busy} onClick={() => void onApple()}>
                  {t('account.logins.link')}
                </Button>
              )}
            </li>
          );
        })}
      </ul>
      {onlyMethod && <p className="mt-3 text-sm text-fg-secondary">{t('account.logins.lastMethod')}</p>}
      {unlinking && (
        <ReauthDialog
          methods={methods}
          title={t('account.logins.unlinkTitle', { provider: t(`account.logins.${unlinking}`) })}
          description={t('account.logins.unlinkText')}
          confirmLabel={t('account.logins.unlink')}
          danger
          onClose={() => setUnlinking(null)}
          onConfirm={async (token) => {
            await unlinkLogin(unlinking, token);
            onChange({ ...methods, logins: methods.logins.filter((l) => l.provider.toLowerCase() !== unlinking) });
            setUnlinking(null);
          }}
        />
      )}
    </Card>
  );
}
