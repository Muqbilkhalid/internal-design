import { Link, NavLink, Outlet } from 'react-router';
import { adminNav } from '../features/admin/adminNav';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../features/auth/AuthContext';
import { Button, LanguageSwitch } from '../shared/ui';
import { NotificationBell } from '../features/notifications/NotificationBell';
import { AdminSearchBox } from '../features/dashboard/AdminSearch';
import { ToastProvider } from '../shared/ui/Toast';

export function AuthLayout() {
  return (
    <div className="flex min-h-screen flex-col">
      <header className="flex justify-end p-4">
        <LanguageSwitch />
      </header>
      <main className="flex flex-1 items-start justify-center p-4 md:items-center">
        <Outlet />
      </main>
    </div>
  );
}

/** Shell shared by the client, freelancer and admin areas (role navigation comes with each area). */
export function AppLayout() {
  const { t } = useTranslation();
  const { user, signOut } = useAuth();
  return (
    <div className="min-h-screen">
      <header className="flex flex-wrap items-center justify-between gap-2 border-b border-line bg-surface px-4 py-2">
        <span className="text-lg font-semibold text-primary">{t('appName')}</span>
        <div className="flex min-w-0 flex-wrap items-center justify-end gap-2">
          {user?.role === 'admin' && <AdminSearchBox />}
          <LanguageSwitch />
          {user && <NotificationBell role={user.role} />}
          {user && (
            <Button asChild variant="tertiary" size="sm">
              <Link to={`/${user.role}/account`}>{t('nav.account')}</Link>
            </Button>
          )}
          <Button variant="secondary" size="sm" onClick={() => void signOut()}>
            {t('nav.signOut')}
          </Button>
        </div>
      </header>
      {user?.role === 'admin' && (
        <nav aria-label={t('admin.nav.label')} className="flex gap-1 overflow-x-auto border-b border-line bg-surface px-4 py-1">
          {adminNav.map((n) => (
            <NavLink
              key={n.to}
              to={n.to}
              className={({ isActive }) =>
                `whitespace-nowrap rounded-md px-3 py-1.5 text-sm ${isActive ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle'}`
              }
            >
              {t(`admin.nav.${n.key}`)}
            </NavLink>
          ))}
        </nav>
      )}
      {user?.role === 'client' && (
        <nav aria-label={t('clientNav.label')} className="flex gap-1 overflow-x-auto border-b border-line bg-surface px-4 py-1">
          {([['/client', 'home', true], ['/client/projects', 'projects', false], ['/client/projects/new', 'newProject', true]] as const).map(([to, key, end]) => (
            <NavLink
              key={to}
              to={to}
              end={end}
              className={({ isActive }) =>
                `whitespace-nowrap rounded-md px-3 py-1.5 text-sm ${isActive ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle'}`
              }
            >
              {t(`clientNav.${key}`)}
            </NavLink>
          ))}
        </nav>
      )}
      {user?.role === 'freelancer' && (
        <nav aria-label={t('freelancerNav.label')} className="flex gap-1 overflow-x-auto border-b border-line bg-surface px-4 py-1">
          {([['/freelancer', 'home', true], ['/freelancer/offers', 'offers', false], ['/freelancer/work', 'work', false], ['/freelancer/projects', 'projects', false]] as const).map(([to, key, end]) => (
            <NavLink
              key={to}
              to={to}
              end={end}
              className={({ isActive }) =>
                `whitespace-nowrap rounded-md px-3 py-1.5 text-sm ${isActive ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle'}`
              }
            >
              {t(`freelancerNav.${key}`)}
            </NavLink>
          ))}
        </nav>
      )}
      <main className="mx-auto max-w-6xl p-4 md:p-6">
        <ToastProvider>
          <Outlet />
        </ToastProvider>
      </main>
    </div>
  );
}
