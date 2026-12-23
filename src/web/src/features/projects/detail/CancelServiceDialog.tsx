import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { fieldMessage } from '../../../shared/lib/errors';
import { Modal } from '../../admin/ui';
import { newIdempotencyKey } from '../api/projectsApi';
import type { ServiceSummary } from '../api/projectsApi';
import { runServiceAction } from '../api/workflowApi';
import { REASON_MAX, reasonProblem } from './rules';
import { TextArea } from './TextArea';

interface Props {
  service: ServiceSummary;
  serviceName: (s: ServiceSummary) => string;
  /** Implementations that wait for this design (empty for other services). */
  waiting: ServiceSummary[];
  onClose: () => void;
  onDone: () => void;
  /** 409 / 403: the page shows the message and reloads. */
  onConflict: (message: string) => void;
}

/**
 * Cancel a service (T-19, client). The reason is mandatory (10-1000 characters). When a design has waiting
 * implementations the dialog says they are cancelled too and sends `linkedAction: 'cancel'`: a client can
 * never choose `unlink` (admin only, T-22).
 */
export function CancelServiceDialog({ service, serviceName, waiting, onClose, onDone, onConflict }: Props) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [fieldError, setFieldError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  async function submit() {
    const problem = reasonProblem(reason);
    if (problem) {
      setFieldError(fieldMessage(problem, t));
      return;
    }
    setFieldError(null);
    setError(null);
    setBusy(true);
    try {
      await runServiceAction(
        service.id,
        'cancel',
        { version: service.version, reason: reason.trim(), ...(waiting.length > 0 ? { linkedAction: 'cancel' } : {}) },
        key.current,
      );
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind === 'conflict' || p.kind === 'forbidden') {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && p.fields.reason) setFieldError(p.fields.reason);
      else setError(p.message);
      // Any answer from the API ends this attempt; a network failure keeps the key for the retry.
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      setBusy(false);
    }
  }

  return (
    <Modal title={t('detail.cancel.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="font-medium">{serviceName(service)}</p>
        <p className="text-sm text-fg-secondary">{t('detail.cancel.lead')}</p>
        {waiting.length > 0 && (
          <Alert variant="warning">
            <p>{t('detail.cancel.linkedWarning')}</p>
            <ul className="mt-1 list-disc ps-5">
              {waiting.map((w) => (
                <li key={w.id}>{serviceName(w)}</li>
              ))}
            </ul>
            <p className="mt-1">{t('detail.cancel.linkedContact')}</p>
          </Alert>
        )}
        <Field label={t('detail.cancel.reason')} helper={t('detail.cancel.reasonHelp')} error={fieldError ?? undefined}>
          <TextArea maxLength={REASON_MAX} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('detail.cancel.keep')}
          </Button>
          <Button variant="danger" loading={busy} onClick={() => void submit()}>
            {t('detail.cancel.confirm')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
