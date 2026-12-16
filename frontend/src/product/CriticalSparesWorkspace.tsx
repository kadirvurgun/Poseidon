import { localizedCopy } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import { useEffect, useId, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns'
import * as api from './api'
import { isGuid } from './identifiers'
import { decodeTodayVessels } from './today-api'
import { criticalities, criticalSpareApi, freezeDecision, freezeProposal, freezeSpare, quantity, rejectReasons,
  hazardStates, spareStatuses, type SpareCount, type CriticalSpare, type CriticalSparePage, type RejectReason, type Requisition, type RequisitionPage, type SpareDefinition, type SupplyCommand } from './critical-spares-api'
import { owners, snapshot, type Snapshot } from './technical-api'
import { codeName, detailsCopy, ownerRoleName } from './technical-details'
import { ChosenList, CodeSelect, linkFacts, ReferenceField } from './TechnicalDetailFields'
import { linkRefusal, ReferenceNames } from './RecordReferences'
import { copyOf, name } from './technical-screens-view'
import './product.css'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { FleetOrders, FleetSpares } from './TechnicalFleetScreens'
import { operationCopy } from './OperationGrid'
import { navigateTo } from './app-navigation';
import { businessProblemMessage, isVersionConflict } from './request-problem';

// DEV-110 / T-SUP2-001 critical-spares + technical-requisition screens. The server projects stock,
// decides low stock and computes the proposal; approval is a different human and only creates an
// ERP export reference. No vendor, price, purchase order or receipt exists in this boundary.
export const sparesCopy = localizedCopy('CriticalSpares_tsx_copy')
export type SparesCopy = (typeof sparesCopy)['en']
export type SparesRoute = { vessel: string | null; tab: 'spares' | 'requisitions'; invalid: boolean }
export function readSparesLocation(pathname: string, search: string): SparesRoute {
  const match = /^\/app\/critical-spares(?:\/([0-9a-f-]{36}))?\/?$/.exec(pathname), params = new URLSearchParams(search), tab = params.get('tab')
  if (!match) return { vessel: null, tab: 'spares', invalid: true }
  const vessel = match[1] ?? null
  return { vessel, tab: tab === 'requisitions' ? 'requisitions' : 'spares', invalid: !!vessel && !isGuid(vessel) || tab !== null && tab !== 'requisitions' || [...params.keys()].some(k => k !== 'tab') }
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
      <EnterprisePageHeader title={t.title} description={t.description} actions={<Button variant="outline" disabled={!online} onClick={() => retry(n => n + 1)}>{t.retry}</Button>}/>
      {!online && <p role="status" data-state="offline">{t.offline}</p>}
      {route.invalid ? <p role="alert">{t.notFound}</p> : user === undefined ? (online ? <p role="status">{t.loading}</p> : null) : user === null ? <p role="alert">{t.loadError}</p>
        : !user.authenticated || !user.canRead ? <p role="alert">{t.denied}</p> : <>
          <VesselPicker vessel={route.vessel} online={online} t={t} onSelect={vessel => go(href(vessel, route.tab))}/>
          {route.vessel ? <>
            <EnterpriseActions align="start" aria-label={t.tabs}>
              <Button variant={route.tab === 'spares' ? 'default' : 'outline'} aria-pressed={route.tab === 'spares'} onClick={() => go(href(route.vessel, 'spares'))}>{t.sparesTab}</Button>
              <Button variant={route.tab === 'requisitions' ? 'default' : 'outline'} aria-pressed={route.tab === 'requisitions'} onClick={() => go(href(route.vessel, 'requisitions'))}>{t.requisitionsTab}</Button>
            </EnterpriseActions>
            <p className="work-order-hint">{t.erpBoundary}</p>
            {route.tab === 'spares' ? <SparesView key={`${user.actorId}:${route.vessel}:${attempt}`} vessel={route.vessel} online={online} t={t}/>
              : <RequisitionsView key={`${user.actorId}:${route.vessel}:${attempt}`} vessel={route.vessel} online={online} t={t}/>}
          </> : <>
            {/* OP-02: without a vessel the register opens on every vessel in scope; a row opens its vessel's register. */}
            <EnterpriseActions align="start" aria-label={t.tabs}>
              <Button variant={route.tab === 'spares' ? 'default' : 'outline'} aria-pressed={route.tab === 'spares'} onClick={() => go(href(null, 'spares'))}>{t.sparesTab}</Button>
              <Button variant={route.tab === 'requisitions' ? 'default' : 'outline'} aria-pressed={route.tab === 'requisitions'} onClick={() => go(href(null, 'requisitions'))}>{t.requisitionsTab}</Button>
            </EnterpriseActions>
            <p className="work-order-hint">{t.erpBoundary}</p>
            {route.tab === 'spares' ? <FleetSpares key={attempt} id="critical-spares" x={copyOf(language)} go={go} target={v => href(v, 'spares')}/>
              : <FleetOrders key={attempt} x={copyOf(language)} go={go} target={v => href(v, 'requisitions')}/>}
          </>}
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
  return <EnterpriseToolbar><label htmlFor={id}>{t.vessel}</label><select id={id} value={vessel ?? ''} disabled={!online} onChange={e => onSelect(e.target.value || null)}>
    <option value="">{operationCopy(language).allVessels}</option>
    {vessel && !rows?.some(r => r.id.toLowerCase() === vessel) && <option value={vessel}>{vessel}</option>}
    {rows?.map(r => <option key={r.id} value={r.id.toLowerCase()}>{r.code} · {presentTitle(r.name)}</option>)}
  </select></EnterpriseToolbar>
}

const emptyDefinition = (): SpareDefinition => ({ partNumber: '', name: '', unit: '', criticality: 'UNKNOWN', assetId: null, minQuantity: null, maxQuantity: null, location: null, partCode: null, manufacturer: null,
  reorderPoint: null, hazardState: null, shelfLifeDays: null, compatibility: null, preferredSupplier: null, riskImpact: null, responsibleRoleId: null, status: null })
// The equipment and the roles of this vessel by name. Without the right to read equipment there is nothing to choose and stored links stay as they are.
export type SpareSources = { equipment: Snapshot; owners: string[] } | null
export const loadSpareSources = async (vessel: string, signal: AbortSignal): Promise<SpareSources> => { try { const [equipment, roles] = await Promise.all([snapshot(vessel, signal), owners(vessel, signal)]); return { equipment, owners: roles } } catch { return null } }
export const equipmentName = (sources: SpareSources, id: string | null, language: Locale) => { const a = id ? sources?.equipment.items.find(e => e.id === id) : undefined; return a ? name(a.code, a.name) : id ? detailsCopy[language].notVisible : null }
export function SparesView({ vessel, online, t }: { vessel: string; online: boolean; t: SparesCopy }) {
  const [offset, setOffset] = useState(0), [reload, setReload] = useState(0), [page, setPage] = useState<{ data?: CriticalSparePage; error?: number } | null>(null)
  const [editing, setEditing] = useState<CriticalSpare | 'new' | null>(null)
  const [sources, setSources] = useState<SpareSources>(null), [language] = useAppLanguage(), d = detailsCopy[language], x = copyOf(language)
  const command = useCommand(t, () => { setEditing(null); setReload(n => n + 1) })
  useEffect(() => { if (!online) return; const c = new AbortController(); void loadSpareSources(vessel, c.signal).then(v => { if (!c.signal.aborted) setSources(v) }); return () => c.abort() }, [vessel, online])
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    criticalSpareApi.list(vessel, offset, c.signal).then(data => { if (active) setPage({ data }) }).catch(e => { if (active) setPage({ error: e instanceof api.ApiError ? e.status : 0 }) })
    return () => { active = false; c.abort() }
  }, [vessel, offset, reload, online])
  if (!page) return <p role="status" aria-live="polite">{t.loading}</p>
  if (!page.data) return <div role="alert"><p>{page.error === 403 ? t.denied : page.error === 404 ? t.notFound : t.loadError}</p><Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>
  const data = page.data
  return <section aria-label={t.sparesTab} className="critical-spares">
    <p><Badge tone={data.lowStock ? 'danger' : 'neutral'} data-alert="low-stock">{t.lowStock}: {data.lowStock}</Badge> <Badge tone="warning">{t.reviewRequired}: {data.reviewRequired}</Badge></p>
    <p className="work-order-hint">{t.qualification}</p>
    {command.message && <p role="alert">{command.message}{command.failure?.code && command.failure.status !== 409 ? <> <SystemValue value={command.failure.code}/></> : null}</p>}
    {data.canWrite && !editing && <Button disabled={!online} onClick={() => setEditing('new')}>{t.newSpare}</Button>}
    {editing && <SpareForm key={editing === 'new' ? 'new' : editing.id} vessel={vessel} sources={sources} record={editing === 'new' ? null : editing} t={t} busy={command.busy || !online} retrying={!!command.pending} onCancel={() => { command.clear(); setEditing(null) }}
      onSave={(definition, count) => void command.run(() => freezeSpare(vessel, editing === 'new' ? null : editing, definition, count))}/>}
    {data.items.length === 0 ? <p role="status">{t.empty}</p> : <div className="conflict-center__table" tabIndex={0}><table>
      <caption className="sr-only">{t.sparesTab}</caption>
      <thead><tr><th scope="col">{t.part}</th><th scope="col">{x.equipment}</th><th scope="col">{t.criticality}</th><th scope="col">{t.equipmentCriticality}</th><th scope="col">{t.stock}</th><th scope="col">{t.projected}</th><th scope="col">{t.minMax}</th><th scope="col">{d.shortage}</th><th scope="col">{t.demand}</th><th scope="col">{d.riskImpact}</th><th scope="col">{x.s.responsible}</th><th scope="col">{t.action}</th></tr></thead>
      <tbody>{data.items.map(s => <tr key={s.id} data-stock={s.stock.state}>
        <th scope="row">{s.definition.partNumber} · {s.definition.name}</th>
        <td>{equipmentName(sources, s.definition.assetId, language) ?? x.t.notSet}</td>
        <td>{t[`crit${s.definition.criticality}`]}</td>
        <td>{s.equipmentCriticality === 'UNKNOWN' ? t.unknown : s.equipmentCriticality}</td>
        <td><Badge tone={stockTone(s.stock.state)} data-state={s.stock.state}>{t[`stock${s.stock.state}`]}</Badge></td>
        <td>{s.stock.state === 'CONSUMPTION_UNRESOLVED' && s.stock.consumedSinceCount !== null ? <>{x.s.counted}: {s.count?.quantity ?? '—'} {s.definition.unit}<br/>{x.s.consumed}: {s.stock.consumedSinceCount} {s.definition.unit}</> : <>{s.stock.projected ?? '—'} {s.definition.unit}</>}</td>
        <td>{s.definition.minQuantity ?? t.unconfigured} / {s.definition.maxQuantity ?? t.unconfigured}</td>
        <td>{s.stock.shortage === null ? t.unknown : `${s.stock.shortage} ${s.definition.unit}`}</td>
        <td>{s.openWorkOrderDemand}</td>
        <td>{s.definition.riskImpact ?? x.t.notSet}</td>
        <td>{ownerRoleName(s.definition.responsibleRoleId, sources?.equipment.roles, language) ?? x.t.notSet}</td>
        <td><EnterpriseActions align="start" aria-label={t.action}>
          {s.canEdit && <Button size="sm" variant="outline" disabled={!online || !!editing} onClick={() => setEditing(s)}>{t.edit}</Button>}
          {data.canPropose && s.stock.state === 'LOW_STOCK' && s.definition.status !== 'RETIRED' && !s.openRequisitionId && <Button size="sm" disabled={!online || command.busy} onClick={() => void command.run(() => freezeProposal(vessel, s))}>{t.propose}</Button>}
          {s.openRequisitionId && <span>{t.openRequisition}</span>}
        </EnterpriseActions></td>
      </tr>)}</tbody>
    </table></div>}
    <p className="work-order-hint">{d.erpFields}</p>
    <EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={!offset} nextDisabled={!data.hasMore} onPrevious={() => setOffset(n => Math.max(0, n - 25))} onNext={() => setOffset(n => n + 25)}/>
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
    <EnterpriseActions aria-label={t.save}>
      <Button type="button" variant="outline" disabled={busy && !retrying} onClick={onCancel}>{t.cancel}</Button>
      <Button type="submit" disabled={busy || !valid}>{retrying ? t.retrySame : t.save}</Button>
    </EnterpriseActions>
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
