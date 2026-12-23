import type { NotificationItem } from './notificationsApi';

/** Preferences the API accepts (others are workflow notices and cannot be turned off). */
export const EDITABLE_CATEGORIES = ['CHAT_MESSAGES', 'REMINDERS'] as const;

/**
 * Web route for a notification. The API route hint has no role prefix (except `/admin/...`),
 * so the app builds it from the ids and the role; chat messages (N-19) open the project chat.
 */
export function notificationRoute(n: NotificationItem, role: 'client' | 'freelancer' | 'admin'): string {
  const { projectId, serviceId, route } = n.link;
  if (n.eventCode === 'N-19' && projectId) return `/${role}/projects/${projectId}/chat`;
  if (serviceId) {
    if (role === 'admin') return `/admin/services/${serviceId}`;
    if (role === 'client') return projectId ? `/client/projects/${projectId}/services/${serviceId}` : '/client/projects';
    return route.startsWith('/offers') ? `/freelancer/offers/${serviceId}` : `/freelancer/work/${serviceId}`;
  }
  if (projectId) return role === 'admin' ? '/admin/queue' : `/${role}/projects/${projectId}`;
  if (route.startsWith(`/${role}`)) return route;
  return role === 'admin' ? '/admin/queue' : `/${role}${route.startsWith('/') ? route : `/${route}`}`;
}
