import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Card, Field } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import i18n, { formatNumber, toLanguage } from '../../../shared/lib/i18n';
import { LoadState, PageHeader, useLoad } from '../../admin/ui';
import { listDeliveries } from '../../freelancer/deliveryApi';
import type { DeliveryRound } from '../../freelancer/deliveryApi';
import { getProject, newIdempotencyKey } from '../api/projectsApi';
import type { ServiceSummary } from '../api/projectsApi';
import { TextArea } from './TextArea';
import { approveHandoversBatch, declineHandover } from './clientDeliveryApi';
import { decisionsReady, pendingHandovers, splitBatch } from './clientDeliveryRules';
import type { Choice, Decision } from './clientDeliveryRules';
import { REASON_MAX, visibleFreelancerName } from './rules';

type Outcome = { ok: true; declined: boolean } | { ok: false; message: string };

const load = (projectId: string) => () => getProject(projectId);

/** Error text for a code from the batch answer (the same `errors.*` texts as everywhere else). */
function codeText(code: string | null, t: (k: string) => string): string {
  return code && i18n.exists(`errors.${code}`) ? t(`errors.${code}`) : t('errors.generic');
}

/** The final delivery of the design this implementation follows (files only): shown as a count and names. */
function useDesignDelivery(design?: ServiceSummary) {
  const [rounds, setRounds] = useState<DeliveryRound[]>([]);
  const id = design?.id;
  useEffect(() => {
    let live = true;
    if (id) listDeliveries(id).then((r) => live && setRounds(r)).catch(() => undefined);
    return () => {
      live = false;
    };
  }, [id]);
  const final = rounds.filter((r) => r.status === 'ACCEPTED').sort((a, b) => Number(b.roundNo) - Number(a.roundNo))[0];
  return final?.deliverables ?? [];
}

function HandoverCard({ s, design, projectId, decision, outcome, onChange }: {
  s: ServiceSummary;
  design?: ServiceSummary;
  projectId: string;
  decision: Decision;
  outcome?: Outcome;
  onChange: (d: Decision) => void;
}) {
  const { t, i18n: i } = useTranslation();
  const lng = toLanguage(i.language);
  const name = (x: ServiceSummary) => (lng === 'ar' ? x.catalogService.nameAr : x.catalogService.nameEn);
  const items = useDesignDelivery(design);
  const who = visibleFreelancerName(s);
  const reasonLen = decision.reason.trim().length;
  const reasonBad = decision.choice === 'decline' && decision.reason.length > 0 && (reasonLen < 10 || reasonLen > REASON_MAX);
  const choose = (choice: Choice) => onChange({ ...decision, choice });
  return (
    <Card className="flex flex-col gap-3 p-4" data-testid={`handover-${s.id}`}>
      <div>
        <h2 className="font-semibold">{name(s)} <span dir="ltr" className="text-sm font-normal text-fg-secondary">{s.catalogService.code} · {s.reference}</span></h2>
        <p className="text-sm">{who ? t('clientDelivery.handover.freelancer', { name: who }) : t('detail.noFreelancer')}</p>
        {design && (
          <p className="text-sm text-fg-secondary">
            {t('clientDelivery.handover.designedFor')}{' '}
            <Link className="underline" to={`/client/projects/${projectId}/services/${design.id}`}>{name(design)}</Link>
            {items.length > 0 && <> · {t('clientDelivery.handover.finalFiles', { n: formatNumber(items.length) })}</>}
          </p>
        )}
      </div>
      {outcome?.ok ? (
        <Alert variant="success">{t(outcome.declined ? 'clientDelivery.handover.resultDeclined' : 'clientDelivery.handover.resultApproved')}</Alert>
      ) : (
        <>
          {outcome && <Alert variant="error">{outcome.message}</Alert>}
          <div role="radiogroup" aria-label={t('clientDelivery.handover.decision', { name: name(s) })} className="flex flex-wrap gap-4">
            <label className="flex items-center gap-2">
              <input type="radio" name={`d-${s.id}`} checked={decision.choice === 'approve'} onChange={() => choose('approve')} />
              {t('clientDelivery.handover.approve')}
            </label>
            <label className="flex items-center gap-2">
              <input type="radio" name={`d-${s.id}`} checked={decision.choice === 'decline'} onChange={() => choose('decline')} />
              {t('clientDelivery.handover.decline')}
            </label>
          </div>
          {decision.choice === 'decline' && (
            <>
              <Field
                label={t('clientDelivery.handover.reason')}
                helper={t('clientDelivery.handover.reasonHelp')}
                error={reasonBad ? t('fieldErrors.length_10_1000') : undefined}
              >
                <TextArea value={decision.reason} onChange={(e) => onChange({ ...decision, reason: e.target.value })} />
              </Field>
              <p className="text-sm text-fg-secondary">{t('clientDelivery.handover.declineInfo')}</p>
            </>
          )}
        </>
      )}
    </Card>
  );
}

function Body({ projectId, all, reload }: { projectId: string; all: ServiceSummary[]; reload: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const pending = pendingHandovers(all);
  const [decisions, setDecisions] = useState<Record<string, Decision>>({});
  const [outcomes, setOutcomes] = useState<Record<string, Outcome>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const keys = useRef<Record<string, string>>({});
  const [initial] = useState(() => pending.map((s) => s.id));
  // Cards stay on the page after their result; the list is the one loaded at the start.
  const cards = initial.map((id) => all.find((s) => s.id === id)).filter((s): s is ServiceSummary => !!s);
  const open = cards.filter((s) => !outcomes[s.id]?.ok).map((s) => s.id);
  const dec = (id: string): Decision => decisions[id] ?? { choice: undefined, reason: '' };
  const ready = decisionsReady(decisions, open) && !busy;
  const failed = Object.values(outcomes).filter((o) => !o.ok).length;
  const allDone = cards.length > 0 && cards.every((s) => outcomes[s.id]?.ok);

  async function submit() {
    setBusy(true);
    setError(null);
    const next: Record<string, Outcome> = { ...outcomes };
    const toApprove = open.filter((id) => dec(id).choice === 'approve');
    const toDecline = open.filter((id) => dec(id).choice === 'decline');
    try {
      if (toApprove.length > 0) {
        const res = await approveHandoversBatch(toApprove);
        const { ok, failed: bad } = splitBatch(res.items);
        for (const i of ok) next[i.serviceId] = { ok: true, declined: false };
        for (const i of bad) next[i.serviceId] = { ok: false, message: codeText(i.errorCode, t) };
      }
    } catch (e) {
      const p = describeProblem(e, t);
      for (const id of toApprove) next[id] = { ok: false, message: p.message };
    }
    for (const id of toDecline) {
      keys.current[id] ??= newIdempotencyKey();
      const svc = all.find((s) => s.id === id);
      try {
        await declineHandover(id, dec(id).reason.trim(), svc?.version ?? '', keys.current[id]);
        next[id] = { ok: true, declined: true };
      } catch (e) {
        const p = describeProblem(e, t);
        if (p.kind !== 'network') delete keys.current[id];
        next[id] = { ok: false, message: p.message };
      }
    }
    setOutcomes(next);
    setBusy(false);
  }

  if (cards.length === 0) {
    return (
      <div className="flex flex-col gap-3">
        <PageHeader title={t('clientDelivery.handover.title')} />
        <p>{t('clientDelivery.handover.none')}</p>
        <div><Button variant="secondary" onClick={() => void navigate(`/client/projects/${projectId}`)}>{t('clientDelivery.handover.back')}</Button></div>
      </div>
    );
  }
  return (
    <div className="flex flex-col gap-4">
      <PageHeader title={t('clientDelivery.handover.title')} />
      <p className="text-sm text-fg-secondary">{t('clientDelivery.handover.lead')}</p>
      {failed > 0 && (
        <Alert variant="error">
          <span className="flex flex-wrap items-center justify-between gap-2">
            <span>{t('clientDelivery.handover.failed', { n: formatNumber(failed) })}</span>
            <Button variant="secondary" size="sm" onClick={() => {
              setOutcomes((m) => Object.fromEntries(Object.entries(m).filter(([, o]) => o.ok)));
              reload();
            }}>{t('clientDelivery.handover.refresh')}</Button>
          </span>
        </Alert>
      )}
      {error && <Alert variant="error">{error}</Alert>}
      {cards.map((s) => (
        <HandoverCard
          key={s.id}
          s={s}
          design={all.find((x) => x.id === s.linkedDesignServiceId)}
          projectId={projectId}
          decision={dec(s.id)}
          outcome={outcomes[s.id]}
          onChange={(d) => setDecisions((m) => ({ ...m, [s.id]: d }))}
        />
      ))}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Button variant="tertiary" onClick={() => void navigate(`/client/projects/${projectId}`)}>
          {allDone ? t('clientDelivery.handover.back') : t('clientDelivery.handover.later')}
        </Button>
        {!allDone && (
          <Button loading={busy} disabled={!ready} onClick={() => void submit()}>
            {t('clientDelivery.handover.submit', { n: formatNumber(open.length) })}
          </Button>
        )}
      </div>
    </div>
  );
}

/** CW-11: approve or decline the implementers that wait for the client (T-09/T-10). Each service is handled on its own. */
export default function HandoverPage() {
  const { projectId = '' } = useParams();
  const { data, error, loading, reload } = useLoad(load(projectId), projectId);
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && <Body key={`${projectId}`} projectId={projectId} all={data.services} reload={reload} />}
    </LoadState>
  );
}
