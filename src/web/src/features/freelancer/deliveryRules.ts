import type { ServiceSummary } from '../projects/api/projectsApi';
import type { DeliveryRound } from './deliveryApi';

export const QUESTION_MAX = 1000;
export const NOTE_MAX = 2000;
export const TITLE_MAX = 200;
export const URL_MAX = 2048;

export const canAsk = (s: ServiceSummary) => s.allowedActions.includes('ask');
export const canDeliver = (s: ServiceSummary) => s.allowedActions.includes('deliver');

/** Implementation services hand the site over (labels change, SRS 3.8); design services deliver design files. */
export const isImplementation = (s: ServiceSummary) => s.catalogService.type === 'Implementation';

export const draftOf = (rounds: DeliveryRound[]): DeliveryRound | undefined => rounds.find((r) => r.status === 'DRAFT');
/** The rounds nobody can change any more (delivered, accepted, sent back), newest first. */
export const frozenRounds = (rounds: DeliveryRound[]): DeliveryRound[] =>
  rounds.filter((r) => r.status !== 'DRAFT').sort((a, b) => Number(b.roundNo) - Number(a.roundNo));

/** Same rule as the server: an absolute https link, at most 2048 characters. Returns a fieldErrors key or null. */
export function linkProblem(url: string): 'required' | 'https_only' | 'max_2048' | null {
  const v = url.trim();
  if (!v) return 'required';
  if (v.length > URL_MAX) return 'max_2048';
  try {
    return new URL(v).protocol === 'https:' ? null : 'https_only';
  } catch {
    return 'https_only';
  }
}

/** Question: required, at most 1000 characters after trimming. */
export function questionProblem(text: string): 'required' | 'max_1000' | null {
  const v = text.trim();
  if (!v) return 'required';
  return v.length > QUESTION_MAX ? 'max_1000' : null;
}

export const noteProblem = (text: string): 'max_2000' | null => (text.trim().length > NOTE_MAX ? 'max_2000' : null);
export const titleProblem = (text: string): 'max_200' | null => (text.trim().length > TITLE_MAX ? 'max_200' : null);

/** Deliver needs at least one item in the draft and no upload still running (BR-16). */
export const canSubmitDraft = (draft: DeliveryRound | undefined, uploading: boolean): boolean =>
  !!draft && draft.deliverables.length > 0 && !uploading;
