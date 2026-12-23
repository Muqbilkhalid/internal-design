import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Button, Field, Input } from '../../shared/ui';
import { toLanguage } from '../../shared/lib/i18n';
import { SelectField } from '../admin/ui';
import { loadWizardChoices } from '../projects/api/projectsApi';
import type { PublicLookup, PublicService } from '../projects/api/projectsApi';
import type { UrlFilters } from './useUrlFilters';

export type FilterField = 'type' | 'city' | 'service' | 'freelancer' | 'dates' | 'unread' | 'revisionLimit';
/** URL keys the bar writes (used to show "Clear filters"). */
const KEYS: Record<FilterField, string[]> = {
  type: ['type'],
  city: ['city'],
  service: ['service'],
  freelancer: ['freelancer'],
  dates: ['from', 'to'],
  unread: ['unread'],
  revisionLimit: ['revisionLimit'],
};

interface Choice {
  id: string;
  name: string;
}
interface Options {
  cities: PublicLookup[];
  services: PublicService[];
  freelancers: Choice[];
}

/** Active freelancers for the admin's filter (first 100). */
async function loadFreelancerChoices(): Promise<Choice[]> {
  const r = unwrap(await api.GET('/api/v1/admin/freelancers', { params: { query: { status: 'ACTIVE', page: 1, pageSize: 100 } } }));
  return r.items.map((f) => ({ id: f.id, name: f.fullName }));
}

/**
 * Filters of a list, written to the URL: type, city, service, freelancer (admin), updated from/to, unread chats, revision limit.
 * Status and the search box belong to the page (tabs / its own form).
 */
export function FilterBar({ f, fields, label }: { f: UrlFilters; fields: FilterField[]; label: string }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const [opts, setOpts] = useState<Options>({ cities: [], services: [], freelancers: [] });
  const needsChoices = fields.includes('city') || fields.includes('service');
  const needsFreelancers = fields.includes('freelancer');
  useEffect(() => {
    let live = true;
    if (needsChoices)
      loadWizardChoices().then(
        (c) => live && setOpts((o) => ({ ...o, cities: c.cities, services: c.services })),
        () => undefined,
      );
    if (needsFreelancers)
      loadFreelancerChoices().then(
        (fr) => live && setOpts((o) => ({ ...o, freelancers: fr })),
        () => undefined,
      );
    return () => {
      live = false;
    };
  }, [needsChoices, needsFreelancers]);
  const name = (x: { nameAr: string; nameEn: string }) => (lng === 'ar' ? x.nameAr : x.nameEn);
  const active = fields.some((k) => KEYS[k].some((key) => f.get(key)));
  const on = (k: FilterField) => fields.includes(k);
  const svcStatus = f.get('serviceStatus');

  return (
    <fieldset className="mb-3 grid gap-3 md:grid-cols-4" aria-label={label}>
      {on('type') && (
        <SelectField label={t('filters.type')} value={f.get('type')} onChange={(e) => f.set({ type: e.target.value })}>
          <option value="">{t('filters.any')}</option>
          <option value="DESIGN">{t('filters.design')}</option>
          <option value="IMPLEMENTATION">{t('filters.implementation')}</option>
        </SelectField>
      )}
      {on('service') && (
        <SelectField label={t('filters.service')} value={f.get('service')} onChange={(e) => f.set({ service: e.target.value })}>
          <option value="">{t('filters.any')}</option>
          {opts.services.map((s) => (
            <option key={s.id} value={s.id}>
              {name(s)}
            </option>
          ))}
        </SelectField>
      )}
      {on('city') && (
        <SelectField label={t('filters.city')} value={f.get('city')} onChange={(e) => f.set({ city: e.target.value })}>
          <option value="">{t('filters.any')}</option>
          {opts.cities.map((c) => (
            <option key={c.id} value={c.id}>
              {name(c)}
            </option>
          ))}
        </SelectField>
      )}
      {on('freelancer') && (
        <SelectField label={t('filters.freelancer')} value={f.get('freelancer')} onChange={(e) => f.set({ freelancer: e.target.value })}>
          <option value="">{t('filters.any')}</option>
          {opts.freelancers.map((x) => (
            <option key={x.id} value={x.id}>
              {x.name}
            </option>
          ))}
        </SelectField>
      )}
      {on('dates') && (
        <>
          <Field label={t('filters.updatedFrom')}>
            <Input type="date" value={f.get('from')} max={f.get('to') || undefined} onChange={(e) => f.set({ from: e.target.value })} />
          </Field>
          <Field label={t('filters.updatedTo')}>
            <Input type="date" value={f.get('to')} min={f.get('from') || undefined} onChange={(e) => f.set({ to: e.target.value })} />
          </Field>
        </>
      )}
      {on('unread') && (
        <label className="flex items-end gap-2 pb-2 text-sm">
          <input type="checkbox" checked={f.get('unread') === 'true'} onChange={(e) => f.set({ unread: e.target.checked ? 'true' : undefined })} />
          {t('filters.unread')}
        </label>
      )}
      {on('revisionLimit') && (
        <label className="flex items-end gap-2 pb-2 text-sm">
          <input
            type="checkbox"
            checked={f.get('revisionLimit') === 'true'}
            onChange={(e) => f.set({ revisionLimit: e.target.checked ? 'true' : undefined })}
          />
          {t('filters.revisionLimit')}
        </label>
      )}
      {svcStatus && (
        <div className="flex items-end gap-2 pb-2 text-sm" data-testid="service-status-chip">
          <span className="rounded-full bg-selected px-2 py-0.5 text-primary">
            {svcStatus.split(',').map((x) => t(`status.service.${x}`, { defaultValue: x })).join(' / ')}
          </span>
          <button type="button" className="underline" onClick={() => f.set({ serviceStatus: undefined })}>
            {t('filters.removeStatus')}
          </button>
        </div>
      )}
      {active && (
        <div className="flex items-end">
          <Button type="button" variant="tertiary" onClick={() => f.set(Object.fromEntries(fields.flatMap((k) => KEYS[k]).map((k) => [k, undefined])))}>
            {t('filters.clear')}
          </Button>
        </div>
      )}
    </fieldset>
  );
}
