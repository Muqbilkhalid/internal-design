import { Navigate, useLocation } from 'react-router';
import type { RouteObject } from 'react-router';
import { AppLayout, AuthLayout } from './layouts';
import { GuestOnly, RoleGuard } from '../features/auth/RoleGuard';
import type { Role } from '../features/auth/roles';

const adminPages: RouteObject[] = [
  { index: true, lazy: async () => ({ Component: (await import('../features/dashboard/Dashboards')).AdminDashboard }) },
  { path: 'search', lazy: async () => ({ Component: (await import('../features/dashboard/AdminSearch')).default }) },
  { path: 'projects/:projectId/chat', lazy: async () => ({ Component: (await import('../features/chat/ChatPage')).AdminChatPage }) },
  { path: 'queue', lazy: async () => ({ Component: (await import('../features/admin/queue/QueuePage')).default }) },
  { path: 'services/:serviceId', lazy: async () => ({ Component: (await import('../features/admin/queue/AdminServicePage')).default }) },
  { path: 'freelancers', lazy: async () => ({ Component: (await import('../features/admin/FreelancersPage')).default }) },
  { path: 'freelancers/new', lazy: async () => ({ Component: (await import('../features/admin/FreelancerFormPage')).default }) },
  { path: 'freelancers/:id', lazy: async () => ({ Component: (await import('../features/admin/FreelancerFormPage')).default }) },
  { path: 'clients', lazy: async () => ({ Component: (await import('../features/admin/ClientsPages')).ClientsPage }) },
  { path: 'clients/:id', lazy: async () => ({ Component: (await import('../features/admin/ClientsPages')).ClientDetailPage }) },
  { path: 'admins', lazy: async () => ({ Component: (await import('../features/admin/AdminsPage')).default }) },
  { path: 'catalog', lazy: async () => ({ Component: (await import('../features/admin/CatalogPages')).CatalogPage }) },
  { path: 'lookups', lazy: async () => ({ Component: (await import('../features/admin/CatalogPages')).LookupsPage }) },
  { path: 'ratings', lazy: async () => ({ Component: (await import('../features/admin/RatingsPage')).default }) },
  { path: 'settings/sms', lazy: async () => ({ Component: (await import('../features/admin/SmsSettingsPage')).default }) },
  { path: 'audit-log', lazy: async () => ({ Component: (await import('../features/admin/AuditLogPage')).default }) },
];

const clientPages: RouteObject[] = [
  { index: true, lazy: async () => ({ Component: (await import('../features/dashboard/Dashboards')).ClientDashboard }) },
  { path: 'projects', lazy: async () => ({ Component: (await import('../features/projects/ProjectsListPage')).default }) },
  { path: 'projects/new', lazy: async () => ({ Component: (await import('../features/projects/wizard/WizardPage')).default }) },
  { path: 'projects/:projectId', lazy: async () => ({ Component: (await import('../features/projects/detail/ProjectDetailPage')).default }) },
  { path: 'projects/:projectId/chat', lazy: async () => ({ Component: (await import('../features/chat/ChatPage')).ClientChatPage }) },
  { path: 'projects/:projectId/handover', lazy: async () => ({ Component: (await import('../features/projects/detail/HandoverPage')).default }) },
  { path: 'projects/:projectId/services/:serviceId',lazy: async () => ({ Component: (await import('../features/projects/detail/ServiceDetailPage')).default }) },
  { path: 'projects/:projectId/wizard/:step', lazy: async () => ({ Component: (await import('../features/projects/wizard/WizardPage')).default }) },
];

const freelancerPages: RouteObject[] = [
  { index: true, lazy: async () => ({ Component: (await import('../features/dashboard/Dashboards')).FreelancerDashboard }) },
  { path: 'offers', lazy: async () => ({ Component: (await import('../features/freelancer/OffersPage')).default }) },
  { path: 'offers/:serviceId', lazy: async () => ({ Component: (await import('../features/freelancer/OfferDetailPage')).default }) },
  { path: 'work', lazy: async () => ({ Component: (await import('../features/freelancer/WorkPages')).WorkPage }) },
  { path: 'work/:serviceId', lazy: async () => ({ Component: (await import('../features/freelancer/WorkPages')).WorkServicePage }) },
  { path: 'projects', lazy: async () => ({ Component: (await import('../features/freelancer/ProjectPages')).MyProjectsPage }) },
  { path: 'projects/:projectId/chat', lazy: async () => ({ Component: (await import('../features/chat/ChatPage')).FreelancerChatPage }) },
  { path: 'projects/:projectId', lazy: async () => ({ Component: (await import('../features/freelancer/ProjectPages')).FreelancerProjectPage }) },
];

const roleGroup = (role: Role): RouteObject => ({
  path: role,
  element: <RoleGuard role={role} />,
  children: [{ element: <AppLayout />, children: [
      ...(role === 'admin' ? adminPages : role === 'client' ? clientPages : freelancerPages),
      { path: 'notifications', lazy: async () => ({ Component: (await import('../features/notifications/NotificationsPage')).default }) },
      { path: 'notifications/preferences', lazy: async () => ({ Component: (await import('../features/notifications/PreferencesPage')).default }) },
      { path: 'account', lazy: async () => ({ Component: (await import('../features/account/AccountPage')).default }) },
    ],
  }],
});

/** Keeps the query (`?token=`) when an old or emailed link is sent to its /auth/... route. */
function RedirectKeepingQuery({ to }: { to: string }) {
  const { search } = useLocation();
  return <Navigate to={`${to}${search}`} replace />;
}

export const routes: RouteObject[] = [
  { index: true, element: <Navigate to="/auth/sign-in" replace /> },
  {
    path: 'auth',
    element: <AuthLayout />,
    children: [
      { index: true, element: <Navigate to="sign-in" replace /> },
      {
        // Pages for visitors: a signed-in user is sent to their own home.
        element: <GuestOnly />,
        children: [
          { path: 'sign-in', lazy: async () => ({ Component: (await import('../features/auth/SignInPage')).default }) },
          { path: 'sign-up', lazy: async () => ({ Component: (await import('../features/auth/SignUpPage')).default }) },
          { path: 'otp', lazy: async () => ({ Component: (await import('../features/auth/OtpPage')).default }) },
          { path: 'otp/verify', lazy: async () => ({ Component: (await import('../features/auth/OtpVerifyPage')).default }) },
          { path: 'forgot-password', lazy: async () => ({ Component: (await import('../features/auth/ForgotPasswordPage')).default }) },
        ],
      },
      // Not guest-only: sign-up continues here with a session, the others finish a flow.
      { path: 'sign-up/email', lazy: async () => ({ Component: (await import('../features/auth/SignUpEmailPage')).default }) },
      { path: 'complete-profile', lazy: async () => ({ Component: (await import('../features/auth/CompleteProfilePage')).default }) },
      { path: 'verify-email', lazy: async () => ({ Component: (await import('../features/auth/VerifyEmailPage')).default }) },
      { path: 'mfa', lazy: async () => ({ Component: (await import('../features/auth/MfaPage')).default }) },
      { path: 'reset-password', lazy: async () => ({ Component: (await import('../features/auth/ResetPasswordPage')).default }) },
      { path: 'invitation', lazy: async () => ({ Component: (await import('../features/auth/InvitationPage')).default }) },
    ],
  },
  // The API's emails link to these paths without the /auth prefix.
  { path: 'verify-email', element: <RedirectKeepingQuery to="/auth/verify-email" /> },
  { path: 'reset-password', element: <RedirectKeepingQuery to="/auth/reset-password" /> },
  roleGroup('client'),
  roleGroup('freelancer'),
  roleGroup('admin'),
  { path: '*', element: <Navigate to="/" replace /> },
];
