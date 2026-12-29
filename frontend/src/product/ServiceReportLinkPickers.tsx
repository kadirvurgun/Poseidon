import { useEffect, useEffectEvent, useMemo, useState } from 'react'
import type { Locale } from '../i18n'
import { workOrderApi } from './work-order-api'
import { defectApi } from './defect-api'
import { filePage, type FileRecord } from './file-api'
import { VesselFiles } from './VesselFiles'

// UAT-QA-019 (29.12.2026): the links of a service report are chosen from the vessel's own records instead of typed identifiers.
// Work orders and defects are listed by their number and words; evidence files are the vessel's checked files and can be uploaded
// right here. The server still decides every link (scope, current revision, a clean file); nothing here is a verification.
const words = {
  tr: { choose: 'Listeden seçin', search: 'Ara', none: 'Kayıt yok', failed: 'Liste okunamadı', keptLink: 'Kayıtlı bağlantı (listede yok)', noNumber: 'Numarasız kayıt', more: 'Yalnız ilk kayıtlar listelenir; aramayı daraltın.', upload: 'Dosya yükle', chosen: 'seçili' },
  en: { choose: 'Choose from the list', search: 'Search', none: 'No records', failed: 'The list could not be read', keptLink: 'Saved link (not in the list)', noNumber: 'Record without a number', more: 'Only the first records are listed; narrow the search.', upload: 'Upload a file', chosen: 'chosen' },
} as const
const copyOf = (language: Locale) => language === 'tr' ? words.tr : words.en
type Choice = { id: string; text: string }
type Loaded = { state: 'loading' } | { state: 'failed' } | { state: 'ok'; items: Choice[]; more: boolean }
const short = (value: string | null | undefined, max = 60) => !value ? '' : value.length > max ? value.slice(0, max - 1) + '…' : value
const factText = (fact: { state: string; value: string | null } | undefined) => fact?.state === 'Known' ? fact.value : null

async function pages<T>(read: (offset: number) => Promise<{ items: T[]; hasMore: boolean }>, most = 4) {
  const items: T[] = []; let page = await read(0), n = 1; items.push(...page.items)
  while (page.hasMore && n < most) { page = await read(items.length); items.push(...page.items); n++ }
  return { items, more: page.hasMore }
}
function useChoices(key: string, load: (signal: AbortSignal) => Promise<{ items: Choice[]; more: boolean }>) {
  // The answer is kept with the key it was read for, so a new vessel shows "loading" without a reset inside the effect.
  const [loaded, setLoaded] = useState<{ key: string; value: Loaded } | null>(null), read = useEffectEvent(load)
  useEffect(() => {
    const c = new AbortController()
    read(c.signal).then(v => { if (!c.signal.aborted) setLoaded({ key, value: { state: 'ok', ...v } }) }, () => { if (!c.signal.aborted) setLoaded({ key, value: { state: 'failed' } }) })
    return () => c.abort()
  }, [key])
  return loaded?.key === key ? loaded.value : { state: 'loading' } as Loaded
}
export const workOrderChoices = (vessel: string, noNumber: string) => (signal: AbortSignal) => pages(offset => workOrderApi.list(vessel, offset, signal))
  .then(p => ({ more: p.more, items: p.items.map(r => ({ id: r.id, text: [factText(r.fields.work_order_no) ?? noNumber, short(factText(r.fields.description))].filter(Boolean).join(' · ') })) }))
export const defectChoices = (vessel: string, noNumber: string) => (signal: AbortSignal) => pages(offset => defectApi.list(vessel, offset, signal))
  .then(p => ({ more: p.more, items: p.items.map(r => ({ id: r.id, text: [factText(r.fields.defect_no) ?? noNumber, factText(r.fields.criticality), short(factText(r.fields.failure_consequence))].filter(Boolean).join(' · ') })) }))

/** One work order of the vessel, chosen by number. A saved link that is no longer listed stays selected under a plain name. */
export function WorkOrderPicker({ id, label, vessel, value, language, invalid, onChange }: { id: string; label: string; vessel: string; value: string; language: Locale; invalid?: boolean; onChange: (id: string) => void }) {
  const w = copyOf(language), list = useChoices('wo:' + vessel, workOrderChoices(vessel, w.noNumber)), [q, setQ] = useState('')
  const items = list.state === 'ok' ? list.items.filter(x => x.id === value || !q || x.text.toLocaleLowerCase(language).includes(q.toLocaleLowerCase(language))) : []
  return <div className="record-reference" data-reference-field="work-order">
    <input type="search" maxLength={100} aria-label={`${w.search}: ${label}`} placeholder={w.search} value={q} onChange={e => setQ(e.target.value)}/>
    <select id={id} aria-label={label} aria-invalid={invalid || undefined} aria-busy={list.state === 'loading'} value={value} onChange={e => onChange(e.target.value)}>
      <option value="">{w.choose}</option>
      {items.map(x => <option key={x.id} value={x.id}>{x.text}</option>)}
      {value && !items.some(x => x.id === value) && <option value={value}>{w.keptLink}</option>}
    </select>
    <Note list={list} empty={items.length === 0} w={w}/>
  </div>
}

/** Several records of the vessel ticked from one searchable list. */
function MultiPicker({ id, label, list, value, language, onChange }: { id: string; label: string; list: Loaded; value: readonly string[]; language: Locale; onChange: (ids: string[]) => void }) {
  const w = copyOf(language), [q, setQ] = useState('')
  const items = list.state === 'ok' ? list.items.filter(x => value.includes(x.id) || !q || x.text.toLocaleLowerCase(language).includes(q.toLocaleLowerCase(language))) : []
  const kept = value.filter(v => !items.some(x => x.id === v))
  const toggle = (x: string, on: boolean) => onChange(on ? [...value, x] : value.filter(v => v !== x))
  return <fieldset id={id} className="record-reference record-reference--multi" aria-label={label}>
    <input type="search" maxLength={100} aria-label={`${w.search}: ${label}`} placeholder={w.search} value={q} onChange={e => setQ(e.target.value)}/>
    <ul className="record-reference__choices">
      {items.map(x => <li key={x.id}><label><input type="checkbox" checked={value.includes(x.id)} onChange={e => toggle(x.id, e.target.checked)}/> {x.text}</label></li>)}
      {kept.map(x => <li key={x}><label><input type="checkbox" checked onChange={() => toggle(x, false)}/> {w.keptLink}</label></li>)}
    </ul>
    {value.length > 0 && <small>{value.length} {w.chosen}</small>}
    <Note list={list} empty={items.length === 0 && kept.length === 0} w={w}/>
  </fieldset>
}
function Note({ list, empty, w }: { list: Loaded; empty: boolean; w: ReturnType<typeof copyOf> }) {
  return list.state === 'failed' ? <small role="alert">{w.failed}</small> : list.state === 'ok' && empty ? <small role="status">{w.none}</small> : list.state === 'ok' && list.more ? <small>{w.more}</small> : null
}

export function DefectPicker({ id, label, vessel, value, language, onChange }: { id: string; label: string; vessel: string; value: readonly string[]; language: Locale; onChange: (ids: string[]) => void }) {
  const list = useChoices('df:' + vessel, defectChoices(vessel, copyOf(language).noNumber))
  return <MultiPicker id={id} label={label} list={list} value={value} language={language} onChange={onChange}/>
}

/** The vessel's checked (clean) files to tick as evidence, and the upload of a new one right below. */
export function EvidenceFilePicker({ id, label, vessel, value, language, csrf, onChange }: { id: string; label: string; vessel: string; value: readonly string[]; language: Locale; csrf: string | null; onChange: (ids: string[]) => void }) {
  const [reload, setReload] = useState(0), [, setDirty] = useState(false), [, setSaving] = useState(false)
  const load = useMemo(() => (signal: AbortSignal) => pages(offset => filePage(vessel, offset, signal))
    .then(p => ({ more: p.more, items: p.items.filter((f: FileRecord) => f.state === 'CleanTransport').map((f: FileRecord) => ({ id: f.id, text: f.name })) })), [vessel])
  const list = useChoices(`files:${vessel}:${reload}`, load)
  return <>
    <MultiPicker id={id} label={label} list={list} value={value} language={language} onChange={onChange}/>
    {csrf && <details className="record-reference__upload"><summary>{copyOf(language).upload}</summary>
      <VesselFiles vessel={vessel} language={language} csrf={csrf} onDirty={setDirty} onSaving={setSaving} onCommitted={() => setReload(n => n + 1)}/></details>}
  </>
}
