import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Upload } from 'lucide-react';
import { Button, Spinner } from '../../../shared/ui';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { MAX_UPLOAD_MB, checkFile, uploadFile } from '../api/filesApi';
import type { FileInfo, FilePurpose } from '../api/filesApi';

interface Props {
  purpose: FilePurpose;
  /** Called with each clean file; it should attach it (e.g. add a reference). A throw is shown as a rejection. */
  onUploaded: (file: FileInfo) => Promise<void>;
  /** Tells the parent while uploads are running (to keep Next/Submit disabled). */
  onBusyChange?: (busy: boolean) => void;
  label?: string;
}

/**
 * Picks files, checks type/size, uploads one by one to POST /files (the API scans before answering) and shows
 * each rejection (type, size, malware `file_infected`, scanner down) with its AR/EN text.
 */
export function FileUploader({ purpose, onUploaded, onBusyChange, label }: Props) {
  const { t } = useTranslation();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(0);
  const [failures, setFailures] = useState<string[]>([]);
  useEffect(() => onBusyChange?.(busy > 0), [busy, onBusyChange]);

  const handle = async (files: FileList | null) => {
    if (!files) return;
    for (const file of Array.from(files)) {
      const bad = checkFile(file);
      if (bad) {
        setFailures((f) => [...f, t(`wizard.references.${bad}`, { name: file.name, mb: MAX_UPLOAD_MB })]);
        continue;
      }
      setBusy((b) => b + 1);
      try {
        await onUploaded(await uploadFile(file, purpose));
      } catch (e) {
        setFailures((f) => [...f, t('wizard.references.failed', { name: file.name, message: describeProblem(e, t).message })]);
      } finally {
        setBusy((b) => b - 1);
      }
    }
    if (input.current) input.current.value = '';
  };

  return (
    <div className="flex flex-col gap-2">
      <div className="rounded-lg border border-dashed border-line-strong p-4 text-center">
        <Button type="button" variant="secondary" icon={<Upload size={18} aria-hidden="true" />} onClick={() => input.current?.click()}>
          {label ?? t('wizard.references.upload')}
        </Button>
        <p className="mt-2 text-xs text-fg-tertiary">{t('wizard.references.dropHint', { mb: MAX_UPLOAD_MB })}</p>
        <input
          ref={input}
          type="file"
          multiple
          hidden
          data-testid={`upload-${purpose}`}
          aria-label={label ?? t('wizard.references.upload')}
          onChange={(e) => void handle(e.target.files)}
        />
      </div>
      {busy > 0 && (
        <p role="status" className="flex items-center gap-2 text-sm text-fg-secondary">
          <Spinner size={16} /> {t('wizard.references.uploading')}
        </p>
      )}
      {failures.length > 0 && (
        <ul role="alert" className="flex flex-col gap-1 text-sm text-error">
          {failures.map((f, i) => <li key={i}>{f}</li>)}
        </ul>
      )}
    </div>
  );
}
