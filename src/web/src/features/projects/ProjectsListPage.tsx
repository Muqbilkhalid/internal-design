import { useState } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Plus } from 'lucide-react';
import clsx from 'clsx';
import { Button, Input, ModalOverlay } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { describeProblem } from '../../shared/lib/apiProblem';
import { toLanguage } from '../../shared/lib/i18n';
import { LoadState, PageHeader, Pager, Table, formatDate, useLoad } from '../admin/ui';
import { deleteProject, listProjects } from './api/projectsApi';
import type { ProjectSummary } from './api/projectsApi';
import { ProjectStatusBadge } from './components/StatusBadge';
import { FilterBar } from '../lists/FilterBar';
import { LastMessage, UnreadBadge } from '../lists/UnreadBadge';
import { boolParam, useUrlFilters } from '../lists/useUrlFilters';

const TABS = ['', 'DRAFT', 'ACTIVE', 'COMPLETED', 'CANCELLED'] as const;

/** CW-02: the client's projects (tabs by status, search, paging). Drafts open in the wizard, others in the project page. */
export default function ProjectsListPage() {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const f = useUrlFilters();
  const status = f.get('status');
  const applied = f.get('q');
  const page = f.page;
  const [q, setQ] = useState(applied);
  const [confirm, setConfirm] = useState<ProjectSummary | null>(null);
  const { data, error, loading, reload } = useLoad(
    () =>
      listProjects({
        status,
        q: applied,
        page,
        serviceStatus: f.get('serviceStatus') ? f.get('serviceStatus').split(',') : undefined,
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

  const remove = async (p: ProjectSummary) => {
    try {
      await deleteProject(p.id);
      setConfirm(null);
      reload();
    } catch (e) {
      setConfirm(null);
      toast.show(describeProblem(e, t).message, 'error');
    }
  };
  const pick = (s: string) => f.set({ status: s });
  const noFilter = !f.key.replace(/(^|&)page=\d+/, '');

  return (
    <div>
      <PageHeader
        title={t('list.title')}
        actions={
          <Button asChild>
            <Link to="/client/projects/new">
              <Plus size={18} aria-hidden="true" /> {t('list.newProject')}
            </Link>
          </Button>
        }
      />
      <div role="tablist" aria-label={t('list.title')} className="mb-3 flex flex-wrap gap-1">
        {TABS.map((s) => (
          <button
            key={s || 'all'}
            role="tab"
            type="button"
            aria-selected={status === s}
            onClick={() => pick(s)}
            className={clsx('rounded-md px-3 py-1.5 text-sm', status === s ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle')}
          >
            {t(`list.tabs.${s || 'all'}`)}
          </button>
        ))}
      </div>
      <form
        className="mb-3 flex gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          f.set({ q: q.trim() });
        }}
      >
        <Input value={q} onChange={(e) => setQ(e.target.value)} placeholder={t('list.search')} aria-label={t('list.search')} />
        {applied && (
          <Button type="button" variant="tertiary" onClick={() => { setQ(''); f.set({ q: undefined }); }}>
            {t('list.clear')}
          </Button>
        )}
      </form>
      <FilterBar f={f} fields={['type', 'service', 'city', 'dates', 'unread']} label={t('filters.label')} />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={noFilter ? `${t('list.empty')}. ${t('list.emptyHint')}` : t('list.emptyFiltered')}>
              <thead className="bg-subtle text-fg-secondary">
                <tr>
                  {(['title', 'reference', 'city', 'services', 'status', 'updated'] as const).map((c) => (
                    <th key={c} className="px-3 py-2 text-start font-medium">{t(`list.columns.${c}`)}</th>
                  ))}
                  <th className="px-3 py-2" />
                </tr>
              </thead>
              <tbody>
                {data.items.map((p) => {
                  const draft = p.status === 'DRAFT';
                  const city = lng === 'ar' ? p.cityNameAr : p.cityNameEn;
                  const count = Number(p.serviceCount);
                  return (
                    <tr key={p.id} className="border-t border-line">
                      <td className="px-3 py-2" dir="auto">
                        {p.title || t('list.untitled')} <UnreadBadge count={p.unreadMessages} />
                        <LastMessage preview={p.lastMessagePreview} count={p.unreadMessages} />
                      </td>
                      <td className="px-3 py-2" dir="ltr">{p.reference}</td>
                      <td className="px-3 py-2">{city ?? '—'}</td>
                      <td className="px-3 py-2">{count > 0 ? t('list.services', { count }) : t('list.noServices')}</td>
                      <td className="px-3 py-2">
                        <ProjectStatusBadge status={p.status} />
                        <div className="text-xs text-fg-tertiary">
                          {draft ? t('list.draftNote') : p.submittedAt ? t('list.submittedOn', { date: formatDate(p.submittedAt, lng) }) : ''}
                        </div>
                      </td>
                      <td className="px-3 py-2">{formatDate(p.updatedAt, lng)}</td>
                      <td className="px-3 py-2">
                        <div className="flex justify-end gap-1">
                          <Button asChild variant="tertiary" size="sm">
                            <Link to={draft ? `/client/projects/${p.id}/wizard/1` : `/client/projects/${p.id}`}>
                              {draft ? t('list.continue') : t('list.open')}
                            </Link>
                          </Button>
                          {draft && (
                            <Button variant="danger-outline" size="sm" onClick={() => setConfirm(p)}>
                              {t('list.deleteDraft')}
                            </Button>
                          )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </Table>
            <Pager page={data.page} total={data.total} onPage={(p) => f.set({ page: String(p) })} />
          </>
        )}
      </LoadState>
      {confirm && (
        <ModalOverlay role="alertdialog" aria-label={t('list.deleteDraft')} className="fixed inset-0 z-40 flex items-center justify-center bg-black/40 p-4">
          <div className="w-full max-w-sm rounded-lg bg-surface p-4">
            <p className="mb-4">{t('list.deleteConfirm', { title: confirm.title || t('list.untitled') })}</p>
            <div className="flex justify-end gap-2">
              <Button variant="secondary" onClick={() => setConfirm(null)}>{t('list.cancel')}</Button>
              <Button variant="danger" onClick={() => void remove(confirm)}>{t('list.deleteYes')}</Button>
            </div>
          </div>
        </ModalOverlay>
      )}
    </div>
  );
}
