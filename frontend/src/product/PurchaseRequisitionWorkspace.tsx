import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { frame, supplyApi, supplyPath, type Choice, type Requisition, type RequisitionLine, type Requisitions } from './purchasing-api'
import { choice, endCommand, Picker, SupplyGrid, useSupplyPage } from './purchasing-list'
import { Absent, CommandNote, dayText, editText, Facts, forbiddenText, FormActions, HistoryPanel, PageTop, Quantity, ReadGate, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-12 requisition: what a vessel needs, line by line. It may start from a low-stock proposal of a critical spare or from a work order. The person who
// wrote it never approves it; the server decides every step.
const base = '/app/purchase-requisitions'
type Go = (href: string) => void
type Line = RequisitionLine & { part: Choice | null }
const emptyLine = (): Line => ({ itemId: null, part: null, description: null, quantity: null, unit: null, neededBy: null, urgency: 'ROUTINE', costCentre: null, notes: null })
const lineName = (l: Requisition['lines'][number]) => l.itemId ? `${l.itemCode} · ${l.itemName}` : l.description ?? '—'
const around = (signal: AbortSignal) => supplyApi.requisitions(frame, signal)

export function PurchaseRequisitionWorkspace() {
  const { c } = usePurchasingLanguage()
  return <EntityWorkspace base={base} title={c.t_requisitions} testId="purchase-requisitions" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <RequisitionList go={go}/>
    : route.view === 'new' ? <RequisitionForm row={null} session={session} go={go} reload={() => undefined} setDirty={setDirty}/> : <RequisitionOne key={route.id} id={route.id} edit={route.edit} cancel={route.action === 'cancel'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
const onVessel = (r: Requisition) => r
function RequisitionList({ go }: { go: Go }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyPage(supplyApi.requisitions), data = list.data, urgencies = data?.urgencies
  const columns = useMemo<GridColumn<Requisition>[]>(() => {
    const first = (r: Requisition) => r.lines.map(l => l.neededBy).filter((d): d is string => d !== null).sort()[0] ?? null, highest = (r: Requisition) => [...urgencies ?? []].reverse().find(u => r.lines.some(l => l.urgency === u))
    return [{ key: 'number', header: c.number, value: r => r.number, sortable: true }, { key: 'title', header: c.title, value: r => r.title, sortable: true }, { key: 'lines', header: c.lines, value: r => r.lines.length, align: 'end' },
      { key: 'neededBy', header: c.neededBy, value: r => first(r), cell: r => dayText(first(r), language), sortable: true },
      { key: 'urgency', header: c.urgency, value: r => highest(r) ?? null, cell: r => word(c, highest(r)), filter: { kind: 'select', options: (urgencies ?? []).map(value => ({ value, label: word(c, value) })) } },
      { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'CANCELLED'].map(value => ({ value, label: word(c, value) })) } },
      { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }]
  }, [c, urgencies, language])
  return <><PageTop title={c.t_requisitions} intro={c.i_requisitions} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const writes = data.vessels.some(v => v.canWrite), commands: GridCommand<Requisition>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0]?.state === 'DRAFT' ? forbiddenText(language) : word(c, picked[0]?.state), run: picked => go(`${base}/${picked[0].id}/edit`) },
      endCommand(c, language, 'CANCEL', r => r.steps.find(s => s.action === 'CANCEL'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
    return <SupplyGrid id="purchase-requisitions" label={c.t_requisitions} source={list} vessels={data.vessels} vesselOf={onVessel} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.number} ${r.title}`} onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} commands={commands}/>
  }}</ReadGate></>
}

function RequisitionOne({ id, edit, cancel, session, go, setDirty }: { id: string; edit: boolean; cancel: boolean; session: Session | null; go: Go; setDirty: (dirty: boolean) => void }) {
  const { language } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.requisition(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => edit ? <RequisitionForm key={row.version} row={row} session={session} go={go} reload={one.retry} setDirty={setDirty}/>
    : <RequisitionRecord key={row.version} row={row} cancel={cancel} session={session} go={go} reload={one.retry}/>}</ReadGate>
}
function RequisitionForm(props: { row: Requisition | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language } = usePurchasingLanguage(), list = useSupplyList(around)
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <RequisitionFields data={data} {...props}/>}</ReadGate>
}
function RequisitionFields({ data, row, session, go, reload, setDirty }: { data: Requisitions; row: Requisition | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), [vessel] = useState(() => row?.vesselId ?? new URLSearchParams(window.location.search).get('vessel'))
  const [title, setTitle] = useState(row?.title ?? ''), [notes, setNotes] = useState(row?.notes ?? ''), [lines, setLines] = useState<Line[]>(() => row ? row.lines.map(l => ({ itemId: l.itemId, part: l.itemId ? choice(l.itemId, l.itemCode ?? '', l.itemName ?? '', { unit: l.unit }) : null, description: l.description, quantity: l.quantity, unit: l.unit, neededBy: l.neededBy, urgency: l.urgency, costCentre: l.costCentre, notes: l.notes })) : [emptyLine()])
  const [origin, setOrigin] = useState('MANUAL'), [source, setSource] = useState<Choice | null>(null), ship = data.vessels.find(v => v.id === vessel)
  if (row ? !row.canEdit : !ship?.canWrite) return <p role="alert">{vessel ? forbiddenText(language) : c.notFound}</p>
  const line = (index: number, change: Partial<Line>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${base}/${row.id}` : base
  // The proposal fills the first line; the person checks and completes it. A spare that is linked to the catalog brings its part, so that the goods enter its stock.
  const takeProposal = (p: Choice | null) => {
    setSource(p); setDirty(true); if (!p) return
    const { itemId } = p; setTitle(t => t || p.name); setLines([{ ...emptyLine(), itemId, part: itemId ? choice(itemId, p.code, p.name, { unit: p.unit }) : null, description: itemId ? null : `${p.code} ${p.name}`, quantity: p.quantity, unit: p.unit, urgency: 'CRITICAL' }])
    if (itemId) supplyApi.choices('parts', 'id=' + itemId, new AbortController().signal).then(page => { const part = page.items[0]; if (part) setLines(all => all.map(l => l.itemId === itemId ? { ...l, part } : l)) }).catch(() => { /* The line keeps the part; only its own name is missing. */ })
  }
  const origins = ['MANUAL', 'CRITICAL_SPARE', 'WORK_ORDER'].map(x => [x, word(c, x)] as const)
  return <><PageTop title={row ? `${row.number} · ${row.title}` : c.t_requisitions} intro={ship && `${ship.code} · ${ship.name}`} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/requisitions/${id}`, vessel), { expectedVersion: row?.version ?? 0, origin: row || origin === 'MANUAL' ? null : { kind: origin, id: source?.id },
      content: { title: title.trim(), notes: textOrNull(notes), lines: lines.map(l => ({ ...l, part: undefined, description: l.itemId ? null : textOrNull(l.description ?? ''), quantity: textOrNull(l.quantity ?? ''), unit: l.itemId ? null : textOrNull(l.unit ?? ''), neededBy: l.neededBy || null, costCentre: textOrNull(l.costCentre ?? ''), notes: textOrNull(l.notes ?? '') })) } },
      () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      {!row && <div className="purchasing-form__row"><SelectField id="pr-origin" label={c.origin} value={origin} options={origins} onChange={v => { setOrigin(v); setSource(null) }}/>
        {origin === 'CRITICAL_SPARE' && <Picker id="pr-proposal" label={c.CRITICAL_SPARE} kind="spare-proposals" params={'vesselId=' + vessel} value={source} required onChange={takeProposal}/>}
        {origin === 'WORK_ORDER' && <Picker id="pr-order" label={c.workOrder} kind="work-orders" params={'vesselId=' + vessel} value={source} required onChange={setSource}/>}</div>}
      <TextField id="pr-title" label={c.title} value={title} required onChange={v => { setTitle(v); setDirty(true) }}/>
      {lines.map((l, i) => <fieldset className="purchasing-form__line" key={i}><legend>{c.line} {i + 1}</legend>
        <div className="purchasing-form__row"><Picker id={`pr-item-${i}`} label={c.item} kind="parts" value={l.part} onChange={part => line(i, { part, itemId: part?.id ?? null, unit: part?.unit ?? null })}/>
          <TextField id={`pr-text-${i}`} label={c.freeText} value={l.itemId ? '' : l.description ?? ''} required={!l.itemId} disabled={!!l.itemId} onChange={description => line(i, { description })}/></div>
        <div className="purchasing-form__row"><TextField id={`pr-qty-${i}`} label={c.quantity} value={l.quantity ?? ''} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={quantity => line(i, { quantity })}/><TextField id={`pr-unit-${i}`} label={c.unit} value={l.unit ?? ''} max={16} disabled={!!l.itemId} onChange={unit => line(i, { unit })}/>
          <TextField id={`pr-need-${i}`} label={c.neededBy} value={l.neededBy ?? ''} type="date" onChange={neededBy => line(i, { neededBy })}/><SelectField id={`pr-urgency-${i}`} label={c.urgency} value={l.urgency ?? ''} empty={c.choose} options={data.urgencies.map(u => [u, word(c, u)])} onChange={v => line(i, { urgency: v || null })}/>
          <TextField id={`pr-cost-${i}`} label={c.costCentre} value={l.costCentre ?? ''} max={60} onChange={costCentre => line(i, { costCentre })}/></div>
        <TextField id={`pr-notes-${i}`} label={c.notes} value={l.notes ?? ''} max={500} onChange={v => line(i, { notes: v })}/>
        {lines.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset>)}
      <div><Button type="button" variant="outline" size="sm" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div>
      <TextField id="pr-notes" label={c.notes} value={notes} max={2000} multiline onChange={v => { setNotes(v); setDirty(true) }}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function RequisitionRecord({ row, cancel, session, go, reload }: { row: Requisition; cancel: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), quantity = (value: string | null, unit: string | null) => value === null ? <Absent c={c}/> : <Quantity value={value} unit={unit} language={language} c={c}/>
  return <><PageTop title={`${row.number} · ${row.title}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={<>
    {row.canEdit && <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button>}{row.canQuote && <Button onClick={() => go(`/app/purchase-rfqs/new?requisition=${row.id}`)}>{c.askQuotes}</Button>}</>}/>
    <CommandNote command={command} c={c} language={language}/>{row.missing.length > 0 && <p role="note" data-state="incomplete">{c.incomplete}</p>}
    <Section id="pr-details" title={c.details}><Facts rows={[[c.origin, word(c, row.origin)], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.notes, row.notes]]}/></Section>
    <Section id="pr-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.item, c.quantity, c.neededBy, c.urgency, c.costCentre, c.ordered, c.accepted]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{lineName(l)}{l.notes && <small>{l.notes}</small>}</td><td>{quantity(l.quantity, l.unit)}</td>
      <td>{l.neededBy ? dayText(l.neededBy, language) : <Absent c={c}/>}</td><td>{word(c, l.urgency)}</td><td>{l.costCentre ?? '—'}</td><td>{quantity(l.ordered, l.unit)}</td><td>{quantity(l.accepted, l.unit)}</td></tr>)}</Table></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={cancel} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/requisitions/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
