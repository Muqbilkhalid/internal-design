import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../shared/ui';
import { describeProblem } from '../../shared/lib/apiProblem';
import { fieldMessage } from '../../shared/lib/errors';
import { Modal } from '../admin/ui';
import { newIdempotencyKey } from '../projects/api/projectsApi';
import type { ServiceSummary } from '../projects/api/projectsApi';
import { runServiceAction } from '../projects/api/workflowApi';
import { reasonProblem } from '../projects/detail/rules';
import { TextArea } from '../projects/detail/TextArea';

interface Props {
  service: ServiceSummary;
  serviceName: string;
  onClose: () => void;
  onDone: (updated: ServiceSummary) => void;
  /** 409 / 403 other than the hand-over case: the page shows the message and reloads. */
  onConflict: (message: string) => void;
}

/** DLG: confirm accepting an offer. One Idempotency-Key per attempt (renewed after any API answer). */
export function AcceptDialog({ service, serviceName, onClose, onDone, onConflict }: Props) {
  const { t } = useTranslation();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const key = useRef(newIdempotencyKey());
  const handover = service.isHandoverOffer;

  async function accept() {
    setError(null);
    setBusy(true);
    try {
      onDone(await runServiceAction(service.id, 'accept', { version: service.version }, key.current));
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      // 409 (`offer_not_pending`, `status_changed`) or 404: the offer changed or went to someone else; the page shows the API text and reloads.
      if (p.kind === 'conflict' || p.kind === 'forbidden' || p.kind === 'notFound') {
        onConflict(p.message);
        return;
      } else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={t(handover ? 'freelancer.accept.titleHandover' : 'freelancer.accept.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="font-medium">{serviceName}</p>
        <p className="text-sm text-fg-secondary">{t(handover ? 'freelancer.accept.leadHandover' : 'freelancer.accept.lead')}</p>
        {error && <Alert variant={handover ? 'warning' : 'error'}>{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('freelancer.close')}
          </Button>
          <Button loading={busy} onClick={() => void accept()}>
            {t('freelancer.accept.confirm')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

/** DLG-07: decline with a mandatory reason of 10-1000 characters (SRS T-05), checked here and again by the API. */
export function DeclineDialog({ service, serviceName, onClose, onDone, onConflict }: Props) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [fieldError, setFieldError] = useState<string | undefined>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  async function decline() {
    const problem = reasonProblem(reason);
    setFieldError(problem ? fieldMessage(problem, t) : undefined);
    if (problem) return;
    setError(null);
    setBusy(true);
    try {
      onDone(await runServiceAction(service.id, 'decline', { version: service.version, reason: reason.trim() }, key.current));
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      if (p.kind === 'conflict' || p.kind === 'forbidden' || p.kind === 'notFound') {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && p.fields.reason) setFieldError(p.fields.reason);
      else setError(p.message);
      setBusy(false);
    }
  }

  return (
    <Modal title={t('freelancer.decline.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="font-medium">{serviceName}</p>
        <Field label={t('freelancer.decline.reason')} helper={t('freelancer.decline.reasonHelp')} error={fieldError}>
          <TextArea value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('freelancer.close')}
          </Button>
          <Button variant="danger" loading={busy} onClick={() => void decline()}>
            {t('freelancer.decline.confirm')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
