import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import { getRealtime } from '../chat/realtime';
import { Alert, Button, Spinner } from '../../shared/ui';
import { INTL_LOCALE, toLanguage } from '../../shared/lib/i18n';
import { listNotifications, markAllNotificationsRead, markNotificationRead, PAGE_SIZE } from './notificationsApi';
import type { NotificationItem } from './notificationsApi';
import { notificationRoute } from './notificationLink';

export default function NotificationsPage() {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const navigate = useNavigate();
  const role = user?.role ?? 'client';
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [items, setItems] = useState<NotificationItem[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [state, setState] = useState<'loading' | 'ready' | 'error'>('loading');
  const [busy, setBusy] = useState(false);

  const load = useCallback(
    async (p: number, replace: boolean) => {
      try {
        const r = await listNotifications(p, unreadOnly);
        setItems((cur) => (replace ? r.items : [...cur, ...r.items.filter((n) => !cur.some((c) => c.id === n.id))]));
        setPage(r.page);
        setTotal(r.total);
        setState('ready');
      } catch {
        setState('error');
      }
    },
    [unreadOnly],
  );
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    let alive = true;
    listNotifications(1, unreadOnly).then(
      (r) => {
        if (!alive) return;
        setItems(r.items);
        setPage(r.page);
        setTotal(r.total);
        setState('ready');
      },
      () => alive && setState('error'),
    );
    return () => {
      alive = false;
    };
  }, [unreadOnly, reloads]);
  // A new notice arrives live (the hub sends the new unread count): reload the first page.
  useEffect(() => {
    const reload = () => setReloads((n) => n + 1);
    return getRealtime().subscribe({ unreadNotifications: reload, reconnected: reload });
  }, []);

  const fmt = (iso: string) =>
    new Intl.DateTimeFormat(INTL_LOCALE[toLanguage(i18n.language)], { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  const open = async (n: NotificationItem) => {
    if (!n.isRead) await markNotificationRead(n.id).catch(() => undefined);
    void navigate(notificationRoute(n, role));
  };
  const markOne = async (n: NotificationItem) => {
    await markNotificationRead(n.id).catch(() => undefined);
    setItems((cur) => (unreadOnly ? cur.filter((c) => c.id !== n.id) : cur.map((c) => (c.id === n.id ? { ...c, isRead: true, readAt: new Date().toISOString() } : c))));
  };
  const markAll = async () => {
    setBusy(true);
    try {
      await markAllNotificationsRead();
      await load(1, true);
    } catch {
      setState('error');
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="mx-auto max-w-3xl space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">{t('notifications.title')}</h1>
        <div className="flex items-center gap-2">
          <Button variant="tertiary" size="sm" asChild>
            <Link to={`/${role}/notifications/preferences`}>{t('notifications.preferences')}</Link>
          </Button>
          <Button variant="secondary" size="sm" disabled={busy || items.every((n) => n.isRead)} onClick={() => void markAll()}>
            {t('notifications.markAll')}
          </Button>
        </div>
      </div>
      <div role="group" aria-label={t('notifications.filter')} className="flex gap-2">
        {([false, true] as const).map((v) => (
          <Button key={String(v)} size="sm" variant={unreadOnly === v ? 'primary' : 'secondary'} aria-pressed={unreadOnly === v} onClick={() => setUnreadOnly(v)}>
            {t(v ? 'notifications.unreadOnly' : 'notifications.all')}
          </Button>
        ))}
      </div>
      {state === 'loading' && <Spinner />}
      {state === 'error' && (
        <Alert variant="error">
          {t('notifications.loadError')}{' '}
          <Button size="sm" variant="tertiary" onClick={() => void load(1, true)}>
            {t('chat.retry')}
          </Button>
        </Alert>
      )}
      {state === 'ready' && items.length === 0 && (
        <p className="rounded-md border border-line p-6 text-center text-fg-secondary">{t(unreadOnly ? 'notifications.emptyUnread' : 'notifications.empty')}</p>
      )}
      {items.length > 0 && (
        <ul className="divide-y divide-line rounded-md border border-line bg-surface">
          {items.map((n) => (
            <li key={n.id} data-unread={!n.isRead} className={`flex items-start gap-3 p-3 ${n.isRead ? '' : 'bg-selected'}`}>
              {!n.isRead && <span className="mt-2 h-2 w-2 shrink-0 rounded-full bg-primary">
                  <span className="sr-only">{t('notifications.unread')}</span>
                </span>}
              <button type="button" onClick={() => void open(n)} className="min-w-0 flex-1 text-start">
                <span className={`block ${n.isRead ? '' : 'font-semibold'}`}>{n.title}</span>
                <span className="block text-sm text-fg-secondary">{n.body}</span>
                <span className="block text-xs text-fg-secondary">{fmt(n.createdAt)}</span>
              </button>
              {!n.isRead && (
                <Button size="sm" variant="tertiary" onClick={() => void markOne(n)}>
                  {t('notifications.markRead')}
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
      {state === 'ready' && page * PAGE_SIZE < total && (
        <div className="text-center">
          <Button variant="secondary" onClick={() => void load(page + 1, false)}>
            {t('notifications.loadMore')}
          </Button>
        </div>
      )}
    </section>
  );
}
