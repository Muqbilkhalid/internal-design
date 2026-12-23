import { useMemo } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';

/** Builds a validation schema whose messages follow the current language. */
export function useSchema<S>(make: (t: TFunction) => S): S {
  const { t, i18n } = useTranslation();
  // The factory is a module-level function; the schema is rebuilt only when the language changes.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  return useMemo(() => make(t), [t, i18n.language]);
}
