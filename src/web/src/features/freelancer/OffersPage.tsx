import { useState } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { formatDate, LoadState, PageHeader, Pager, Table, Td, Th, useLoad } from '../admin/ui';
import { toLanguage } from '../../shared/lib/i18n';
import { loadWizardChoices } from '../projects/api/projectsApi';
import { getOffers } from '../projects/api/workflowApi';
import { ServiceStatusBadge } from '../projects/components/StatusBadge';
import { PAGE_SIZE } from '../admin/adminService';
import { offerAgeHours, offerIsOld, serviceName, useAge } from './rules';

/** FW-02: offers waiting for the freelancer's answer, oldest first (the API orders them). */
export default function OffersPage() {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const age = useAge();
  const [page, setPage] = useState(1);
  const [now] = useState(() => Date.now());
  const { data: loaded, error, loading, reload } = useLoad(() => Promise.all([getOffers({ page, pageSize: PAGE_SIZE }), loadWizardChoices()]), String(page));
  const data = loaded?.[0];
  const cityName = (id: string | null) => {
    const c = loaded?.[1].cities.find((x) => x.id === id);
    return c ? (lng === 'ar' ? c.nameAr : c.nameEn) : '—';
  };
  return (
    <div>
      <PageHeader title={t('freelancer.offers.title')} />
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('freelancer.offers.empty')}>
              <thead>
                <tr>
                  <Th>{t('freelancer.col.project')}</Th>
                  <Th>{t('freelancer.col.city')}</Th>
                  <Th>{t('freelancer.col.service')}</Th>
                  <Th>{t('freelancer.col.offered')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((s) => (
                  <tr key={s.id}>
                    <Td>
                      <div dir="auto" className="font-medium">{s.projectTitle}</div>
                      <div dir="ltr" className="text-xs text-fg-secondary">{s.reference}</div>
                    </Td>
                    <Td>{cityName(s.cityId)}</Td>
                    <Td>
                      <div className="flex flex-wrap items-center gap-1">
                        <span>{serviceName(s, lng)}</span>
                        {s.isHandoverOffer && <ServiceStatusBadge status="PENDING_ACCEPTANCE" handover />}
                      </div>
                    </Td>
                    <Td>
                      <div>{formatDate(s.offerSentAt ?? s.updatedAt, lng)}</div>
                      <div className="text-xs text-fg-secondary">{age(offerAgeHours(s, now))}</div>
                      {offerIsOld(s, now) && (
                        <span className="mt-1 inline-block rounded-full bg-tone-warning-bg px-2 py-0.5 text-xs font-medium text-tone-warning-fg">
                          {t('freelancer.offers.waiting')}
                        </span>
                      )}
                    </Td>
                    <Td>
                      <Link className="text-primary underline" to={`/freelancer/offers/${s.id}`}>
                        {t('freelancer.offers.view')}
                      </Link>
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
            <Pager page={page} total={data.total} onPage={setPage} />
          </>
        )}
      </LoadState>
    </div>
  );
}
