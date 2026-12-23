import { useTranslation } from 'react-i18next';
import { useOptionalAuth } from '../../features/auth/AuthContext';
import { pickLanguage, toLanguage } from '../lib/i18n';
import { Button } from './Button';

/** Shows the name of the other language. The pick applies at once and is saved to the account when signed in (P3M7-1). */
export function LanguageSwitch() {
  const { t, i18n } = useTranslation();
  const auth = useOptionalAuth();
  const next = toLanguage(i18n.language) === 'ar' ? 'en' : 'ar';
  const onClick = async () => {
    await pickLanguage(next);
    await auth?.saveLanguagePick();
  };
  return (
    <Button variant="tertiary" size="sm" onClick={() => void onClick()} lang={next} aria-label={t('language.label')}>
      {t('language.switch')}
    </Button>
  );
}
