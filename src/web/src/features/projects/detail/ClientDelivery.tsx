import { useRef, useState } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Star } from 'lucide-react';
import { Alert, Button, Card, Field } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { fieldMessage } from '../../../shared/lib/errors';
import { formatNumber, toLanguage } from '../../../shared/lib/i18n';
import { Modal, formatDate } from '../../admin/ui';
import { ItemRow, QuestionsCard, RoundsCard } from '../../freelancer/DeliverySection';
import type { DeliveryRound, InfoRequest } from '../../freelancer/deliveryApi';
import { reasonProblem } from './rules';
import { newIdempotencyKey } from '../api/projectsApi';
import type { ServiceSummary } from '../api/projectsApi';
import { TextArea } from './TextArea';
import { acceptDelivery, rateService, replyToQuestion, requestRevision } from './clientDeliveryApi';
import {
  COMMENT_MAX, REPLY_MAX, canAccept, canRate, canReply, canRequestRevision, canReview, commentProblem, replyProblem,
  revisionLimitReached, revisionsLeft, roundToReview, starsProblem,
} from './clientDeliveryRules';

interface Common {
  service: ServiceSummary;
  /** 409 / 403 / 404: show the API text and reload (the record changed under us). */
  onConflict: (message: string) => void;
  /** The action worked: the page shows a toast and reloads. */
  onDone: (message: string) => void;
}
const isStale = (kind: string) => kind === 'conflict' || kind === 'forbidden' || kind === 'notFound';

interface ActionDialogProps extends Common {
  title: string;
  lead?: string;
  warning?: string;
  /** With a text box: its label, help and validator (field code or null). */
  text?: { label: string; help?: string; field: string; problem: (v: string) => string | null };
  confirm: string;
  doneMessage: string;
  danger?: boolean;
  send: (text: string, key: string) => Promise<unknown>;
  onClose: () => void;
}

/** One dialog for reply, request changes and accept: optional text, one Idempotency-Key per attempt, one error path. */
export function ActionDialog({ title, lead, warning, text, confirm, doneMessage, danger, send, onClose, onConflict, onDone }: ActionDialogProps) {
  const { t } = useTranslation();
  const [value, setValue] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  async function submit() {
    if (text) {
      const bad = text.problem(value);
      setFieldError(bad ? fieldMessage(bad, t) : undefined);
      if (bad) return;
    }
    setError(null);
    setBusy(true);
    try {
      await send(value.trim(), key.current);
      onDone(doneMessage);
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      if (isStale(p.kind)) {
        onConflict(p.message);
        return;
      }
      if (text && p.kind === 'validation' && p.fields[text.field]) setFieldError(p.fields[text.field]);
      else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={title} onClose={onClose}>
      <div className="flex flex-col gap-3">
        {lead && <p className="text-sm">{lead}</p>}
        {text && (
          <Field label={text.label} helper={text.help} error={fieldError}>
            <TextArea value={value} onChange={(e) => setValue(e.target.value)} />
          </Field>
        )}
        {warning && <Alert variant="warning">{warning}</Alert>}
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>{t('freelancer.close')}</Button>
          <Button variant={danger ? 'danger' : 'primary'} loading={busy} onClick={() => void submit()}>{confirm}</Button>
        </div>
      </div>
    </Modal>
  );
}

const STAR_KEYS = ['one', 'two', 'three', 'four', 'five'];

/** CW-12: 1-5 stars + an optional comment. A second step warns that the rating is final before it is sent. */
export function RateDialog({ service, onClose, onConflict, onDone, freelancer }: Common & { freelancer: string | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [stars, setStars] = useState(0);
  const [comment, setComment] = useState('');
  const [starError, setStarError] = useState<string>();
  const [commentError, setCommentError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);

  function next() {
    const bad = starsProblem(stars);
    const badComment = commentProblem(comment);
    setStarError(bad ? fieldMessage(bad, t) : undefined);
    setCommentError(badComment ? fieldMessage(badComment, t) : undefined);
    if (!bad && !badComment) setConfirming(true);
  }

  async function send() {
    setError(null);
    setBusy(true);
    try {
      await rateService(service.id, stars, comment.trim() || null);
      onDone(t('clientDelivery.rate.done'));
    } catch (e) {
      const p = describeProblem(e, t);
      if (isStale(p.kind)) {
        onConflict(p.message);
        return;
      }
      setConfirming(false);
      if (p.kind === 'validation' && p.fields.stars) setStarError(p.fields.stars);
      else if (p.kind === 'validation' && p.fields.comment) setCommentError(p.fields.comment);
      else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={t('clientDelivery.rate.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="text-sm">{t('clientDelivery.rate.lead', { name: freelancer ?? t('clientDelivery.rate.theFreelancer') })}</p>
        <fieldset disabled={confirming || busy} className="flex flex-col gap-1">
          <legend className="mb-1 text-sm font-medium">{t('clientDelivery.rate.stars')}</legend>
          <div className="flex items-center gap-1" role="radiogroup" aria-label={t('clientDelivery.rate.stars')}>
            {[1, 2, 3, 4, 5].map((n) => (
              <button
                key={n}
                type="button"
                role="radio"
                aria-checked={stars === n}
                aria-label={t('clientDelivery.rate.starLabel', { n: formatNumber(n) })}
                onClick={() => setStars(n)}
                className="rounded p-1"
              >
                <Star size={28} aria-hidden="true" className={n <= stars ? 'fill-current text-primary' : 'text-fg-tertiary'} />
              </button>
            ))}
          </div>
          {stars > 0 && <p className="text-sm text-fg-secondary">{t(`clientDelivery.rate.label.${STAR_KEYS[stars - 1]}`)}</p>}
          {starError && <p role="alert" className="text-sm text-danger">{starError}</p>}
        </fieldset>
        <Field label={t('clientDelivery.rate.comment')} helper={t('clientDelivery.rate.commentHelp', { max: formatNumber(COMMENT_MAX) })} error={commentError}>
          <TextArea value={comment} onChange={(e) => setComment(e.target.value)} disabled={confirming || busy} />
        </Field>
        <p className="text-xs text-fg-secondary">{t('clientDelivery.rate.privacy')}</p>
        {confirming && <Alert variant="warning">{t('clientDelivery.rate.final')}</Alert>}
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={confirming ? () => setConfirming(false) : onClose} disabled={busy}>
            {confirming ? t('clientDelivery.rate.back') : t('freelancer.close')}
          </Button>
          {confirming ? (
            <Button loading={busy} onClick={() => void send()}>{t('clientDelivery.rate.confirm')}</Button>
          ) : (
            <Button disabled={stars === 0} onClick={next}>{t('clientDelivery.rate.submit')}</Button>
          )}
        </div>
      </div>
    </Modal>
  );
}

/** Rating block of a COMPLETED service: the form button with `rate`, "rated" when the flag is true, nothing otherwise. */
export function RatingCard({ service, onRate }: { service: ServiceSummary; onRate: () => void }) {
  const { t } = useTranslation();
  if (service.status !== 'COMPLETED') return null;
  if (service.rated) {
    return (
      <Card className="p-4">
        <h2 className="mb-1 font-semibold">{t('clientDelivery.rate.cardTitle')}</h2>
        <p className="flex items-center gap-1 text-sm"><Star size={16} aria-hidden="true" className="fill-current text-primary" /> {t('clientDelivery.rate.rated')}</p>
      </Card>
    );
  }
  if (!canRate(service)) return null;
  return (
    <Card className="flex flex-wrap items-center justify-between gap-2 p-4">
      <div>
        <h2 className="font-semibold">{t('clientDelivery.rate.cardTitle')}</h2>
        <p className="text-sm text-fg-secondary">{t('clientDelivery.rate.cardHelp')}</p>
      </div>
      <Button onClick={onRate}>{t('clientDelivery.rate.action')}</Button>
    </Card>
  );
}

/** The next step for the client, from `allowedActions` only. */
function NextStep({ service, onReply }: { service: ServiceSummary; onReply: () => void }) {
  const { t } = useTranslation();
  if (canReply(service)) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-2 border-primary p-4">
        <p className="font-medium">{t('clientDelivery.next.reply')}</p>
        <Button onClick={onReply}>{t('clientDelivery.reply.action')}</Button>
      </Card>
    );
  }
  if (canAccept(service) || canRequestRevision(service)) {
    return (
      <Card className="border-primary p-4">
        <p className="font-medium">{t('clientDelivery.next.review')}</p>
      </Card>
    );
  }
  return null;
}

/** The delivery under review: files with signed links, links, note, revisions left and the decision bar. */
function ReviewCard({ service, round, onAccept, onRevision }: { service: ServiceSummary; round: DeliveryRound; onAccept: () => void; onRevision: () => void }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const impl = service.catalogService.type === 'Implementation';
  const files = round.deliverables.filter((d) => d.fileId);
  const links = round.deliverables.filter((d) => !d.fileId);
  const left = revisionsLeft(service);
  return (
    <Card className="flex flex-col gap-3 border-primary p-4">
      <h2 className="font-semibold">{t(impl ? 'clientDelivery.review.titleImpl' : 'clientDelivery.review.title', { n: Number(round.roundNo) })}</h2>
      {round.deliveredAt && <p className="text-xs text-fg-tertiary">{formatDate(round.deliveredAt, lng, true)}</p>}
      {round.note && <p dir="auto" className="whitespace-pre-wrap rounded-md bg-subtle p-3 text-sm">{round.note}</p>}
      <div>
        <h3 className="text-sm font-medium">{t('clientDelivery.review.files', { n: files.length })}</h3>
        {files.length === 0 ? <p className="text-sm text-fg-secondary">{t('clientDelivery.review.noFiles')}</p> : <ul className="divide-y divide-line">{files.map((d) => <ItemRow key={d.id} item={d} />)}</ul>}
      </div>
      {links.length > 0 && (
        <div>
          <h3 className="text-sm font-medium">{t('clientDelivery.review.links', { n: links.length })}</h3>
          <ul className="divide-y divide-line">{links.map((d) => <ItemRow key={d.id} item={d} />)}</ul>
        </div>
      )}
      {revisionLimitReached(service) && <Alert variant="warning">{t('clientDelivery.review.limit', { total: Number(service.revisionsAllowed) })}</Alert>}
      <div className="flex flex-wrap items-center justify-between gap-2 border-t border-line pt-3">
        <p className="text-sm" data-testid="revisions-left">
          {t('clientDelivery.review.used', { used: Number(service.revisionsUsed), allowed: Number(service.revisionsAllowed) })}
          {' · '}
          {left === 0 ? t('clientDelivery.review.noneLeft') : t('clientDelivery.review.left', { n: formatNumber(left) })}
        </p>
        <div className="flex flex-wrap gap-2">
          {canRequestRevision(service) && <Button variant="secondary" onClick={onRevision}>{t(impl ? 'clientDelivery.revision.actionImpl' : 'clientDelivery.revision.action')}</Button>}
          {canAccept(service) && <Button onClick={onAccept}>{t(impl ? 'clientDelivery.accept.actionImpl' : 'clientDelivery.accept.action')}</Button>}
        </div>
      </div>
    </Card>
  );
}

/** Everything B3 adds to CW-09, in one block. Every action follows `allowedActions`. */
export function ClientDeliverySection(props: Common & { rounds: DeliveryRound[]; questions: InfoRequest[]; projectId: string; freelancer: string | null }) {
  const { t } = useTranslation();
  const { service, rounds, questions, onConflict, onDone, freelancer } = props;
  const [dialog, setDialog] = useState<'reply' | 'revision' | 'accept' | 'rate' | null>(null);
  const impl = service.catalogService.type === 'Implementation';
  const review = canReview(service) ? roundToReview(rounds) : undefined;
  const open = questions.find((q) => !q.answer);
  const common = { service, onConflict: (m: string) => { setDialog(null); onConflict(m); }, onDone: (m: string) => { setDialog(null); onDone(m); }, onClose: () => setDialog(null) };
  return (
    <div className="flex flex-col gap-4">
      <NextStep service={service} onReply={() => setDialog('reply')} />
      {canReply(service) && open && (
        <Card className="p-4">
          <h2 className="mb-1 font-semibold">{t('clientDelivery.reply.openQuestion')}</h2>
          <p dir="auto" className="whitespace-pre-wrap text-sm">{open.question}</p>
        </Card>
      )}
      {review && <ReviewCard service={service} round={review} onAccept={() => setDialog('accept')} onRevision={() => setDialog('revision')} />}
      <RatingCard service={service} onRate={() => setDialog('rate')} />
      {/* UAT-05: the round under review has its own card above; don't say "Nothing delivered yet" next to it. */}
      {(!review || rounds.some((r) => r.id !== review.id && r.status !== 'DRAFT')) && (
        <RoundsCard service={service} rounds={rounds.filter((r) => r.id !== review?.id)} />
      )}
      <QuestionsCard items={questions} />
      {dialog === 'reply' && (
        <ActionDialog
          {...common}
          title={t('clientDelivery.reply.title')}
          lead={open?.question}
          text={{ label: t('clientDelivery.reply.label'), help: t('clientDelivery.reply.help', { max: formatNumber(REPLY_MAX) }), field: 'text', problem: replyProblem }}
          confirm={t('clientDelivery.reply.send')}
          doneMessage={t('clientDelivery.reply.done')}
          send={(text, key) => replyToQuestion(service.id, text, service.version, key)}
        />
      )}
      {dialog === 'revision' && review && (
        <ActionDialog
          {...common}
          title={t(impl ? 'clientDelivery.revision.titleImpl' : 'clientDelivery.revision.title', { n: Number(service.revisionsUsed) + 1, total: Number(service.revisionsAllowed) })}
          text={{ label: t(impl ? 'clientDelivery.revision.labelImpl' : 'clientDelivery.revision.label'), help: t('clientDelivery.revision.help'), field: 'reason', problem: reasonProblem }}
          confirm={t('clientDelivery.revision.send')}
          doneMessage={t('clientDelivery.revision.done')}
          send={(text, key) => requestRevision(service.id, text, service.version, key)}
        />
      )}
      {dialog === 'accept' && (
        <ActionDialog
          {...common}
          title={t(impl ? 'clientDelivery.accept.titleImpl' : 'clientDelivery.accept.title')}
          lead={t(impl ? 'clientDelivery.accept.leadImpl' : 'clientDelivery.accept.lead')}
          confirm={t(impl ? 'clientDelivery.accept.confirmImpl' : 'clientDelivery.accept.confirm')}
          doneMessage={t('clientDelivery.accept.done')}
          send={(_text, key) => acceptDelivery(service.id, service.version, key)}
        />
      )}
      {dialog === 'rate' && <RateDialog {...common} freelancer={freelancer} />}
    </div>
  );
}

/** Banner on the project page: hand-overs waiting for approval. */
export function HandoverBanner({ count, projectId }: { count: number; projectId: string }) {
  const { t } = useTranslation();
  if (count === 0) return null;
  return (
    <Alert variant="info">
      <span className="flex flex-wrap items-center justify-between gap-2">
        <span>{t('clientDelivery.handover.banner', { n: formatNumber(count) })}</span>
        <Link className="font-medium underline" to={`/client/projects/${projectId}/handover`}>{t('clientDelivery.handover.review')}</Link>
      </span>
    </Alert>
  );
}
