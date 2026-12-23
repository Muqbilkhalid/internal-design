import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import { Alert, Spinner } from '../../shared/ui';
import { getPreferences, savePreferences } from './notificationsApi';
import type { Preference } from './notificationsApi';
import { EDITABLE_CATEGORIES } from './notificationLink';

export default function PreferencesPage() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [prefs, setPrefs] = useState<Preference[] | null>(null);
  const [error, setError] = useState(false);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    getPreferences().then(setPrefs, () => setError(true));
  }, []);

  const enabled = (c: string) => prefs?.find((p) => p.category === c)?.enabled ?? true;
  const toggle = async (category: string) => {
    if (!prefs) return;
    const next = EDITABLE_CATEGORIES.map((c) => ({ category: c, channel: 'EMAIL', enabled: c === category ? !enabled(c) : enabled(c) }));
    setSaved(false);
    setError(false);
    try {
      setPrefs(await savePreferences(next));
      setSaved(true);
    } catch {
      setError(true);
    }
  };

  return (
    <section className="mx-auto max-w-2xl space-y-4">
      <Link to={`/${user?.role ?? 'client'}/notifications`} className="text-sm text-primary">
        {t('notifications.back')}
      </Link>
      <h1 className="text-xl font-semibold">{t('notifications.prefsTitle')}</h1>
      <p className="text-fg-secondary">{t('notifications.prefsIntro')}</p>
      {!prefs && !error && <Spinner />}
      {error && <Alert variant="error">{t('notifications.prefsError')}</Alert>}
      {saved && <Alert variant="success">{t('notifications.prefsSaved')}</Alert>}
      {prefs && (
        <ul className="divide-y divide-line rounded-md border border-line bg-surface">
          {EDITABLE_CATEGORIES.map((c) => (
            <li key={c} className="flex items-center justify-between gap-3 p-3">
              <label htmlFor={`pref-${c}`} className="flex-1">
                <span className="block font-medium">{t(`notifications.cat.${c}`)}</span>
                <span className="block text-sm text-fg-secondary">{t(`notifications.cat.${c}Hint`)}</span>
              </label>
              <input id={`pref-${c}`} type="checkbox" role="switch" className="h-5 w-5" checked={enabled(c)} onChange={() => void toggle(c)} />
            </li>
          ))}
          <li className="flex items-center justify-between gap-3 p-3 opacity-70">
            <label htmlFor="pref-WORKFLOW" className="flex-1">
              <span className="block font-medium">{t('notifications.cat.WORKFLOW')}</span>
              <span className="block text-sm text-fg-secondary">{t('notifications.cat.WORKFLOWHint')}</span>
            </label>
            <input id="pref-WORKFLOW" type="checkbox" role="switch" className="h-5 w-5" checked disabled readOnly />
          </li>
        </ul>
      )}
    </section>
  );
}
