import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Button, Card } from '../../../shared/ui';
import { useToast } from '../../../shared/ui/Toast';
import { ProjectChatLink } from '../../chat/ChatLink';
import { LoadState, PageHeader, formatDate, useLoad } from '../ui';
import { getProject } from '../../projects/api/projectsApi';
import type { ServiceSummary } from '../../projects/api/projectsApi';
import { getCandidates, getService, getServiceHistory } from '../../projects/api/workflowApi';
import type { Candidate, ServiceAction, TimelineEvent } from '../../projects/api/workflowApi';
import { ServiceStatusBadge } from '../../projects/components/StatusBadge';
import { Timeline } from '../../projects/components/Timeline';
import { waitingImplementations } from '../../projects/detail/rules';
import { AdminActionDialog } from './AdminActionDialog';
import { CandidatesTable } from './CandidatesTable';
import { GrantRevisionsDialog } from './GrantRevisionsDialog';
import { canGrantRevisions } from '../ratingsApi';
import { ReminderBadge, useAge } from './QueuePage';
import { adminActionsOf, isReminderDue, waitingHours } from './queueRules';

async function loadAll(serviceId: string) {
  const service = await getService(serviceId);
  const [history, project] = await Promise.all([getServiceHistory(serviceId), getProject(service.projectId)]);
  const needsCandidates = service.allowedActions.includes('assign') || service.allowedActions.includes('reassign');
  const candidates: Candidate[] = needsCandidates ? await getCandidates(serviceId) : [];
  return { service, history, project, candidates };
}

interface BodyProps {
  s: ServiceSummary;
  history: TimelineEvent[];
  all: ServiceSummary[];
  candidates: Candidate[];
  reload: () => void;
}

function Body({ s, history, all, candidates, reload }: BodyProps) {
  const { t, i18n } = useTranslation();
  const toast = useToast();
  const age = useAge();
  const [now] = useState(() => Date.now());
  const [acting, setActing] = useState<ServiceAction | null>(null);
  const [granting, setGranting] = useState(false);
  const ar = !i18n.language.startsWith('en');
  const name = (x: ServiceSummary) => (ar ? x.catalogService.nameAr : x.catalogService.nameEn);
  const actions = adminActionsOf(s);
  const design = s.linkedDesignServiceId ? all.find((x) => x.id === s.linkedDesignServiceId) : undefined;
  const waiting = waitingImplementations(s, all);
  const freelancer = s.currentFreelancer?.displayName;

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-secondary">
        <Link to="/admin/queue" className="underline">{t('adminSvc.queue')}</Link> › {s.projectTitle} › {name(s)}
      </p>
      <PageHeader
        title={name(s)}
        actions={[
          <ProjectChatLink key="chat" role="admin" projectId={s.projectId} serviceId={s.id} />,
          ...actions.map((a) => (
            <Button key={a} variant={a === 'cancel' ? 'danger-outline' : a === 'assign' ? 'primary' : 'secondary'} onClick={() => setActing(a)}>
              {t(`adminSvc.action.${a}`)}
            </Button>
          )),
          ...(canGrantRevisions(s)
            ? [<Button key="grant" variant="secondary" onClick={() => setGranting(true)}>{t('adminDelivery.grant.button')}</Button>]
            : []),
        ]}
      />
      <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
        <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
        {isReminderDue(s, now) && <ReminderBadge />}
        <span dir="ltr">{s.reference}</span>
        <span>· {t(`detail.type.${s.catalogService.type}`)}</span>
        <span>· {t('adminSvc.waiting')} {age(waitingHours(s, now))}</span>
      </p>
      <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
        <div className="flex flex-col gap-4">
          {actions.includes('assign') || actions.includes('reassign') ? <CandidatesTable candidates={candidates} /> : null}
          <Card className="p-4">
            <h2 className="mb-2 font-semibold">{t('adminSvc.timeline')}</h2>
            <Timeline events={history} />
          </Card>
        </div>
        <aside className="flex flex-col gap-3">
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('adminSvc.project')}</h3>
            <p className="text-sm">{s.projectTitle}</p>
            <p className="text-sm text-fg-secondary" dir="ltr">{s.projectReference}</p>
            <p className="text-xs text-fg-secondary">{formatDate(s.submittedAt, i18n.language)}</p>
          </Card>
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('adminSvc.freelancer')}</h3>
            <p className="text-sm">
              {freelancer
                ? s.status === 'PENDING_ACCEPTANCE' ? t('adminSvc.offeredTo', { name: freelancer }) : freelancer
                : <span className="text-fg-secondary">{t('adminSvc.noFreelancer')}</span>}
            </p>
          </Card>
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('adminSvc.revisions')}</h3>
            <p className="text-sm">{t('adminSvc.revisionsUsed', { used: Number(s.revisionsUsed), allowed: Number(s.revisionsAllowed) })}</p>
          </Card>
          {s.note && (
            <Card className="p-4">
              <h3 className="mb-1 font-semibold">{t('adminSvc.note')}</h3>
              <p dir="auto" className="whitespace-pre-wrap text-sm">{s.note}</p>
            </Card>
          )}
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('adminSvc.linked')}</h3>
            {!design && waiting.length === 0 && <p className="text-sm text-fg-secondary">{t('adminSvc.noLinked')}</p>}
            {design && (
              <p className="flex items-center justify-between gap-2 text-sm">
                <Link className="underline" to={`/admin/services/${design.id}`}>{t('adminSvc.linkedDesign')}: {name(design)}</Link>
                <ServiceStatusBadge status={design.status} />
              </p>
            )}
            {waiting.map((w) => (
              <p key={w.id} className="flex items-center justify-between gap-2 text-sm">
                <Link className="underline" to={`/admin/services/${w.id}`}>{name(w)} · {t('adminSvc.waitsForDesign')}</Link>
                <ServiceStatusBadge status={w.status} />
              </p>
            ))}
          </Card>
        </aside>
      </div>
      {granting && (
        <GrantRevisionsDialog
          service={s}
          onClose={() => setGranting(false)}
          onDone={() => {
            setGranting(false);
            toast.show(t('adminDelivery.grant.done'), 'success');
            reload();
          }}
          onConflict={(message) => {
            setGranting(false);
            toast.show(`${message} ${t('adminSvc.reloaded')}`, 'error');
            reload();
          }}
        />
      )}
      {acting && (
        <AdminActionDialog
          action={acting}
          service={s}
          candidates={candidates}
          waiting={waiting}
          serviceName={name}
          onClose={() => setActing(null)}
          onDone={() => {
            setActing(null);
            toast.show(t('adminSvc.dialog.done'), 'success');
            reload();
          }}
          onConflict={(message) => {
            setActing(null);
            toast.show(`${message} ${t('adminSvc.reloaded')}`, 'error');
            reload();
          }}
        />
      )}
    </div>
  );
}

/** /admin/services/:serviceId: service data, candidates, timeline and the admin actions. */
export default function AdminServicePage() {
  const { serviceId = '' } = useParams();
  const { data, error, loading, reload } = useLoad(() => loadAll(serviceId), serviceId);
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && <Body s={data.service} history={data.history} all={data.project.services} candidates={data.candidates} reload={reload} />}
    </LoadState>
  );
}
