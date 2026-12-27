import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as LinkIcon, Trash2, FileText } from 'lucide-react';
import { Button, Field, Input } from '../../../shared/ui';
import { useToast } from '../../../shared/ui/Toast';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { FileUploader } from '../components/FileUploader';
import { addReference, removeReference } from '../api/projectsApi';
import type { ReferenceItem } from '../api/projectsApi';
import { LINK_RE } from './model';

interface Props {
  projectId: string;
  references: ReferenceItem[];
  /** Functional update: several uploads can finish together. */
  onChange: (update: (prev: ReferenceItem[]) => ReferenceItem[]) => void;
  onBusyChange: (busy: boolean) => void;
}

/** Step 5: files (uploaded and scanned) and https links. Only PROJECT_REFERENCE items; own designs belong to a service. */
export function ReferencesStep({ projectId, references, onChange, onBusyChange }: Props) {
  const { t } = useTranslation();
  const toast = useToast();
  const [title, setTitle] = useState('');
  const [url, setUrl] = useState('');
  const [errors, setErrors] = useState<{ title?: string; url?: string }>({});
  const [refs, setRefs] = useState(references);
  const shown = refs.filter((r) => r.purpose !== 'CLIENT_DESIGN');
  // UAT-09: never build the next list from a render-time copy; two files finishing together would drop one.
  const update = (fn: (prev: ReferenceItem[]) => ReferenceItem[]) => {
    setRefs(fn);
    onChange(fn);
  };

  const addLink = async () => {
    const e: { title?: string; url?: string } = {};
    if (!title.trim()) e.title = t('wizard.validation.linkTitle');
    if (!LINK_RE.test(url.trim())) e.url = t('wizard.validation.linkUrl');
    setErrors(e);
    if (e.title || e.url) return;
    try {
      const created = await addReference(projectId, { url: url.trim(), title: title.trim() });
      update((prev) => [...prev, created]);
      setTitle('');
      setUrl('');
    } catch (err) {
      const p = describeProblem(err, t);
      setErrors({ url: p.fields.url ?? p.message });
    }
  };
  const remove = async (id: string) => {
    try {
      await removeReference(projectId, id);
      update((prev) => prev.filter((r) => r.id !== id));
    } catch (err) {
      toast.show(describeProblem(err, t).message, 'error');
    }
  };

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-secondary">{t('wizard.references.hint')}</p>
      <FileUploader
        purpose="PROJECT_REFERENCE"
        onBusyChange={onBusyChange}
        onUploaded={async (file) => {
          const created = await addReference(projectId, { fileId: file.id });
          update((prev) => [...prev, created]);
        }}
      />
      <div className="grid items-end gap-2 sm:grid-cols-[1fr_1fr_auto]">
        <Field label={t('wizard.references.linkTitle')} error={errors.title}>
          <Input dir="auto" value={title} onChange={(e) => setTitle(e.target.value)} />
        </Field>
        <Field label={t('wizard.references.linkUrl')} error={errors.url}>
          <Input ltr type="url" value={url} onChange={(e) => setUrl(e.target.value)} />
        </Field>
        <Button type="button" variant="secondary" icon={<LinkIcon size={18} aria-hidden="true" />} onClick={() => void addLink()}>
          {t('wizard.references.add')}
        </Button>
      </div>
      {shown.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t('wizard.references.empty')}</p>
      ) : (
        <ul className="grid gap-2 sm:grid-cols-2">
          {shown.map((r) => (
            <li key={r.id} className="flex items-center justify-between gap-2 rounded-lg border border-line p-2 text-sm">
              <span className="flex min-w-0 items-center gap-2">
                {r.kind === 'LINK' || r.url ? <LinkIcon size={16} aria-hidden="true" /> : <FileText size={16} aria-hidden="true" />}
                <span dir="ltr" className="truncate">{r.title || r.fileName || r.url}</span>
              </span>
              <Button type="button" variant="tertiary" size="sm" aria-label={`${t('wizard.references.remove')} ${r.title || r.fileName || ''}`} onClick={() => void remove(r.id)}>
                <Trash2 size={16} aria-hidden="true" />
              </Button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
