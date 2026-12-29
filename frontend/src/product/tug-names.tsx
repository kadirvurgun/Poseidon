import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { hrCopy, useHrData, word } from './hr-shared'
import { tugRecordApi, type ChoiceField, type TugChoice, type TugDirectory } from './tug-record-api'
import { SystemValue } from '../components/CodeLabel'

// Tugs, people and roles are shown by name. Without the list, or without the right to a name, the short record number stays visible.
const own = localizedCopy('TugRecord_tsx_copy'), compliance = localizedCopy('CrewCompliance_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), users = localizedCopy('UserAdmin_tsx_copy'), ops = localizedCopy('FieldOps_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'), readiness = localizedCopy('TugReadiness_tsx_copy'), towage = localizedCopy('Towage_tsx_copy')
export const tugRecordCopy = (language: Locale) => own[language]
const short = (id: string) => id.slice(0, 8)
export type TugNames = { directory: TugDirectory | null; language: Locale; tug: (id: string) => string; person: (id: string) => string; role: (id: string) => string }
const namesOf = (directory: TugDirectory | null, language: Locale): TugNames => {
  const h = hrCopy[language], bundle = (code: string) => (users[language] as Readonly<Record<string, string>>)['bundle_' + code] ?? code
  // UAT-QA-015: a person reads by name, else by role ("Kaptan"), else by the plain name state; never by an id fragment.
  // People who would read the same (two masters without a recorded name) are numbered so a handover can tell them apart.
  const base = (p: TugDirectory['people'][number]) => { const roles = p.roles.map(bundle).join(', ')
    return p.name ? [p.name, roles].filter(Boolean).join(' · ') : roles || word(h, 'v_Name' + (p.nameState === 'NotLinked' ? 'NotRecorded' : p.nameState)) }
  const labels = new Map<string, string>(), seen = new Map<string, number>(), counts = new Map<string, number>()
  for (const p of directory?.people ?? []) counts.set(base(p), (counts.get(base(p)) ?? 0) + 1)
  for (const p of directory?.people ?? []) { const text = base(p), n = (seen.get(text) ?? 0) + 1; seen.set(text, n); labels.set(p.id, (counts.get(text) ?? 0) > 1 ? `${text} (${n})` : text) }
  return { directory, language,
    tug: id => { const t = directory?.tugs.find(x => x.id === id); return t ? `${t.code} · ${t.name}` : short(id) },
    person: id => labels.get(id) ?? (directory ? h.v_NameUnavailable : '…'),
    role: id => { const r = directory?.roles.find(x => x.id === id); return !r ? short(id) : r.bundle ? bundle(r.bundle) : (language === 'tr' ? r.tr : r.en) ?? short(id) } }
}
const Names = createContext<TugNames>(namesOf(null, 'en'))
export const useTugNames = () => useContext(Names)
// One read per page and tug. A failed read never blocks the page: it only leaves the short numbers.
export function TugNamesProvider({ vessel, language, children }: { vessel: string; language: Locale; children: ReactNode }) {
  const [loaded, setLoaded] = useState<TugDirectory | null>(null)
  useEffect(() => {
    if (!vessel) return
    const c = new AbortController()
    tugRecordApi.directory(vessel, c.signal).then(d => { if (!c.signal.aborted) setLoaded(d) }).catch(() => { if (!c.signal.aborted) setLoaded(null) })
    return () => c.abort()
  }, [vessel])
  return <Names value={namesOf(loaded?.vesselId === vessel ? loaded : null, language)}>{children}</Names>
}

// Options of one link field by name, searched on the server. A saved link stays selected, also when the reader cannot see its name any more.
type PickerProps = { id: string; label: string; field: ChoiceField; vessel: string; job?: string; disabled: boolean; drydock?: boolean }
function useChoices({ field, vessel, job, disabled, drydock }: PickerProps, chosen: string[], search: string) {
  const ids = [...chosen].sort().join(',')
  const open = useHrData(`${vessel}:${field}:${job ?? ''}:${search}:${disabled}`, signal => disabled || !vessel ? Promise.resolve(null) : tugRecordApi.choices(vessel, field, { search, job }, signal, drydock))
  const saved = useHrData(`${vessel}:${field}:${job ?? ''}:${ids}`, signal => !ids || !vessel ? Promise.resolve(null) : tugRecordApi.choices(vessel, field, { ids: ids.split(','), job }, signal, drydock))
  const all = [...open.data?.items ?? [], ...saved.data?.items ?? []]
  return { open, saved, find: (id: string): TugChoice | undefined => all.find(x => x.id === id) }
}
function Search({ id, label, onSearch, language }: { id: string; label: string; onSearch: (v: string) => void; language: Locale }) {
  const [text, setText] = useState(''), name = `${compliance[language].search}: ${label}`
  return <span className="tug-choice-search"><input id={id + '-search'} type="search" maxLength={100} aria-label={name} value={text} onChange={e => setText(e.target.value)} onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); onSearch(text.trim()) } }}/>
    <button type="button" aria-label={name + ' ↵'} onClick={() => onSearch(text.trim())}>{compliance[language].search}</button></span>
}
export function TugChoiceName({ id, field, vessel, job, drydock }: { id: string; field: ChoiceField; vessel: string; job?: string; drydock?: boolean }) {
  const { language } = useTugNames(), { saved, find } = useChoices({ id: '', label: '', field, vessel, job, drydock, disabled: true }, [id], '')
  const x = find(id)
  return <bdi data-choice={id}>{x ? choiceText(x, language) : saved.loading ? short(id) : `${ops[language].state_UNAVAILABLE} ${short(id)}`}</bdi>
}
const stateWords = (language: Locale) => ({ ...risk[language], ...readiness[language] }) as Readonly<Record<string, string>>
const choiceText = (x: TugChoice, language: Locale) => x.state === null ? x.label : `${x.label} · ${stateWords(language)['st_' + x.state] ?? stateWords(language)['cond_' + x.state] ?? x.state}`
export function TugChoicePicker(props: PickerProps & { value: string | null; onChange: (id: string | null, revision: number) => void }) {
  const { id, label, value, onChange, disabled } = props, { language } = useTugNames(), [search, setSearch] = useState(''), { open, saved, find } = useChoices(props, value ? [value] : [], search)
  return <><label htmlFor={id}>{label}</label>
    {!disabled && open.data?.state === 'AVAILABLE' && (open.data.hasMore || search) && <Search id={id} label={label} language={language} onSearch={setSearch}/>}
    <select id={id} disabled={disabled} value={value ?? ''} onChange={e => onChange(e.target.value || null, find(e.target.value)?.revision ?? 1)}><option value="">—</option>
      {value && !open.data?.items.some(x => x.id === value) && <option value={value}>{find(value) ? choiceText(find(value)!, language) : saved.loading ? short(value) : `${ops[language].state_UNAVAILABLE} ${short(value)}`}</option>}
      {open.data?.items.map(x => <option key={x.id} value={x.id}>{choiceText(x, language)}</option>)}</select>
    <Hint data={open.data} failed={open.error !== null} language={language}/></>
}
function Hint({ data, failed, language }: { data: { state: string; hasMore: boolean } | null; failed: boolean; language: Locale }) {
  return failed ? <small role="alert">{ops[language].unavailable}</small> : data?.state === 'ACCESS_REQUIRED' ? <small data-state="access-required">{technical[language].sst_ACCESS_REQUIRED}</small> : data?.hasMore ? <small>{own[language].moreChoices}</small> : null
}
// Several records: the chosen ones stay listed by name and can be taken out.
export function TugChoiceList(props: PickerProps & { value: string[]; onChange: (ids: string[]) => void; max: number }) {
  const { id, label, value, onChange, disabled, max } = props, { language } = useTugNames(), [search, setSearch] = useState(''), { open, saved, find } = useChoices(props, value, search), t = ops[language]
  const name = (x: string) => find(x) ? choiceText(find(x)!, language) : saved.loading ? short(x) : `${t.state_UNAVAILABLE} ${short(x)}`
  return <fieldset className="tug-choice-list"><legend>{label}</legend>
    {value.length === 0 ? <p>{hrCopy[language].none}</p> : <ul>{value.map(x => <li key={x} data-choice={x}><bdi>{name(x)}</bdi> {!disabled && <button type="button" aria-label={`${t.remove}: ${name(x)}`} onClick={() => onChange(value.filter(y => y !== x))}>{t.remove}</button>}</li>)}</ul>}
    {!disabled && value.length < max && open.data?.state === 'AVAILABLE' && <>{(open.data.hasMore || search) && <Search id={id} label={label} language={language} onSearch={setSearch}/>}
      <select id={id} aria-label={`${t.add}: ${label}`} value="" onChange={e => { if (e.target.value) onChange([...value, e.target.value]) }}><option value="">{t.add}…</option>
        {open.data.items.filter(x => !value.includes(x.id)).map(x => <option key={x.id} value={x.id}>{choiceText(x, language)}</option>)}</select></>}
    {!disabled && <Hint data={open.data} failed={open.error !== null} language={language}/>}</fieldset>
}
// The fields a refused command named, in the words of the form.
export function RefusedFields({ fields }: { fields: string[] }) {
  const { language } = useTugNames(), r = readiness[language], words: Record<string, string> = { tugId: r.tug, towlineItemId: r.kind_Towline, emergencyReleaseItemId: r.kind_EmergencyRelease, riskAssessmentId: own[language].riskAssessment, participants: towage[language].secParticipants,
    defectIds: ops[language].link_DEFECT, ownerRole: own[language].ownerRole, assetId: r.cat_equipment, certificateId: ops[language].link_CERTIFICATE, equipmentId: r.cat_equipment, executionIds: ops[language].executions,
    ...Object.fromEntries(['WORK_ORDER', 'DEFECT', 'CERTIFICATE', 'SURVEY_CHECKLIST'].map(k => [k, (ops[language] as Readonly<Record<string, string>>)['link_' + k]])) }
  return fields.length === 0 ? null : <><p>{hrCopy[language].checkFields}</p><ul>{fields.map(f => <li key={f} data-field={f}>{words[f] ?? (ops[language] as Readonly<Record<string, string>>)['blocker_' + f] ?? <SystemValue value={f}/>}</li>)}</ul></>
}
export function TugPersonSelect({ id, label, value, onChange, disabled, taken = [] }: { id: string; label: string; value: string; onChange: (id: string) => void; disabled: boolean; taken?: string[] }) {
  const names = useTugNames(), people = names.directory?.people ?? []
  return <><label htmlFor={id}>{label}</label><select id={id} disabled={disabled} value={value} onChange={e => onChange(e.target.value)}><option value="">—</option>
    {value && !people.some(p => p.id === value) && <option value={value}>{names.person(value)}</option>}
    {people.filter(p => p.id === value || !taken.includes(p.id)).map(p => <option key={p.id} value={p.id}>{names.person(p.id)}</option>)}</select></>
}
