import type { TextareaHTMLAttributes } from 'react';

/** A textarea for `<Field>`: takes `invalid` (set by Field) and turns it into `aria-invalid`. */
export function TextArea({ invalid, ...rest }: TextareaHTMLAttributes<HTMLTextAreaElement> & { invalid?: boolean }) {
  return <textarea className="min-h-24 w-full rounded-md border border-line-strong bg-surface p-2" aria-invalid={invalid || undefined} {...rest} />;
}
