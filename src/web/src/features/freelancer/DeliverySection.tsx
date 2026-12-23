import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ExternalLink, Lock, Trash2 } from 'lucide-react';
import { Alert, Button, Card, Field, Input } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { describeProblem } from '../../shared/lib/apiProblem';
import { fieldMessage } from '../../shared/lib/errors';
import { toLanguage } from '../../shared/lib/i18n';
import { Modal, formatDate } from '../admin/ui';
import { newIdempotencyKey } from '../projects/api/projectsApi';
import type { ServiceSummary } from '../projects/api/projectsApi';
import { FileUploader } from '../projects/components/FileUploader';
import { TextArea } from '../projects/detail/TextArea';
import { getFileLink } from './api';
import { addDeliverable, askClient, deliverRound, removeDeliverable } from './deliveryApi';
import type { Deliverable, DeliveryRound, InfoRequest } from './deliveryApi';
import {
  NOTE_MAX, QUESTION_MAX, canAsk, canDeliver, canSubmitDraft, draftOf, frozenRounds, isImplementation,
  linkProblem, noteProblem, questionProblem, titleProblem,
} from './deliveryRules';

interface Common {
  service: ServiceSummary;
  /** 409 / 403 / 404: show the API text and reload the page (the record changed under us). */
  onConflict: (message: string) => void;
  /** Reload the page data after a change. */
  onChanged: () => void;
}

const isStale = (kind: string) => kind === 'conflict' || kind === 'forbidden' || kind === 'notFound';

/** One label set for design deliveries and one for the site hand-over of an implementation (SRS 3.8). */
const useWording = (s: ServiceSummary) => {
  const { t } = useTranslation();
  const k = isImplementation(s) ? 'delivery.impl' : 'delivery.design';
  return (key: string, opts: Record<string, unknown> = {}) => t(`${k}.${key}`, opts);
};

export function ItemRow({ item, onRemove, busy }: { item: Deliverable; onRemove?: () => void; busy?: boolean }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [opening, setOpening] = useState(false);
  async function download() {
    if (!item.fileId) return;
    setOpening(true);
    try {
      window.open((await getFileLink(item.fileId)).url, '_blank', 'noopener');
    } catch (e) {
      toast.show(describeProblem(e, t).message, 'error');
    } finally {
      setOpening(false);
    }
  }
  const label = item.title || item.fileName || item.url || '';
  return (
    <li className="flex flex-wrap items-center justify-between gap-2 py-2">
      <span className="min-w-0 flex-1">
        <span dir="auto" className="break-words">{label}</span>
        <span className="ms-2 text-xs text-fg-tertiary">{t(item.fileId ? 'delivery.kindFile' : 'delivery.kindLink')}</span>
      </span>
      <span className="flex items-center gap-2">
        {item.fileId ? (
          <Button variant="tertiary" size="sm" loading={opening} onClick={() => void download()}>
            {t('freelancer.brief.download')}
          </Button>
        ) : item.url && /^https:\/\//i.test(item.url) ? (
          <a className="inline-flex items-center gap-1 text-sm text-primary underline" href={item.url} target="_blank" rel="noopener noreferrer">
            {t('freelancer.brief.openLink')} <ExternalLink size={14} aria-hidden="true" />
          </a>
        ) : null}
        {onRemove && (
          <Button variant="tertiary" size="sm" disabled={busy} icon={<Trash2 size={16} aria-hidden="true" />} onClick={onRemove}>
            {t('delivery.remove')}
          </Button>
        )}
      </span>
    </li>
  );
}

/** The client's answers (and the freelancer's questions) of this service. */
export function QuestionsCard({ items }: { items: InfoRequest[] }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  if (items.length === 0) return null;
  return (
    <Card className="p-4">
      <h2 className="mb-2 font-semibold">{t('delivery.questions.title')}</h2>
      <ul className="flex flex-col gap-3">
        {items.map((q) => (
          <li key={q.id} className="rounded-md border border-line p-3 text-sm">
            <p className="text-xs text-fg-tertiary">{t('delivery.questions.asked', { date: formatDate(q.askedAt, lng, true) })}</p>
            <p dir="auto" className="whitespace-pre-wrap">{q.question}</p>
            {q.answer ? (
              <div className="mt-2 border-s-2 border-primary ps-3">
                <p className="text-xs text-fg-tertiary">
                  {t('delivery.questions.answered', { date: q.answeredAt ? formatDate(q.answeredAt, lng, true) : '' })}
                </p>
                <p dir="auto" className="whitespace-pre-wrap">{q.answer}</p>
              </div>
            ) : (
              <p className="mt-2 text-fg-secondary">{t('delivery.questions.noAnswer')}</p>
            )}
          </li>
        ))}
      </ul>
    </Card>
  );
}

/** DLG-08: ask the client (IN_PROGRESS or REVISION). The status becomes AWAITING_CLIENT until they reply. */
export function AskDialog({ service, onClose, onDone, onConflict }: Pick<Common, 'service' | 'onConflict'> & { onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const [text, setText] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  async function send() {
    const bad = questionProblem(text);
    setFieldError(bad ? fieldMessage(bad, t) : undefined);
    if (bad) return;
    setError(null);
    setBusy(true);
    try {
      await askClient(service.id, text.trim(), service.version, key.current);
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      if (isStale(p.kind)) {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && p.fields.question) setFieldError(p.fields.question);
      else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={t('delivery.ask.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <Field label={t('delivery.ask.question')} helper={t('delivery.ask.help', { max: QUESTION_MAX })} error={fieldError}>
          <TextArea value={text} onChange={(e) => setText(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>{t('freelancer.close')}</Button>
          <Button loading={busy} onClick={() => void send()}>{t('delivery.ask.send')}</Button>
        </div>
      </div>
    </Modal>
  );
}

/** DLG-09: deliver the round with an optional note. Files cannot be removed afterwards (FR-47). */
export function DeliverDialog({ service, draft, onClose, onDone, onConflict }: Pick<Common, 'service' | 'onConflict'> & { draft: DeliveryRound; onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const w = useWording(service);
  const [note, setNote] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());
  const files = draft.deliverables.filter((d) => d.fileId).length;
  const links = draft.deliverables.length - files;

  async function send() {
    const bad = noteProblem(note);
    setFieldError(bad ? fieldMessage(bad, t) : undefined);
    if (bad) return;
    setError(null);
    setBusy(true);
    try {
      await deliverRound(service.id, note.trim() || null, service.version, key.current);
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      if (isStale(p.kind)) {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && p.fields.note) setFieldError(p.fields.note);
      else if (p.kind === 'validation' && p.fields.deliverables) setError(t('delivery.addOne'));
      else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={w('deliverTitle', { n: draft.roundNo })} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="text-sm">{t('delivery.summary', { files, links })}</p>
        <Field label={t('delivery.note')} helper={t('delivery.noteHelp', { max: NOTE_MAX })} error={fieldError}>
          <TextArea value={note} onChange={(e) => setNote(e.target.value)} />
        </Field>
        <Alert variant="warning">{t('delivery.frozenWarning')}</Alert>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>{t('freelancer.close')}</Button>
          <Button loading={busy} onClick={() => void send()}>{w('deliverConfirm')}</Button>
        </div>
      </div>
    </Modal>
  );
}

/** The draft round: upload files, add links, remove items, then deliver. Shown only when `deliver` is in allowedActions. */
export function DraftCard({ service, rounds, onConflict, onChanged, onDelivered }: Common & { rounds: DeliveryRound[]; onDelivered: () => void }) {
  const { t } = useTranslation();
  const w = useWording(service);
  const [uploading, setUploading] = useState(false);
  const [url, setUrl] = useState('');
  const [title, setTitle] = useState('');
  const [urlError, setUrlError] = useState<string>();
  const [titleError, setTitleError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [working, setWorking] = useState(false);
  const [deliver, setDeliver] = useState(false);
  const draft = draftOf(rounds);
  const nextNo = Number(frozenRounds(rounds)[0]?.roundNo ?? 0) + 1;

  /** Run one add/remove; on a stale-state answer the page reloads, on anything else the text stays in the card. */
  async function run(fn: () => Promise<unknown>): Promise<boolean> {
    setError(null);
    setWorking(true);
    try {
      await fn();
      onChanged();
      return true;
    } catch (e) {
      const p = describeProblem(e, t);
      if (isStale(p.kind)) onConflict(p.message);
      else if (p.kind === 'validation' && p.fields.url) setUrlError(p.fields.url);
      else if (p.kind === 'validation' && p.fields.title) setTitleError(p.fields.title);
      else setError(p.message);
      return false;
    } finally {
      setWorking(false);
    }
  }

  async function addLink() {
    const bad = linkProblem(url);
    const badTitle = titleProblem(title);
    setUrlError(bad ? fieldMessage(bad, t) : undefined);
    setTitleError(badTitle ? fieldMessage(badTitle, t) : undefined);
    if (bad || badTitle) return;
    if (await run(() => addDeliverable(service.id, { url: url.trim(), title: title.trim() || null }))) {
      setUrl('');
      setTitle('');
    }
  }

  return (
    <Card className="flex flex-col gap-3 p-4">
      <h2 className="font-semibold">{draft ? w('draftTitle', { n: draft.roundNo }) : w('draftTitle', { n: nextNo })}</h2>
      <p className="text-sm text-fg-secondary">{w('draftHelp')}</p>
      <FileUploader
        purpose="DELIVERABLE"
        label={w('upload')}
        onBusyChange={setUploading}
        onUploaded={async (file) => {
          await addDeliverable(service.id, { fileId: file.id });
          onChanged();
        }}
      />
      <div className="flex flex-col gap-2 rounded-lg border border-line p-3">
        <h3 className="text-sm font-medium">{t('delivery.addLink')}</h3>
        <div className="grid gap-2 sm:grid-cols-2">
          <Field label={t('delivery.linkUrl')} error={urlError}>
            <Input dir="ltr" inputMode="url" placeholder="https://" value={url} onChange={(e) => setUrl(e.target.value)} />
          </Field>
          <Field label={t('delivery.linkTitle')} error={titleError}>
            <Input value={title} onChange={(e) => setTitle(e.target.value)} />
          </Field>
        </div>
        <div>
          <Button variant="secondary" loading={working} onClick={() => void addLink()}>{t('delivery.addLinkAction')}</Button>
        </div>
      </div>
      {error && <Alert variant="error">{error}</Alert>}
      {draft && draft.deliverables.length > 0 ? (
        <ul className="divide-y divide-line">
          {draft.deliverables.map((d) => (
            <ItemRow key={d.id} item={d} busy={working} onRemove={() => void run(() => removeDeliverable(service.id, d.id))} />
          ))}
        </ul>
      ) : (
        <p className="text-sm text-fg-secondary">{t('delivery.emptyDraft')}</p>
      )}
      {uploading && <p className="text-xs text-fg-tertiary">{t('delivery.waitUploads')}</p>}
      <div className="flex flex-wrap justify-end gap-2">
        <Button disabled={!canSubmitDraft(draft, uploading) || working} onClick={() => setDeliver(true)}>
          {w('deliverAction')}
        </Button>
      </div>
      {deliver && draft && (
        <DeliverDialog
          service={service}
          draft={draft}
          onClose={() => setDeliver(false)}
          onConflict={(m) => {
            setDeliver(false);
            onConflict(m);
          }}
          onDone={() => {
            setDeliver(false);
            onDelivered();
          }}
        />
      )}
    </Card>
  );
}

const ROUND_STATUS_KEY: Record<string, string> = {
  DELIVERED: 'delivered',
  ACCEPTED: 'accepted',
  REVISION_REQUESTED: 'revisionRequested',
};

/** Delivered rounds, frozen (lock icon). Read-only for everyone, including a reassigned freelancer. */
export function RoundsCard({ service, rounds }: { service: ServiceSummary; rounds: DeliveryRound[] }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const w = useWording(service);
  const frozen = frozenRounds(rounds);
  return (
    <Card className="p-4">
      <h2 className="mb-2 font-semibold">{w('roundsTitle')}</h2>
      {frozen.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t('delivery.noRounds')}</p>
      ) : (
        <ul className="flex flex-col gap-3">
          {frozen.map((r) => (
            <li key={r.id} className="rounded-md border border-line p-3">
              <p className="flex flex-wrap items-center gap-2 font-medium">
                <Lock size={14} aria-hidden="true" />
                {w('roundName', { n: r.roundNo })}
                <span className="rounded-full bg-subtle px-2 py-0.5 text-xs">{t(`delivery.roundStatus.${ROUND_STATUS_KEY[r.status] ?? 'delivered'}`)}</span>
                {r.deliveredAt && <span className="text-xs font-normal text-fg-tertiary">{formatDate(r.deliveredAt, lng, true)}</span>}
              </p>
              {r.note && <p dir="auto" className="mt-1 whitespace-pre-wrap text-sm">{r.note}</p>}
              {r.revisionComment && (
                <Alert variant="warning">
                  {t('delivery.revisionComment', { n: r.revisionNo ?? '' })}: <span dir="auto">{r.revisionComment}</span>
                </Alert>
              )}
              <ul className="divide-y divide-line">
                {r.deliverables.map((d) => <ItemRow key={d.id} item={d} />)}
              </ul>
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

/** Everything the freelancer sees for B3 on FW-05, in one block. Actions follow `allowedActions` only. */
export function DeliverySection(props: Common & { rounds: DeliveryRound[]; questions: InfoRequest[]; onAsk: () => void; onDelivered: () => void }) {
  const { t } = useTranslation();
  const { service, rounds, questions } = props;
  const active = service.status === 'IN_PROGRESS' || service.status === 'REVISION';
  return (
    <div className="flex flex-col gap-4">
      {active && !canAsk(service) && !canDeliver(service) && <Alert variant="info">{t('delivery.readOnly')}</Alert>}
      {canDeliver(service) && <DraftCard {...props} />}
      {canAsk(service) && (
        <div>
          <Button variant="secondary" onClick={props.onAsk}>{t('delivery.ask.action')}</Button>
        </div>
      )}
      <QuestionsCard items={questions} />
      <RoundsCard service={service} rounds={rounds} />
    </div>
  );
}
