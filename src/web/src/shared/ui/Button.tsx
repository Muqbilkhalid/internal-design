import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react';
import { Slot } from '@radix-ui/react-slot';
import clsx from 'clsx';
import { Spinner } from './Spinner';

export type ButtonVariant = 'primary' | 'secondary' | 'tertiary' | 'danger' | 'danger-outline' | 'accent';
export type ButtonSize = 'sm' | 'md' | 'lg';

const variants: Record<ButtonVariant, string> = {
  primary: 'bg-primary text-on-action hover:bg-primary-hover active:bg-primary-pressed',
  secondary: 'bg-surface text-fg border border-line-strong hover:bg-subtle',
  tertiary: 'bg-transparent text-primary hover:bg-subtle',
  danger: 'bg-danger text-on-action hover:bg-danger-hover',
  'danger-outline': 'bg-surface text-danger border border-danger hover:bg-tone-danger-bg',
  accent: 'bg-accent text-on-action hover:opacity-90',
};
const sizes: Record<ButtonSize, string> = { sm: 'h-8 px-3', md: 'h-10 px-4', lg: 'h-12 px-5' };

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: ButtonSize;
  loading?: boolean;
  /** Icon shown at the start of the label. */
  icon?: ReactNode;
  asChild?: boolean;
  /** React 19: ref is a normal prop. */
  ref?: Ref<HTMLButtonElement>;
}

export function Button({
  variant = 'primary',
  size = 'md',
  loading = false,
  icon,
  asChild = false,
  disabled,
  className,
  children,
  type = 'button',
  ...rest
}: ButtonProps) {
  const classes = clsx(
    'inline-flex items-center justify-center gap-2 rounded-md font-medium text-base cursor-pointer',
    'disabled:opacity-40 disabled:cursor-not-allowed',
    variants[variant],
    sizes[size],
    className,
  );
  if (asChild) {
    return (
      <Slot className={classes} {...rest}>
        {children}
      </Slot>
    );
  }
  return (
    <button
      type={type}
      className={classes}
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      {...rest}
    >
      {loading ? <Spinner size={20} /> : icon}
      {children}
    </button>
  );
}
