import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { MessageSquare } from 'lucide-react';
import type { Role } from '../auth/roles';
import { useChatUnread } from './useChat';

/** A link to the project's chat with its unread badge (`count` from `useChatUnread`). */
export function ChatLink({ to, count }: { to: string; count: number }) {
  const { t } = useTranslation();
  return (
    <Link
      to={to}
      className="inline-flex h-10 items-center gap-2 rounded-md border border-line-strong bg-surface px-4 text-sm font-medium hover:bg-subtle"
    >
      <MessageSquare size={18} aria-hidden="true" /> {t('chat.open')}
      {count > 0 && (
        <span className="min-w-5 rounded-full bg-danger px-1.5 text-center text-xs text-on-action" aria-label={t('chat.unreadCount', { count })} data-testid="chat-unread">
          {count > 99 ? '99+' : count}
        </span>
      )}
    </Link>
  );
}

/** ChatLink that fetches its own counter. */
export function ProjectChatLink({ role, projectId, serviceId }: { role: Role; projectId: string; serviceId?: string }) {
  const { byProject } = useChatUnread();
  const to = `/${role}/projects/${projectId}/chat${serviceId ? `?service=${serviceId}` : ''}`;
  return <ChatLink to={to} count={byProject[projectId] ?? 0} />;
}

