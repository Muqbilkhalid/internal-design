/** Admin sections: route (under /admin) and the `admin.nav.*` label key. */
export const adminNav = [
  { to: '/admin/queue', key: 'queue' },
  { to: '/admin/freelancers', key: 'freelancers' },
  { to: '/admin/clients', key: 'clients' },
  { to: '/admin/admins', key: 'admins' },
  { to: '/admin/catalog', key: 'catalog' },
  { to: '/admin/lookups', key: 'lookups' },
  { to: '/admin/ratings', key: 'ratings' },
  { to: '/admin/settings/sms', key: 'smsSettings' },
  { to: '/admin/audit-log', key: 'audit' },
] as const;
