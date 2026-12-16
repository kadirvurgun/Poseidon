import { useEffect, useState, type ReactNode } from 'react'
import { DefinitionPanel, type GridColumn, type GridCommandKind } from '../components/patterns'
import type { Locale } from '../i18n'
import { recordWanted } from './form-target'
import { ListGrid } from './ListGrid'

// UX-LIST-GRID: the records of a panel that is built from HrForm steps. View opens the record beside the list with its facts first; Edit, Retire and
// the other row actions open the same panel with that one form open. Each form still needs its own reason and is sent by the panel itself.
export type RecordStep<T> = { key: string; kind: GridCommandKind; label?: string; hidden: (row: T) => boolean; form: (row: T) => string }
export function HrRecordList<T extends { id: string }>({ id, label, language, rows, columns, rowLabel, emptyText, reload, detail, create, steps = [], scope }: {
  id: string; label: string; language: Locale; rows: readonly T[]; columns: readonly GridColumn<T>[]; rowLabel: (row: T) => string; emptyText: ReactNode; /** The vessel choice of the page, in the toolbar of its first list. */ scope?: ReactNode
  /** Changes after each saved command: the form of a new record closes, an open record stays. */
  reload: number; detail: (row: T) => ReactNode; steps?: readonly RecordStep<T>[]
  create?: { label: string; form: ReactNode; /** Open at once when the page was opened for a new record. */ wanted?: boolean } | null | false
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
  // A fragment whose form does not exist for this record does not stay in the address.
  useEffect(() => { if (open && window.location.hash) window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search) }, [open])
  const picked = open?.id ? rows.find(r => r.id === open.id) : undefined, adding = open !== null && open.id === null && open.at === reload && !!create
  return <ListGrid id={id} label={label} language={language} rows={rows} columns={columns} rowKey={r => r.id} rowLabel={rowLabel} emptyText={<span data-state="empty">{emptyText}</span>}
    scope={scope} onOpen={r => show(r.id)} openOnClick activeKey={picked?.id ?? null} create={create && { label: create.label, run: () => show(null) }}
    commands={steps.map(s => ({ key: s.key, kind: s.kind, label: s.label, selection: 'one' as const, hidden: s.hidden, run: (selected: readonly T[]) => show(selected[0].id, s.form(selected[0])) }))}
    panel={picked ? <DefinitionPanel key={`${picked.id}:${open!.turn}`} title={rowLabel(picked)} eyebrow={label} language={language} onClose={() => setOpen(null)}><div data-record={picked.id}>{detail(picked)}</div></DefinitionPanel>
      : adding && create ? <DefinitionPanel key={`new:${open!.turn}`} title={create.label} eyebrow={label} language={language} onClose={() => setOpen(null)}>{create.form}</DefinitionPanel> : null}/>
}
