import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';

export type NotificationItem = components['schemas']['NotificationDto'];
export type Preference = components['schemas']['PreferenceDto'];

export const PAGE_SIZE = 20;

export async function listNotifications(page: number, unreadOnly: boolean) {
  const r = unwrap(await api.GET('/api/v1/notifications', { params: { query: { page, pageSize: PAGE_SIZE, unreadOnly } } }));
  return { items: r.items, page: Number(r.page), total: Number(r.total) };
}
export async function getUnreadCount(): Promise<number> {
  return Number(unwrap(await api.GET('/api/v1/notifications/unread-count', {})).unread);
}
export async function markNotificationRead(id: string): Promise<number> {
  return Number(unwrap(await api.POST('/api/v1/notifications/{id}/read', { params: { path: { id } } })).unread);
}
export async function markAllNotificationsRead(): Promise<number> {
  return Number(unwrap(await api.POST('/api/v1/notifications/read-all', {})).unread);
}
export async function getPreferences(): Promise<Preference[]> {
  return unwrap(await api.GET('/api/v1/me/notification-preferences', {})).items;
}
export async function savePreferences(items: Preference[]): Promise<Preference[]> {
  return unwrap(await api.PUT('/api/v1/me/notification-preferences', { body: { items } })).items;
}
