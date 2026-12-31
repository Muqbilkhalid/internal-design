import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Button, Card, Field, Input } from '../../shared/ui';
import { USER_STATUSES, getClient, listClients } from './adminService';
import { LoadState, PageHeader, Pager, SelectField, StatusBadge, Table, Td, Th, formatDate, useLoad } from './ui';
import { UserActions } from './UserActions';
import { LockBadge, LockBlock, LockedFilter } from './LockInfo';

/** /admin/clients: list with search and status filter. */
export function ClientsPage() {
  const { t, i18n } = useTranslation();
  const [filters, setFilters] = useState({ status: '', locked: '', q: '', page: 1 });
  const [search, setSearch] = useState('');
  const { data, error, loading, reload } = useLoad(() => listClients(filters), JSON.stringify(filters));
  return (
    <div>
      <PageHeader title={t('admin.clients.title')} />
      <form
        role="search"
        className="mb-4 grid gap-3 md:grid-cols-3"
        onSubmit={(e) => {
          e.preventDefault();
          setFilters({ ...filters, q: search, page: 1 });
        }}
      >
        <Field label={t('admin.search')}>
          <Input value={search} onChange={(e) => setSearch(e.target.value)} />
        </Field>
        <SelectField label={t('admin.statusLabel')} value={filters.status} onChange={(e) => setFilters({ ...filters, status: e.target.value, page: 1 })}>
          <option value="">{t('admin.all')}</option>
          {USER_STATUSES.filter((s) => s !== 'INVITED').map((s) => (
            <option key={s} value={s}>
              {t(`admin.status.${s}`)}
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
            <Table isEmpty={data.items.length === 0} empty={t('admin.clients.empty')}>
              <thead>
                <tr>
                  <Th>{t('admin.name')}</Th>
                  <Th>{t('admin.contact')}</Th>
                  <Th>{t('admin.statusLabel')}</Th>
                  <Th>{t('admin.created')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((c) => (
                  <tr key={c.id}>
                    <Td>
                      <Link className="font-medium text-link underline" to={`/admin/clients/${c.id}`}>
                        {c.fullName}
                      </Link>
                    </Td>
                    <Td ltr>
                      {c.email}
                      {c.mobile && <div>{c.mobile}</div>}
                    </Td>
                    <Td>
                      <StatusBadge status={c.status} />
                      <div>
                        <LockBadge user={c} />
                      </div>
                    </Td>
                    <Td>{formatDate(c.createdAt, i18n.language)}</Td>
                    <Td>
                      <UserActions kind="clients" user={c} onChanged={reload} />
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

const Row = ({ label, children }: { label: string; children: React.ReactNode }) => (
  <div className="flex flex-col gap-0.5 sm:flex-row sm:gap-4">
    <dt className="w-48 shrink-0 text-fg-secondary">{label}</dt>
    <dd>{children}</dd>
  </div>
);

/** /admin/clients/:id: read-only detail with deactivate / reactivate. */
export function ClientDetailPage() {
  const { id = '' } = useParams();
  const { t, i18n } = useTranslation();
  const { data, error, loading, reload } = useLoad(() => getClient(id), `client:${id}`);
  const yes = (v: boolean) => (v ? t('admin.yes') : t('admin.no'));
  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <PageHeader
        title={data?.fullName ?? t('admin.clients.detail')}
        actions={
          <Button asChild variant="tertiary">
            <Link to="/admin/clients">{t('admin.back')}</Link>
          </Button>
        }
      />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Card className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-2">
                <StatusBadge status={data.status} />
                {data.statusReason && <span className="text-sm text-fg-secondary">{data.statusReason}</span>}
              </div>
              <UserActions kind="clients" user={data} onChanged={reload} />
            </Card>
            <LockBlock user={data} />
            <Card>
              <dl className="flex flex-col gap-2 text-sm">
                <Row label={t('auth.email')}>
                  <span dir="ltr">{data.email ?? '—'}</span> ({yes(data.emailConfirmed)})
                </Row>
                <Row label={t('auth.mobile')}>
                  <span dir="ltr">{data.mobile ?? '—'}</span> ({yes(data.mobileConfirmed)})
                </Row>
                <Row label={t('auth.language')}>{data.preferredLanguage.toUpperCase() === 'EN' ? t('auth.languageEn') : t('auth.languageAr')}</Row>
                <Row label={t('admin.created')}>{formatDate(data.createdAt, i18n.language)}</Row>
                <Row label={t('admin.lastSignIn')}>{formatDate(data.lastSignInAt, i18n.language, true)}</Row>
              </dl>
            </Card>
            <Card>
              <h2 className="mb-2 font-semibold">{t('admin.clients.projects')}</h2>
              <dl className="flex flex-col gap-1 text-sm">
                {Object.entries(data.projectCounts ?? {}).map(([k, v]) => (
                  <Row key={k} label={k}>
                    {String(v)}
                  </Row>
                ))}
                {Object.keys(data.projectCounts ?? {}).length === 0 && <p className="text-fg-secondary">{t('admin.clients.noProjects')}</p>}
              </dl>
            </Card>
            <Card>
              <h2 className="mb-2 font-semibold">{t('admin.clients.consents')}</h2>
              <ul className="flex flex-col gap-1 text-sm">
                {data.consents.map((c) => (
                  <li key={`${c.documentType}-${c.acceptedAt}`}>
                    {c.documentType} {c.documentVersion} — {formatDate(c.acceptedAt, i18n.language, true)}
                  </li>
                ))}
                {data.consents.length === 0 && <li className="text-fg-secondary">{t('admin.clients.noConsents')}</li>}
              </ul>
            </Card>
          </>
        )}
      </LoadState>
    </div>
  );
}
