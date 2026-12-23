import type { ComponentProps } from 'react';
import * as LabelPrimitive from '@radix-ui/react-label';
import clsx from 'clsx';

export function Label({ className, ...rest }: ComponentProps<typeof LabelPrimitive.Root>) {
  return <LabelPrimitive.Root className={clsx('text-sm font-medium text-fg', className)} {...rest} />;
}
