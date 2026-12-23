import type { InputHTMLAttributes, ReactNode, Ref } from 'react';
import clsx from 'clsx';

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  /** React 19: ref is a normal prop (react-hook-form register passes it). */
  ref?: Ref<HTMLInputElement>;
  invalid?: boolean;
  /** Emails, phones, URLs and codes are always LTR (design-system 6.4). */
  ltr?: boolean;
  /** Control shown inside the field at the end side (e.g. show-password button). */
  endAdornment?: ReactNode;
}

export function Input({ invalid = false, ltr = false, endAdornment, className, ...rest }: InputProps) {
  const input = (
    <input
      aria-invalid={invalid || undefined}
      dir={ltr ? 'ltr' : undefined}
      className={clsx(
        'h-10 w-full rounded-md border bg-surface px-3 text-base text-fg placeholder:text-fg-tertiary',
        'hover:border-fg-secondary focus:outline-2 focus:outline-focus',
        'read-only:bg-subtle read-only:border-transparent',
        'disabled:opacity-40 disabled:cursor-not-allowed',
        invalid ? 'border-error' : 'border-line-strong',
        ltr && 'text-start',
        endAdornment && 'pe-10',
        className,
      )}
      {...rest}
    />
  );
  if (!endAdornment) return input;
  return (
    <div className="relative">
      {input}
      <div className="absolute inset-y-0 end-0 flex items-center">{endAdornment}</div>
    </div>
  );
}
