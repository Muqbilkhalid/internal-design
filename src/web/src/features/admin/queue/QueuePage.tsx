import { useState } from 'react';
import type { FormEvent } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Button, Field, Input } from '../../../shared/ui';
import { formatNumber } from '../../../shared/lib/i18n';
import { PAGE_SIZE } from '../adminService';
import { LoadState, PageHeader, Pager, SelectField, Table, Td, Th, useLoad } from '../ui';
import { ServiceStatusBadge } from '../../projects/components/StatusBadge';
import { getAdminQueue } from '../../projects/api/workflowApi';
import { FilterBar } from '../../lists/FilterBar';
import { useUrlFilters } from '../../lists/useUrlFilters';
import { QUEUE_STATUSES, isReminderDue, waitingHours } from './queueRules';

/** "5 h" / "3 d" in the interface language. */
export function useAge() {
  const { t } = useTranslation();
  return (hours: number) => {
    if (hours < 1) return t('queue.lessThanHour');
    if (hours < 48) return t('queue.hours', { n: formatNumber(Math.floor(hours)) });
    return t('queue.days', { n: formatNumber(Math.floor(hours / 24)) });
  };
}

export function ReminderBadge() {
  const { t } = useTranslation();
  return (
    <span title={t('queue.reminderHint')} className="inline-block rounded-full bg-tone-warning-bg px-2 py-0.5 text-xs font-medium text-tone-warning-fg">
      {t('queue.reminder')}
    </span>
  );
}

/** /admin/queue: services waiting for the admin (SUBMITTED, PENDING_ACCEPTANCE, ON_HOLD), with the 48-hour reminder flag. */
export default function QueuePage() {
  const { t, i18n } = useTranslation();
  const age = useAge();
  const f = useUrlFilters();
  // UAT-01: an unknown ?status= is ignored (treated as "all").
  const rawStatus = f.get('status');
  const filters = { status: rawStatus && i18n.exists(`status.service.${rawStatus}`) ? rawStatus : '', reminderDue: f.get('reminderDue') === 'true', q: f.get('q'), page: f.page };
  const [search, setSearch] = useState(filters.q);
  const [now] = useState(() => Date.now());
  const { data, error, loading, reload } = useLoad(
    () =>
      getAdminQueue({
        status: filters.status ? [filters.status] : undefined,
        reminderDue: filters.reminderDue || undefined,
        q: filters.q,
        page: filters.page,
        revisionLimit: f.get('revisionLimit') === 'true' || undefined,
        catalogServiceType: f.get('type') ? f.get('type').charAt(0) + f.get('type').slice(1).toLowerCase() : undefined,
        catalogServiceId: f.get('service'),
        cityId: f.get('city'),
        freelancerId: f.get('freelancer'),
        updatedFrom: f.get('from'),
        updatedTo: f.get('to'),
        pageSize: PAGE_SIZE,
      }),
    f.key,
  );
  const name = (s: { catalogService: { nameAr: string; nameEn: string } }) => (i18n.language.startsWith('en') ? s.catalogService.nameEn : s.catalogService.nameAr);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    f.set({ q: search.trim() });
  };

  return (
    <div>
      <PageHeader title={t('queue.title')} />
      <form onSubmit={submit} className="mb-4 grid gap-3 md:grid-cols-4" role="search">
        <Field label={t('queue.search')}>
          <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t('queue.searchHint')} />
        </Field>
        <SelectField label={t('queue.status')} value={filters.status} onChange={(e) => f.set({ status: e.target.value })}>
          <option value="">{t('queue.all')}</option>
          {[...QUEUE_STATUSES, ...(filters.status && !(QUEUE_STATUSES as readonly string[]).includes(filters.status) ? [filters.status] : [])].map((s) => (
            <option key={s} value={s}>
              {t(`status.service.${s}`)}
            </option>
          ))}
        </SelectField>
        <label className="flex items-end gap-2 pb-2 text-sm">
          <input
            type="checkbox"
            checked={filters.reminderDue}
            onChange={(e) => f.set({ reminderDue: e.target.checked ? 'true' : undefined })}
          />
          {t('queue.onlyReminders')}
        </label>
        <div className="flex items-end">
          <Button type="submit" variant="secondary">
            {t('queue.apply')}
          </Button>
        </div>
      </form>
      <FilterBar f={f} fields={['type', 'service', 'city', 'freelancer', 'dates', 'revisionLimit']} label={t('filters.label')} />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('queue.empty')}>
              <thead>
                <tr>
                  <Th>{t('queue.project')}</Th>
                  <Th>{t('queue.service')}</Th>
                  <Th>{t('queue.status')}</Th>
                  <Th>{t('queue.freelancer')}</Th>
                  <Th>{t('queue.age')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((s) => (
                  <tr key={s.id}>
                    <Td>
                      <span className="font-medium">{s.projectTitle}</span>
                      <br />
                      <span className="text-fg-secondary" dir="ltr">{s.projectReference}</span>
                    </Td>
                    <Td>
                      {name(s)}
                      <br />
                      <span className="text-fg-secondary" dir="ltr">{s.reference}</span>
                    </Td>
                    <Td>
                      <span className="flex flex-wrap items-center gap-1">
                        <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
                        {isReminderDue(s, now) && <ReminderBadge />}
                      </span>
                    </Td>
                    <Td>{s.currentFreelancer?.displayName ?? '—'}</Td>
                    <Td>{age(waitingHours(s, now))}</Td>
                    <Td>
                      <Button asChild variant="secondary" size="sm">
                        <Link to={`/admin/services/${s.id}`}>{t('queue.open')}</Link>
                      </Button>
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
            <Pager page={filters.page} total={data.total} onPage={(page) => f.set({ page: String(page) })} />
          </>
        )}
      </LoadState>
    </div>
  );
}
