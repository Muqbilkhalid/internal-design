import type { ReactNode } from 'react';
import { CircleAlert, CircleCheck, Info, TriangleAlert } from 'lucide-react';
import clsx from 'clsx';

export type AlertVariant = 'info' | 'success' | 'warning' | 'error';

const styles: Record<AlertVariant, { box: string; Icon: typeof Info }> = {
  info: { box: 'border-s-info bg-tone-info-bg text-tone-info-fg', Icon: Info },
  success: { box: 'border-s-success bg-tone-success-bg text-tone-success-fg', Icon: CircleCheck },
  warning: { box: 'border-s-warning bg-tone-warning-bg text-tone-warning-fg', Icon: TriangleAlert },
  error: { box: 'border-s-error bg-tone-danger-bg text-tone-danger-fg', Icon: CircleAlert },
};

export function Alert({ variant = 'info', children }: { variant?: AlertVariant; children: ReactNode }) {
  const { box, Icon } = styles[variant];
  return (
    <div
      role={variant === 'error' ? 'alert' : 'status'}
      className={clsx('flex items-start gap-2 rounded-md border-s-4 p-3 text-sm', box)}
    >
      <Icon size={20} strokeWidth={1.75} aria-hidden="true" className="shrink-0" />
      <div>{children}</div>
    </div>
  );
}
