import { useTranslation } from 'react-i18next';
import { Alert, Button, Card } from '../../../shared/ui';
import { useAuth } from '../../auth/AuthContext';
import { toLanguage } from '../../../shared/lib/i18n';
import { formatNumber } from '../../../shared/lib/i18n';
import type { ProjectDetail, WizardChoices } from '../api/projectsApi';
import type { FormErrors, StepKey, WizardForm } from './model';
import { stepOfField } from './model';
import { lookupName } from './FormSteps';

interface Props {
  form: WizardForm;
  project: ProjectDetail;
  choices: WizardChoices;
  errors: FormErrors;
  onEdit: (step: StepKey) => void;
}

/** Step 7: summary per step with Edit, and what happens next for each service. */
export function ReviewStep({ form, project, choices, errors, onEdit }: Props) {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const lng = toLanguage(i18n.language);
  const find = (list: { id: string; nameAr: string; nameEn: string }[], id: string) => {
    const x = list.find((l) => l.id === id);
    return x ? lookupName(x as never, lng) : t('wizard.review.notSet');
  };
  const nameOf = (c: { nameAr: string; nameEn: string }) => (lng === 'ar' ? c.nameAr : c.nameEn);
  const bad = (step: StepKey) => Object.keys(errors).some((k) => stepOfField(k) === step);
  const section = (step: StepKey, lines: string[]) => (
    <Card key={step}>
      <div className="mb-1 flex items-center justify-between">
        <h3 className={bad(step) ? 'font-medium text-error' : 'font-medium'}>{t(`wizard.steps.${step}`)}</h3>
        <Button type="button" variant="tertiary" size="sm" onClick={() => onEdit(step)}>{t('wizard.review.edit')}</Button>
      </div>
      {lines.map((l, i) => <p key={i} dir="auto" className="text-sm text-fg-secondary">{l}</p>)}
    </Card>
  );
  const nz = (v: string) => v.trim() || t('wizard.review.notSet');
  const budget = form.budgetFrom || form.budgetTo
    ? t('wizard.review.budget', { from: form.budgetFrom ? formatNumber(Number(form.budgetFrom)) : '—', to: form.budgetTo ? formatNumber(Number(form.budgetTo)) : '—' })
    : t('wizard.review.notSet');
  const firstStatus = (linked: boolean) => (linked ? 'WAITING_FOR_DESIGN' : 'SUBMITTED');

  return (
    <div className="flex flex-col gap-3">
      {user && user.emailVerified === false && <Alert variant="warning">{t('wizard.review.emailUnverified')}</Alert>}
      {Object.keys(errors).length > 0 && <Alert variant="error">{t('wizard.review.missing')}</Alert>}
      {section('property', [nz(form.title), find(choices.propertyTypes, form.propertyTypeId), find(choices.cities, form.cityId)])}
      {section('spaces', [form.totalAreaM2 ? t('wizard.review.sqm', { value: formatNumber(Number(form.totalAreaM2)) }) : t('wizard.review.notSet'), ...form.spaces.map((s) => `${find(choices.spaceTypes, s.spaceTypeId)} × ${s.count}`)])}
      {section('needs', [nz(form.requirements), t('wizard.review.styles', { count: form.styleIds.length })])}
      {section('budget', [budget, form.expectedDate || t('wizard.review.notSet')])}
      {section('references', [t('wizard.review.references', { count: project.references.filter((r) => r.purpose !== 'CLIENT_DESIGN').length })])}
      {section('services', project.services.map((s) => nameOf(s.catalogService)))}
      <Card>
        <h3 className="mb-1 font-medium">{t('wizard.review.next')}</h3>
        <ul className="text-sm text-fg-secondary">
          {project.services.map((s) => (
            <li key={s.id}>
              {t('wizard.review.firstStatus', { service: nameOf(s.catalogService), status: t(`status.service.${firstStatus(Boolean(s.linkedDesignServiceId))}`) })}
            </li>
          ))}
        </ul>
      </Card>
    </div>
  );
}
