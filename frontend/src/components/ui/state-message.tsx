import type { ComponentProps, ReactNode } from 'react'
import { AlertTriangle, CircleHelp, Inbox, Info, Loader2, Lock, SearchX, ShieldCheck, WifiOff, XCircle } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import { useAppLanguage } from '../../i18n'
import { localizedCopy } from '../../i18n/messages'
import { cn } from '../../lib/utils'
import './state-message.css'

// DESIGN-SHELL-20261205 (Durumlar.dc.html): one shared message for error, warning, info, success, UNKNOWN,
// offline, empty, loading, access-denied and not-found states. Every message answers: what happened, was my data
// kept, what do I do now. The kind fixes tone, icon and live-region role; colour never carries meaning alone.
// UNKNOWN has its own dashed neutral look and is never rendered with the success tone.
export type StateKind = 'error' | 'warning' | 'info' | 'success' | 'unknown' | 'offline' | 'empty' | 'loading' | 'denied' | 'not-found'

const icons: Record<StateKind, LucideIcon> = {
  error: XCircle, warning: AlertTriangle, info: Info, success: ShieldCheck, unknown: CircleHelp,
  offline: WifiOff, empty: Inbox, loading: Loader2, denied: Lock, 'not-found': SearchX,
}
/** Only a failure interrupts (alert); progress and outcome are polite (status); a static empty/denied page has no live role. */
const roles: Record<StateKind, 'alert' | 'status' | undefined> = {
  error: 'alert', warning: 'alert', info: 'status', success: 'status', unknown: 'status', offline: 'status', loading: 'status',
  empty: undefined, denied: undefined, 'not-found': undefined,
}
const centred: readonly StateKind[] = ['empty', 'denied', 'not-found']
const copy = localizedCopy('DesignShell_tsx_copy')

type Props = Omit<ComponentProps<'div'>, 'title' | 'role'> & {
  kind: StateKind
  title: ReactNode
  /** What happened to the user's data and what to do next. */
  children?: ReactNode
  actions?: ReactNode
  /** Support reference shown small and secondary (never the primary message). */
  supportCode?: string
  icon?: LucideIcon
}

export function StateMessage({ kind, title, children, actions, supportCode, icon, className, ...props }: Props) {
  const [language] = useAppLanguage()
  const Icon = icon ?? icons[kind]
  return <div {...props} data-slot="state-message" data-kind={kind} role={roles[kind]} aria-busy={kind === 'loading' || undefined}
    className={cn('state-message', centred.includes(kind) && 'state-message-centred', className)}>
    <span className="state-message-icon" aria-hidden="true"><Icon /></span>
    <div className="state-message-body">
      <p className="state-message-title">{title}</p>
      {children && <div className="state-message-text">{children}</div>}
      {actions && <div className="state-message-actions">{actions}</div>}
      {supportCode && <p className="state-message-support">{copy[language].supportCode}: <bdi dir="ltr">{supportCode}</bdi></p>}
    </div>
  </div>
}
