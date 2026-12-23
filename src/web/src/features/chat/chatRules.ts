import type { ChatMessage } from './chatApi';

export const BODY_MAX = 4000;
export const MAX_ATTACHMENTS = 10;
export const HIDE_REASON_MIN = 5;
export const HIDE_REASON_MAX = 500;

export const seqOf = (m: ChatMessage): number => Number(m.seq);

/** Merges messages by id (a newer copy replaces the old one, e.g. a hidden message) and sorts oldest first by `seq`. */
export function mergeMessages(current: ChatMessage[], incoming: ChatMessage[]): ChatMessage[] {
  const byId = new Map(current.map((m) => [m.id, m]));
  for (const m of incoming) byId.set(m.id, m);
  return [...byId.values()].sort((a, b) => seqOf(a) - seqOf(b));
}

/** Problem for the composer, or null when it can be sent (text and/or attachments). */
export function composeProblem(text: string, attachmentCount: number): 'empty' | 'tooLong' | 'tooMany' | null {
  const body = text.trim();
  if (attachmentCount > MAX_ATTACHMENTS) return 'tooMany';
  if (body.length > BODY_MAX) return 'tooLong';
  if (!body && attachmentCount === 0) return 'empty';
  return null;
}

/** Hide reason rule (server: 5-500 characters). */
export function hideReasonProblem(reason: string): 'required' | 'tooShort' | 'tooLong' | null {
  const v = reason.trim();
  if (!v) return 'required';
  if (v.length < HIDE_REASON_MIN) return 'tooShort';
  if (v.length > HIDE_REASON_MAX) return 'tooLong';
  return null;
}

export function formatSize(bytes: number | string): string {
  const n = Number(bytes);
  if (n < 1024) return `${n} B`;
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(0)} KB`;
  return `${(n / 1024 / 1024).toFixed(1)} MB`;
}
