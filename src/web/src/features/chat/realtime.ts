import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { HubConnection } from '@microsoft/signalr';
import { refreshSession } from '../../api/client';
import { tokenStore } from '../../api/tokens';
import type { ChatMessage } from './chatApi';

/** Events pushed by `/hubs/realtime` (docs/build/p7-m1-verification.md §1.2). */
export interface RealtimeEvents {
  messageCreated?: (m: ChatMessage) => void;
  messageHidden?: (m: ChatMessage) => void;
  unreadChanged?: (e: { projectId: string; unread: number }) => void;
  /** The unread notification counter changed. */
  unreadNotifications?: (e: { unread: number }) => void;
  /** The connection came back after a drop: refetch what may have been missed. */
  reconnected?: () => void;
  /** The connection started (first time or after a failed start): refetch what happened before it was open (B4-BUG-05). */
  connected?: () => void;
}

export interface Realtime {
  /** Starts the shared connection if needed and listens; the returned function stops listening (and the connection when nobody listens). */
  subscribe(handlers: RealtimeEvents): () => void;
  /** Joins the project's chat group (kept across reconnects). Rejects with Error('not_found' | 'chat_read_only' | 'failed'). */
  join(projectId: string): Promise<void>;
  leave(projectId: string): Promise<void>;
  /** Closes the connection now (sign-out). */
  stop(): Promise<void>;
}

const hubCode = (e: unknown): string => {
  const m = e instanceof Error ? e.message : String(e);
  return /not_found/.test(m) ? 'not_found' : /chat_read_only/.test(m) ? 'chat_read_only' : 'failed';
};

type Handler = (payload: never) => void;

/** One connection for the whole app, created on first use. Reconnects by itself; the token comes from the session. */
export function createRealtime(url?: string): Realtime {
  // Same origin as the API client (the Vite / nginx proxy forwards /hubs with the WebSocket upgrade).
  const hubUrl = () => url ?? `${((import.meta.env.VITE_API_BASE_URL as string | undefined) || window.location.origin).replace(/\/$/, '')}/hubs/realtime`;
  let conn: HubConnection | null = null;
  let starting: Promise<void> | null = null;
  const listeners = new Set<RealtimeEvents>();
  const joined = new Map<string, number>();

  const emit = (ev: 'messageCreated' | 'messageHidden' | 'unreadChanged' | 'unreadNotifications') => (payload: unknown) =>
    listeners.forEach((l) => (l[ev] as Handler | undefined)?.(payload as never));

  const ensure = (): Promise<void> => {
    if (!conn) {
      const c = new HubConnectionBuilder()
        // On a fresh page load the access token is restored from the refresh cookie a moment later: wait for it
        // instead of negotiating with an empty token (401), which left the first chat page without live updates (p7 M4 t5).
        .withUrl(hubUrl(), {
          accessTokenFactory: async () => tokenStore.access ?? ((await refreshSession()) ? (tokenStore.access ?? '') : ''),
        })
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .configureLogging(LogLevel.None)
        .build();
      c.on('messageCreated', emit('messageCreated'));
      c.on('messageHidden', emit('messageHidden'));
      c.on('unreadChanged', emit('unreadChanged'));
      c.on('unreadNotifications', emit('unreadNotifications'));
      c.onreconnected(() => {
        void Promise.all([...joined.keys()].map((id) => c.invoke('JoinProject', id).catch(() => undefined))).then(() =>
          listeners.forEach((l) => l.reconnected?.()),
        );
      });
      conn = c;
    }
    if (conn.state === HubConnectionState.Connected) return Promise.resolve();
    const c = conn;
    if (starting) return starting;
    // Clear `starting` only if it is still this start's: under dev StrictMode the first (stopped) connection's late
    // `finally` used to wipe the second connection's promise (B4-BUG-05).
    const p: Promise<void> = c
      .start()
      .then(() => {
        if (conn === c) listeners.forEach((l) => l.connected?.());
      })
      .finally(() => {
        if (starting === p) starting = null;
      });
    starting = p;
    return p;
  };

  const closeIfIdle = () => {
    if (listeners.size === 0 && conn) {
      const c = conn;
      conn = null;
      joined.clear();
      // Dev StrictMode subscribes, unsubscribes and subscribes again: a stale `starting` of the closed connection
      // would stop the new one from ever starting (B4-BUG-03).
      starting = null;
      void c.stop();
    }
  };

  return {
    subscribe(handlers) {
      listeners.add(handlers);
      try {
        // REST still works; a later join retries. A failed start (e.g. no token yet on a fresh load) is retried a few times.
        const attempt = (n: number): void => {
          if (!listeners.has(handlers)) return; // unsubscribed while waiting: don't open a connection nobody closes
          ensure().catch(() => {
            if (n < 5 && listeners.has(handlers)) window.setTimeout(() => attempt(n + 1), 1000 * (n + 1));
          });
        };
        attempt(0);
      } catch {
        /* the connection could not even be built: REST still works */
      }
      return () => {
        listeners.delete(handlers);
        closeIfIdle();
      };
    },
    async join(projectId) {
      joined.set(projectId, (joined.get(projectId) ?? 0) + 1);
      try {
        // A start that was already failing when we arrived (e.g. no token yet) gets one fresh try.
        await ensure().catch(() => ensure());
        await conn?.invoke('JoinProject', projectId);
      } catch (e) {
        joined.delete(projectId);
        throw new Error(hubCode(e), { cause: e });
      }
    },
    async leave(projectId) {
      const n = (joined.get(projectId) ?? 1) - 1;
      if (n > 0) {
        joined.set(projectId, n);
        return;
      }
      joined.delete(projectId);
      if (conn?.state === HubConnectionState.Connected) await conn.invoke('LeaveProject', projectId).catch(() => undefined);
    },
    async stop() {
      listeners.clear();
      joined.clear();
      const c = conn;
      conn = null;
      starting = null;
      await c?.stop();
    },
  };
}

/** The app-wide instance; tests replace it with `setRealtime`. */
let instance: Realtime = createRealtime();
export const getRealtime = (): Realtime => instance;
export function setRealtime(r: Realtime): void {
  instance = r;
}
