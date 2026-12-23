import { useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { describeProblem } from '../../shared/lib/apiProblem';
import { formatNumber } from '../../shared/lib/i18n';
import { LoadState, Modal, PageHeader, Pager, Table, Td, Th, formatDate, useLoad } from './ui';
import { TextArea } from '../projects/detail/TextArea';
import { hideComment, hideReasonProblem, isUuid, listRatings } from './ratingsApi';
import type { Rating } from './ratingsApi';

const PAGE_SIZE = 20;

function HideDialog({ rating, onClose, onDone }: { rating: Rating; onClose: () => void; onDone: (message?: string) => void }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);

  async function submit() {
    if (sending.current) return;
    if (hideReasonProblem(reason)) return setFieldError(t('adminDelivery.ratings.reasonLength'));
    setFieldError(undefined);
    setError(null);
    sending.current = true;
    setBusy(true);
    try {
      await hideComment(rating.id, reason.trim());
      onDone();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind === 'conflict' || p.kind === 'forbidden' || p.kind === 'notFound') return onDone(p.message);
      if (p.kind === 'validation' && p.fields.reason) setFieldError(t('adminDelivery.ratings.reasonLength'));
      else setError(p.message);
      sending.current = false;
      setBusy(false);
    }
  }

  return (
    <Modal title={t('adminDelivery.ratings.hideTitle')} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p className="text-sm text-fg-secondary">{t('adminDelivery.ratings.hideLead')}</p>
        <blockquote dir="auto" className="rounded border border-line bg-subtle p-2 text-sm">{rating.comment}</blockquote>
        <Field label={t('adminDelivery.ratings.hideReason')} helper={t('adminDelivery.ratings.hideReasonHelp')} error={fieldError}>
          <TextArea maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('adminSvc.dialog.close')}
          </Button>
          <Button variant="danger" loading={busy} onClick={() => void submit()}>
            {t('adminDelivery.ratings.hideConfirm')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

const Stars = ({ n, label }: { n: number; label: string }) => (
  <span role="img" aria-label={label} dir="ltr" className="whitespace-nowrap text-tone-warning-fg">
    {'★'.repeat(n)}
    <span className="text-fg-tertiary">{'☆'.repeat(Math.max(0, 5 - n))}</span>
  </span>
);

/** AW-13 /admin/ratings: paged list of ratings (admins only), optional freelancer filter, hide a comment with a reason. */
export default function RatingsPage() {
  const { t, i18n } = useTranslation();
  const toast = useToast();
  const [filter, setFilter] = useState('');
  const [draft, setDraft] = useState('');
  const [page, setPage] = useState(1);
  const [filterError, setFilterError] = useState<string>();
  const [hiding, setHiding] = useState<Rating | null>(null);
  const { data, error, loading, reload } = useLoad(() => listRatings({ freelancerId: filter, page, pageSize: PAGE_SIZE }), `${filter}|${page}`);

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (draft.trim() && !isUuid(draft)) return setFilterError(t('adminDelivery.ratings.filterInvalid'));
    setFilterError(undefined);
    setPage(1);
    setFilter(draft.trim());
  };

  return (
    <div>
      <PageHeader title={t('adminDelivery.ratings.title')} />
      <p className="mb-3 text-sm text-fg-secondary">{t('adminDelivery.ratings.lead')}</p>
      <form onSubmit={submit} role="search" className="mb-4 flex flex-wrap items-end gap-3">
        <Field label={t('adminDelivery.ratings.filterFreelancer')} error={filterError}>
          <Input ltr value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="00000000-0000-0000-0000-000000000000" />
        </Field>
        <Button type="submit" variant="secondary">{t('adminDelivery.ratings.apply')}</Button>
        <Button
          variant="tertiary"
          onClick={() => {
            setDraft('');
            setFilter('');
            setPage(1);
            setFilterError(undefined);
          }}
        >
          {t('adminDelivery.ratings.clear')}
        </Button>
      </form>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('adminDelivery.ratings.empty')}>
              <thead>
                <tr>
                  <Th>{t('adminDelivery.ratings.date')}</Th>
                  <Th>{t('adminDelivery.ratings.freelancer')}</Th>
                  <Th>{t('adminDelivery.ratings.service')}</Th>
                  <Th>{t('adminDelivery.ratings.client')}</Th>
                  <Th>{t('adminDelivery.ratings.stars')}</Th>
                  <Th>{t('adminDelivery.ratings.comment')}</Th>
                  <Th>{t('adminDelivery.ratings.status')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((r) => {
                  const n = Number(r.stars);
                  return (
                    <tr key={r.id}>
                      <Td>{formatDate(r.createdAt, i18n.language)}</Td>
                      <Td>{r.freelancerName ?? '—'}</Td>
                      <Td>
                        <Link className="underline" to={`/admin/services/${r.serviceId}`} dir="ltr">{r.serviceReference}</Link>
                      </Td>
                      <Td ltr>
                        <span className="text-xs">{r.clientId.slice(0, 8)}</span>
                      </Td>
                      <Td>
                        <Stars n={n} label={t('adminDelivery.ratings.starsValue', { n: formatNumber(n) })} />
                      </Td>
                      <Td>
                        {r.commentHidden ? (
                          <span className="text-fg-secondary">—</span>
                        ) : r.comment ? (
                          <p dir="auto" className="max-w-xs whitespace-pre-wrap break-words">{r.comment}</p>
                        ) : (
                          <span className="text-fg-secondary">{t('adminDelivery.ratings.noComment')}</span>
                        )}
                      </Td>
                      <Td>
                        {r.commentHidden ? (
                          <>
                            <span className="rounded-full bg-tone-warning-bg px-2 py-0.5 text-xs text-tone-warning-fg">{t('adminDelivery.ratings.hidden')}</span>
                            {r.commentHiddenReason && <p className="mt-1 text-xs text-fg-secondary">{t('adminDelivery.ratings.hiddenReason', { reason: r.commentHiddenReason })}</p>}
                          </>
                        ) : (
                          t('adminDelivery.ratings.visible')
                        )}
                      </Td>
                      <Td>
                        {!r.commentHidden && r.comment && (
                          <Button variant="danger-outline" size="sm" onClick={() => setHiding(r)}>
                            {t('adminDelivery.ratings.hide')}
                          </Button>
                        )}
                      </Td>
                    </tr>
                  );
                })}
              </tbody>
            </Table>
            <Pager page={page} total={data.total} onPage={setPage} />
          </>
        )}
      </LoadState>
      {hiding && (
        <HideDialog
          rating={hiding}
          onClose={() => setHiding(null)}
          onDone={(message) => {
            setHiding(null);
            if (message) toast.show(`${message} ${t('adminSvc.reloaded')}`, 'error');
            else toast.show(t('adminDelivery.ratings.hideDone'), 'success');
            reload();
          }}
        />
      )}
    </div>
  );
}
