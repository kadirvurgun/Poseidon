import { useState, type ReactNode } from 'react'
import { BackButton } from '../components/BackLink'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { DefinitionGrid, DefinitionPanel, matchesSearch, patternText } from '../components/patterns'
import { isGuid } from './identifiers'
import { hrApi, hrCommand, type HrWorkspace } from './hr-api'
import { minutes } from './hr-format'
import { MyShiftPage, RosterCases, RuleUsed, SheetFollowUp, Violations } from './HrShiftCase'
import { coded, dayText, Missing, reasonCodeField, ShiftBadge, shiftBase, type ShiftCtx } from './hr-shift-parts'
import { maxBatch, rosterStates, shiftApi, workCategories, type Attendance, type AttendanceRow, type Roster, type RosterAction, type RosterSummary, type Shift,
  type ShiftTemplate } from './hr-shift-api'
import { Changes, companyName, Facts, HrForm, HrState, options, PersonName, showTime, sourceFields, useHrData, value, vesselName, wall, word, type Field } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'
import { AboutNote } from '../components/patterns/AboutNote'

// SCREENS-HR-SHIFT: the shift section of people-workspace (52.01, paragraph:459-529, 547-582). 13.05 gives it no own screen.
// A plan never proves attendance, an attendance never changes the plan, and neither is a crew work/rest record.
const base = shiftBase
export type ShiftRoute = { page: 'rosters' | 'templates' | 'mine' } | { page: 'roster' | 'attendance'; id: string }
export function readShiftRoute(tail: string[]): ShiftRoute | null {
  const [a, b] = tail
  if (tail.length === 0) return { page: 'rosters' }
  if (tail.length === 1 && (a === 'templates' || a === 'mine')) return { page: a }
  if (!isGuid(a) || tail.length > 2 || b !== undefined && b !== 'attendance') return null
  return { page: b ? 'attendance' : 'roster', id: a.toLowerCase() }
}
export const shiftHome = ({ shifts }: HrWorkspace) => shifts.rosterRead ? base : shifts.templateRead ? `${base}/templates` : shifts.self ? `${base}/mine` : null

export const daysOf = (from: string, to: string) => {
  const out: string[] = []
  for (let at = Date.parse(from + 'T00:00:00Z'); at <= Date.parse(to + 'T00:00:00Z') && out.length < maxBatch; at += 86400000) out.push(new Date(at).toISOString().slice(0, 10))
  return out
}
const unit = (t: ShiftCtx['t'], r: RosterSummary) => r.departmentName ? <bdi>{r.departmentCode} · {r.departmentName}</bdi> : t.wholeCompany
const numberOrNull = (v: string | null | undefined) => v ? Number(v) : null

export function ShiftScreens({ ctx: shared, route }: { ctx: Ctx; route: ShiftRoute }) {
  const ctx = shared as ShiftCtx, { t, ws, go } = ctx, can = ws.shifts, id = 'id' in route ? route.id : '', tab = route.page === 'templates' || route.page === 'mine' ? route.page : 'rosters'
  const tabs = [['rosters', base, t.rosters, can.rosterRead], ['templates', `${base}/templates`, t.templates, can.templateRead], ['mine', `${base}/mine`, t.myShifts, can.self]] as const
  const allowed = route.page === 'mine' ? can.self : route.page === 'templates' ? can.templateRead : route.page === 'attendance' ? can.attendanceRead : can.rosterRead
  return <>
    <nav aria-label={t.shifts}><EnterpriseActions align="start">{tabs.filter(x => x[3]).map(([key, href, label]) =>
      <Button key={key} variant="outline" aria-current={tab === key ? 'page' : undefined} onClick={() => go(href)}>{label}</Button>)}</EnterpriseActions></nav>
    <AboutNote><p>{t.shiftBoundary}</p></AboutNote>
    {!allowed ? <p role="alert" data-state="forbidden">{t.forbidden}</p> : route.page === 'mine' ? <MyShiftPage ctx={ctx}/> : route.page === 'rosters' ? <Rosters ctx={ctx}/> : route.page === 'templates' ? <Templates ctx={ctx}/>
      : route.page === 'roster' ? <RosterCard key={id} ctx={ctx} id={id}/> : <AttendanceList key={id} ctx={ctx} id={id}/>}
  </>
}

const companies = (ws: HrWorkspace) => ws.legalEntities.map(c => [c.id, `${c.code} · ${c.name}`] as const)
function CompanySelect({ ctx, id, selected, onChange, empty }: { ctx: ShiftCtx; id: string; selected: string; onChange: (v: string) => void; empty: string }) {
  return <><label htmlFor={id}>{ctx.t.f_legalEntityId}</label>
    <select id={id} value={selected} onChange={e => onChange(e.target.value)}><option value="">{empty}</option>{companies(ctx.ws).map(([k, label]) => <option key={k} value={k}>{label}</option>)}</select></>
}

// ---------- Templates ----------
const templateFields = (t: ShiftCtx['t'], x?: ShiftTemplate): Field[] => [
  { name: 'name', required: true, max: 200, initial: x?.name }, { name: 'workCategory', kind: 'select', required: true, options: options(t, workCategories), initial: x?.workCategory, hint: t.workCategoryHint },
  { name: 'startTime', required: true, max: 5, initial: x?.startTime, hint: t.clockHint }, { name: 'endTime', required: true, max: 5, initial: x?.endTime, hint: t.clockHint },
  { name: 'endDayOffset', kind: 'number', required: true, max: 7, initial: String(x?.endDayOffset ?? 0), hint: t.offsetHint },
  { name: 'requiredCount', kind: 'number', required: true, min: 1, max: 500, initial: String(x?.requiredCount ?? 1) },
  { name: 'breakMinutes', kind: 'number', max: 1440, initial: x?.breakMinutes?.toString(), hint: t.breakHint }]
const templateBody = (v: Record<string, string | null>) => ({ name: v.name, workCategory: v.workCategory, startTime: v.startTime, endTime: v.endTime, endDayOffset: numberOrNull(v.endDayOffset),
  requiredCount: numberOrNull(v.requiredCount), breakMinutes: numberOrNull(v.breakMinutes) })

// UAT5 (PO 030 "Ayar ve tanım"): shift templates as a definition grid; a template and a new template open in the side panel next to the list.
// Versions, approval by another person and every allowed action stay the server's answer (allowedActions).
function Templates({ ctx }: { ctx: ShiftCtx }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx, [company, setCompany] = useState('')
  const [query, setQuery] = useState(''), [selected, setSelected] = useState<string | null>(null), [creating, setCreating] = useState(false)
  const { data, error, loading } = useHrData(`shift-templates:${reload}:${company}`, signal => shiftApi.templates({ legalEntityId: company }, signal))
  const items = data?.items ?? [], chosen = creating ? null : items.find(x => x.id === selected) ?? null, close = () => { setSelected(null); setCreating(false) }
  const rows = items.filter(x => matchesSearch(query, x.code, x.name, value(t, x.workCategory)))
  const panel = creating && ws.shifts.templateWrite ? <DefinitionPanel title={t.addTemplate} stage="draft" onClose={close} language={language} testId="shift-template-new">
      <HrForm t={t} id="shift-template" label={t.addTemplate} submit={t.saveDraft} disabled={disabled} fields={[
        { name: 'legalEntityId', kind: 'select', required: true, options: companies(ws) }, { name: 'code', required: true, max: 64, hint: t.codeHint }, ...templateFields(t)]}
        onSubmit={v => void run(hrCommand('POST', 'shift-templates', { legalEntityId: v.legalEntityId, code: v.code, ...templateBody(v) }))}/></DefinitionPanel>
    : chosen && <TemplateDetail key={`${chosen.id}:${chosen.version}`} ctx={ctx} row={chosen} onClose={close}/>
  return <section aria-label={t.templates}><h2>{t.templates}</h2><p>{t.templateHint}</p>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data && <DefinitionGrid id="hr-shift-templates" label={t.templates} language={language} rows={rows} total={items.length} rowKey={x => x.id} selected={chosen?.id ?? null}
      onSelect={key => { setCreating(false); setSelected(key) }} titleHeader={t.templates} rowTitle={x => <bdi>{x.name}</bdi>} rowMeta={x => x.code}
      search={query} onSearch={setQuery} empty={items.length === 0 ? <span data-state="empty">{t.empty}</span> : undefined}
      filters={<div className="hr-filters"><CompanySelect ctx={ctx} id="shift-template-company" selected={company} onChange={v => { close(); setCompany(v) }} empty={t.all}/></div>}
      toolbar={ws.shifts.templateWrite && <Button type="button" size="sm" disabled={disabled} onClick={() => { setSelected(null); setCreating(true) }}>{t.addTemplate}</Button>}
      columns={[{ key: 'state', header: patternText('status', undefined, language), cell: x => <ShiftBadge t={t} state={x.state}/> },
        { key: 'category', header: word(t, 'f_workCategory'), cell: x => value(t, x.workCategory) },
        { key: 'time', header: `${t.f_startTime} – ${t.f_endTime}`, cell: x => <bdi dir="ltr">{x.startTime}–{x.endTime}{x.endDayOffset > 0 && ` (+${x.endDayOffset})`}</bdi> },
        { key: 'version', header: t.versionNo, cell: x => x.revisionNo }, { key: 'company', header: t.f_legalEntityId, cell: x => companyName(ws, x.legalEntityId) }]}
      panel={panel}/>}
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
  </section>
}
function TemplateDetail({ ctx, row: x, onClose }: { ctx: ShiftCtx; row: ShiftTemplate; onClose: () => void }) {
  const { t, ws, disabled, run, language } = ctx
  const step = (action: 'Approve' | 'Cancel' | 'Retire', route: string) => x.allowedActions.includes(action) &&
    <HrForm t={t} id={`shift-template-${action}-${x.id}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)} disabled={disabled} fields={action === 'Approve' ? [] : [reasonCodeField(t)]}
      onSubmit={v => void run(hrCommand('POST', `shift-templates/${x.id}/${route}`, { expectedVersion: x.version, action, reasonCode: v.reasonCode ?? null }))}/>
  return <DefinitionPanel title={<bdi>{x.name}</bdi>} code={x.code} onClose={onClose} language={language} testId="shift-template-detail"
      stage={x.state === 'Draft' ? 'review' : x.state === 'Active' ? 'published' : 'unknown'}>
    <div data-shift-template={x.id}><p><ShiftBadge t={t} state={x.state}/></p>
    <p>{companyName(ws, x.legalEntityId)} · {t.versionNo} {x.revisionNo} · {value(t, x.workCategory)} · <bdi dir="ltr">{x.startTime}–{x.endTime}{x.endDayOffset > 0 && ` (+${x.endDayOffset})`}</bdi>
      {' · '}{t.f_requiredCount}: {x.requiredCount} · {t.f_breakMinutes}: {x.breakMinutes === null ? t.notRecorded : minutes(language, x.breakMinutes)}</p>
    {x.state === 'Draft' && ws.shifts.templateApprove && !x.allowedActions.includes('Approve') && <p data-state="separation">{t.otherPerson}</p>}
    {x.allowedActions.includes('Edit') && <HrForm key={`edit-${x.version}`} t={t} id={`shift-template-edit-${x.id}`} label={t.edit} submit={t.saveDraft} disabled={disabled} fields={templateFields(t, x)}
      onSubmit={v => void run(hrCommand('PUT', `shift-templates/${x.id}`, { expectedVersion: x.version, ...templateBody(v) }))}/>}
    {step('Approve', 'decision')}{step('Cancel', 'status')}
    {x.allowedActions.includes('Revise') && <HrForm key={`revise-${x.version}`} t={t} id={`shift-template-revise-${x.id}`} label={t.a_Revise} submit={t.saveDraft} disabled={disabled} fields={templateFields(t, x)}
      onSubmit={v => void run(hrCommand('POST', 'shift-templates', { revisionOfId: x.id, ...templateBody(v) }))}><p>{t.reviseTemplateHint}</p></HrForm>}
    {step('Retire', 'decision')}
    <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={coded(t, x.stateChanges)}/></details></div>
  </DefinitionPanel>
}

// ---------- Rosters ----------
function Rosters({ ctx }: { ctx: ShiftCtx }) {
  const { t, ws, reload, refresh, go, language } = ctx, [company, setCompany] = useState(''), [state, setState] = useState('')
  const { data, error, loading } = useHrData(`rosters:${reload}:${company}:${state}`, signal => shiftApi.rosters({ legalEntityId: company, state }, signal))
  return <section aria-label={t.rosters}><h2>{t.rosters}</h2>
    <div className="hr-filters"><CompanySelect ctx={ctx} id="roster-company" selected={company} onChange={setCompany} empty={t.all}/>
      <label htmlFor="roster-state">{t.status}</label><select id="roster-state" value={state} onChange={e => setState(e.target.value)}><option value="">{t.openRosters}</option>
        {options(t, rosterStates).map(([k, label]) => <option key={k} value={k}>{label}</option>)}</select></div>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data && (data.items.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.items.map(r => <li key={r.id} data-roster={r.id}>
      <Button type="button" variant="link" onClick={() => go(`${base}/${r.id}`)}>{dayText(language, r.periodFrom)} – {dayText(language, r.periodTo)}</Button> <ShiftBadge t={t} state={r.state}/>
      <p>{companyName(ws, r.legalEntityId)} · {unit(t, r)} · {t.versionNo} {r.revisionNo}</p></li>)}</ul>)}
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {ws.shifts.rosterWrite && <NewRoster ctx={ctx}/>}
  </section>
}
function NewRoster({ ctx }: { ctx: ShiftCtx }) {
  const { t, ws, reload, refresh, disabled, run } = ctx, [company, setCompany] = useState(''), readable = ws.capabilities.organizationRead
  const { data, error, loading } = useHrData(`roster-units:${reload}:${company}`, async signal => company && readable ? (await hrApi.departments(company, signal)).items.filter(x => x.state === 'Active') : [])
  return <section aria-label={t.newRoster}><h3>{t.newRoster}</h3><p>{t.newRosterHint}</p>
    <div className="hr-filters"><CompanySelect ctx={ctx} id="roster-new-company" selected={company} onChange={setCompany} empty={t.choose}/></div>
    {company && !data && <HrState t={t} loading={loading} error={error} retry={refresh}/>}
    {company && data && <HrForm key={company} t={t} id="roster-new" page onCancel={() => ctx.go(base)} label={t.newRoster} submit={t.saveDraft} disabled={disabled} fields={[
      ...data.length > 0 ? [{ name: 'departmentId', kind: 'select' as const, options: data.map(x => [x.id, `${x.code} · ${x.name}`] as const), hint: t.unitHint }] : [],
      { name: 'periodFrom', kind: 'date', required: true }, { name: 'periodTo', kind: 'date', required: true, hint: t.periodHint }]}
      onSubmit={v => void run(hrCommand('POST', 'shift-rosters', { legalEntityId: company, departmentId: v.departmentId ?? null, periodFrom: v.periodFrom, periodTo: v.periodTo }), id => `${base}/${id}`)}>
      {data.length === 0 && <p>{readable ? t.noUnits : t.unitsHidden}</p>}</HrForm>}
  </section>
}

// Explicit choices only: nothing is selected for the planner, and no weekend or holiday is assumed.
function Picks({ label, items, picked, onChange }: { label: string; items: [string, string][]; picked: string[]; onChange: (v: string[]) => void }) {
  return <fieldset><legend>{label}</legend><ul className="hr-list">{items.map(([key, name]) => <li key={key}><label className="hr-pick">
    <input type="checkbox" checked={picked.includes(key)} disabled={!picked.includes(key) && picked.length >= maxBatch}
      onChange={e => onChange(e.target.checked ? [...picked, key] : picked.filter(x => x !== key))}/> {name}</label></li>)}</ul></fieldset>
}

function RosterCard({ ctx, id }: { ctx: ShiftCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, can = ws.shifts
  const { data, error, loading } = useHrData(`roster:${id}:${reload}`, signal => shiftApi.roster(id, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const r = data.roster, at = (iso: string | null) => showTime(language, iso, r.zoneId, t)
  const step = (action: RosterAction, route: 'status' | 'decision', hint?: string) => data.allowedActions.includes(action) &&
    <HrForm key={action} t={t} id={`roster-${action}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)} disabled={disabled} fields={hint ? [] : [reasonCodeField(t)]}
      onSubmit={v => void run(hrCommand('POST', `shift-rosters/${id}/${route}`, { expectedVersion: r.version, action, reasonCode: v.reasonCode ?? null }))}>{hint && <p>{hint}</p>}</HrForm>
  return <article aria-label={t.roster}>
    <BackButton onClick={() => go(base)}/>
    <EnterpriseActions align="start">
      {can.attendanceRead && ['Published', 'Superseded'].includes(r.state) && <Button variant="outline" onClick={() => go(`${base}/${id}/attendance`)}>{t.attendance}</Button>}</EnterpriseActions>
    <h2>{dayText(language, r.periodFrom)} – {dayText(language, r.periodTo)} <ShiftBadge t={t} state={r.state}/></h2>
    <Facts items={[[t.f_legalEntityId, companyName(ws, r.legalEntityId)], [t.f_departmentId, unit(t, r)], [t.versionNo, r.revisionNo], [t.f_zoneId, <bdi key="z" dir="ltr">{r.zoneId}</bdi>],
      [t.submittedAt, at(r.submittedAt)], [t.publishedAt, at(r.publishedAt)]]}/>
    <p>{r.state === 'Published' ? t.publishedOnly : r.state === 'Superseded' ? t.supersededOnly : t.draftOnly}</p>
    {data.blocker && <p role="status" data-blocker={data.blocker}>{t.blockedBy} {word(t, 'code_' + data.blocker)}</p>}
    <RuleUsed ctx={ctx} rule={data.workTimeRule}/><Violations ctx={ctx} rows={data.violations}/>
    {r.state === 'InReview' && can.rosterApprove && !data.allowedActions.includes('Publish') && <p data-state="separation">{t.otherPerson}</p>}
    {data.hiddenConflicts.length > 0 && <p data-state="hidden-conflicts">{t.conflictsHidden} {data.hiddenConflicts.map(x => word(t, 'c_' + x)).join(' · ')}</p>}
    <section aria-label={t.shifts}><h3>{t.shifts}</h3>{data.shifts.length === 0 ? <p data-state="empty">{t.noShifts}</p>
      : <ul className="hr-list">{data.shifts.map(s => <ShiftRow key={s.id} ctx={ctx} data={data} shift={s}/>)}</ul>}</section>
    {data.allowedActions.includes('Amend') && <><AddShifts key={`add-${r.version}`} ctx={ctx} data={data}/><GenerateShifts key={`generate-${r.version}`} ctx={ctx} data={data}/><AssignPerson key={`assign-${r.version}`} ctx={ctx} data={data}/></>}
    {step('Submit', 'status', t.submitRosterHint)}{step('Publish', 'decision', t.publishHint)}{step('Return', 'decision')}{step('Withdraw', 'status')}
    {data.allowedActions.includes('Revise') && <HrForm t={t} id="roster-Revise" label={t.a_Revise} submit={t.a_Revise} disabled={disabled} fields={[]}
      onSubmit={() => void run(hrCommand('POST', `shift-rosters/${id}/revisions`, { expectedVersion: r.version }), x => `${base}/${x}`)}><p>{t.reviseHint}</p></HrForm>}
    {step('Cancel', 'status')}
    {['Published', 'Superseded'].includes(r.state) && <RosterCases ctx={ctx} data={data}/>}
    <Missing ctx={ctx} rules={data.notConfigured}/>
    <section aria-label={t.versions}><h3>{t.versions}</h3><ul className="hr-list">{data.versions.map(v => <li key={v.id}>
      <Button type="button" variant="link" aria-current={v.id === id ? 'page' : undefined} onClick={() => go(`${base}/${v.id}`)}>{t.versionNo} {v.revisionNo}</Button> <ShiftBadge t={t} state={v.state}/>
      {v.publishedAt && <> {at(v.publishedAt)}</>}</li>)}</ul></section>
    <Changes t={t} language={language} changes={coded(t, data.stateChanges)}/>
  </article>
}

function ShiftRow({ ctx, data, shift: s }: { ctx: ShiftCtx; data: Roster; shift: Shift }) {
  const { t, disabled, run, language } = ctx, r = data.roster, edit = data.allowedActions.includes('Amend') && !s.started, at = (iso: string) => showTime(language, iso, r.zoneId, t)
  const amend = (body: Record<string, unknown>) => void run(hrCommand('POST', `shift-rosters/${data.id}/amendments`, { expectedVersion: r.version, ...body }))
  return <li data-shift={s.id}><strong>{dayText(language, s.workDate)} · <bdi>{s.templateName}</bdi></strong> <span data-filled={s.people.length >= s.requiredCount}>{t.filled}: {s.people.length} / {s.requiredCount}</span>
    <p>{value(t, s.workCategory)} · {at(s.startAt)} – {at(s.endAt)}</p>
    {s.people.length > 0 && <ul>{s.people.map(p => <li key={p.assignmentId} data-assigned={p.assignmentId}><PersonName t={t} person={p.person}/>{p.acknowledgement && <> · <span data-answer={p.acknowledgement}>{word(t, 'answer_' + p.acknowledgement)}</span></>}
      {p.conflicts.map(c => <span key={c}> <Badge tone="warning" data-conflict={c}>{word(t, 'c_' + c)}</Badge></span>)}
      {edit && <> <Button type="button" variant="link" disabled={disabled} onClick={() => amend({ action: 'Unassign', assignmentIds: [p.assignmentId] })}>{t.takeOut}</Button></>}</li>)}</ul>}
    {edit && <Button type="button" variant="link" disabled={disabled} onClick={() => amend({ action: 'RemoveShifts', shiftIds: [s.id] })}>{t.removeShift}</Button>}</li>
}

function AddShifts({ ctx, data }: { ctx: ShiftCtx; data: Roster }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx, r = data.roster, readable = ws.shifts.templateRead, [picked, setPicked] = useState<string[]>([])
  const { data: templates, error, loading } = useHrData(`roster-templates:${r.legalEntityId}:${reload}`,
    async signal => readable ? (await shiftApi.templates({ legalEntityId: r.legalEntityId, state: 'Active' }, signal)).items : [])
  if (!readable) return <p data-state="hidden">{t.needsTemplates}</p>
  if (!templates) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  if (templates.length === 0) return <p data-state="empty">{t.noTemplates}</p>
  return <HrForm t={t} id="roster-add" label={t.addShifts} submit={t.addShifts} disabled={disabled || picked.length === 0} fields={[
    { name: 'templateId', kind: 'select', required: true, options: templates.map(x => [x.id, `${x.code} · ${x.name} (${x.startTime}–${x.endTime})`] as const) },
    { name: 'requiredCount', kind: 'number', min: 1, max: 500, hint: t.countHint }, { name: 'fold', kind: 'select', options: [['0', t.foldFirst], ['1', t.foldSecond]], hint: t.foldHint }]}
    onSubmit={v => void run(hrCommand('POST', `shift-rosters/${data.id}/amendments`, { expectedVersion: r.version, action: 'AddShifts', templateId: v.templateId, workDates: [...picked].sort(),
      requiredCount: numberOrNull(v.requiredCount), fold: numberOrNull(v.fold) }))}>
    <p>{t.daysHint}</p><Picks label={t.days} items={daysOf(r.periodFrom, r.periodTo).map(d => [d, dayText(language, d)])} picked={picked} onChange={setPicked}/></HrForm>
}

const weekdays = [1, 2, 3, 4, 5, 6, 7]
function GenerateShifts({ ctx, data }: { ctx: ShiftCtx; data: Roster }) {
  const { t, ws, reload, disabled, run, language } = ctx, r = data.roster, readable = ws.shifts.templateRead, [picked, setPicked] = useState<string[]>([])
  const { data: templates } = useHrData(`pattern-templates:${r.legalEntityId}:${reload}`, async signal => readable ? (await shiftApi.templates({ legalEntityId: r.legalEntityId, state: 'Active' }, signal)).items : [])
  if (!templates || templates.length === 0) return null
  // 4 January 2027 is a Monday; only the name of the day is used.
  const name = (d: number) => new Intl.DateTimeFormat(language, { weekday: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2027, 0, 3 + d)))
  return <HrForm t={t} id="roster-generate" label={t.addPattern} submit={t.addPattern} disabled={disabled || picked.length === 0} fields={[
    { name: 'templateId', kind: 'select', required: true, options: templates.map(x => [x.id, `${x.code} · ${x.name} (${x.startTime}–${x.endTime})`] as const) },
    { name: 'from', kind: 'date', required: true, initial: r.periodFrom }, { name: 'to', kind: 'date', required: true, initial: r.periodTo }, { name: 'everyWeeks', kind: 'number', required: true, min: 1, max: 8, initial: '1', hint: t.everyWeeksHint },
    { name: 'skipHolidays', kind: 'select', required: true, options: [['true', t.skipYes], ['false', t.skipNo]], hint: t.skipHint }, { name: 'requiredCount', kind: 'number', min: 1, max: 500, hint: t.countHint }]}
    onSubmit={v => void run(hrCommand('POST', `shift-rosters/${data.id}/amendments`, { expectedVersion: r.version, action: 'GenerateShifts', templateId: v.templateId, from: v.from, to: v.to, weekdays: picked.map(Number).sort(),
      everyWeeks: numberOrNull(v.everyWeeks), skipHolidays: v.skipHolidays === 'true', requiredCount: numberOrNull(v.requiredCount) }))}>
    <p>{t.patternHint}</p><Picks label={t.weekdays} items={weekdays.map(d => [String(d), name(d)])} picked={picked} onChange={setPicked}/></HrForm>
}

function AssignPerson({ ctx, data }: { ctx: ShiftCtx; data: Roster }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx, r = data.roster, readable = ws.capabilities.employmentRead, open = data.shifts.filter(s => !s.started)
  const [picked, setPicked] = useState<string[]>([])
  const { data: people, error, loading } = useHrData(`roster-people:${r.legalEntityId}:${reload}`, async signal => readable ? hrApi.employments('legalEntityId', r.legalEntityId, signal) : { items: [], truncated: false })
  if (open.length === 0) return null
  if (!readable) return <p data-state="hidden">{t.needsEmployment}</p>
  if (!people) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const active = people.items.filter(e => e.state === 'Active')
  if (active.length === 0) return <p data-state="empty">{t.noEmployment}</p>
  return <HrForm t={t} id="roster-assign" label={t.assign} submit={t.assign} disabled={disabled || picked.length === 0} fields={[{ name: 'employmentId', kind: 'select', required: true, hint: t.assignHint,
    options: active.map(e => [e.id, `${e.person?.displayName ?? value(t, 'Name' + (e.person?.nameState ?? 'Restricted'))} · ${e.employeeNo}`] as const) }]}
    onSubmit={v => void run(hrCommand('POST', `shift-rosters/${data.id}/amendments`, { expectedVersion: r.version, action: 'Assign', employmentId: v.employmentId, shiftIds: picked }))}>
    {people.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <Picks label={t.shifts} items={open.map(s => [s.id, `${dayText(language, s.workDate)} · ${s.templateName} · ${s.people.length} / ${s.requiredCount}`])} picked={picked} onChange={setPicked}/></HrForm>
}

// ---------- Actual attendance ----------
function AttendanceList({ ctx, id }: { ctx: ShiftCtx; id: string }) {
  const { t, ws, reload, refresh, go, language } = ctx
  const { data, error, loading } = useHrData(`attendance:${id}:${reload}`, signal => shiftApi.attendance(id, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const r = data.roster
  return <section aria-label={t.attendance}>{ws.shifts.rosterRead && <EnterpriseActions align="start"><Button variant="outline" onClick={() => go(`${base}/${id}`)}>{t.roster}</Button></EnterpriseActions>}
    <h2>{t.attendance} · {dayText(language, r.periodFrom)} – {dayText(language, r.periodTo)} <ShiftBadge t={t} state={r.state}/></h2>
    <p>{companyName(ws, r.legalEntityId)} · {unit(t, r)} · {t.versionNo} {r.revisionNo}</p><p>{t.attendanceHint}</p>
    <SheetFollowUp ctx={ctx} data={data}/>
    {data.rows.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.rows.map(x => <AttendanceItem key={x.assignmentId} ctx={ctx} row={x} zone={r.zoneId}/>)}</ul>}
    <Missing ctx={ctx} rules={data.notConfigured}/>
  </section>
}
const actualFields = (t: ShiftCtx['t'], zone: string, a?: Attendance): Field[] => [
  { name: 'actualFrom', kind: 'time', required: true, initial: a && wall(a.actualFrom, zone), iso: a?.actualFrom }, { name: 'actualTo', kind: 'time', initial: a && wall(a.actualTo, zone), iso: a?.actualTo, hint: t.openEndHint },
  { name: 'breakMinutes', kind: 'number', max: 1440, initial: a?.breakMinutes?.toString(), hint: t.actualBreakHint },
  ...sourceFields(t).map(f => f.name === 'sourceRef' ? { ...f, required: true, max: 64, initial: a?.sourceRef, hint: t.referenceHint } : { ...f, initial: a?.sourceKind })]
const actualBody = (v: Record<string, string | null>) => ({ actualFrom: v.actualFrom, actualTo: v.actualTo, breakMinutes: numberOrNull(v.breakMinutes), sourceKind: v.sourceKind, sourceRef: v.sourceRef })

function AttendanceItem({ ctx, row: x, zone }: { ctx: ShiftCtx; row: AttendanceRow; zone: string }) {
  const { t, ws, disabled, run, language } = ctx, at = (iso: string | null) => showTime(language, iso, zone, t)
  return <li data-attendance={x.assignmentId}><strong>{dayText(language, x.workDate)} · <PersonName t={t} person={x.person}/></strong> {!x.attendance && <span data-state="no-record">{t.noRecord}</span>}
    <Facts items={[[t.plan, <>{at(x.plannedFrom)} – {at(x.plannedTo)}</>], [t.actual, x.attendance ? null : t.notRecorded]].filter(f => f[1] !== null) as [string, ReactNode][]}/>
    {x.attendance && <AttendanceRecord ctx={ctx} record={x.attendance} zone={zone}/>}
    {x.correction && <section aria-label={t.openCorrection} data-correction={x.correction.id}><h4>{t.openCorrection}</h4><p>{t.openCorrectionHint}</p><AttendanceRecord ctx={ctx} record={x.correction} zone={zone}/></section>}
    {x.annulledCount > 0 && <p>{t.annulledBefore}: {x.annulledCount}</p>}
    {x.canRecord && <HrForm t={t} id={`attendance-new-${x.assignmentId}`} label={t.recordAttendance} submit={t.save} disabled={disabled} zone={zone} fields={actualFields(t, zone)}
      onSubmit={v => void run(hrCommand('POST', 'shift-attendance', { assignmentId: x.assignmentId, ...actualBody(v) }))}/>}
    {x.workRestVesselIds.length > 0 && <p>{t.crewWorkRest} {x.workRestVesselIds.map(v => <span key={v}> <a href={`/app/watchkeeping/${v}`}>{vesselName(ws, t, v)}</a></span>)}</p>}</li>
}
function AttendanceRecord({ ctx, record: a, zone }: { ctx: ShiftCtx; record: Attendance; zone: string }) {
  const { t, ws, disabled, run, language } = ctx, at = (iso: string | null) => showTime(language, iso, zone, t)
  const step = (action: 'Verify' | 'Return' | 'Annul') => a.allowedActions.includes(action) &&
    <HrForm t={t} id={`attendance-${action}-${a.id}`} label={word(t, 'at_' + action)} submit={word(t, 'at_' + action)} disabled={disabled} fields={action === 'Verify' ? [] : [reasonCodeField(t)]}
      onSubmit={v => void run(hrCommand('POST', `shift-attendance/${a.id}/decision`, { expectedVersion: a.version, action, reasonCode: v.reasonCode ?? null }))}>{action === 'Verify' && <p>{t.verifyHint}</p>}</HrForm>
  return <div data-record={a.id}><ShiftBadge t={t} state={a.state}/>
    <Facts items={[[t.actual, <>{at(a.actualFrom)} – {a.actualTo ? at(a.actualTo) : t.endUnknown}</>], [t.f_breakMinutes, a.breakMinutes === null ? t.notRecorded : minutes(language, a.breakMinutes)],
      [t.workedHours, a.workedMinutes === null ? t.unknownHours : minutes(language, a.workedMinutes)], [t.f_sourceRef, <bdi key="s">{value(t, a.sourceKind)} · {a.sourceRef}</bdi>],
      [t.personStatement, a.statement ? word(t, 'answer_' + a.statement) : t.notRecorded], [t.verifiedAt, at(a.verifiedAt)]]}/>
    {a.state === 'Recorded' && ws.shifts.attendanceVerify && !a.allowedActions.includes('Return') && <p data-state="separation">{t.otherPerson}</p>}
    {a.allowedActions.includes('Edit') && <HrForm key={`edit-${a.version}`} t={t} id={`attendance-edit-${a.id}`} label={t.correct} submit={t.save} disabled={disabled} zone={zone} fields={actualFields(t, zone, a)}
      onSubmit={v => void run(hrCommand('PUT', `shift-attendance/${a.id}`, { expectedVersion: a.version, ...actualBody(v) }))}/>}
    {a.allowedActions.includes('Correct') && <HrForm key={`correct-${a.version}`} t={t} id={`attendance-correct-${a.id}`} label={t.correctVerified} submit={t.save} disabled={disabled} zone={zone} fields={actualFields(t, zone, a)}
      onSubmit={v => void run(hrCommand('POST', 'shift-attendance', { assignmentId: a.assignmentId, correctsId: a.id, ...actualBody(v) }))}><p>{t.correctVerifiedHint}</p></HrForm>}
    {step('Verify')}{step('Return')}{step('Annul')}
    <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={coded(t, a.stateChanges)}/></details></div>
}
