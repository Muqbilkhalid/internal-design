import { Loader2 } from 'lucide-react';
import { useTranslation } from 'react-i18next';

export function Spinner({ size = 20, label }: { size?: number; label?: string }) {
  const { t } = useTranslation();
  return (
    <span role="status" className="inline-flex items-center">
      <Loader2 size={size} strokeWidth={1.75} className="animate-spin" aria-hidden="true" />
      <span className="sr-only">{label ?? t('states.loading')}</span>
    </span>
  );
}
