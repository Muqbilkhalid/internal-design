import { useState } from 'react';
import { Link, Navigate, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Plus } from 'lucide-react';
import { Button, Card } from '../../../shared/ui';
import { useToast } from '../../../shared/ui/Toast';
import { formatNumber, toLanguage } from '../../../shared/lib/i18n';
import { LoadState, PageHeader, formatDate, useLoad } from '../../admin/ui';
import { getProject, loadWizardChoices } from '../api/projectsApi';
import type { ProjectDetail, ServiceSummary, WizardChoices } from '../api/projectsApi';
import { getProjectHistory } from '../api/workflowApi';
import { ProjectStatusBadge, ServiceStatusBadge } from '../components/StatusBadge';
import { Timeline } from '../components/Timeline';
import { ProjectChatLink } from '../../chat/ChatLink';
import { AddServiceDialog } from './AddServiceDialog';
import { HandoverBanner } from './ClientDelivery';
import { pendingHandovers } from './clientDeliveryRules';
import { visibleFreelancerName } from './rules';

const load = (id: string) => () => Promise.all([getProject(id), getProjectHistory(id), loadWizardChoices()]);

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <>
      <dt className="text-fg-secondary">{label}</dt>
      <dd>{children}</dd>
    </>
  );
}

function ServiceCard({ s, name }: { s: ServiceSummary; name: string }) {
  const { t } = useTranslation();
  const freelancer = visibleFreelancerName(s);
  return (
    <Card className="flex flex-col gap-2 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <h3 className="font-semibold">{name}</h3>
          <span className="rounded-full bg-subtle px-2 py-0.5 text-xs">{t(`detail.type.${s.catalogService.type}`, { defaultValue: s.catalogService.type })}</span>
        </div>
        <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
      </div>
      {freelancer && <p className="text-sm text-fg-secondary">{t('detail.freelancer')}: {freelancer}</p>}
      {s.status === 'PENDING_ACCEPTANCE' && <p className="text-sm text-fg-secondary">{t('detail.offeredHidden')}</p>}
      {s.status === 'PENDING_CLIENT_APPROVAL' && <p className="text-sm text-fg-secondary">{t('detail.waitingApproval')}</p>}
      <div>
        <Link className="text-sm text-primary underline" to={`/client/projects/${s.projectId}/services/${s.id}`}>
          {t('detail.openService')}
        </Link>
      </div>
    </Card>
  );
}

function Details({ p, choices }: { p: ProjectDetail; choices: WizardChoices }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const nm = (x?: { nameAr: string; nameEn: string }) => (x ? (lng === 'ar' ? x.nameAr : x.nameEn) : '—');
  const space = (id: string) => choices.spaceTypes.find((x) => x.id === id);
  const money = (v: number | string | null) => (v == null ? null : formatNumber(Number(v)));
  const from = money(p.budgetFromSar);
  const to = money(p.budgetToSar);
  const budget = from || to ? `${from ?? '—'} – ${to ?? '—'} ${t('detail.sar')}` : '—';
  const styles = p.styleIds.map((id) => nm(choices.styles.find((s) => s.id === id))).join(lng === 'ar' ? '، ' : ', ') || '—';
  const text = (v: string | null) => (v ? <span dir="auto" className="whitespace-pre-wrap">{v}</span> : '—');
  return (
    <Card className="p-4">
      <h2 className="mb-2 font-semibold">{t('detail.projectDetails')}</h2>
      {!p.canEdit && <p className="mb-2 text-sm text-fg-secondary">{t('detail.readOnly')}</p>}
      <dl className="grid grid-cols-[max-content_1fr] gap-x-4 gap-y-1 text-sm">
        <Row label={t('detail.propertyType')}>{nm(choices.propertyTypes.find((x) => x.id === p.propertyTypeId))}</Row>
        <Row label={t('detail.city')}>{lng === 'ar' ? p.cityNameAr : p.cityNameEn}</Row>
        <Row label={t('detail.district')}>{text(p.district)}</Row>
        <Row label={t('detail.address')}>{text(p.addressText)}</Row>
        <Row label={t('detail.area')}>{p.totalAreaM2 == null ? '—' : t('detail.areaValue', { value: formatNumber(Number(p.totalAreaM2)) })}</Row>
        <Row label={t('detail.floors')}>{p.floors == null ? '—' : formatNumber(Number(p.floors))}</Row>
        <Row label={t('detail.budget')}>{budget}</Row>
        <Row label={t('detail.styles')}>{styles}</Row>
        <Row label={t('detail.requirements')}>{text(p.requirements)}</Row>
        <Row label={t('detail.styleNotes')}>{text(p.styleNotes)}</Row>
        <Row label={t('detail.productNotes')}>{text(p.productNotes)}</Row>
        <Row label={t('detail.spaces')}>
          {p.spaces.length === 0 ? '—' : p.spaces.map((s) => `${nm(space(s.spaceTypeId))} × ${formatNumber(Number(s.count))}`).join(lng === 'ar' ? '، ' : ', ')}
        </Row>
      </dl>
      <h3 className="mt-3 text-sm font-semibold">{t('detail.references')}</h3>
      {p.references.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t('detail.noReferences')}</p>
      ) : (
        <ul className="list-disc ps-5 text-sm">
          {p.references.map((r) => (
            <li key={r.id} dir="auto">{r.title || r.fileName || r.url}</li>
          ))}
        </ul>
      )}
    </Card>
  );
}

/** CW-04: the client's project page: services with their status, key details, project history, add a service. */
export default function ProjectDetailPage() {
  const { projectId = '' } = useParams();
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const [adding, setAdding] = useState(false);
  const { data, error, loading, reload } = useLoad(load(projectId), projectId);

  if (data && data[0].status === 'DRAFT') return <Navigate to={`/client/projects/${projectId}/wizard/1`} replace />;
  const name = (s: ServiceSummary) => (lng === 'ar' ? s.catalogService.nameAr : s.catalogService.nameEn);

  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && (
        <div className="flex flex-col gap-4">
          <p className="text-sm text-fg-secondary">
            <Link to="/client/projects" className="underline">{t('detail.projects')}</Link> › {data[0].title}
          </p>
          <PageHeader
            title={data[0].title}
            actions={[
              <ProjectChatLink key="chat" role="client" projectId={projectId} />,
              data[0].status === 'ACTIVE' && (
                <Button key="add" onClick={() => setAdding(true)}>
                  <Plus size={18} aria-hidden="true" /> {t('detail.addService')}
                </Button>
              ),
            ]}
          />
          <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
            <ProjectStatusBadge status={data[0].status} />
            <span dir="ltr">{data[0].reference}</span>
            <span>· {t('detail.submitted')} {formatDate(data[0].submittedAt, lng)}</span>
          </p>
          <HandoverBanner count={pendingHandovers(data[0].services).length} projectId={projectId} />
          <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
            <section className="flex flex-col gap-3" aria-label={t('detail.services')}>
              <h2 className="font-semibold">{t('detail.services')}</h2>
              {data[0].services.length === 0 && <p className="text-sm text-fg-secondary">{t('detail.noServices')}</p>}
              {data[0].services.map((s) => (
                <ServiceCard key={s.id} s={s} name={name(s)} />
              ))}
              <Card className="p-4">
                <h2 className="mb-2 font-semibold">{t('detail.projectTimeline')}</h2>
                <Timeline events={data[1]} showService />
              </Card>
            </section>
            <aside className="flex flex-col gap-3">
              <Details p={data[0]} choices={data[2]} />
            </aside>
          </div>
          {adding && (
            <AddServiceDialog
              projectId={projectId}
              services={data[0].services}
              onClose={() => setAdding(false)}
              onAdded={() => {
                setAdding(false);
                toast.show(t('detail.add.done'), 'success');
                reload();
              }}
            />
          )}
        </div>
      )}
    </LoadState>
  );
}
