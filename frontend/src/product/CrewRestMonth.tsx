import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import './crew-rest-month.css'
import { SystemValue } from '../components/CodeLabel'
import { DataTable } from '../components/patterns/DataTable'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { HrState, useHrData } from './hr-shared'
import { crewPath, gridSegments, monthDays, monthEndMs, monthStartIso, planningCommand, restRecordApi, type Member, type RestAuthorization, type RestDay, type RestException, type RestSignature } from './crew-planning-api'
import { choices, hours, memberText, RecordState, say, showInstant, Steps, type Ctx } from './crew-planning-shared'

// NP-04 (MLC 2006 Standard A2.3, STCW Code A-VIII/1): the monthly record of hours of rest of one seafarer in half-hour cells, the checks of every day under the approved company
// rule, the signatures of the seafarer and of the master, A2.3.14 exceptions decided by a second person, the vessel's breach list and audited CSV/PDF copies.
// A cell that nobody entered is unknown and never rest. Without an approved rule no day is shown as compliant.
const thisMonth = () => new Date().toISOString().slice(0, 7)
const brushes = ['R', 'W', 'U'] as const
const cellTone: Record<string, string> = { W: 'rest-cell--work', R: 'rest-cell--rest', U: 'rest-cell--unknown', M: 'rest-cell--mixed' }

function DayResult({ ctx, day }: { ctx: Ctx; day: RestDay | undefined }) {
  const { t } = ctx
  if (!day) return <span data-state="not-begun">–</span>
  const tone = day.state === 'NON_COMPLIANT' ? 'danger' : day.state === 'COMPLIANT' ? 'neutral' : 'warning'
  return <Badge tone={tone} data-day-state={day.state}>{day.state === 'COMPLIANT' ? t.rr_dayWithin : day.state === 'NON_COMPLIANT' ? t.rr_dayBreach : t.rr_dayUnknown} <SystemValue value={day.reason}/></Badge>
}

export function RestMonthRecord({ ctx, people }: { ctx: Ctx; people: Member[] }) {
  const { t, vessel, reload, refresh } = ctx
  const [assignment, setAssignment] = useState(people[0]?.assignmentId ?? ''), [month, setMonth] = useState(thisMonth)
  const { data, error, loading } = useHrData(assignment ? `rest-month:${vessel}:${assignment}:${month}:${reload}` : null, signal => restRecordApi.month(vessel, assignment, month, signal))
  return <section aria-label={t.rr_title} className="rest-month"><h2>{t.rr_title}</h2>
    <p>{t.rr_hint}</p>
    <div className="rest-month__pick">
      <EnterpriseField label={t.rr_person} htmlFor="rest-month-person"><select id="rest-month-person" value={assignment} onChange={e => setAssignment(e.target.value)}>
        {people.map(m => <option key={m.assignmentId} value={m.assignmentId}>{memberText(t, m)}</option>)}</select></EnterpriseField>
      <EnterpriseField label={t.rr_month} htmlFor="rest-month-month"><input id="rest-month-month" type="month" value={month} max={thisMonth()} onChange={e => e.target.value && setMonth(e.target.value)}/></EnterpriseField>
    </div>
    {!assignment ? <p data-state="empty">{t.noMembers}</p> : !data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <MonthBody key={`${data.month}:${data.ledger?.version ?? 'new'}`} ctx={ctx} view={data}/>}
    <RestAuthorizations ctx={ctx} people={people}/>
  </section>
}

function MonthBody({ ctx, view }: { ctx: Ctx; view: NonNullable<Awaited<ReturnType<typeof restRecordApi.month>>> }) {
  const { t, vessel, run, disabled, language } = ctx
  // Times off the half hour or mixed cells would be lost by a save from the grid: such a record is edited with the period form only.
  const l = view.ledger, open = view.canWrite && (!l || l.state === 'DRAFT' || l.state === 'RETURNED'), gridSafe = view.aligned && !view.grid.some(row => row.includes('M')), editable = open && gridSafe
  const days = monthDays(view.month), [grid, setGrid] = useState<string[]>(() => view.grid.length === days ? view.grid : Array.from({ length: days }, () => 'U'.repeat(48)))
  const [brush, setBrush] = useState<typeof brushes[number]>('R'), painting = useRef(false), [id] = useState(() => l?.id ?? crypto.randomUUID())
  // One tab stop for the whole grid; the arrow keys move between cells (roving tabindex).
  const [focus, setFocus] = useState(0), table = useRef<HTMLTableElement>(null)
  const move = (e: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -48, ArrowDown: 48, Home: -(index % 48), End: 47 - index % 48 }[e.key]
    if (step === undefined) return
    const next = index + step; e.preventDefault()
    if (next < 0 || next >= grid.length * 48) return
    setFocus(next); table.current?.querySelector<HTMLButtonElement>(`[data-cell-index="${next}"]`)?.focus()
  }
  useEffect(() => { const stop = () => { painting.current = false }; window.addEventListener('pointerup', stop); return () => window.removeEventListener('pointerup', stop) }, [])
  const paint = (d: number, c: number) => setGrid(g => g.map((row, i) => i === d && row[c] !== brush ? row.slice(0, c) + brush + row.slice(c + 1) : row))
  const copyPrevious = (d: number) => setGrid(g => g.map((row, i) => i === d && d > 0 ? g[d - 1] : row))
  const save = () => {
    const end = monthEndMs(view.month, Date.now()), start = Date.parse(monthStartIso(view.month))
    if (disabled || end <= start) return
    void run(planningCommand(crewPath(vessel, 'work-rest/ledgers'), { id, expectedVersion: l?.version ?? null, assignmentId: view.member.assignmentId, coverageStart: monthStartIso(view.month),
      coverageEnd: new Date(end).toISOString().replace('.000Z', 'Z'), segments: gridSegments(view.month, grid, end), sourceReference: null }))
  }
  const sign = (role: string) => l && void run(planningCommand(crewPath(vessel, `work-rest/ledgers/${l.id}/signatures`), { expectedVersion: l.version, role }))
  const draft = l && (l.state === 'DRAFT' || l.state === 'RETURNED'), actions = l ? [...draft && view.canWrite ? ['SUBMIT'] : [], ...l.state === 'SUBMITTED' && view.canVerify ? ['VERIFY', 'RETURN'] : [],
    ...l.state === 'VERIFIED' && view.canWrite ? ['REOPEN'] : []] : []
  const local = (row: string) => [...row].reduce((s, c) => ({ ...s, [c]: (s[c] ?? 0) + 1800 }), {} as Record<string, number>)
  return <>
    <p data-state={view.ruleState === 'APPROVED' ? 'rule-approved' : 'rule-review'}>{view.ruleState === 'APPROVED' ? t.ruleApproved : t.rr_ruleReview} <SystemValue value={view.ruleReason}/></p>
    {l ? <p>{t.rr_record}: <RecordState t={t} state={l.state}/> · {t.rr_revision} {l.revision}{view.contentRevision !== null && <> · {t.rr_contentRevision} {view.contentRevision}</>}</p> : <p data-state="empty">{t.rr_noRecord}</p>}
    {!open && l && <p role="status">{t.rr_readOnly}</p>}
    {open && !gridSafe && <p role="status" data-state="unaligned">{t.rr_unaligned}</p>}
    {editable && <div className="rest-month__brush" role="radiogroup" aria-label={t.rr_brush}>{t.rr_brush}: {brushes.map(b =>
      <label key={b}><input type="radio" name="rest-brush" checked={brush === b} onChange={() => setBrush(b)}/> <span className={'rest-cell ' + cellTone[b]} aria-hidden="true"/> {say(t, 'rr_cell_' + b)}</label>)}</div>}
    <div className="rest-month__scroll"><table ref={table} className="rest-grid" aria-label={t.rr_title}>
      <thead><tr><th scope="col">{t.rr_day}</th>{Array.from({ length: 24 }, (_, h) => <th key={h} scope="col" colSpan={2}>{String(h).padStart(2, '0')}</th>)}
        <th scope="col">{t.rr_rest}</th><th scope="col">{t.rr_work}</th><th scope="col">{t.rr_unknown}</th><th scope="col">{t.rr_periods}</th><th scope="col">{t.rr_longest}</th><th scope="col">{t.rr_result}</th>{editable && <th scope="col"/>}</tr></thead>
      <tbody>{grid.map((row, d) => { const server = view.days[d], sums = local(row); return <tr key={d} data-day={d + 1}>
        <th scope="row">{String(d + 1).padStart(2, '0')}</th>
        {[...row].map((cell, c) => <td key={c} className={'rest-cell ' + cellTone[cell]} data-cell={cell} title={`${String(Math.floor(c / 2)).padStart(2, '0')}:${c % 2 ? '30' : '00'} ${say(t, 'rr_cell_' + cell)}`}
          onPointerDown={editable ? e => { e.preventDefault(); painting.current = true; paint(d, c) } : undefined} onPointerEnter={editable ? () => { if (painting.current) paint(d, c) } : undefined}>
          {editable ? <button type="button" className="rest-cell__button" data-cell-index={d * 48 + c} tabIndex={d * 48 + c === focus ? 0 : -1} onFocus={() => setFocus(d * 48 + c)}
            aria-label={`${d + 1} ${String(Math.floor(c / 2)).padStart(2, '0')}:${c % 2 ? '30' : '00'} ${say(t, 'rr_cell_' + cell)}`}
            onKeyDown={e => { if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); paint(d, c) } else move(e, d * 48 + c) }}/> : <span className="sr-only">{say(t, 'rr_cell_' + cell)}</span>}</td>)}
        <td>{hours(sums.R ?? 0, t)}</td><td>{hours(sums.W ?? 0, t)}</td><td>{hours((sums.U ?? 0) + (sums.M ?? 0), t)}</td><td>{server?.restPeriods ?? '–'}</td><td>{server ? hours(server.longestRestSeconds, t) : '–'}</td>
        <td><DayResult ctx={ctx} day={server}/></td>
        {editable && <td>{d > 0 && <Button type="button" variant="outline" size="sm" onClick={() => copyPrevious(d)}>{t.rr_copyPrevious}</Button>}</td>}</tr> })}</tbody></table></div>
    {editable && <EnterpriseActions layout="form" aria-label={t.rr_title}><Button type="button" disabled={disabled} onClick={save}>{t.rr_save}</Button></EnterpriseActions>}
    {l && <Steps ctx={ctx} id={l.id} path={crewPath(vessel, `work-rest/ledgers/${l.id}/state`)} version={l.version} actions={actions}/>}
    <section aria-label={t.rr_signatures}><h3>{t.rr_signatures}</h3><p>{t.rr_signNote}</p><p className="config-hint" data-testid="master-appointment-note">{t.rr_masterAppointment}</p>
      <ul className="hr-list">{(['SEAFARER', 'MASTER'] as const).map(role => { const s = view.signatures.find(x => x.current && x.role === role); return <li key={role} data-signature={role}>
        {say(t, 'rr_role_' + role)}: {s ? <>{s.signerName ?? t.otherPerson}{s.signerIsYou && <> ({t.you})</>} · {showInstant(language, s.signedAt, t)}
          <Appointment s={s} t={t}/></> : <span data-state="unsigned">{t.rr_notSigned}</span>}</li> })}
        {view.signatures.filter(s => !s.current).map(s => <li key={s.id} data-state="earlier">{say(t, 'rr_role_' + s.role)} · {t.rr_earlier} {s.contentRevision} · {showInstant(language, s.signedAt, t)}
          <Appointment s={s} t={t}/></li>)}</ul>
      {view.canSignAsSeafarer && <Button type="button" disabled={disabled} onClick={() => sign('SEAFARER')}>{t.rr_signSeafarer}</Button>}{' '}
      {view.canSignAsMaster && <Button type="button" disabled={disabled} onClick={() => sign('MASTER')} data-testid={view.signAsDelegate ? 'sign-on-behalf' : 'sign-master'}>{view.signAsDelegate ? t.rr_signOnBehalf : t.rr_signMaster}</Button>}
    </section>
    {l && <p className="rest-month__export"><a className="config-link-button" href={restRecordApi.exportHref(vessel, l.id, 'csv')} download>{t.rr_exportCsv}</a>{' '}
      <a className="config-link-button" href={restRecordApi.exportHref(vessel, l.id, 'pdf')} download>{t.rr_exportPdf}</a></p>}
    {view.exceptions.length > 0 && <ExceptionList ctx={ctx} rows={view.exceptions} decide={false}/>}
  </>
}

function ExceptionList({ ctx, rows, decide }: { ctx: Ctx; rows: RestException[]; decide: boolean }) {
  const { t, vessel, run, disabled, language } = ctx
  const step = (e: RestException, decision: string, reason: string | null) => void run(planningCommand(crewPath(vessel, `work-rest/exceptions/${e.id}/decision`), { expectedVersion: e.version, decision, reason }))
  return <section aria-label={t.rr_exceptions}><h3>{t.rr_exceptions}</h3><ul className="hr-list">{rows.map(e => <li key={e.id} data-exception={e.state}>
    <Badge tone={e.state === 'APPROVED' ? 'neutral' : 'warning'}>{say(t, 'rr_ex_' + e.state)}</Badge> {say(t, 'rr_basis_' + e.basis)} · {showInstant(language, e.periodStart, t)} – {showInstant(language, e.periodEnd, t)}
    <br/><bdi>{e.reason}</bdi>{e.decisionReason && <><br/><bdi>{e.decisionReason}</bdi></>}
    {decide && e.state === 'REQUESTED' && !e.requestedByYou && <DecisionForm ctx={ctx} onSend={(d, r) => step(e, d, r)} disabled={disabled}/>}
    {decide && e.state === 'REQUESTED' && e.requestedByYou && <p role="status">{t.rr_secondPerson}</p>}</li>)}</ul></section>
}

function DecisionForm({ ctx, onSend, disabled }: { ctx: Ctx; onSend: (decision: string, reason: string | null) => void; disabled: boolean }) {
  const { t } = ctx, [reason, setReason] = useState(''), [checked, setChecked] = useState(false)
  return <div className="rest-month__decision"><EnterpriseField label={t.rr_reason} htmlFor="rest-ex-decision"><input id="rest-ex-decision" value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></EnterpriseField>
    <label><input type="checkbox" checked={checked} onChange={e => setChecked(e.target.checked)}/> {t.reviewed}</label>{' '}
    <Button type="button" disabled={disabled || !checked} onClick={() => onSend('APPROVE', reason.trim() || null)}>{t.rr_approve}</Button>{' '}
    <Button type="button" variant="outline" disabled={disabled || !reason.trim()} onClick={() => onSend('REJECT', reason.trim())}>{t.rr_reject}</Button></div>
}

// The fields hold UTC wall time, like the other work/rest forms.
const toIso = (v: string) => { const iso = (v.length === 16 ? v + ':00' : v.slice(0, 19)) + 'Z'; return Number.isNaN(Date.parse(iso)) ? null : iso }

function ExceptionForm({ ctx, people, bases }: { ctx: Ctx; people: Member[]; bases: string[] }) {
  const { t, vessel, run, disabled } = ctx
  // One id per form: a retry can never create a second exception; a saved request reloads the page and the form starts again with a new id.
  const [id] = useState(() => crypto.randomUUID()), [assignment, setAssignment] = useState(''), [from, setFrom] = useState(''), [to, setTo] = useState(''), [basis, setBasis] = useState(''), [reason, setReason] = useState('')
  const [invalid, setInvalid] = useState(false)
  const send = (e: FormEvent) => {
    e.preventDefault(); if (disabled) return
    const a = toIso(from), b = toIso(to), ok = !!assignment && !!a && !!b && Date.parse(b) > Date.parse(a) && Date.parse(b) - Date.parse(a) <= 7 * 86400000 && Date.parse(a) <= Date.now() && !!basis && !!reason.trim()
    setInvalid(!ok)
    if (ok) void run(planningCommand(crewPath(vessel, 'work-rest/exceptions'), { id, expectedVersion: null, assignmentId: assignment, periodStart: a, periodEnd: b, basis, reason: reason.trim() }))
  }
  return <details className="hr-form"><summary>{t.rr_requestException}</summary><form aria-label={t.rr_requestException} noValidate onSubmit={send}>
    <p>{t.rr_exceptionHint} {t.utcNote}</p>
    <EnterpriseField label={`${t.rr_person} *`} htmlFor="rest-ex-who"><select id="rest-ex-who" value={assignment} onChange={e => setAssignment(e.target.value)}><option value="">{t.choose}</option>
      {people.map(m => <option key={m.assignmentId} value={m.assignmentId}>{memberText(t, m)}</option>)}</select></EnterpriseField>
    <EnterpriseField label={`${t.rr_from} *`} htmlFor="rest-ex-from"><input id="rest-ex-from" type="datetime-local" value={from} onChange={e => setFrom(e.target.value)}/></EnterpriseField>
    <EnterpriseField label={`${t.rr_to} *`} htmlFor="rest-ex-to"><input id="rest-ex-to" type="datetime-local" value={to} onChange={e => setTo(e.target.value)}/></EnterpriseField>
    <EnterpriseField label={`${t.rr_basis} *`} htmlFor="rest-ex-basis"><select id="rest-ex-basis" value={basis} onChange={e => setBasis(e.target.value)}><option value="">{t.choose}</option>
      {choices(t, 'rr_basis_', bases).map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select></EnterpriseField>
    <EnterpriseField label={`${t.rr_reason} *`} htmlFor="rest-ex-reason"><textarea id="rest-ex-reason" value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></EnterpriseField>
    {invalid && <p role="alert" data-state="invalid">{t.ledgerInvalid}</p>}
    <EnterpriseActions layout="form" aria-label={t.rr_requestException}><Button type="submit" disabled={disabled}>{t.rr_requestException}</Button></EnterpriseActions>
  </form></details>
}

export function RestViolationList({ ctx, people }: { ctx: Ctx; people: Member[] }) {
  const { t, vessel, reload, refresh, language } = ctx, [month, setMonth] = useState(thisMonth)
  const { data, error, loading } = useHrData(`rest-violations:${vessel}:${month}:${reload}`, signal => restRecordApi.violations(vessel, month, signal))
  return <section aria-label={t.rr_violations} className="rest-violations"><h2>{t.rr_violations}</h2>
    <EnterpriseField label={t.rr_month} htmlFor="rest-violations-month"><input id="rest-violations-month" type="month" value={month} max={thisMonth()} onChange={e => e.target.value && setMonth(e.target.value)}/></EnterpriseField>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      <p data-state={data.ruleState === 'APPROVED' ? 'rule-approved' : 'rule-review'}>{data.ruleState === 'APPROVED' ? t.ruleApproved : t.rr_ruleReview} <SystemValue value={data.ruleReason}/> · {t.rr_onlyVerified}</p>
      {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {data.rows.length === 0 ? <p data-state="empty">{t.rr_noViolations}</p> : <DataTable id="rest-violations" label={t.rr_violations} language={language}><div><table>
        <thead><tr><th scope="col">{t.rr_day}</th><th scope="col">{t.rr_person}</th><th scope="col">{t.rr_result}</th><th scope="col">{t.rr_reasonCode}</th></tr></thead>
        <tbody>{data.rows.map(r => <tr key={r.member.assignmentId + r.day} data-violation={r.state}><td>{r.day}</td><td>{memberText(t, r.member)}</td>
          <td><Badge tone={r.excepted ? 'warning' : 'danger'}>{say(t, 'rr_state_' + r.state)}</Badge></td><td><SystemValue value={r.reason}/></td></tr>)}</tbody></table></div></DataTable>}
      {data.unknown.length > 0 && <><h3>{t.rr_unknownDays}</h3><ul className="hr-list">{data.unknown.map(u => <li key={u.member.assignmentId} data-state="unknown">{memberText(t, u.member)}: {u.unknownDays} · <SystemValue value={u.reason}/></li>)}</ul></>}
      <p><a className="config-link-button" href={restRecordApi.violationsHref(vessel, month)} download>{t.rr_exportCsv}</a></p>
      {data.exceptions.length > 0 && <ExceptionList ctx={ctx} rows={data.exceptions} decide={data.canDecideException}/>}
      {data.canRequestException && people.length > 0 && <ExceptionForm key={reload} ctx={ctx} people={people} bases={data.exceptionBases}/>}
    </>}
  </section>
}

// NP-04: the Master appointment a master signature was given under; a master signature without one (made before the rule) says so, never shown as fine.
function Appointment({ s, t }: { s: RestSignature; t: Ctx['t'] }) {
  if (s.role !== 'MASTER') return null
  if (!s.authorityId) return <span data-testid="signature-appointment" data-current="unrecorded"> · {t.rr_appointmentNotRecorded}</span>
  return <span data-testid="signature-appointment" data-current={String(s.appointmentCurrent)}> · {t.rr_appointment} {s.authorityId.slice(0, 8)}{s.appointmentCurrent === false && <> ({t.rr_appointmentEnded})</>}
    {s.delegationId && <span data-testid="signature-on-behalf" data-current={String(s.authorizationCurrent)}> · {t.rr_onBehalf}: {s.onBehalfPosition ?? t.rr_positionUnknown}
      {s.authorizationCurrent === false && <> ({t.rr_authorizationEnded})</>}</span>}</span>
}

// REST-BACKEND-20261224 (MLC A2.3.12 "the master, or a person authorized by the master"): the currently appointed Master authorizes a person on board, for a reason and a
// window, to sign monthly rest records on behalf of the master, and revokes it. Never the master themself; the server decides every step.
function RestAuthorizations({ ctx, people }: { ctx: Ctx; people: Member[] }) {
  const { t, vessel, reload, refresh, language } = ctx
  const { data, error, loading } = useHrData(`rest-authorizations:${vessel}:${reload}`, signal => restRecordApi.authorizations(vessel, signal))
  if (!data) return error || loading ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : null
  if (!data.canAuthorize && data.items.length === 0) return null
  return <section aria-label={t.rr_authorizations} className="rest-authorizations"><h3>{t.rr_authorizations}</h3><p>{t.rr_authorizationHint}</p>
    {data.items.length === 0 ? <p data-state="empty">{t.rr_noAuthorizations}</p> : <ul className="hr-list">{data.items.map(a => <li key={a.id} data-authorization={a.state}>
      <Badge tone={a.state === 'ACTIVE' ? 'neutral' : 'warning'}>{say(t, 'rr_auth_' + a.state)}</Badge> {a.delegateName ?? t.otherPerson}{a.forYou && <> ({t.you})</>} · {a.delegatePositionCode ?? t.rr_positionUnknown}
      {' '}· {showInstant(language, a.validFrom, t)} – {showInstant(language, a.validTo, t)}{a.reason && <><br/><bdi>{a.reason}</bdi></>}
      {a.canRevoke && <RevokeForm ctx={ctx} row={a}/>}</li>)}</ul>}
    {data.canAuthorize && people.length > 0 && <GrantForm key={reload} ctx={ctx} people={people} maximumDays={data.maximumDays}/>}
  </section>
}

function GrantForm({ ctx, people, maximumDays }: { ctx: Ctx; people: Member[]; maximumDays: number }) {
  const { t, vessel, run, disabled } = ctx
  // One id per form: a retry never creates a second authorization.
  const [id] = useState(() => crypto.randomUUID()), [assignment, setAssignment] = useState(''), [from, setFrom] = useState(''), [to, setTo] = useState(''), [reason, setReason] = useState('')
  const [invalid, setInvalid] = useState(false)
  const send = (e: FormEvent) => {
    e.preventDefault(); if (disabled) return
    const a = toIso(from) ?? new Date(Math.floor(Date.now() / 60000) * 60000).toISOString().replace('.000Z', 'Z'), b = toIso(to)
    const ok = !!assignment && !!b && Date.parse(b) > Date.parse(a) && Date.parse(b) - Date.parse(a) <= maximumDays * 86400000 && Date.parse(b) > Date.now() && reason.trim().length >= 5
    setInvalid(!ok)
    if (ok) void run(planningCommand(crewPath(vessel, 'work-rest/authorizations'), { id, delegateAssignmentId: assignment, validFrom: a, validTo: b, reason: reason.trim() }))
  }
  return <details className="hr-form"><summary data-testid="grant-authorization">{t.rr_grant}</summary><form aria-label={t.rr_grant} noValidate onSubmit={send}>
    <p>{t.rr_grantHint} {t.utcNote}</p>
    <EnterpriseField label={`${t.rr_delegate} *`} htmlFor="rest-auth-who"><select id="rest-auth-who" value={assignment} onChange={e => setAssignment(e.target.value)}><option value="">{t.choose}</option>
      {people.map(m => <option key={m.assignmentId} value={m.assignmentId}>{memberText(t, m)}</option>)}</select></EnterpriseField>
    <EnterpriseField label={t.rr_from} htmlFor="rest-auth-from"><input id="rest-auth-from" type="datetime-local" value={from} onChange={e => setFrom(e.target.value)}/></EnterpriseField>
    <EnterpriseField label={`${t.rr_to} *`} htmlFor="rest-auth-to"><input id="rest-auth-to" type="datetime-local" value={to} onChange={e => setTo(e.target.value)}/></EnterpriseField>
    <EnterpriseField label={`${t.rr_reason} *`} htmlFor="rest-auth-reason"><textarea id="rest-auth-reason" value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></EnterpriseField>
    {invalid && <p role="alert" data-state="invalid">{t.ledgerInvalid}</p>}
    <EnterpriseActions layout="form" aria-label={t.rr_grant}><Button type="submit" disabled={disabled}>{t.rr_grant}</Button></EnterpriseActions>
  </form></details>
}

function RevokeForm({ ctx, row }: { ctx: Ctx; row: RestAuthorization }) {
  const { t, vessel, run, disabled } = ctx, [reason, setReason] = useState(''), field = `rest-auth-revoke-${row.id}`
  return <div className="rest-month__decision"><EnterpriseField label={`${t.rr_reason} *`} htmlFor={field}><input id={field} value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></EnterpriseField>
    <Button type="button" variant="outline" disabled={disabled || reason.trim().length < 5}
      onClick={() => void run(planningCommand(crewPath(vessel, `work-rest/authorizations/${row.id}/revoke`), { expectedVersion: row.version, reason: reason.trim() }))}>{t.rr_revoke}</Button></div>
}
