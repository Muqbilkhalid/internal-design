import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { formatNumber } from '../../shared/lib/i18n';
import { useUnreadCount } from './useNotifications';

export function NotificationBell({ role }: { role: string }) {
  const { t } = useTranslation();
  const { unread } = useUnreadCount();
  return (
    <Link
      to={`/${role}/notifications`}
      aria-label={unread > 0 ? t('notifications.bellUnread', { count: unread }) : t('notifications.bell')}
      className="relative inline-flex h-9 w-9 items-center justify-center rounded-md text-fg-secondary hover:bg-subtle"
    >
      <svg aria-hidden="true" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
        <path d="M18 8a6 6 0 1 0-12 0c0 7-3 9-3 9h18s-3-2-3-9M13.7 21a2 2 0 0 1-3.4 0" />
      </svg>
      {unread > 0 && (
        <span data-testid="bell-badge" className="absolute -top-0.5 end-0 min-w-[1.1rem] rounded-full bg-primary px-1 text-center text-[11px] leading-[1.1rem] text-white">
          {unread > 99 ? '99+' : formatNumber(unread)}
        </span>
      )}
    </Link>
  );
}
