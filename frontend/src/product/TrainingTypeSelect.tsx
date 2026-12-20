import { useCallback, useEffect, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { loadAllTrainingTypes, type TrainingTypeLinkState, type TrainingTypeRef, type TrainingTypeRow } from './training-types-api'

// MD-03 remainder: the competence matrix and the HR training plan choose a training type from the tenant catalog (Definitions ›
// Training types) instead of typing a code. Only Active types are offered for a new choice; the type a record already carries stays
// shown, marked inactive, so an existing row is never silently changed. The server decides (409 training_type_inactive).
export const trainingTypeSelectCopy = localizedCopy('TrainingTypeSelect_tsx_copy')
type Copy = (typeof trainingTypeSelectCopy)['en']

export type TrainingTypeOptions = Readonly<{ state: 'loading' | 'ready' | 'error'; rows: readonly TrainingTypeRow[]; retry: () => void }>
export function useTrainingTypeOptions(): TrainingTypeOptions {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; state: 'ready' | 'error'; rows: readonly TrainingTypeRow[] } | null>(null)
  useEffect(() => {
    const controller = new AbortController()
    loadAllTrainingTypes(controller.signal)
      .then(rows => { if (!controller.signal.aborted) setState({ attempt, state: 'ready', rows }) })
      .catch(() => { if (!controller.signal.aborted) setState({ attempt, state: 'error', rows: [] }) })
    return () => controller.abort()
  }, [attempt])
  const retry = useCallback(() => setAttempt(a => a + 1), [])
  return state === null || state.attempt !== attempt ? { state: 'loading', rows: [], retry } : { state: state.state, rows: state.rows, retry }
}

export const trainingTypeText = (c: Copy, type: Pick<TrainingTypeRef, 'code' | 'name' | 'status'>) =>
  `${type.code} · ${type.name}${type.status === 'Inactive' ? ` (${c.inactive})` : ''}`

/** A select of the tenant's training types: the Active ones plus the record's current one (even when inactive). */
export function TrainingTypeSelect({ id, value, current, options, onChange, required = false, label, error }: {
  id: string; value: string; current: TrainingTypeRef | null; options: TrainingTypeOptions; onChange: (type: TrainingTypeRef | null) => void; required?: boolean; label?: string; error?: string | null
}) {
  const [language] = useAppLanguage(), c = trainingTypeSelectCopy[language]
  const offered = options.rows.filter(t => t.status === 'Active' || t.id === current?.id)
  const choose = (id: string) => {
    const row = offered.find(t => t.id === id)
    onChange(row ? { id: row.id, code: row.code, name: row.name, status: row.status } : id === current?.id ? current : null)
  }
  return <div className="training-type-select" data-state={options.state}>
    <label htmlFor={id}>{label ?? c.label}</label>
    <select id={id} value={value} required={required} aria-invalid={error ? true : undefined} aria-describedby={error ? id + '-error' : undefined} disabled={options.state !== 'ready'} aria-busy={options.state === 'loading'} onChange={e => choose(e.target.value)}>
      <option value="">{c.choose}</option>
      {current && !offered.some(t => t.id === current.id) && <option value={current.id}>{trainingTypeText(c, current)}</option>}
      {offered.map(t => <option key={t.id} value={t.id}>{trainingTypeText(c, t)}</option>)}
    </select>
    {error && <span id={id + '-error'} className="field-error">! {error}</span>}
    {options.state === 'loading' && <p role="status">{c.loading}</p>}
    {options.state === 'error' && <p role="alert">{c.error} <Button type="button" size="sm" variant="outline" onClick={options.retry}>{c.retry}</Button></p>}
    {options.state === 'ready' && !offered.some(t => t.status === 'Active') && <p role="note">{c.empty} <a href="/app/training-types">{c.define}</a></p>}
  </div>
}

/** How a matrix requirement or plan item names its training: the catalog type, or free text that needs a person's review. */
export function TrainingTypeLink({ type, state, text }: { type: TrainingTypeRef | null; state: TrainingTypeLinkState; text: string | null }) {
  const [language] = useAppLanguage(), c = trainingTypeSelectCopy[language]
  if (type) return <span data-training-type={type.status}><bdi>{trainingTypeText(c, type)}</bdi></span>
  if (state === 'ReviewRequired') return <span data-training-type="review"><Badge tone="warning">{c.reviewRequired}</Badge>{text && <> {c.recordedText}: <bdi>{text}</bdi></>}</span>
  return text ? <bdi>{text}</bdi> : null
}
