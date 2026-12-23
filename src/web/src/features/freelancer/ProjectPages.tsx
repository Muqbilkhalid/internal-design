import { Link, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui';
import { toLanguage } from '../../shared/lib/i18n';
import { formatDate, LoadState, PageHeader, Pager, Table, Td, Th, useLoad } from '../admin/ui';
import { getProject, listProjects, loadWizardChoices } from '../projects/api/projectsApi';
import { getProjectHistory } from '../projects/api/workflowApi';
import { ProjectStatusBadge, ServiceStatusBadge } from '../projects/components/StatusBadge';
import { Timeline } from '../projects/components/Timeline';
import { FilterBar } from '../lists/FilterBar';
import { LastMessage, UnreadBadge } from '../lists/UnreadBadge';
import { boolParam, useUrlFilters } from '../lists/useUrlFilters';
import { ProjectChatLink } from '../chat/ChatLink';
import { ProjectBrief } from './ProjectBrief';
import { serviceName } from './rules';

/** The freelancer's assigned projects (`GET /projects` is shaped by role). */
export function MyProjectsPage() {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const f = useUrlFilters();
  const tab = f.get('tab') === 'past' ? 'past' : 'current';
  const page = f.page;
  const { data, error, loading, reload } = useLoad(
    () =>
      listProjects({
        status: '',
        q: '',
        page,
        past: tab === 'past',
        type: f.get('type'),
        catalogServiceId: f.get('service'),
        cityId: f.get('city'),
        updatedFrom: f.get('from'),
        updatedTo: f.get('to'),
        hasUnread: boolParam(f.get('unread')),
        sort: f.get('unread') ? '-lastMessageAt' : undefined,
      }),
    f.key,
  );
  return (
    <div>
      <PageHeader title={t('freelancer.projects.title')} />
      <div role="tablist" aria-label={t('freelancer.projects.title')} className="mb-3 flex gap-1">
        {(['current', 'past'] as const).map((k) => (
          <button
            key={k}
            role="tab"
            type="button"
            aria-selected={tab === k}
            onClick={() => f.set({ tab: k === 'past' ? 'past' : undefined })}
            className={`rounded-md px-3 py-1.5 text-sm ${tab === k ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle'}`}
          >
            {t(`freelancer.projects.tabs.${k}`)}
          </button>
        ))}
      </div>
      <FilterBar f={f} fields={['type', 'service', 'city', 'dates', 'unread']} label={t('filters.label')} />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t(tab === 'past' ? 'freelancer.projects.emptyPast' : 'freelancer.projects.empty')}>
              <thead>
                <tr>
                  <Th>{t('freelancer.col.project')}</Th>
                  <Th>{t('freelancer.col.city')}</Th>
                  <Th>{t('freelancer.col.status')}</Th>
                  <Th>{t('freelancer.col.updated')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((p) => (
                  <tr key={p.id}>
                    <Td>
                      <div dir="auto" className="font-medium">{p.title} <UnreadBadge count={p.unreadMessages} /></div>
                      <LastMessage preview={p.lastMessagePreview} count={p.unreadMessages} />
                      <div dir="ltr" className="text-xs text-fg-secondary">{p.reference}</div>
                    </Td>
                    <Td>{lng === 'ar' ? p.cityNameAr : p.cityNameEn}</Td>
                    <Td><ProjectStatusBadge status={p.status} /></Td>
                    <Td>{formatDate(p.updatedAt, lng)}</Td>
                    <Td>
                      <Link className="text-primary underline" to={`/freelancer/projects/${p.id}`}>{t('freelancer.work.open')}</Link>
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

/** FW-06: the read-only brief, "my services" in the project and the project timeline. */
export function FreelancerProjectPage() {
  const { projectId = '' } = useParams();
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const { data, error, loading, reload } = useLoad(
    () => Promise.all([getProject(projectId), getProjectHistory(projectId), loadWizardChoices()]),
    projectId,
  );
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data && (
        <div className="flex flex-col gap-4">
          <p className="text-sm text-fg-secondary">
            <Link to="/freelancer/projects" className="underline">{t('freelancer.projects.title')}</Link> › {data[0].title}
          </p>
          <PageHeader title={data[0].title} actions={<ProjectChatLink role="freelancer" projectId={projectId} />} />
          <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
            <ProjectStatusBadge status={data[0].status} />
            <span dir="ltr">{data[0].reference}</span>
          </p>
          <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
            <ProjectBrief p={data[0]} choices={data[2]} />
            <aside className="flex flex-col gap-3">
              <Card className="p-4">
                <h2 className="mb-2 font-semibold">{t('freelancer.projects.myServices')}</h2>
                {data[0].services.length === 0 && <p className="text-sm text-fg-secondary">{t('detail.noServices')}</p>}
                <ul className="flex flex-col gap-2 text-sm">
                  {data[0].services.map((s) => (
                    <li key={s.id} className="flex items-center justify-between gap-2">
                      <Link className="underline" to={s.status === 'PENDING_ACCEPTANCE' ? `/freelancer/offers/${s.id}` : `/freelancer/work/${s.id}`}>
                        {serviceName(s, lng)}
                      </Link>
                      <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
                    </li>
                  ))}
                </ul>
              </Card>
              <Card className="p-4">
                <h2 className="mb-2 font-semibold">{t('detail.projectTimeline')}</h2>
                <Timeline events={data[1]} showService />
              </Card>
            </aside>
          </div>
        </div>
      )}
    </LoadState>
  );
}
