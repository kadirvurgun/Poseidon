import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { OperationGrid, type OperationRow } from './OperationGrid'
import { PersonRef } from './person-directory'
import { supplyApi, supplyPath, type Requisition, type RequisitionLine, type Requisitions, type SupplyItem } from './purchasing-api'
import { useSpareProposals, useWorkOrderChoices } from './purchasing-sources'
import { Absent, CommandNote, dayText, editText, Facts, failureText, forbiddenText, FormActions, HistoryPanel, PageTop, Quantity, ReadGate, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'

// NP-12 requisition: what a vessel needs, line by line. It may start from a low-stock proposal of a critical spare or from a work order. The person who
// wrote it never approves it; the server decides every step.
const base = '/app/purchase-requisitions'
type Go = (href: string) => void
type Row = OperationRow & { row: Requisition }
const emptyLine = (): RequisitionLine => ({ itemId: null, description: null, quantity: null, unit: null, neededBy: null, urgency: 'ROUTINE', costCentre: null, notes: null })
const lineName = (catalog: readonly SupplyItem[], l: { itemId: string | null; description: string | null }) => { const item = catalog.find(i => i.id === l.itemId); return item ? `${item.code} · ${item.name}` : l.description ?? '—' }

export function PurchaseRequisitionWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.requisitions)
  return <EntityWorkspace base={base} title={c.t_requisitions} testId="purchase-requisitions" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data =>
    route.view === 'list' ? <RequisitionList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    : route.view === 'new' ? <RequisitionForm data={data} row={null} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    : <RequisitionOne key={route.id} id={route.id} edit={route.edit} data={data} session={session} go={go} reload={list.retry} setDirty={setDirty}/>}</ReadGate>}</EntityWorkspace>
}
function RequisitionList({ data, go, retry, loading, error }: { data: Requisitions; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage()
  const rows = useMemo<Row[]>(() => data.items.map(r => ({ id: r.id, vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName, row: r })), [data])
  const columns = useMemo<GridColumn<Row>[]>(() => {
    const first = (r: Requisition) => r.lines.map(l => l.neededBy).filter((d): d is string => d !== null).sort()[0] ?? null
    return [{ key: 'number', header: c.number, value: r => r.row.number, sortable: true }, { key: 'title', header: c.title, value: r => r.row.title, sortable: true },
      { key: 'lines', header: c.lines, value: r => r.row.lines.length, align: 'end' }, { key: 'neededBy', header: c.neededBy, value: r => first(r.row), cell: r => dayText(first(r.row), language), sortable: true },
      { key: 'urgency', header: c.urgency, value: r => [...data.urgencies].reverse().find(u => r.row.lines.some(l => l.urgency === u)) ?? null, cell: r => word(c, [...data.urgencies].reverse().find(u => r.row.lines.some(l => l.urgency === u))),
        filter: { kind: 'select', options: data.urgencies.map(value => ({ value, label: word(c, value) })) } },
      { key: 'state', header: c.status, value: r => r.row.state, cell: r => <StateBadge c={c} code={r.row.state}/>, filter: { kind: 'select', options: ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'CANCELLED'].map(value => ({ value, label: word(c, value) })) } },
      { key: 'savedAt', header: c.date, value: r => r.row.savedAt, sortable: true, cell: r => <DateTimeText value={r.row.savedAt}/> }]
  }, [c, data, language])
  const writes = data.vessels.some(v => v.canWrite), extra: GridCommand<Row>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.row.canEdit ? null : picked[0]?.row.state === 'DRAFT' ? forbiddenText(language) : word(c, picked[0]?.row.state), run: picked => go(`${base}/${picked[0].id}/edit`) }] : []
  return <><PageTop title={c.t_requisitions} intro={c.i_requisitions} c={c} go={go}/>
    <OperationGrid id="purchase-requisitions" label={c.t_requisitions} language={language} rows={rows} vessels={data.vessels} columns={columns} rowLabel={r => `${r.row.number} ${r.row.title}`} truncated={data.more}
      onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} extraCommands={extra} loading={loading} error={error} onRetry={retry}/></>
}

function RequisitionOne({ id, edit, data, session, go, reload, setDirty }: { id: string; edit: boolean; data: Requisitions; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.requisition(id, signal), [id])), again = () => { one.retry(); reload() }
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => edit ? <RequisitionForm key={row.version} data={data} row={row} session={session} go={go} reload={again} setDirty={setDirty}/>
    : <RequisitionRecord key={row.version} data={data} row={row} session={session} go={go} reload={again}/>}</ReadGate>
}
function RequisitionForm({ data, row, session, go, reload, setDirty }: { data: Requisitions; row: Requisition | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), [vessel] = useState(() => row?.vesselId ?? new URLSearchParams(window.location.search).get('vessel'))
  const [title, setTitle] = useState(row?.title ?? ''), [notes, setNotes] = useState(row?.notes ?? ''), [lines, setLines] = useState<RequisitionLine[]>(() => row ? row.lines.map(l => ({ itemId: l.itemId, description: l.description, quantity: l.quantity, unit: l.unit, neededBy: l.neededBy, urgency: l.urgency, costCentre: l.costCentre, notes: l.notes })) : [emptyLine()])
  const [origin, setOrigin] = useState('MANUAL'), [source, setSource] = useState(''), proposals = useSpareProposals(row ? null : vessel), orders = useWorkOrderChoices(row ? null : vessel), ship = data.vessels.find(v => v.id === vessel)
  if (row ? !row.canEdit : !ship?.canWrite) return <p role="alert">{vessel ? forbiddenText(language) : c.notFound}</p>
  const line = (index: number, change: Partial<RequisitionLine>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${base}/${row.id}` : base
  // The proposal fills the first line; the person checks and completes it.
  const takeProposal = (value: string) => { setSource(value); setDirty(true); const p = proposals.find(x => x.id === value); if (p) { setTitle(t => t || p.name); setLines([{ ...emptyLine(), description: `${p.partNumber} ${p.name}`, quantity: p.approvedQuantity ?? p.proposedQuantity, unit: p.unit, urgency: 'CRITICAL' }]) } }
  const origins = [['MANUAL', c.MANUAL], ...(proposals.length ? [['CRITICAL_SPARE', c.CRITICAL_SPARE]] : []), ...(orders.length ? [['WORK_ORDER', c.WORK_ORDER]] : [])] as [string, string][]
  return <><PageTop title={row ? `${row.number} · ${row.title}` : c.t_requisitions} intro={ship && `${ship.code} · ${ship.name}`} back={back} c={c} go={go}/>
    <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/requisitions/${id}`, vessel), { expectedVersion: row?.version ?? 0, origin: row || origin === 'MANUAL' ? null : { kind: origin, id: source },
      content: { title: title.trim(), notes: textOrNull(notes), lines: lines.map(l => ({ ...l, description: l.itemId ? null : textOrNull(l.description ?? ''), quantity: textOrNull(l.quantity ?? ''), unit: l.itemId ? null : textOrNull(l.unit ?? ''), neededBy: l.neededBy || null, costCentre: textOrNull(l.costCentre ?? ''), notes: textOrNull(l.notes ?? '') })) } },
      () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      {!row && origins.length > 1 && <div className="purchasing-form__row"><SelectField id="pr-origin" label={c.origin} value={origin} options={origins} onChange={v => { setOrigin(v); setSource('') }}/>
        {origin === 'CRITICAL_SPARE' && <SelectField id="pr-proposal" label={c.CRITICAL_SPARE} value={source} empty={c.choose} required options={proposals.map(p => [p.id, `${p.partNumber} · ${p.name}`])} onChange={takeProposal}/>}
        {origin === 'WORK_ORDER' && <SelectField id="pr-order" label={c.workOrder} value={source} empty={c.choose} required options={orders} onChange={setSource}/>}</div>}
      <TextField id="pr-title" label={c.title} value={title} required onChange={v => { setTitle(v); setDirty(true) }}/>
      {lines.map((l, i) => { const item = data.catalog.find(x => x.id === l.itemId); return <fieldset className="purchasing-form__line" key={i}><legend>{c.line} {i + 1}</legend>
        <div className="purchasing-form__row"><SelectField id={`pr-item-${i}`} label={c.item} value={l.itemId ?? ''} empty={c.none} options={data.catalog.filter(x => x.active || x.id === l.itemId).map(x => [x.id, `${x.code} · ${x.name}`])} onChange={v => line(i, { itemId: v || null, unit: data.catalog.find(x => x.id === v)?.unit ?? null })}/>
          <TextField id={`pr-text-${i}`} label={c.freeText} value={l.itemId ? '' : l.description ?? ''} required={!l.itemId} disabled={!!l.itemId} onChange={description => line(i, { description })}/></div>
        <div className="purchasing-form__row"><TextField id={`pr-qty-${i}`} label={c.quantity} value={l.quantity ?? ''} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={quantity => line(i, { quantity })}/><TextField id={`pr-unit-${i}`} label={c.unit} value={item?.unit ?? l.unit ?? ''} max={16} disabled={!!l.itemId} onChange={unit => line(i, { unit })}/>
          <TextField id={`pr-need-${i}`} label={c.neededBy} value={l.neededBy ?? ''} type="date" onChange={neededBy => line(i, { neededBy })}/><SelectField id={`pr-urgency-${i}`} label={c.urgency} value={l.urgency ?? ''} empty={c.choose} options={data.urgencies.map(u => [u, word(c, u)])} onChange={v => line(i, { urgency: v || null })}/>
          <TextField id={`pr-cost-${i}`} label={c.costCentre} value={l.costCentre ?? ''} max={60} onChange={costCentre => line(i, { costCentre })}/></div>
        <TextField id={`pr-notes-${i}`} label={c.notes} value={l.notes ?? ''} max={500} onChange={v => line(i, { notes: v })}/>
        {lines.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset> })}
      <div><Button type="button" variant="outline" size="sm" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div>
      <TextField id="pr-notes" label={c.notes} value={notes} max={1000} multiline onChange={v => { setNotes(v); setDirty(true) }}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></form></>
}
function RequisitionRecord({ data, row, session, go, reload }: { data: Requisitions; row: Requisition; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), quantity = (value: string | null, unit: string | null) => value === null ? <Absent c={c}/> : <Quantity value={value} unit={unit} language={language} c={c}/>
  return <><PageTop title={`${row.number} · ${row.title}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={<>
    {row.canEdit && <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button>}{row.canQuote && <Button onClick={() => go(`/app/purchase-rfqs/new?requisition=${row.id}`)}>{c.askQuotes}</Button>}</>}/>
    <CommandNote command={command} c={c} language={language}/>{row.missing.length > 0 && <p role="note" data-state="incomplete">{c.incomplete}</p>}
    <Section id="pr-details" title={c.details}><Facts rows={[[c.origin, word(c, row.origin)], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.notes, row.notes]]}/></Section>
    <Section id="pr-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.item, c.quantity, c.neededBy, c.urgency, c.costCentre, c.ordered, c.accepted]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{lineName(data.catalog, l)}{l.notes && <small>{l.notes}</small>}</td><td>{quantity(l.quantity, l.unit)}</td>
      <td>{l.neededBy ? dayText(l.neededBy, language) : <Absent c={c}/>}</td><td>{word(c, l.urgency)}</td><td>{l.costCentre ?? '—'}</td><td>{quantity(l.ordered, l.unit)}</td><td>{quantity(l.accepted, l.unit)}</td></tr>)}</Table></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/requisitions/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
