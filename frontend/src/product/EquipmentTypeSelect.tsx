import { useCallback, useEffect, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { equipmentTypeLinkState, loadAllEquipmentTypes, type EquipmentTypeRow } from './equipment-types-api'

// MD-03: the equipment form chooses an equipment type from the tenant catalog (Definitions › Equipment types) instead of typing it.
// Only Active types are offered for a new choice; the type a record already carries stays shown, marked inactive, so an existing
// record is never silently changed. Free text recorded before the catalog is shown as "review required" until a person chooses a type.
// The server decides (409 equipment_type_inactive).
export const equipmentTypeSelectCopy = localizedCopy('EquipmentTypeSelect_tsx_copy')
type Copy = (typeof equipmentTypeSelectCopy)['en']

export type EquipmentTypeOptions = Readonly<{ state: 'loading' | 'ready' | 'error'; rows: readonly EquipmentTypeRow[]; retry: () => void }>
export function useEquipmentTypeOptions(enabled = true): EquipmentTypeOptions {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; state: 'ready' | 'error'; rows: readonly EquipmentTypeRow[] } | null>(null)
  useEffect(() => {
    if (!enabled) return
    const controller = new AbortController()
    loadAllEquipmentTypes(controller.signal)
      .then(rows => { if (!controller.signal.aborted) setState({ attempt, state: 'ready', rows }) })
      .catch(() => { if (!controller.signal.aborted) setState({ attempt, state: 'error', rows: [] }) })
    return () => controller.abort()
  }, [attempt, enabled])
  const retry = useCallback(() => setAttempt(a => a + 1), [])
  return state === null || state.attempt !== attempt ? { state: 'loading', rows: [], retry } : { state: state.state, rows: state.rows, retry }
}

export const equipmentTypeText = (c: Copy, type: Pick<EquipmentTypeRow, 'code' | 'name' | 'status'>) =>
  `${type.code} · ${type.name}${type.status === 'Inactive' ? ` (${c.inactive})` : ''}`

/** A select of the tenant's equipment types: the Active ones plus the record's current one (even when inactive). */
export function EquipmentTypeSelect({ id, value, currentId, recordedText, options, onChange, disabled = false }: {
  id: string; value: string | null; currentId: string | null; recordedText: string | null; options: EquipmentTypeOptions
  onChange: (type: EquipmentTypeRow | null) => void; disabled?: boolean
}) {
  const [language] = useAppLanguage(), c = equipmentTypeSelectCopy[language]
  const offered = options.rows.filter(t => t.status === 'Active' || t.id === currentId)
  const unknownCurrent = !!currentId && options.state === 'ready' && !offered.some(t => t.id === currentId)
  const review = equipmentTypeLinkState(value, recordedText) === 'ReviewRequired'
  return <div className="equipment-type-select form-field" data-state={options.state}>
    <label htmlFor={id}>{c.label}</label>
    <select id={id} value={value ?? ''} disabled={disabled || options.state !== 'ready'} aria-busy={options.state === 'loading'}
      aria-describedby={review ? `${id}-review` : undefined} onChange={e => onChange(offered.find(t => t.id === e.target.value) ?? null)}>
      <option value="">{c.choose}</option>
      {unknownCurrent && <option value={currentId!}>{c.unavailable}</option>}
      {offered.map(t => <option key={t.id} value={t.id}>{equipmentTypeText(c, t)}</option>)}
    </select>
    {review && <p id={`${id}-review`} data-equipment-type="review"><Badge tone="warning" className="whitespace-normal">{c.reviewRequired}</Badge> {c.recordedText}: <bdi>{recordedText}</bdi></p>}
    {options.state === 'loading' && <p role="status">{c.loading}</p>}
    {options.state === 'error' && <p role="alert">{c.error} <Button type="button" size="sm" variant="outline" onClick={options.retry}>{c.retry}</Button></p>}
    {options.state === 'ready' && !offered.some(t => t.status === 'Active') && <p role="note">{c.empty} <a href="/app/equipment-types">{c.define}</a></p>}
  </div>
}
