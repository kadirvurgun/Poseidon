import { DateTimeText } from '../components/DateTimeText'
import { NewRecordVesselField } from './NewRecordVessel'
import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DefinitionPanel, FormActionBar, RecordFormSection, type GridColumn } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, session as readSession, type Session } from './api'
import { fill } from './AnalyticsShell'
import { Confirm, planningCopy, say, showInstant } from './crew-planning-shared'
import type { HrCommand } from './hr-api'
import { HrNotice, HrState, useHrData } from './hr-shared'
import { factValue, RecordReferenceSelect, ReferenceNames, ReferenceText } from './RecordReferences'
import { causes, confirmedSteps, isBook, qualities, reasonSteps, shipRecordSave, shipRecordsApi, shipRecordStep,
  type FieldDef, type RecordKind, type RecordList, type ShipAmount, type ShipContent, type ShipRecord } from './ship-records-api'
import { useOnline } from './UatWorkspace'
import './hr.css'
import { presentTitle } from '../lib/synthetic-text'
import { businessProblemMessage, isVersionConflict } from './request-problem'
import { RecordHead } from './OperationRecordView'
import { ListGrid } from './ListGrid'
import type { RecordNav } from './operation-record-route'
import { CheckedForm } from './checked-form'
import { openField } from './form-rules'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { fieldErrorText, fixFieldsText, usePatternText } from '../components/patterns'

// SHIP-RECORD-BOOKS (62.02 §4-5, 62.01 §13-14, 60.01, 59.03): the record books and ship records behind nine command screens. Every value
// is what a person on board wrote; unknown stays unknown and a total with an unknown part is unknown. An electronic book is a company
// record: no screen here claims the acceptance of a flag State unless the company recorded that acceptance as its own document.
const ship = localizedCopy('ShipRecords_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy')
const copyOf = (language: Locale) => ({ ...planningCopy(language), ...ship[language] })
type Copy = ReturnType<typeof copyOf>
export const shipWord = (language: Locale, key: string): string | undefined => (copyOf(language) as Record<string, string>)[key]

// The kinds each screen keeps, and the command lists the panel replaces so that one record is never shown twice.
const screens: Readonly<Record<string, { kinds: readonly RecordKind[]; sections: readonly string[] }>> = {
  'environmental-ops': { kinds: ['OIL_PART_I', 'OIL_PART_II', 'GARBAGE', 'NLS', 'OTHER_ENVIRONMENTAL', 'BOOK_ACCEPTANCE'], sections: ['environmental_record_book'] },
  'environmental-records': { kinds: ['OIL_PART_I', 'OIL_PART_II', 'GARBAGE', 'NLS', 'OTHER_ENVIRONMENTAL', 'BOOK_ACCEPTANCE'], sections: ['environmental_record_book'] },
  'bwm-compliance': { kinds: ['BWM', 'BWM_CONTEXT', 'BOOK_ACCEPTANCE'], sections: ['ballast_records'] },
  'isps-security': { kinds: ['SECURITY'], sections: ['security_records'] },
  'loadline-control': { kinds: ['LOADLINE'], sections: ['loadline_measurement'] },
  'colreg-navigation': { kinds: ['NAVIGATION'], sections: ['navigation_observation'] },
  'ship-operations': { kinds: ['OPERATION'], sections: ['operation_plan'] },
  'seafarer-welfare': { kinds: ['WELFARE', 'DMLC'], sections: ['employment_agreements', 'wage_repatriation', 'welfare_inspections', 'medical_access', 'dmlc_records'] },
  'mlc-certification': { kinds: ['DMLC'], sections: ['dmlc_records'] },
}
// The sections of this screen the panel owns. The server leaves out a section the person may not read, so the panel only opens for a readable one.
export const shipSections = (screen: string, vessel: string | null, present: readonly string[]): readonly string[] =>
  vessel !== null && Object.hasOwn(screens, screen) ? screens[screen].sections.filter(s => present.includes(s)) : []
// A screen with several kinds offers only the kinds behind a readable section (welfare and DMLC records have their own right).
const kindsFor = (screen: string, sections: readonly string[]) => screens[screen].kinds.filter(k => screen !== 'seafarer-welfare' ||
  (k === 'DMLC' ? sections.includes('dmlc_records') : sections.some(s => s !== 'dmlc_records')))

/** The record books of a screen, in their order (UX-OPS-GRID: one grid per book). */
export const screenKinds = (screen: string): readonly RecordKind[] => screens[screen].kinds

type Notice = '' | 'done' | 'conflict' | 'refused' | 'denied' | 'failed' | 'uncertain'
// The same rules as the HR commands: one Idempotency-Key per command, a retry after an unknown outcome repeats exactly that command,
// and another account on the same browser is refused. The fields named by a refusal are kept, so the form can name the refused link.
function useShipCommand(user: Session | null, offline: boolean, onDone: (command: HrCommand) => void) {
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<Notice>(''), [code, setCode] = useState(''), [errors, setErrors] = useState<Record<string, string[]>>({})
  const [retained, setRetained] = useState<{ command: HrCommand } | null>(null), lock = useRef(false), mounted = useRef(true), uncertain = useRef<HrCommand | null>(null)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const run = useCallback(async (command: HrCommand) => {
    if (lock.current || offline || !navigator.onLine) return
    const replay = uncertain.current === command
    lock.current = true; setBusy(true); setNotice(''); setCode(''); setErrors({}); setRetained({ command })
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      const response = await fetch('/api/v1/' + command.path, { method: command.method, credentials: 'same-origin', signal: c.signal, cache: 'no-store',
        headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s.csrfToken, 'Idempotency-Key': command.key }, body: JSON.stringify(command.body) })
      if (!response.ok) {
        let body: { code?: unknown; missing?: unknown } = {}
        try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
        const missing = Array.isArray(body.missing) ? body.missing.filter((x): x is string => typeof x === 'string' && /^[a-z][a-z_]{1,63}$/.test(x)) : []
        throw new ApiError(response.status, typeof body.code === 'string' ? body.code : 'request_failed', Object.fromEntries(missing.map(f => [f, []])))
      }
      if (!mounted.current) return
      uncertain.current = null; setRetained(null); setNotice('done'); onDone(command)
    } catch (e) {
      if (!mounted.current) return
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422, 429].includes(e.status) && sent && !(replay && e.status === 429) || !sent && !replay
      uncertain.current = definite ? null : command
      if (definite) setRetained(null)
      setCode(e instanceof ApiError ? e.code : ''); setErrors(e instanceof ApiError ? e.errors : {})
      setNotice(!definite ? 'uncertain' : !(e instanceof ApiError) ? 'failed' : e.status === 409 && isVersionConflict(e.status, e.code) ? 'conflict'
        : [400, 409, 422, 429].includes(e.status) ? 'refused' : [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user, onDone])
  return { run, busy, notice, code, errors, retained, clear: useCallback(() => { uncertain.current = null; setRetained(null); setNotice(''); setCode(''); setErrors({}) }, []) }
}
type Ctx = { v: Copy; language: Locale; vessel: string; kind: RecordKind; disabled: boolean; run: (command: HrCommand) => Promise<void>; refresh: () => void; reload: number }

export function ShipRecordsPanel({ screen, sections, vessel, language }: { screen: string; sections: readonly string[]; vessel: string; language: Locale }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline(), kinds = kindsFor(screen, sections)
  const [kind, setKind] = useState<RecordKind>(kinds[0]), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [])
  const head = useHrData(`session:${reload}`, readSession), cmd = useShipCommand(head.data, offline, refresh)
  const title = sections.map(s => (dashboard[language] as Record<string, string>)[`sec_${s}`]).filter(Boolean)[0] ?? v.title
  const ctx: Ctx = { v, language, vessel, kind, reload, refresh, disabled: cmd.busy || offline || head.data === null || cmd.notice === 'uncertain', run: cmd.run }
  return <div className="hr-workspace" data-testid="ship-records">
    <HrNotice t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    <section className="technical-panel" aria-label={title} data-own={sections.join(' ')}><h2>{title}</h2>
      {/* DESIGN-02: the record books of the panel are compact toggle chips, not a tab row. */}
      {kinds.length > 1 && <div role="group" className="erp-filter-chips" aria-label={v.kinds}>{kinds.map(k => <Button key={k} type="button" size="sm" variant="outline" className="erp-filter-chip" aria-pressed={k === kind}
        data-kind={k} onClick={() => setKind(k)}>{say(v, 'k_' + k, k)}</Button>)}</div>}
      <p><Button type="button" variant="outline" size="sm" onClick={refresh}>{v.refresh}</Button></p>
      <KindView key={kind} ctx={ctx}/></section>
  </div>
}

// UX-OPS-GRID: one record of a page that opens on a grid, or the form of a new one.
export function ShipRecordPanel({ kind, vessel, language, nav }: { kind: RecordKind; vessel: string; language: Locale; nav: RecordNav }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline(), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  const at = useRef(nav)
  useEffect(() => { at.current = nav })
  // After a save, a new record and a closed form go to the record view; the steps of the view stay on it.
  const saved = useCallback((command: HrCommand) => { refresh(); const n = at.current, id = (command.body as { id?: unknown }).id
    if (n.record === 'new') { if (typeof id === 'string') n.go(n.href(id)) } else if (n.mode !== 'view') n.go(n.href(n.record)) }, [refresh])
  const head = useHrData(`session:${reload}`, readSession), cmd = useShipCommand(head.data, offline, saved), fresh = nav.record === 'new'
  const list = useHrData(`${vessel}:${kind}:0:${reload}`, signal => shipRecordsApi.list(vessel, kind, 0, signal)), data = list.data
  const ctx: Ctx = { v, language, vessel, kind, reload, refresh, disabled: cmd.busy || offline || head.data === null || cmd.notice === 'uncertain', run: cmd.run }
  return <section className="technical-panel hr-workspace" data-testid="ship-records" aria-label={say(v, 'k_' + kind, kind)}>
    <HrNotice t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    {(fresh || !data) && <RecordHead language={language} nav={nav} title={fresh ? `${v.newRecord}: ${say(v, 'k_' + kind, kind)}` : ''}/>}
    {!data ? <HrState t={v} loading={list.loading} error={list.error} retry={refresh}/>
      : !fresh ? <Detail ctx={ctx} id={nav.record} fields={data.fields} nav={nav}/>
      : data.canWrite ? <ReferenceNames vessel={vessel} kind={kind} records={[]}><RecordForm ctx={ctx} fields={data.fields} record={null} open onCancel={() => nav.go(nav.back)}/></ReferenceNames> : <p role="alert">{v.forbidden}</p>}
  </section>
}
/** The company acceptance, the signed lines and the export of one record book of the chosen vessel, under its grid. */
export function ShipBookPanel({ kind, vessel, language }: { kind: RecordKind; vessel: string; language: Locale }) {
  const v = useMemo(() => copyOf(language), [language]), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  const list = useHrData(`${vessel}:${kind}:${reload}`, signal => shipRecordsApi.list(vessel, kind, 0, signal)), title = say(v, 'k_' + kind, kind)
  const ctx: Ctx = { v, language, vessel, kind, reload, refresh, disabled: true, run: () => Promise.resolve() }
  if (list.error) return <section className="technical-panel hr-workspace" aria-label={title}><HrState t={v} loading={false} error={list.error} retry={refresh}/></section>
  return list.data?.book ? <section className="technical-panel hr-workspace" aria-label={title} data-book={kind}><ReferenceNames vessel={vessel} kind={kind} records={[]}><BookHead ctx={ctx} list={list.data}/></ReferenceNames></section> : null
}

const known = (c: ShipContent, key: string) => c.fields[key]?.state === 'Known' ? c.fields[key].value : null
const applies = (f: FieldDef, c: ShipContent) => f.whenField === null || f.whenValues!.includes(known(c, f.whenField) ?? '')
const optionText = (v: Copy, x: string) => say(v, 'o_' + x, say(v, 'k_' + x, x))
export const timeField = (kind: string) => ({ SECURITY: 'reported_at', LOADLINE: 'observed_at', NAVIGATION: 'observed_at', OPERATION: 'planned_start', WELFARE: 'inspected_at', DMLC: 'issued_on',
  BWM_CONTEXT: 'effective_from', BOOK_ACCEPTANCE: 'effective_from' } as Record<string, string>)[kind] ?? 'start_time'
const crewFields = ['officer', 'oow', 'lookout', 'master_called_person', 'pic', 'sso', 'mlc_seafarer']

function KindView({ ctx }: { ctx: Ctx }) {
  const { v, vessel, kind, reload, language } = ctx, [offset, setOffset] = useState(0), [open, setOpen] = useState<string | null>(null)
  const list = useHrData(`${vessel}:${kind}:${offset}:${reload}`, signal => shipRecordsApi.list(vessel, kind, offset, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  const picked = data.items.find(r => r.id === open), people = crewFields.filter(f => data.fields.some(x => x.key === f) && data.items.some(r => r.content.fields[f] !== undefined))
  const recordTitle = (r: ShipRecord) => `${r.category ? optionText(v, r.category) : say(v, 'k_' + kind, kind)} · ${r.occurredAt ? showInstant(language, r.occurredAt, v) : v.timeNotRecorded}`
  return <ReferenceNames vessel={vessel} kind={kind} records={data.items.map(i => i.content.fields)}>
    <p className="technical-note">{say(v, 'about_' + kind, '')}</p>
    {data.book && <BookHead ctx={ctx} list={data}/>}
    {data.canWrite && <RecordForm ctx={ctx} fields={data.fields} record={null}/>}
    {/* PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar"): the records of a book are the standard grid (search, sort, column filters, paging
        of the listed page; the server pages by 25). View opens the record with its steps beside the list. A person is shown by name and
        readable position, never by a technical code; a total with an unknown part stays unknown. */}
    <ListGrid id={`ship-records-${kind.toLowerCase()}`} label={say(v, 'k_' + kind, kind)} language={language} rows={data.items} rowKey={r => r.id} rowLabel={r => recordTitle(r)}
      onOpen={r => setOpen(r.id)} openOnClick activeKey={open} exportName={`ship-records-${kind.toLowerCase()}`} emptyText={<span data-state="empty">{v.nothing}</span>}
      columns={[
        { key: 'record', header: say(v, 'colRecord', say(v, 'k_' + kind, kind)), keep: true, value: r => r.category ? optionText(v, r.category) : say(v, 'k_' + kind, kind), sortable: true, filter: { kind: 'text' },
          cell: r => <bdi data-record={r.id}>{r.category ? optionText(v, r.category) : say(v, 'k_' + kind, kind)}</bdi> },
        { key: 'at', header: say(v, 'f_' + timeField(kind), say(v, 'colTime', '')), value: r => r.occurredAt ?? '', sortable: true, cell: r => r.occurredAt ? showInstant(language, r.occurredAt, v) : v.timeNotRecorded },
        ...people.map((field): GridColumn<ShipRecord> => ({ key: 'person_' + field, header: say(v, 'f_' + field, field),
          value: r => r.content.fields[field]?.state === 'Known' ? r.content.fields[field].value : null,
          cell: r => { const f = r.content.fields[field]; return f?.state === 'Known' ? factValue(field, f.value) : f?.state === 'Unknown' ? v.unknown : '—' } })),
        { key: 'state', header: say(v, 'colState', ''), value: r => r.state, text: r => say(v, 'st_' + r.state, r.state), sortable: true,
          filter: { kind: 'select', options: [...new Set(data.items.map(r => r.state))].map(s => ({ value: s, label: say(v, 'st_' + s, s) })) },
          cell: r => <><StateBadge v={v} state={r.state}/>{r.componentResult && <> <ResultBadge v={v} result={r.componentResult}/></>}</> },
        ...(isBook(kind) ? [{ key: 'total', header: v.total, value: (r: ShipRecord) => r.total ? `${r.total.quantity} ${r.total.unit}` : v.totalUnknown, cell: (r: ShipRecord) => <TotalText v={v} r={r}/> }] : []),
      ]}
      panel={picked ? <DefinitionPanel key={picked.id} title={recordTitle(picked)} eyebrow={say(v, 'k_' + kind, kind)} language={language} onClose={() => setOpen(null)} testId="ship-record-panel">
        <Detail ctx={ctx} id={picked.id} fields={data.fields}/></DefinitionPanel> : null}
      footer={(offset > 0 || data.hasMore) ? <p>{offset > 0 && <Button type="button" variant="outline" size="sm" onClick={() => setOffset(Math.max(0, offset - 25))}>{v.previous}</Button>}{' '}
        {data.hasMore && <Button type="button" variant="outline" size="sm" onClick={() => setOffset(offset + 25)}>{v.more}</Button>}</p> : undefined}/>
  </ReferenceNames>
}

// The book header: whose record it is, how far the pages are signed, and the export.
function BookHead({ ctx, list }: { ctx: Ctx; list: RecordList }) {
  const { v, language, vessel, kind } = ctx, b = list.book!
  return <div className="technical-note" data-acceptance={b.acceptanceState}>
    {b.acceptanceState === 'NOT_RECORDED' ? <p><strong>{v.acceptNone}</strong></p>
      : <><p><strong>{v.acceptRecorded}</strong></p>
        <dl className="hr-facts"><div><dt>{v.acceptedBy}</dt><dd><bdi>{b.acceptedBy}</bdi></dd></div>
          <div><dt>{v.f_acceptance_document}</dt><dd>{b.acceptanceDocument && <ReferenceText field="acceptance_document" value={b.acceptanceDocument}/>}</dd></div>
          <div><dt>{v.acceptedPeriod}</dt><dd><bdi><DateTimeText value={b.acceptedFrom} language={ctx.language}/> – <DateTimeText value={b.acceptedUntil} language={ctx.language} empty={v.openEnded}/></bdi></dd></div>
          {b.conditions && <div><dt>{v.f_conditions}</dt><dd><bdi>{b.conditions}</bdi></dd></div>}</dl></>}
    <p>{fill(v.linesSigned, { lines: b.lines, signed: b.signedLines })}{b.lastSignedAt && <> · {v.lastSigned}: {showInstant(language, b.lastSignedAt, v)}</>}</p>
    {list.canExport && <BookExport v={v} vessel={vessel} kind={kind}/>}
  </div>
}
// The lines of one period as a company copy. A refusal (too many lines, no right) is shown as a message and never saved as a file.
function BookExport({ v, vessel, kind }: { v: Copy; vessel: string; kind: RecordKind }) {
  const [from, setFrom] = useState(''), [to, setTo] = useState(''), [busy, setBusy] = useState(false), [failed, setFailed] = useState<string | null>(null)
  const invalid = from !== '' && to !== '' && to < from
  const download = async (e: FormEvent) => {
    e.preventDefault(); if (invalid || busy) return
    setBusy(true); setFailed(null)
    try {
      const response = await fetch(shipRecordsApi.exportHref(vessel, kind, from || null, to || null), { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'text/csv' } })
      if (!response.ok) {
        let body: { code?: unknown } = {}
        try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
        setFailed(typeof body.code === 'string' && /^[a-z_]{1,64}$/.test(body.code) ? body.code : 'request_failed'); return
      }
      const url = URL.createObjectURL(await response.blob()), link = document.createElement('a')
      link.href = url; link.download = `poseidon-${kind.toLowerCase().replaceAll('_', '-')}.csv`; link.click(); URL.revokeObjectURL(url)
    } catch { setFailed('request_failed') } finally { setBusy(false) }
  }
  // UXF-10: Export stays open; a reversed window is named on Export and nothing is read.
  return <CheckedForm className="hr-form" aria-label={v.export} onSubmit={e => void download(e)} data-export={kind}
    extra={[invalid && { fieldId: `export-${kind}-to`, label: v.exportTo, message: fieldErrorText({ to: ['end_before_start'] }, 'to') ?? '' }]}>
    <label>{v.exportFrom} <input id={`export-${kind}-from`} type="date" value={from} onChange={e => setFrom(e.target.value)}/></label>{' '}
    <label>{v.exportTo} <input id={`export-${kind}-to`} type="date" value={to} onChange={e => setTo(e.target.value)}/></label>{' '}
    <Button type="submit" size="sm" variant="outline" disabled={busy}>{v.export}</Button> <small>{v.exportNote}</small>
    {failed && <p role="alert" data-code={failed}>{v.exportFailed} {say(v, 'code_' + failed, '')}</p>}
  </CheckedForm>
}
function StateBadge({ v, state }: { v: Copy; state: string }) {
  return <Badge tone={state === 'VERIFIED' ? 'info' : ['RETRACTED', 'WITHDRAWN'].includes(state) ? 'neutral' : 'warning'} data-status={state}>{say(v, 'st_' + state, state)}</Badge>
}
// READY is the result of this component only; it is never shown as a release.
function ResultBadge({ v, result }: { v: Copy; result: string }) {
  return <Badge tone={result === 'NO_GO' ? 'danger' : result === 'READY' ? 'info' : 'warning'} data-result={result}>{say(v, 'r_' + result, result)}</Badge>
}
function TotalText({ v, r }: { v: Copy; r: ShipRecord }) {
  return r.total ? <span data-total={r.total.quantity}>{v.total}: <bdi>{r.total.quantity} {r.total.unit}</bdi></span>
    : <span data-total="unknown" data-gap={r.totalGap ?? ''}>{r.totalGap ? say(v, 'gap_' + r.totalGap, v.totalUnknown) : v.totalUnknown}</span>
}

function Content({ ctx, fields, content }: { ctx: Ctx; fields: FieldDef[]; content: ShipContent }) {
  const { v } = ctx, shown = fields.filter(f => content.fields[f.key] !== undefined)
  return <>{shown.length === 0 ? <p>{v.nothingWritten}</p> : <dl className="hr-facts">{shown.map(f => { const fact = content.fields[f.key]
    return <div key={f.key} data-field={f.key} data-fact={fact.state}><dt>{say(v, 'f_' + f.key, f.key)}</dt><dd>{fact.state === 'Known'
      ? <>{f.type === 'Select' ? optionText(v, fact.value!) : f.type === 'Instant' ? showInstant(ctx.language, fact.value ?? null, v) : <bdi>{factValue(f.key, fact.value)}</bdi>}{f.unit && ` ${f.unit}`}</>
      : <>{v.unknown}{fact.reason && <>: <bdi>{fact.reason}</bdi></>}</>}</dd></div> })}</dl>}
    {content.amounts.length > 0 && <table className="technical-table"><caption>{v.amounts}</caption><thead><tr><th>{v.tankOrName}</th><th>{v.quantity}</th><th>{v.unit}</th><th>{v.quality}</th></tr></thead>
      <tbody>{content.amounts.map((a, i) => <tr key={i}><td>{a.tankId ? <ReferenceText field="tank_id" value={a.tankId}/> : <bdi>{presentTitle(a.name)}</bdi>}</td>
        <td>{a.quantity ?? v.unknown}</td><td>{a.unit ?? v.notRecorded}</td><td>{say(v, 'q_' + a.quality, a.quality)}</td></tr>)}</tbody></table>}</>
}

const removeSteps: readonly string[] = ['WITHDRAW', 'RETRACT']
// With nav the record is a view of its own: its edit and its withdraw or retraction step open from the title row.
function Detail({ ctx, id, fields, nav }: { ctx: Ctx; id: string; fields: FieldDef[]; nav?: RecordNav }) {
  const { v, vessel, kind, reload, language } = ctx
  const read = useHrData(`${vessel}:${kind}:${id}:${reload}`, signal => shipRecordsApi.detail(vessel, kind, id, signal)), d = read.data
  if (!d) return <>{nav && <RecordHead language={language} nav={nav} title=""/>}<HrState t={v} loading={read.loading} error={read.error} retry={ctx.refresh}/></>
  const r = d.record, names = [r.content.fields, ...(r.accepted ? [r.accepted.fields] : []), ...d.history.map(h => h.content.fields)], removal = r.actions.find(a => removeSteps.includes(a))
  const head = nav && <RecordHead language={language} nav={nav} title={<bdi>{r.category ? optionText(v, r.category) : say(v, 'k_' + kind, kind)} · {r.occurredAt ? showInstant(language, r.occurredAt, v) : v.timeNotRecorded}</bdi>} badges={<StateBadge v={v} state={r.state}/>}
    edit={r.canEdit && nav.mode !== 'edit' ? () => nav.go(nav.href(r.id, 'edit')) : null} remove={removal && nav.mode !== 'remove' ? { label: say(v, 'a_' + removal, removal), run: () => nav.go(nav.href(r.id, 'remove')) } : null}/>
  if (nav?.mode === 'edit' && r.canEdit) return <ReferenceNames vessel={vessel} kind={kind} records={names}>{head}<RecordForm key={r.version} ctx={ctx} fields={fields} record={r} onCancel={() => nav.go(nav.href(r.id))}/></ReferenceNames>
  return <ReferenceNames vessel={vessel} kind={kind} records={names}>{head}
    {nav?.mode === 'remove' && removal && <Steps ctx={ctx} r={{ ...r, actions: [removal] }} open/>}
    <div className="hr-detail" data-detail={r.id}>
      <Content ctx={ctx} fields={fields} content={r.content}/>
      {isBook(kind) && <p><TotalText v={v} r={r}/></p>}
      {r.componentResult && <p>{v.componentResult}: <ResultBadge v={v} result={r.componentResult}/> <small>{v.componentNote}</small></p>}
      {r.componentResult && r.state !== 'VERIFIED' && <p className="technical-note" data-hold-note="">{v.holdNote}</p>}
      {kind === 'LOADLINE' && <p className="technical-note" data-method-note="">{v.methodNote}</p>}
      {r.missing.length > 0 && <div data-state="missing"><p>{v.missing}</p><ul>{r.missing.map(f => <li key={f} data-field={f}>{say(v, 'f_' + f, f)}</li>)}</ul></div>}
      {r.unknowns.length > 0 && <div data-state="unknown"><p>{v.unknowns}</p><ul>{r.unknowns.map(f => <li key={f} data-field={f}>{say(v, 'f_' + f, f)}</li>)}</ul></div>}
      {r.accepted && <details><summary>{v.accepted} ({r.acceptedRevision})</summary><Content ctx={ctx} fields={fields} content={r.accepted}/></details>}
      {r.entries.length > 0 && <section aria-label={v.entries}><h3>{v.entries}</h3><ol className="hr-list">{r.entries.map(e => <li key={e.sequence} data-line={e.sequence} data-signed={e.signedAt !== null}>
        {fill(v.line, { n: e.sequence })} · {fill(say(v, 'e_' + e.entryKind), { n: e.correctsSequence ?? '' })} · {showInstant(language, e.postedAt, v)}{e.postedByYou && ` · ${v.you}`} ·{' '}
        {e.signedAt ? <>{v.signed} {showInstant(language, e.signedAt, v)}{e.signedByYou && ` · ${v.you}`}</> : v.notSigned} <small><code dir="ltr">{e.hash.slice(0, 12)}</code></small></li>)}</ol></section>}
      {!nav && r.canEdit && <RecordForm ctx={ctx} fields={fields} record={r}/>}
      <Steps ctx={ctx} r={nav ? { ...r, actions: r.actions.filter(a => a !== removal) } : r}/>
      <section aria-label={v.stateHistory}><h3>{v.stateHistory}</h3><ol className="hr-list">{d.history.map(h => <li key={h.revision} data-revision={h.revision}>
        {h.revision} · {say(v, 'a_' + h.action, h.action)} <StateBadge v={v} state={h.state}/> · {showInstant(language, h.savedAt, v)} · {h.actorIsYou ? v.you : v.otherPerson}
        {h.cause && <> · {say(v, 'c_' + h.cause, h.cause)}</>}{h.reason && <><br/><bdi>{h.reason}</bdi></>}
        {['SAVE', 'CORRECT', 'VERIFY'].includes(h.action) && <details><summary>{v.versionText}</summary><Content ctx={ctx} fields={fields} content={h.content}/></details>}</li>)}</ol></section>
    </div>
  </ReferenceNames>
}

// A decision, a return and a retraction carry the reason of the person who takes them; verifying and signing are confirmed first.
function Steps({ ctx, r, open }: { ctx: Ctx; r: ShipRecord; open?: boolean }) {
  const { v, vessel, kind, disabled, run } = ctx, send = (action: string, cause: string | null, reason: string | null) =>
    void run(shipRecordStep(vessel, kind, r.id, r.version, action, cause, reason, confirmedSteps.includes(action)))
  return <div className="technical-actions">{r.actions.map(action => reasonSteps.includes(action)
    ? <ReasonStep key={action} open={open} ctx={ctx} id={r.id} action={action} withCause={action === 'RETRACT'} onSend={(cause, reason) => send(action, cause, reason)}/>
    : <Confirm key={action} t={v} label={say(v, 'a_' + action, action)} disabled={disabled} strong={confirmedSteps.includes(action)} onConfirm={() => send(action, null, null)}/>)}</div>
}
function ReasonStep({ ctx, id, action, withCause, onSend, open }: { open?: boolean; ctx: Ctx; id: string; action: string; withCause: boolean; onSend: (cause: string | null, reason: string | null) => void }) {
  const { v, disabled } = ctx, [reason, setReason] = useState(''), [cause, setCause] = useState(''), label = say(v, 'a_' + action, action), base = `step-${action}-${id}`
  const valid = reason.trim().length >= 10 && (!withCause || cause !== '')
  // UXF-10: the step button stays open; a missing cause or a reason shorter than 10 characters is named on press and nothing is sent.
  return <details className="hr-form" open={open}><summary>{label}</summary><CheckedForm aria-label={label} onSubmit={e => { e.preventDefault(); if (valid && !disabled) onSend(withCause ? cause : null, reason.trim()) }}
    extra={[withCause && cause === '' && openField(base + '-cause', v.cause, 'required'), reason.trim().length < 10 && openField(base + '-reason', v.reason, 10)]}>
    {withCause && <p><label htmlFor={base + '-cause'}>{v.cause} *</label><select id={base + '-cause'} value={cause} onChange={e => setCause(e.target.value)}><option value="">{v.choose}</option>
      {causes.map(c => <option key={c} value={c}>{say(v, 'c_' + c, c)}</option>)}</select></p>}
    <p><label htmlFor={base + '-reason'}>{v.reason} *</label><textarea id={base + '-reason'} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)} aria-describedby={base + '-hint'}/>
      <small id={base + '-hint'}>{v.reasonHint}</small></p>
    <Button type="submit" disabled={disabled}>{label}</Button></CheckedForm></details>
}

// The editor writes Known with a value, Unknown with a reason, or leaves a field unanswered. Times are UTC.
type FactDraft = { mode: '' | 'Known' | 'Unknown'; value: string; reason: string; original: string | null }
type AmountDraft = { by: 'tank' | 'name'; tankId: string; name: string; quantity: string; unit: string; quality: typeof qualities[number] }
const toInput = (f: FieldDef, value: string | null) => value === null ? '' : f.type === 'Instant' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value) ? value.slice(0, 16) : value
const fromInput = (f: FieldDef, d: FactDraft) => f.type === 'Instant' ? d.original !== null && toInput(f, d.original) === d.value ? d.original : /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(d.value) ? d.value + 'Z' : d.value : d.value.trim()
function RecordForm({ ctx, fields, record, open, onCancel }: { ctx: Ctx; fields: FieldDef[]; record: ShipRecord | null; open?: boolean; onCancel?: () => void }) {
  const { v, vessel, kind, disabled, run } = ctx, id = useMemo(() => record?.id ?? crypto.randomUUID(), [record]), base = `ship-${kind}-${id}`
  const initialFacts = (): Record<string, FactDraft> => Object.fromEntries(fields.map(f => { const fact = record?.content.fields[f.key]
    return [f.key, { mode: fact?.state ?? '', value: toInput(f, fact?.value ?? null), reason: fact?.reason ?? '', original: fact?.value ?? null }] }))
  const initialAmounts = (): AmountDraft[] => (record?.content.amounts ?? []).map(a => ({ by: a.tankId ? 'tank' : 'name', tankId: a.tankId ?? '', name: a.name ?? '', quantity: a.quantity ?? '',
    unit: a.unit ?? (kind === 'BWM' ? 'm3' : ''), quality: a.quality }))
  const [facts, setFacts] = useState<Record<string, FactDraft>>(initialFacts)
  const [amounts, setAmounts] = useState<AmountDraft[]>(initialAmounts)
  const [invalid, setInvalid] = useState<string[]>([]), [tries, setTries] = useState(0), pt = usePatternText(), [empty, setEmpty] = useState(false)
  // UXF-10: Save stays open; a Known answer without a value and an amount without a tank or a name are named in the summary on top of the form.
  const problems = invalid.map(key => key === 'amounts' ? { fieldId: `${base}-amounts`, label: v.amounts, message: v.required } : { fieldId: `${base}-${key}`, label: say(v, 'f_' + key, key), message: v.required })
  const draft: ShipContent = { fields: Object.fromEntries(Object.entries(facts).filter(([, d]) => d.mode === 'Known').map(([k, d]) => [k, { state: 'Known' as const, value: d.value, reason: null }])), amounts: [] }
  const shown = fields.filter(f => applies(f, draft)), set = (key: string, patch: Partial<FactDraft>) => setFacts(x => ({ ...x, [key]: { ...x[key], ...patch } }))
  const day = (() => { const f = fields.find(x => x.key === timeField(kind)), d = f && facts[f.key]; return d?.mode === 'Known' && /^\d{4}-\d{2}-\d{2}/.test(d.value) ? d.value.slice(0, 10) : null })()
  const submit = (e: FormEvent) => {
    e.preventDefault(); if (disabled) return
    const bad: string[] = [], out: ShipContent['fields'] = {}
    for (const f of shown) {
      const d = facts[f.key]
      if (d.mode === 'Known') { const value = fromInput(f, d); if (!value) bad.push(f.key); else out[f.key] = { state: 'Known', value, reason: null } }
      else if (d.mode === 'Unknown') out[f.key] = { state: 'Unknown', value: null, reason: d.reason.trim() || null }
    }
    const rows: ShipAmount[] = amounts.map(a => ({ tankId: a.by === 'tank' ? a.tankId || null : null, name: a.by === 'name' ? a.name.trim() || null : null,
      quantity: a.quality === 'MISSING' ? null : a.quantity.trim() || null, unit: a.unit.trim() || null, quality: a.quality }))
    if (rows.some(a => a.tankId === null && a.name === null)) bad.push('amounts')
    setInvalid(bad)
    if (bad.length > 0) setTries(n => n + 1)
    // UAT QA-005: a draft may stay incomplete, but one that states no Known fact and no amount is not saved (server: 422 record_identity_missing).
    const nothing = bad.length === 0 && rows.length === 0 && !Object.values(out).some(f => f.state === 'Known'); setEmpty(nothing)
    if (nothing) return
    if (bad.length === 0) void run(shipRecordSave(vessel, kind, id, record?.version ?? null, { fields: out, amounts: rows }))
  }
  // PO6-D: Cancel drops what was typed and closes the form; a form of its own page goes back to the record or the list.
  const box = useRef<HTMLDetailsElement>(null)
  const cancel = () => { setFacts(initialFacts()); setAmounts(initialAmounts()); setInvalid([]); if (box.current && !open && record === null) box.current.open = false; onCancel?.() }
  const field = (f: FieldDef) => { const d = facts[f.key], fid = `${base}-${f.key}`, label = say(v, 'f_' + f.key, f.key) + (f.need === 'OPTIONAL' ? '' : ' *'), bad = invalid.includes(f.key)
    return <div key={f.key} className="form-field" data-field={f.key} data-need={f.need} data-size={f.type === 'Narrative' ? 'full' : undefined}>
      <span id={fid + '-label'} className="form-field__label">{label}{f.unit && <small> ({f.unit})</small>}</span>
      <select aria-label={fill(v.answerOf, { field: label })} value={d.mode} onChange={e => set(f.key, { mode: e.target.value as FactDraft['mode'] })}>
        <option value="">{v.notAnswered}</option><option value="Known">{v.known}</option><option value="Unknown">{v.unknown}</option></select>
      {d.mode === 'Known' && (f.type === 'Reference'
        ? <RecordReferenceSelect id={fid} vessel={vessel} kind={kind} field={f.key} label={label} value={d.value || null} disabled={disabled} invalid={bad}
          depends={crewFields.includes(f.key) ? { date: day } : {}} onChange={value => set(f.key, { value })}/>
        : f.type === 'Select' ? <select id={fid} aria-label={label} aria-invalid={bad} value={d.value} onChange={e => set(f.key, { value: e.target.value })}><option value="">{v.choose}</option>
          {f.options.map(o => <option key={o} value={o}>{optionText(v, o)}</option>)}</select>
        : f.type === 'Narrative' ? <textarea id={fid} aria-label={label} aria-invalid={bad} maxLength={4000} value={d.value} onChange={e => set(f.key, { value: e.target.value })}/>
        : <input id={fid} aria-label={label} aria-invalid={bad} autoComplete="off" value={d.value} onChange={e => set(f.key, { value: e.target.value })}
          type={f.type === 'Instant' ? 'datetime-local' : f.type === 'Date' ? 'date' : 'text'} inputMode={f.type === 'Number' ? 'decimal' : undefined} maxLength={f.type === 'Text' ? 200 : 40}/>)}
      {d.mode === 'Unknown' && <input aria-label={fill(v.reasonOf, { field: label })} placeholder={v.unknownReason} maxLength={1000} value={d.reason} onChange={e => set(f.key, { reason: e.target.value })}/>}
      {bad && <small data-invalid>{v.required}</small>}</div> }
  // PO6-D: a long record is split into titled sections that stand in two columns on a wide screen: what the record needs, what may be added, the narratives.
  const groups = [[v.secMain, shown.filter(f => f.need !== 'OPTIONAL' && f.type !== 'Narrative')], [v.secMore, shown.filter(f => f.need === 'OPTIONAL' && f.type !== 'Narrative')],
    [v.secNotes, shown.filter(f => f.type === 'Narrative')]] as const
  return <details ref={box} className="hr-form" open={open || record !== null}><summary>{record ? v.editRecord : v.newRecord}</summary>
    <form className="form-sheet" aria-label={record ? v.editRecord : v.newRecord} noValidate onSubmit={submit}>{empty && <p role="alert" data-testid="record-identity-missing">{businessProblemMessage('record_identity_missing', ctx.language)}</p>}
      <FormErrorSummary title={fixFieldsText(pt, problems.length)} errors={problems} attempt={tries}/>
      {/* QA-007: the vessel is the first field of a new record opened by New of the grid (never of a record that is edited). */}
      <NewRecordVesselField language={ctx.language} newRecord={record ? false : undefined}/>
      <p className="form-section__description">{v.draftNote} {v.utcHint}</p>
      {groups.map(([title, list]) => list.length > 0 && <RecordFormSection key={title} columns title={title}>{list.map(field)}</RecordFormSection>)}
      {isBook(kind) && <RecordFormSection columns="rows" title={v.amounts} description={v.amountsNote}><div id={`${base}-amounts`} data-field="amounts" className="ship-amounts">
        {amounts.map((a, i) => { const patch = (p: Partial<AmountDraft>) => setAmounts(x => x.map((y, n) => n === i ? { ...y, ...p } : y)), aid = `${base}-amount-${i}`
          return <div key={i} className="technical-actions" data-amount={i}>
            <select aria-label={v.tankOrName} value={a.by} onChange={e => patch({ by: e.target.value as AmountDraft['by'] })}><option value="tank">{v.tank}</option><option value="name">{v.namedAmount}</option></select>
            {a.by === 'tank' ? <RecordReferenceSelect id={aid} vessel={vessel} kind={kind} field="tank_id" label={v.tank} value={a.tankId || null} known={false} disabled={disabled} onChange={tankId => patch({ tankId })}/>
              : <input aria-label={v.namedAmount} maxLength={200} value={a.name} onChange={e => patch({ name: e.target.value })}/>}
            <select aria-label={v.quality} value={a.quality} onChange={e => patch({ quality: e.target.value as AmountDraft['quality'] })}>{qualities.map(q => <option key={q} value={q}>{say(v, 'q_' + q, q)}</option>)}</select>
            {a.quality !== 'MISSING' && <input aria-label={v.quantity} inputMode="decimal" maxLength={20} value={a.quantity} onChange={e => patch({ quantity: e.target.value })}/>}
            <input aria-label={v.unit} maxLength={24} value={a.unit} readOnly={kind === 'BWM'} onChange={e => patch({ unit: e.target.value })}/>
            <Button type="button" variant="outline" size="sm" onClick={() => setAmounts(x => x.filter((_, n) => n !== i))}>{v.remove}</Button></div> })}
        {/* PO6-D: the add button keeps the height of a small button: it stands in a row of its own and is never stretched by the grid of the form. */}
        {amounts.length < 100 && <div className="technical-actions" data-add-amount=""><Button type="button" variant="outline" size="sm" onClick={() => setAmounts(x => [...x, { by: 'tank', tankId: '', name: '', quantity: '', unit: kind === 'BWM' ? 'm3' : '', quality: 'MEASURED' }])}>{v.addAmount}</Button></div>}
        {invalid.includes('amounts') && <small data-invalid>{v.required}</small>}</div></RecordFormSection>}
      <FormActionBar language={ctx.language} onCancel={cancel} saveDisabled={disabled} problems={problems}/>
    </form></details>
}

