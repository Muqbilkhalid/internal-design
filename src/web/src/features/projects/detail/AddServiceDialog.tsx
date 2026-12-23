import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { toLanguage } from '../../../shared/lib/i18n';
import { LoadState, Modal, Select, useLoad } from '../../admin/ui';
import { addService, newIdempotencyKey } from '../api/projectsApi';
import type { PublicService, ServiceSummary } from '../api/projectsApi';
import { listCatalog } from '../api/catalogApi';
import { linkableDesigns } from './rules';
import { TextArea } from './TextArea';

interface Props {
  projectId: string;
  /** The project's current services (to hide the ones already requested and to offer designs to link). */
  services: ServiceSummary[];
  onClose: () => void;
  onAdded: () => void;
}

/** FR-27: add a catalog service to an ACTIVE project; it is submitted at once. One Idempotency-Key per attempt. */
export function AddServiceDialog({ projectId, services, onClose, onAdded }: Props) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const { data: catalog, error, loading, reload } = useLoad(listCatalog, 'catalog');
  const [serviceId, setServiceId] = useState('');
  const [designId, setDesignId] = useState('');
  const [note, setNote] = useState('');
  const [problems, setProblems] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = useRef(newIdempotencyKey());

  const name = (c: { nameAr: string; nameEn: string }) => (lng === 'ar' ? c.nameAr : c.nameEn);
  const taken = new Set(services.filter((s) => s.status !== 'CANCELLED').map((s) => s.catalogService.id));
  const options = (catalog ?? []).filter((c) => !taken.has(c.id));
  const chosen: PublicService | undefined = options.find((c) => c.id === serviceId);
  const designs = linkableDesigns(services);
  const designRequired = chosen?.designRequirement === 'Required';

  async function submit() {
    const next: Record<string, string> = {};
    if (!chosen) next.service = t('detail.errors.serviceRequired');
    else if (designRequired && !designId) next.design = t('detail.add.designNeeded');
    setProblems(next);
    if (!chosen || Object.keys(next).length > 0) return;
    setBusy(true);
    setFailure(null);
    try {
      await addService(
        projectId,
        { catalogServiceId: chosen.id, linkedDesignServiceId: designId || null, note: note.trim() || null },
        key.current,
      );
      onAdded();
    } catch (e) {
      const p = describeProblem(e, t);
      if (p.kind === 'validation' && Object.keys(p.fields).length > 0) {
        setProblems({ service: p.fields.catalogServiceId ?? '', design: p.fields.linkedDesignServiceId ?? '', note: p.fields.note ?? '' });
      } else {
        setFailure(p.message);
      }
      if (p.kind !== 'network') key.current = newIdempotencyKey();
      setBusy(false);
    }
  }

  return (
    <Modal title={t('detail.add.title')} onClose={onClose}>
      <LoadState loading={loading} error={error} onRetry={reload}>
        <div className="flex flex-col gap-3">
          <p className="text-sm text-fg-secondary">{t('detail.add.lead')}</p>
          {options.length === 0 ? (
            <Alert variant="info">{t('detail.add.none')}</Alert>
          ) : (
            <>
              <Field label={t('detail.add.service')} error={problems.service || undefined}>
                <Select value={serviceId} onChange={(e) => setServiceId(e.target.value)}>
                  <option value="">{t('detail.add.choose')}</option>
                  {options.map((c) => (
                    <option key={c.id} value={c.id}>
                      {name(c)} ({t(`detail.type.${c.type}`, { defaultValue: c.type })})
                    </option>
                  ))}
                </Select>
              </Field>
              {chosen && chosen.type !== 'Design' && (
                <Field label={designRequired ? t('detail.add.designRequired') : t('detail.add.design')} error={problems.design || undefined}>
                  <Select value={designId} onChange={(e) => setDesignId(e.target.value)}>
                    <option value="">{t('detail.add.noDesign')}</option>
                    {designs.map((d) => (
                      <option key={d.id} value={d.id}>
                        {name(d.catalogService)} · {d.reference}
                      </option>
                    ))}
                  </Select>
                </Field>
              )}
              {designRequired && designs.length === 0 && <Alert variant="warning">{t('detail.add.needsDesignHint')}</Alert>}
              <Field label={t('detail.add.note')} error={problems.note || undefined}>
                <TextArea maxLength={1000} value={note} onChange={(e) => setNote(e.target.value)} />
              </Field>
            </>
          )}
          {failure && <Alert variant="error">{failure}</Alert>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={onClose} disabled={busy}>
              {t('account.cancel')}
            </Button>
            <Button loading={busy} disabled={options.length === 0} onClick={() => void submit()}>
              {t('detail.add.submit')}
            </Button>
          </div>
        </div>
      </LoadState>
    </Modal>
  );
}
