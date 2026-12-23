import { forwardRef, useState } from 'react';
import type { InputHTMLAttributes, ReactNode } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Eye, EyeOff } from 'lucide-react';
import { Card, Input } from '../../../shared/ui';

/** Card with a heading and an optional lead text: the frame of every auth screen. */
export function AuthCard({ title, lead, children }: { title: string; lead?: ReactNode; children: ReactNode }) {
  return (
    <Card className="flex w-full max-w-md flex-col gap-4">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold">{title}</h1>
        {lead && <p className="text-fg-secondary">{lead}</p>}
      </div>
      {children}
    </Card>
  );
}

export function AuthLink({ to, children }: { to: string; children: ReactNode }) {
  return (
    <Link to={to} className="text-link underline">
      {children}
    </Link>
  );
}

export function Divider({ label }: { label: string }) {
  return (
    <div className="flex items-center gap-3 text-xs text-fg-tertiary" role="separator">
      <span className="h-px flex-1 bg-line" />
      {label}
      <span className="h-px flex-1 bg-line" />
    </div>
  );
}

/** Password input with a show/hide button (always LTR). */
export const PasswordInput = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement> & { invalid?: boolean }>(
  function PasswordInput(props, ref) {
    const { t } = useTranslation();
    const [shown, setShown] = useState(false);
    return (
      <Input
        ref={ref}
        {...props}
        type={shown ? 'text' : 'password'}
        ltr
        endAdornment={
          <button
            type="button"
            className="flex h-10 w-10 items-center justify-center text-fg-secondary"
            aria-label={shown ? t('auth.hidePassword') : t('auth.showPassword')}
            onClick={() => setShown((v) => !v)}
          >
            {shown ? <EyeOff size={20} aria-hidden="true" /> : <Eye size={20} aria-hidden="true" />}
          </button>
        }
      />
    );
  },
);

/** Checkbox with its label; `error` is shown under it. */
export const Check = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement> & { label: string; error?: string }>(
  function Check({ label, error, id, ...rest }, ref) {
    return (
      <div className="flex flex-col gap-1">
        <label className="flex items-start gap-2 text-sm">
          <input ref={ref} id={id} type="checkbox" className="mt-1 h-4 w-4" aria-invalid={error ? true : undefined} {...rest} />
          <span>{label}</span>
        </label>
        {error && <p className="text-xs text-error">{error}</p>}
      </div>
    );
  },
);
