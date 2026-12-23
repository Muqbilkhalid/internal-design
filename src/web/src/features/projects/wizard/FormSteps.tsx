import type { TextareaHTMLAttributes } from 'react';
import { useTranslation } from 'react-i18next';
import { Plus, Trash2 } from 'lucide-react';
import clsx from 'clsx';
import { Alert, Button, Field, Input } from '../../../shared/ui';
import { Select } from '../../admin/ui';
import type { PublicLookup, WizardChoices } from '../api/projectsApi';
import { toLanguage } from '../../../shared/lib/i18n';
import type { FormErrors, SpaceRow, WizardForm } from './model';

export interface StepProps {
  form: WizardForm;
  setForm: (f: WizardForm) => void;
  errors: FormErrors;
  choices: WizardChoices;
}

export function Textarea({ invalid, className, ...rest }: TextareaHTMLAttributes<HTMLTextAreaElement> & { invalid?: boolean }) {
  return (
    <textarea
      dir="auto"
      aria-invalid={invalid || undefined}
      className={clsx('min-h-24 w-full rounded-md border bg-surface px-3 py-2 text-base focus:outline-2 focus:outline-focus', invalid ? 'border-error' : 'border-line-strong', className)}
      {...rest}
    />
  );
}

export const lookupName = (l: PublicLookup, lng: string): string => (toLanguage(lng) === 'ar' ? l.nameAr : l.nameEn);

function useMsg(errors: FormErrors) {
  const { t } = useTranslation();
  return (field: string): string | undefined => (errors[field] ? t(`wizard.validation.${errors[field]}`, { defaultValue: errors[field] }) : undefined);
}

export function PropertyStep({ form, setForm, errors, choices }: StepProps) {
  const { t, i18n } = useTranslation();
  const msg = useMsg(errors);
  const set = (p: Partial<WizardForm>) => setForm({ ...form, ...p });
  return (
    <div className="flex flex-col gap-4">
      <Field label={`${t('wizard.property.title')} *`} error={msg('title')}>
        <Input dir="auto" value={form.title} maxLength={150} onChange={(e) => set({ title: e.target.value })} />
      </Field>
      <Field label={`${t('wizard.property.propertyType')} *`} error={msg('propertyTypeId')}>
        <Select value={form.propertyTypeId} onChange={(e) => set({ propertyTypeId: e.target.value })}>
          <option value="">{t('wizard.property.choose')}</option>
          {choices.propertyTypes.map((p) => <option key={p.id} value={p.id}>{lookupName(p, i18n.language)}</option>)}
        </Select>
      </Field>
      <Field label={`${t('wizard.property.city')} *`} error={msg('cityId')}>
        <Select value={form.cityId} onChange={(e) => set({ cityId: e.target.value })}>
          <option value="">{t('wizard.property.choose')}</option>
          {choices.cities.map((c) => <option key={c.id} value={c.id}>{lookupName(c, i18n.language)}</option>)}
        </Select>
      </Field>
      <Field label={t('wizard.property.district')} error={msg('district')}>
        <Input dir="auto" value={form.district} onChange={(e) => set({ district: e.target.value })} />
      </Field>
      <Field label={t('wizard.property.address')} helper={t('wizard.property.addressHint')} error={msg('addressText')}>
        <Input dir="auto" value={form.addressText} onChange={(e) => set({ addressText: e.target.value })} />
      </Field>
    </div>
  );
}

export function SpacesStep({ form, setForm, errors, choices }: StepProps) {
  const { t, i18n } = useTranslation();
  const msg = useMsg(errors);
  const set = (p: Partial<WizardForm>) => setForm({ ...form, ...p });
  const row = (i: number, p: Partial<SpaceRow>) => set({ spaces: form.spaces.map((s, j) => (j === i ? { ...s, ...p } : s)) });
  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label={`${t('wizard.spaces.totalArea')} *`} error={msg('totalAreaM2')}>
          <Input type="number" inputMode="decimal" min={0} value={form.totalAreaM2} onChange={(e) => set({ totalAreaM2: e.target.value })} />
        </Field>
        <Field label={t('wizard.spaces.floors')} error={msg('floors')}>
          <Input type="number" inputMode="numeric" min={1} max={200} value={form.floors} onChange={(e) => set({ floors: e.target.value })} />
        </Field>
      </div>
      <h3 className="font-medium">{t('wizard.spaces.list')}</h3>
      {form.spaces.length === 0 && <p className="text-sm text-fg-secondary">{t('wizard.spaces.none')}</p>}
      {form.spaces.map((s, i) => (
        <div key={i} className="grid items-end gap-2 rounded-lg border border-line p-3 sm:grid-cols-[2fr_1fr_1fr_auto]">
          <Field label={t('wizard.spaces.type')} error={msg(`spaces.${i}.spaceTypeId`)}>
            <Select value={s.spaceTypeId} onChange={(e) => row(i, { spaceTypeId: e.target.value })}>
              <option value="">{t('wizard.property.choose')}</option>
              {choices.spaceTypes.map((c) => <option key={c.id} value={c.id}>{lookupName(c, i18n.language)}</option>)}
            </Select>
          </Field>
          <Field label={t('wizard.spaces.count')} error={msg(`spaces.${i}.count`)}>
            <Input type="number" min={1} max={100} value={s.count} onChange={(e) => row(i, { count: e.target.value })} />
          </Field>
          <Field label={t('wizard.spaces.area')} error={msg(`spaces.${i}.areaM2`)}>
            <Input type="number" min={0} value={s.areaM2} onChange={(e) => row(i, { areaM2: e.target.value })} />
          </Field>
          <Button type="button" variant="tertiary" aria-label={t('wizard.spaces.remove')} onClick={() => set({ spaces: form.spaces.filter((_, j) => j !== i) })}>
            <Trash2 size={18} aria-hidden="true" />
          </Button>
        </div>
      ))}
      <div>
        <Button type="button" variant="secondary" icon={<Plus size={18} aria-hidden="true" />} onClick={() => set({ spaces: [...form.spaces, { spaceTypeId: '', count: '1', areaM2: '', notes: '' }] })}>
          {t('wizard.spaces.add')}
        </Button>
      </div>
    </div>
  );
}

export function NeedsStep({ form, setForm, errors, choices }: StepProps) {
  const { t, i18n } = useTranslation();
  const msg = useMsg(errors);
  const set = (p: Partial<WizardForm>) => setForm({ ...form, ...p });
  const toggle = (id: string) => set({ styleIds: form.styleIds.includes(id) ? form.styleIds.filter((x) => x !== id) : [...form.styleIds, id] });
  return (
    <div className="flex flex-col gap-4">
      <Field label={`${t('wizard.needs.requirements')} *`} helper={t('wizard.needs.requirementsHint')} error={msg('requirements')}>
        <Textarea value={form.requirements} onChange={(e) => set({ requirements: e.target.value })} />
      </Field>
      <fieldset>
        <legend className="mb-1 text-sm font-medium">{t('wizard.needs.styles')}</legend>
        <div className="flex flex-wrap gap-2">
          {choices.styles.map((s) => {
            const on = form.styleIds.includes(s.id);
            return (
              <button
                key={s.id}
                type="button"
                aria-pressed={on}
                onClick={() => toggle(s.id)}
                className={clsx('rounded-full border px-3 py-1 text-sm', on ? 'border-primary bg-selected text-primary' : 'border-line-strong text-fg-secondary hover:bg-subtle')}
              >
                {lookupName(s, i18n.language)}
              </button>
            );
          })}
        </div>
      </fieldset>
      <Field label={t('wizard.needs.styleNotes')} error={msg('styleNotes')}>
        <Textarea value={form.styleNotes} onChange={(e) => set({ styleNotes: e.target.value })} />
      </Field>
      <Field label={t('wizard.needs.productNotes')} error={msg('productNotes')}>
        <Textarea value={form.productNotes} onChange={(e) => set({ productNotes: e.target.value })} />
      </Field>
    </div>
  );
}

export function BudgetStep({ form, setForm, errors }: StepProps) {
  const { t } = useTranslation();
  const msg = useMsg(errors);
  const set = (p: Partial<WizardForm>) => setForm({ ...form, ...p });
  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label={t('wizard.budget.from')} error={msg('budgetFromSar')}>
          <Input type="number" min={0} value={form.budgetFrom} onChange={(e) => set({ budgetFrom: e.target.value })} />
        </Field>
        <Field label={t('wizard.budget.to')} error={msg('budgetToSar')}>
          <Input type="number" min={0} value={form.budgetTo} onChange={(e) => set({ budgetTo: e.target.value })} />
        </Field>
      </div>
      <Field label={t('wizard.budget.date')} error={msg('expectedCompletionDate')}>
        <Input type="date" value={form.expectedDate} onChange={(e) => set({ expectedDate: e.target.value })} />
      </Field>
      <Alert variant="info">{t('wizard.budget.info')}</Alert>
    </div>
  );
}
