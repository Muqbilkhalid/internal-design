import { useState } from 'react';
import type { FormEvent } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Button, Field, Input } from '../../shared/ui';
import { USER_STATUSES, WORK_ROLES, listFreelancers } from './adminService';
import { LoadState, PageHeader, Pager, SelectField, StatusBadge, Table, Td, Th, formatDate, useLoad } from './ui';
import { UserActions } from './UserActions';
import { LockBadge, LockedFilter } from './LockInfo';

/** /admin/freelancers: filters (status, work role, search), paging, row actions. */
export default function FreelancersPage() {
  const { t, i18n } = useTranslation();
  const [filters, setFilters] = useState({ status: '', locked: '', role: '', q: '', page: 1 });
  const [search, setSearch] = useState('');
  const { data, error, loading, reload } = useLoad(() => listFreelancers(filters), JSON.stringify(filters));

  const submit = (e: FormEvent) => {
    e.preventDefault();
    setFilters((f) => ({ ...f, q: search, page: 1 }));
  };

  return (
    <div>
      <PageHeader
        title={t('admin.freelancers.title')}
        actions={
          <Button asChild>
            <Link to="/admin/freelancers/new">{t('admin.freelancers.add')}</Link>
          </Button>
        }
      />
      <form onSubmit={submit} className="mb-4 grid gap-3 md:grid-cols-4" role="search">
        <Field label={t('admin.search')}>
          <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t('admin.freelancers.searchHint')} />
        </Field>
        <SelectField label={t('admin.statusLabel')} value={filters.status} onChange={(e) => setFilters({ ...filters, status: e.target.value, page: 1 })}>
          <option value="">{t('admin.all')}</option>
          {USER_STATUSES.map((s) => (
            <option key={s} value={s}>
              {t(`admin.status.${s}`)}
            </option>
          ))}
        </SelectField>
        <SelectField label={t('admin.freelancers.workRole')} value={filters.role} onChange={(e) => setFilters({ ...filters, role: e.target.value, page: 1 })}>
          <option value="">{t('admin.all')}</option>
          {WORK_ROLES.map((r) => (
            <option key={r} value={r}>
              {t(`admin.workRole.${r}`)}
            </option>
          ))}
        </SelectField>
        <LockedFilter value={filters.locked} onChange={(locked) => setFilters({ ...filters, locked, page: 1 })} />
        <div className="flex items-end">
          <Button type="submit" variant="secondary">
            {t('admin.searchButton')}
          </Button>
        </div>
      </form>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('admin.freelancers.empty')}>
              <thead>
                <tr>
                  <Th>{t('admin.name')}</Th>
                  <Th>{t('admin.contact')}</Th>
                  <Th>{t('admin.freelancers.workRole')}</Th>
                  <Th>{t('admin.statusLabel')}</Th>
                  <Th>{t('admin.freelancers.workload')}</Th>
                  <Th>{t('admin.lastSignIn')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((f) => (
                  <tr key={f.id}>
                    <Td>
                      <Link className="font-medium text-link underline" to={`/admin/freelancers/${f.id}`}>
                        {f.fullName}
                      </Link>
                    </Td>
                    <Td ltr>
                      {f.email}
                      {f.mobile && <div>{f.mobile}</div>}
                    </Td>
                    <Td>{f.workRoles.map((r) => t(`admin.workRole.${r}`, { defaultValue: r })).join(' / ')}</Td>
                    <Td>
                      <StatusBadge status={f.status} />
                      <div>
                        <LockBadge user={f} />
                      </div>
                    </Td>
                    <Td>{t('admin.freelancers.workloadValue', { open: f.openWorkload, offers: f.pendingOffers })}</Td>
                    <Td>{formatDate(f.lastSignInAt, i18n.language)}</Td>
                    <Td>
                      <UserActions kind="freelancers" user={f} onChanged={reload} />
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
            <Pager page={filters.page} total={data.total} onPage={(page) => setFilters({ ...filters, page })} />
          </>
        )}
      </LoadState>
    </div>
  );
}
