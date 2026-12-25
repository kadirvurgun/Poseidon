import { useMemo, useState, type ReactNode } from 'react'
import type { GridColumn, GridCommand } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { cargoWord } from './CargoRecordsPanel'
import { departments, navigationStates, phases, voyageStates, handoverStates } from './voyage-records-api'
import { forms } from './cargo-records-api'
import { hrCopy, HrState, useHrData } from './hr-shared'
import { OperationGrid, operationCopy, type OperationRow } from './OperationGrid'
import { recordHref, type RecordMode } from './operation-record-route'
import { cancelCopy, cancelLabel, CancelledBadge } from './RecordCancellation'
import { operationRecordsApi, type ArrivalFleetRow, type CargoRow, type Fleet, type HandoverRow, type ShipRow, type VoyageRow } from './operation-records-api'
import { recordStates, type RecordKind } from './ship-records-api'
import { screenKinds, shipWord, timeField } from './ShipRecordsPanel'
import { voyageWord } from './VoyageRecordsPanel'

// UX-OPS-GRID (PO: "Sefer merkezinde grid yok, olmalı"): the voyage, watch handover, arrival, cargo and ship record pages open on their
// records: those of every vessel the reader may see, or of the chosen vessel. A row opens the record as its own view. Edit, cancel and
// withdraw are offered only where the server says that this reader may do them with the record in its present state.
const shipOps = localizedCopy('ShipOpsFleet_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy')
export type GridProps = { screen: string; path: string; vessel: string | null; language: Locale; go: (href: string) => void
  /** Shown instead of the list when the reader may not read these records on every vessel. */
  fallback?: ReactNode
  /** Opens the page of one vessel from the list of every vessel. */
  onVessel?: (vessel: string) => void }
type Words = (key: string) => string
const time = (language: Locale, value: string | null) => value ? <DateTimeText value={value}/> : hrCopy[language].notRecorded
const neutral = (value: string, text: string) => <Badge tone="neutral" data-status={value}>{text}</Badge>
const choices = (values: readonly string[], word: Words, prefix: string) => values.map(value => ({ value, label: word(prefix + value) }))
export const savedColumn = <T extends { savedAt: string }>(language: Locale): GridColumn<T> => ({ key: 'savedAt', header: operationCopy(language).savedAt, value: r => r.savedAt, cell: r => <DateTimeText value={r.savedAt}/>, sortable: true })
const instant = <T,>(language: Locale, key: string, header: string, read: (r: T) => string | null): GridColumn<T> => ({ key, header, value: r => read(r) ?? '', cell: r => time(language, read(r)), sortable: true })

/** The shared frame: one read per vessel choice, the grid, and the way to the record view. */
export function RecordGrid<T extends OperationRow>({ id, label, note, language, vessel, load, columns, rowLabel, canNew = true, commands, open, fallback, above, emptyText, onVessel }: {
  id: string; label: string; note?: ReactNode; language: Locale; vessel: string | null; load: (only: string | null, signal: AbortSignal) => Promise<Fleet<T>>; columns: readonly GridColumn<T>[]
  rowLabel: (row: T) => string; canNew?: boolean; commands?: readonly GridCommand<T>[]; open: (vessel: string, record: string, mode?: RecordMode) => void; fallback?: ReactNode; above?: ReactNode; emptyText?: string; onVessel?: (vessel: string) => void
}) {
  const t = hrCopy[language], [reload, setReload] = useState(0), list = useHrData(`${id}:${vessel ?? ''}:${reload}`, signal => load(vessel, signal)), data = list.data, again = () => setReload(n => n + 1)
  if ([403, 404].includes(list.error?.status ?? 0) && fallback !== undefined) return <>{fallback}</>
  if (list.error) return <section aria-label={label} data-record-grid={id}><HrState t={t} loading={false} error={list.error} retry={again}/></section>
  // With one vessel chosen the page is that vessel's list: New needs no vessel question.
  const vessels = (data?.fleet ?? []).filter(v => vessel === null || v.id.toLowerCase() === vessel.toLowerCase())
  return <section aria-label={label} data-record-grid={id}>
    {above}{note && <p role="note" className="technical-note">{note}</p>}
    {data?.coverage.includes('VesselScopeLimitExceeded') && <p role="note" data-state="vessel-limit">{shipOps[language].vesselLimit}</p>}
    {data?.coverage.some(c => c.endsWith('Withheld')) && <p role="note" data-state="withheld">{shipOps[language].withheld}</p>}
    {data?.coverage.includes('DueSelectionLimited') && <p role="note" data-state="due-limited">{shipOps[language].dueLimited}</p>}
    <OperationGrid id={id} label={label} language={language} rows={data?.items ?? []} vessels={vessels} columns={columns} rowLabel={rowLabel} truncated={data?.truncated ?? false} loading={list.loading}
      onOpen={r => open(r.vesselId, r.id)} onNew={canNew && data?.canWrite ? v => open(v, 'new') : null} emptyText={emptyText ?? shipOps[language].empty} extraCommands={commands} onVessel={vessel === null ? onVessel : undefined}/>
  </section>
}
// The address is read at the moment of the click: the grid keeps its query there.
export const opener = (path: string, go: (href: string) => void, kind?: string | null) => (vessel: string, record: string, mode: RecordMode = 'view') => go(recordHref(path, window.location.search, vessel, record, mode, kind))

export function VoyageGrid({ path, vessel, language, go, fallback, onVessel }: Omit<GridProps, 'screen'>) {
  const open = opener(path, go)
  const columns = useMemo<GridColumn<VoyageRow>[]>(() => { const w: Words = key => voyageWord(language, key) ?? key, port = (v: string | null) => v === null ? w('notRecorded') : <bdi>{v}</bdi>
    return [
      { key: 'code', keep: true, header: w('f_code'), value: r => r.code, cell: r => <bdi>{r.code}</bdi>, sortable: true },
      { key: 'from', header: w('f_fromPort'), value: r => r.fromPort ?? '', cell: r => port(r.fromPort), sortable: true }, { key: 'to', header: w('f_toPort'), value: r => r.toPort ?? '', cell: r => port(r.toPort), sortable: true },
      { key: 'state', keep: true, header: w('f_status'), value: r => r.state, cell: r => neutral(r.state, w('st_' + r.state)), sortable: true, filter: { kind: 'select', options: choices(voyageStates, w, 'st_') } },
      { key: 'phase', keep: true, header: w('f_occurredAt'), value: r => r.phase, cell: r => <Badge tone={r.phase === 'CONFLICT' ? 'danger' : 'neutral'} data-phase={r.phase}>{w('PHASE_' + r.phase)}</Badge>, sortable: true, filter: { kind: 'select', options: choices(phases, w, 'PHASE_') } },
      instant(language, 'planned', w('f_plannedDepartureAt'), r => r.plannedDepartureAt), instant(language, 'arrival', w('f_plannedArrivalAt'), r => r.plannedArrivalAt), savedColumn(language)] }, [language])
  return <RecordGrid id="voyages" label={dashboard[language].sec_voyage} language={language} vessel={vessel} load={operationRecordsApi.voyages} columns={columns} rowLabel={r => `${r.code} · ${r.vesselCode}`} open={open} fallback={fallback} onVessel={onVessel}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: voyageWord(language, 'a_CANCEL'), hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

function HandoverGrid({ path, vessel, language, go, fallback, onVessel }: GridProps) {
  const open = opener(path, go)
  const columns = useMemo<GridColumn<HandoverRow>[]>(() => { const w: Words = key => voyageWord(language, key) ?? key
    return [
      { key: 'department', header: w('f_department'), value: r => r.department, cell: r => w('dep_' + r.department), sortable: true, filter: { kind: 'select', options: choices(departments, w, 'dep_') } },
      instant(language, 'watchStart', w('f_watchStart'), r => r.watchStart), instant(language, 'watchEnd', w('f_watchEnd'), r => r.watchEnd),
      { key: 'navigation', header: w('f_navigationState'), value: r => r.navigationState ?? '', cell: r => w(r.navigationState ? 'nav_' + r.navigationState : 'notRecorded'), sortable: true, filter: { kind: 'select', options: choices(navigationStates, w, 'nav_') } },
      { key: 'state', header: w('f_status'), value: r => r.cancelled ? 'CANCELLED' : r.state, cell: r => r.cancelled ? <CancelledBadge language={language}/> : neutral(r.state, w('st_' + r.state)), sortable: true,
        filter: { kind: 'select', options: [...choices(handoverStates, w, 'st_'), { value: 'CANCELLED', label: cancelCopy[language].cancelled }] } }, savedColumn(language)] }, [language])
  return <RecordGrid id="watch-handovers" label={dashboard[language].sec_handover} language={language} vessel={vessel} load={operationRecordsApi.handovers} columns={columns} open={open} fallback={fallback} onVessel={onVessel}
    rowLabel={r => `${voyageWord(language, 'dep_' + r.department)} · ${r.vesselCode}`} commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: cancelLabel(language), hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

// A row is a voyage with its latest assessment and the latest record of the Master. Both are records: they are viewed, never edited or deleted.
function ArrivalGrid({ path, vessel, language, go, fallback, onVessel }: GridProps) {
  const open = opener(path, go)
  const columns = useMemo<GridColumn<ArrivalFleetRow>[]>(() => { const w: Words = key => voyageWord(language, key) ?? key, d = departure[language]
    return [
      { key: 'code', header: w('f_code'), value: r => r.code, cell: r => <bdi>{r.code}</bdi>, sortable: true }, { key: 'to', header: w('f_toPort'), value: r => r.toPort ?? '', cell: r => r.toPort === null ? w('notRecorded') : <bdi>{r.toPort}</bdi>, sortable: true },
      instant(language, 'arrival', w('f_plannedArrivalAt'), r => r.plannedArrivalAt),
      { key: 'assessment', header: d.assessment, value: r => r.assessmentState ?? 'UNKNOWN', sortable: true, filter: { kind: 'select', options: [...choices(['BLOCKED', 'REVIEW_REQUIRED', 'READY'], w, 'st_'), { value: 'UNKNOWN', label: w('unknown') }] },
        cell: r => r.assessmentState === null ? <Badge tone="unknown">{w('unknown')}</Badge> : <><Badge tone={r.assessmentState === 'BLOCKED' ? 'danger' : r.assessmentState === 'READY' ? 'info' : 'warning'} data-current={r.assessmentCurrent}>{w('st_' + r.assessmentState)}</Badge>
          {!r.assessmentCurrent && <> <Badge tone="warning">{d.validity_STALE}</Badge></>}</> },
      instant(language, 'assessedAt', d.assessedAt, r => r.assessedAt),
      { key: 'decision', header: d.decisions, value: r => r.decision ?? '', sortable: true, filter: { kind: 'select', options: (['HOLD', 'DENY', 'RELEASE'] as const).map(value => ({ value, label: d[`decision_${value}`] })) },
        cell: r => r.decision === null ? w('notRecorded') : <>{neutral(r.decision, d[`decision_${r.decision}`])}{!r.decisionCurrent && <> <Badge tone="warning">{d.validity_STALE}</Badge></>}</> }] }, [language])
  return <RecordGrid id="arrival-readiness" label={dashboard[language].sec_arrival_assessment} language={language} vessel={vessel} load={operationRecordsApi.arrivals} columns={columns} open={open} fallback={fallback} onVessel={onVessel}
    rowLabel={r => `${r.code} · ${r.vesselCode}`}/>
}

const cargoForms: Readonly<Record<string, readonly string[] | null>> = { 'cargo-applicability': null, 'imdg-control': ['PACKAGED', 'UNKNOWN'], 'bulk-cargo-readiness': ['SOLID_BULK', 'UNKNOWN'] }
const cargoStates = ['DRAFT', 'SUBMITTED', 'CLOSED', 'RETRACTION_REQUESTED', 'RETRACTED'], cargoResults = ['NOT_READY', 'UNKNOWN', 'READY']
function CargoGrid({ screen, path, vessel, language, go, fallback, onVessel }: GridProps) {
  const open = opener(path, go), shown = cargoForms[screen], sections = { 'cargo-applicability': 'sec_cargo_cases', 'imdg-control': 'sec_cargo_packaged', 'bulk-cargo-readiness': 'sec_cargo_bulk' } as const
  const columns = useMemo<GridColumn<CargoRow>[]>(() => { const w: Words = key => cargoWord(language, key) ?? key
    return [
      { key: 'code', header: w('f_code'), value: r => r.code, cell: r => <bdi>{r.code}</bdi>, sortable: true }, { key: 'cargo', header: w('f_cargoName'), value: r => r.cargoName, cell: r => <bdi>{r.cargoName}</bdi>, sortable: true },
      { key: 'form', header: w('f_form'), value: r => r.form, cell: r => w('val_' + r.form), sortable: true, filter: { kind: 'select', options: choices(shown ?? forms, w, 'val_') } },
      { key: 'state', header: w('f_status'), value: r => r.state, cell: r => neutral(r.state, w('st_' + r.state)), sortable: true, filter: { kind: 'select', options: choices(cargoStates, w, 'st_') } },
      { key: 'result', header: w('f_result'), value: r => r.result, cell: r => <Badge tone={r.result === 'NOT_READY' ? 'danger' : r.result === 'READY' ? 'info' : 'warning'} data-result={r.result}>{w('val_' + r.result)}</Badge>, sortable: true,
        filter: { kind: 'select', options: choices(cargoResults, w, 'val_') } }, savedColumn(language)] }, [language, shown])
  // The packaged and the bulk page list their own form and the files of unknown form; a form is never assumed.
  const load = useMemo(() => async (only: string | null, signal: AbortSignal) => { const page = await operationRecordsApi.cargo(only, signal); return shown ? { ...page, items: page.items.filter(r => shown.includes(r.form)) } : page }, [shown])
  return <RecordGrid id={screen} label={dashboard[language][sections[screen as keyof typeof sections]]} language={language} vessel={vessel} load={load} columns={columns} open={open} fallback={fallback} onVessel={onVessel} rowLabel={r => `${r.code} · ${r.vesselCode}`} emptyText={cargoWord(language, 'nothing')}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'retract', kind: 'custom', selection: 'one', label: cargoWord(language, 'a_REQUEST_RETRACTION'), hidden: r => !r.canRetract, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

function ShipRecordGrid({ kind, ...props }: GridProps & { kind: string | null }) {
  const kinds = screenKinds(props.screen), book = kinds.find(k => k === kind) ?? kinds[0]
  return <BookGrid key={book} {...props} kinds={kinds} book={book}/>
}
function BookGrid({ screen, path, vessel, language, go, fallback, onVessel, kinds, book }: GridProps & { kinds: readonly RecordKind[]; book: RecordKind }) {
  const open = opener(path, go, kinds.length > 1 ? book : null), word: Words = key => shipWord(language, key) ?? key
  const columns = useMemo<GridColumn<ShipRow>[]>(() => { const w: Words = key => shipWord(language, key) ?? key, option = (v: string) => shipWord(language, 'o_' + v) ?? shipWord(language, 'k_' + v) ?? v
    return [
      { key: 'subject', header: w('f_category'), value: r => r.category ? option(r.category) : w('k_' + r.kind), sortable: true, filter: { kind: 'text' } }, instant(language, 'occurredAt', w('f_' + timeField(book)), r => r.occurredAt),
      { key: 'state', header: w('f_status'), value: r => r.state, cell: r => <Badge tone={r.state === 'VERIFIED' ? 'info' : ['RETRACTED', 'WITHDRAWN'].includes(r.state) ? 'neutral' : 'warning'} data-status={r.state}>{w('st_' + r.state)}</Badge>, sortable: true,
        filter: { kind: 'select', options: choices(recordStates, w, 'st_') } },
      { key: 'missing', header: shipOps[language].blockers, value: r => r.missingCount, sortable: true, align: 'end' }, savedColumn(language)] }, [language, book])
  const load = useMemo(() => (only: string | null, signal: AbortSignal) => operationRecordsApi.shipRecords(book, only, signal), [book])
  const choose = (k: string) => { const p = new URLSearchParams(); if (vessel) p.set('vessel', vessel); if (k !== kinds[0]) p.set('kind', k); go(path + (p.size ? `?${p}` : '')) }
  return <RecordGrid id={kinds.length > 1 ? `${screen}-${book.toLowerCase()}` : screen} label={word('k_' + book)} note={shipWord(language, 'about_' + book)} language={language} vessel={vessel} load={load} columns={columns} open={open} fallback={fallback} onVessel={onVessel}
    rowLabel={r => `${r.category ? shipWord(language, 'o_' + r.category) ?? r.category : word('k_' + r.kind)} · ${r.vesselCode}`}
    above={kinds.length > 1 && <div role="group" className="erp-filter-chips" aria-label={word('kinds')}>{kinds.map(k => <Button key={k} type="button" size="sm" variant="outline" className="erp-filter-chip" aria-pressed={k === book} data-kind={k} onClick={() => choose(k)}>{word('k_' + k)}</Button>)}</div>}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'retract', kind: 'custom', selection: 'one', label: word('a_RETRACT'), hidden: r => !r.canRetract, run: ([r]) => open(r.vesselId, r.id, 'remove') },
      { key: 'withdraw', kind: 'delete', selection: 'one', label: word('a_WITHDRAW'), hidden: r => !r.canWithdraw, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

/** The grid of a record screen (operation-record-route.recordScreens). */
export function ScreenGrid({ kind, ...props }: GridProps & { kind: string | null }) {
  switch (props.screen) {
    case 'voyage-live': return <VoyageGrid {...props}/>
    case 'watch-handover': return <HandoverGrid {...props}/>
    case 'arrival-readiness': return <ArrivalGrid {...props}/>
    case 'environmental-ops': case 'colreg-navigation': case 'ship-operations':
    case 'bwm-compliance': case 'loadline-control': case 'environmental-records': return <ShipRecordGrid {...props} kind={kind}/>
    default: return <CargoGrid {...props}/>
  }
}
