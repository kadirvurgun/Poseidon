import { useCallback, useEffect, useMemo, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { DateTimeText } from '../components/DateTimeText'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { ListGrid } from './ListGrid'
import type { GridColumn } from '../components/patterns'
import { emissionApi, factorKinds, factorStates, type FactorContent, type FactorSet, type FactorSetRow, type FactorSets, type Proposal } from './emission-api'
import { useOffline, usePageRoute } from './follow-up-view'
import { Facts, hrCopy, HrNotice, HrState, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import { isGuid } from './identifiers'
import { RecordHead } from './OperationRecordView'
import { PersonRef } from './person-directory'
import { StepForm, TextInput } from './record-form'
import { useSession } from './record-session'
import { CheckedForm } from './checked-form'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-05 Definitions: the emission factor sets of the company. A set is drafted (also from the proposal with its source citations) and approved by a
// second person; the approved set of a kind is the only one any figure uses, and a new approved version replaces it. Nothing here is approved by
// the product: the proposal is a draft that a person compares with the text in force.
const copy = localizedCopy('EmissionFactors_tsx_copy')
const base = '/app/emission-factors', inside = /^\/app\/emission-factors\/?(?:\?|$)/
type Route = { set: string | null; create: typeof factorKinds[number] | null; edit: boolean; invalid: boolean }
function readRoute(location: { pathname: string; search: string }): Route {
  const p = new URLSearchParams(location.search), set = p.get('set'), create = p.get('new'), mode = p.get('mode'), keys = [...p.keys()]
  const invalid = location.pathname.replace(/\/$/, '') !== base || keys.some(k => !['set', 'new', 'mode'].includes(k) || p.getAll(k).length > 1) || set !== null && !isGuid(set) ||
    create !== null && !(factorKinds as readonly string[]).includes(create) || set !== null && create !== null || mode !== null && (mode !== 'edit' || set === null)
  return invalid ? { set: null, create: null, edit: false, invalid } : { set: set?.toLowerCase() ?? null, create: create as Route['create'], edit: mode === 'edit', invalid }
}
type Words = (key: string) => string
// An unknown code stays visible as the code itself.
const wordsOf = (language: Locale): Words => key => (copy[language] as Record<string, string>)[key] ?? key.replace(/^[a-z]+_/, '')
const refusals = (language: Locale): HrCopy => ({ ...hrCopy[language], ...Object.fromEntries(Object.entries(copy[language]).filter(([k]) => k.startsWith('code_') || k.startsWith('mi_')).map(([k, v]) => [k.replace(/^mi_/, 'f_'), v])) })
const tones: Readonly<Record<string, BadgeTone>> = { DRAFT: 'warning', APPROVED: 'success', SUPERSEDED: 'neutral', WITHDRAWN: 'neutral' }
const Mark = ({ w, state }: { w: Words; state: string }) => <Badge tone={tones[state] ?? 'neutral'} data-status={state}>{w('st_' + state)}</Badge>

export function EmissionFactorsWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = copy[language], w = wordsOf(language), t = hrCopy[language], offline = useOffline(), user = useSession()
  const [route, go] = usePageRoute(inside, readRoute)
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="emission-factors-main"/>
    <main id="emission-factors-main" tabIndex={-1} className="record-page" data-testid="emission-factors">
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={c.intro}/>
      <AboutNote language={language}><p>{c.boundary}</p></AboutNote>{offline && <p role="status" data-state="OFFLINE">{t.offline}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={t.notFound}/>
        : route.set || route.create ? <SetPage key={route.set ?? route.create} language={language} w={w} offline={offline} route={route} go={go} csrf={user}/>
        : <SetList language={language} w={w} go={go}/>}
    </main>
  </div>
}

function SetList({ language, w, go }: { language: Locale; w: Words; go: (href: string) => void }) {
  const t = hrCopy[language], [reload, setReload] = useState(0), data = useHrData<FactorSets>(`sets:${reload}`, signal => emissionApi.sets(signal)), list = data.data
  if (data.loading || data.error || !list) return <HrState t={t} loading={data.loading} error={data.error} retry={() => setReload(n => n + 1)}/>
  // UX-LIST-GRID: each kind is a standard grid (filter, New, View, Edit); a kind takes one draft at a time, so New is off while one is open.
  const columns: GridColumn<FactorSetRow>[] = [{ key: 'number', header: w('number'), value: r => r.number, sortable: true, align: 'end' },
    { key: 'title', header: w('titleCol'), value: r => r.title ?? '', cell: r => r.title ?? t.notRecorded, sortable: true },
    { key: 'state', header: w('status'), value: r => r.state, cell: r => <Mark w={w} state={r.state}/>, filter: { kind: 'select', options: factorStates.map(value => ({ value, label: w('st_' + value) })) } },
    { key: 'missing', header: w('missing'), value: r => r.missingCount, align: 'end', sortable: true },
    { key: 'approvedAt', header: w('approvedAt'), value: r => r.approvedAt ?? '', cell: r => r.approvedAt ? <DateTimeText value={r.approvedAt}/> : t.notRecorded, sortable: true },
    { key: 'savedAt', header: w('savedAt'), value: r => r.savedAt, cell: r => <DateTimeText value={r.savedAt}/>, sortable: true }]
  return <>{factorKinds.map(kind => {
    const rows = list.items.filter(r => r.kind === kind), approved = rows.find(r => r.state === 'APPROVED'), draft = rows.some(r => r.state === 'DRAFT')
    return <section key={kind} aria-label={w('kind_' + kind)} data-kind={kind}><h2>{w('kind_' + kind)}</h2><p>{w('about_' + kind)}</p>
      {!approved && <p role="note" data-state="NO_APPROVED_SET">{w('noApproved')}</p>}
      <ListGrid id={`emission-factors-${kind.toLowerCase()}`} label={w('kind_' + kind)} language={language} rows={rows} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.number} ${r.title ?? ''}`.trim()}
        emptyText={t.empty} onOpen={r => go(`${base}?set=${r.id}`)} create={list.canDraft && !draft ? { label: w('newDraft'), run: () => go(`${base}?new=${kind}`) } : null}
        commands={[{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : w('st_' + (picked[0]?.state ?? 'DRAFT')), run: picked => go(`${base}?set=${picked[0].id}&mode=edit`) }]}/>
    </section> })}</>
}

function SetPage({ language, w, offline, route, go, csrf }: { language: Locale; w: Words; offline: boolean; route: Route; go: (href: string) => void; csrf: ReturnType<typeof useSession> }) {
  const t = useMemo(() => refusals(language), [language]), [reload, setReload] = useState(0), again = () => setReload(n => n + 1)
  const data = useHrData<FactorSet | null>(`${route.set ?? route.create}:${reload}`, signal => route.set ? emissionApi.set(route.set, signal) : Promise.resolve(null)), x = data.data
  const proposals = useHrData<Proposal[]>('proposals', signal => route.create ? emissionApi.proposals(signal) : Promise.resolve([])).data
  const done = useCallback((id: string, to?: (id: string) => string) => { setReload(n => n + 1); if (to) go(to(id)) }, [go, setReload])
  const cmd = useHrCommand(csrf, offline, done, emissionApi.sendSet), disabled = offline || cmd.busy, href = (id: string) => `${base}?set=${id}`
  if (route.set && (data.loading || data.error)) return <><RecordHead language={language} nav={{ back: base, go }} title={w('title')}/><HrState t={t} loading={data.loading} error={data.error} retry={again}/></>
  const kind = x?.kind ?? route.create!, start = x?.content ?? proposals?.find(p => p.kind === kind)?.content ?? null
  const editing = route.create !== null || route.edit && x?.canSave === true
  return <article aria-label={w('kind_' + kind)}>
    <RecordHead language={language} nav={{ back: base, go }} title={<>{w('kind_' + kind)}{x && <> · {x.number}</>}</>} badges={x && <Mark w={w} state={x.state}/>} edit={!editing && x?.canSave ? () => go(`${href(x.id)}&mode=edit`) : null}/>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={again}/>
    {editing ? start === null ? <HrState t={t} loading error={null} retry={again}/>
      : <SetForm key={x?.version ?? 'new'} w={w} kind={kind} start={start} disabled={disabled} onCancel={() => go(x ? href(x.id) : base)} save={t.save}
        onSave={content => void cmd.run(x ? emissionApi.saveSet(x, content) : emissionApi.createSet(kind, content), href)}/>
      : x && <SetView language={language} w={w} t={t} set={x} disabled={disabled} run={c => void cmd.run(c)}/>}
  </article>
}

const fuelCols = ['cfCo2', 'cfCh4', 'cfN2o', 'lcv', 'wtt', 'slip'] as const
const bandCols = ['from', 'to', 'floor', 'cap', 'a', 'c', 'd1', 'd2', 'd3', 'd4'] as const
const show = (v: number | null, t: HrCopy) => v === null ? <span data-state="MISSING">{t.notRecorded}</span> : String(v)
function SetView({ language, w, t, set, disabled, run }: { language: Locale; w: Words; t: HrCopy; set: FactorSet; disabled: boolean; run: (c: ReturnType<typeof emissionApi.stepSet>) => void }) {
  const c = set.content
  return <>
    <Facts items={[[w('titleCol'), c.title ?? t.notRecorded], [w('createdBy'), <span key="c"><PersonRef id={set.createdBy} locale={language}/> · <DateTimeText value={set.createdAt}/></span>],
      [w('approvedAt'), set.approvedBy && set.approvedAt ? <span key="a"><PersonRef id={set.approvedBy} locale={language}/> · <DateTimeText value={set.approvedAt}/></span> : t.notRecorded]]}/>
    {set.state === 'DRAFT' && <p role="note" data-state="PROPOSED">{w('draftHint')}</p>}
    {set.missing.length > 0 && <section aria-label={w('missing')} data-testid="emission-factor-missing"><h3>{w('missing')}</h3><ul>{set.missing.map(m => <li key={m} data-missing={m}>{w('mi_' + m)}</li>)}</ul></section>}
    {set.steps.map(s => <StepForm key={s + set.version} name={s} label={w('a_' + s)} note={s === 'APPROVE' ? w('approveHint') : undefined} reason={s === 'WITHDRAW' ? t.f_reason : null} reasonHint={t.reasonHint}
      disabled={disabled} blocked={s === 'APPROVE' && set.missing.length > 0} onRun={reason => run(emissionApi.stepSet(set, s, reason))}/>)}
    {c.note && <p className="record-text">{c.note}</p>}
    <Content w={w} t={t} content={c}/>
    <details><summary>{w('history')}</summary><ul className="record-list">{set.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · <PersonRef id={h.actorId} locale={language}/> · <DateTimeText value={h.savedAt}/>{h.reason && <p className="record-text">{h.reason}</p>}</li>)}</ul></details>
  </>
}
function Content({ w, t, content: c }: { w: Words; t: HrCopy; content: FactorContent }) {
  return <>
    <section aria-label={w('sources')}><h3>{w('sources')}</h3><ul className="record-list">{c.sources.map(s => <li key={s.key} data-source={s.key}><strong>{s.key}</strong> · {s.document ?? t.notRecorded} · {s.locator ?? t.notRecorded}
      {s.url && <> · <a href={s.url} rel="noreferrer noopener" target="_blank">{w('openSource')}</a></>}</li>)}</ul></section>
    {c.fuels.length > 0 && <Table w={w} label={w('fuels')} head={['fuel', ...fuelCols, 'source']} rows={c.fuels.map(f => [w('fu_' + f.fuel), ...fuelCols.map(k => show(f[k], t)), f.source ?? t.notRecorded])}/>}
    {c.bands.length > 0 && <Table w={w} label={w('bands')} head={['shipType', 'metric', ...bandCols, 'source']} rows={c.bands.map(b => [w('ty_' + b.shipType), b.metric ?? t.notRecorded, ...bandCols.map(k => show(b[k], t)), b.source ?? t.notRecorded])}/>}
    {c.years.length > 0 && <Table w={w} label={w('years')} head={['year', 'value', 'source']} rows={c.years.map(y => [String(y.year), show(y.value, t), y.source ?? t.notRecorded])}/>}
    {c.parameters.length > 0 && <Table w={w} label={w('parameters')} head={['parameter', 'value', 'source']} rows={c.parameters.map(p => [w('p_' + p.key), show(p.value, t), p.source ?? t.notRecorded])}/>}
  </>
}
function Table({ w, label, head, rows }: { w: Words; label: string; head: string[]; rows: React.ReactNode[][] }) {
  return <section aria-label={label}><h3>{label}</h3><div className="record-scroll" role="region" aria-label={label} tabIndex={0}><table className="ir-table"><thead><tr>{head.map(h => <th key={h} scope="col">{w('c_' + h)}</th>)}</tr></thead>
    <tbody>{rows.map((r, i) => <tr key={i}>{r.map((cell, k) => <td key={k}>{cell}</td>)}</tr>)}</tbody></table></div></section>
}

const parse = (value: string) => { if (value.trim() === '') return null; const n = Number(value); return Number.isFinite(n) ? n : null }
/** One number of a row; empty stays missing and is never sent as zero. */
const Cell = ({ label, value, onChange, disabled }: { label: string; value: number | null; onChange: (v: number | null) => void; disabled: boolean }) =>
  <input type="number" step="any" aria-label={label} value={value ?? ''} disabled={disabled} onChange={e => onChange(parse(e.target.value))}/>

function SetForm({ w, kind, start, disabled, onCancel, onSave, save }: { w: Words; kind: string; start: FactorContent; disabled: boolean; onCancel: () => void; onSave: (c: FactorContent) => void; save: string }) {
  const [v, setV] = useState<FactorContent>(start), set = (next: Partial<FactorContent>) => setV(old => ({ ...old, ...next }))
  const patch = <K extends 'fuels' | 'bands' | 'years' | 'parameters'>(list: K, i: number, next: Partial<FactorContent[K][number]>) => set({ [list]: (v[list] as object[]).map((x, k) => k === i ? { ...x, ...next } : x) } as Partial<FactorContent>)
  // UXF-10: a draft set may stay incomplete; Save names only what is not valid (a number the browser cannot read) and sends nothing then.
  return <CheckedForm className="entry-form" aria-label={w('kind_' + kind)} onSubmit={e => { e.preventDefault(); onSave(v) }}>
    <p role="note">{w('formHint')}</p>
    <TextInput label={w('titleCol')} value={v.title} onChange={title => set({ title })} max={200} disabled={disabled}/>
    <TextInput label={w('note')} value={v.note} onChange={note => set({ note })} area disabled={disabled}/>
    <fieldset disabled={disabled}><legend>{w('sources')}</legend>{v.sources.map((s, i) => <div key={i} className="entry-form__columns" data-source={s.key}>
      <TextInput label={w('c_key')} value={s.key} onChange={key => set({ sources: v.sources.map((x, k) => k === i ? { ...x, key: key ?? '' } : x) })} max={40}/>
      <TextInput label={w('c_document')} value={s.document} onChange={document => set({ sources: v.sources.map((x, k) => k === i ? { ...x, document } : x) })} max={300}/>
      <TextInput label={w('c_locator')} value={s.locator} onChange={locator => set({ sources: v.sources.map((x, k) => k === i ? { ...x, locator } : x) })} max={300}/>
      <TextInput label={w('c_url')} value={s.url} onChange={url => set({ sources: v.sources.map((x, k) => k === i ? { ...x, url } : x) })} max={500}/></div>)}
      <EnterpriseActions aria-label={w('sources')}><Button type="button" size="sm" variant="outline" disabled={v.sources.length >= 50} onClick={() => set({ sources: [...v.sources, { key: `S${v.sources.length + 1}`, document: null, locator: null, url: null, retrievedOn: null }] })}>{w('addSource')}</Button></EnterpriseActions></fieldset>
    {v.fuels.length > 0 && <fieldset disabled={disabled}><legend>{w('fuels')}</legend><div className="record-scroll" role="region" aria-label={w('fuels')} tabIndex={0}><table className="ir-table"><thead><tr>{['fuel', ...fuelCols, 'source'].map(h => <th key={h} scope="col">{w('c_' + h)}</th>)}</tr></thead>
      <tbody>{v.fuels.map((f, i) => <tr key={f.fuel}><td>{w('fu_' + f.fuel)}</td>{fuelCols.map(k => <td key={k}><Cell label={`${w('fu_' + f.fuel)} ${w('c_' + k)}`} value={f[k]} disabled={disabled} onChange={n => patch('fuels', i, { [k]: n })}/></td>)}
        <td><input aria-label={`${w('fu_' + f.fuel)} ${w('c_source')}`} value={f.source ?? ''} maxLength={40} onChange={e => patch('fuels', i, { source: e.target.value || null })}/></td></tr>)}</tbody></table></div></fieldset>}
    {v.bands.length > 0 && <fieldset disabled={disabled}><legend>{w('bands')}</legend><div className="record-scroll" role="region" aria-label={w('bands')} tabIndex={0}><table className="ir-table"><thead><tr>{['shipType', 'metric', ...bandCols].map(h => <th key={h} scope="col">{w('c_' + h)}</th>)}</tr></thead>
      <tbody>{v.bands.map((b, i) => <tr key={i}><td>{w('ty_' + b.shipType)}</td><td>{b.metric}</td>{bandCols.map(k => <td key={k}><Cell label={`${w('ty_' + b.shipType)} ${w('c_' + k)}`} value={b[k]} disabled={disabled} onChange={n => patch('bands', i, { [k]: n })}/></td>)}</tr>)}</tbody></table></div></fieldset>}
    {v.years.length > 0 && <fieldset disabled={disabled}><legend>{w('years')}</legend>{v.years.map((y, i) => <label key={y.year} className="entry-form__check">{y.year} <Cell label={`${w('c_value')} ${y.year}`} value={y.value} disabled={disabled} onChange={n => patch('years', i, { value: n })}/></label>)}</fieldset>}
    {v.parameters.length > 0 && <fieldset disabled={disabled}><legend>{w('parameters')}</legend>{v.parameters.map((p, i) => <label key={p.key} className="entry-form__check">{w('p_' + p.key)} <Cell label={w('p_' + p.key)} value={p.value} disabled={disabled} onChange={n => patch('parameters', i, { value: n })}/></label>)}</fieldset>}
    <EnterpriseActions layout="form" aria-label={w('kind_' + kind)}><Button type="button" variant="outline" onClick={onCancel}>{w('cancel')}</Button><Button type="submit" disabled={disabled}>{save}</Button></EnterpriseActions>
  </CheckedForm>
}
