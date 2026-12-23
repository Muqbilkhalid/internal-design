import { useTranslation } from 'react-i18next';
import { Card } from '../../../shared/ui';
import { formatNumber } from '../../../shared/lib/i18n';
import { Table, Td, Th } from '../ui';
import type { Candidate } from '../../projects/api/workflowApi';

/** Candidate freelancers for a service, as `GET /admin/services/{id}/candidates` returns them. */
export function CandidatesTable({ candidates }: { candidates: Candidate[] }) {
  const { t } = useTranslation();
  return (
    <Card className="p-4">
      <h2 className="mb-1 font-semibold">{t('adminSvc.candidates.title')}</h2>
      <p className="mb-3 text-sm text-fg-secondary">{t('adminSvc.candidates.lead')}</p>
      <Table isEmpty={candidates.length === 0} empty={t('adminSvc.candidates.empty')}>
        <thead>
          <tr>
            <Th>{t('adminSvc.candidates.name')}</Th>
            <Th>{t('adminSvc.candidates.roles')}</Th>
            <Th>{t('adminSvc.candidates.workload')}</Th>
            <Th>{t('adminSvc.candidates.offers')}</Th>
            <Th>{t('adminSvc.candidates.rating')}</Th>
            <Th>{t('adminSvc.candidates.city')}</Th>
            <Th>{t('adminSvc.candidates.declines')}</Th>
          </tr>
        </thead>
        <tbody>
          {candidates.map((c) => (
            <tr key={c.id}>
              <Td>
                {c.displayName}
                {c.isCurrent && (
                  <span className="ms-2 rounded-full bg-tone-info-bg px-2 py-0.5 text-xs text-tone-info-fg">{t('adminSvc.candidates.current')}</span>
                )}
              </Td>
              <Td>{c.workRoles.map((r) => t(`admin.workRole.${r}`, { defaultValue: r })).join(' · ')}</Td>
              <Td>{formatNumber(Number(c.openWorkload))}</Td>
              <Td>{formatNumber(Number(c.pendingOffers))}</Td>
              <Td>
                {c.avgRating == null
                  ? t('adminSvc.candidates.noRating')
                  : t('adminSvc.candidates.ratingValue', { avg: Number(c.avgRating).toFixed(1), count: formatNumber(Number(c.ratingsCount)) })}
              </Td>
              <Td>{c.coversCity ? t('adminSvc.candidates.covers') : <span className="text-tone-warning-fg">{t('adminSvc.candidates.outside')}</span>}</Td>
              <Td>{formatNumber(Number(c.pastDeclines))}</Td>
            </tr>
          ))}
        </tbody>
      </Table>
    </Card>
  );
}
