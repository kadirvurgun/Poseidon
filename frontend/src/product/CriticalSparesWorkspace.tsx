import { localizedCopy } from '../i18n/messages'
import { NewRecordVesselField } from './NewRecordVessel'
import { useAppLanguage, type Locale } from '../i18n'
import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ListHeader } from './ListHeader'
import { EnterpriseActions, EnterprisePagination } from './EnterprisePatterns'
import { RecordFormActions } from '../components/patterns'
import * as api from './api'
import { isGuid } from './identifiers'
import { decodeTodayVessels } from './today-api'
import { criticalities, criticalSpareApi, freezeDecision, freezeProposal, freezeSpare, quantity, rejectReasons,
  hazardStates, spareStatuses, stockStates, type SpareCount, type CriticalSpare, type CriticalSparePage, type RejectReason, type Requisition, type RequisitionPage, type SpareDefinition, type SupplyCommand } from './critical-spares-api'
import { owners, snapshot, type Snapshot } from './technical-api'
import { codeName, detailsCopy, ownerRoleName } from './technical-details'
import { ChosenList, CodeSelect, linkFacts, ReferenceField } from './TechnicalDetailFields'
import { factValue, linkRefusal, ReferenceNames } from './RecordReferences'
import { copyOf, Facts, Grid, name, Panel, type Column } from './technical-screens-view'
import { deactivateLabel, spareHref, sparesPage, spareSteps } from './critical-spares-steps'
import { RecordHead } from './OperationRecordView'
import { listStateNow, pathListHref, pathRecordHref, pathRecordKey, readPathRecord, type PathRecord } from './operation-record-route'
import './product.css'
import { DateTimeText } from '../components/DateTimeText'
import { criticalityName } from './technical-words'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { FleetOrders, FleetSpares } from './TechnicalFleetScreens'
import { operationCopy } from './OperationGrid'
import { navigateTo } from './app-navigation';
import { businessProblemMessage, isVersionConflict } from './request-problem';
import { ReadinessChangePanel, WaitingBadge } from './ReadinessChangePanel'
import { AboutNote } from '../components/patterns/AboutNote'

// DEV-110 / T-SUP2-001 critical-spares + technical-requisition screens. The server projects stock,
// decides low stock and computes the proposal; approval is a different human and only creates an
// ERP export reference. No vendor, price, purchase order or receipt exists in this boundary.
export const sparesCopy = localizedCopy('CriticalSpares_tsx_copy')
const recordCopy = localizedCopy('Hr_tsx_copy')
export type SparesCopy = (typeof sparesCopy)['en']
export type SpareAt = Omit<PathRecord, 'vessel'>
export type SparesRoute = { vessel: string | null; tab: 'spares' | 'requisitions'; invalid: boolean } & Partial<SpareAt>
/** The 13.05 list pages over the same spare register that may start a new part here and get it back. */
export const returnPages: readonly string[] = ['inventory-stock', 'spare-parts-catalog']
const returnPage = () => { const from = new URLSearchParams(window.location.search).get('from'); return from && returnPages.includes(from) ? '/app/' + from : null }
// ?id= opens one part, &mode=edit|remove its forms, ?new=1 the empty form; the query of the list stays in the address beside them.
export function readSparesLocation(pathname: string, search: string): SparesRoute {
  const match = /^\/app\/critical-spares(?:\/([0-9a-f-]{36}))?\/?$/.exec(pathname), params = new URLSearchParams(search), tab = params.get('tab'), id = params.get('id')?.toLowerCase() ?? null, create = params.has('new')
  if (!match) return { vessel: null, tab: 'spares', invalid: true }
  const vessel = match[1] ?? null, { bad, ...record } = readPathRecord(params, id)
  // UAT-QA-024: `from` names the list page a new part was started on (Envanter ve stok, Yedek parça kataloğu); the form returns there.
  const from = params.get('from'), fromOk = from === null || create && returnPages.includes(from) && params.getAll('from').length === 1
  const invalid = !fromOk || !!vessel && !isGuid(vessel) || tab !== null && tab !== 'requisitions' || [...params.keys()].some(k => !['tab', 'id', 'new', 'from'].includes(k) && !pathRecordKey(k)) || ['tab', 'id', 'new'].some(k => params.getAll(k).length > 1) || bad ||
    id !== null && (!vessel || !isGuid(id) || create || tab !== null) || create && (params.get('new') !== '1' || !vessel || tab !== null)
  return { vessel, tab: tab === 'requisitions' ? 'requisitions' : 'spares', invalid, ...(id && !invalid ? { id } : {}), ...(create && !invalid ? { create } : {}), ...(invalid ? {} : record) }
}
const href = (vessel: string | null, tab: SparesRoute['tab']) => `/app/critical-spares${vessel ? '/' + vessel : ''}${tab === 'requisitions' ? '?tab=requisitions' : ''}`
const stockTone = (state: string) => state === 'LOW_STOCK' ? 'danger' : 'warning'
const identity = (user?: api.Session | null) => user?.authenticated && isGuid(user.tenantId) && isGuid(user.actorId) ? user.tenantId + '/' + user.actorId : null
function useOnline() {
  const [online, setOnline] = useState(() => navigator.onLine)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    window.addEventListener('online', update); window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  return online
}
// One frozen attempt per command; an uncertain outcome keeps its key/body for a same-key retry.
function useCommand(t: SparesCopy, onDone: () => void) {
  const [pending, setPending] = useState<SupplyCommand | null>(null), [busy, setBusy] = useState(false), [failure, setFailure] = useState<api.ApiError | null>(null)
  const owner = useRef<string | null>(null)
  const run = async (make: () => SupplyCommand) => {
    if (busy) return
    const c = new AbortController(); const timer = setTimeout(() => c.abort(), 20000); setBusy(true); setFailure(null); let attempt = pending, sent = false
    try {
      const user = await api.session(c.signal); const who = identity(user)
      if (!who || owner.current && owner.current !== who) throw new api.ApiError(403, 'identity_changed')
      owner.current = who; attempt ??= make(); setPending(attempt); sent = true
      await criticalSpareApi.send(attempt, user.csrfToken, c.signal)
      setPending(null); onDone()
    } catch (error) {
      const problem = error instanceof api.ApiError ? error : new api.ApiError(0); setFailure(problem)
      if (!sent || problem.status > 0 && problem.status < 500) setPending(null)
    } finally { clearTimeout(timer); setBusy(false) }
  }
  const [language] = useAppLanguage(), x = copyOf(language), d = detailsCopy[language]
  const link = linkRefusal(failure, field => ({ assetId: x.equipment, compatibility: d.compatibility, preferredSupplier: d.supplier, responsibleRoleId: x.s.responsible } as Record<string, string | undefined>)[field], language)
  const message = link ?? (failure ? (failure.status === 409 ? (isVersionConflict(failure.status, failure.code) ? t.conflict : businessProblemMessage(failure.code, language)) : [401, 403].includes(failure.status) ? t.denied : failure.status === 422 ? t.rejected : failure.status >= 500 || failure.status === 0 ? t.uncertain : t.invalid) : null)
  return { run, pending, busy, failure, message, clear: () => { setFailure(null); setPending(null) } }
}

export function CriticalSparesWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = sparesCopy[language], online = useOnline()
  const [route, setRoute] = useState<SparesRoute>(() => readSparesLocation(window.location.pathname, window.location.search))
  const [user, setUser] = useState<api.Session | null | undefined>(undefined), [attempt, retry] = useState(0)
  useEffect(() => { document.title = `POSEIDON · ${t.title}` }, [t.title])
  useEffect(() => {
    if (!online || route.invalid) return
    const c = new AbortController(); let active = true
    api.session(c.signal).then(value => { if (active) setUser(value) }).catch(() => { if (active) setUser(null) })
    return () => { active = false; c.abort() }
  }, [online, route.invalid, attempt])
  useEffect(() => { const pop = () => setRoute(readSparesLocation(window.location.pathname, window.location.search)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const go = (target: string) => { history.pushState(null, '', target); const [p, q = ''] = target.split('?'); setRoute(readSparesLocation(p, q ? '?' + q : '')) }
  return <div className="product-shell enterprise-shell"><EnterpriseChrome session={user ?? null} vessel={route.vessel} language={language} onLanguageChange={setLanguage}
      onNavigate={(target, committed) => { committed?.(); navigateTo(target) }} title={t.title} mainId="critical-spares-main"/>
    <main id="critical-spares-main" tabIndex={-1} data-testid="critical-spares">
      <ListHeader language={language} title={t.title} description={t.description} onRefresh={() => retry(n => n + 1)} refreshDisabled={!online}/>
      {!online && <p role="status" data-state="offline">{t.offline}</p>}
      {route.invalid ? <p role="alert">{t.notFound}</p> : user === undefined ? (online ? <p role="status">{t.loading}</p> : null) : user === null ? <p role="alert">{t.loadError}</p>
        : !user.authenticated || !user.canRead ? <p role="alert">{t.denied}</p> : <>
          {/* One line above the list: the two registers and the chosen vessel; without one the grid itself offers the vessels. */}
          {!route.id && !route.create && <div className="critical-spares-bar">{route.vessel && <VesselPicker vessel={route.vessel} online={online} t={t} onSelect={vessel => go(href(vessel, route.tab))}/>}
            <EnterpriseActions align="start" aria-label={t.tabs}>
              <Button variant={route.tab === 'spares' ? 'default' : 'outline'} aria-pressed={route.tab === 'spares'} onClick={() => go(href(route.vessel, 'spares'))}>{t.sparesTab}</Button>
              <Button variant={route.tab === 'requisitions' ? 'default' : 'outline'} aria-pressed={route.tab === 'requisitions'} onClick={() => go(href(route.vessel, 'requisitions'))}>{t.requisitionsTab}</Button>
            </EnterpriseActions></div>}
          {route.vessel ? <>
            {route.tab === 'spares' ? <SparesView key={`${user.actorId}:${route.vessel}:${attempt}`} vessel={route.vessel} online={online} t={t} go={go} at={{ id: route.id ?? null, create: route.create, mode: route.mode, list: route.list }}/>
              : <RequisitionsView key={`${user.actorId}:${route.vessel}:${attempt}`} vessel={route.vessel} online={online} t={t}/>}
          </> : <>
            {/* OP-02: without a vessel the register opens on every vessel in scope; a row opens that part on its vessel. */}
            {route.tab === 'spares' ? <FleetSpares key={attempt} id="critical-spares" x={copyOf(language)} go={go} target={(v, part) => part ? spareHref(v, part, 'view', true, listStateNow(null)) : href(v, 'spares')}/>
              : <FleetOrders key={attempt} x={copyOf(language)} go={go} target={v => href(v, 'requisitions')}/>}
          </>}
          <p className="work-order-hint">{t.erpBoundary}</p>
        </>}
    </main></div>
}

function VesselPicker({ vessel, online, t, onSelect }: { vessel: string | null; online: boolean; t: SparesCopy; onSelect: (id: string | null) => void }) {
  const [rows, setRows] = useState<api.Vessel[] | null>(null), id = useId(), [language] = useAppLanguage()
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    api.vessels(0, '', c.signal).then(v => decodeTodayVessels(v, 0)).then(v => { if (active) setRows(v.items) }).catch(() => { if (active) setRows([]) })
    return () => { active = false; c.abort() }
  }, [online])
  return <div className="critical-spares-vessel"><label htmlFor={id}>{t.vessel}</label><select id={id} value={vessel ?? ''} disabled={!online} onChange={e => onSelect(e.target.value || null)}>
    <option value="">{operationCopy(language).allVessels}</option>
    {vessel && !rows?.some(r => r.id.toLowerCase() === vessel) && <option value={vessel}>{vessel}</option>}
    {rows?.map(r => <option key={r.id} value={r.id.toLowerCase()}>{r.code} · {presentTitle(r.name)}</option>)}
  </select></div>
}

const emptyDefinition = (): SpareDefinition => ({ partNumber: '', name: '', unit: '', criticality: 'UNKNOWN', assetId: null, minQuantity: null, maxQuantity: null, location: null, partCode: null, manufacturer: null,
  reorderPoint: null, hazardState: null, shelfLifeDays: null, compatibility: null, preferredSupplier: null, riskImpact: null, responsibleRoleId: null, status: null })
// The equipment and the roles of this vessel by name. Without the right to read equipment there is nothing to choose and stored links stay as they are.
export type SpareSources = { equipment: Snapshot; owners: string[] } | null
export const loadSpareSources = async (vessel: string, signal: AbortSignal): Promise<SpareSources> => { try { const [equipment, roles] = await Promise.all([snapshot(vessel, signal), owners(vessel, signal)]); return { equipment, owners: roles } } catch { return null } }
export const equipmentName = (sources: SpareSources, id: string | null, language: Locale) => { const a = id ? sources?.equipment.items.find(e => e.id === id) : undefined; return a ? name(a.code, a.name) : id ? detailsCopy[language].notVisible : null }
// The register of one vessel, read until its end or this many parts; a part asked for by its address is searched to the end.
const most = 200
async function loadSpares(vessel: string, id: string | null, signal: AbortSignal): Promise<CriticalSparePage & { items: CriticalSpare[] }> {
  const first = await criticalSpareApi.list(vessel, 0, signal), items = [...first.items]
  let page = first
  while (page.hasMore && page.items.length > 0 && (items.length < most || id !== null && !items.some(s => s.id === id))) { page = await criticalSpareApi.list(vessel, items.length, signal); items.push(...page.items) }
  return { ...first, items, hasMore: page.hasMore, lowStock: items.filter(s => s.stock.state === 'LOW_STOCK').length, reviewRequired: items.filter(s => s.stock.state !== 'LOW_STOCK' && s.stock.state !== 'ABOVE_MINIMUM').length }
}
// One part is read on its own page; its form, a new part and taking it out of use have their own address. `go` leaves the page; without it (a part
// of another page) the view keeps its place itself.
export function SparesView({ vessel, online, t, at, go }: { vessel: string; online: boolean; t: SparesCopy; at?: SpareAt; go?: (href: string) => void }) {
  const [reload, setReload] = useState(0), [page, setPage] = useState<{ data?: CriticalSparePage; error?: number } | null>(null), [own, setOwn] = useState<SpareAt>({ id: null })
  const [sources, setSources] = useState<SpareSources>(null), [language] = useAppLanguage(), d = detailsCopy[language], x = copyOf(language)
  const here = go ? at ?? { id: null } : own, id = here.id, move = (next: SpareAt) => go ? go(pathRecordHref(sparesPage, { vessel, ...next })) : setOwn(next)
  const show = (part: string, mode?: SpareAt['mode'], list = here.list) => move({ id: part, ...(mode ? { mode } : {}), list }), leave = () => { const back = here.create ? returnPage() : null; if (back) navigateTo(back); else if (go) go(pathListHref(sparesPage, { vessel, ...here })); else setOwn({ id: null }) }
  const command = useCommand(t, () => { if (id) show(id); else if (here.create) leave(); setReload(n => n + 1) })
  useEffect(() => { if (!online) return; const c = new AbortController(); void loadSpareSources(vessel, c.signal).then(v => { if (!c.signal.aborted) setSources(v) }); return () => c.abort() }, [vessel, online])
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    loadSpares(vessel, id, c.signal).then(data => { if (active) setPage({ data }) }).catch(e => { if (active) setPage({ error: e instanceof api.ApiError ? e.status : 0 }) })
    return () => { active = false; c.abort() }
  }, [vessel, id, reload, online])
  if (!page) return <p role="status" aria-live="polite">{t.loading}</p>
  if (!page.data) return <div role="alert"><p>{page.error === 403 ? t.denied : page.error === 404 ? t.notFound : t.loadError}</p><Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>
  const data = page.data, selected = id ? data.items.find(s => s.id === id) : undefined, proposes = (s: CriticalSpare) => data.canPropose === true && s.stock.state === 'LOW_STOCK' && s.definition.status !== 'RETIRED' && !s.openRequisitionId
  const propose = (s: CriticalSpare) => void command.run(() => freezeProposal(vessel, s)), refused = command.message && <p role="alert">{command.message}{command.failure?.code && command.failure.status !== 409 ? <> <SystemValue value={command.failure.code}/></> : null}</p>
  const stock = (s: CriticalSpare) => <><Badge tone={stockTone(s.stock.state)} data-state={s.stock.state}>{t[`stock${s.stock.state}`]}</Badge>{s.waiting && <WaitingBadge language={language}/>}</>
  const columns: Column<CriticalSpare>[] = [[t.part, s => `${s.definition.partNumber} · ${s.definition.name}`, { keep: true, value: s => `${s.definition.partNumber} · ${s.definition.name}` }],
    [x.equipment, s => equipmentName(sources, s.definition.assetId, language), { value: s => equipmentName(sources, s.definition.assetId, language) }],
    [t.criticality, s => t[`crit${s.definition.criticality}`], { keep: true, value: s => s.definition.criticality, options: criticalities.map(value => ({ value, label: t[`crit${value}`] })) }],
    [t.equipmentCriticality, s => s.equipmentCriticality === 'UNKNOWN' ? t.unknown : criticalityName(s.equipmentCriticality, language), { value: s => criticalityName(s.equipmentCriticality, language) }],
    [t.stock, stock, { keep: true, value: s => s.stock.state, options: stockStates.map(value => ({ value, label: t[`stock${value}`] })) }],
    [t.projected, s => s.stock.state === 'CONSUMPTION_UNRESOLVED' && s.stock.consumedSinceCount !== null ? <>{x.s.counted}: {s.count?.quantity ?? '—'} {s.definition.unit}<br/>{x.s.consumed}: {s.stock.consumedSinceCount} {s.definition.unit}</> : <>{s.stock.projected ?? '—'} {s.definition.unit}</>, { keep: true, value: s => s.stock.projected }], [t.minMax, s => <>{s.definition.minQuantity ?? t.unconfigured} / {s.definition.maxQuantity ?? t.unconfigured}</>],
    [d.shortage, s => s.stock.shortage === null ? t.unknown : `${s.stock.shortage} ${s.definition.unit}`, { value: s => s.stock.shortage }], [t.demand, s => String(s.openWorkOrderDemand), { value: s => s.openWorkOrderDemand }], [d.riskImpact, s => s.definition.riskImpact, { value: s => s.definition.riskImpact }],
    [x.s.responsible, s => ownerRoleName(s.definition.responsibleRoleId, sources?.equipment.roles, language), { value: s => ownerRoleName(s.definition.responsibleRoleId, sources?.equipment.roles, language) }],
    [t.openRequisition, s => s.openRequisitionId ? <Badge tone="info">{t.openRequisition}</Badge> : x.p.none, { value: s => s.openRequisitionId ? 1 : 0 }]]
  const head = (title: ReactNode, parts: Partial<Parameters<typeof RecordHead>[0]> = {}) => <RecordHead language={language} nav={{ back: pathListHref(sparesPage, { vessel, ...here }), go: () => { command.clear(); leave() } }} title={title} {...parts}/>
  const form = (record: CriticalSpare | null) => <SpareForm key={record?.id ?? 'new'} vessel={vessel} sources={sources} record={record} t={t} busy={command.busy || !online} retrying={!!command.pending} onCancel={() => { command.clear(); if (record) show(record.id); else leave() }}
    onSave={(definition, count) => void command.run(() => freezeSpare(vessel, record, definition, count))}/>
  if (here.create) return <section aria-label={t.sparesTab} className="critical-spares">{head(t.newSpare)}{refused}{data.canWrite ? form(null) : <p role="alert">{t.denied}</p>}</section>
  if (id && !selected) return <section aria-label={t.sparesTab} className="critical-spares">{head(t.part)}<p role="alert">{recordCopy[language].notFound}</p></section>
  if (selected) {
    const s = selected, f = s.definition, retired = f.status === 'RETIRED', viewing = !here.mode, fact = (text: ReactNode) => text || x.t.notSet
    return <section aria-label={t.sparesTab} className="critical-spares">
      {head(`${f.partNumber} · ${f.name}`, { badges: <>{stock(s)}{f.status && <Badge tone="neutral">{codeName('st_', f.status, language)}</Badge>}{s.openRequisitionId && <Badge tone="info">{t.openRequisition}</Badge>}</>, edit: s.canEdit && viewing ? () => show(s.id, 'edit') : null,
        remove: s.canEdit && !retired && viewing ? { label: deactivateLabel(language), run: () => show(s.id, 'remove') } : null, actions: viewing && proposes(s) ? <Button type="button" size="sm" disabled={!online || command.busy} onClick={() => propose(s)}>{t.propose}</Button> : undefined })}
      {refused}
      {here.mode === 'edit' ? s.canEdit ? form(s) : <p role="alert">{t.denied}</p> : <>
        {here.mode === 'remove' && s.canEdit && !retired && <div className="technical-banner"><p>{deactivateLabel(language)}: {f.partNumber} · {f.name}</p><EnterpriseActions align="start" aria-label={deactivateLabel(language)}>
          <Button type="button" disabled={!online || command.busy} onClick={() => void command.run(() => freezeSpare(vessel, s, { ...f, status: 'RETIRED' }, s.count))}>{command.pending ? t.retrySame : deactivateLabel(language)}</Button>
          <Button type="button" variant="outline" disabled={command.busy} onClick={() => { command.clear(); show(s.id) }}>{t.cancel}</Button></EnterpriseActions></div>}
        <ReadinessChangePanel vessel={s.vesselId} kind="CRITICAL_SPARE" id={s.id} version={s.version} language={language} onChanged={() => setReload(n => n + 1)}/>
        <AboutNote><p>{t.qualification}</p></AboutNote>
        <ReferenceNames vessel={vessel} kind="Spare" records={linkFacts([['preferred_supplier', f.preferredSupplier]])}><Panel title={t.part}><Facts x={x} rows={[[t.partNumber, <SystemValue key="n" value={f.partNumber}/>], [t.name, f.name], ...columns.slice(1, 11).map(([heading, cell]) => [heading, cell(s)] as const),
          [x.s.counted, s.count && <>{s.count.quantity} {f.unit} · <DateTimeText value={s.count.countedAt}/></>], [d.batchNo, s.count?.batchNo], [d.expiresOn, s.count?.expiresOn], [x.s.f_REORDER, f.reorderPoint ?? t.unconfigured], [d.partCode, f.partCode], [x.s.f_MANUFACTURER, f.manufacturer], [x.location, f.location],
          [d.compatibility, f.compatibility?.map(a => equipmentName(sources, a, language)).join(', ')], [x.s.f_HAZMAT, codeName('hz_', f.hazardState, language)], [d.shelfLifeDays, f.shelfLifeDays === null ? null : String(f.shelfLifeDays)], [d.supplier, f.preferredSupplier && factValue('preferred_supplier', f.preferredSupplier)],
          [x.status, codeName('st_', f.status, language)], [d.recordedAt, <DateTimeText key="at" value={s.savedAt}/>]].map(([heading, value]) => [heading as string, fact(value as ReactNode)] as const)}/></Panel></ReferenceNames>
        <p className="work-order-hint">{d.erpFields}</p></>}
    </section>
  }
  return <section aria-label={t.sparesTab} className="critical-spares">
    <p><Badge tone={data.lowStock ? 'danger' : 'neutral'} data-alert="low-stock">{t.lowStock}: {data.lowStock}</Badge> <Badge tone="warning">{t.reviewRequired}: {data.reviewRequired}</Badge></p>
    {refused}
    {data.hasMore && <p role="note" data-state="truncated">{operationCopy(language).truncated.replace('{{count}}', String(data.items.length))}</p>}
    <Grid rows={data.items} id={s => s.id} columns={columns} search={s => [s.definition.partNumber, s.definition.name, s.definition.partCode, s.definition.manufacturer, equipmentName(sources, s.definition.assetId, language)].filter(Boolean).join(' ')} caption={t.sparesTab} x={x} exportName="critical-spares" url={!!go}
      rowLabel={s => `${s.definition.partNumber} · ${s.definition.name}`} onOpen={s => show(s.id, undefined, listStateNow(vessel))} create={data.canWrite ? { run: () => move({ id: null, create: true, list: listStateNow(vessel) }) } : null}
      commands={[...spareSteps(language, (s, mode) => show(s.id, mode, listStateNow(vessel))), { key: 'propose', kind: 'custom', selection: 'one', label: t.propose, hidden: s => !proposes(s), disabledReason: () => command.busy || !online ? t.offline : null, run: ([s]) => propose(s) }]}/>
    <AboutNote><p>{t.qualification}</p></AboutNote><p className="work-order-hint">{d.erpFields}</p>
  </section>
}

export function SpareForm({ vessel, sources, record, t, busy, retrying, onSave, onCancel }: { vessel: string; sources: SpareSources; record: CriticalSpare | null; t: SparesCopy; busy: boolean; retrying: boolean
  onSave: (definition: SpareDefinition, count: SpareCount | null) => void; onCancel: () => void }) {
  const [definition, setDefinition] = useState<SpareDefinition>(() => record ? { ...record.definition } : emptyDefinition())
  const [count, setCount] = useState(record?.count?.quantity ?? ''), [mode, setMode] = useState<'NEW' | 'CORRECT' | null>(record?.count ? null : 'NEW')
  const [batchNo, setBatchNo] = useState(''), [expiresOn, setExpiresOn] = useState(''), [language] = useAppLanguage(), d = detailsCopy[language], x = copyOf(language)
  // A correction starts from what was counted and keeps the time of that count, so the server keeps the quantity it expected then.
  const last = record?.count ?? null
  const choose = (next: 'NEW' | 'CORRECT' | null) => { setMode(next); setCount(last?.quantity ?? ''); setBatchNo(next === 'CORRECT' ? last?.batchNo ?? '' : ''); setExpiresOn(next === 'CORRECT' ? last?.expiresOn ?? '' : '') }
  const set = (patch: Partial<SpareDefinition>) => setDefinition(d => ({ ...d, ...patch }))
  const number = (v: string) => v === '' || quantity(v)
  const point = definition.reorderPoint && quantity(definition.reorderPoint) ? Number(definition.reorderPoint) : null
  const ordered = point === null || !(definition.minQuantity && point < Number(definition.minQuantity)) && !(definition.maxQuantity && point > Number(definition.maxQuantity))
  // Retired equipment gets no new spare; a link saved before keeps its name.
  const equipment = sources?.equipment.items ?? [], usable = equipment.filter(a => a.details?.status !== 'RETIRED'), chosen = equipment.find(a => a.id === definition.assetId), compatible = definition.compatibility ?? []
  const valid = definition.partNumber.trim() && definition.name.trim() && definition.unit.trim() && number(definition.minQuantity ?? '') && number(definition.maxQuantity ?? '') && (!mode || number(count)) && (mode !== 'CORRECT' || count) &&
    !(definition.minQuantity && definition.maxQuantity && Number(definition.maxQuantity) < Number(definition.minQuantity)) && number(definition.reorderPoint ?? '') && ordered && (definition.shelfLifeDays === null || definition.shelfLifeDays <= 36500)
  const submit = () => onSave(definition, mode ? (count ? { quantity: count, countedAt: mode === 'CORRECT' && last ? last.countedAt : new Date().toISOString(), batchNo: batchNo.trim() || null, expiresOn: expiresOn || null, expected: null } : null) : record?.count ?? null)
  return <form className="critical-spares__form" aria-label={record ? t.edit : t.newSpare} onSubmit={e => { e.preventDefault(); if (valid) submit() }}>
    {/* QA-007: the vessel is the first field of a new spare opened by New of a grid. */}
    <NewRecordVesselField newRecord={record ? false : undefined}/>
    <label>{t.partNumber}<input value={definition.partNumber} maxLength={64} required onChange={e => set({ partNumber: e.target.value })}/></label>
    <label>{t.name}<input value={definition.name} maxLength={200} required onChange={e => set({ name: e.target.value })}/></label>
    <label>{t.unit}<input value={definition.unit} maxLength={32} required onChange={e => set({ unit: e.target.value })}/></label>
    <label>{t.criticality}<select value={definition.criticality} onChange={e => set({ criticality: e.target.value as SpareDefinition['criticality'] })}>
      {criticalities.map(c => <option key={c} value={c}>{t[`crit${c}`]}</option>)}</select></label>
    <label>{t.minimum}<input value={definition.minQuantity ?? ''} inputMode="decimal" aria-invalid={!number(definition.minQuantity ?? '')} onChange={e => set({ minQuantity: e.target.value || null })}/></label>
    <label>{t.maximum}<input value={definition.maxQuantity ?? ''} inputMode="decimal" aria-invalid={!number(definition.maxQuantity ?? '')} onChange={e => set({ maxQuantity: e.target.value || null })}/></label>
    <label>{x.s.f_REORDER}<input value={definition.reorderPoint ?? ''} inputMode="decimal" aria-invalid={!number(definition.reorderPoint ?? '') || !ordered} onChange={e => set({ reorderPoint: e.target.value || null })}/></label>
    <p className="work-order-hint">{t.thresholdHint} {d.reorderHint}</p>
    <label>{d.partCode}<input value={definition.partCode ?? ''} maxLength={64} onChange={e => set({ partCode: e.target.value || null })}/></label>
    <label>{x.s.f_MANUFACTURER}<input value={definition.manufacturer ?? ''} maxLength={250} onChange={e => set({ manufacturer: e.target.value || null })}/></label>
    <label>{x.location}<input value={definition.location ?? ''} maxLength={120} onChange={e => set({ location: e.target.value || null })}/></label>
    <label>{x.equipment}<select value={definition.assetId ?? ''} disabled={!sources} onChange={e => set({ assetId: e.target.value || null })}><option value="">{x.t.notSet}</option>
      {definition.assetId && !usable.some(a => a.id === definition.assetId) && <option value={definition.assetId}>{chosen ? `${name(chosen.code, chosen.name)} (${codeName('st_', 'RETIRED', language)})` : d.notVisible}</option>}{usable.map(a => <option key={a.id} value={a.id}>{name(a.code, a.name)}</option>)}</select></label>
    <label>{d.compatibility}<select value="" disabled={!sources || compatible.length >= 100} onChange={e => { if (e.target.value) set({ compatibility: [...compatible, e.target.value] }) }}><option value="">{d.addEquipment}</option>
      {usable.filter(a => !compatible.includes(a.id)).map(a => <option key={a.id} value={a.id}>{name(a.code, a.name)}</option>)}</select></label>
    <ChosenList values={compatible} name={id => equipmentName(sources, id, language)} text={d.compatibility} language={language} disabled={busy} onRemove={id => { const next = compatible.filter(c => c !== id); set({ compatibility: next.length ? next : null }) }}/>
    {!sources && <p className="work-order-hint">{d.equipmentHidden}</p>}
    <CodeSelect label={x.s.f_HAZMAT} prefix="hz_" codes={hazardStates} value={definition.hazardState} language={language} onChange={v => set({ hazardState: v as SpareDefinition['hazardState'] })}/>
    <label>{d.shelfLifeDays}<input type="number" min={0} max={36500} step={1} value={definition.shelfLifeDays ?? ''} onChange={e => set({ shelfLifeDays: e.target.value === '' ? null : Math.trunc(Number(e.target.value)) })}/></label>
    <ReferenceNames vessel={vessel} kind="Spare" records={linkFacts([['preferred_supplier', definition.preferredSupplier]])}>
      <ReferenceField vessel={vessel} kind="Spare" field="preferred_supplier" label={d.supplier} value={definition.preferredSupplier} language={language} disabled={busy} onChange={preferredSupplier => set({ preferredSupplier })}/></ReferenceNames>
    <label>{d.riskImpact}<textarea rows={2} maxLength={2000} value={definition.riskImpact ?? ''} onChange={e => set({ riskImpact: e.target.value || null })}/></label>
    <label>{x.s.responsible}<select value={definition.responsibleRoleId ?? ''} disabled={!sources} onChange={e => set({ responsibleRoleId: e.target.value || null })}><option value="">{x.t.notSet}</option>
      {[...new Set([...(sources?.owners ?? []), ...(definition.responsibleRoleId ? [definition.responsibleRoleId] : [])])].map(id => <option key={id} value={id}>{ownerRoleName(id, sources?.equipment.roles, language)}</option>)}</select></label>
    <CodeSelect label={x.status} prefix="st_" codes={spareStatuses} value={definition.status} language={language} onChange={v => set({ status: v as SpareDefinition['status'] })}/>
    {record && <label><input type="checkbox" checked={mode === 'NEW'} onChange={e => choose(e.target.checked ? 'NEW' : null)}/>{t.recordCount}</label>}
    {last && <label><input type="checkbox" checked={mode === 'CORRECT'} onChange={e => choose(e.target.checked ? 'CORRECT' : null)}/>{t.correctCount}</label>}
    {mode && <label>{t.countedQuantity}<input value={count} inputMode="decimal" aria-invalid={!number(count)} onChange={e => setCount(e.target.value)}/></label>}
    {mode && count && <><label>{d.batchNo}<input value={batchNo} maxLength={120} onChange={e => setBatchNo(e.target.value)}/></label>
      <label>{d.expiresOn}<input type="date" value={expiresOn} onChange={e => setExpiresOn(e.target.value)}/></label></>}
    <p className="work-order-hint">{mode === 'CORRECT' ? t.correctCountHint : t.countHint}</p>
    {/* PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window (a direct child of the form). An uncertain save keeps its
        "retry the same command" wording, so that the person knows the same command is sent again. */}
    <RecordFormActions sticky language={language} label={t.save}
      start={<Button type="button" variant="outline" disabled={busy && !retrying} onClick={onCancel}>{t.cancel}</Button>}
      submit={<Button type="submit" disabled={busy || !valid}>{retrying ? t.retrySame : t.save}</Button>}/>
  </form>
}

export function RequisitionsView({ vessel, online, t }: { vessel: string; online: boolean; t: SparesCopy }) {
  const [offset, setOffset] = useState(0), [reload, setReload] = useState(0), [page, setPage] = useState<{ data?: RequisitionPage; error?: number } | null>(null)
  const [inputs, setInputs] = useState<Record<string, { quantity: string; reason: RejectReason | '' }>>({})
  const command = useCommand(t, () => setReload(n => n + 1))
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    criticalSpareApi.requisitions(vessel, offset, c.signal).then(data => { if (active) setPage({ data }) }).catch(e => { if (active) setPage({ error: e instanceof api.ApiError ? e.status : 0 }) })
    return () => { active = false; c.abort() }
  }, [vessel, offset, reload, online])
  if (!page) return <p role="status" aria-live="polite">{t.loading}</p>
  if (!page.data) return <div role="alert"><p>{page.error === 403 ? t.denied : t.loadError}</p><Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>
  const input = (r: Requisition) => inputs[r.id] ?? { quantity: r.proposedQuantity ?? '', reason: '' }
  return <section aria-label={t.requisitionsTab} className="technical-requisitions">
    {command.message && <p role="alert">{command.message}{command.failure?.code && command.failure.status !== 409 ? <> <SystemValue value={command.failure.code}/></> : null}</p>}
    {page.data.items.length === 0 ? <p role="status">{t.noRequisitions}</p> : <ul className="technical-requisitions__list">{page.data.items.map(r => <li key={r.id} data-state={r.state}>
      <h3>{r.partNumber} · {presentTitle(r.name)}</h3>
      <p><Badge tone={r.state === 'REJECTED' ? 'neutral' : r.state === 'PROPOSED' ? 'warning' : 'info'}>{t[`req${r.state}`]}</Badge> {t.proposedQuantity}: {r.proposedQuantity ?? t.quantityReview} {r.unit}
        {r.approvedQuantity && <> · {t.approvedQuantity}: {r.approvedQuantity} {r.unit}</>}</p>
      <p className="work-order-hint">{t.basis}: {t[`crit${r.spareCriticality}`]} · {t.equipmentCriticality}: {r.equipmentCriticality === 'UNKNOWN' ? t.unknown : r.equipmentCriticality} · {t.demand}: {r.openWorkOrderDemand}</p>
      <p className="work-order-hint">{t[`stock${r.basisState}`]} · {t.projected}: {r.basisProjected ?? t.unknown} {r.unit} · {t.minMax}: {r.basisMinimum ?? t.unconfigured} / {r.basisMaximum ?? t.unconfigured}</p>
      <p className="work-order-hint">{t.reqPROPOSED}: <DateTimeText value={r.proposedAt}/>{r.decidedAt && <> · {t.decide}: <DateTimeText value={r.decidedAt}/></>}</p>
      {r.proposedByCurrentActor && <p className="work-order-hint">{t.youProposed}</p>}
      {r.reasonCode && <p>{t.rejectReason}: {t[`reason${r.reasonCode}`]}</p>}
      {r.erpReference && <details><summary>{t.erpReference}</summary><p><SystemValue value={r.erpReference.kind}/> · <SystemValue value={r.erpReference.referenceId}/> · {r.erpReference.quantity} {r.erpReference.unit}</p><p>{t.erpBoundary}</p></details>}
      {r.canDecide && !r.proposedByCurrentActor && <EnterpriseActions align="start" aria-label={t.decide}>
        <label>{t.approvedQuantity}<input value={input(r).quantity} inputMode="decimal" aria-invalid={!!input(r).quantity && !quantity(input(r).quantity)}
          onChange={e => setInputs(x => ({ ...x, [r.id]: { ...input(r), quantity: e.target.value } }))}/></label>
        <Button disabled={!online || command.busy || !quantity(input(r).quantity)} onClick={() => void command.run(() => freezeDecision(vessel, r, 'APPROVE', input(r).quantity === r.proposedQuantity ? null : input(r).quantity, null))}>{t.approve}</Button>
        <label>{t.rejectReason}<select value={input(r).reason} onChange={e => setInputs(x => ({ ...x, [r.id]: { ...input(r), reason: e.target.value as RejectReason | '' } }))}><option value="">—</option>
          {rejectReasons.map(reason => <option key={reason} value={reason}>{t[`reason${reason}`]}</option>)}</select></label>
        <Button variant="outline" disabled={!online || command.busy || !input(r).reason} onClick={() => void command.run(() => freezeDecision(vessel, r, 'REJECT', null, input(r).reason as RejectReason))}>{t.reject}</Button>
      </EnterpriseActions>}
    </li>)}</ul>}
    <EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={!offset} nextDisabled={!page.data.hasMore} onPrevious={() => setOffset(n => Math.max(0, n - 25))} onNext={() => setOffset(n => n + 25)}/>
  </section>
}
