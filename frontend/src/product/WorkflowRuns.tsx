import { DateTimeText } from '../components/DateTimeText'
import { formatDay } from '../lib/datetime'
import { useState, type ReactNode } from 'react'
import { ConfirmAction, DefinitionGrid, DefinitionPanel, FourEyesNote, matchesSearch, patternText } from '../components/patterns'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { definitionState, eventName } from './integration-definition-view'
import { Choice, Save, tidy } from './IntegrationDefinitionForms'
import { State, definitionCommands } from './IntegrationDefinitionWorkspace'
import { personName } from './management-review-view'
import { textOrNull } from './risk-api'
import { RiskField, RiskReason, reasonValid } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import type { Person } from './management-review-api'
import { parseSpans, runPath, settingPath, spansText, type Approvers, type Calendar, type Deputy, type MyTasks, type RunPage, type RunRow, type Setting, type SettingList, type StartOption, type Task, type WorkflowRun } from './workflow-run-api'
import { blockerText, missingText, nodeById, nodeName, resultName, stepName, subjectName, wayName, type WorkflowCopy } from './workflow-view'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { StepProgress, type ProgressStep } from '../components/patterns/StepProgress'
import { FlowDiagram, useManageCopy } from '../components/manage'
import type { Content, Node } from './workflow-api'
import { presentationText } from '../i18n/presentation'
import { AboutNote } from '../components/patterns/AboutNote'

// 54.03 §7-9 and §12: the settings a company enters, the runs of a published text and the tasks of the reader. The decision on a record has no
// control here; it is given on the page of its module.
export type Send = (method: 'POST' | 'PUT', path: string, body: unknown, back: string) => void
type Props = { x: WorkflowCopy; busy: boolean; send: Send; go: (href: string, edit?: string | null) => void }
export const screen = '/app/workflow-engine', settingHref = (id: string) => `${screen}?setting=${id}`, runHref = (id: string) => `${screen}?run=${id}`
export const weekday = (day: number, x: WorkflowCopy) => new Intl.DateTimeFormat(x.language, { weekday: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2024, 0, day)))
const inZone = (instant: string, zone: string | null, x: WorkflowCopy) => {
  if (zone === null) return utc(instant)
  // A zone name that only the server knows must not hide the time.
  try { return `${new Intl.DateTimeFormat(x.language, { dateStyle: 'medium', timeStyle: 'short', timeZone: zone }).format(new Date(instant))} (${zone})` } catch { return utc(instant) }
}
const settingName = (kind: string, subjectType: string | null, x: WorkflowCopy) => kind === 'CALENDAR' ? x.w.calendar : `${x.w.approvers}: ${subjectName(subjectType ?? '', x)}`

// ---- Settings -----------------------------------------------------------------------
// UAT2-DEFS-20261207: the settings (approvers, working calendar) as a definition grid; a setting opens in the side panel.
export function Settings({ view, x, busy, send, go, current, panel }: Props & { view: SettingList; current: string | null; panel?: ReactNode }) {
  const { w } = x, [companyId, setCompany] = useState(view.companies.length === 1 ? view.companies[0].id : null), [target, setTarget] = useState<string | null>(null), [id] = useState(() => crypto.randomUUID())
  const [query, setQuery] = useState(''), [creating, setCreating] = useState(false)
  const exists = (kind: string, subjectType: string | null) => view.items.some(v => v.company.id === companyId && v.kind === kind && v.subjectType === subjectType)
  const offers: [string, string][] = [...(exists('CALENDAR', null) ? [] : [['CALENDAR', w.calendar] as [string, string]]), ...view.subjectTypes.filter(s => !exists('APPROVERS', s)).map((s): [string, string] => [s, settingName('APPROVERS', s, x)])]
  const rows = view.items.filter(v => matchesSearch(query, settingName(v.kind, v.subjectType, x), v.name, v.company.code))
  return <section className="risk-panel" aria-label={w.settingsTab}><h2>{w.settingsTab}</h2><p className="risk-note">{w.settingsHelp}</p>
    <DefinitionGrid id="workflow-settings" label={w.settingsTab} rows={rows} total={view.items.length} rowKey={v => v.id} selected={creating ? null : current} onSelect={key => { setCreating(false); go(settingHref(key)) }}
      titleHeader={w.settingKind} rowTitle={v => settingName(v.kind, v.subjectType, x)} rowMeta={v => v.name ?? undefined} search={query} onSearch={setQuery}
      commands={definitionCommands<(typeof view.items)[number]>({ canWrite: view.canWrite, offline: busy, offlineText: x.r.loading, language: x.language, onNew: () => setCreating(true), onEdit: key => { setCreating(false); go(settingHref(key), key) }, onRetire: key => { setCreating(false); go(settingHref(key)) } })}
      empty={!view.items.length ? x.r.empty : undefined} panel={creating ? <DefinitionPanel title={w.newSetting} stage="draft" onClose={() => setCreating(false)} language={x.language} testId="workflow-setting-new">
        <Choice label={x.m.company} value={companyId} x={x} options={view.companies.map(c => [c.id, name(c.code, c.name)])} onChange={v => { setCompany(v); setTarget(null) }}/>
        <Choice label={w.settingKind} value={target} x={x} options={offers} onChange={setTarget}/>
        <EnterpriseActions><Button variant="outline" onClick={() => setCreating(false)}>{x.r.cancel}</Button><Button disabled={busy || companyId === null || target === null} onClick={() => send('POST', settingPath, { id, companyId, kind: target === 'CALENDAR' ? 'CALENDAR' : 'APPROVERS', subjectType: target === 'CALENDAR' ? null : target }, settingHref(id))}>{w.newSetting}</Button></EnterpriseActions></DefinitionPanel> : panel}
      columns={[{ key: 'state', header: patternText('status'), cell: v => <State state={v.state} x={x}/> }, { key: 'company', header: x.m.company, cell: v => v.company.code },
        { key: 'version', header: x.i.versionNo, cell: v => v.versionNo }, { key: 'approved', header: x.i.approvedVersion, cell: v => v.approvedVersionNo ?? x.t.notSet }]}/>
  </section>
}

export function SettingDetail({ record: s, x, busy, send, go, onEdit, problem }: Props & { record: Setting; onEdit: () => void; problem?: string | null }) {
  const { i, r: t, w } = x, [reason, setReason] = useState(''), ready = !busy && reasonValid(reason), { version: expectedVersion, contentHash } = s, back = settingHref(s.id), path = `${settingPath}/${s.id}`
  const decide = (decision: string) => send('POST', `${path}/decision`, { expectedVersion, contentHash, decision, reason: reason.trim() }, back), step = (suffix: string) => send('POST', `${path}/${suffix}`, { expectedVersion, reason: reason.trim() }, back)
  return <DefinitionPanel title={settingName(s.kind, s.subjectType, x)} code={`${i.versionNo} ${s.versionNo}`} stage={definitionStage(s.state)} onClose={() => go(`${screen}?tab=settings`)} testId="workflow-setting">
    {problem && <div role="alert" className="risk-banner risk-banner-incomplete"><p>{problem}</p></div>}
    <p><State state={s.state} x={x}/> {i.versionNo} {s.versionNo}{s.provenance === 'SyntheticUnverified' && <> · <SystemValue value={s.provenance}/></>}</p>
    <dl className="risk-facts"><dt>{x.m.company}</dt><dd>{name(s.company.code, s.company.name)}</dd><dt>{i.approvedVersion}</dt><dd>{s.approvedVersionNo ?? x.t.notSet}</dd></dl><AboutNote><p>{w.companyRule}</p></AboutNote>
    {s.calendar && <CalendarView calendar={s.calendar} record={s} x={x}/>}
    {s.approvers && <ApproversView approvers={s.approvers} people={s.people} x={x}/>}
    {s.missing.length > 0 && <><h3>{t.blockers}</h3><ul>{s.missing.map(code => <li key={code} data-missing={code}>{missingText(code, [], x)}</li>)}</ul></>}
    <EnterpriseActions>{s.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{t.edit}</Button>}{s.canSubmit && <Button disabled={busy} onClick={() => send('POST', `${path}/submit`, { expectedVersion, contentHash }, back)}>{t.submit}</Button>}</EnterpriseActions>
    {s.state === 'IN_REVIEW' && <FourEyesNote>{i.independent}</FourEyesNote>}
    {s.canDecide && !s.canApprove && <p role="note" data-state="self-authorization">{presentationText('fourEyes.namedCannotApprove', undefined, x.language)}</p>}
    {(s.canDecide || s.canRevise || s.canRetire) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/><EnterpriseActions>
      {s.canDecide && <>{s.canApprove && <ConfirmAction label={w.approveSetting} disabled={!ready} onConfirm={() => decide('APPROVE')}/>}<Button variant="outline" disabled={!ready} onClick={() => decide('RETURN')}>{t.returnAction}</Button><ConfirmAction variant="outline" label={t.reject} disabled={!ready} onConfirm={() => decide('REJECT')}/></>}
      {s.canRevise && <Button variant="outline" disabled={!ready} onClick={() => step('revise')}>{i.revise}</Button>}{s.canRetire && <ConfirmAction variant="outline" label={i.retire} disabled={!ready} onConfirm={() => step('retire')}/>}</EnterpriseActions></div>}
    <details><summary>{t.revisions}</summary><ul>{s.history.map(e => <li key={e.revision}>{e.revision} · {i.versionNo} {e.versionNo} · {eventName(e.reasonCode, x)} · {definitionState(e.state, x)} · {personName(e.actorId, s.people, x)} · {utc(e.savedAt)}{e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </DefinitionPanel>
}
/** Where a reviewed definition is in the draft → approval → in-use strip; an unknown state never reads as published. */
export const definitionStage = (state: string) => state === 'DRAFT' || state === 'RETURNED' ? 'draft' as const : state === 'IN_REVIEW' ? 'review' as const
  : state === 'APPROVED' || state === 'PUBLISHED' ? 'published' as const : 'unknown' as const
function CalendarView({ calendar: c, record, x }: { calendar: Calendar; record: Setting; x: WorkflowCopy }) {
  const { w } = x, none = x.t.notSet
  return <><dl className="risk-facts"><dt>{x.i.name}</dt><dd>{c.name ?? none}</dd><dt>{w.timeZone}</dt><dd>{c.timeZone ?? none}</dd>
      {[1, 2, 3, 4, 5, 6, 7].map(day => <div key={day} style={{ display: 'contents' }}><dt>{weekday(day, x)}</dt><dd data-day={day}>{spansText(c.days.find(d => d.day === day)?.spans ?? []) || w.closed}</dd></div>)}<dt>{x.notes}</dt><dd>{c.notes ?? none}</dd></dl>
    <h3>{w.holidays}</h3>{!c.holidays.length ? <p>{x.r.empty}</p> : <ul>{c.holidays.map(h => <li key={h.date}><DateTimeText value={h.date} language={x.language}/> · {presentTitle(h.name) ?? none} · {spansText(h.spans) || w.closed}</li>)}</ul>}
    {record.examples.length > 0 && <><h3>{w.examples}</h3><ul>{record.examples.map(e => <li key={e.minutes} data-example={e.minutes}>{e.minutes} {w.minutes}: {e.dueAt ? inZone(e.dueAt, c.timeZone, x) : w.noWorkingTime}</li>)}</ul></>}</>
}
function ApproversView({ approvers: a, people, x }: { approvers: Approvers; people: Person[]; x: WorkflowCopy }) {
  const { w } = x, none = x.t.notSet, minutes = (v: number | null) => v === null ? none : `${v} ${w.minutes}`
  return <><dl className="risk-facts"><dt>{x.i.name}</dt><dd>{presentTitle(a.name) ?? none}</dd>{a.steps.map(s => <div key={s.step} style={{ display: 'contents' }}><dt>{w.moduleStep}: {stepName(s.step, x)}</dt><dd data-step={s.step}>{s.people.map(p => personName(p, people, x)).join('; ') || none} · {minutes(s.durationMinutes)}</dd></div>)}
    <dt>{w.additional}</dt><dd>{minutes(a.additionalMinutes)}</dd><dt>{w.reminder}</dt><dd>{minutes(a.reminderMinutes)}</dd><dt>{w.escalation}</dt><dd>{minutes(a.escalationMinutes)}</dd><dt>{w.escalationTo}</dt><dd>{a.escalationId ? personName(a.escalationId, people, x) : none}</dd><dt>{x.notes}</dt><dd>{a.notes ?? none}</dd>
    <dt>{w.deputies}</dt><dd data-testid="workflow-deputies">{a.deputies?.length ? <ul>{a.deputies.map(d => <li key={d.principalId + d.deputyId + d.from}>{personName(d.principalId, people, x)} → {personName(d.deputyId, people, x)} · {utc(d.from)} – {utc(d.until)}</li>)}</ul> : none}</dd></dl></>
}
// UAT-WF-02 (54.03 paragraph 311): a deputy window is bounded (at most 90 days), never the approver themself and never a deputy of a deputy.
export const deputyDays = 90
const localInput = (iso: string) => { const d = new Date(iso); return Number.isNaN(d.getTime()) ? '' : new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16) }
const instant = (local: string) => { const d = new Date(local); return local === '' || Number.isNaN(d.getTime()) ? null : d.toISOString() }
export function deputyProblem(rows: readonly Deputy[]): string | null {
  const principals = new Set(rows.map(r => r.principalId))
  for (const r of rows) {
    const from = Date.parse(r.from), until = Date.parse(r.until)
    if (!r.principalId || !r.deputyId || Number.isNaN(from) || Number.isNaN(until)) return 'deputy_incomplete'
    if (r.principalId === r.deputyId) return 'deputy_self'
    if (principals.has(r.deputyId)) return 'deputy_chain'
    if (until <= from || until - from > deputyDays * 86400000) return 'deputy_window'
  }
  return new Set(rows.map(r => `${r.principalId} ${r.deputyId} ${r.from}`)).size === rows.length ? null : 'deputy_duplicate'
}

export function SettingEditor({ record: s, x, busy, send, onCancel }: Props & { record: Setting; onCancel: () => void }) {
  const save = (body: Record<string, unknown>) => send('PUT', `${settingPath}/${s.id}/draft`, { expectedVersion: s.version, calendar: null, approvers: null, ...body }, settingHref(s.id))
  return <DefinitionPanel title={settingName(s.kind, s.subjectType, x)} code={`${x.i.versionNo} ${s.versionNo}`} stage="draft" onClose={onCancel} language={x.language} testId="workflow-setting-form"><p className="risk-note">{x.w.settingsHelp}</p>
    {s.calendar && <CalendarForm calendar={s.calendar} x={x} busy={busy} onCancel={onCancel} onSave={calendar => save({ calendar })}/>}
    {s.approvers && <ApproversForm record={s} approvers={s.approvers} x={x} busy={busy} onCancel={onCancel} onSave={approvers => save({ approvers })}/>}</DefinitionPanel>
}
type Form<T> = { x: WorkflowCopy; busy: boolean; onCancel: () => void; onSave: (value: T) => void }
function CalendarForm({ calendar: c, x, busy, onCancel, onSave }: Form<Calendar> & { calendar: Calendar }) {
  const { w } = x, [title, setTitle] = useState(c.name ?? ''), [zone, setZone] = useState(c.timeZone ?? ''), [notes, setNotes] = useState(c.notes ?? ''), [days, setDays] = useState(() => [1, 2, 3, 4, 5, 6, 7].map(d => spansText(c.days.find(v => v.day === d)?.spans ?? [])))
  const [holidays, setHolidays] = useState(() => c.holidays.map(h => ({ date: h.date, name: h.name ?? '', hours: spansText(h.spans) })))
  const holiday = (at: number, patch: Partial<typeof holidays[number]>) => setHolidays(rows => rows.map((r, k) => k === at ? { ...r, ...patch } : r))
  const ready = days.every(d => parseSpans(d) !== null) && holidays.every(h => h.date !== '' && parseSpans(h.hours) !== null) && new Set(holidays.map(h => h.date)).size === holidays.length
  const save = () => onSave({ name: tidy(title), timeZone: tidy(zone), days: days.map((d, at) => ({ day: at + 1, spans: parseSpans(d) ?? [] })).filter(d => d.spans.length > 0), holidays: holidays.map(h => ({ date: h.date, name: tidy(h.name), spans: parseSpans(h.hours) ?? [] })), notes: tidy(notes) })
  return <><RiskField label={x.i.name}><input value={title} maxLength={200} onChange={e => setTitle(e.target.value)}/></RiskField>
    <RiskField label={w.timeZone} hint={w.timeZoneHint}><input value={zone} maxLength={64} list="workflow-zones" onChange={e => setZone(e.target.value)}/></RiskField><datalist id="workflow-zones">{['UTC', ...Intl.supportedValuesOf('timeZone')].map(z => <option key={z} value={z}/>)}</datalist>
    <fieldset className="risk-rating"><legend>{w.workingHours}</legend><p className="risk-note">{w.workingHoursHint}</p>{days.map((v, at) => <RiskField key={at} label={weekday(at + 1, x)}><input value={v} maxLength={120} aria-invalid={parseSpans(v) === null} onChange={e => setDays(rows => rows.map((r, k) => k === at ? e.target.value : r))}/></RiskField>)}</fieldset>
    <fieldset className="risk-rating"><legend>{w.holidays}</legend><p className="risk-note">{w.holidaysHint}</p>{holidays.map((h, at) => <div key={at} className="risk-rating" role="group" aria-label={h.date ? formatDay(h.date, { locale: x.language }) : w.addHoliday}><RiskField label={w.day}><input type="date" value={h.date} min="2000-01-01" max="2200-12-31" required onChange={e => holiday(at, { date: e.target.value })}/></RiskField>
      <RiskField label={x.i.name}><input value={h.name} maxLength={200} onChange={e => holiday(at, { name: e.target.value })}/></RiskField><RiskField label={w.workingHours}><input value={h.hours} maxLength={120} aria-invalid={parseSpans(h.hours) === null} onChange={e => holiday(at, { hours: e.target.value })}/></RiskField>
      <Button variant="outline" size="sm" onClick={() => setHolidays(rows => rows.filter((_, k) => k !== at))}>{x.r.remove}: {h.date ? formatDay(h.date, { locale: x.language }) : w.day}</Button></div>)}
      {holidays.length < 400 && <Button variant="outline" size="sm" onClick={() => setHolidays(rows => [...rows, { date: '', name: '', hours: '' }])}>{w.addHoliday}</Button>}</fieldset>
    <RiskField label={x.notes}><textarea rows={3} value={notes} maxLength={4000} onChange={e => setNotes(e.target.value)}/></RiskField>
    <Save x={x} busy={busy} ready={ready} onCancel={onCancel} onSave={save}/></>
}
const valid = (v: number | null, max: number) => v === null || Number.isInteger(v) && v >= 1 && v <= max
function Minutes({ label, value, max, onChange, x }: { label: string; value: number | null; max: number; onChange: (value: number | null) => void; x: WorkflowCopy }) {
  return <RiskField label={label} hint={x.w.minutesHint}><input type="number" min={1} max={max} step={1} value={value ?? ''} onChange={e => onChange(e.target.value === '' ? null : Number(e.target.value))}/></RiskField>
}
function ApproversForm({ record, approvers, x, busy, onCancel, onSave }: Form<Approvers> & { record: Setting; approvers: Approvers }) {
  const { w } = x, [a, setValue] = useState(approvers), set = (patch: Partial<Approvers>) => setValue(v => ({ ...v, ...patch })), known = [...record.people]
  // A stored person who is no longer offered stays visible, so that saving another field does not remove that person.
  for (const id of [...approvers.steps.flatMap(s => s.people), approvers.escalationId, ...(approvers.deputies ?? []).flatMap(d => [d.principalId, d.deputyId])]) if (id !== null && !known.some(p => p.id === id)) known.push({ id, roles: [] })
  const rows = record.moduleSteps.map(m => a.steps.find(s => s.step === m.code) ?? { step: m.code, people: [], durationMinutes: null }), step = (code: string, patch: Partial<typeof rows[number]>) => set({ steps: rows.map(s => s.step === code ? { ...s, ...patch } : s) })
  const deputies = a.deputies ?? [], deputy = (at: number, patch: Partial<Deputy>) => set({ deputies: deputies.map((d, k) => k === at ? { ...d, ...patch } : d) }), problem = deputyProblem(deputies)
  const ready = rows.every(s => valid(s.durationMinutes, 525600)) && valid(a.additionalMinutes, 525600) && valid(a.reminderMinutes, 43200) && valid(a.escalationMinutes, 43200) && problem === null
  return <><p className="risk-note">{x.m.personNote}</p><p className="risk-note">{w.peopleNote}</p><RiskField label={x.i.name}><input value={a.name ?? ''} maxLength={200} onChange={e => set({ name: textOrNull(e.target.value) })}/></RiskField>
    {rows.map(s => <fieldset key={s.step} className="risk-rating"><legend>{w.moduleStep}: {stepName(s.step, x)}</legend><p className="risk-note">{w.permission}: {record.moduleSteps.find(m => m.code === s.step)?.permission ?? w.appointment}</p>
      {known.map(p => <label key={p.id} className="risk-check"><input type="checkbox" checked={s.people.includes(p.id)} disabled={!s.people.includes(p.id) && s.people.length >= 16} onChange={e => step(s.step, { people: e.target.checked ? [...s.people, p.id] : s.people.filter(v => v !== p.id) })}/>{personName(p.id, known, x)}</label>)}
      <Minutes label={w.duration} value={s.durationMinutes} max={525600} x={x} onChange={durationMinutes => step(s.step, { durationMinutes })}/></fieldset>)}
    <Minutes label={w.additional} value={a.additionalMinutes} max={525600} x={x} onChange={additionalMinutes => set({ additionalMinutes })}/><Minutes label={w.reminder} value={a.reminderMinutes} max={43200} x={x} onChange={reminderMinutes => set({ reminderMinutes })}/>
    <Minutes label={w.escalation} value={a.escalationMinutes} max={43200} x={x} onChange={escalationMinutes => set({ escalationMinutes })}/><Choice label={w.escalationTo} value={a.escalationId} x={x} options={known.map(p => [p.id, personName(p.id, known, x)])} onChange={escalationId => set({ escalationId })}/>
    <fieldset className="risk-rating" data-testid="workflow-deputy-form"><legend>{w.deputies}</legend><p className="risk-note">{w.deputyNote}</p>
      {deputies.map((d, at) => <div key={at} className="risk-link-edit" role="group" aria-label={`${w.deputies} ${at + 1}`}>
        <Choice label={w.principal} value={d.principalId || null} x={x} options={known.map(p => [p.id, personName(p.id, known, x)])} onChange={principalId => deputy(at, { principalId: principalId ?? '' })}/>
        <Choice label={w.deputy} value={d.deputyId || null} x={x} options={known.filter(p => p.id !== d.principalId).map(p => [p.id, personName(p.id, known, x)])} onChange={deputyId => deputy(at, { deputyId: deputyId ?? '' })}/>
        <RiskField label={w.deputyFrom}><input type="datetime-local" value={localInput(d.from)} onChange={e => deputy(at, { from: instant(e.target.value) ?? '' })}/></RiskField>
        <RiskField label={w.deputyUntil}><input type="datetime-local" value={localInput(d.until)} onChange={e => deputy(at, { until: instant(e.target.value) ?? '' })}/></RiskField>
        <Button variant="outline" size="sm" onClick={() => set({ deputies: deputies.filter((_, k) => k !== at) })}>{x.r.remove}</Button></div>)}
      {problem !== null && <p role="alert" className="risk-note">{word(w, 'dp_', problem)}</p>}
      {deputies.length < 32 && <Button variant="outline" size="sm" onClick={() => set({ deputies: [...deputies, { principalId: '', deputyId: '', from: '', until: '' }] })}>{w.addDeputy}</Button>}</fieldset>
    <RiskField label={x.notes}><textarea rows={3} value={a.notes ?? ''} maxLength={4000} onChange={e => set({ notes: textOrNull(e.target.value) })}/></RiskField>
    <Save x={x} busy={busy} ready={ready} onCancel={onCancel} onSave={() => onSave({ ...a, name: tidy(a.name), notes: tidy(a.notes), steps: rows, deputies })}/></>
}

// ---- Runs ---------------------------------------------------------------------------
export const runState = (r: Pick<RunRow, 'state' | 'blockCode'>, x: WorkflowCopy) => r.state === 'RUNNING' ? x.w.running : r.state === 'CANCELLED' ? x.o.cancelled : r.blockCode ? `${x.ends.BLOCKED}: ${blockText(r.blockCode, x)}` : x.ends[r.state]
const blockText = (code: string, x: WorkflowCopy) => Object.hasOwn(x.ends, code) ? x.ends[code] : word(x.w, 'bc_', code)
export function Runs({ page, options, current, x, busy, send, go, onPage }: Props & { page: RunPage; options?: StartOption[]; current: string | null; onPage: (offset: number) => void }) {
  const { w } = x
  return <><section className="risk-panel" aria-label={w.runsTab}><h2>{w.runsTab}</h2>{!page.items.length ? <p role="status">{x.r.empty}</p> : <ul className="risk-list">{page.items.map(r => <li key={r.id} aria-current={r.id === current ? 'true' : undefined}>
      <Button variant="link" onClick={() => go(runHref(r.id))}>{name(subjectName(r.subjectType, x), r.reference)}</Button> · <span data-state={r.state}>{runState(r, x)}</span><br/><small>{r.company.code} · {x.i.versionNo} {r.versionNo} · {utc(r.startedAt)} · {w.openTasks}: {r.openTasks}{r.overdueTasks > 0 && <> · {w.ph_OVERDUE}: {r.overdueTasks}</>}</small></li>)}</ul>}
      {(page.offset > 0 || page.hasMore) && <EnterpriseActions><Button variant="outline" disabled={page.offset === 0} onClick={() => onPage(Math.max(0, page.offset - page.limit))}>{x.c.previous}</Button><Button variant="outline" disabled={!page.hasMore} onClick={() => onPage(page.offset + page.limit)}>{x.c.next}</Button></EnterpriseActions>}</section>
    {options && <StartForm options={options} x={x} busy={busy} send={send} go={go}/>}</>
}
function StartForm({ options, x, busy, send, go }: Props & { options: StartOption[] }) {
  const { w } = x, [id] = useState(() => crypto.randomUUID()), [chosen, setChosen] = useState<string | null>(null), [subjectId, setRecord] = useState<string | null>(null), key = (o: StartOption) => `${o.subjectType} ${o.company.id}`, option = options.find(o => key(o) === chosen)
  return <section className="risk-panel" aria-label={w.startRun}><h2>{w.startRun}</h2><p className="risk-note">{w.startNote}</p>
    {!options.length ? <p role="status">{w.noStart}</p> : <><Choice label={w.recordType} value={chosen} x={x} options={options.map(o => [key(o), `${subjectName(o.subjectType, x)} · ${o.company.code} · ${x.i.versionNo} ${o.versionNo}`])} onChange={v => { setChosen(v); setRecord(null) }}/>
      {option && option.missing.length > 0 && <><ul>{option.missing.map(code => <li key={code} data-missing={code}>{blockerText(code, [], x)}</li>)}</ul><Button variant="link" onClick={() => go(`${screen}?tab=settings`)}>{w.settingsTab}</Button></>}
      {option && !option.missing.length && (!option.records.length ? <p role="status">{w.noStart}</p> : <><Choice label={w.record} value={subjectId} x={x} options={option.records.map(r => [r.id, `${r.reference ?? r.id.slice(0, 8)} · ${utc(r.at) ?? x.t.notSet}`])} onChange={setRecord}/>
        {option.more && <p className="risk-note">{w.firstRows}</p>}
        <EnterpriseActions><Button disabled={busy || subjectId === null} onClick={() => send('POST', runPath, { id, companyId: option.company.id, subjectType: option.subjectType, subjectId }, runHref(id))}>{w.startRun}</Button></EnterpriseActions></>)}</>}</section>
}

export function RunDetail({ record: d, x, busy, send, go }: Props & { record: WorkflowRun }) {
  const { w, r: t, i } = x, [reason, setReason] = useState(''), [person, setPerson] = useState<Readonly<Record<string, string | null>>>({}), ready = !busy && reasonValid(reason), expectedVersion = d.version, path = `${runPath}/${d.id}`, back = runHref(d.id), node = (id: string) => nodeById(id, d.content.nodes, x)
  const post = (suffix: string, body: Record<string, unknown>) => send('POST', path + suffix, { expectedVersion, ...body }, back), named = (ids: readonly string[]) => ids.map((p): [string, string] => [p, personName(p, d.people, x)]), people = (nodeId: string) => named(d.assignable.find(a => a.nodeId === nodeId)?.people ?? [])
  const acts = d.canCancel || d.canAssign || d.tasks.some(v => v.votes.length > 0 || v.canReassign)
  return <section className="risk-panel risk-detail" aria-labelledby="workflow-run"><h2 id="workflow-run">{name(subjectName(d.subjectType, x), d.reference)}</h2><p data-state={d.state}><strong>{runState(d, x)}</strong></p>
    <dl className="risk-facts"><dt>{x.m.company}</dt><dd>{name(d.company.code, d.company.name)}</dd><dt>{w.record}</dt><dd data-source={d.sourceState}>{word(w, 'src_', d.sourceState)}{d.href && <> · <Button variant="link" onClick={() => go(d.href!)}>{w.openRecord}</Button></>}</dd>
      <dt>{w.pinned}</dt><dd>{d.definitionCode} {i.versionNo} {d.versionNo} · {w.calendar} {i.versionNo} {d.calendarVersionNo} · {w.approvers} {i.versionNo} {d.approversVersionNo}</dd><dt>{w.ev_STARTED}</dt><dd>{personName(d.startedBy, d.people, x)} · {utc(d.startedAt)}</dd>{d.endedAt && <><dt>{w.ev_FINISHED}</dt><dd>{utc(d.endedAt)}</dd></>}</dl>
    {d.canAdvance && <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => post('/advance', {})}>{w.advance}</Button></EnterpriseActions>}
    <RunProgress run={d} x={x}/>
    <h3>{w.steps}</h3><ol>{d.trace.map((s, at) => <li key={at} data-node={s.nodeId}>{node(s.nodeId)}: {resultName(s.result, x)}</li>)}</ol>
    {acts && <RiskReason value={reason} onChange={setReason} t={t}/>}
    <h3>{w.tasks}</h3>{!d.tasks.length ? <p role="status">{x.r.empty}</p> : <ul className="risk-list">{d.tasks.map(v => <li key={v.id} data-task={v.state}><strong>{node(v.nodeId)}</strong> · {personName(v.assigneeId, d.people, x)} · {taskState(v, x)}<br/><small>{w.dueAt}: {inZone(v.dueAt, d.timeZone, x)}
        {v.escalationId && v.escalateAt && <> · {w.escalationTo}: {personName(v.escalationId, d.people, x)}, {inZone(v.escalateAt, d.timeZone, x)}</>}{v.decidedAt && <> · {personName(v.decidedBy ?? v.assigneeId, d.people, x)}{v.decidedAsDeputy && <> ({w.decidedAsDeputy}: {personName(v.assigneeId, d.people, x)})</>} · {utc(v.decidedAt)}</>}{v.reason && <> · {v.reason}</>}</small>
      {v.state === 'OPEN' && v.step !== null && <p className="risk-note">{w.decideInModule}</p>}
      {v.asDeputy && v.votes.length > 0 && <p className="risk-note" data-testid="workflow-as-deputy">{w.asDeputy}: {personName(v.assigneeId, d.people, x)}</p>}
      {v.votes.length > 0 && <EnterpriseActions>{v.votes.map(o => <Button key={o} variant={o === 'APPROVE' ? undefined : 'outline'} disabled={!ready} onClick={() => post(`/tasks/${v.id}/vote`, { vote: o, reason: reason.trim(), ...(v.asDeputy ? { asDeputy: true } : {}) })}>{wayName(o, x)}</Button>)}</EnterpriseActions>}
      {v.canReassign && <div className="risk-rating" role="group" aria-label={`${w.handOver}: ${node(v.nodeId)}`}><Choice label={w.newPerson} value={person[v.id] ?? null} x={x} options={people(v.nodeId)} onChange={p => setPerson(c => ({ ...c, [v.id]: p }))}/>
        <EnterpriseActions><Button variant="outline" disabled={!ready || !person[v.id]} onClick={() => post(`/tasks/${v.id}/reassign`, { personId: person[v.id], reason: reason.trim() })}>{w.handOver}</Button></EnterpriseActions></div>}</li>)}</ul>}
    {d.canAssign && d.assignable.filter(a => a.additional.length > 0).map(a => <div key={a.nodeId} className="risk-rating" role="group" aria-label={`${w.assign}: ${node(a.nodeId)}`}><Choice label={`${w.assign}: ${node(a.nodeId)}`} value={person[a.nodeId] ?? null} x={x} options={named(a.additional)} onChange={p => setPerson(c => ({ ...c, [a.nodeId]: p }))}/>
      <EnterpriseActions><Button variant="outline" disabled={!ready || !person[a.nodeId]} onClick={() => post('/assign', { nodeId: a.nodeId, personId: person[a.nodeId], reason: reason.trim() })}>{w.assign}</Button></EnterpriseActions></div>)}
    {d.canCancel && <><p className="risk-note">{w.cancelNote}</p><EnterpriseActions><Button variant="outline" disabled={!ready} onClick={() => post('/cancel', { reason: reason.trim() })}>{w.cancelRun}</Button></EnterpriseActions></>}
    <details><summary>{t.revisions}</summary><ul>{d.events.map(e => <li key={`${e.revision} ${e.ordinal}`} data-event={e.kind}>{utc(e.at)} · {word(w, 'ev_', e.kind)}{e.nodeId && <> · {d.content.nodes.some(n => n.id === e.nodeId) ? nodeName(d.content.nodes.find(n => n.id === e.nodeId)!, x) : e.nodeId}</>}{e.code && <> · {e.kind === 'BLOCKED' ? blockText(e.code, x) : e.kind === 'UNBLOCKED' ? w.running : resultName(e.code, x)}</>}
      {e.personId && <> · {personName(e.personId, d.people, x)}</>} · {e.actorId ? personName(e.actorId, d.people, x) : w.server}{e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </section>
}
const taskState = (v: Task, x: WorkflowCopy) => v.state === 'OPEN' ? word(x.w, 'ph_', v.phase ?? 'ON_TIME') : v.state === 'DONE' ? wayName(v.outcome ?? '', x) : word(x.w, 'tk_', v.state)

export function Tasks({ view, x, go }: Pick<Props, 'x' | 'go'> & { view: MyTasks }) {
  const { w } = x
  return <section className="risk-panel" aria-label={w.tasksTab}><h2>{w.tasksTab}</h2><AboutNote><p>{w.tasksNote}</p></AboutNote><p><small>{utc(view.asOf)}</small></p>{!view.items.length ? <p role="status">{w.noTasks}</p> : <ul className="risk-list">{view.items.map(v => <li key={v.id} data-phase={v.phase}>
      <strong>{name(subjectName(v.subjectType, x), v.reference)}</strong> · {v.label ?? (v.step !== null ? stepName(v.step, x) : w.k_APPROVAL)} · {word(w, 'ph_', v.phase)}{v.role === 'ESCALATION' && <> · {w.escalatedToYou}</>}{v.role === 'DEPUTY' && <> · {w.deputyForYou}</>}<br/><small>{w.dueAt}: {utc(v.dueAt)}</small>
      {v.readable ? <EnterpriseActions><Button variant="outline" size="sm" onClick={() => go(runHref(v.instanceId))}>{w.openRun}</Button>{v.href && <Button variant="outline" size="sm" onClick={() => go(v.href!)}>{w.openRecord}</Button>}</EnterpriseActions> : <p className="risk-note">{w.hiddenRecord}</p>}</li>)}</ul>}
    {view.total > view.items.length && <p className="risk-note">{w.firstRows}</p>}</section>
}

// DESIGN-D6-20261206 (IsAkisi.dc.html): the plain step title (without its technical id) for the diagram and the progress.
const plainNode = (n: Node, x: WorkflowCopy) => n.label ?? (n.step !== null ? stepName(n.step, x) : word(x.w, 'k_', n.kind))
const nodeTone = (n: Node) => n.kind === 'START' ? 'start' as const : n.kind === 'END' ? 'end' as const : n.kind === 'APPROVAL' ? 'approval' as const : 'step' as const

/** Read-only diagram of a definition: boxes in declared order, the ways out written as words. */
export function WorkflowFlowDiagram({ content, x }: { content: Content; x: WorkflowCopy }) {
  const c = useManageCopy()
  return <FlowDiagram label={c.flowDiagram} data-testid="workflow-diagram" nodes={content.nodes.map(n => ({ id: n.id, title: plainNode(n, x), tone: nodeTone(n),
    kind: n.kind === 'APPROVAL' && n.step !== null ? word(x.w, 'k_', n.kind) : undefined }))}
    edges={content.edges.map(e => ({ from: e.from, to: e.to, label: wayName(e.outcome, x) }))}/>
}

/** Where one run is: passed steps from the server trace, open tasks as the current step (blocked when the run is held). */
function RunProgress({ run: d, x }: { run: WorkflowRun; x: WorkflowCopy }) {
  const c = useManageCopy(), title = (id: string) => { const n = d.content.nodes.find(v => v.id === id); return n ? plainNode(n, x) : c.flowUnknownStep }
  const open = d.state === 'RUNNING' || d.state === 'BLOCKED' ? d.tasks.filter(v => v.state === 'OPEN') : []
  const steps: ProgressStep[] = [...d.trace.map((s, at): ProgressStep => ({ key: `t${at}`, label: title(s.nodeId), hint: resultName(s.result, x), state: 'done' })),
    ...open.map((v): ProgressStep => ({ key: `o${v.id}`, label: title(v.nodeId), state: d.state === 'BLOCKED' ? 'blocked' : 'current' }))]
  if (!steps.length) return null
  return <StepProgress label={c.runProgress} steps={steps} orientation="vertical" showBar={false}/>
}
