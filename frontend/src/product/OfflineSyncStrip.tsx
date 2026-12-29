import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import type { Locale } from '../i18n'
import './offline-enterprise.css'

const copy = localizedCopy('OfflineSyncStrip_tsx_copy')
const fill = (template: string, values: Record<string, string>) =>
  template.replace(/\{\{(\w+)\}\}/g, (match, key: string) => values[key] ?? match)

// OFF-02 (RAD-001 AC1) shared synchronization strip. `lastSyncAt` is the SERVER time of the
// last offline context this device obtained from the server (never the device clock). A missing
// or unparseable time is UNKNOWN and is never presented as current: it takes the warning state.
// Queued is not saved: any pending or conflicting command keeps the strip out of the "synced" state.
export type OfflineSyncView = Readonly<{
  online: boolean
  // false when the browser is online but the server answer failed (read fallback): never 'synced' (QA finding 2).
  serverReachable?: boolean
  pending: number
  conflicts: number
  refused: number
  lastSyncAt: string | null
}>

// Counts a device queue for the strip. A refused row is neither pending nor saved.
// A conflict the user has already resolved (listed in `resolved`) no longer needs attention.
export function offlineSyncCounts(rows: readonly { commandId: string; outcome?: { result: string }; refusal?: unknown }[], resolved?: ReadonlySet<string>) {
  let pending = 0, conflicts = 0, refused = 0
  for (const row of rows) {
    if (row.refusal) refused++
    else if (!row.outcome) pending++
    else if (row.outcome.result === 'MaterialConflict' && !resolved?.has(row.commandId)) conflicts++
  }
  return { pending, conflicts, refused }
}

export type OfflineSyncState = 'synced' | 'unreachable' | 'pending' | 'conflict' | 'refused' | 'unknown' | 'offline' | 'offlineUnknown'

const knownTime = (value: string | null) => value !== null && /^\d{4}-\d{2}-\d{2}T/.test(value) && Number.isFinite(Date.parse(value))

export function offlineSyncState(view: OfflineSyncView): OfflineSyncState {
  const known = knownTime(view.lastSyncAt)
  if (!view.online) return known ? 'offline' : 'offlineUnknown'
  if (view.serverReachable === false) return 'unreachable'
  if (view.conflicts > 0) return 'conflict'
  if (view.refused > 0) return 'refused'
  if (!known) return 'unknown'
  if (view.pending > 0) return 'pending'
  return 'synced'
}

export function OfflineSyncStrip({ view, language }: { view: OfflineSyncView; language: Locale }) {
  const t = copy[language]
  const state = offlineSyncState(view)
  const at = knownTime(view.lastSyncAt) ? formatInstant(new Date(view.lastSyncAt!), { locale: language }) : t.unknownTime
  const count = (value: number) => (Number.isSafeInteger(value) && value >= 0 ? String(value) : t.unknownTime)
  // A persistent strip is a polite live status (an alert would re-interrupt on every queue change);
  // attention states are carried by data-state/styling and by the panels' own alerts.
  return <section className="offline-sync-strip" aria-label={t.title} data-state={state}>
    <p role="status">{t[state]}</p>
    <dl>
      <div><dt>{t.connection}</dt><dd>{view.online ? t.online : t.offlineLabel}</dd></div>
      <div><dt>{t.lastSync}</dt><dd data-known={knownTime(view.lastSyncAt)}>{fill(t.lastSyncValue, { at })}</dd></div>
      <div><dt>{t.pendingLabel}</dt><dd>{count(view.pending)}</dd></div>
      <div><dt>{t.conflictLabel}</dt><dd>{count(view.conflicts)}</dd></div>
      {view.refused > 0 && <div><dt>{t.refusedLabel}</dt><dd>{count(view.refused)}</dd></div>}
    </dl>
  </section>
}
