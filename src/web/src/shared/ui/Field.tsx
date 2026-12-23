import { cloneElement, useId } from 'react';
import type { ReactElement } from 'react';
import { CircleAlert } from 'lucide-react';
import { Label } from './Label';

interface FieldProps {
  label: string;
  helper?: string;
  error?: string;
  /** A single form control (e.g. <Input />); it receives id, aria-invalid and aria-describedby. */
  children: ReactElement<{ id?: string; invalid?: boolean; 'aria-describedby'?: string }>;
}

export function Field({ label, helper, error, children }: FieldProps) {
  const id = useId();
  const helperId = `${id}-helper`;
  const errorId = `${id}-error`;
  const describedBy = [error ? errorId : null, helper ? helperId : null].filter(Boolean).join(' ') || undefined;
  return (
    <div className="flex flex-col gap-1">
      <Label htmlFor={id}>{label}</Label>
      {cloneElement(children, { id, invalid: Boolean(error), 'aria-describedby': describedBy })}
      {helper && (
        <p id={helperId} className="text-xs text-fg-tertiary">
          {helper}
        </p>
      )}
      {error && (
        <p id={errorId} role="alert" className="flex items-center gap-1 text-xs text-error">
          <CircleAlert size={16} strokeWidth={1.75} aria-hidden="true" />
          {error}
        </p>
      )}
    </div>
  );
}
