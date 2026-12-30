import { useState } from 'react'
import { BackButton } from '../components/BackLink'
import { localizedCopy } from '../i18n/messages'
import { DefinitionPanel, useGridQueryState, type GridColumn } from '../components/patterns'
import { formHref } from './form-target'
import { ListGrid, occurring } from './ListGrid'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { isGuid } from './identifiers'
import { hrApi, hrCommand, zonedToIso, type HrWorkspace, type Listed, type StateChange } from './hr-api'
import { absenceCategories, absenceStates, balanceModes, entryKinds, leaveApi, reasonCodes, requestStates, type Absence, type AbsenceAction, type AwayItem, type LeaveAction, type LeaveBalance,
  type LeaveRequest, type LeaveType } from './hr-leave-api'
import { blockedText, Changes, companyName, companyZone, Facts, HrForm, HrState, options, PersonName, reasonField, showTime, sourceFields, useHrData, value, wall, word, type Field, type HrCopy } from './hr-shared'
import { minutes, showDay } from './hr-format'
import type { ruleCopy } from './HrRuleScreens'
import type { Ctx } from './PeopleWorkspace'
import { PersonRef } from './person-directory'
import { localizedText } from './bilingual-display'
import { AboutNote } from '../components/patterns/AboutNote'
import { afterFirstSentence, firstSentence } from './ContextLine'

// SCREENS-HR-LEAVE: the leave section of people-workspace (52.01 HR09, paragraph:345-401, 1454-1545). 13.05 gives it no own screen.
// A leave plan never proves an absence and an absence never changes the plan; the two are separate records on separate pages.
export const leaveCopy = localizedCopy('HrLeave_tsx_copy')
type LeaveCopy = (typeof leaveCopy)['en']
const base = '/app/people-workspace/leave'
const pages = ['types', 'away', 'absences'] as const
export type LeaveRoute = { page: 'requests' | typeof pages[number] } | { page: 'new' | 'new-absence'; id: string } | { page: 'request' | 'balance' | 'absence'; id: string }
// The employment is optional on the two "new" pages (empty id): the form then asks for it.
export function readLeaveRoute(tail: string[]): LeaveRoute | null {
  const [a, b, c] = tail, id = (v: string | undefined) => v === undefined ? '' : isGuid(v) ? v.toLowerCase() : null
  if (tail.length === 0) return { page: 'requests' }
  if (tail.length === 1 && (pages as readonly string[]).includes(a)) return { page: a as typeof pages[number] }
  if (a === 'new' && tail.length <= 2 && id(b) !== null) return { page: 'new', id: id(b)! }
  if (a === 'absences' && b === 'new' && tail.length <= 3 && id(c) !== null) return { page: 'new-absence', id: id(c)! }
  if (tail.length === 1 && isGuid(a)) return { page: 'request', id: a.toLowerCase() }
  if (tail.length === 2 && isGuid(b) && (a === 'balance' || a === 'absences')) return { page: a === 'balance' ? 'balance' : 'absence', id: b.toLowerCase() }
  return null
}
export const leaveHome = ({ leave }: HrWorkspace) => leave.read ? base : leave.calendarRead ? `${base}/away` : leave.absenceRead ? `${base}/absences` : null

export type LeaveCtx = Omit<Ctx, 't'> & { t: HrCopy & LeaveCopy & (typeof ruleCopy)['en'] }
const waiting = ['Draft', 'Submitted', 'CancelRequested', 'Recorded', 'ReturnRecorded', 'Proposed', 'InReview', 'EndRequested', 'PartlyApproved', 'PendingVerification', 'NotProvided']
// Anything that still waits for a person is a warning. No leave state uses a "ready" colour.
export function LeaveBadge({ t, state }: { t: HrCopy; state: string }) {
  return <Badge tone={waiting.includes(state) ? 'warning' : ['Approved', 'Verified', 'Active'].includes(state) ? 'info' : 'neutral'} data-status={state}>{value(t, state)}</Badge>
}
// The server keeps a closed code; the reader sees its text.
export const coded = (t: HrCopy, changes: StateChange[] | null) => changes?.map(c => ({ ...c, reason: (t as Record<string, string>)['r_' + c.reason] ?? c.reason })) ?? null
const reasonCodeField = (t: HrCopy): Field => ({ name: 'reasonCode', kind: 'select', required: true, options: reasonCodes.map(x => [x, word(t, 'r_' + x)] as const), hint: word(t, 'reasonCodeHint') })
const numberOrNull = (v: string | null) => v === null ? null : Number(v)

export function LeaveScreens({ ctx: shared, route }: { ctx: Ctx; route: LeaveRoute }) {
  const ctx = shared as LeaveCtx, { t, ws, go } = ctx, can = ws.leave, id = 'id' in route ? route.id : ''
  const tabs = [['requests', base, t.requests, can.read], ['away', `${base}/away`, t.away, can.calendarRead], ['absences', `${base}/absences`, t.absences, can.absenceRead],
    ['types', `${base}/types`, t.types, can.read]] as const
  const tab = route.page === 'absence' || route.page === 'new-absence' ? 'absences' : route.page === 'new' || route.page === 'request' || route.page === 'balance' ? 'requests' : route.page
  const allowed = route.page === 'new' ? can.read && can.write : route.page === 'new-absence' ? can.absenceRead && can.absenceCapture : tabs.find(x => x[0] === tab)![3]
  return <>
    <nav aria-label={t.leave}><EnterpriseActions align="start">{tabs.filter(x => x[3]).map(([key, href, label]) =>
      <Button key={key} variant="outline" aria-current={tab === key ? 'page' : undefined} onClick={() => go(href)}>{label}</Button>)}</EnterpriseActions></nav>
    <AboutNote><p>{t.boundary}</p></AboutNote>
    {!allowed ? <p role="alert" data-state="forbidden">{t.forbidden}</p>
      : route.page === 'requests' ? <Requests ctx={ctx}/> : route.page === 'new' ? <NewRequest key={id} ctx={ctx} id={id}/>
      : route.page === 'request' ? <RequestCard key={id} ctx={ctx} id={id}/> : route.page === 'types' ? <Types ctx={ctx}/>
      : route.page === 'balance' ? <Balances key={id} ctx={ctx} id={id}/> : route.page === 'away' ? <AwayList ctx={ctx}/>
      : route.page === 'absences' ? <Absences ctx={ctx}/> : route.page === 'new-absence' ? <NewAbsence key={id} ctx={ctx} id={id}/> : <AbsenceCard key={id} ctx={ctx} id={id}/>}
  </>
}

export function CompanySelect({ ctx, id, selected, onChange, all }: { ctx: LeaveCtx; id: string; selected: string; onChange: (v: string) => void; all: string }) {
  return <><label htmlFor={id}>{ctx.t.f_legalEntityId}</label>
    <select id={id} value={selected} onChange={e => onChange(e.target.value)}><option value="">{all}</option>
      {ctx.ws.legalEntities.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></>
}
export function StateSelect({ t, id, states, selected, onChange }: { t: HrCopy; id: string; states: readonly string[]; selected: string; onChange: (v: string) => void }) {
  return <><label htmlFor={id}>{t.status}</label>
    <select id={id} value={selected} onChange={e => onChange(e.target.value)}><option value="">{t.all}</option>
      {options(t, states).map(([k, label]) => <option key={k} value={k}>{label}</option>)}</select></>
}

// ---------- Leave requests ----------
function RequestRows({ ctx, data }: { ctx: LeaveCtx; data: Listed<LeaveRequest> }) {
  const { t, ws, go, language } = ctx
  if (data.items.length === 0) return <p data-state="empty">{t.empty}</p>
  return <><ul className="hr-list">{data.items.map(r => <li key={r.id} data-leave={r.id}>
    <Button type="button" variant="link" onClick={() => go(`${base}/${r.id}`)}><PersonName t={t} person={r.person}/> · <bdi>{r.leaveTypeName}</bdi></Button>{' '}
    <LeaveBadge t={t} state={r.state}/>{r.phase && <> · {word(t, 'phase_' + r.phase)}</>}
    <p>{companyName(ws, r.legalEntityId)} · {t.plan}: {showTime(language, r.fromAt, r.zoneId, t)} – {showTime(language, r.toAt, r.zoneId, t)}</p></li>)}</ul>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}</>
}

const sorted = <T,>(key: string, header: string, read: (row: T) => string | null, shown: (row: T) => string): GridColumn<T> => ({ key, header, value: r => read(r) ?? '', cell: shown, sortable: true })
/** The columns every leave and absence list starts with; the company and the state filter are answered by the server. */
const recordColumns = <T extends LeaveRequest | Absence>({ t, ws }: LeaveCtx, states: readonly string[]) => ({
  person: { key: 'person', header: t.person, value: r => r.person?.displayName ?? null, cell: r => <PersonName t={t} person={r.person}/>, sortable: true } as GridColumn<T>,
  company: { key: 'company', header: t.f_legalEntityId, value: r => r.legalEntityId, cell: r => companyName(ws, r.legalEntityId), filter: { kind: 'select', options: ws.legalEntities.map(c => ({ value: c.id, label: `${c.code} · ${c.name}` })) } } as GridColumn<T>,
  state: { key: 'state', header: t.status, value: r => r.state, cell: r => <LeaveBadge t={t} state={r.state}/>, sortable: true, filter: { kind: 'select', options: states.map(v => ({ value: v, label: value(t, v) })) } } as GridColumn<T>,
})
const rowName = (t: HrCopy, r: LeaveRequest | Absence) => r.person?.displayName ?? value(t, 'Name' + (r.person?.nameState ?? 'Restricted'))

function Requests({ ctx }: { ctx: LeaveCtx }) {
  const { t, ws, reload, refresh, go, disabled, language } = ctx, [query, setQuery] = useGridQueryState({ url: false }), { company = '', state = '' } = query.filters
  const { data, error, loading } = useHrData(`leave:${reload}:${company}:${state}`, signal => leaveApi.requests({ legalEntityId: company, state }, signal))
  const c = recordColumns<LeaveRequest>(ctx, requestStates), open = (r: LeaveRequest) => `${base}/${r.id}`
  const step = (action: LeaveAction) => ({ key: action, kind: 'delete' as const, selection: 'one' as const, label: word(t, 'a_' + action), hidden: (r: LeaveRequest) => !r.allowedActions.includes(action), run: ([r]: readonly LeaveRequest[]) => go(formHref(open(r), `leave-${action}`)) })
  return <section aria-label={t.requests}><h2>{t.requests}</h2>
    {error ? <HrState t={t} loading={false} error={error} retry={refresh}/> : <>{data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      <ListGrid id="leave-requests" label={t.requests} language={language} rows={data?.items ?? []} loading={loading} rowKey={r => r.id} rowLabel={r => `${rowName(t, r)} · ${r.leaveTypeName}`} emptyText={t.empty}
        query={query} onQueryChange={setQuery} onOpen={r => go(open(r))} create={ws.leave.write && { label: t.newRequest, blocked: blockedText(t, disabled), run: () => go(`${base}/new`) }}
        columns={[c.person, { key: 'type', header: t.f_leaveTypeId, value: r => r.leaveTypeName, cell: r => <bdi>{r.leaveTypeName}</bdi>, sortable: true }, c.company,
          sorted<LeaveRequest>('from', t.f_fromAt, r => r.fromAt, r => showTime(language, r.fromAt, r.zoneId, t)), sorted<LeaveRequest>('to', t.f_toAt, r => r.toAt, r => showTime(language, r.toAt, r.zoneId, t)),
          c.state, { key: 'phase', header: t.phase, value: r => r.phase ? word(t, 'phase_' + r.phase) : null }]}
        commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.allowedActions.includes('Edit'), run: ([r]) => go(formHref(open(r), 'leave-edit')) }, step('Withdraw'), step('RequestCancel')]}/></>}
  </section>
}

// A record is always made for one employment: first the company, then a person employed there.
export function EmploymentPicker({ ctx, states, open }: { ctx: LeaveCtx; states: readonly string[]; open: (id: string) => void }) {
  const { t, ws, reload, refresh } = ctx, [company, setCompany] = useState('')
  const { data, error, loading } = useHrData(`leave-emp:${company}:${reload}`, async signal => company ? await hrApi.employments('legalEntityId', company, signal) : null)
  if (!ws.capabilities.employmentRead) return <p role="alert" data-state="hidden">{t.needsEmployment}</p>
  const rows = data?.items.filter(e => states.includes(e.state)) ?? []
  return <>
    <div className="hr-filters"><CompanySelect ctx={ctx} id="leave-pick" selected={company} onChange={setCompany} all={t.choose}/></div>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data && (rows.length === 0 ? <p data-state="empty">{t.noEmployment}</p> : <ul className="hr-list" aria-label={t.employments}>{rows.map(e => <li key={e.id}>
      <Button type="button" variant="link" onClick={() => open(e.id)}><PersonName t={t} person={e.person}/> · <bdi>{e.employeeNo}</bdi></Button></li>)}</ul>)}
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
  </>
}

const planFields = (t: LeaveCtx['t'], zone: string, r?: LeaveRequest): Field[] => [
  { name: 'zoneId', kind: 'zone', required: true, initial: zone },
  { name: 'fromAt', kind: 'time', required: true, initial: r && wall(r.fromAt, zone), iso: r?.fromAt }, { name: 'toAt', kind: 'time', required: true, initial: r && wall(r.toAt, zone), iso: r?.toAt, hint: t.toHint },
  { name: 'declaredMinutes', kind: 'number', min: 1, initial: r?.declaredMinutes?.toString(), hint: t.minutesHint },
  { name: 'personInformed', kind: 'select', required: true, options: [['true', t.yes], ['false', t.no]], initial: r && String(r.personInformed) }]
const planBody = (v: Record<string, string | null>) => ({ fromAt: v.fromAt, toAt: v.toAt, zoneId: v.zoneId, declaredMinutes: numberOrNull(v.declaredMinutes), personInformed: v.personInformed === 'true' })

function NewRequest({ ctx, id }: { ctx: LeaveCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, readable = ws.capabilities.employmentRead
  const { data, error, loading } = useHrData(`leave-new:${id}:${reload}`, async signal => {
    if (!id || !readable) return null
    const employment = await hrApi.employment(id, signal)
    return { employment, types: (await leaveApi.types(employment.legalEntityId, signal)).items.filter(x => x.state === 'Active') }
  })
  return <section aria-label={t.newRequest}><h2>{t.newRequest}</h2><p>{t.draftHint}</p>
    {!id || !readable ? <EmploymentPicker ctx={ctx} states={['Active']} open={e => go(`${base}/new/${e}`)}/> : !data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      <Facts items={[[t.person, <PersonName key="p" t={t} person={data.employment.person}/>], [t.f_legalEntityId, companyName(ws, data.employment.legalEntityId)],
        [t.employment, <bdi key="e">{data.employment.employeeNo}</bdi>], [t.f_startAt, showTime(language, data.employment.startAt, companyZone(ws, data.employment.legalEntityId), t)]]}/>
      {data.employment.state !== 'Active' ? <p role="alert">{t.code_hr_employment_not_active}</p> : data.types.length === 0 ? <p data-state="empty">{t.noTypes}</p>
        : <HrForm t={t} id="leave-new" page onCancel={() => go(base)} label={t.newRequest} submit={t.saveDraft} disabled={disabled}
          fields={[{ name: 'leaveTypeId', kind: 'select', required: true, options: data.types.map(x => [x.id, `${x.code} · ${x.name}`] as const) }, ...planFields(t, companyZone(ws, data.employment.legalEntityId))]}
          onSubmit={v => void run(hrCommand('POST', 'leave-requests', { employmentId: id, leaveTypeId: v.leaveTypeId, ...planBody(v) }), x => `${base}/${x}`)}/>}
    </>}
  </section>
}

function RequestCard({ ctx, id }: { ctx: LeaveCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, can = ws.leave
  const { data, error, loading } = useHrData(`leave:${id}:${reload}`, async signal => {
    const row = await leaveApi.request(id, signal)
    const [balances, absences] = await Promise.all([row.balanceMode === 'CompanyLedger' ? leaveApi.balances(row.employmentId, signal) : null,
      can.absenceRead ? leaveApi.absences({ leaveRequestId: id }, signal) : null])
    return { row, balance: balances?.items.find(x => x.leaveTypeId === row.leaveTypeId) ?? null, absences }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const { row: r, balance, absences } = data, at = (iso: string | null) => showTime(language, iso, r.zoneId, t)
  const step = (action: LeaveAction, route: 'status' | 'decision' | 'cancellation', withReason: boolean, hint?: string) => r.allowedActions.includes(action) &&
    <HrForm key={action} t={t} id={`leave-${action}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)} disabled={disabled} fields={withReason ? [reasonCodeField(t)] : []}
      onSubmit={v => void run(hrCommand('POST', `leave-requests/${id}/${route}`, { expectedVersion: r.version, action, reasonCode: v.reasonCode ?? null }))}>{hint && <p>{hint}</p>}</HrForm>
  // The reader may decide in general, but not on a record they prepared themselves.
  const ownRecord = r.state === 'Submitted' && can.approve && !r.allowedActions.includes('Approve') || r.state === 'CancelRequested' && can.cancelApprove && !r.allowedActions.includes('RefuseCancel')
  return <article aria-label={t.request}>
    <BackButton onClick={() => go(base)}/>
    <EnterpriseActions align="start">
      <Button variant="outline" onClick={() => go(`${base}/balance/${r.employmentId}`)}>{t.balances}</Button>
      {can.absenceRead && can.absenceCapture && ['Approved', 'CancelRequested'].includes(r.state) && r.phase !== 'Upcoming' &&
        <Button variant="outline" disabled={disabled} onClick={() => go(`${base}/absences/new/${r.employmentId}`)}>{t.newAbsence}</Button>}</EnterpriseActions>
    <h2><PersonName t={t} person={r.person}/> · <bdi>{r.leaveTypeName}</bdi> <LeaveBadge t={t} state={r.state}/></h2>
    <Facts items={[[t.f_legalEntityId, companyName(ws, r.legalEntityId)], [t.f_leaveTypeId, <bdi key="t">{r.leaveTypeCode} · {r.leaveTypeName}</bdi>], [t.f_fromAt, at(r.fromAt)], [t.f_toAt, at(r.toAt)],
      [t.f_declaredMinutes, r.declaredMinutes === null ? t.notRecorded : minutes(language, r.declaredMinutes)], [t.f_personInformed, r.personInformed ? t.yes : t.no],
      [t.phase, r.phase ? word(t, 'phase_' + r.phase) : t.none], [t.submittedAt, at(r.submittedAt)], [t.decidedAt, at(r.decidedAt)]]}/>
    <AboutNote><p>{t.planOnly}</p></AboutNote>
    {ownRecord && <p data-state="separation">{t.independent}</p>}
    {r.allowedActions.includes('Edit') && <HrForm key={`edit-${r.version}`} t={t} id="leave-edit" label={t.edit} submit={t.saveDraft} disabled={disabled} fields={planFields(t, r.zoneId, r)}
      onSubmit={v => void run(hrCommand('PUT', `leave-requests/${id}`, { expectedVersion: r.version, ...planBody(v) }))}/>}
    {step('Submit', 'status', false, t.submitHint)}{step('Approve', 'decision', false, t.approveHint)}{step('Reject', 'decision', true)}{step('Withdraw', 'status', true)}
    {step('RequestCancel', 'status', true, t.cancelHint)}{step('ApproveCancel', 'cancellation', false)}{step('RefuseCancel', 'cancellation', true)}
    {r.balanceMode === 'CompanyLedger' && <section aria-label={t.balances}><h3>{t.balances}</h3>{balance ? <BalanceFacts ctx={ctx} row={balance}/> : <p data-state="unconfigured">{t.notConfigured}</p>}</section>}
    <section aria-label={t.absences}><h3>{t.absences}</h3>{absences ? <AbsenceRows ctx={ctx} data={absences}/> : <p data-state="hidden">{t.hidden}</p>}</section>
    <Changes t={t} language={language} changes={coded(t, r.stateChanges)}/>
  </article>
}

// ---------- Leave types ----------
function Types({ ctx }: { ctx: LeaveCtx }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx, [query, setQuery] = useGridQueryState({ url: false }), company = query.filters.company ?? ''
  const [open, setOpen] = useState<string | null>(null), [adding, setAdding] = useState(false)
  const { data, error, loading } = useHrData(`leave-types:${reload}:${company}`, signal => leaveApi.types(company, signal)), rows = data?.items ?? [], picked = rows.find(x => x.id === open)
  const step = (target: LeaveType['allowedActions'][number], kind: 'custom' | 'retire' | 'delete', label: string) => ({ key: target, kind, selection: 'one' as const, label, hidden: (x: LeaveType) => !x.allowedActions.includes(target),
    run: ([x]: readonly LeaveType[]) => { setAdding(false); setOpen(x.id) } })
  const panel = picked ? <DefinitionPanel key={picked.id} title={localizedText(language, picked.name, picked.nameEn)} eyebrow={t.types} code={picked.code} language={language} onClose={() => setOpen(null)}><ul className="hr-list"><TypeRow ctx={ctx} row={picked}/></ul></DefinitionPanel>
    : adding && ws.leave.typeWrite ? <DefinitionPanel key="new" title={t.addType} eyebrow={t.types} language={language} onClose={() => setAdding(false)}>
      <HrForm t={t} id="leave-type" open label={t.addType} submit={t.saveDraft} disabled={disabled} language={language} fields={[
        { name: 'legalEntityId', kind: 'select', required: true, options: ws.legalEntities.map(c => [c.id, `${c.code} · ${c.name}`] as const) },
        { name: 'code', required: true, max: 64, hint: t.typeCodeHint }, { name: 'name', required: true, max: 200, hint: t.typeNameHint, en: { name: 'nameEn', max: 200 } },
        { name: 'balanceMode', kind: 'select', required: true, options: options(t, balanceModes), hint: t.modeHint }]}
        onSubmit={v => void run(hrCommand('POST', 'leave-types', { legalEntityId: v.legalEntityId, code: v.code, name: v.name, ...(v.nameEn ? { nameEn: v.nameEn } : {}), balanceMode: v.balanceMode }))}/></DefinitionPanel> : null
  return <section aria-label={t.types}><h2>{t.types}</h2><p>{t.typeHint}</p>
    {error ? <HrState t={t} loading={false} error={error} retry={refresh}/> : <>{data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      <ListGrid id="leave-types" label={t.types} language={language} rows={rows} loading={loading} rowKey={x => x.id} rowLabel={x => `${x.code} · ${localizedText(language, x.name, x.nameEn)}`} emptyText={t.empty} exportName="leave-types" activeKey={open} openOnClick panel={panel}
        query={query} onQueryChange={setQuery} onOpen={x => { setAdding(false); setOpen(x.id) }} create={ws.leave.typeWrite && { label: t.addType, blocked: blockedText(t, disabled), run: () => { setOpen(null); setAdding(true) } }}
        columns={[{ key: 'code', header: t.f_code, value: x => x.code, cell: x => <bdi>{x.code}</bdi>, sortable: true }, { key: 'name', header: t.f_name, value: x => localizedText(language, x.name, x.nameEn), cell: x => <bdi>{localizedText(language, x.name, x.nameEn)}</bdi>, sortable: true },
          { key: 'company', header: t.f_legalEntityId, value: x => x.legalEntityId, cell: x => companyName(ws, x.legalEntityId), filter: { kind: 'select', options: ws.legalEntities.map(c => ({ value: c.id, label: `${c.code} · ${c.name}` })) } },
          { key: 'mode', header: t.f_balanceMode, value: x => x.balanceMode, cell: x => value(t, x.balanceMode), filter: { kind: 'select', options: balanceModes.map(v => ({ value: v, label: value(t, v) })) } },
          { key: 'state', header: t.status, value: x => x.state, cell: x => <LeaveBadge t={t} state={x.state}/>, sortable: true, filter: occurring(rows, x => x.state, v => value(t, v)) }]}
        commands={[step('Active', 'custom', t.approve), step('Retired', 'retire', t.retire), step('Cancelled', 'delete', t.cancelRecord)]}/></>}
  </section>
}
function TypeRow({ ctx, row: x }: { ctx: LeaveCtx; row: LeaveType }) {
  const { t, ws, disabled, run, language } = ctx, names = { Active: t.approve, Cancelled: t.cancelRecord, Retired: t.retire }
  return <li data-leave-type={x.id}><strong><bdi>{x.code}</bdi> · <bdi>{x.name}</bdi>{x.nameEn && <> · <bdi lang="en">{x.nameEn}</bdi></>}</strong> <LeaveBadge t={t} state={x.state}/>
    <p>{companyName(ws, x.legalEntityId)} · {value(t, x.balanceMode)}</p>
    {x.allowedActions.map(target => <HrForm key={target} t={t} id={`leave-type-${target}-${x.id}`} label={names[target]} submit={names[target]} disabled={disabled} fields={[reasonField(t)]}
      onSubmit={v => void run(hrCommand('POST', `leave-types/${x.id}/status`, { expectedVersion: x.version, targetState: target, reason: v.reason }))}>
      {target === 'Active' && <p>{t.independent}</p>}</HrForm>)}
    <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={x.stateChanges}/></details></li>
}

// ---------- Balance ----------
export function BalanceFacts({ ctx, row: b }: { ctx: LeaveCtx; row: LeaveBalance }) {
  const { t, ws, language, go } = ctx, e = b.entitlement, m = (n: number | null) => minutes(language, n ?? 0)
  const rule = e.missing !== null ? <p data-state="rule-missing">{word(t, 'code_' + e.missing)} {ws.rules.read && <Button type="button" variant="link" onClick={() => go('/app/people-workspace/settings')}>{t.openSettings}</Button>}</p>
    : <Facts items={[[t.entitlement, <bdi key="r">{e.ruleCode} · {e.ruleName} · {t.ruleVersion} {e.ruleRevisionNo}</bdi>], [t.accruedThrough, showDay(language, e.accruedThrough, t.none)]]}/>
  // Without an approved opening or calculation there is no number to show: not zero and not unlimited.
  if (!b.configured) return <><p data-state="unconfigured">{t.notConfigured}</p>{rule}</>
  return <>{rule}<Facts items={[[t.f_asOf, showTime(language, b.asOf, null, t)], [t.credited, m(b.creditedMinutes)], [t.reserved, m(b.reservedMinutes)], [t.used, m(b.usedMinutes)],
    [t.available, <strong key="a" data-balance="available">{m(b.availableMinutes)}</strong>]]}/></>
}
function Balances({ ctx, id }: { ctx: LeaveCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, employmentRead = ws.capabilities.employmentRead
  const { data, error, loading } = useHrData(`leave-balance:${id}:${reload}`, async signal => {
    const [employment, balances, requests] = await Promise.all([employmentRead ? hrApi.employment(id, signal) : null, leaveApi.balances(id, signal), leaveApi.requests({ employmentId: id }, signal)])
    return { employment, balances, requests }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const active = data.balances.items.filter(x => x.leaveTypeState === 'Active')
  return <article aria-label={t.balances}>
    {employmentRead && <EnterpriseActions align="start"><Button variant="outline" onClick={() => go(`/app/people-workspace/employment/${id}`)}>{t.employment}</Button></EnterpriseActions>}
    <h2>{t.balances}{data.employment && <> · <PersonName t={t} person={data.employment.person}/> · <bdi>{data.employment.employeeNo}</bdi></>}</h2><AboutNote><p>{t.balanceHint}</p></AboutNote>
    {data.balances.items.length === 0 ? <p data-state="empty">{t.noLedgerTypes}</p> : data.balances.items.map(b => <section key={b.leaveTypeId} aria-label={b.leaveTypeName} data-balance-type={b.leaveTypeId}>
      <h3><bdi>{b.leaveTypeCode} · {b.leaveTypeName}</bdi></h3><BalanceFacts ctx={ctx} row={b}/>
      {b.entries.length > 0 && <ul className="hr-list" aria-label={t.entries}>{b.entries.map(e => <li key={e.id} data-entry={e.id}>
        {value(t, e.kind)} · {minutes(language, e.minutes)} <LeaveBadge t={t} state={e.state}/>
        {e.accrual && <p data-accrual={e.accrual.ruleSetId}><bdi>{e.accrual.ruleCode} · {e.accrual.ruleName}</bdi> · {t.ruleVersion} {e.accrual.ruleRevisionNo} · {showDay(language, e.accrual.periodFrom, '')} – {showDay(language, e.accrual.periodTo, '')}
          {' · '}{t.accrued}: {minutes(language, e.accrual.creditedMinutes)} · {t.lapsed}: {minutes(language, e.accrual.lapsedMinutes)}</p>}
        <p>{t.f_asOf}: {showTime(language, e.asOf, null, t)} · {value(t, e.sourceKind)} (<bdi>{e.sourceRef}</bdi>) · {t.by} <PersonRef id={e.proposedBy}/>
          {e.decidedBy && <> → <PersonRef id={e.decidedBy}/> {showTime(language, e.decidedAt, null, t)}</>}</p>
        {e.allowedActions.map(action => <HrForm key={action} t={t} id={`leave-entry-${action}-${e.id}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)} disabled={disabled}
          fields={action === 'Reject' ? [reasonCodeField(t)] : []}
          onSubmit={v => void run(hrCommand('POST', `leave-balance-entries/${e.id}/decision`, { expectedVersion: e.version, action, reasonCode: v.reasonCode ?? null }))}/>)}</li>)}</ul>}
      {b.entitlement.blocked && b.entitlement.blocked !== b.entitlement.missing && <p data-state="accrual-blocked">{word(t, 'code_' + b.entitlement.blocked)}</p>}
      {b.entitlement.canCalculate && <HrForm t={t} id={`leave-accrual-${b.leaveTypeId}`} label={t.calculate} submit={t.calculate} disabled={disabled} fields={[{ name: 'through', kind: 'date', required: true, hint: t.throughHint }]}
        onSubmit={v => void run(hrCommand('POST', 'leave-accruals', { employmentId: id, leaveTypeId: b.leaveTypeId, through: v.through }))}><p>{t.calculateHint}</p></HrForm>}
    </section>)}
    {data.balances.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {ws.leave.balanceWrite && active.length > 0 && <HrForm t={t} id="leave-entry" label={t.addEntry} submit={t.propose} disabled={disabled} zone={data.employment ? companyZone(ws, data.employment.legalEntityId) : 'UTC'}
      fields={[{ name: 'leaveTypeId', kind: 'select', required: true, options: active.map(x => [x.leaveTypeId, `${x.leaveTypeCode} · ${x.leaveTypeName}`] as const) },
        { name: 'kind', kind: 'select', required: true, options: options(t, entryKinds), hint: t.kindHint }, { name: 'minutes', kind: 'number', min: -10000000, required: true, hint: t.entryMinutesHint },
        { name: 'asOf', kind: 'time', required: true }, ...referenceFields(t)]}
      onSubmit={v => void run(hrCommand('POST', 'leave-balance-entries', { employmentId: id, leaveTypeId: v.leaveTypeId, kind: v.kind, minutes: numberOrNull(v.minutes), asOf: v.asOf,
        sourceKind: v.sourceKind, sourceRef: v.sourceRef }))}><p>{t.independent}</p></HrForm>}
    <section aria-label={t.requests}><h3>{t.requests}</h3><RequestRows ctx={ctx} data={data.requests}/></section>
  </article>
}
// A short register or document code. The server refuses spaces, so no description of a reason fits in.
export const referenceFields = (t: LeaveCtx['t']): Field[] => sourceFields(t).map(f => f.name === 'sourceRef' ? { ...f, required: true, max: 64, hint: t.referenceHint } : f)

// ---------- Actual absence ----------
function AbsenceRows({ ctx, data }: { ctx: LeaveCtx; data: Listed<Absence> }) {
  const { t, ws, go, language } = ctx
  if (data.items.length === 0) return <p data-state="empty">{t.empty}</p>
  return <><ul className="hr-list">{data.items.map(a => <li key={a.id} data-absence={a.id}>
    <Button type="button" variant="link" onClick={() => go(`${base}/absences/${a.id}`)}><PersonName t={t} person={a.person}/></Button> <LeaveBadge t={t} state={a.state}/>
    <p>{companyName(ws, a.legalEntityId)} · {t.actual}: {showTime(language, a.actualFrom, a.zoneId, t)} – {a.actualTo ? showTime(language, a.actualTo, a.zoneId, t) : t.noReturn}</p></li>)}</ul>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}</>
}
function Absences({ ctx }: { ctx: LeaveCtx }) {
  const { t, ws, reload, refresh, go, disabled, language } = ctx, [query, setQuery] = useGridQueryState({ url: false }), { company = '', state = '' } = query.filters
  const { data, error, loading } = useHrData(`absence:${reload}:${company}:${state}`, signal => leaveApi.absences({ legalEntityId: company, state }, signal))
  const c = recordColumns<Absence>(ctx, absenceStates), open = (r: Absence) => `${base}/absences/${r.id}`
  const step = (action: AbsenceAction) => ({ key: action, kind: 'delete' as const, selection: 'one' as const, label: word(t, 'a_' + action), hidden: (r: Absence) => !r.allowedActions.includes(action), run: ([r]: readonly Absence[]) => go(formHref(open(r), `absence-${action}`)) })
  return <section aria-label={t.absences}><h2>{t.absences}</h2><p>{t.absenceHint}</p>
    {error ? <HrState t={t} loading={false} error={error} retry={refresh}/> : <>{data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      <ListGrid id="leave-absences" label={t.absences} language={language} rows={data?.items ?? []} loading={loading} rowKey={r => r.id} rowLabel={r => rowName(t, r)} emptyText={t.empty}
        query={query} onQueryChange={setQuery} onOpen={r => go(open(r))} create={ws.leave.absenceCapture && { label: t.newAbsence, blocked: blockedText(t, disabled), run: () => go(`${base}/absences/new`) }}
        columns={[c.person, c.company, sorted<Absence>('from', t.f_actualFrom, r => r.actualFrom, r => showTime(language, r.actualFrom, r.zoneId, t)),
          sorted<Absence>('to', t.f_actualTo, r => r.actualTo, r => r.actualTo ? showTime(language, r.actualTo, r.zoneId, t) : t.noReturn), c.state]}
        commands={[step('Cancel'), step('Annul')]}/></>}
  </section>
}
function NewAbsence({ ctx, id }: { ctx: LeaveCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, readable = ws.capabilities.employmentRead
  const { data, error, loading } = useHrData(`absence-new:${id}:${reload}`, async signal => {
    if (!id || !readable) return null
    const [employment, leave] = await Promise.all([hrApi.employment(id, signal), ws.leave.read ? leaveApi.requests({ employmentId: id }, signal) : null])
    return { employment, leave: leave?.items.filter(x => x.state === 'Approved' || x.state === 'CancelRequested') ?? null }
  })
  return <section aria-label={t.newAbsence}><h2>{t.newAbsence}</h2><p>{t.absenceHint}</p>
    {!id || !readable ? <EmploymentPicker ctx={ctx} states={['Active', 'Ended']} open={e => go(`${base}/absences/new/${e}`)}/> : !data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      <Facts items={[[t.person, <PersonName key="p" t={t} person={data.employment.person}/>], [t.f_legalEntityId, companyName(ws, data.employment.legalEntityId)], [t.employment, <bdi key="e">{data.employment.employeeNo}</bdi>]]}/>
      {data.leave === null && <p data-state="hidden">{t.leaveHidden}</p>}
      <HrForm t={t} id="absence-new" page onCancel={() => go(`${base}/absences`)} label={t.newAbsence} submit={t.save} disabled={disabled} fields={[
        { name: 'zoneId', kind: 'zone', required: true, initial: companyZone(ws, data.employment.legalEntityId) }, { name: 'actualFrom', kind: 'time', required: true },
        { name: 'actualTo', kind: 'time', hint: t.actualToHint },
        ...data.leave?.length ? [{ name: 'leaveRequestId', kind: 'select' as const, hint: t.leaveLinkHint,
          options: data.leave.map(x => [x.id, `${x.leaveTypeName} · ${showTime(language, x.fromAt, x.zoneId, t)} – ${showTime(language, x.toAt, x.zoneId, t)}`] as const) }] : [],
        { name: 'reasonCategory', kind: 'select', required: true, initial: 'NotProvided', options: options(t, absenceCategories.filter(x => x !== 'ApprovedLeave')), hint: t.categoryHint }, ...referenceFields(t)]}
        onSubmit={v => void run(hrCommand('POST', 'absences', { employmentId: id, leaveRequestId: v.leaveRequestId ?? null, actualFrom: v.actualFrom, actualTo: v.actualTo, zoneId: v.zoneId,
          reasonCategory: v.leaveRequestId ? 'ApprovedLeave' : v.reasonCategory, sourceKind: v.sourceKind, sourceRef: v.sourceRef }), x => `${base}/absences/${x}`)}/>
    </>}
  </section>
}
function AbsenceCard({ ctx, id }: { ctx: LeaveCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx
  const { data: a, error, loading } = useHrData(`absence:${id}:${reload}`, signal => leaveApi.absence(id, signal))
  if (!a) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const at = (iso: string | null) => showTime(language, iso, a.zoneId, t)
  const step = (action: AbsenceAction, fields: Field[]) => a.allowedActions.includes(action) && <HrForm key={action} t={t} id={`absence-${action}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)}
    zone={a.zoneId} disabled={disabled} fields={fields} onSubmit={v => void run(action === 'Cancel' || action === 'RecordReturn'
      ? hrCommand('POST', `absences/${id}/status`, { expectedVersion: a.version, action, reasonCode: v.reasonCode ?? null, returnAt: v.returnAt ?? null })
      : hrCommand('POST', `absences/${id}/decision`, { expectedVersion: a.version, action, reasonCode: v.reasonCode ?? null }))}/>
  const ownRecord = ws.leave.absenceVerify && (a.state === 'Recorded' && !a.allowedActions.includes('Verify') || a.state === 'ReturnRecorded' && !a.allowedActions.includes('VerifyReturn'))
  return <article aria-label={t.absence}>
    <BackButton onClick={() => go(`${base}/absences`)}/>
    <EnterpriseActions align="start">
      {a.leaveRequestId && ws.leave.read && <Button variant="outline" onClick={() => go(`${base}/${a.leaveRequestId}`)}>{t.request}</Button>}</EnterpriseActions>
    <h2>{t.absence} · <PersonName t={t} person={a.person}/> <LeaveBadge t={t} state={a.state}/></h2>
    <Facts items={[[t.f_legalEntityId, companyName(ws, a.legalEntityId)], [t.f_actualFrom, at(a.actualFrom)], [t.f_actualTo, a.actualTo ? at(a.actualTo) : t.noReturn],
      ...a.returnAt && !a.actualTo ? [[t.f_returnAt, at(a.returnAt)] as [string, string]] : [],
      [t.f_reasonCategory, value(t, a.reasonCategory)], [t.f_sourceKind, <span key="s">{value(t, a.sourceKind)} (<bdi>{a.sourceRef}</bdi>)</span>], [t.verifiedAt, at(a.verifiedAt)]]}/>
    <AboutNote><p>{t.actualOnly}</p></AboutNote>
    {ownRecord && <p data-state="separation">{t.independent}</p>}
    {step('Verify', [])}{step('RecordReturn', [{ name: 'returnAt', kind: 'time', required: true }])}{step('VerifyReturn', [])}{step('RefuseReturn', [reasonCodeField(t)])}
    {step('Cancel', [reasonCodeField(t)])}{step('Annul', [reasonCodeField(t)])}
    <Changes t={t} language={language} changes={coded(t, a.stateChanges)}/>
  </article>
}

// ---------- Who is away: one week, day by day, plan and fact side by side ----------
const dayMs = 86400000
const addDays = (day: string, n: number) => new Date(Date.parse(day + 'T00:00:00Z') + n * dayMs).toISOString().slice(0, 10)
// Midnight in the zone; where a clock change skips it, the day starts one hour later.
export const dayStart = (day: string, zone: string) => zonedToIso(day + 'T00:00', zone) ?? zonedToIso(day + 'T01:00', zone) ?? day + 'T00:00:00.000Z'
export const awayOn = (items: AwayItem[], day: string, zone: string) => {
  const from = Date.parse(dayStart(day, zone)), to = Date.parse(dayStart(addDays(day, 1), zone))
  return items.filter(x => Date.parse(x.from) < to && (x.to === null || Date.parse(x.to) > from))
}
function AwayList({ ctx }: { ctx: LeaveCtx }) {
  const { t, ws, reload, refresh, go, language } = ctx, [company, setCompany] = useState(''), zone = company ? companyZone(ws, company) : 'UTC'
  const [day, setDay] = useState(() => new Date().toISOString().slice(0, 10))
  const { data, error, loading } = useHrData(`away:${reload}:${company}:${day}`, signal => leaveApi.away(dayStart(day, zone), dayStart(addDays(day, 7), zone), company, signal))
  const link = (x: AwayItem) => x.recordId && (x.kind === 'PlannedLeave' ? `${base}/${x.recordId}` : `${base}/absences/${x.recordId}`)
  return <section aria-label={t.away}><h2>{t.away}</h2><p>{t.awayHint}</p>
    <div className="hr-filters"><CompanySelect ctx={ctx} id="away-company" selected={company} onChange={setCompany} all={t.all}/>
      <label htmlFor="away-day">{t.weekFrom} <small>({zone})</small></label><input id="away-day" type="date" value={day} onChange={e => { if (/^\d{4}-\d{2}-\d{2}$/.test(e.target.value)) setDay(e.target.value) }}/></div>
    <EnterpriseActions align="start"><Button variant="outline" onClick={() => setDay(addDays(day, -7))}>{t.previousWeek}</Button>
      <Button variant="outline" onClick={() => setDay(addDays(day, 7))}>{t.nextWeek}</Button></EnterpriseActions>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {data && [0, 1, 2, 3, 4, 5, 6].map(n => { const current = addDays(day, n), rows = awayOn(data.items, current, zone)
      const title = new Intl.DateTimeFormat(language, { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' }).format(new Date(current + 'T00:00:00Z'))
      return <section key={current} aria-label={title} data-day={current}><h3>{title}</h3>
        {rows.length === 0 ? <><p data-state="empty">{firstSentence(t.nobody)}</p><AboutNote><p>{afterFirstSentence(t.nobody)}</p></AboutNote></> : <ul className="hr-list">{rows.map((x, i) => { const href = link(x), name = <PersonName t={t} person={x.person}/>
          return <li key={`${x.kind}-${x.personId}-${x.from}-${i}`} data-kind={x.kind}>
            {href ? <Button type="button" variant="link" onClick={() => go(href)}>{name}</Button> : name} <strong>{x.kind === 'PlannedLeave' ? t.plan : t.actual}</strong> <LeaveBadge t={t} state={x.state}/>
            <p>{companyName(ws, x.legalEntityId)} · {showTime(language, x.from, zone, t)} – {x.to ? showTime(language, x.to, zone, t) : t.noReturn}</p></li> })}</ul>}</section> })}
  </section>
}
