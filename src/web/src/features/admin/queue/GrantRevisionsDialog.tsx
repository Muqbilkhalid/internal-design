import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { fieldMessage } from '../../../shared/lib/errors';
import { Modal } from '../ui';
import { newIdempotencyKey } from '../../projects/api/projectsApi';
import type { ServiceSummary } from '../../projects/api/projectsApi';
import { reasonProblem, REASON_MAX } from '../../projects/detail/rules';
import { TextArea } from '../../projects/detail/TextArea';
import { countProblem, grantRevisions } from '../ratingsApi';

interface Props {
  service: ServiceSummary;
  onClose: () => void;
  onDone: () => void;
  /** 409 / 403 / 404: the page shows the message and reloads. */
  onConflict: (message: string) => void;
}

/** DLG-14: grant 1-5 extra revision rounds with a mandatory reason (10-1000). One Idempotency-Key per attempt. */
export function GrantRevisionsDialog({ service, onClose, onDone, onConflict }: Props) {
  const { t } = useTranslation();
  const [count, setCount] = useState('1');
  const [reason, setReason] = useState('');
  const [errors, setErrors] = useState<{ count?: string; reason?: string }>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  async function submit() {
    const next: { count?: string; reason?: string } = {};
    const c = countProblem(Number(count));
    if (c) next.count = t('adminDelivery.grant.countRange');
    const r = reasonProblem(reason);
    if (r) next.reason = fieldMessage(r, t);
    setErrors(next);
    if (next.count || next.reason) return;
    setError(null);
    setBusy(true);
    try {
      await grantRevisions(service.id, Number(count), reason.trim(), service.version, key.current);
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind === 'conflict' || p.kind === 'forbidden' || p.kind === 'notFound') {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && (p.fields.count || p.fields.reason)) setErrors({ count: p.fields.count ? t('adminDelivery.grant.countRange') : undefined, reason: p.fields.reason });
      else setError(p.message);
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      setBusy(false);
    }
  }

  return (
    <Modal title={t('adminDelivery.grant.title')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="text-sm text-fg-secondary">{t('adminDelivery.grant.lead')}</p>
        <p className="text-sm font-medium">
          {t('adminDelivery.grant.current', { used: Number(service.revisionsUsed), allowed: Number(service.revisionsAllowed) })}
        </p>
        <Field label={t('adminDelivery.grant.count')} error={errors.count}>
          <Input ltr type="number" min={1} max={5} step={1} value={count} onChange={(e) => setCount(e.target.value)} />
        </Field>
        <Field label={t('adminDelivery.grant.reason')} helper={t('adminDelivery.grant.reasonHelp')} error={errors.reason}>
          <TextArea maxLength={REASON_MAX} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('adminSvc.dialog.close')}
          </Button>
          <Button loading={busy} onClick={() => void submit()}>
            {t('adminDelivery.grant.confirm')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
