import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { X } from 'lucide-react';
import clsx from 'clsx';
import { Alert, Button, Field, Input } from '../../../shared/ui';
import { useToast } from '../../../shared/ui/Toast';
import { describeProblem, } from '../../../shared/lib/apiProblem';
import { toLanguage } from '../../../shared/lib/i18n';
import { Select } from '../../admin/ui';
import { FileUploader } from '../components/FileUploader';
import { addReference, addService, newIdempotencyKey, removeReference, removeService, updateService } from '../api/projectsApi';
import type { PublicService, ReferenceItem, ServiceSummary } from '../api/projectsApi';

type Mode = 'none' | 'link' | 'own';

/** Services whose design is still undecided: an implementation that needs a design and has no link and no own files. */
export function designProblems(services: ServiceSummary[], catalog: PublicService[], refs: ReferenceItem[]): Record<string, 'linkRequired' | 'ownFilesNeeded'> {
  const out: Record<string, 'linkRequired' | 'ownFilesNeeded'> = {};
  for (const s of services) {
    const c = catalog.find((x) => x.id === s.catalogService.id);
    if (c?.designRequirement !== 'Required') continue;
    const own = refs.some((r) => r.purpose === 'CLIENT_DESIGN' && r.serviceId === s.id);
    if (!s.linkedDesignServiceId && !own) out[s.id] = 'linkRequired';
  }
  return out;
}

interface Props {
  projectId: string;
  catalog: PublicService[];
  services: ServiceSummary[];
  references: ReferenceItem[];
  /** Functional updates, so two quick changes never overwrite each other (UAT-08/09). */
  onServices: (update: (prev: ServiceSummary[]) => ServiceSummary[]) => void;
  onReferences: (update: (prev: ReferenceItem[]) => ReferenceItem[]) => void;
  onBusyChange: (busy: boolean) => void;
  /** Problems to show (set by the page when Next/Submit is blocked). */
  problems: Record<string, string>;
}

/** Step 6: catalog services (design / implementation) and, for implementations, the link to a design or the client's own design. */
export function ServicesStep({ projectId, catalog, services, references, onServices, onReferences, onBusyChange, problems }: Props) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const [modes, setModes] = useState<Record<string, Mode>>({});
  const name = (c: { nameAr: string; nameEn: string }) => (lng === 'ar' ? c.nameAr : c.nameEn);
  const fail = (e: unknown) => toast.show(describeProblem(e, t).message, 'error');
  const replace = (s: ServiceSummary) => onServices((prev) => prev.map((x) => (x.id === s.id ? s : x)));

  const selectedIds = new Set(services.map((s) => s.catalogService.id));
  const designs = services.filter((s) => s.catalogService.type === 'Design');
  const modeOf = (s: ServiceSummary): Mode => {
    if (modes[s.id]) return modes[s.id];
    if (s.linkedDesignServiceId) return 'link';
    return references.some((r) => r.purpose === 'CLIENT_DESIGN' && r.serviceId === s.id) ? 'own' : 'none';
  };

  const toggle = async (c: PublicService) => {
    try {
      const existing = services.find((s) => s.catalogService.id === c.id);
      if (existing) {
        await removeService(projectId, existing.id);
        onServices((prev) => prev.filter((s) => s.id !== existing.id));
        onReferences((prev) => prev.filter((r) => r.serviceId !== existing.id));
      } else {
        const created = await addService(projectId, { catalogServiceId: c.id }, newIdempotencyKey());
        onServices((prev) => [...prev, created]);
      }
    } catch (e) {
      fail(e);
    }
  };
  const link = async (s: ServiceSummary, designId: string | null) => {
    try {
      replace(await updateService(projectId, s.id, { linkedDesignServiceId: designId }));
    } catch (e) {
      fail(e);
    }
  };
  const setMode = (s: ServiceSummary, m: Mode) => {
    setModes({ ...modes, [s.id]: m });
    if (m !== 'link' && s.linkedDesignServiceId) void link(s, null);
  };
  const saveNote = async (s: ServiceSummary, note: string) => {
    if ((s.note ?? '') === note.trim()) return;
    try {
      replace(await updateService(projectId, s.id, { note: note.trim() || null }));
    } catch (e) {
      fail(e);
    }
  };

  const group = (type: string) => (
    <div>
      <h3 className="mb-2 font-medium">{t(type === 'Design' ? 'wizard.services.design' : 'wizard.services.implementation')}</h3>
      <ul className="flex flex-col gap-1">
        {catalog.filter((c) => c.type === type).map((c) => (
          <li key={c.id}>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={selectedIds.has(c.id)} onChange={() => void toggle(c)} />
              <span>{name(c)}</span>
              <span dir="ltr" className="text-xs text-fg-tertiary">{c.code}</span>
              {type !== 'Design' && c.designRequirement !== 'None' && (
                <span className="text-xs text-fg-secondary">«{t(c.designRequirement === 'Required' ? 'wizard.services.requiresDesign' : 'wizard.services.designOptional')}»</span>
              )}
            </label>
          </li>
        ))}
      </ul>
    </div>
  );

  return (
    <div className="flex flex-col gap-4">
      <h2 className="text-lg font-medium">{t('wizard.services.title')}</h2>
      <div className="grid gap-4 md:grid-cols-2">{group('Design')}{group('Implementation')}</div>
      <h3 className="font-medium">{t('wizard.services.selected')}</h3>
      {services.length === 0 && <p className="text-sm text-fg-secondary">{t('wizard.services.none')}</p>}
      {services.map((s) => {
        const c = catalog.find((x) => x.id === s.catalogService.id);
        const req = c?.designRequirement ?? 'None';
        const mode = modeOf(s);
        const own = references.filter((r) => r.purpose === 'CLIENT_DESIGN' && r.serviceId === s.id);
        const problem = problems[s.id];
        return (
          <div key={s.id} className={clsx('rounded-lg border p-3', problem ? 'border-error' : 'border-line')}>
            <div className="mb-2 flex items-center justify-between gap-2">
              <span className="font-medium">
                {name(s.catalogService)} <span dir="ltr" className="text-xs text-fg-tertiary">{s.catalogService.code}</span>
              </span>
              <Button type="button" variant="tertiary" size="sm" aria-label={`${t('wizard.services.remove')}: ${name(s.catalogService)}`} onClick={() => c && void toggle(c)}>
                <X size={16} aria-hidden="true" />
              </Button>
            </div>
            {s.catalogService.type !== 'Design' && req !== 'None' && (
              <fieldset className="mb-2 flex flex-col gap-1 text-sm">
                {req === 'Optional' && (
                  <label className="flex items-center gap-2">
                    <input type="radio" name={`mode-${s.id}`} checked={mode === 'none'} onChange={() => setMode(s, 'none')} /> {t('wizard.services.linkNone')}
                  </label>
                )}
                <label className="flex items-center gap-2">
                  <input type="radio" name={`mode-${s.id}`} checked={mode === 'link'} disabled={designs.length === 0} onChange={() => setMode(s, 'link')} /> {t('wizard.services.linkTo')}
                </label>
                {mode === 'link' && designs.length > 0 && (
                  <Field label={t('wizard.services.pickDesign')}>
                    <Select value={s.linkedDesignServiceId ?? ''} onChange={(e) => void link(s, e.target.value || null)}>
                      <option value="">{t('wizard.property.choose')}</option>
                      {designs.map((d) => <option key={d.id} value={d.id}>{name(d.catalogService)}</option>)}
                    </Select>
                  </Field>
                )}
                {designs.length === 0 && <span className="text-xs text-fg-secondary">{t('wizard.services.noDesignSelected')}</span>}
                <label className="flex items-center gap-2">
                  <input type="radio" name={`mode-${s.id}`} checked={mode === 'own'} onChange={() => setMode(s, 'own')} /> {t('wizard.services.linkOwn')}
                </label>
                {mode === 'own' && (
                  <div className="flex flex-col gap-2">
                    <FileUploader
                      purpose="CLIENT_DESIGN"
                      label={t('wizard.services.ownFiles')}
                      onBusyChange={onBusyChange}
                      onUploaded={async (f) => {
                        const created = await addReference(projectId, { fileId: f.id, serviceId: s.id });
                        onReferences((prev) => [...prev, created]);
                      }}
                    />
                    <ul className="text-xs">
                      {own.map((r) => (
                        <li key={r.id} className="flex items-center justify-between">
                          <span dir="ltr">{r.fileName ?? r.title}</span>
                          <Button type="button" variant="tertiary" size="sm" onClick={() => void removeReference(projectId, r.id).then(() => onReferences((prev) => prev.filter((x) => x.id !== r.id)), fail)}>
                            {t('wizard.references.remove')}
                          </Button>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
                {req === 'Required' && <Alert variant="info">{t('wizard.services.waits')}</Alert>}
              </fieldset>
            )}
            {problem && <p role="alert" className="mb-2 text-sm text-error">{t(`wizard.services.${problem}`, { defaultValue: problem })}</p>}
            <Field label={t('wizard.services.note')}>
              <Input dir="auto" defaultValue={s.note ?? ''} maxLength={500} onBlur={(e) => void saveNote(s, e.target.value)} />
            </Field>
          </div>
        );
      })}
    </div>
  );
}
