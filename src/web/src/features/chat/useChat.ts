import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError } from '../../api/client';
import { getUnread, hideMessage, listMessages, markRead, sendMessage } from './chatApi';
import type { ChatMessage } from './chatApi';
import { mergeMessages, seqOf } from './chatRules';
import { getRealtime } from './realtime';

export type ChatStatus = 'loading' | 'ready' | 'noAccess' | 'error';

export interface ChatState {
  status: ChatStatus;
  error: unknown;
  messages: ChatMessage[]; // oldest first
  canWrite: boolean;
  unread: number;
  hasOlder: boolean;
  loadingOlder: boolean;
  /** `true` while the live connection is not joined (messages still load and send through REST). */
  live: boolean;
  reload: () => void;
  loadOlder: () => Promise<void>;
  send: (text: string, fileIds: string[]) => Promise<void>;
  hide: (messageId: string, reason: string) => Promise<void>;
}

/**
 * The chat of one project: pages of messages (newest first from the API, kept oldest first here), live
 * `messageCreated` / `messageHidden` through the shared hub, mark-read while the page is open, and re-sync after a reconnect.
 * 404 = no access (not a participant, or a freelancer who declined); `canWrite=false` = a reassigned freelancer (read only).
 */
export function useChat(projectId: string, myId: string | undefined): ChatState {
  const [status, setStatus] = useState<ChatStatus>('loading');
  const [error, setError] = useState<unknown>(null);
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [canWrite, setCanWrite] = useState(true);
  const [unread, setUnread] = useState(0);
  const [cursor, setCursor] = useState<number | null>(null);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const [live, setLive] = useState(false);
  const [round, setRound] = useState(0);
  const writable = useRef(true);
  useEffect(() => {
    writable.current = canWrite;
  }, [canWrite]);

  const fail = useCallback((e: unknown) => {
    if (e instanceof ApiError && e.status === 404) setStatus('noAccess');
    else {
      setError(e);
      setStatus('error');
    }
  }, []);

  const read = useCallback(
    (latest: ChatMessage | undefined) => {
      if (!latest || !writable.current) return; // a read-only freelancer has no counters
      markRead(projectId, latest.id).then((r) => setUnread(r.unread), () => undefined);
    },
    [projectId],
  );

  // First page (and "reload").
  useEffect(() => {
    let cancelled = false;
    listMessages(projectId).then(
      (page) => {
        if (cancelled) return;
        const asc = mergeMessages([], page.items);
        setMessages(asc);
        setCursor(page.nextBefore === null ? null : Number(page.nextBefore));
        setCanWrite(page.canWrite);
        writable.current = page.canWrite;
        setUnread(Number(page.unread));
        setStatus('ready');
        if (Number(page.unread) > 0) read(asc[asc.length - 1]);
      },
      (e: unknown) => !cancelled && fail(e),
    );
    return () => {
      cancelled = true;
    };
  }, [projectId, round, fail, read]);

  // Live updates, only once the chat is open for this user.
  useEffect(() => {
    const rt = getRealtime();
    let alive = true;
    const off = rt.subscribe({
      messageCreated: (m) => {
        if (!alive) return;
        setMessages((cur) => mergeMessages(cur, [m]));
        if (m.senderId !== myId && !document.hidden) read(m);
      },
      messageHidden: (m) => alive && setMessages((cur) => mergeMessages(cur, [m])),
      reconnected: () => {
        // Anything sent while the connection was down: fetch the newest page and merge it.
        listMessages(projectId).then((p) => alive && setMessages((cur) => mergeMessages(cur, p.items)), () => undefined);
      },
    });
    rt.join(projectId).then(
      () => alive && setLive(true),
      (e: Error) => {
        if (!alive) return;
        setLive(false);
        if (e.message === 'not_found') setStatus('noAccess');
        // 'chat_read_only': read-only freelancers get no live pushes (the server stops them); REST still shows the page.
      },
    );
    return () => {
      alive = false;
      setLive(false);
      void rt.leave(projectId);
      off();
    };
  }, [projectId, myId, read]);

  const loadOlder = useCallback(async () => {
    if (cursor === null || loadingOlder) return;
    setLoadingOlder(true);
    try {
      const page = await listMessages(projectId, cursor);
      setMessages((cur) => mergeMessages(cur, page.items));
      setCursor(page.nextBefore === null ? null : Number(page.nextBefore));
    } finally {
      setLoadingOlder(false);
    }
  }, [projectId, cursor, loadingOlder]);

  const send = useCallback(
    async (text: string, fileIds: string[]) => {
      const trimmed = text.trim();
      const m = await sendMessage(projectId, trimmed || null, fileIds);
      setMessages((cur) => mergeMessages(cur, [m])); // the live copy (same id) is merged, not doubled
    },
    [projectId],
  );

  const hide = useCallback(async (messageId: string, reason: string) => {
    const m = await hideMessage(messageId, reason.trim());
    setMessages((cur) => mergeMessages(cur, [m]));
  }, []);

  return {
    status, error, messages, canWrite, unread, live,
    hasOlder: cursor !== null, loadingOlder,
    reload: () => {
      setStatus('loading');
      setRound((r) => r + 1);
    },
    loadOlder, send, hide,
  };
}

/** The newest message's `seq` (for tests and scroll logic). */
export const newestSeq = (messages: ChatMessage[]): number => (messages.length ? seqOf(messages[messages.length - 1]) : 0);

/**
 * Unread counters per project from `GET /chats/unread`, kept fresh by the hub's `unreadChanged` while mounted.
 * The notification bell (t2) can reuse `total`.
 */
export function useChatUnread(): { total: number; byProject: Record<string, number> } {
  const [byProject, setByProject] = useState<Record<string, number>>({});
  useEffect(() => {
    let alive = true;
    const load = () =>
      getUnread().then(
        (r) => alive && setByProject(Object.fromEntries(r.items.map((i) => [i.projectId, Number(i.unread)]))),
        () => undefined,
      );
    void load();
    const off = getRealtime().subscribe({
      unreadChanged: (e) => alive && setByProject((cur) => ({ ...cur, [e.projectId]: Number(e.unread) })),
      reconnected: () => void load(),
    });
    return () => {
      alive = false;
      off();
    };
  }, []);
  return { total: Object.values(byProject).reduce((a, b) => a + b, 0), byProject };
}
