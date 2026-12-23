import { useTranslation } from 'react-i18next';
import { Card } from '../shared/ui';
import type { Role } from '../features/auth/roles';

export function HomePlaceholder({ role }: { role: Role }) {
  const { t } = useTranslation();
  return (
    <Card>
      <h1 className="mb-1 text-2xl font-semibold">{t(`home.${role}`)}</h1>
      <p className="text-fg-secondary">{t('home.placeholder')}</p>
    </Card>
  );
}
