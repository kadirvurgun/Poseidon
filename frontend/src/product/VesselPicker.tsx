import { useEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import { Anchor, Check, ChevronDown, Layers, Search, Ship, X } from 'lucide-react'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { foldMenuText } from './EnterpriseSidebarNav'
import { operationCopy } from './OperationGrid'
import './vessel-picker.css'

// QA-008 (UAT 29.12.2026): one vessel picker for the list filter and for New. A button opens a small panel (never a box that pushes
// the grid down) with a search over name and code, and one row per vessel: ship or tug icon, name, code and kind. Presentation only:
// the rows are exactly the vessels the caller passes (the server's list for the reader); the search only narrows them.
export type PickerVessel = Readonly<{ id: string; code: string; name: string; kind?: string; status?: string }>

const kindWord = (v: PickerVessel, language: Locale) =>
  v.kind === 'Tug' ? localizedText(language, 'pairs.m_306aaabcb4e04a9f') : v.kind === 'Ship' ? localizedText(language, 'pairs.m_bb1dbfbac5d5c650') : null
export const pickerVesselLabel = (v: PickerVessel, language: Locale) =>
  `${v.code} · ${v.name}${v.status === 'Retired' ? ` (${operationCopy(language).retired})` : ''}`

/** The panel: search and the vessel rows. Escape or the close button cancels; a row, Enter or Space picks. */
export function VesselPickerPanel({ language, vessels, title, value = null, allLabel, onPick, onCancel, testId }: {
  language: Locale; vessels: readonly PickerVessel[]; title: string; value?: string | null
  /** When set, a first row that clears the choice (every vessel). */
  allLabel?: string
  onPick: (vessel: string | null) => void; onCancel: () => void; testId?: string
}) {
  const c = operationCopy(language), id = useId()
  const [filter, setFilter] = useState('')
  const list = useRef<HTMLDivElement>(null), input = useRef<HTMLInputElement>(null)
  useEffect(() => { input.current?.focus() }, [])
  const needle = foldMenuText(filter, language)
  const shown = needle ? vessels.filter(v => foldMenuText(`${v.code} ${v.name}`, language).includes(needle)) : vessels
  const rows: (PickerVessel | null)[] = allLabel && !needle ? [null, ...shown] : [...shown]
  const options = () => list.current ? [...list.current.querySelectorAll<HTMLElement>('[role="option"]')] : []
  const focusAt = (index: number) => { const all = options(); all[Math.min(Math.max(index, 0), all.length - 1)]?.focus() }
  const keys = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    const all = options(), at = all.indexOf(document.activeElement as HTMLElement), last = all.length - 1
    const next = event.key === 'ArrowDown' ? at + 1 : event.key === 'ArrowUp' ? at - 1 : event.key === 'Home' ? 0 : event.key === 'End' ? last : null
    if (next !== null) { event.preventDefault(); if (next < 0) input.current?.focus(); else focusAt(next); return }
    if ((event.key === 'Enter' || event.key === ' ') && at >= 0) { event.preventDefault(); onPick(rows[at]?.id ?? null) }
  }
  return <div className="vessel-picker" role="dialog" aria-label={title} data-testid={testId}
    onKeyDown={event => { if (event.key === 'Escape' && !event.defaultPrevented) { event.preventDefault(); event.stopPropagation(); onCancel() } }}>
    <div className="vessel-picker__head">
      <label className="vessel-picker__filter"><Search aria-hidden="true"/><span className="sr-only">{c.filterVessels}</span>
        <input ref={input} type="search" value={filter} placeholder={c.filterVessels} aria-controls={`${id}-list`} maxLength={100}
          onKeyDown={event => { if (event.key === 'ArrowDown' && rows.length) { event.preventDefault(); focusAt(0) } if (event.key === 'Enter') { event.preventDefault(); if (shown.length === 1) onPick(shown[0].id) } }}
          onChange={event => setFilter(event.target.value)}/></label>
      <Button size="icon-sm" variant="ghost" className="vessel-picker__close" aria-label={localizedText(language, 'pairs.m_be2dff8608e83639')} title={localizedText(language, 'pairs.m_be2dff8608e83639')} onClick={onCancel}><X aria-hidden="true"/></Button>
    </div>
    {rows.length === 0 ? <p className="vessel-picker__empty" role="status">{c.noVesselMatch}</p> :
      <div ref={list} id={`${id}-list`} className="vessel-picker__list" role="listbox" aria-label={title} onKeyDown={keys}>
        {rows.map(v => { const selected = (v?.id ?? null) === value
          if (!v) return <div key="all" role="option" aria-selected={selected} tabIndex={-1} className="vessel-picker__row" aria-label={allLabel} onClick={() => onPick(null)}>
            <span className="vessel-picker__icon" aria-hidden="true"><Layers/></span><span className="vessel-picker__text"><strong>{allLabel}</strong></span>
            {selected && <Check className="vessel-picker__check" aria-hidden="true"/>}</div>
          const Icon = v.kind === 'Tug' ? Anchor : Ship, kind = kindWord(v, language)
          return <div key={v.id} role="option" aria-selected={selected} tabIndex={-1} className="vessel-picker__row" data-kind={v.kind}
            aria-label={`${v.code} · ${v.name}`} aria-describedby={`${id}-${v.id}-meta`} onClick={() => onPick(v.id)}>
            <span className="vessel-picker__icon" aria-hidden="true"><Icon/></span>
            <span className="vessel-picker__text"><strong>{v.name}</strong><small id={`${id}-${v.id}-meta`}>{v.code}{kind ? ` · ${kind}` : ''}{v.status === 'Retired' ? ` · ${c.retired}` : ''}</small></span>
            {selected && <Check className="vessel-picker__check" aria-hidden="true"/>}
          </div> })}
      </div>}
  </div>
}

/** The vessel filter of a list: a button naming the chosen vessel (or every vessel) that opens the panel. */
export function VesselPicker({ id, language, vessels, value, onChange, label, allLabel, choose, required, errorId, hintId }: {
  id?: string; language: Locale; vessels: readonly PickerVessel[]; value: string | null; onChange: (vessel: string | null) => void
  label?: string; allLabel?: string
  /** QA-007: the vessel field of a form: no "every vessel" row; this text stands on the button while no vessel is chosen. */
  choose?: string
  /** The word for a required field ("required"); set when the field is required. */
  required?: string; errorId?: string | null; hintId?: string
}) {
  const c = operationCopy(language), own = useId(), buttonId = id ?? own
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null), button = useRef<HTMLButtonElement>(null)
  const name = label ?? c.vessel, all = allLabel ?? c.allVessels
  const picked = value ? vessels.find(v => v.id === value) ?? null : null
  useEffect(() => {
    if (!open) return
    const outside = (event: PointerEvent) => { if (box.current && !box.current.contains(event.target as Node)) setOpen(false) }
    document.addEventListener('pointerdown', outside)
    return () => document.removeEventListener('pointerdown', outside)
  }, [open])
  const close = () => { setOpen(false); button.current?.focus() }
  const Icon = picked?.kind === 'Tug' ? Anchor : Ship
  return <div ref={box} className="operation-grid__vessel vessel-picker-field" data-open={open || undefined}>
    <label htmlFor={buttonId}>{name}{required && <span className="form-field__required"> ({required})</span>}</label>
    <button ref={button} id={buttonId} type="button" className="vessel-picker-field__button" aria-haspopup="dialog" aria-expanded={open} onClick={() => setOpen(v => !v)}
      aria-invalid={errorId ? true : undefined} aria-describedby={[errorId, hintId].filter(Boolean).join(' ') || undefined}>
      <Icon aria-hidden="true"/><span>{picked ? pickerVesselLabel(picked, language) : choose ?? all}</span><ChevronDown aria-hidden="true"/>
    </button>
    {open && <div className="vessel-picker-popover"><VesselPickerPanel language={language} vessels={vessels} title={name} value={value} allLabel={choose === undefined ? all : undefined}
      onCancel={close} onPick={vessel => { close(); if (vessel !== value) onChange(vessel) }}/></div>}
  </div>
}
