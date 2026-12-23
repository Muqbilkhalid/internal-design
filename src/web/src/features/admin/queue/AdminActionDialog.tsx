import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { fieldMessage } from '../../../shared/lib/errors';
import { Modal, Select } from '../ui';
import { newIdempotencyKey } from '../../projects/api/projectsApi';
import type { ServiceSummary } from '../../projects/api/projectsApi';
import { runServiceAction } from '../../projects/api/workflowApi';
import type { ActionBody, Candidate, ServiceAction } from '../../projects/api/workflowApi';
import { REASON_MAX } from '../../projects/detail/rules';
import { TextArea } from '../../projects/detail/TextArea';
import { ACTION_RULES, reasonCheck } from './queueRules';

interface Props {
  action: ServiceAction;
  service: ServiceSummary;
  candidates: Candidate[];
  /** Implementations waiting for this design (cancel asks what happens to them). */
  waiting: ServiceSummary[];
  serviceName: (s: ServiceSummary) => string;
  onClose: () => void;
  onDone: () => void;
  /** 409 / 403: the page shows the message and reloads. */
  onConflict: (message: string) => void;
}

/**
 * One dialog for the admin actions (assign, reassign, hold, resume, cancel, unlink-design). Fields by action:
 * freelancer (assign, reassign), reason (mandatory 10-1000 except for assign and resume), `linkedAction`
 * (cancel of a design with waiting implementations). One Idempotency-Key per attempt, renewed after any API answer.
 */
export function AdminActionDialog({ action, service, candidates, waiting, serviceName, onClose, onDone, onConflict }: Props) {
  const { t } = useTranslation();
  const rule = ACTION_RULES[action] ?? { needsFreelancer: false, reason: 'optional' as const };
  const [freelancerId, setFreelancerId] = useState('');
  const [reason, setReason] = useState('');
  const [linkedAction, setLinkedAction] = useState<'cancel' | 'unlink'>('cancel');
  const [errors, setErrors] = useState<{ freelancer?: string; reason?: string }>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());
  const askLinked = action === 'cancel' && waiting.length > 0;
  const options = candidates.filter((c) => !(action === 'reassign' && c.isCurrent));

  async function submit() {
    const next: { freelancer?: string; reason?: string } = {};
    if (rule.needsFreelancer && !freelancerId) next.freelancer = t('adminSvc.dialog.freelancerRequired');
    const problem = reasonCheck(reason, rule.reason);
    if (problem) next.reason = fieldMessage(problem, t);
    setErrors(next);
    if (next.freelancer || next.reason) return;
    setError(null);
    setBusy(true);
    const body: ActionBody = {
      version: service.version,
      ...(reason.trim() ? { reason: reason.trim() } : {}),
      ...(rule.needsFreelancer ? { freelancerId } : {}),
      ...(askLinked ? { linkedAction } : {}),
    };
    try {
      await runServiceAction(service.id, action, body, key.current);
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind === 'conflict' || p.kind === 'forbidden') {
        onConflict(p.message);
        return;
      }
      if (p.kind === 'validation' && (p.fields.reason || p.fields.freelancerId)) {
        setErrors({ reason: p.fields.reason, freelancer: p.fields.freelancerId });
      } else if (p.kind === 'unprocessable' && p.fields.freelancerId) {
        setErrors({ freelancer: p.fields.freelancerId });
        setError(p.message);
      } else setError(p.message);
      // Any answer from the API ends this attempt; a network failure keeps the key for the retry.
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      setBusy(false);
    }
  }

  const base = `adminSvc.dialog.${action}`;
  return (
    <Modal title={t(`${base}.title`)} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="font-medium">{serviceName(service)}</p>
        <p className="text-sm text-fg-secondary">{t(`${base}.lead`)}</p>
        {rule.needsFreelancer && (
          <Field label={t('adminSvc.dialog.freelancer')} error={errors.freelancer}>
            <Select value={freelancerId} onChange={(e) => setFreelancerId(e.target.value)}>
              <option value="">{t('adminSvc.dialog.chooseFreelancer')}</option>
              {options.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.displayName}
                </option>
              ))}
            </Select>
          </Field>
        )}
        {askLinked && (
          <Alert variant="warning">
            <p>{t('adminSvc.dialog.linkedWarning')}</p>
            <ul className="mt-1 list-disc ps-5">
              {waiting.map((w) => (
                <li key={w.id}>{serviceName(w)}</li>
              ))}
            </ul>
            <fieldset className="mt-2">
              <legend className="font-medium">{t('adminSvc.dialog.linkedAction')}</legend>
              {(['cancel', 'unlink'] as const).map((v) => (
                <label key={v} className="flex items-center gap-2">
                  <input type="radio" name="linkedAction" checked={linkedAction === v} onChange={() => setLinkedAction(v)} />
                  {t(v === 'cancel' ? 'adminSvc.dialog.linkedCancel' : 'adminSvc.dialog.linkedUnlink')}
                </label>
              ))}
            </fieldset>
          </Alert>
        )}
        <Field
          label={rule.reason === 'required' ? t('adminSvc.dialog.reason') : t('adminSvc.dialog.reasonOptional')}
          helper={rule.reason === 'required' ? t('adminSvc.dialog.reasonHelp') : t('adminSvc.dialog.reasonOptionalHelp')}
          error={errors.reason}
        >
          <TextArea maxLength={REASON_MAX} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('adminSvc.dialog.close')}
          </Button>
          <Button variant={action === 'cancel' ? 'danger' : 'primary'} loading={busy} onClick={() => void submit()}>
            {t(`${base}.confirm`)}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
