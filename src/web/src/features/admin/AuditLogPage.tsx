import { useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Button, Field, Input } from '../../shared/ui';
import { listAudit } from './adminService';
import type { AuditFilters } from './adminService';
import { LoadState, PageHeader, Pager, Table, Td, Th, formatDate, useLoad } from './ui';

const empty: AuditFilters = { actorId: '', entityType: '', action: '', from: '', to: '', page: 1 };
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

const show = (v: unknown) => (v === null || v === undefined ? '' : JSON.stringify(v));

/** /admin/audit-log: filters (actor, entity, action, date range), newest first, paging. */
export default function AuditLogPage() {
  const { t, i18n } = useTranslation();
  const [filters, setFilters] = useState<AuditFilters>(empty);
  const [draft, setDraft] = useState<AuditFilters>(empty);
  const [formError, setFormError] = useState<string | null>(null);
  const { data, error, loading, reload } = useLoad(() => listAudit(filters), JSON.stringify(filters));

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (draft.actorId.trim() && !UUID.test(draft.actorId.trim())) return setFormError(t('admin.audit.actorInvalid'));
    if (draft.from && draft.to && draft.from > draft.to) return setFormError(t('admin.audit.rangeInvalid'));
    setFormError(null);
    setFilters({ ...draft, page: 1 });
  };
  const patch = (p: Partial<AuditFilters>) => setDraft({ ...draft, ...p });

  return (
    <div>
      <PageHeader title={t('admin.audit.title')} />
      <form onSubmit={submit} role="search" className="mb-4 grid gap-3 md:grid-cols-3">
        <Field label={t('admin.audit.actor')} error={formError && formError === t('admin.audit.actorInvalid') ? formError : undefined}>
          <Input ltr value={draft.actorId} onChange={(e) => patch({ actorId: e.target.value })} placeholder="00000000-0000-0000-0000-000000000000" />
        </Field>
        <Field label={t('admin.audit.entity')}>
          <Input ltr value={draft.entityType} onChange={(e) => patch({ entityType: e.target.value })} />
        </Field>
        <Field label={t('admin.audit.action')}>
          <Input ltr value={draft.action} onChange={(e) => patch({ action: e.target.value })} />
        </Field>
        <Field label={t('admin.audit.from')}>
          <Input type="date" ltr value={draft.from} onChange={(e) => patch({ from: e.target.value })} />
        </Field>
        <Field label={t('admin.audit.to')} error={formError && formError === t('admin.audit.rangeInvalid') ? formError : undefined}>
          <Input type="date" ltr value={draft.to} onChange={(e) => patch({ to: e.target.value })} />
        </Field>
        <div className="flex items-end gap-2">
          <Button type="submit" variant="secondary">
            {t('admin.audit.apply')}
          </Button>
          <Button
            variant="tertiary"
            onClick={() => {
              setDraft(empty);
              setFilters(empty);
              setFormError(null);
            }}
          >
            {t('admin.audit.clear')}
          </Button>
        </div>
      </form>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('admin.audit.empty')}>
              <thead>
                <tr>
                  <Th>{t('admin.audit.when')}</Th>
                  <Th>{t('admin.audit.actor')}</Th>
                  <Th>{t('admin.audit.action')}</Th>
                  <Th>{t('admin.audit.entity')}</Th>
                  <Th>{t('admin.audit.details')}</Th>
                </tr>
              </thead>
              <tbody>
                {data.items.map((a) => (
                  <tr key={a.id}>
                    <Td>{formatDate(a.occurredAt, i18n.language, true)}</Td>
                    <Td ltr>
                      {a.actorRole ?? a.actorType}
                      {a.actorUserId && <div className="text-xs text-fg-tertiary">{a.actorUserId}</div>}
                    </Td>
                    <Td ltr>{a.action}</Td>
                    <Td ltr>
                      {a.entityType}
                      <div className="text-xs text-fg-tertiary">{a.entityId}</div>
                    </Td>
                    <Td>
                      {a.reason && <p>{a.reason}</p>}
                      {(a.before !== undefined || a.after !== undefined) && (
                        <details>
                          <summary className="cursor-pointer text-link">{t('admin.audit.changes')}</summary>
                          <div dir="ltr" className="mt-1 max-w-md break-all text-xs">
                            <div>
                              {t('admin.audit.before')}: {show(a.before)}
                            </div>
                            <div>
                              {t('admin.audit.after')}: {show(a.after)}
                            </div>
                          </div>
                        </details>
                      )}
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
