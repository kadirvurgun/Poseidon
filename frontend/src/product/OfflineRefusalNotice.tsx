import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { useId, useState } from 'react'
import { Button } from '../components/ui/button'
import { SystemValue } from '../components/CodeLabel'
import { EnterpriseActions } from './EnterprisePatterns'
import type { OfflineRefusalCode } from './offline-refusal'

const copy = localizedCopy('OfflineRefusal_tsx_copy')

export function offlineRefusalText(refusal: OfflineRefusalCode, language: Locale) {
  const t = copy[language]
  return refusal === 'offline_capture_outside_lease' ? t.outsideLease : t.authorityWithdrawn
}
export function offlineRefusalStatus(language: Locale) { return copy[language].status }
export function offlineRefusalTitle(language: Locale) { return copy[language].title }

// OFF-01 QA: a capture the server terminally refused. Nothing was applied; the sealed record stays
// on the device and is never re-sent. The person explicitly keeps it (acknowledged, still retained)
// or discards it (separate confirmation). Never presented as saved, pending or retryable.
// OFF-05 QA #2 (backward compatible): a vertical may also list records it marked `rejection` (a deterministic business
// refusal of that one record); `describe` gives their text. Rows without `rejection` behave exactly as before.
type RefusedRow = { commandId: string; refusal?: OfflineRefusalCode; rejection?: string }
export function OfflineRefusedRecords({ rows, language, busy, onDiscard, describe }: {
  rows: readonly RefusedRow[]
  language: Locale
  busy: boolean
  onDiscard: (commandId: string) => Promise<void> | void
  describe?: (row: { commandId: string; rejection: string }) => string
}) {
  const t = copy[language], id = useId()
  const [kept, setKept] = useState<ReadonlySet<string>>(new Set()), [confirm, setConfirm] = useState(false)
  const refused = rows.filter(row => !!row.refusal || !!row.rejection && !!describe)
  if (refused.length === 0) return null
  const text = (row: RefusedRow) => row.refusal ? offlineRefusalText(row.refusal, language) : describe!({ commandId: row.commandId, rejection: row.rejection! })
  return <section className="offline-refused-records" aria-label={t.title} data-testid="offline-refused-records">
    <h4>{t.title}</h4>
    <ul>{refused.map(row => <li key={row.commandId} data-refusal={row.refusal ?? row.rejection}>
      <SystemValue value={row.commandId.slice(0, 8)}/>
      <p role="alert">{text(row)}</p>
      {kept.has(row.commandId) && <p role="status">{t.kept}</p>}
      <EnterpriseActions align="start" aria-label={t.title}>
        {!kept.has(row.commandId) && <Button type="button" variant="outline" disabled={busy} onClick={() => setKept(previous => new Set(previous).add(row.commandId))}>{t.keep}</Button>}
        <Button type="button" variant="outline" disabled={busy || !confirm} onClick={() => void Promise.resolve(onDiscard(row.commandId)).then(() => setConfirm(false))}>{t.discard}</Button>
      </EnterpriseActions>
    </li>)}</ul>
    <label htmlFor={`${id}-confirm`}><input id={`${id}-confirm`} type="checkbox" checked={confirm} disabled={busy} onChange={event => setConfirm(event.target.checked)}/>{t.confirm}</label>
  </section>
}
