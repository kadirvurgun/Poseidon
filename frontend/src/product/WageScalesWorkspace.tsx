import { useCallback, useMemo, useState } from 'react'
import { NewRecordVesselField } from './NewRecordVessel'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { payrollApi, scaleComponents, type WageScale, type WageScaleLineInput, type WageScales } from './payroll-api'
import { usePayrollLanguage, type PayrollCopy } from './payroll-view'
import { endCommand, SupplyGrid, useSupplyPage } from './purchasing-list'
import { Amount, ashore, CommandNote, currencyOptions, editText, Facts, forbiddenText, FormActions, HistoryPanel, PageTop, ReadGate, routeVessel, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, useSupplyCommand, useSupplyList, vesselOrShore, withShore, word } from './purchasing-view'

// NP-14 wage scales: monthly amounts per rank and pay component, for one vessel or for the company, with the pro rata basis of part months. The
// figures are the company's own decision (POSEIDON proposes none); one person writes a version, another approves it, a change is the next version.
const base = '/app/wage-scales'
type Go = (href: string) => void
type FormProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
const around = (signal: AbortSignal) => payrollApi.scales('pageSize=1', signal)
const states = ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'SUPERSEDED', 'WITHDRAWN']
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const at = (path: string, vessel: string | null) => vessel === null ? path : `${path}?vesselId=${vessel}`
const place = (c: PayrollCopy, r: WageScale) => r.vesselId === null ? c.company : `${r.vesselCode} · ${r.vesselName}`

export function WageScalesWorkspace() {
  const { c } = usePayrollLanguage()
  return <EntityWorkspace base={base} title={c.t_scales} testId="wage-scales" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <ScaleList go={go}/>
    : route.view === 'new' ? <NewScale session={session} go={go} setDirty={setDirty}/> : <ScaleOne key={route.id} id={route.id} edit={route.edit} withdraw={route.action === 'withdraw'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function ScaleList({ go }: { go: Go }) {
  const { language, c } = usePayrollLanguage(), list = useSupplyPage(payrollApi.scales), data = list.data
  const columns = useMemo<GridColumn<WageScale>[]>(() => [
    { key: 'title', header: c.title, value: r => r.title, sortable: true }, { key: 'versionNo', header: c.versionNo, value: r => r.versionNo, align: 'end' },
    { key: 'currency', header: c.currency, value: r => r.currency, sortable: true }, { key: 'basis', header: c.proRata, value: r => r.proRataBasis ? word(c, r.proRataBasis, 'b_') : c.notConfigured },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }], [c])
  const vesselOf = useCallback((r: WageScale) => r.vesselId === null ? { vesselId: ashore, vesselCode: '—', vesselName: c.company } : vesselOrShore(c, r.vesselId, r.vesselCode ?? null, r.vesselName ?? null), [c])
  const vessels = useMemo(() => data ? withShore({ ...c, shore: c.company }, data.vessels, data.showsShore, data.canWriteShore) : [], [c, data]), writes = vessels.some(v => v.canWrite)
  const commands: GridCommand<WageScale>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) },
    endCommand(c, language, 'WITHDRAW', r => r.steps.find(s => s.action === 'WITHDRAW'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
  return <><PageTop title={c.t_scales} intro={c.i_scales} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="wage-scales" label={c.t_scales} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => r.title} onOpen={r => go(`${base}/${r.id}`)}
      onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} commands={commands}/>}</ReadGate></>
}
function NewScale(props: FormProps) {
  const { language } = usePayrollLanguage(), list = useSupplyList(around), revises = param('revises')
  if (revises) return <Revision id={revises} list={list} {...props}/>
  const vessel = routeVessel(param('vessel'))
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => (vessel === null ? param('vessel') === ashore && data.canWriteShore : data.vessels.find(v => v.id === vessel)?.canWrite)
    ? <ScaleForm data={data} row={null} from={null} vessel={vessel} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function Revision({ id, list, ...props }: FormProps & { id: string; list: ReturnType<typeof useSupplyList<WageScales>> }) {
  const { language } = usePayrollLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.scale(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{from => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data =>
    from.canRevise ? <ScaleForm data={data} row={null} from={from} vessel={from.vesselId ?? null} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>}</ReadGate>
}
function ScaleOne({ id, edit, withdraw, ...props }: FormProps & { id: string; edit: boolean; withdraw: boolean }) {
  const { language } = usePayrollLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.scale(id, signal), [id])), list = useSupplyList(around)
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <ScaleRecord key={row.version} row={row} withdraw={withdraw} session={props.session} go={props.go} reload={one.retry}/>
    : row.canEdit ? <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <ScaleForm key={row.version} data={data} row={row} from={null} vessel={row.vesselId ?? null} reload={one.retry} {...props}/>}</ReadGate> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
const emptyLine = (): WageScaleLineInput => ({ rank: '', component: 'BASIC', monthlyAmount: '' })
function ScaleForm({ data, row, from, vessel, session, go, reload, setDirty }: FormProps & { data: WageScales; row: WageScale | null; from: WageScale | null; vessel: string | null; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), source = row ?? from
  const [title, setTitle] = useState(source?.title ?? ''), [currency, setCurrency] = useState(source?.currency ?? ''), [basis, setBasis] = useState(source?.proRataBasis ?? ''), [notes, setNotes] = useState(source?.notes ?? '')
  const [lines, setLines] = useState<WageScaleLineInput[]>(() => source?.lines.map(l => ({ rank: l.rank, component: l.component, monthlyAmount: l.monthlyAmount })) ?? [emptyLine()])
  const line = (index: number, change: Partial<WageScaleLineInput>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${base}/${row.id}` : from ? `${base}/${from.id}` : base
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, ship = data.vessels.find(v => v.id === vessel)
  return <><PageTop title={row ? row.title : from ? `${c.newVersion}: ${from.title}` : c.t_scales} intro={ship ? `${ship.code} · ${ship.name}` : c.company} back={back} c={c} go={go}/>
    <form className="vessel-registry__section purchasing-form" onSubmit={e => {
      e.preventDefault()
      void command.send('PUT', at(`payroll/scales/${id}`, vessel), { expectedVersion: row?.version ?? 0, revisesId: from?.id ?? null, content: { title: title.trim(), currency, proRataBasis: basis || null, notes: textOrNull(notes),
        lines: lines.map(l => ({ rank: l.rank.trim(), component: l.component, monthlyAmount: l.monthlyAmount.trim() })) } }, () => { setDirty(false); reload(); go(`${base}/${id}`) })
    }}>
      <CommandNote command={command} c={c} language={language}/>
      {/* QA-007: the vessel is the first field of a new scale opened by New of the grid (never of a scale that is edited or revised). */}
      <NewRecordVesselField language={language} newRecord={row || from ? false : undefined}/>
      <p className="vessel-registry__hint">{c.scaleNote}</p>
      <TextField id="ws-title" label={c.title} value={title} required onChange={change(setTitle)}/>
      <div className="purchasing-form__row"><SelectField id="ws-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={change(setCurrency)}/>
        <SelectField id="ws-basis" label={c.proRata} value={basis} empty={c.notConfigured} hint={c.proRataHint} options={data.bases.map(b => [b, word(c, b, 'b_')] as const)} onChange={change(setBasis)}/></div>
      {lines.map((l, i) => <fieldset key={i} className="purchasing-form__line"><legend>{c.line} {i + 1}</legend><div className="purchasing-form__row">
        <TextField id={`ws-rank-${i}`} label={c.rank} value={l.rank} max={60} required onChange={rank => line(i, { rank })}/>
        <SelectField id={`ws-component-${i}`} label={c.component} value={l.component} required options={scaleComponents.map(k => [k, word(c, k, 'k_')] as const)} onChange={component => line(i, { component })}/>
        <TextField id={`ws-amount-${i}`} label={c.monthly} value={l.monthlyAmount} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={monthlyAmount => line(i, { monthlyAmount })}/></div>
        {lines.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset>)}
      <div><Button type="button" size="sm" variant="outline" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div>
      <TextField id="ws-notes" label={c.notes} value={notes} max={2000} multiline onChange={change(setNotes)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></form></>
}
function ScaleRecord({ row, withdraw, session, go, reload }: { row: WageScale; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session)
  return <><PageTop title={row.title} badge={<StateBadge c={c} code={row.state}/>} intro={place(c, row)} back={base} c={c} go={go} actions={<>
    {row.canEdit && <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button>}{row.canRevise && <Button variant="outline" onClick={() => go(`${base}/new?revises=${row.id}`)}>{c.newVersion}</Button>}</>}/>
    <CommandNote command={command} c={c} language={language}/>
    {row.provenance === 'SyntheticUnverified' && <p role="note" data-state="SYNTHETIC">{c.syntheticScale}</p>}
    {row.missing.length > 0 && <p role="note" data-state="INCOMPLETE">{c.missing}: {row.missing.map(m => word(c, m, 'mi_')).join(', ')}</p>}
    <Section id="ws-details" title={c.details}><Facts rows={[[c.versionNo, String(row.versionNo)], [c.currency, row.currency], [c.proRata, row.proRataBasis ? word(c, row.proRataBasis, 'b_') : <span key="n" data-state="NOT_CONFIGURED">{c.notConfigured}</span>],
      [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.notes, row.notes]]}/></Section>
    <Section id="ws-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.rank, c.component, c.monthly]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{l.rank}</td><td>{word(c, l.component, 'k_')}</td>
      <td><Amount value={l.monthlyAmount} currency={row.currency} language={language}/></td></tr>)}</Table></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={withdraw} onStep={(action, reason) => void command.send('POST', at(`payroll/scales/${row.id}/steps`, row.vesselId ?? null), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
