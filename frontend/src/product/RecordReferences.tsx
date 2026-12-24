import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { DateTimeText } from '../components/DateTimeText'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { isIsoDay, isIsoInstant } from '../lib/datetime'
import { fill } from './AnalyticsShell'
import { RuleLine } from './CompanyRuleParts'
import { useHrData } from './hr-shared'
import { isReferenceToken, recordReferenceApi, referenceNameKey, type ReferenceDepends, type ReferenceKind, type ReferenceName } from './record-reference-api'
import { navigateTo } from './app-navigation';
import { readablePositions } from '../lib/position-label';

// Choosing and showing the links of a record. A person sees names, never a technical id; a link nobody may read stays a link without a name.
const copy = localizedCopy('RecordReferences_tsx_copy')
type Facts = Readonly<Record<string, { state: string; value: string | null }>>
const Names = createContext<ReadonlyMap<string, ReferenceName> | null>(null)

// Loads the names of every link in the given records once, with the read rights of this person.
export function ReferenceNames({ vessel, kind, records, children }: { vessel: string | null; kind: ReferenceKind; records: readonly Facts[]; children: ReactNode }) {
  const pins = [...new Set(records.flatMap(r => Object.entries(r).flatMap(([field, f]) => f.state === 'Known' && isReferenceToken(f.value) ? [referenceNameKey(field, f.value)] : [])))].sort()
  const key = vessel && pins.length ? `${vessel}/${kind}/${pins.join()}` : '', [loaded, setLoaded] = useState<{ key: string; map: ReadonlyMap<string, ReferenceName> } | null>(null)
  useEffect(() => {
    if (!key) return
    const c = new AbortController(), [ship, , list] = key.split('/'), all = list.split(','), parts = Array.from({ length: Math.ceil(all.length / 40) }, (_, n) => all.slice(n * 40, n * 40 + 40))
    Promise.all(parts.map(part => recordReferenceApi.names(ship, kind, part, c.signal).catch(() => []))).then(rows => { if (!c.signal.aborted) setLoaded({ key, map: new Map(rows.flat().map(n => [referenceNameKey(n.field, n.token), n])) }) })
    return () => c.abort()
  }, [key, kind])
  return <Names.Provider value={loaded?.key === key ? loaded.map : null}>{children}</Names.Provider>
}

function nameText(names: ReadonlyMap<string, ReferenceName> | null, field: string, value: string, language: Locale) {
  if (!names) return '…'
  const name = names.get(referenceNameKey(field, value))
  // PO6-D: a position code in the label is shown by its readable name.
  const label = name?.label == null ? null : readablePositions(name.label, language)
  return !name || label === null ? copy[language].notVisible : name.state === 'CURRENT' ? label : `${label} (${name.state === 'CHANGED' ? copy[language].changed : name.state === 'NOT_ASSIGNED_NOW' ? copy[language].notAssigned : copy[language].review})`
}
export function ReferenceText({ field, value }: { field: string; value: string }) {
  const names = useContext(Names), [language] = useAppLanguage()
  return <span data-reference={field}>{nameText(names, field, value, language)}</span>
}
// The value of a fact: a link is shown by its name, a day or an instant in the form of the language, everything else as it was written.
export const factValue = (field: string, value: string | null): ReactNode => isReferenceToken(value) ? <ReferenceText field={field} value={value}/> : isIsoDay(value) || isIsoInstant(value) ? <DateTimeText value={value}/> : value

// The fields of the same record that limit the choice (60.01 paragraph 384: a port call belongs to the voyage and the port of the record).
const known = (fields: Facts, key: string) => fields[key]?.state === 'Known' ? fields[key].value : null
const link = (fields: Facts, key: string) => { const value = known(fields, key); return isReferenceToken(value) ? value : null }
export const referenceDepends = (field: string, fields: Facts): ReferenceDepends => field === 'port_call_id' ? { voyage: link(fields, 'voyage_id'), port: link(fields, 'port') }
  : field === 'officer_of_watch' || field === 'watch_engineer' ? { date: /^\d{4}-\d{2}-\d{2}$/.test(known(fields, 'log_date') ?? '') ? known(fields, 'log_date') : null } : {}

// Another voyage or port: the chosen port call belongs to the old one. It is taken out and stays marked until a person chooses again.
export function followVoyage<T extends Facts>(before: Facts, after: T): T {
  const call = after.port_call_id
  return call?.state !== 'Known' || !call.value || call.value !== before.port_call_id?.value || ['voyage_id', 'port'].every(key => known(before, key) === known(after, key)) ? after : { ...after, port_call_id: { state: 'Known', value: '' } }
}
// A refused link by the name of its field and what to do. Every other refusal keeps the text of the form.
const refusals: Readonly<Record<string, 'linkRefused' | 'equipmentDiffers' | 'jobDiffers'>> = { linked_resource_unavailable: 'linkRefused', equipment_differs_from_plan: 'equipmentDiffers', job_differs_from_plan: 'jobDiffers' }
export function linkRefusal(problem: { code: string; errors: Record<string, string[]> } | null | undefined, label: (field: string) => string | undefined, language: Locale): string | null {
  const text = problem && Object.hasOwn(refusals, problem.code) ? copy[language][refusals[problem.code]] : null, names = text && Object.keys(problem!.errors).flatMap(field => label(field) ?? [])
  return text && names ? (names.length ? `${names.join(', ')}: ` : '') + text : null
}

type SelectProps = { id: string; vessel: string; kind: ReferenceKind; field: string; label: string; value: string | null; depends?: ReferenceDepends
  /** A field that may stay open: the choices are read once it is marked Known, holds a link or a person comes to it. Left out, they are read at once. */
  known?: boolean; disabled: boolean; invalid?: boolean; describedBy?: string; onChange: (value: string) => void }
export function RecordReferenceSelect(props: SelectProps) {
  const { id, field, value, invalid, describedBy } = props, names = useContext(Names), [language] = useAppLanguage()
  if (!props.disabled) return <Choice {...props}/>
  return <select id={id} disabled value={value ?? ''} aria-invalid={invalid} aria-describedby={describedBy}><option value="">—</option>{value && <option value={value}>{nameText(names, field, value, language)}</option>}</select>
}
function Choice({ id, vessel, kind, field, label, value, depends = {}, known: marked = true, invalid, describedBy, onChange }: SelectProps) {
  const [language] = useAppLanguage(), t = copy[language], names = useContext(Names)
  const [text, setText] = useState(''), [search, setSearch] = useState(''), [attempt, setAttempt] = useState(0), [chosen, setChosen] = useState<{ token: string; label: string } | null>(null)
  // Until the choices are wanted the field asks for nothing and warns about nothing.
  const [touched, setTouched] = useState(false), wanted = marked || touched || !!value, want = () => setTouched(true)
  useEffect(() => { const timer = setTimeout(() => setSearch(text.trim()), 300); return () => clearTimeout(timer) }, [text])
  const { data, loading } = useHrData(wanted ? JSON.stringify([vessel, kind, field, search, depends, attempt]) : null, signal => recordReferenceApi.options(vessel, kind, field, search, depends, signal))
  const listed = data?.items.some(i => i.token === value), selected = value && !listed ? chosen?.token === value ? chosen.label : nameText(names, field, value, language) : null
  const note = !wanted ? null : loading ? t.loading : !data ? null : data.state === 'ACCESS_REQUIRED' ? t.accessRequired : data.state === 'LIST_NOT_APPROVED' ? null : !data.items.length ? search ? t.noMatch : t.empty : data.hasMore ? t.more : null
  return <div className="record-reference" data-reference-field={field} onFocus={want} onPointerDown={want}>
    <input type="search" maxLength={100} aria-label={fill(t.search, { field: label })} placeholder={fill(t.search, { field: label })} value={text} onChange={e => setText(e.target.value)}/>
    <select id={id} value={value ?? ''} aria-invalid={invalid} aria-busy={wanted && loading} aria-describedby={[describedBy, note ? id + '-note' : ''].filter(Boolean).join(' ') || undefined}
      onChange={e => { const next = data?.items.find(i => i.token === e.target.value); if (next) setChosen({ token: next.token, label: readablePositions(next.label, language) }); onChange(e.target.value) }}>
      <option value="">{t.choose}</option>{value && !listed && <option value={value}>{selected}</option>}{data?.items.map(i => <option key={i.token} value={i.token}>{readablePositions(i.label, language)}</option>)}</select>
    {note && <p id={id + '-note'} role="status" className="technical-note">{note}</p>}
    {wanted && !loading && !data && <p role="alert">{t.failed} <Button type="button" variant="outline" size="sm" onClick={() => setAttempt(n => n + 1)}>{t.retry}</Button></p>}
    {data?.state === 'LIST_NOT_APPROVED' && <RuleLine rule={null} kind={data.companyList!} language={language} go={href => navigateTo(href)}/>}
  </div>
}
