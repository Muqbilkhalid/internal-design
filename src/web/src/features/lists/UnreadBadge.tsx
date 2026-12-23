import { useTranslation } from 'react-i18next';
import { formatNumber } from '../../shared/lib/i18n';

/** The unread-chat counter of a list row (G2 `unreadMessages`), with the last message preview when there is one. */
export function UnreadBadge({ count }: { count: number | string }) {
  const { t } = useTranslation();
  const n = Number(count);
  if (!(n > 0)) return null;
  return (
    <span
      data-testid="row-unread"
      aria-label={t('chat.unreadCount', { count: n })}
      className="inline-block min-w-5 rounded-full bg-danger px-1.5 text-center text-xs text-on-action"
    >
      {n > 99 ? `${formatNumber(99)}+` : formatNumber(n)}
    </span>
  );
}

export function LastMessage({ preview, count }: { preview?: string | null; count: number | string }) {
  if (!preview) return null;
  return (
    <div dir="auto" className={`max-w-xs truncate text-xs ${Number(count) > 0 ? 'font-medium text-fg' : 'text-fg-tertiary'}`}>
      {preview}
    </div>
  );
}
