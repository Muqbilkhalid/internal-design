import { useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { errorMessage, fieldMessages } from '../../shared/lib/errors';
import { LOOKUP_TYPES, listCatalog, listLookups, saveCatalog, saveLookup, setCatalogActive, setLookupActive } from './adminService';
import type { CatalogService, Lookup, LookupType } from './adminService';
import { LoadState, Modal, PageHeader, Select, SelectField, StatusBadge, Table, Td, Th, useLoad } from './ui';

const REQUIREMENTS = ['None', 'Required', 'Optional'] as const;
/** The first letter of a catalog code fixes the type: D = design, I = implementation. */
export const typeOfCode = (code: string): 'Design' | 'Implementation' | null =>
  /^D-\d{2,3}$/.test(code) ? 'Design' : /^I-\d{2,3}$/.test(code) ? 'Implementation' : null; // same rule as the API

interface Draft {
  code: string;
  nameAr: string;
  nameEn: string;
  descriptionAr: string;
  descriptionEn: string;
  designRequirement: string;
  displayOrder: string;
}

function CatalogDialog({ item, onClose, onDone }: { item: CatalogService | null; onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const [d, setD] = useState<Draft>({
    code: item?.code ?? '',
    nameAr: item?.nameAr ?? '',
    nameEn: item?.nameEn ?? '',
    descriptionAr: item?.descriptionAr ?? '',
    descriptionEn: item?.descriptionEn ?? '',
    designRequirement: item?.designRequirement ?? 'None',
    displayOrder: String(item?.displayOrder ?? 0),
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const type = item ? item.type : typeOfCode(d.code.trim().toUpperCase());

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    const e: Record<string, string> = {};
    const code = d.code.trim().toUpperCase();
    if (!item && !typeOfCode(code)) e.code = t('admin.catalog.codeInvalid');
    if (!d.nameAr.trim()) e.nameAr = t('fieldErrors.required');
    if (!d.nameEn.trim()) e.nameEn = t('fieldErrors.required');
    if (!/^\d{1,5}$/.test(d.displayOrder.trim())) e.displayOrder = t('fieldErrors.invalid');
    setErrors(e);
    setFormError(null);
    if (Object.keys(e).length > 0) return;
    setBusy(true);
    try {
      await saveCatalog(item?.id ?? null, {
        code: item?.code ?? code,
        nameAr: d.nameAr.trim(),
        nameEn: d.nameEn.trim(),
        descriptionAr: d.descriptionAr.trim() || null,
        descriptionEn: d.descriptionEn.trim() || null,
        type,
        designRequirement: type === 'Design' ? 'None' : d.designRequirement,
        displayOrder: Number(d.displayOrder),
      });
      onDone();
      onClose();
    } catch (err) {
      const placed = fieldMessages(err, t, ['code', 'nameAr', 'nameEn', 'displayOrder']);
      if (placed) setErrors(placed);
      else setFormError(errorMessage(err, t));
      setBusy(false);
    }
  }

  return (
    <Modal title={item ? t('admin.catalog.edit') : t('admin.catalog.add')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-3">
        {formError && <Alert variant="error">{formError}</Alert>}
        {item?.inUse && <Alert variant="info">{t('admin.catalog.inUse')}</Alert>}
        <Field label={t('admin.code')} error={errors.code} helper={item ? t('admin.codeFixed') : t('admin.catalog.codeHelp')}>
          <Input ltr value={d.code} readOnly={Boolean(item)} onChange={(e) => setD({ ...d, code: e.target.value })} placeholder="D-01" />
        </Field>
        <p className="text-sm text-fg-secondary">
          {t('admin.catalog.type')}: {type ? t(`admin.catalog.types.${type}`) : '—'}
        </p>
        <Field label={t('admin.nameAr')} error={errors.nameAr}>
          <Input dir="rtl" value={d.nameAr} onChange={(e) => setD({ ...d, nameAr: e.target.value })} />
        </Field>
        <Field label={t('admin.nameEn')} error={errors.nameEn}>
          <Input dir="ltr" value={d.nameEn} onChange={(e) => setD({ ...d, nameEn: e.target.value })} />
        </Field>
        <Field label={t('admin.descriptionAr')}>
          <Input dir="rtl" value={d.descriptionAr} onChange={(e) => setD({ ...d, descriptionAr: e.target.value })} />
        </Field>
        <Field label={t('admin.descriptionEn')}>
          <Input dir="ltr" value={d.descriptionEn} onChange={(e) => setD({ ...d, descriptionEn: e.target.value })} />
        </Field>
        {type === 'Implementation' && (
          <Field label={t('admin.catalog.designRequirement')}>
            <Select value={d.designRequirement} onChange={(e) => setD({ ...d, designRequirement: e.target.value })}>
              {REQUIREMENTS.map((r) => (
                <option key={r} value={r}>
                  {t(`admin.catalog.requirement.${r}`)}
                </option>
              ))}
            </Select>
          </Field>
        )}
        <Field label={t('admin.displayOrder')} error={errors.displayOrder}>
          <Input inputMode="numeric" ltr value={d.displayOrder} onChange={(e) => setD({ ...d, displayOrder: e.target.value })} />
        </Field>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('account.cancel')}
          </Button>
          <Button type="submit" loading={busy}>
            {t('account.profile.save')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

/** Shows the result of a quick action (stop / reactivate) next to the table. */
function useQuick(reload: () => void) {
  const { t } = useTranslation();
  const [error, setError] = useState<string | null>(null);
  const run = async (job: () => Promise<unknown>) => {
    setError(null);
    try {
      await job();
      reload();
    } catch (e) {
      setError(errorMessage(e, t));
    }
  };
  return { error, run };
}

/** /admin/catalog: the 16 services; names in both languages, code fixed after creation. */
export function CatalogPage() {
  const { t } = useTranslation();
  const [type, setType] = useState('');
  const [editing, setEditing] = useState<CatalogService | null | 'new'>(null);
  const { data, error, loading, reload } = useLoad(() => listCatalog(type), `catalog:${type}`);
  const quick = useQuick(reload);
  return (
    <div>
      <PageHeader title={t('admin.catalog.title')} actions={<Button onClick={() => setEditing('new')}>{t('admin.catalog.add')}</Button>} />
      <div className="mb-4 max-w-xs">
        <SelectField label={t('admin.catalog.type')} value={type} onChange={(e) => setType(e.target.value)}>
          <option value="">{t('admin.all')}</option>
          <option value="Design">{t('admin.catalog.types.Design')}</option>
          <option value="Implementation">{t('admin.catalog.types.Implementation')}</option>
        </SelectField>
      </div>
      {quick.error && <Alert variant="error">{quick.error}</Alert>}
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <Table isEmpty={data.items.length === 0} empty={t('admin.catalog.empty')}>
            <thead>
              <tr>
                <Th>{t('admin.code')}</Th>
                <Th>{t('admin.nameAr')}</Th>
                <Th>{t('admin.nameEn')}</Th>
                <Th>{t('admin.catalog.type')}</Th>
                <Th>{t('admin.statusLabel')}</Th>
                <Th />
              </tr>
            </thead>
            <tbody>
              {data.items.map((s) => (
                <tr key={s.id}>
                  <Td ltr>{s.code}</Td>
                  <Td>{s.nameAr}</Td>
                  <Td ltr>{s.nameEn}</Td>
                  <Td>{t(`admin.catalog.types.${s.type}`, { defaultValue: s.type })}</Td>
                  <Td>
                    <StatusBadge status={s.isActive ? 'ACTIVE' : 'INACTIVE'} />
                  </Td>
                  <Td>
                    <div className="flex gap-1">
                      <Button size="sm" variant="secondary" onClick={() => setEditing(s)}>
                        {t('admin.edit')}
                      </Button>
                      <Button size="sm" variant="secondary" onClick={() => void quick.run(() => setCatalogActive(s.id, !s.isActive))}>
                        {s.isActive ? t('admin.catalog.stop') : t('admin.reactivate')}
                      </Button>
                    </div>
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </LoadState>
      {editing && <CatalogDialog item={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={reload} />}
    </div>
  );
}

function LookupDialog({ type, item, onClose, onDone }: { type: LookupType; item: Lookup | null; onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const [d, setD] = useState({ code: item?.code ?? '', nameAr: item?.nameAr ?? '', nameEn: item?.nameEn ?? '', displayOrder: String(item?.displayOrder ?? 0) });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    const e: Record<string, string> = {};
    if (!item && !/^[a-z0-9][a-z0-9_-]{0,49}$/i.test(d.code.trim())) e.code = t('admin.lookups.codeInvalid');
    if (!d.nameAr.trim()) e.nameAr = t('fieldErrors.required');
    if (!d.nameEn.trim()) e.nameEn = t('fieldErrors.required');
    if (!/^\d{1,5}$/.test(d.displayOrder.trim())) e.displayOrder = t('fieldErrors.invalid');
    setErrors(e);
    setFormError(null);
    if (Object.keys(e).length > 0) return;
    setBusy(true);
    try {
      await saveLookup(type, item?.id ?? null, {
        code: item?.code ?? d.code.trim(),
        nameAr: d.nameAr.trim(),
        nameEn: d.nameEn.trim(),
        displayOrder: Number(d.displayOrder),
      });
      onDone();
      onClose();
    } catch (err) {
      const placed = fieldMessages(err, t, ['code', 'nameAr', 'nameEn', 'displayOrder']);
      if (placed) setErrors(placed);
      else setFormError(errorMessage(err, t));
      setBusy(false);
    }
  }

  return (
    <Modal title={item ? t('admin.lookups.edit') : t('admin.lookups.add')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-3">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('admin.code')} error={errors.code} helper={item ? t('admin.codeFixed') : undefined}>
          <Input ltr value={d.code} readOnly={Boolean(item)} onChange={(e) => setD({ ...d, code: e.target.value })} />
        </Field>
        <Field label={t('admin.nameAr')} error={errors.nameAr}>
          <Input dir="rtl" value={d.nameAr} onChange={(e) => setD({ ...d, nameAr: e.target.value })} />
        </Field>
        <Field label={t('admin.nameEn')} error={errors.nameEn}>
          <Input dir="ltr" value={d.nameEn} onChange={(e) => setD({ ...d, nameEn: e.target.value })} />
        </Field>
        <Field label={t('admin.displayOrder')} error={errors.displayOrder}>
          <Input inputMode="numeric" ltr value={d.displayOrder} onChange={(e) => setD({ ...d, displayOrder: e.target.value })} />
        </Field>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('account.cancel')}
          </Button>
          <Button type="submit" loading={busy}>
            {t('account.profile.save')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

/** /admin/lookups: property types, styles, space types and cities. */
export function LookupsPage() {
  const { t } = useTranslation();
  const [type, setType] = useState<LookupType>('property-types');
  const [editing, setEditing] = useState<Lookup | null | 'new'>(null);
  const { data, error, loading, reload } = useLoad(() => listLookups(type), `lookups:${type}`);
  const quick = useQuick(reload);
  return (
    <div>
      <PageHeader title={t('admin.lookups.title')} actions={<Button onClick={() => setEditing('new')}>{t('admin.lookups.add')}</Button>} />
      <div className="mb-4 max-w-xs">
        <SelectField label={t('admin.lookups.type')} value={type} onChange={(e) => setType(e.target.value as LookupType)}>
          {LOOKUP_TYPES.map((x) => (
            <option key={x} value={x}>
              {t(`admin.lookups.types.${x}`)}
            </option>
          ))}
        </SelectField>
      </div>
      {quick.error && <Alert variant="error">{quick.error}</Alert>}
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <Table isEmpty={data.items.length === 0} empty={t('admin.lookups.empty')}>
            <thead>
              <tr>
                <Th>{t('admin.code')}</Th>
                <Th>{t('admin.nameAr')}</Th>
                <Th>{t('admin.nameEn')}</Th>
                <Th>{t('admin.statusLabel')}</Th>
                <Th />
              </tr>
            </thead>
            <tbody>
              {data.items.map((l) => (
                <tr key={l.id}>
                  <Td ltr>{l.code}</Td>
                  <Td>{l.nameAr}</Td>
                  <Td ltr>{l.nameEn}</Td>
                  <Td>
                    <StatusBadge status={l.isActive ? 'ACTIVE' : 'INACTIVE'} />
                  </Td>
                  <Td>
                    <div className="flex gap-1">
                      <Button size="sm" variant="secondary" onClick={() => setEditing(l)}>
                        {t('admin.edit')}
                      </Button>
                      <Button size="sm" variant="secondary" onClick={() => void quick.run(() => setLookupActive(type, l.id, !l.isActive))}>
                        {l.isActive ? t('admin.deactivate') : t('admin.reactivate')}
                      </Button>
                    </div>
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </LoadState>
      {editing && <LookupDialog key={type} type={type} item={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={reload} />}
    </div>
  );
}
