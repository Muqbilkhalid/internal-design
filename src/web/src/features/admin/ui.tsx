import { useCallback, useEffect, useId, useState } from 'react';
import type { ReactNode, SelectHTMLAttributes } from 'react';
import { useTranslation } from 'react-i18next';
import clsx from 'clsx';
import { Alert, Button, Field, Spinner, useDialogFocus } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { formatNumber, toLanguage, INTL_LOCALE } from '../../shared/lib/i18n';
import { PAGE_SIZE } from './adminService';

/** Loads data when `key` changes (filters, page, id). `reload` repeats the call. */
export function useLoad<T>(load: () => Promise<T>, key: string) {
  const { t } = useTranslation();
  const [state, setState] = useState<{ ref: string; data?: T; error?: string }>({ ref: '' });
  const [round, setRound] = useState(0);
  const ref = `${key}#${round}`;
  useEffect(() => {
    let cancelled = false;
    load().then(
      (data) => !cancelled && setState({ ref, data }),
      (e: unknown) => !cancelled && setState({ ref, error: errorMessage(e, t) }),
    );
    return () => {
      cancelled = true;
    };
    // `load` is a new closure on each render; it is the (key, round) pair that decides when to call it.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ref, t]);
  const reload = useCallback(() => setRound((r) => r + 1), []);
  const settled = state.ref === ref;
  return { data: state.data, error: settled ? state.error : undefined, loading: !settled && state.data === undefined, reload };
}

/** Spinner, error with retry, or the content. */
export function LoadState({ loading, error, onRetry, children }: { loading: boolean; error?: string; onRetry: () => void; children: ReactNode }) {
  const { t } = useTranslation();
  if (error) {
    return (
      <Alert variant="error">
        <p>{error}</p>
        <Button variant="tertiary" size="sm" onClick={onRetry}>
          {t('states.retry')}
        </Button>
      </Alert>
    );
  }
  if (loading) {
    return (
      <div className="flex justify-center p-6" role="status" aria-label={t('states.loading')}>
        <Spinner size={28} />
      </div>
    );
  }
  return <>{children}</>;
}

export function PageHeader({ title, actions }: { title: string; actions?: ReactNode }) {
  return (
    <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
      <h1 className="text-2xl font-semibold">{title}</h1>
      <div className="flex gap-2">{actions}</div>
    </div>
  );
}

export function Select({ className, ...rest }: SelectHTMLAttributes<HTMLSelectElement> & { invalid?: boolean }) {
  const { invalid, ...props } = rest;
  return (
    <select
      aria-invalid={invalid || undefined}
      className={clsx(
        'h-10 w-full rounded-md border bg-surface px-3 text-base text-fg focus:outline-2 focus:outline-focus',
        invalid ? 'border-error' : 'border-line-strong',
        className,
      )}
      {...props}
    />
  );
}

export function SelectField({ label, children, ...rest }: { label: string; children: ReactNode } & SelectHTMLAttributes<HTMLSelectElement>) {
  return (
    <Field label={label}>
      <Select {...rest}>{children}</Select>
    </Field>
  );
}

const tone: Record<string, string> = {
  ACTIVE: 'bg-tone-success-bg text-tone-success-fg',
  INVITED: 'bg-tone-info-bg text-tone-info-fg',
  DEACTIVATED: 'bg-tone-neutral-bg text-tone-neutral-fg',
  INACTIVE: 'bg-tone-neutral-bg text-tone-neutral-fg',
};
export function StatusBadge({ status }: { status: string }) {
  const { t } = useTranslation();
  const key = status.toUpperCase();
  return (
    <span className={clsx('inline-block rounded-full px-2 py-0.5 text-xs font-medium', tone[key] ?? tone.INACTIVE)}>
      {t(`admin.status.${key}`, { defaultValue: status })}
    </span>
  );
}

export function Pager({ page, total, onPage }: { page: number; total: number; onPage: (p: number) => void }) {
  const { t } = useTranslation();
  const pages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  return (
    <nav className="mt-3 flex items-center justify-between gap-2 text-sm" aria-label={t('admin.pager.label')}>
      <span>{t('admin.pager.total', { total: formatNumber(total) })}</span>
      <div className="flex items-center gap-2">
        <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => onPage(page - 1)}>
          {t('admin.pager.prev')}
        </Button>
        <span>{t('admin.pager.page', { page: formatNumber(page), pages: formatNumber(pages) })}</span>
        <Button variant="secondary" size="sm" disabled={page >= pages} onClick={() => onPage(page + 1)}>
          {t('admin.pager.next')}
        </Button>
      </div>
    </nav>
  );
}

export function Table({ children, empty, isEmpty }: { children: ReactNode; empty: string; isEmpty: boolean }) {
  if (isEmpty) return <p className="rounded-lg border border-line bg-surface p-6 text-center text-fg-secondary">{empty}</p>;
  return (
    <div className="overflow-x-auto rounded-lg border border-line bg-surface">
      <table className="w-full text-start text-sm">{children}</table>
    </div>
  );
}
export const Th = ({ children }: { children?: ReactNode }) => <th className="border-b border-line bg-subtle p-2 text-start font-medium">{children}</th>;
export const Td = ({ children, ltr }: { children?: ReactNode; ltr?: boolean }) => (
  <td className="border-b border-line p-2 align-top" dir={ltr ? 'ltr' : undefined}>
    {children}
  </td>
);

export function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const id = useId();
  const { t } = useTranslation();
  const dialogRef = useDialogFocus<HTMLDivElement>();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose();
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [onClose]);
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-fg/40 p-4">
      <div ref={dialogRef} role="dialog" aria-modal="true" aria-labelledby={id} className="max-h-full w-full max-w-lg overflow-y-auto rounded-lg bg-surface p-5 shadow-lg">
        <div className="mb-3 flex items-center justify-between">
          <h2 id={id} className="text-lg font-semibold">
            {title}
          </h2>
          <Button variant="tertiary" size="sm" onClick={onClose} aria-label={t('admin.close')}>
            ×
          </Button>
        </div>
        {children}
      </div>
    </div>
  );
}

/** Confirms a status change; failures (409 BR-22, last_active_admin, ...) are shown inside the dialog. */
export function ConfirmDialog({
  title,
  description,
  confirmLabel,
  danger,
  withReason,
  onConfirm,
  onClose,
}: {
  title: string;
  description: string;
  confirmLabel: string;
  danger?: boolean;
  withReason?: boolean;
  onConfirm: (reason: string) => Promise<void>;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  async function run() {
    setBusy(true);
    setError(null);
    try {
      await onConfirm(reason.trim());
      onClose();
    } catch (e) {
      setError(errorMessage(e, t));
      setBusy(false);
    }
  }
  return (
    <Modal title={title} onClose={onClose}>
      <div className="flex flex-col gap-3">
        <p>{description}</p>
        {withReason && (
          <Field label={t('admin.reason')}>
            <textarea
              className="min-h-20 w-full rounded-md border border-line-strong bg-surface p-2"
              maxLength={500}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          </Field>
        )}
        {error && <Alert variant="error">{error}</Alert>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('account.cancel')}
          </Button>
          <Button variant={danger ? 'danger' : 'primary'} loading={busy} onClick={() => void run()}>
            {confirmLabel}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

/** Arabic or English name by the interface language. */
export function useName() {
  const { i18n } = useTranslation();
  const ar = toLanguage(i18n.language) === 'ar';
  return (x: { nameAr: string; nameEn: string }) => (ar ? x.nameAr : x.nameEn);
}

export function formatDate(iso: string | null | undefined, lng: string, withTime = false): string {
  if (!iso) return '—';
  return new Intl.DateTimeFormat(INTL_LOCALE[toLanguage(lng)], {
    dateStyle: 'medium',
    ...(withTime ? { timeStyle: 'short' } : {}),
  }).format(new Date(iso));
}
