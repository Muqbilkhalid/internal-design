import { useEffect } from 'react';
import { useLocation } from 'react-router';
import { useTranslation } from 'react-i18next';

/** Sets document.title to "<first h1> – <app name>" on every route and language change (WCAG 2.4.2). Pages are lazy, so it watches the DOM. */
export function usePageTitle() {
  const { t, i18n } = useTranslation();
  const { pathname } = useLocation();
  useEffect(() => {
    const app = t('appName');
    const update = () => {
      const h1 = document.querySelector('main h1')?.textContent?.trim();
      const next = h1 ? `${h1} – ${app}` : app;
      if (document.title !== next) document.title = next;
    };
    update();
    const observer = new MutationObserver(update);
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
    return () => observer.disconnect();
  }, [t, i18n.language, pathname]);
}
