import { useState } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { hrCommand, type Employment, type PersonLabel } from './hr-api'
import { minutes } from './hr-format'
import { absenceKinds, attendanceCsv, caseReasons, importColumns, shiftApi, type AppliedRule, type AttendanceSheet, type MyShift, type MyShifts, type Roster, type ShiftCase, type SwapOption, type Violation } from './hr-shift-api'
import { dayText, reasonCodeField, ShiftBadge, shiftCopy, type ShiftCtx } from './hr-shift-parts'
import { HrForm, HrState, PersonName, showTime, useHrData, word } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'
import { presentTitle } from '../lib/synthetic-text'
import { PersonRef, usePersonLabels } from './person-directory'
import { AboutNote } from '../components/patterns/AboutNote'

// OPEN-HR: what happens to a published shift (52.01, paragraph:525-568, 607, 619). Which step is possible is decided only by the server.
const who = (t: ShiftCtx['t'], x: { employeeNo: string; person: PersonLabel | null }) => <><bdi>{x.employeeNo}</bdi>{x.person?.displayName && <> · <PersonName t={t} person={x.person}/></>}</>
const reasonOptions = (t: ShiftCtx['t']) => caseReasons.map(x => [x, word(t, 'reason_' + x)] as const)

// ---------- Own shifts ----------
export function MyShiftPage({ ctx }: { ctx: ShiftCtx }) {
  const { t, reload, refresh } = ctx
  const { data, error, loading } = useHrData(`my-shifts:${reload}`, signal => shiftApi.mine(signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <section aria-label={t.myShifts}><h2>{t.myShifts}</h2>
    {!data.linked ? <p data-state="not-linked">{t.notLinked}</p> : <><AboutNote><p>{t.myShiftsHint}</p></AboutNote>
      {data.shifts.length === 0 ? <p data-state="empty">{t.noMyShifts}</p> : <ul className="hr-list">{data.shifts.map(s => <OwnShift key={s.assignmentId} ctx={ctx} shift={s} swaps={data.swapOptions.filter(x => x.rosterId === s.rosterId)}/>)}</ul>}
      <Cases ctx={ctx} rows={data.cases} own/></>}
  </section>
}
function OwnShift({ ctx, shift: s, swaps }: { ctx: ShiftCtx; shift: MyShift; swaps: SwapOption[] }) {
  const { t, disabled, run, language } = ctx, at = (iso: string | null) => showTime(language, iso, s.zoneId, t), a = s.attendance
  const answer = (choice: string) => void run(hrCommand('POST', `my-shifts/${s.assignmentId}/acknowledgement`, { expectedVersion: s.version, choice }))
  const report = (kind: string, v: Record<string, string | null>) => void run(hrCommand('POST', 'my-shifts/cases', { kind, assignmentId: s.assignmentId, counterAssignmentId: v.counterAssignmentId ?? null, reasonCode: v.reasonCode }))
  const reason = { name: 'reasonCode', kind: 'select' as const, required: true, options: reasonOptions(t), hint: t.caseReasonHint }
  return <li data-my-shift={s.assignmentId}><strong>{dayText(language, s.workDate)} · <bdi>{s.templateName}</bdi></strong>
    <p>{s.company} · {at(s.startAt)} – {at(s.endAt)} · {t.f_breakMinutes}: {s.breakMinutes === null ? t.notRecorded : minutes(language, s.breakMinutes)}</p>
    <p data-answer={s.acknowledgement ?? 'none'}>{t.myAnswer}: {s.acknowledgement ? word(t, 'answer_' + s.acknowledgement) : t.noAnswer}</p>
    {s.allowedActions.includes('Acknowledge') && <EnterpriseActions align="start"><Button type="button" variant="outline" disabled={disabled || s.acknowledgement === 'Accepted'} onClick={() => answer('Accepted')}>{t.acceptShift}</Button>
      <Button type="button" variant="outline" disabled={disabled || s.acknowledgement === 'Declined'} onClick={() => answer('Declined')}>{t.declineShift}</Button></EnterpriseActions>}
    {s.allowedActions.includes('Swap') && (swaps.length === 0 ? <p data-state="no-swap">{t.noSwap}</p> : <HrForm t={t} id={`swap-${s.assignmentId}`} label={t.askSwap} submit={t.askSwap} disabled={disabled} fields={[
      { name: 'counterAssignmentId', kind: 'select', required: true, options: swaps.map(x => [x.assignmentId, `${dayText(language, x.workDate)} · ${x.templateName} · ${x.person?.displayName ?? x.employeeNo}`] as const) }, reason]}
      onSubmit={v => report('Swap', v)}><p>{t.swapHint}</p></HrForm>)}
    {(['Unavailable', 'Late'] as const).filter(k => s.allowedActions.includes(k)).map(k => <HrForm key={k} t={t} id={`${k}-${s.assignmentId}`} label={word(t, 'report_' + k)} submit={t.report} disabled={disabled} fields={[reason]}
      onSubmit={v => report(k, v)}><p>{t.reportHint}</p></HrForm>)}
    {a && <div data-attendance={a.id}><p>{t.attendance}: {at(a.actualFrom)} – {a.actualTo ? at(a.actualTo) : t.endUnknown} · {t.f_breakMinutes}: {a.breakMinutes === null ? t.notRecorded : minutes(language, a.breakMinutes)} <ShiftBadge t={t} state={a.state}/></p>
      <p>{t.personStatement}: {a.statement ? word(t, 'answer_' + a.statement) : t.noAnswer}</p>
      {a.allowedActions.includes('State') && <EnterpriseActions align="start">{(['Accepted', 'Disputed'] as const).map(choice => <Button key={choice} type="button" variant="outline" disabled={disabled || a.statement === choice}
        onClick={() => void run(hrCommand('POST', `my-shifts/attendance/${a.id}/statement`, { expectedVersion: a.version, choice }))}>{word(t, 'state_' + choice)}</Button>)}</EnterpriseActions>}</div>}
  </li>
}

// ---------- Swaps and absences ----------
function Cases({ ctx, rows, own }: { ctx: ShiftCtx; rows: MyShifts['cases']; own?: boolean }) {
  const { t, disabled, run, language } = ctx
  const side = (x: ShiftCase['source']) => <>{who(t, x)} · {dayText(language, x.workDate)} · <bdi>{x.templateName}</bdi></>
  return <section aria-label={t.cases}><h3>{t.cases}</h3>{rows.length === 0 ? <p data-state="empty">{t.noCases}</p> : <ul className="hr-list">{rows.map(x => <li key={x.id} data-case={x.id}>
    <strong>{word(t, 'case_' + x.kind)}</strong> <ShiftBadge t={t} state={x.state}/>
    <p>{side(x.source)}{x.counter && <><br/>{side(x.counter)}</>}</p><p>{x.reasonCode && <>{word(t, 'reason_' + x.reasonCode)} · </>}{showTime(language, x.createdAt, x.zoneId, t)}</p>
    {!own && ctx.ws.shifts.rosterApprove && ['Requested', 'Accepted', 'Reported'].includes(x.state) && x.allowedActions.length === 0 && <p data-state="separation">{t.otherPerson}</p>}
    {x.allowedActions.length > 0 && <EnterpriseActions align="start">{x.allowedActions.map(action => <Button key={action} type="button" variant="outline" disabled={disabled}
      onClick={() => void run(hrCommand('POST', own ? `my-shifts/cases/${x.id}/response` : `shift-cases/${x.id}/decision`, { expectedVersion: x.version, action }))}>{word(t, 'do_' + action)}</Button>)}</EnterpriseActions>}</li>)}</ul>}</section>
}
export function RosterCases({ ctx, data }: { ctx: ShiftCtx; data: Roster }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx
  const { data: rows, error, loading } = useHrData(`roster-cases:${data.id}:${reload}`, signal => shiftApi.cases(data.id, signal))
  if (!rows) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const people = data.shifts.flatMap(s => s.people.map(p => [p.assignmentId, `${dayText(language, s.workDate)} · ${s.templateName} · ${p.person?.displayName ?? word(t, 'v_Name' + (p.person?.nameState ?? 'Restricted'))}`] as const))
  return <><Cases ctx={ctx} rows={rows.items}/>{rows.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {ws.shifts.attendanceCapture && data.roster.state === 'Published' && data.roster.closingState !== 'Closed' && people.length > 0 && <HrForm t={t} id="case-new" label={t.reportAbsence} submit={t.report} disabled={disabled} fields={[
      { name: 'assignmentId', kind: 'select', required: true, options: people }, { name: 'kind', kind: 'select', required: true, options: absenceKinds.map(x => [x, word(t, 'case_' + x)] as const) },
      { name: 'reasonCode', kind: 'select', required: true, options: reasonOptions(t), hint: t.caseReasonHint }]}
      onSubmit={v => void run(hrCommand('POST', 'shift-cases', { kind: v.kind, assignmentId: v.assignmentId, counterAssignmentId: null, reasonCode: v.reasonCode }))}><p>{t.absenceHint}</p></HrForm>}</>
}

// ---------- Working time, hours and closing ----------
export const RuleUsed = ({ ctx: { t, language }, rule }: { ctx: ShiftCtx; rule: AppliedRule | null }) => rule &&
  <><p data-work-time-rule={rule.id}>{t.ruleUsed} <bdi>{rule.code} · {presentTitle(rule.name)}</bdi> · {t.versionNo} {new Intl.NumberFormat(language).format(rule.revisionNo)}.</p><AboutNote><p>{t.ruleUsedHint}</p></AboutNote></>
export function Violations({ ctx: { t, language }, rows }: { ctx: ShiftCtx; rows: Violation[] }) {
  return rows.length === 0 ? null : <section aria-label={t.violations} data-state="violations"><h3>{t.violations}</h3><ul>{rows.map(x => <li key={`${x.personId}-${x.kind}-${x.day}`} data-violation={x.kind}>
    <PersonName t={t} person={x.person}/> · {dayText(language, x.day)} · {word(t, 'limit_' + x.kind)}: {minutes(language, x.minutes)} ({t.companyLimit}: {minutes(language, x.limit)})</li>)}</ul></section>
}
const hours = (t: ShiftCtx['t'], language: string, n: number | null) => n === null ? t.unknownHours : minutes(language, n)
export function SheetFollowUp({ ctx, data }: { ctx: ShiftCtx; data: AttendanceSheet }) {
  const { t, disabled, run, language } = ctx, r = data.roster, [csv, setCsv] = useState('')
  const step = (action: AttendanceSheet['allowedActions'][number], route: 'status' | 'decision') => data.allowedActions.includes(action) && <HrForm key={action} t={t} id={`closing-${action}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)}
    disabled={disabled} fields={action === 'RefuseClose' || action === 'Reopen' ? [reasonCodeField(t)] : []}
    onSubmit={v => void run(hrCommand('POST', `shift-rosters/${r.id}/${route}`, { expectedVersion: r.version, action, reasonCode: v.reasonCode ?? null }))}><p>{word(t, 'closing_' + action)}</p></HrForm>
  const download = () => {
    const url = URL.createObjectURL(new Blob([attendanceCsv(data)], { type: 'text/csv;charset=utf-8' })), a = document.createElement('a')
    a.href = url; a.download = `attendance-${r.periodFrom}-${r.periodTo}.csv`; a.click(); URL.revokeObjectURL(url)
  }
  return <>
    <section aria-label={t.hours}><h3>{t.hours}</h3><p>{t.hoursHint}</p><RuleUsed ctx={ctx} rule={data.workTimeRule}/>
      {data.totals.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.totals.map(x => <li key={x.personId} data-total={x.personId}><strong>{who(t, x)}</strong>
        <p>{t.plannedHours}: {hours(t, language, x.plannedMinutes)} · {t.workedHours}: {hours(t, language, x.workedMinutes)} · {t.overtime}: {hours(t, language, x.overtimeMinutes)} · {t.withoutVerified}: {x.withoutVerified}</p></li>)}</ul>}
      {data.rows.length > 0 && <Button type="button" variant="outline" onClick={download}>{t.exportHours}</Button>}</section>
    {data.canImport && <HrForm t={t} id="attendance-import" label={t.importFile} submit={t.importFile} disabled={disabled || !csv} fields={[{ name: 'sourceRef', required: true, max: 64, hint: t.referenceHint }]}
      onSubmit={v => void run(hrCommand('POST', `shift-rosters/${r.id}/attendance-import`, { sourceRef: v.sourceRef, csv }))}>
      <p>{t.importHint}</p><p><code dir="ltr">{importColumns.join(';')}</code></p><label htmlFor="attendance-import-file">{t.importChoose}</label>
      <input id="attendance-import-file" type="file" accept=".csv,text/csv" onChange={e => { const f = e.target.files?.[0]; setCsv(''); if (f && f.size <= 60000) void f.text().then(setCsv) }}/></HrForm>}
    {r.state === 'Published' && <section aria-label={t.closing}><h3>{t.closing} <ShiftBadge t={t} state={r.closingState === 'Requested' ? 'ClosingRequested' : r.closingState}/></h3>
      {data.closingBlocker && <p data-blocker={data.closingBlocker}>{word(t, 'code_' + data.closingBlocker)}</p>}
      {r.closingState === 'Requested' && ctx.ws.shifts.rosterApprove && !data.allowedActions.includes('RefuseClose') && <p data-state="separation">{t.otherPerson}</p>}
      {step('RequestClose', 'status')}{step('Close', 'decision')}{step('RefuseClose', 'decision')}{step('Reopen', 'decision')}</section>}
  </>
}

// ---------- The account of a person ----------
export function AccountLinks({ ctx: shared, employment: e }: { ctx: Ctx; employment: Employment }) {
  const t = { ...shiftCopy[shared.language], ...shared.t } as ShiftCtx['t'], { ws, reload, refresh, disabled, run, language } = shared
  const { data, error, loading } = useHrData(`person-accounts:${e.id}:${reload}`, signal => shiftApi.accounts(e.id, signal))
  const roles = (x: { roles: string[] }) => x.roles.length === 0 ? t.noRole : x.roles.join(', ')
  // UAT5 (PO T20): the account by its person's name where the caller may see it, never by its id.
  const accountName = usePersonLabels(data?.accounts.map(x => x.id) ?? [])
  return <section aria-label={t.accounts}><h3>{t.accounts}</h3><AboutNote><p>{t.accountsHint}</p></AboutNote>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      {data.items.length === 0 ? <p data-state="empty">{t.noAccount}</p> : <ul className="hr-list">{data.items.map(x => <li key={x.id} data-account-link={x.id}><PersonRef id={x.accountId}/> · <bdi>{roles(x)}</bdi> <ShiftBadge t={t} state={x.state}/>
        <p>{showTime(language, x.createdAt, null, t)}</p>
        {x.state === 'Proposed' && ws.shifts.accountApprove && !x.allowedActions.includes('Approve') && <p data-state="separation">{t.otherPerson}</p>}
        {x.allowedActions.map(action => <HrForm key={action} t={t} id={`account-${action}-${x.id}`} label={word(t, 'account_' + action)} submit={word(t, 'account_' + action)} disabled={disabled} fields={action === 'Approve' ? [] : [reasonCodeField(t)]}
          onSubmit={v => void run(hrCommand('POST', `person-accounts/${x.id}/${action === 'Approve' || action === 'Refuse' ? 'decision' : 'status'}`, { expectedVersion: x.version, action, reasonCode: v.reasonCode ?? null }))}>
          {action === 'Approve' && <p>{t.accountApproveHint}</p>}</HrForm>)}</li>)}</ul>}
      {data.canLink && <HrForm t={t} id="account-new" label={t.linkAccount} submit={t.linkAccount} disabled={disabled} fields={[{ name: 'accountId', kind: 'select', required: true, hint: t.linkAccountHint,
        options: data.accounts.map(x => [x.id, `${accountName(x.id)} · ${roles(x)}`] as const) }]}
        onSubmit={v => void run(hrCommand('POST', 'person-accounts', { employmentId: e.id, accountId: v.accountId }))}/>}</>}
  </section>
}
