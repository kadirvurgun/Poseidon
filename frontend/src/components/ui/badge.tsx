import type { ComponentProps } from 'react'
import { cn } from '../../lib/utils'

// DESIGN-SHELL-20261205: 'success' and 'unknown' join the status language. 'unknown' is a dashed neutral chip and
// is never rendered with the success tone (UNKNOWN is not converted to a good/ready state).
export type BadgeTone = 'neutral' | 'info' | 'warning' | 'danger' | 'success' | 'unknown'
export function Badge({ className, tone = 'neutral', ...props }: ComponentProps<'span'> & { tone?: BadgeTone }) {
  return <span data-slot="badge" data-tone={tone} className={cn('inline-flex items-center gap-1.5 rounded-md border px-2 py-0.5 text-xs font-medium whitespace-nowrap', className)} {...props} />
}
