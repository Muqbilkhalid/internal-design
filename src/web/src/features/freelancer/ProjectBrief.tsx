import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Button, Card } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { describeProblem } from '../../shared/lib/apiProblem';
import { formatNumber, toLanguage } from '../../shared/lib/i18n';
import { formatDate } from '../admin/ui';
import type { ProjectDetail, ReferenceItem, WizardChoices } from '../projects/api/projectsApi';
import { getFileLink } from './api';

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <>
      <dt className="text-fg-secondary">{label}</dt>
      <dd>{children}</dd>
    </>
  );
}

function Reference({ r }: { r: ReferenceItem }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const label = r.title || r.fileName || r.url || '';
  async function download() {
    if (!r.fileId) return;
    setBusy(true);
    try {
      const link = await getFileLink(r.fileId);
      window.open(link.url, '_blank', 'noopener');
    } catch (e) {
      toast.show(describeProblem(e, t).message, 'error');
    } finally {
      setBusy(false);
    }
  }
  return (
    <li className="flex flex-wrap items-center justify-between gap-2 py-1">
      <span dir="auto">{label}</span>
      {r.fileId ? (
        <Button variant="tertiary" size="sm" loading={busy} onClick={() => void download()}>
          {t('freelancer.brief.download')}
        </Button>
      ) : r.url && /^https?:\/\//i.test(r.url) ? (
        <a className="text-primary underline" href={r.url} target="_blank" rel="noopener noreferrer">
          {t('freelancer.brief.openLink')}
        </a>
      ) : null}
    </li>
  );
}

/** The read-only project brief for a freelancer. The address shows only when the API sends it (after acceptance). */
export function ProjectBrief({ p, choices }: { p: ProjectDetail; choices: WizardChoices }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const sep = lng === 'ar' ? '، ' : ', ';
  const nm = (x?: { nameAr: string; nameEn: string }) => (x ? (lng === 'ar' ? x.nameAr : x.nameEn) : '—');
  const num = (v: number | string | null) => (v == null ? null : formatNumber(Number(v)));
  const from = num(p.budgetFromSar);
  const to = num(p.budgetToSar);
  const text = (v: string | null) => (v ? <span dir="auto" className="whitespace-pre-wrap">{v}</span> : '—');
  const styles = p.styleIds.map((id) => nm(choices.styles.find((s) => s.id === id))).join(sep) || '—';
  const spaces = p.spaces.map((s) => `${nm(choices.spaceTypes.find((x) => x.id === s.spaceTypeId))} × ${formatNumber(Number(s.count))}`).join(sep) || '—';
  return (
    <Card className="p-4">
      <h2 className="mb-2 font-semibold">{t('freelancer.brief.title')}</h2>
      <dl className="grid grid-cols-[max-content_1fr] gap-x-4 gap-y-1 text-sm">
        <Row label={t('detail.propertyType')}>{nm(choices.propertyTypes.find((x) => x.id === p.propertyTypeId))}</Row>
        <Row label={t('detail.city')}>{lng === 'ar' ? p.cityNameAr : p.cityNameEn}</Row>
        <Row label={t('detail.district')}>{text(p.district)}</Row>
        <Row label={t('detail.address')}>{p.addressText ? text(p.addressText) : <span className="text-fg-secondary">{t('freelancer.brief.addressHidden')}</span>}</Row>
        <Row label={t('detail.area')}>{p.totalAreaM2 == null ? '—' : t('detail.areaValue', { value: formatNumber(Number(p.totalAreaM2)) })}</Row>
        <Row label={t('detail.floors')}>{p.floors == null ? '—' : formatNumber(Number(p.floors))}</Row>
        <Row label={t('detail.budget')}>{from || to ? `${from ?? '—'} – ${to ?? '—'} ${t('detail.sar')}` : '—'}</Row>
        <Row label={t('freelancer.brief.expected')}>{formatDate(p.expectedCompletionDate, lng)}</Row>
        <Row label={t('detail.styles')}>{styles}</Row>
        <Row label={t('detail.spaces')}>{spaces}</Row>
        <Row label={t('detail.requirements')}>{text(p.requirements)}</Row>
        <Row label={t('detail.styleNotes')}>{text(p.styleNotes)}</Row>
        <Row label={t('detail.productNotes')}>{text(p.productNotes)}</Row>
      </dl>
      <h3 className="mt-3 text-sm font-semibold">{t('detail.references')} ({formatNumber(p.references.length)})</h3>
      {p.references.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t('detail.noReferences')}</p>
      ) : (
        <ul className="divide-y divide-line text-sm">
          {p.references.map((r) => (
            <Reference key={r.id} r={r} />
          ))}
        </ul>
      )}
    </Card>
  );
}
