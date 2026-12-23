import { api, unwrap } from '../../api/client';
import type { components } from '../../api/generated/schema';

export type ChatMessage = components['schemas']['ChatMessageDto'];
export type ChatAttachment = components['schemas']['ChatAttachmentDto'];
export type ChatPage = components['schemas']['ChatPageDto'];
export type ChatUnreadItem = components['schemas']['ChatUnreadItemDto'];

export const PAGE_SIZE = 30;

/** `GET /projects/{id}/messages` (newest first; `nextBefore` is the cursor for older ones, null at the end). */
export async function listMessages(projectId: string, before?: number): Promise<ChatPage> {
  return unwrap(
    await api.GET('/api/v1/projects/{id}/messages', {
      params: { path: { id: projectId }, query: { limit: PAGE_SIZE, ...(before !== undefined ? { before } : {}) } },
    }),
  );
}

/** `POST /projects/{id}/messages`: text (1-4000) and/or 1-10 attachment ids (files uploaded with purpose CHAT_ATTACHMENT). */
export async function sendMessage(projectId: string, body: string | null, fileIds: string[]): Promise<ChatMessage> {
  return unwrap(
    await api.POST('/api/v1/projects/{id}/messages', {
      params: { path: { id: projectId } },
      body: { body, fileIds: fileIds.length > 0 ? fileIds : null },
    }),
  );
}

/** `POST /projects/{id}/messages/read`: moves the read marker forward (no id = the latest message). */
export async function markRead(projectId: string, messageId: string | null): Promise<{ unread: number }> {
  const r = unwrap(await api.POST('/api/v1/projects/{id}/messages/read', { params: { path: { id: projectId } }, body: { messageId } }));
  return { unread: Number(r.unread) };
}

/** `POST /admin/messages/{id}/hide` (admin): the reason is 5-500 characters. */
export async function hideMessage(messageId: string, reason: string): Promise<ChatMessage> {
  return unwrap(await api.POST('/api/v1/admin/messages/{messageId}/hide', { params: { path: { messageId } }, body: { reason } }));
}

/** `GET /chats/unread`: only chats with unread messages. */
export async function getUnread(): Promise<{ totalUnread: number; items: ChatUnreadItem[] }> {
  const r = unwrap(await api.GET('/api/v1/chats/unread'));
  return { totalUnread: Number(r.totalUnread), items: r.items };
}
