import { useCallback, useEffect, useState } from 'react';
import { getRealtime } from '../chat/realtime';
import { getUnreadCount } from './notificationsApi';

const POLL_MS = 60_000;

/** Unread count for the bell: first load, hub event `unreadNotifications`, refetch after a reconnect, slow poll as a fallback. */
export function useUnreadCount(): { unread: number; refresh: () => void } {
  const [unread, setUnread] = useState(0);
  const refresh = useCallback(() => {
    getUnreadCount().then(setUnread, () => undefined);
  }, []);
  useEffect(() => {
    refresh();
    const off = getRealtime().subscribe({ unreadNotifications: (e) => setUnread(Number(e.unread)), reconnected: refresh, connected: refresh });
    const timer = window.setInterval(refresh, POLL_MS);
    return () => {
      off();
      window.clearInterval(timer);
    };
  }, [refresh]);
  return { unread, refresh };
}
