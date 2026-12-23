import type { TFunction } from 'i18next';
import { ApiError } from '../../api/client';
import { errorMessage, fieldMessages } from './errors';

export type ProblemKind = 'validation' | 'forbidden' | 'notFound' | 'conflict' | 'unprocessable' | 'unavailable' | 'network' | 'other';

export interface DescribedProblem {
  kind: ProblemKind;
  /** Clear AR/EN text for the error code (toast or banner). */
  message: string;
  /** The server's code (`status_changed`, `file_infected`, ...), when there is one. */
  code?: string;
  /** Field messages by field name for 400 `validation_failed` (empty otherwise). Keys keep the server's casing. */
  fields: Record<string, string>;
}

/**
 * One way to read any API failure (T1 shared piece):
 * - 400 `validation_failed` -> `fields` (show inline, the form decides where);
 * - 403 / 409 / 422 / 503 -> `message` from `errors.<code>` (toast or banner);
 * - 409 `status_changed` is the "reload" conflict: callers refetch and show the banner.
 */
export function describeProblem(e: unknown, t: TFunction): DescribedProblem {
  const message = errorMessage(e, t);
  if (!(e instanceof ApiError)) return { kind: e instanceof TypeError ? 'network' : 'other', message, fields: {} };
  const base = { message, code: e.code, fields: {} as Record<string, string> };
  if (e.status === 400) {
    const keys = Object.keys(e.fieldErrors);
    const fields = fieldMessages(e, t, keys) ?? {};
    return { ...base, kind: 'validation', fields };
  }
  if (e.status === 403) return { ...base, kind: 'forbidden' };
  if (e.status === 404) return { ...base, kind: 'notFound' };
  if (e.status === 409) return { ...base, kind: 'conflict' };
  if (e.status === 422) return { ...base, kind: 'unprocessable' };
  if (e.status === 503) return { ...base, kind: 'unavailable' };
  return { ...base, kind: 'other' };
}

/** True for the stale-version conflict: reload the record, then let the user try again. */
export const isStatusChanged = (e: unknown): boolean => e instanceof ApiError && e.status === 409 && e.code === 'status_changed';
