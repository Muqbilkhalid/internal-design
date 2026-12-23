import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Card } from '../../../shared/ui';
import { listDeliveries, listInfoRequests } from '../../freelancer/deliveryApi';
import type { DeliveryRound, InfoRequest } from '../../freelancer/deliveryApi';
import { ClientDeliverySection } from './ClientDelivery';
import { canApproveHandover } from './clientDeliveryRules';
import { useToast } from '../../../shared/ui/Toast';
import { toLanguage } from '../../../shared/lib/i18n';
import { LoadState, PageHeader, useLoad } from '../../admin/ui';
import { getProject } from '../api/projectsApi';
import type { ServiceSummary } from '../api/projectsApi';
import { getService, getServiceHistory } from '../api/workflowApi';
import type { TimelineEvent } from '../api/workflowApi';
import { ServiceStatusBadge } from '../components/StatusBadge';
import { Timeline } from '../components/Timeline';
import { CancelServiceDialog } from './CancelServiceDialog';
import { canCancel, visibleFreelancerName, waitingImplementations } from './rules';

const load = (projectId: string, serviceId: string) => () =>
  Promise.all([
    getService(serviceId),
    getServiceHistory(serviceId),
    getProject(projectId),
    listDeliveries(serviceId),
    listInfoRequests(serviceId),
  ]);

interface BodyProps {
  s: ServiceSummary;
  history: TimelineEvent[];
  all: ServiceSummary[];
  projectTitle: string;
  projectId: string;
  rounds: DeliveryRound[];
  questions: InfoRequest[];
  reload: () => void;
}

function Body({ s, history, all, projectTitle, projectId, rounds, questions, reload }: BodyProps) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const [cancelling, setCancelling] = useState(false);
  const name = (x: ServiceSummary) => (lng === 'ar' ? x.catalogService.nameAr : x.catalogService.nameEn);
  const freelancer = visibleFreelancerName(s);
  const design = s.linkedDesignServiceId ? all.find((x) => x.id === s.linkedDesignServiceId) : undefined;
  const waiting = waitingImplementations(s, all);
  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-secondary">
        <Link to="/client/projects" className="underline">{t('detail.projects')}</Link> ›{' '}
        <Link to={`/client/projects/${projectId}`} className="underline">{projectTitle}</Link> › {name(s)}
      </p>
      <PageHeader
        title={name(s)}
        actions={
          canCancel(s) && (
            <Button variant="danger-outline" onClick={() => setCancelling(true)}>
              {t('detail.cancel.action')}
            </Button>
          )
        }
      />
      <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
        <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
        <span dir="ltr">{s.reference}</span>
        <span>· {s.catalogService.type === 'Design' ? t('detail.designService') : t('detail.implementationService')}</span>
      </p>
      {s.status === 'PENDING_ACCEPTANCE' && <p className="text-sm">{t('detail.offeredHidden')}</p>}
      {s.status === 'PENDING_CLIENT_APPROVAL' && (
        <Alert variant="info">
          <span className="flex flex-wrap items-center justify-between gap-2">
            <span>{t('detail.waitingApproval')}</span>
            {canApproveHandover(s) && (
              <Link className="font-medium underline" to={`/client/projects/${projectId}/handover`}>{t('clientDelivery.handover.review')}</Link>
            )}
          </span>
        </Alert>
      )}
      <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
        <div className="flex flex-col gap-4">
          <ClientDeliverySection
            service={s}
            rounds={rounds}
            questions={questions}
            projectId={projectId}
            freelancer={freelancer}
            onConflict={(m) => {
              toast.show(`${m} ${t('detail.cancel.reloaded')}`, 'error');
              reload();
            }}
            onDone={(m) => {
              toast.show(m, 'success');
              reload();
            }}
          />
          <Card className="p-4">
            <h2 className="mb-2 font-semibold">{t('detail.serviceTimeline')}</h2>
            <Timeline events={history} />
          </Card>
        </div>
        <aside className="flex flex-col gap-3">
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('detail.freelancer')}</h3>
            <p className="text-sm">{freelancer ?? <span className="text-fg-secondary">{t('detail.noFreelancer')}</span>}</p>
          </Card>
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('detail.revisions')}</h3>
            <p className="text-sm">{t('detail.revisionsUsed', { used: Number(s.revisionsUsed), allowed: Number(s.revisionsAllowed) })}</p>
          </Card>
          {s.note && (
            <Card className="p-4">
              <h3 className="mb-1 font-semibold">{t('detail.yourNote')}</h3>
              <p dir="auto" className="whitespace-pre-wrap text-sm">{s.note}</p>
            </Card>
          )}
          <Card className="p-4">
            <h3 className="mb-1 font-semibold">{t('detail.linked')}</h3>
            {!design && waiting.length === 0 && <p className="text-sm text-fg-secondary">{t('detail.noLinked')}</p>}
            {design && (
              <p className="flex items-center justify-between gap-2 text-sm">
                <Link className="underline" to={`/client/projects/${projectId}/services/${design.id}`}>
                  {t('detail.linkedDesign')}: {name(design)}
                </Link>
                <ServiceStatusBadge status={design.status} />
              </p>
            )}
            {waiting.map((w) => (
              <p key={w.id} className="flex items-center justify-between gap-2 text-sm">
                <span>{name(w)} · {t('detail.waitsForDesign')}</span>
                <ServiceStatusBadge status={w.status} />
              </p>
            ))}
          </Card>
        </aside>
      </div>
      {cancelling && (
        <CancelServiceDialog
          service={s}
          serviceName={name}
          waiting={waiting}
          onClose={() => setCancelling(false)}
          onDone={() => {
            setCancelling(false);
            toast.show(t('detail.cancel.done'), 'success');
            reload();
          }}
          onConflict={(message) => {
            setCancelling(false);
            toast.show(`${message} ${t('detail.cancel.reloaded')}`, 'error');
            reload();
          }}
        />
      )}
    </div>
  );
}

/** CW-09: one service: status, freelancer (only after they accept), revisions, linked services, history, cancel. */
export default function ServiceDetailPage() {
  const { projectId = '', serviceId = '' } = useParams();
  const { data, error, loading, reload } = useLoad(load(projectId, serviceId), `${projectId}|${serviceId}`);
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && (
        <Body s={data[0]} history={data[1]} all={data[2].services} projectTitle={data[2].title} projectId={projectId} rounds={data[3]} questions={data[4]} reload={reload} />
      )}
    </LoadState>
  );
}
