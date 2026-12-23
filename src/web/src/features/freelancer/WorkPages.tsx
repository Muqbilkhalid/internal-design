import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import clsx from 'clsx';
import { Alert, Card } from '../../shared/ui';
import { toLanguage } from '../../shared/lib/i18n';
import { formatDate, LoadState, PageHeader, Pager, Table, Td, Th, useLoad } from '../admin/ui';
import { PAGE_SIZE } from '../admin/adminService';
import { getProject } from '../projects/api/projectsApi';
import { getService, getServiceHistory, listServices } from '../projects/api/workflowApi';
import { ServiceStatusBadge } from '../projects/components/StatusBadge';
import { Timeline } from '../projects/components/Timeline';
import { useToast } from '../../shared/ui/Toast';
import { AskDialog, DeliverySection } from './DeliverySection';
import { listDeliveries, listInfoRequests } from './deliveryApi';
import { isImplementation } from './deliveryRules';
import { FilterBar } from '../lists/FilterBar';
import { useUrlFilters } from '../lists/useUrlFilters';
import { WORK_TABS, WORK_TAB_KEYS, serviceName } from './rules';
import type { WorkTab } from './rules';

const titleCase = (v: string) => (v ? v.charAt(0) + v.slice(1).toLowerCase() : undefined);

/** FW-04 (B2 part): the services the freelancer works on, by tab. Read-only until deliveries come (B3). */
export function WorkPage() {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const f = useUrlFilters();
  const raw = f.get('tab');
  const tab: WorkTab = (WORK_TAB_KEYS as readonly string[]).includes(raw) ? (raw as WorkTab) : 'active';
  const page = f.page;
  const one = f.get('status');
  const { data, error, loading, reload } = useLoad(
    () =>
      listServices({
        // The Past tab filters by `past`, the others by status (a dashboard card may narrow the active tab to one status).
        ...(tab === 'past' ? { past: true } : { status: one && (WORK_TABS[tab] as readonly string[]).includes(one) ? [one] : [...WORK_TABS[tab]] }),
        catalogServiceType: titleCase(f.get('type')),
        catalogServiceId: f.get('service'),
        cityId: f.get('city'),
        updatedFrom: f.get('from'),
        updatedTo: f.get('to'),
        page,
        pageSize: PAGE_SIZE,
      }),
    f.key,
  );
  return (
    <div>
      <PageHeader title={t('freelancer.work.title')} />
      <div role="tablist" aria-label={t('freelancer.work.title')} className="mb-3 flex flex-wrap gap-1">
        {WORK_TAB_KEYS.map((k) => (
          <button
            key={k}
            role="tab"
            type="button"
            aria-selected={tab === k}
            onClick={() => f.set({ tab: k === 'active' ? undefined : k, status: undefined })}
            className={clsx('rounded-md px-3 py-1.5 text-sm', tab === k ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle')}
          >
            {t(`freelancer.work.tabs.${k}`)}
          </button>
        ))}
      </div>
      <FilterBar f={f} fields={['type', 'service', 'city', 'dates']} label={t('filters.label')} />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t(`freelancer.work.empty.${tab}`)}>
              <thead>
                <tr>
                  <Th>{t('freelancer.col.service')}</Th>
                  <Th>{t('freelancer.col.project')}</Th>
                  <Th>{t('freelancer.col.status')}</Th>
                  <Th>{t('freelancer.col.revisions')}</Th>
                  <Th>{t('freelancer.col.updated')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((s) => (
                  <tr key={s.id}>
                    <Td>{serviceName(s, lng)}</Td>
                    <Td>
                      <Link className="underline" dir="auto" to={`/freelancer/projects/${s.projectId}`}>{s.projectTitle}</Link>
                    </Td>
                    <Td><ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} /></Td>
                    <Td>{t('detail.revisionsUsed', { used: Number(s.revisionsUsed), allowed: Number(s.revisionsAllowed) })}</Td>
                    <Td>{formatDate(s.updatedAt, lng)}</Td>
                    <Td>
                      <Link className="text-primary underline" to={`/freelancer/work/${s.id}`}>{t('freelancer.work.open')}</Link>
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
            <Pager page={page} total={data.total} onPage={(p) => f.set({ page: String(p) })} />
          </>
        )}
      </LoadState>
    </div>
  );
}

const STATUS_NOTE: Record<string, string> = {
  PENDING_CLIENT_APPROVAL: 'waitingClient',
  AWAITING_CLIENT: 'awaitingClient',
  DELIVERED: 'delivered',
  ON_HOLD: 'onHold',
  COMPLETED: 'completed',
};

/** FW-05: service detail with status, questions to the client, the draft round and deliveries (B3), project link and own-view timeline. */
export function WorkServicePage() {
  const { serviceId = '' } = useParams();
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const [asking, setAsking] = useState(false);
  const { data, error, loading, reload } = useLoad(
    async () => {
      const service = await getService(serviceId);
      const [history, project, rounds, questions] = await Promise.all([
        getServiceHistory(serviceId),
        getProject(service.projectId),
        listDeliveries(serviceId),
        listInfoRequests(serviceId),
      ]);
      return { service, history, project, rounds, questions };
    },
    serviceId,
  );
  /** 409 / 403 / 404 from a B3 action: say what the API said, then show the current state. */
  const conflict = (message: string) => {
    setAsking(false);
    toast.show(`${message} ${t('freelancer.reloaded')}`, 'error');
    reload();
  };
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && (
        <div className="flex flex-col gap-4">
          <p className="text-sm text-fg-secondary">
            <Link to="/freelancer/work" className="underline">{t('freelancer.work.title')}</Link> › {serviceName(data.service, lng)}
          </p>
          <PageHeader title={serviceName(data.service, lng)} />
          <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
            <ServiceStatusBadge status={data.service.status} handover={data.service.isHandoverOffer} />
            <span dir="ltr">{data.service.reference}</span>
            <span>· {t('detail.revisionsUsed', { used: Number(data.service.revisionsUsed), allowed: Number(data.service.revisionsAllowed) })}</span>
          </p>
          {STATUS_NOTE[data.service.status] && <Alert variant="info">{t(`freelancer.work.note.${STATUS_NOTE[data.service.status]}`)}</Alert>}
          <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
            <div className="flex flex-col gap-4">
              <DeliverySection
                service={data.service}
                rounds={data.rounds}
                questions={data.questions}
                onConflict={conflict}
                onChanged={reload}
                onAsk={() => setAsking(true)}
                onDelivered={() => {
                  toast.show(t(isImplementation(data.service) ? 'delivery.impl.delivered' : 'delivery.design.delivered'), 'success');
                  reload();
                }}
              />
              <Card className="p-4">
                <h2 className="mb-2 font-semibold">{t('freelancer.work.timeline')}</h2>
                <Timeline events={data.history} />
              </Card>
            </div>
            <aside className="flex flex-col gap-3">
              <Card className="p-4">
                <h3 className="mb-1 font-semibold">{t('freelancer.work.project')}</h3>
                <p dir="auto" className="text-sm">{data.project.title}</p>
                <Link className="text-sm text-primary underline" to={`/freelancer/projects/${data.service.projectId}`}>
                  {t('freelancer.work.viewBrief')}
                </Link>
              </Card>
              {data.service.note && (
                <Card className="p-4">
                  <h3 className="mb-1 font-semibold">{t('freelancer.offer.clientNote')}</h3>
                  <p dir="auto" className="whitespace-pre-wrap text-sm">{data.service.note}</p>
                </Card>
              )}
            </aside>
          </div>
          {asking && (
            <AskDialog
              service={data.service}
              onConflict={conflict}
              onClose={() => setAsking(false)}
              onDone={() => {
                setAsking(false);
                toast.show(t('delivery.ask.done'), 'success');
                reload();
              }}
            />
          )}
        </div>
      )}
    </LoadState>
  );
}
