import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, session as readSession, type Session } from './api'
import { emergencyScenarios } from './company-rule-api'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { isoToZoned, zonedToIso } from './hr-api'
import { hrCopy, useHrData } from './hr-shared'
import { RecordReferenceSelect, ReferenceNames, ReferenceText } from './RecordReferences'
import { isReferenceToken } from './record-reference-api'
import { reasonValid, RiskState, riskCopy } from './RiskWorkspaceParts'
import { riskApi } from './risk-api'
import { attendances, criticalities, drillOutcomes, drillResults, equipmentResults, needsReason, operationTypes, partOf, performances, safetyRecordsApi, type RecordCommand, type RecordKind, type RecordPart, type SafetyDecision, type SafetyRecord, type SafetyRecordPage } from './safety-records-api'
import { personText } from './SafetyEventEvidence'
import { formatDay, formatInstant } from '../lib/datetime'
import { DateTimeText } from '../components/DateTimeText'
import { RecordFacts, RecordForm, RecordFormActions, RecordFormSection, FieldError, patternText, useFormAttempt, type FieldSize } from '../components/patterns'
import { useNoticeFocus, useSavedSteps } from './FormField'
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { businessProblemMessage, isVersionConflict } from './request-problem'
import { AboutNote } from '../components/patterns/AboutNote'

// FIELDS-SAFETY: muster lists, drills, shore support, DPA acknowledgement and the safety context of a departure. People declare, another person
// reviews. Nothing here says that a ship is ready, issues a permit or releases a departure.
export const recordCopy = localizedCopy('SafetyRecords_tsx_copy')
const pick = localizedCopy('RecordReferences_tsx_copy'), departureCopy = localizedCopy('DepartureReadiness_tsx_copy')
const ruleCopy = localizedCopy('CompanyRules_tsx_copy')
type Words = Readonly<Record<string, string>>
const say = (words: Words, key: string) => Object.hasOwn(words, key) ? words[key] : key

// One description of the fields is used for the form and for reading, so that both always show the same record.
type Spec = { key: string; label: string; type: 'text' | 'long' | 'date' | 'time' | 'count' | 'choice' | 'yes' | 'link' | 'links' | 'point' | 'rows'; max?: number; choices?: readonly string[]; words?: string; link?: string
  columns?: readonly Spec[]; blank?: (rows: readonly RecordPart[]) => RecordPart; must?: boolean; unique?: boolean }
const choice = (key: string, label: string, choices: readonly string[], words: string, more: Partial<Spec> = {}): Spec => ({ key, label, type: 'choice', choices, words, ...more })
const line = (key: string, label: string, max = 200, more: Partial<Spec> = {}): Spec => ({ key, label, type: 'text', max, ...more }), area = (key: string, label: string): Spec => ({ key, label, type: 'long', max: 4000 })
const linked = (key: string, label: string, link: string, more: Partial<Spec> = {}): Spec => ({ key, label, type: 'link', link, ...more })
const scenario = choice('scenario', 'scenario', emergencyScenarios, 'ar_'), requirement = line('requirementReference', 'requirement', 500), evidence: Spec = { key: 'evidence', label: 'evidence', type: 'links', link: 'evidence_ref', max: 20 }, notes = area('notes', 'notes')
const code = (letter: string) => (rows: readonly RecordPart[]) => { let n = rows.length + 1; while (rows.some(r => r.code === letter + n)) n++; return letter + n }
export const specs: Record<Exclude<RecordKind, 'DPA_ACK'>, readonly Spec[]> = {
  MUSTER: [scenario, { key: 'effectiveFrom', label: 'effectiveFrom', type: 'date' }, requirement,
    { key: 'points', label: 'points', type: 'rows', blank: rows => ({ code: code('A')(rows), label: null, capacity: null }), columns: [line('label', 'pointLabel'), { key: 'capacity', label: 'capacity', type: 'count', max: 10000 }] },
    { key: 'duties', label: 'duties', type: 'rows', blank: rows => ({ code: code('D')(rows), duty: null, person: null, substitutes: [], point: null, critical: null, vacancyReason: null }), columns: [line('duty', 'duty', 500), linked('person', 'person', 'crew_member'),
      { key: 'substitutes', label: 'substitutes', type: 'links', link: 'crew_member', max: 20 }, { key: 'point', label: 'point', type: 'point' }, { key: 'critical', label: 'critical', type: 'yes' }, line('vacancyReason', 'vacancyReason', 500)] },
    { key: 'contacts', label: 'contacts', type: 'rows', blank: () => ({ function: '', channel: null }), columns: [line('function', 'contactFunction', 40, { must: true, unique: true }), line('channel', 'channel')] },
    { key: 'equipment', label: 'emergencyEquipment', type: 'rows', blank: () => ({ equipment: '', location: null }), columns: [linked('equipment', 'equipment', 'equipment', { must: true, unique: true }), line('location', 'place')] },
    area('communication', 'communication'), evidence, notes],
  DRILL: [scenario, { key: 'plannedFrom', label: 'plannedFrom', type: 'time' }, { key: 'plannedTo', label: 'plannedTo', type: 'time' }, requirement, linked('musterList', 'musterList', 'muster_list'), line('noMusterReason', 'noMusterReason', 500), linked('leader', 'leader', 'crew_member'), area('objectives', 'objectives'),
    { key: 'people', label: 'people', type: 'rows', blank: () => ({ person: '', duty: null, attendance: 'UNKNOWN', performance: 'NOT_OBSERVED', note: null }), columns: [linked('person', 'person', 'crew_member', { must: true, unique: true }), line('duty', 'duty'),
      choice('attendance', 'attendance', attendances, 'at_', { must: true }), choice('performance', 'performance', performances, 'pf_', { must: true }), line('note', 'note', 1000)] },
    { key: 'equipment', label: 'equipmentTested', type: 'rows', blank: () => ({ equipment: '', result: null, note: null }), columns: [linked('equipment', 'equipment', 'equipment', { must: true, unique: true }), choice('result', 'testResult', equipmentResults, 'er_'), line('note', 'note', 1000)] },
    { key: 'startedAt', label: 'startedAt', type: 'time' }, { key: 'endedAt', label: 'endedAt', type: 'time' }, choice('outcome', 'outcome', drillOutcomes, 'oc_'), choice('result', 'result', drillResults, 'rs_'),
    { key: 'findings', label: 'findings', type: 'rows', blank: () => ({ text: '', criticality: 'UNDETERMINED', disposition: null, safetyEvent: null }), columns: [{ ...area('text', 'finding'), must: true }, choice('criticality', 'criticality', criticalities, 'cr_', { must: true }),
      line('disposition', 'disposition', 1000), linked('safetyEvent', 'safetyEvent', 'safety_event')] },
    { key: 'findingsComplete', label: 'findingsComplete', type: 'yes' }, area('learning', 'learning'), evidence, notes],
  SUPPORT: [line('subject', 'subject'), area('requestedOutcome', 'requestedOutcome'), { key: 'neededBy', label: 'neededBy', type: 'time' }, area('operationalImpact', 'operationalImpact'), line('position', 'position', 500), linked('safetyEvent', 'safetyEvent', 'safety_event'), evidence, notes],
  DEPARTURE_CONTEXT: [{ key: 'windowFrom', label: 'windowFrom', type: 'date' }, { key: 'windowTo', label: 'windowTo', type: 'date' }, choice('operationType', 'operationType', operationTypes, 'ot_'), line('location', 'operationLocation', 500), linked('voyage', 'voyage', 'voyage_id'),
    linked('personInCharge', 'personInCharge', 'crew_member'), requirement, linked('riskAssessment', 'riskAssessment', 'risk_assessment'), line('permitReference', 'permit'), { key: 'toolboxAt', label: 'toolboxAt', type: 'time' }, linked('toolboxLeader', 'toolboxLeader', 'crew_member'),
    { key: 'toolboxPeople', label: 'toolboxPeople', type: 'links', link: 'crew_member', max: 200 }, area('toolboxTopics', 'toolboxTopics'), linked('weatherLog', 'weatherLog', 'weather_log'), area('weatherNote', 'weatherNote'), evidence, notes],
}
const emptyPart = (kind: Exclude<RecordKind, 'DPA_ACK'>, first: RecordPart = {}): RecordPart => ({ ...Object.fromEntries(specs[kind].map(s => [s.key, s.type === 'rows' || s.type === 'links' ? [] : null])), ...first })
// The links of a record by field, in the form the name reader takes.
function linksOf(fields: readonly Spec[], part: RecordPart): Record<string, { state: string; value: string }>[] {
  return fields.flatMap(s => s.type === 'rows' ? (part[s.key] as RecordPart[]).flatMap(r => linksOf(s.columns!, r)) : s.type === 'links' ? (part[s.key] as string[]).map(value => ({ [s.link!]: { state: 'Known', value } }))
    : s.type === 'link' && isReferenceToken(part[s.key]) ? [{ [s.link!]: { state: 'Known', value: part[s.key] as string } }] : [])
}
// Field codes of a refusal or of the list of missing facts, by the label a person sees in the form.
const fieldLabels: Words = { scenario: 'scenario', effective_from: 'effectiveFrom', requirement_ref: 'requirement', communication: 'communication', muster_list: 'musterList', leader: 'leader', objectives: 'objectives', started_at: 'startedAt', ended_at: 'endedAt', outcome: 'outcome', result: 'result',
  subject: 'subject', requested_outcome: 'requestedOutcome', needed_by: 'neededBy', operation_type: 'operationType', operation_location: 'operationLocation', person_in_charge: 'personInCharge', risk_assessment: 'riskAssessment', crew_member: 'person', equipment: 'equipment', safety_event: 'safetyEvent',
  voyage_id: 'voyage', weather_log: 'weatherLog', evidence_ref: 'evidence', assignee: 'assignee', points: 'points', duties: 'duties', contacts: 'contacts', vacancy_reason: 'vacancyReason', attendance: 'attendance', equipment_result: 'testResult',
  findings_complete: 'findingsComplete', finding_disposition: 'disposition', window: 'windowFrom' }
const missingText = (field: string, t: Words) => Object.hasOwn(t, 'mi_' + field) ? t['mi_' + field] : say(t, fieldLabels[field] ?? field)
// U-04: the reader's local time with the zone written out, never a raw ISO/Z string.
// A day stays a day and a moment a moment, both in the reader's own form.
const moment = (value: string) => value.length > 10 ? formatInstant(value) : formatDay(value)
const instant = (value: string | null) => value === null ? null : formatInstant(value)

type Ctx = { t: Words; r: Words; language: Locale; vessel: string; id: string; points: readonly RecordPart[]; errorOf?: (id: string) => string | null }
function shown(s: Spec, value: unknown, x: Ctx): ReactNode {
  if (value === null || value === '' || Array.isArray(value) && value.length === 0) return x.t.notEntered
  if (s.type === 'rows') return <ol>{(value as RecordPart[]).map((row, n) => <li key={n}>{s.columns!.filter(c => row[c.key] !== null && !(Array.isArray(row[c.key]) && !(row[c.key] as unknown[]).length)).map((c, i) => <span key={c.key}>{i > 0 && ' · '}{x.t[c.label]}: {shown(c, row[c.key], x)}</span>)}</li>)}</ol>
  if (s.type === 'links') return <ul>{(value as string[]).map(v => <li key={v}><ReferenceText field={s.link!} value={v}/></li>)}</ul>
  if (s.type === 'link') return <ReferenceText field={s.link!} value={String(value)}/>
  if (s.type === 'choice') return wordOf(s, String(value), x)
  if (s.type === 'yes') return value ? x.r.yes : x.r.no
  if (s.type === 'time') return instant(String(value))
  if (s.type === 'point') return String(x.points.find(p => p.code === value)?.label ?? value)
  return String(value)
}
const wordOf = (s: Spec, value: string, x: Ctx) => say(s.words === 'ar_' ? ruleCopy[x.language] : x.t, s.words + value)

// How wide a field stands in the form and in the view: a date, time or number is short; a note, a list of links or a long line takes the row.
const sizeOf = (s: Spec): FieldSize => ['date', 'time', 'count'].includes(s.type) ? 'short' : ['long', 'links', 'rows'].includes(s.type) || s.type === 'text' && (s.max ?? 0) >= 500 ? 'full' : 'medium'
// The first of a pair (from / to, start / end) begins a row.
const firstOfPair = new Set(['plannedFrom', 'startedAt', 'windowFrom'])
function Input({ s, value, x, set, row }: { s: Spec; value: unknown; x: Ctx; set: (value: unknown) => void; row?: RecordPart }) {
  const id = `${x.id}-${s.key}`, label = x.t[s.label]
  if (s.type === 'rows') { const rows = value as RecordPart[]
    return <>{rows.map((r, n) => <div key={n} className="form-row" role="group" aria-label={`${label} ${n + 1}`} data-row={s.key}>
      <div className="form-row__head"><h4 className="form-row__title">{label} {n + 1}</h4><Button type="button" variant="ghost" size="sm" aria-label={`${x.r.remove}: ${label} ${n + 1}`} onClick={() => set(rows.filter((_, at) => at !== n))}>{x.r.remove}</Button></div>
      <div className="form-grid">{s.columns!.map(c => <Input key={c.key} s={c} value={r[c.key]} x={{ ...x, id: `${id}-${n}` }} row={r} set={v => set(rows.map((o, at) => at !== n ? o
        // Nobody who was not there has a performance.
        : { ...o, [c.key]: v, ...(c.key === 'attendance' && v !== 'PRESENT' ? { performance: 'NOT_OBSERVED' } : {}) }))}/>)}</div></div>)}
      {rows.length < 200 && <Button type="button" variant="outline" onClick={() => set([...rows, s.blank!(rows)])}>{x.t.add}: {label}</Button>}</> }
  if (s.type === 'links') { const chosen = value as string[]
    return <div data-size="full" className="safety-links"><fieldset><legend>{label}</legend>{chosen.length > 0 && <ul>{chosen.map(v => <li key={v}><ReferenceText field={s.link!} value={v}/> <Button type="button" variant="outline" size="sm" onClick={() => set(chosen.filter(o => o !== v))}>{x.r.remove}</Button></li>)}</ul>}
      {chosen.length < s.max! && <div className="form-grid"><EnterpriseField label={`${x.t.add}: ${label}`} htmlFor={id}><RecordReferenceSelect id={id} vessel={x.vessel} kind="SafetyRecord" field={s.link!} label={label} value={null} disabled={false} onChange={v => { if (v && !chosen.includes(v)) set([...chosen, v]) }}/></EnterpriseField></div>}</fieldset></div> }
  const text = (value ?? '') as string, put = (v: string) => set(v === '' && !s.must ? null : v)
  const control = s.type === 'link' ? <RecordReferenceSelect id={id} vessel={x.vessel} kind="SafetyRecord" field={s.link!} label={label} value={text || null} disabled={false} onChange={put}/>
    : s.type === 'long' ? <textarea id={id} rows={2} maxLength={s.max} value={text} onChange={e => put(e.target.value)}/>
    : s.type === 'choice' ? <select id={id} value={text} disabled={s.key === 'performance' && row?.attendance !== 'PRESENT'} onChange={e => put(e.target.value)}>{!s.must && <option value="">{pick[x.language].choose}</option>}{s.choices!.map(v => <option key={v} value={v}>{wordOf(s, v, x)}</option>)}</select>
    : s.type === 'yes' ? <select id={id} value={value === null ? '' : value ? 'yes' : 'no'} onChange={e => set(e.target.value === '' ? null : e.target.value === 'yes')}><option value="">{pick[x.language].choose}</option><option value="yes">{x.r.yes}</option><option value="no">{x.r.no}</option></select>
    : s.type === 'point' ? <select id={id} value={text} onChange={e => put(e.target.value)}><option value="">{pick[x.language].choose}</option>{x.points.map(p => <option key={String(p.code)} value={String(p.code)}>{String(p.label ?? p.code)}</option>)}</select>
    : s.type === 'count' ? <input id={id} type="number" min={1} max={s.max} step={1} value={value === null ? '' : String(value)} onChange={e => set(e.target.value === '' ? null : Number(e.target.value))}/>
    : s.type === 'time' ? <TimeInput id={id} value={value as string | null} set={set}/>
    : <input id={id} type={s.type === 'date' ? 'date' : 'text'} maxLength={s.max} value={text} onChange={e => put(e.target.value)}/>
  return <EnterpriseField size={sizeOf(s)} rowStart={firstOfPair.has(s.key)} required={s.must && s.type !== 'choice'} label={s.type === 'time' ? `${label} (UTC)` : label} htmlFor={id}>{control}<FieldError id={`${id}-error`} message={x.errorOf?.(id)}/></EnterpriseField>
}
// The sections of a form in the order of its fields: single fields stand together, a list of rows has a section of its own.
const sectionsOf = (fields: readonly Spec[]) => fields.reduce<Spec[][]>((all, s) => { const last = all.at(-1)
  if (last && s.type !== 'rows' && last[0].type !== 'rows') last.push(s); else all.push([s]); return all }, [])
// An untouched time keeps its seconds; a half typed one is not sent.
function TimeInput({ id, value, set }: { id: string; value: string | null; set: (value: string | null) => void }) {
  const [text, setText] = useState(() => isoToZoned(value, 'UTC'))
  return <input id={id} type="datetime-local" value={text} onChange={e => { setText(e.target.value); set(zonedToIso(e.target.value, 'UTC')) }}/>
}
// What keeps a draft from being saved: a row without its subject, or the same subject twice. Everything else may wait (POL-DEFAULT-01).
const wrongRows = (fields: readonly Spec[], part: RecordPart) => fields.filter(s => s.type === 'rows' && (part[s.key] as RecordPart[]).some((r, n, rows) => s.columns!.some(c => c.must && !String(r[c.key] ?? '').trim() || c.unique && rows.some((o, at) => at !== n && o[c.key] === r[c.key]) || c.type === 'count' && r[c.key] !== null && !(Number.isInteger(r[c.key]) && Number(r[c.key]) >= 1 && Number(r[c.key]) <= c.max!))))
// The fields of these rows that a save still needs.
const wrongFields = (fields: readonly Spec[], part: RecordPart, id: string, t: Words) => fields.filter(s => s.type === 'rows').flatMap(s => (part[s.key] as RecordPart[]).flatMap((r, n, rows) => s.columns!.filter(c => c.must && !String(r[c.key] ?? '').trim()
  || c.unique && rows.some((o, at) => at !== n && o[c.key] === r[c.key]) || c.type === 'count' && r[c.key] !== null && !(Number.isInteger(r[c.key]) && Number(r[c.key]) >= 1 && Number(r[c.key]) <= c.max!))
  .map(c => ({ fieldId: `${id}-${s.key}-${n}-${c.key}`, label: `${t[s.label]} ${n + 1} · ${t[c.label]}`, message: t.wrongRows }))))
const trimmed = (value: unknown): unknown => typeof value === 'string' ? value.trim() || null : Array.isArray(value) ? value.map(v => typeof v === 'string' ? v : tidy(v as RecordPart)) : value
const tidy = (part: RecordPart): RecordPart => Object.fromEntries(Object.entries(part).map(([k, v]) => [k, trimmed(v)]))

function Form({ kind, first, vessel, disabled, save, cancel, onUnsaved }: { kind: Exclude<RecordKind, 'DPA_ACK'>; first: RecordPart; vessel: string; disabled: boolean; save: (part: RecordPart) => void; cancel: () => void; onUnsaved: (unsaved: boolean) => void }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], r: Words = riskCopy[language], [part, setPart] = useState(first), wrong = wrongRows(specs[kind], part)
  const points = kind === 'MUSTER' ? part.points as RecordPart[] : []
  // A removed assembly point must not stay in a duty.
  const set = (key: string, value: unknown) => setPart(old => { const next = { ...old, [key]: value }
    return kind === 'MUSTER' && key === 'points' ? { ...next, duties: (next.duties as RecordPart[]).map(d => (value as RecordPart[]).some(p => p.code === d.point) ? d : { ...d, point: null }) } : next })
  const dirty = JSON.stringify(part) !== JSON.stringify(first), guard = useLeaveGuard(dirty), x = { t, r, language, vessel, id: 'sr-' + kind, points, errorOf: (id: string) => check.of(id) }
  const check = useFormAttempt(wrongFields(specs[kind], part, x.id, t))
  useEffect(() => { onUnsaved(dirty); return () => onUnsaved(false) }, [dirty, onUnsaved])
  return <ReferenceNames vessel={vessel} kind="SafetyRecord" records={linksOf(specs[kind], part)}><RecordForm columns className="safety-record-form" label={t['kind_' + kind]} title={t['kind_' + kind]} errors={check.shown} errorAttempt={check.attempt}>
    <form className="form-sheet" aria-label={t['kind_' + kind]} noValidate onSubmit={e => { e.preventDefault(); if (!disabled && check.pass() && !wrong.length) save(tidy(part)) }}>{guard}
    <p><small>{t.draftHint}</small></p>
    {sectionsOf(specs[kind]).map((group, n) => <RecordFormSection key={group[0].key} fieldset disabled={disabled} columns={group[0].type === 'rows' ? 'rows' : true} title={group[0].type === 'rows' ? t[group[0].label] : n === 0 ? patternText('details', undefined, language) : undefined}>
      {group.map(s => <Input key={s.key} s={s} value={part[s.key]} set={v => set(s.key, v)} x={x}/>)}</RecordFormSection>)}
    <RecordFormActions sticky label={t['kind_' + kind]} problems={check.shown} note={dirty && patternText('unsaved', undefined, language)} language={language}
      start={<Button type="button" variant="outline" disabled={disabled} onClick={() => leaveThen(cancel)}>{r.cancel}</Button>} submit={<Button type="submit" disabled={disabled}>{hrCopy[language].save}</Button>}/></form></RecordForm></ReferenceNames>
}

type Notice = '' | 'done' | 'conflict' | 'refused' | 'denied' | 'failed' | 'uncertain'
// Sends one command at a time. After an unknown outcome only the same command, with the same key, can be repeated.
function useRecordCommand(user: Session | null, onDone: (record: SafetyRecord) => void) {
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<Notice>(''), [failure, setFailure] = useState<ApiError | null>(null), [retained, setRetained] = useState<RecordCommand | null>(null), lock = useRef(false)
  const run = async (command: RecordCommand) => {
    if (lock.current || !navigator.onLine) return
    lock.current = true; setBusy(true); setNotice(''); setFailure(null)
    const limit = new AbortController(), timer = setTimeout(() => limit.abort(), 15000); let sent = false
    try {
      const s = await readSession(limit.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true; const record = await safetyRecordsApi.send(command, s.csrfToken, limit.signal); setRetained(null); setNotice('done'); onDone(record)
    } catch (e) {
      const known = e instanceof ApiError && [400, 401, 403, 404, 409, 422].includes(e.status), unsure = sent && !known || !sent && retained === command
      setRetained(unsure ? command : null); setFailure(e instanceof ApiError ? e : null)
      setNotice(unsure ? 'uncertain' : !(e instanceof ApiError) ? 'failed' : e.code === 'version_conflict' || e.status === 409 && isVersionConflict(e.status, e.code) ? 'conflict' : [400, 409, 422].includes(e.status) || e.code === 'separation_of_duties' ? 'refused' : [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timer); lock.current = false; setBusy(false) }
  }
  return { run, busy, notice, failure, retained, clear: () => { setNotice(''); setFailure(null); setRetained(null) } }
}

// The hazards and controls of the linked assessment, read with the rights of this person. They stay in their own record and change nothing here.
function RiskOfDeparture({ vessel, pin }: { vessel: string; pin: string }) {
  const [language] = useAppLanguage(), r = riskCopy[language], t: Words = recordCopy[language], id = pin.slice(pin.indexOf(':') + 1, pin.indexOf('@')), { data, loading } = useHrData(`departure-risk:${vessel}:${id}`, signal => riskApi.read(vessel, id, signal))
  return <section aria-label={t.hazardsOfRisk}><h4>{t.hazardsOfRisk}</h4>{loading ? <p role="status">{r.loading}</p> : !data ? <p role="status" data-state="ACCESS_REQUIRED">{t.riskNotReadable}</p> : <>
    <p>{data.assessmentNo} · <RiskState value={data.state} t={r}/> · {r.revision} {data.revision}</p>{data.state !== 'APPROVED' && <p className="technical-banner" role="status">{t.riskNotApproved}</p>}
    {data.content.hazards.length === 0 ? <p>{r.empty}</p> : <ul>{data.content.hazards.map(h => <li key={h.id}>{h.description}{h.controls.length > 0 && <> · {r.controls}: {h.controls.map(c => c.description).join('; ')}</>}</li>)}</ul>}</>}</section>
}

// A confirmed departure context whose assessment is not approved says so in the list as well, read with the rights of this person.
function RiskWarning({ vessel, pin }: { vessel: string; pin: string }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], id = pin.slice(pin.indexOf(':') + 1, pin.indexOf('@')), { data } = useHrData(`departure-risk:${vessel}:${id}`, signal => riskApi.read(vessel, id, signal))
  return data && data.state !== 'APPROVED' ? <> <Badge tone="warning" data-status="RISK_NOT_APPROVED">{t.riskNotApproved}</Badge></> : null
}

function Detail({ record, page, disabled, run, edit, copy }: { record: SafetyRecord; page: SafetyRecordPage; disabled: boolean; run: (c: RecordCommand) => void; edit: () => void; copy: (() => void) | null }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], r: Words = riskCopy[language], [reason, setReason] = useState(''), [assignee, setAssignee] = useState('')
  const kind = record.kind as Exclude<RecordKind, 'DPA_ACK'>, part = partOf(kind, record.content)!, x: Ctx = { t, r, language, vessel: record.vesselId, id: 'sr-view', points: kind === 'MUSTER' ? part.points as RecordPart[] : [] }
  const who = (id: string) => personText(id, page.people, language), owners = page.people.filter(p => p.canOwn), asks = record.steps.some(a => needsReason(kind, a))
  return <section className="technical-panel" aria-label={t['kind_' + kind]} data-testid="safety-record"><h3>{t['kind_' + kind]}{record.versionNo !== null && ` · ${t.versionNo} ${record.versionNo}`} <RecordBadge state={record.state} t={t}/></h3>
    <p>{t.createdBy}: {who(record.createdBy)} · {instant(record.createdAt)}{record.assigneeId && <> · {t.assignee}: {who(record.assigneeId)}</>}</p>
    <ReferenceNames vessel={record.vesselId} kind="SafetyRecord" records={linksOf(specs[kind], part)}><div className="record-plain"><RecordFacts groups={[{ items: specs[kind].map(s => ({ key: s.key, label: t[s.label], value: shown(s, part[s.key], x), size: sizeOf(s), rowStart: firstOfPair.has(s.key) })) }]}/></div></ReferenceNames>
    {kind === 'DEPARTURE_CONTEXT' && <><AboutNote><p>{t.permitNote}</p></AboutNote>{isReferenceToken(part.riskAssessment) && <RiskOfDeparture vessel={record.vesselId} pin={part.riskAssessment}/>}</>}
    {record.missing.length > 0 && <><h4>{t.stillMissing}</h4><ul>{record.missing.map(m => <li key={m} data-missing={m}>{missingText(m, t)}</li>)}</ul></>}
    {(asks || record.steps.includes('ASSIGN')) && <div className="form-sheet"><div className="form-grid">{asks && <EnterpriseField size="full" label={r.reason} htmlFor="sr-reason"><textarea id="sr-reason" rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField>}
      {record.steps.includes('ASSIGN') && <EnterpriseField label={t.assignee} htmlFor="sr-assignee"><select id="sr-assignee" value={assignee} onChange={e => setAssignee(e.target.value)}><option value="">{pick[language].choose}</option>{owners.map(p => <option key={p.id} value={p.id}>{who(p.id)}</option>)}</select></EnterpriseField>}</div></div>}
    <EnterpriseActions>{record.canSave && <Button type="button" variant="outline" disabled={disabled} onClick={edit}>{r.edit}</Button>}{copy && <Button type="button" variant="outline" disabled={disabled} onClick={copy}>{t.newVersion}</Button>}
      {record.steps.map(a => <Button key={a} type="button" variant={['APPROVE', 'SUBMIT', 'ACCEPT'].includes(a) ? 'default' : 'outline'} disabled={disabled || needsReason(kind, a) && !reasonValid(reason) || a === 'ASSIGN' && !assignee}
        onClick={() => run(safetyRecordsApi.step(record, a, needsReason(kind, a) ? reason.trim() : null, a === 'ASSIGN' ? assignee : null))}>{t['a_' + a]}</Button>)}</EnterpriseActions>
    <details><summary>{r.revisions}</summary><ol>{record.history?.map(h => <li key={h.revision}>{t['a_' + h.action]} · {t['st_' + h.state]} · {who(h.actorId)} · {instant(h.savedAt)}{h.reason && <> · {h.reason}</>}</li>)}</ol></details></section>
}
// Neutral by design: an approved list is a checked document, not a ready ship.
const RecordBadge = ({ state, t }: { state: string; t: Words }) => <Badge tone={['OVERDUE', 'ATTENTION'].includes(state) ? 'danger' : ['APPROVED', 'REVIEWED', 'COMPLETED', 'CONFIRMED', 'EFFECTIVE', 'NOT_DUE', 'ACKNOWLEDGED'].includes(state) ? 'info' : ['SUPERSEDED', 'WITHDRAWN', 'CANCELLED'].includes(state) ? 'neutral' : 'warning'} data-status={state}>{t['st_' + state]}</Badge>
const summary = (record: SafetyRecord, language: Locale) => {
  const part = partOf(record.kind, record.content)!, when = record.kind === 'DRILL' ? part.startedAt ?? part.plannedFrom : record.kind === 'SUPPORT' ? part.neededBy : record.kind === 'MUSTER' ? part.effectiveFrom : null
  const title = record.kind === 'SUPPORT' ? part.subject : record.kind === 'DEPARTURE_CONTEXT' ? [part.windowFrom, part.windowTo].filter(v => typeof v === 'string' && v !== '').map(v => moment(v as string)).join(' – ') : record.scenario && say(ruleCopy[language], 'ar_' + record.scenario)
  return [title || recordCopy[language].notEntered, typeof when === 'string' ? moment(when) : null].filter(Boolean).join(' · ')
}

// 61.03 §37: the DPA confirms having seen the latest decision of the Master. It approves nothing.
export function DecisionSeen({ decision, page, disabled, unsaved = false, acknowledge }: { decision: SafetyDecision | null; page: SafetyRecordPage; disabled: boolean; unsaved?: boolean; acknowledge?: (id: string) => void }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], d: Words = departureCopy[language], saved = useSavedSteps(unsaved)
  return <section className="technical-panel" aria-label={t.kind_DPA_ACK} data-testid="dpa-acknowledgement"><h2>{t.kind_DPA_ACK}</h2>{!decision ? <p role="status">{t.noDecision}</p> : <>
    <p>{d['decision_' + decision.decision]} · {decision.windowFrom ? moment(decision.windowFrom) : '—'} – {decision.windowTo ? moment(decision.windowTo) : '—'} · {instant(decision.recordedAt)}</p>
    <p data-state={decision.acknowledgedAt ? 'ACKNOWLEDGED' : 'OPEN'}>{decision.acknowledgedAt ? `${t.st_ACKNOWLEDGED}: ${personText(decision.acknowledgedBy, page.people, language)} · ${instant(decision.acknowledgedAt)}` : t.notAcknowledged}</p>
    <p><small>{t.acknowledgeNote}</small></p>{decision.canAcknowledge && acknowledge && <>{saved.note} <Button type="button" {...saved.step(disabled, () => acknowledge(decision.id))}>{t.acknowledge}</Button></>}</>}</section>
}

export function SafetyRecords({ vessel, area: part, window: days }: { vessel: string; area: SafetyRecordPage['area']; window?: { from: string; to: string } }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], h: Words = hrCopy[language], r: Words = riskCopy[language]
  const [offset, setOffset] = useState(0), [attempt, setAttempt] = useState(0), [open, setOpen] = useState<string | null>(null), [form, setForm] = useState<{ kind: Exclude<RecordKind, 'DPA_ACK'>; first: RecordPart; record: SafetyRecord | null } | null>(null)
  const [offline, setOffline] = useState(() => navigator.onLine === false), [unsaved, setUnsaved] = useState(false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off); return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  const list = useHrData(`safety-records:${vessel}:${part}:${days?.from ?? ''}:${days?.to ?? ''}:${offset}:${attempt}`, async signal => { const [user, page] = await Promise.all([readSession(signal), safetyRecordsApi.list(vessel, part, offset, signal, days)]); return { user, page } })
  const detail = useHrData(`safety-record:${vessel}:${open ?? ''}:${attempt}`, signal => open ? safetyRecordsApi.read(vessel, open, signal) : Promise.resolve(null))
  const cmd = useRecordCommand(list.data?.user ?? null, record => { releaseLeaveGuards(); setForm(null); setOpen(record.kind === 'DPA_ACK' ? null : record.id); setAttempt(n => n + 1) }), reload = () => { cmd.clear(); setAttempt(n => n + 1) }
  const notice = useNoticeFocus(cmd.notice && cmd.notice !== 'done' ? cmd.failure ?? cmd.notice : null)
  const page = list.data?.page, disabled = cmd.busy || offline || cmd.retained !== null, kinds = part === 'departure' ? ['DEPARTURE_CONTEXT'] as const : ['MUSTER', 'DRILL', 'SUPPORT'] as const
  const start = (kind: Exclude<RecordKind, 'DPA_ACK'>, first: RecordPart = {}) => leaveThen(() => { cmd.clear(); setOpen(null); setForm({ kind, first: emptyPart(kind, first), record: null }) })
  if (!page) return list.loading ? <p role="status">{h.loading}</p> : <section className="technical-panel" data-state={list.error?.status === 403 ? 'ACCESS_REQUIRED' : 'error'}><h2>{part === 'departure' ? t.kind_DEPARTURE_CONTEXT : t.overview}</h2><p role="status">{list.error?.status === 403 ? t.noAccess : h.notice_failed}</p>
    {list.error?.status !== 403 && <Button type="button" variant="outline" onClick={reload}>{h.retry}</Button>}</section>
  const refusal = cmd.failure?.code === 'unresolved_reference' ? pick[language].linkRefused : cmd.failure && Object.hasOwn(t, 'code_' + cmd.failure.code) ? t['code_' + cmd.failure.code]
    // UAT4 item 1: a business 409 (invalid_state, …) reads its own sentence, not the reload text.
    : cmd.failure?.status === 409 && cmd.notice === 'refused' ? businessProblemMessage(cmd.failure.code, language) : null
  return <div data-testid={`safety-records-${part}`}>
    {cmd.notice && <div ref={notice} tabIndex={-1} role={cmd.notice === 'done' ? 'status' : 'alert'} className="technical-banner" data-notice={cmd.notice} data-code={cmd.failure?.code}><p>{refusal ?? h['notice_' + cmd.notice]}</p>
      {cmd.failure && Object.keys(cmd.failure.errors).length > 0 && <ul>{Object.keys(cmd.failure.errors).map(f => <li key={f} data-field={f}>{missingText(f, t)}</li>)}</ul>}
      {cmd.retained && <Button type="button" disabled={cmd.busy || offline} onClick={() => void cmd.run(cmd.retained!)}>{h.retry}</Button>}{cmd.notice === 'conflict' && <Button type="button" variant="outline" onClick={reload}>{h.refresh}</Button>}</div>}
    {part === 'emergency' && <><section className="technical-panel" aria-label={t.overview}><h2>{t.overview}</h2><AboutNote><p>{t.overviewNote}</p></AboutNote>
      <p data-state={page.intervalRule === null ? 'RULE_MISSING' : 'RULE'}>{page.intervalRule === null ? <>{t.noIntervalRule} <a href="/app/tenant-configuration/rules">{t.openRules}</a></> : `${say(ruleCopy[language], 'kind_DRILL_INTERVAL_RULE')} · ${t.versionNo} ${page.intervalRule}`}</p>
      <div className="technical-table"><table className="pms-table" aria-label={t.overview}><thead><tr>{[t.scenario, t.status, t.musterList, t.lastDrill, t.lastResult, t.nextDrill].map(c => <th key={c} scope="col">{c}</th>)}</tr></thead>
        <tbody>{page.scenarios.map(s => <tr key={s.scenario} data-scenario={s.scenario}><th scope="row">{say(ruleCopy[language], 'ar_' + s.scenario)}</th><td><RecordBadge state={s.status} t={t}/></td>
          <td>{s.musterId ? <Button type="button" variant="link" onClick={() => leaveThen(() => { setForm(null); setOpen(s.musterId) })}>{t.versionNo} {s.musterVersion}</Button> : t.noList}</td><td>{s.lastDrill ? <DateTimeText value={s.lastDrill}/> : t.noDrill}</td><td>{s.lastResult ? t['rs_' + s.lastResult] : '—'}</td>
          <td>{s.drillDue && <DateTimeText value={s.drillDue}/>} <RecordBadge state={s.dueState} t={t}/></td></tr>)}</tbody></table></div></section>
      <DecisionSeen decision={page.decision} page={page} disabled={disabled} unsaved={unsaved} acknowledge={id => void cmd.run(safetyRecordsApi.create(vessel, 'DPA_ACK', {}, id))}/></>}
    {kinds.map(kind => { const rows = page.items.filter(i => i.kind === kind)
      return <section key={kind} className="technical-panel" aria-label={t['kind_' + kind]}><h2>{t['kind_' + kind]}</h2><AboutNote><p>{t['note_' + kind]}</p></AboutNote>{rows.length === 0 ? <p role="status" data-state="empty">{t.none}</p> :
        <ul className="technical-list">{rows.map(i => <li key={i.id} aria-current={i.id === open ? 'true' : undefined}><Button type="button" variant="link" onClick={() => leaveThen(() => { cmd.clear(); setForm(null); setOpen(i.id) })}>{summary(i, language)}</Button> <RecordBadge state={i.state} t={t}/>{i.kind === 'DEPARTURE_CONTEXT' && i.state === 'CONFIRMED' && typeof partOf(i.kind, i.content)?.riskAssessment === 'string' && <RiskWarning vessel={vessel} pin={partOf(i.kind, i.content)!.riskAssessment as string}/>}</li>)}</ul>}
        {page.canCreate.includes(kind) && <Button type="button" variant="outline" disabled={disabled} onClick={() => start(kind, days ? { windowFrom: days.from, windowTo: days.to } : {})}>{t.add}: {t['kind_' + kind]}</Button>}</section> })}
    {(offset > 0 || page.hasMore) && <EnterpriseActions><Button type="button" variant="outline" disabled={offset === 0} onClick={() => setOffset(Math.max(0, offset - 50))}>{t.newer}</Button><Button type="button" variant="outline" disabled={!page.hasMore} onClick={() => setOffset(offset + 50)}>{t.older}</Button></EnterpriseActions>}
    {form ? <Form key={`${form.kind}:${form.record?.id ?? 'new'}`} kind={form.kind} first={form.first} vessel={vessel} disabled={disabled} cancel={() => setForm(null)} onUnsaved={setUnsaved} save={p => void cmd.run(form.record ? safetyRecordsApi.save(form.record, p) : safetyRecordsApi.create(vessel, form.kind, p))}/>
      : open && (detail.data ? <Detail key={detail.data.id + detail.data.version} record={detail.data} page={page} disabled={disabled} run={c => void cmd.run(c)} edit={() => { cmd.clear(); setForm({ kind: detail.data!.kind as Exclude<RecordKind, 'DPA_ACK'>, first: partOf(detail.data!.kind, detail.data!.content)!, record: detail.data }) }}
          copy={detail.data.kind === 'MUSTER' && ['APPROVED', 'SUPERSEDED'].includes(detail.data.state) && page.canCreate.includes('MUSTER') ? () => start('MUSTER', { ...partOf('MUSTER', detail.data!.content)!, effectiveFrom: null }) : null}/>
        : detail.loading ? <p role="status">{h.loading}</p> : <p role="alert">{r.error} <Button type="button" variant="outline" onClick={reload}>{h.retry}</Button></p>)}
  </div>
}

// 61.03 §9 and §37 on the command screens: what the ship asked the shore office for, its effect on the operation, and whether the DPA saw the last decision.
export function SafetySupport({ vessel, go }: { vessel: string; go: (href: string) => void }) {
  const [language] = useAppLanguage(), t: Words = recordCopy[language], h: Words = hrCopy[language], { data: page, error, loading } = useHrData(`safety-support:${vessel}`, signal => safetyRecordsApi.list(vessel, 'emergency', 0, signal))
  const open = page?.items.filter(i => i.kind === 'SUPPORT' && !['COMPLETED', 'CANCELLED'].includes(i.state)) ?? []
  return <><section className="technical-panel" aria-label={t.kind_SUPPORT} data-testid="shore-support"><h2>{t.kind_SUPPORT}</h2>{loading ? <p role="status">{h.loading}</p> : !page ? <p role="status" data-state={error?.status === 403 ? 'ACCESS_REQUIRED' : 'error'}>{error?.status === 403 ? t.noAccess : h.notice_failed}</p>
    : open.length === 0 ? <p role="status">{t.noOpenSupport}</p> : <ul className="technical-records">{open.map(i => { const s = partOf('SUPPORT', i.content)!
      return <li key={i.id}><strong>{String(s.subject)}</strong> <RecordBadge state={i.state} t={t}/><br/>{t.neededBy}: {instant(s.neededBy as string)} · {t.operationalImpact}: {String(s.operationalImpact ?? t.notEntered)} · {t.position}: {String(s.position ?? t.notEntered)}
        {' · '}{t.assignee}: {i.assigneeId ? personText(i.assigneeId, page.people, language) : t.notEntered}{s.notes !== null && <> · {t.notes}: {String(s.notes)}</>}</li> })}</ul>}
    <Button type="button" variant="outline" onClick={() => go(`/app/emergency-readiness/${vessel}`)}>{t.openEmergency}</Button></section>
    {page && <DecisionSeen decision={page.decision} page={page} disabled/>}</>
}
