import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui';
import { adminNav } from './adminNav';

/** /admin: the dashboard with a card per section. */
export default function AdminHome() {
  const { t } = useTranslation();
  return (
    <div>
      <h1 className="mb-4 text-2xl font-semibold">{t('home.admin')}</h1>
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {adminNav.map((n) => (
          <Link key={n.to} to={n.to} className="block">
            <Card className="h-full hover:bg-subtle">
              <h2 className="font-semibold text-primary">{t(`admin.nav.${n.key}`)}</h2>
              <p className="text-sm text-fg-secondary">{t(`admin.navHint.${n.key}`)}</p>
            </Card>
          </Link>
        ))}
      </div>
    </div>
  );
}
