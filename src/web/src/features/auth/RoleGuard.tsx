import { Navigate, Outlet, useLocation } from 'react-router';
import { Spinner } from '../../shared/ui';
import { useAuth } from './AuthContext';
import { roleHome, targetFor } from './roles';
import type { Role } from './roles';

/** UX guard only: the API enforces authorization. Signed out -> sign-in; wrong role -> own home. */
export function RoleGuard({ role }: { role: Role }) {
  const { user, status } = useAuth();
  const location = useLocation();
  if (status === 'loading') return <PageSpinner />;
  if (!user) return <Navigate to="/auth/sign-in" replace state={{ from: location.pathname + location.search }} />;
  if (user.role !== role) return <Navigate to={roleHome[user.role]} replace />;
  return <Outlet />;
}

/** Pages for visitors (sign-in, sign-up, ...): a signed-in user is sent to their own home. */
export function GuestOnly() {
  const { user, status } = useAuth();
  const location = useLocation();
  if (status === 'loading') return <PageSpinner />;
  const from = (location.state as { from?: string } | null)?.from;
  if (user) return <Navigate to={targetFor(user.role, from)} replace />;
  return <Outlet />;
}

export function PageSpinner() {
  return (
    <div className="flex justify-center p-8">
      <Spinner size={32} />
    </div>
  );
}
