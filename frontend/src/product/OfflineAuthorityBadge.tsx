import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import type { Locale } from '../i18n'
import type { OfflineAuthoritySnapshot } from './offline-authority'
import type { OfflineLeaseState } from './offline-lease-clock'

const copy = localizedCopy('OfflineAuthorityBadge_tsx_copy')
const fill = (template: string, values: Record<string, string>) =>
  template.replace(/\{\{(\w+)\}\}/g, (match, key: string) => values[key] ?? match)

// OFF-01 shared offline authority state. Writes are presented as open ONLY when a lease is
// active AND the last synchronized authority copy allows the action. Missing copy, expired
// lease, clock mismatch, a withdrawn/closed device session and "not entitled" each get an explicit
// closed-state message; an unknown state is never shown as ready. 'none' means there is truly no copy.
export type OfflineAuthorityView = Readonly<{
  authority: OfflineAuthoritySnapshot | null
  lease: OfflineLeaseState | 'closed' | null
  allowed: boolean
  remainingMs: number
}>

export function offlineWritesOpen(view: OfflineAuthorityView) {
  return view.authority !== null && view.lease === 'active' && view.allowed && view.remainingMs > 0
}

export function OfflineAuthorityBadge({ view, language }: { view: OfflineAuthorityView; language: Locale }) {
  const t = copy[language]
  const when = (value: string) => formatInstant(new Date(value), { locale: language })
  const synced = view.authority ? fill(t.synced, { at: when(view.authority.issuedAt) }) : null
  let state: 'open' | 'expired' | 'clock' | 'notEntitled' | 'closed' | 'none'
  if (!view.authority) state = view.lease === 'closed' ? 'closed' : 'none'
  else if (view.lease === null || view.lease === 'closed') state = 'closed'
  else if (view.lease === 'clock_mismatch') state = 'clock'
  else if (view.lease !== 'active' || view.remainingMs <= 0) state = 'expired'
  else if (!view.allowed) state = 'notEntitled'
  else state = 'open'
  const message = state === 'open'
    ? fill(t.open, { until: when(view.authority!.notAfter), minutes: String(Math.max(1, Math.ceil(view.remainingMs / 60000))) })
    : state === 'notEntitled' ? fill(t.notEntitled, { at: when(view.authority!.issuedAt) })
      : t[state]
  return <section className="offline-authority-badge" aria-label={t.title} data-state={state}>
    <p role={state === 'open' ? 'status' : 'alert'}>{message}</p>
    {synced && state !== 'notEntitled' && <p>{synced}</p>}
  </section>
}
