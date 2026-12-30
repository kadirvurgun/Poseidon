import { useEffect, useRef, useState, type ReactNode } from 'react'
import { DefinitionPanel, type GridColumn, type GridCommandKind } from '../components/patterns'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { formWanted, recordWanted } from './form-target'
import { leaveThen } from './leave-guard'
import { ListGrid } from './ListGrid'
import { NewRecordScope } from './new-record-vessel'

// UX-LIST-GRID: the records of a panel that is built from HrForm steps. View opens the record beside the list with its facts first; Edit, Retire and
// the other row actions open the same panel with that one form open. Each form still needs its own reason and is sent by the panel itself.
// QA-007: both open on the address of the list, so the record panel is marked an existing record and the new record panel a new one
// (NewRecordScope): only the new record form can show the vessel field of New.
export type RecordStep<T> = { key: string; kind: GridCommandKind; label?: string; hidden: (row: T) => boolean; form: (row: T) => string }
/** The open record reads first; Edit (here or in the row menu) puts its form in the place of the facts until it is saved or left with Cancel. */
export function EditableRecord({ form, label, editor, children }: { /** Id of the form, as the row menu names it. */ form: string; label: string; editor: ((close: () => void) => ReactNode) | false; children: ReactNode }) {
  const [editing, setEditing] = useState(() => formWanted(form))
  if (editor && editing) return <>{editor(() => leaveThen(() => setEditing(false)))}</>
  return <>{editor && <p><Button type="button" variant="outline" onClick={() => setEditing(true)}>{label}</Button></p>}{children}</>
}
export function HrRecordList<T extends { id: string }>({ id, label, language, rows, columns, rowLabel, emptyText, reload, detail, create, steps = [], scope }: {
  id: string; label: string; language: Locale; rows: readonly T[]; columns: readonly GridColumn<T>[]; rowLabel: (row: T) => string; emptyText: ReactNode; /** The vessel choice of the page, in the toolbar of its first list. */ scope?: ReactNode
  /** Changes after each saved command: the form of a new record closes, an open record stays. */
  reload: number; detail: (row: T) => ReactNode; steps?: readonly RecordStep<T>[]
  create?: { label: string; /** A function gets the step that closes the panel, for Cancel. */ form: ReactNode | ((close: () => void) => ReactNode); /** Open at once when the page was opened for a new record. */ wanted?: boolean } | null | false
}) {
  const [open, setOpen] = useState<{ id: string | null; at: number; turn: number } | null>(() => {
    // The fleet list opens the record on the page of its vessel (recordAnchor).
    const wanted = recordWanted(), row = wanted ? rows.find(r => r.id.toLowerCase() === wanted) : undefined
    return row ? { id: row.id, at: reload, turn: 0 } : create && create.wanted ? { id: null, at: reload, turn: 0 } : null
  })
  const show = (row: string | null, form?: string) => {
    // The form reads its own fragment once when it is mounted, so a step of an open record mounts the panel again.
    if (form) window.history.replaceState(window.history.state, '', `${window.location.pathname}${window.location.search}#${form}`)
    setOpen(old => ({ id: row, at: reload, turn: (old?.turn ?? 0) + (form || old?.id !== row ? 1 : 0) }))
  }
  // What was typed in an open form and not saved is asked for before the panel closes or shows another record.
  const close = () => leaveThen(() => setOpen(null))
  // A fragment whose form does not exist for this record does not stay in the address.
  useEffect(() => { if (open && window.location.hash) window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search) }, [open])
  // A list far down the page opens its panel under the fold: the panel, with the bar of its form, comes into view.
  const body = useRef<HTMLDivElement>(null), turn = open?.turn
  useEffect(() => { if (turn !== undefined) body.current?.closest('.detail-drawer')?.scrollIntoView?.({ block: 'nearest' }) }, [turn])
  const picked = open?.id ? rows.find(r => r.id === open.id) : undefined, adding = open !== null && open.id === null && open.at === reload && !!create
  return <ListGrid id={id} label={label} language={language} rows={rows} columns={columns} rowKey={r => r.id} rowLabel={rowLabel} emptyText={<span data-state="empty">{emptyText}</span>}
    scope={scope} onOpen={r => leaveThen(() => show(r.id))} openOnClick activeKey={picked?.id ?? null} create={create && { label: create.label, run: () => leaveThen(() => show(null)) }}
    commands={steps.map(s => ({ key: s.key, kind: s.kind, label: s.label, selection: 'one' as const, hidden: s.hidden, run: (selected: readonly T[]) => leaveThen(() => show(selected[0].id, s.form(selected[0]))) }))}
    panel={picked ? <DefinitionPanel key={`${picked.id}:${open!.turn}`} title={rowLabel(picked)} eyebrow={label} language={language} onClose={close}><div ref={body} data-record={picked.id}><NewRecordScope.Provider value={false}>{detail(picked)}</NewRecordScope.Provider></div></DefinitionPanel>
      : adding && create ? <DefinitionPanel key={`new:${open!.turn}`} title={create.label} eyebrow={label} language={language} onClose={close}><div ref={body}><NewRecordScope.Provider value={true}>{typeof create.form === 'function' ? create.form(close) : create.form}</NewRecordScope.Provider></div></DefinitionPanel> : null}/>
}
