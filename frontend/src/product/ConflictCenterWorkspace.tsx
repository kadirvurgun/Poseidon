import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime';
import { pilotForVessel, pilotSyncConflict } from './pilot-telemetry'
import { useAppLanguage, type Locale } from '../i18n'
import { useEffect, useId, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, EnterprisePagination, EnterpriseToolbar, RefreshButton } from './EnterprisePatterns'
import * as api from './api'
import { isGuid } from './identifiers'
import { decodeTodayVessels } from './today-api'
import { useWorkspaceRevalidation } from './use-workspace-revalidation'
import { conflictPageSize, conflictStates, loadSyncConflictReview, loadSyncConflicts, loadSyncConflictScope, type SyncConflictItem, type SyncConflictPage,
  type SyncConflictReviewItem, type SyncConflictReviewPage, type SyncConflictScope, type SyncConflictSource, type SyncConflictState } from './sync-conflict-center-api'
import { vesselHref } from './route-registry'
import { OfflineRefusedError, type OfflineRefusalCode } from './offline-refusal'
import { offlineRefusalStatus, offlineRefusalText } from './OfflineRefusalNotice'
import { classifyReviewFailure, openCrewConflictReview, type ConflictReviewFailure, type ConflictReviewSession, type ResolutionResult } from './conflict-center-resolver'
import { OfflineConflictReview, type OfflineConflictResolution, type OfflineConflictValue } from './OfflineConflictReview'
import './offline-enterprise.css'
import './product.css'
import './conflict-center.css'
import { SystemValue } from '../components/CodeLabel'
import { EntityGrid, type GridColumn, type GridCommand } from '../components/patterns'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo } from './app-navigation';

// DEV-035 / T-S4-003 screen offline-conflict-center. Lists the actor's own recorded material conflicts
// for one selected vessel and opens an explicit, reasoned human resolution. Nothing is auto-resolved,
// no choice is preselected, a local change is never silently overwritten or discarded, and no
// "saved" message appears before an exact decoded server receipt.
const copy = localizedCopy('ConflictCenter_tsx_copy')
type Copy = (typeof copy)[Locale]
export const conflictCenterPath = '/app/offline-conflict-center'
// OFF-08: `view=review` opens the reviewer list (every actor, value-free); the server decides whether the caller may read it.
// OFF-08 QA: without a `view`, the view follows the server capability (canReview of /sync/conflicts/scope), so a reviewer
// arriving from the shell badge (which counts every actor's open conflicts) lands on the reviewer list; `view=own` keeps a
// reviewer's explicit choice of the own list. `review: null` means "not chosen in the address".
function selection(): { invalid: boolean; vessel: string; review: boolean | null } {
  const query = new URLSearchParams(window.location.search), values = query.getAll('vessel'), views = query.getAll('view')
  if ([...query.keys()].some(key => key !== 'vessel' && key !== 'view') || values.length > 1 || values.length === 1 && !isGuid(values[0]) ||
    views.length > 1 || views.length === 1 && views[0] !== 'review' && views[0] !== 'own') return { invalid: true, vessel: '', review: null }
  return { invalid: false, vessel: values[0]?.toLowerCase() ?? '', review: views.length === 1 ? views[0] === 'review' : null }
}
function address(vessel: string, review: boolean | null, canReview = false) {
  const query = new URLSearchParams()
  if (vessel) query.set('vessel', vessel)
  if (review === true) query.set('view', 'review')
  else if (review === false && canReview) query.set('view', 'own')
  const text = query.toString()
  return `${conflictCenterPath}${text ? '?' + text : ''}`
}
function useConnectivity() {
  const [state, setState] = useState(() => ({ online: navigator.onLine, visible: document.visibilityState !== 'hidden' }))
  useEffect(() => {
    const update = () => setState({ online: navigator.onLine, visible: document.visibilityState !== 'hidden' })
    window.addEventListener('online', update); window.addEventListener('offline', update); document.addEventListener('visibilitychange', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update); document.removeEventListener('visibilitychange', update) }
  }, [])
  return state
}

export function ConflictCenterWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = copy[language]
  const [route] = useState(selection), [vessel, setVessel] = useState(route.vessel), [attempt, retry] = useState(0)
  const [reviewChoice, setReviewChoice] = useState(route.review)
  const epoch = useWorkspaceRevalidation(), { online, visible } = useConnectivity()
  const [identity, setIdentity] = useState<{ epoch: number; attempt: number; user?: api.Session; error?: boolean } | null>(null)
  const [vessels, setVessels] = useState<{ epoch: number; rows?: api.Page<api.Vessel>; error?: boolean } | null>(null)
  const currentIdentity = identity?.epoch === epoch && identity.attempt === attempt ? identity : null
  const user = currentIdentity?.user ?? null
  // The last authorized identity keys the conflict list so a background revalidation does not
  // withdraw an in-progress human review; a different actor/tenant gets a fresh component scope.
  const [owner, setOwner] = useState<api.Session | null>(null)
  if (user?.authenticated && user.canRead && owner !== user) setOwner(user)
  useEffect(() => {
    if (route.invalid || !online || !visible) return
    const c = new AbortController(); let active = true
    api.session(c.signal).then(value => { if (active) setIdentity({ epoch, attempt, user: value }) })
      .catch(() => { if (active) setIdentity({ epoch, attempt, error: true }) })
    return () => { active = false; c.abort() }
  }, [route.invalid, epoch, attempt, online, visible])
  useEffect(() => {
    if (!user?.authenticated || !user.canRead || !online || !visible) return
    const c = new AbortController(); let active = true
    api.vessels(0, '', c.signal).then(rows => decodeTodayVessels(rows, 0)).then(rows => { if (active) setVessels({ epoch, rows }) })
      .catch(() => { if (active) setVessels({ epoch, error: true }) })
    return () => { active = false; c.abort() }
  }, [user, epoch, online, visible])
  useEffect(() => { document.title = `POSEIDON · ${t.title}` }, [t.title])
  const stable = owner
  const authorized = !!stable && (!user || user.actorId === stable.actorId && user.tenantId === stable.tenantId) && (!currentIdentity || !!user?.authenticated && !!user.canRead)
  // OFF-08 QA: capability and per-vessel open conflicts of the caller's scope (the shell badge rule), read for this identity.
  const scopeKey = `${stable?.tenantId ?? ''}:${stable?.actorId ?? ''}:${epoch}:${attempt}`
  const [scope, setScope] = useState<{ key: string; data?: SyncConflictScope; error?: boolean } | null>(null)
  useEffect(() => {
    if (!authorized || !online || !visible) return
    const c = new AbortController(); let active = true
    loadSyncConflictScope(c.signal).then(data => { if (active) setScope({ key: scopeKey, data }) })
      .catch(() => { if (active) setScope({ key: scopeKey, error: true }) })
    return () => { active = false; c.abort() }
  }, [authorized, scopeKey, online, visible])
  const currentScope = scope?.key === scopeKey ? scope : null
  const canReview = currentScope?.data?.canReview === true
  // An unreadable capability never opens the reviewer list by default (the own list is always the caller's own right).
  const reviewView = reviewChoice ?? (currentScope ? canReview : null)
  const choose = (review: boolean) => { setReviewChoice(review); history.replaceState(null, '', address(vessel, review, canReview)) }
  const pick = (id: string) => { setVessel(id); history.replaceState(null, '', address(id, reviewChoice, canReview)) }
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={vessel || null} language={language} onLanguageChange={setLanguage} onNavigate={(href, committed) => { committed?.(); navigateTo(href) }} title={t.title} mainId="conflict-center-main"/>
    <main id="conflict-center-main" tabIndex={-1}>
      <EnterprisePageHeader title={t.title} eyebrow={t.eyebrow} description={t.description} actions={<RefreshButton disabled={!online} onClick={() => retry(n => n + 1)} label={t.refresh}/>}/>
      {route.invalid ? <p role="alert">{t.invalidRoute}</p>
        : !online ? <p role="status">{t.offline}</p>
        : !visible ? <p role="status">{t.hidden}</p>
        : currentIdentity?.error && !stable ? <p role="alert">{t.sessionError}</p>
        : !stable && !currentIdentity ? <p role="status">{t.sessionLoading}</p>
        : !authorized ? <p role="alert">{t.denied}</p>
        : <>
          {/* The reviewer switch is offered only with the server capability; an address that already asks for the reviewer list
              keeps a way back to the own list (the server still answers 403 without the right). */}
          {(canReview || reviewView === true) && <EnterpriseToolbar role="group" aria-label={t.viewLabel}>
            <Button variant={reviewView ? 'outline' : 'default'} aria-pressed={reviewView === false} onClick={() => choose(false)}>{t.viewOwn}</Button>
            <Button variant={reviewView ? 'default' : 'outline'} aria-pressed={reviewView === true} onClick={() => choose(true)}>{t.viewReview}</Button>
          </EnterpriseToolbar>}
          <ConflictScopeSummary scope={currentScope} vessel={vessel} vessels={vessels?.rows?.items ?? []} language={language} onPick={pick}/>
          <EnterpriseToolbar><label>{t.vessel}<select value={vessel} onChange={event => pick(event.target.value)}>
            <option value="">{t.chooseVessel}</option>
            {vessel && !vessels?.rows?.items.some(row => row.id === vessel) && <option value={vessel}>{vessel}</option>}
            {vessels?.rows?.items.filter(row => isGuid(row.id)).map(row => <option key={row.id} value={row.id}>{row.code} · {presentTitle(row.name)}</option>)}
          </select></label></EnterpriseToolbar>
          {vessels?.error && <p role="alert">{t.vesselsError}</p>}
          {!vessel ? <p role="status">{t.selectVessel}</p>
            : reviewView === null ? <p role="status" aria-live="polite">{t.loading}</p>
            : reviewView ? <ReviewList key={`review:${stable!.tenantId}:${stable!.actorId}:${vessel}`} vessel={vessel} language={language} refresh={attempt} online={online}/>
            : <ConflictList key={`${stable!.tenantId}:${stable!.actorId}:${vessel}`} vessel={vessel} language={language} refresh={attempt} online={online}/>}
        </>}
    </main>
  </div>
}

/** Source label; daily records and work orders name their closed kind (OFF-07 QA: evidence capture vs completion request). */
function sourceLabel(t: Copy, item: { source: SyncConflictSource; resourceKind: string | null }) {
  if (item.source === 'dailyRecord' && item.resourceKind) return `${t.sources[item.source]} · ${t.dailyKinds[item.resourceKind as keyof Copy['dailyKinds']] ?? item.resourceKind}`
  if (item.source === 'workOrderEvidence' && item.resourceKind && Object.hasOwn(t.workOrderKinds, item.resourceKind))
    return `${t.sources[item.source]} · ${t.workOrderKinds[item.resourceKind as keyof Copy['workOrderKinds']]}`
  return t.sources[item.source]
}

/** OFF-08 QA: the vessels of the caller's scope with open conflicts, counted by the same rule as the shell badge. */
function ConflictScopeSummary({ scope, vessel, vessels, language, onPick }: { scope: { data?: SyncConflictScope; error?: boolean } | null; vessel: string
  vessels: readonly api.Vessel[]; language: Locale; onPick: (id: string) => void }) {
  const t = copy[language]
  if (!scope) return null
  if (!scope.data) return <p role="note">{t.scopeError}</p>
  const data = scope.data
  const name = (id: string) => { const row = vessels.find(v => v.id.toLowerCase() === id); return row ? `${row.code} · ${presentTitle(row.name)}` : id }
  return <section aria-label={t.scopeLabel} className="conflict-center__scope">
    <p>{data.basis === 'AllActors' ? t.scopeReview : t.scopeOwn}</p>
    {data.vessels.length === 0 ? <p role="status">{t.scopeNone}</p> : <ul>{data.vessels.map(v => <li key={v.vesselId}>
      <Button variant="link" size="sm" aria-current={v.vesselId === vessel ? 'true' : undefined} onClick={() => onPick(v.vesselId)}>{name(v.vesselId)}</Button>
      {' '}<Badge tone="warning">{t.scopeCount.replace('{{count}}', v.openCount >= 100 ? '99+' : String(v.openCount))}</Badge></li>)}</ul>}
    {data.hasMore && <p role="note">{t.scopeMore}</p>}
  </section>
}

function when(value: string | null, t: Copy, language: Locale) {
  if (value === null) return t.unknownTime
  const parsed = Date.parse(value)
  return Number.isFinite(parsed) ? <time dateTime={value}>{formatInstant(value, { locale: language })}</time> : t.unknownTime
}

function ConflictList({ vessel, language, refresh, online }: { vessel: string; language: Locale; refresh: number; online: boolean }) {
  const t = copy[language], [offset, setOffset] = useState(0), [reload, setReload] = useState(0)
  const [page, setPage] = useState<{ key: string; data?: SyncConflictPage; error?: number } | null>(null)
  const [review, setReview] = useState<SyncConflictItem | null>(null)
  const key = `${offset}:${refresh}:${reload}`
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    loadSyncConflicts(vessel, offset, c.signal).then(data => { if (active) setPage({ key, data }) })
      .catch(error => { if (active) setPage({ key, error: error instanceof api.ApiError ? error.status : 0 }) })
    return () => { active = false; c.abort() }
  }, [vessel, offset, key, online])
  const current = page?.key === key ? page : null
  const label = (item: SyncConflictItem) => sourceLabel(t, item)
  const stateFilter = { kind: 'select' as const, options: conflictStates.map(value => ({ value, label: t.states[value] })) }
  const ownColumns: GridColumn<SyncConflictItem>[] = [
    { key: 'source', header: t.columns.source, value: label, sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'resource', header: t.columns.resource, value: item => item.resourceId, cell: item => <SystemValue value={item.resourceId}/> },
    { key: 'versions', header: t.columns.versions, value: item => `${t.baseVersion} ${item.baseVersion} → ${t.serverVersion} ${item.serverVersionAtConflict}` },
    { key: 'captured', header: t.columns.captured, value: item => item.capturedAt, cell: item => when(item.capturedAt, t, language), sortable: true },
    { key: 'received', header: t.columns.received, value: item => item.receivedAt, cell: item => when(item.receivedAt, t, language), sortable: true },
    { key: 'state', header: t.columns.state, value: item => item.state, text: item => t.states[item.state], sortable: true, filter: stateFilter, keep: true,
      cell: item => <Badge tone={item.state === 'Open' ? 'warning' : 'neutral'}>{t.states[item.state]}</Badge> },
  ]
  // Review stays the explicit human command of an open conflict; it never resolves anything by itself.
  const ownCommands: GridCommand<SyncConflictItem>[] = [{ key: 'review', kind: 'custom', label: t.review, selection: 'one', hidden: item => item.state !== 'Open',
    disabledReason: rows => !online ? t.offline : review !== null ? t.reviewHeading : rows.some(item => item.state !== 'Open') ? t.noAction : null,
    run: rows => { if (rows[0]) setReview(rows[0]) } }]
  if (!current) return <p role="status" aria-live="polite">{t.loading}</p>
  if (!current.data) return <div role="alert"><p>{[401, 403, 404].includes(current.error ?? 0) ? t.listDenied : t.listError}</p><Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>
  const data = current.data, excluded = data.sources.filter(s => s.state !== 'Included')
  return <section aria-label={t.listLabel} className="conflict-center">
    <p className="conflict-center__meta">{t.readAt}: {when(data.readAt, t, language)}</p>
    {excluded.length > 0 && <p role="note">{t.notIncluded} {excluded.map(s => `${t.sources[s.source]} (${t.sourceStates[s.state]})`).join(', ')}</p>}
    {/* UXF-09: the standard record grid over the server page (search, column filters, sort and CSV act on this page; the server pages it). */}
    <EntityGrid id="conflict-center-own" label={t.listLabel} columns={ownColumns} rows={data.items} rowKey={item => `${item.enrollmentId}/${item.commandId}`}
      rowLabel={item => `${label(item)} ${item.commandId}`} selection="single" commands={ownCommands} language={language} exportName="material-conflicts"
      onOpen={item => { if (item.state === 'Open' && online && review === null) setReview(item) }} emptyText={offset ? t.emptyPage : t.empty}
      footer={<EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={!offset || review !== null} nextDisabled={!data.hasMore || offset >= 1000 || review !== null}
        onPrevious={() => setOffset(n => Math.max(0, n - conflictPageSize))} onNext={() => setOffset(n => n + conflictPageSize)}/>}/>
    {review && <ConflictReviewPane key={`${review.enrollmentId}/${review.commandId}`} vessel={vessel} item={review} language={language} online={online}
      onClose={changed => { setReview(null); if (changed) setReload(n => n + 1) }}/>}
  </section>
}

// OFF-08 (RAD-002-AC2): the owning screen of each source. The link opens that vertical for the vessel; the vertical's own
// protected reads decide what the reviewer may see (a reviewer without its read right sees no value there either).
const sourceScreens: Record<SyncConflictSource, string> = { crewAssignment: 'crew-roster', tugPlan: 'towage-plan', dailyRecord: 'noon-report',
  workOrderEvidence: 'work-order-center', tugOperations: 'tug-operations-offline', certificateRenewal: 'renewal-workflow', permitToWork: 'ptw-center',
  riskAssessment: 'risk-assessment', safetyEvent: 'safety-events' }
const dailyScreens: Record<string, string> = { Noon: 'noon-report', Deck: 'deck-daily-log', Engine: 'engine-daily-log' }
// OFF-08 QA: the record parameter of each vertical that opens one record from its address. Crew roster, towage plan and tug
// operations have no record address yet, so their link opens the vessel view of that vertical.
const recordParams: Partial<Record<SyncConflictSource, string>> = { dailyRecord: 'id', workOrderEvidence: 'id', certificateRenewal: 'id', permitToWork: 'permit', riskAssessment: 'id' }
function conflictSourceHref(item: Pick<SyncConflictReviewItem, 'source' | 'resourceKind' | 'resourceId'>, vessel: string): string | null {
  const screen = item.source === 'dailyRecord' && item.resourceKind && Object.hasOwn(dailyScreens, item.resourceKind) ? dailyScreens[item.resourceKind] : sourceScreens[item.source]
  const base = vesselHref(screen, vessel), param = recordParams[item.source]
  if (!base || !param || !isGuid(item.resourceId)) return base
  const url = new URL(base, 'http://poseidon.local'); url.searchParams.set(param, item.resourceId.toLowerCase())
  return url.pathname + url.search
}
/** Age of a conflict at the server read time; unknown (never zero) when either instant is unusable. */
function conflictAge(readAt: string, receivedAt: string, t: Pick<Copy, 'unknownTime' | 'ageUnderHour' | 'ageHours' | 'ageDays'>): string {
  const ms = Date.parse(readAt) - Date.parse(receivedAt)
  if (!Number.isFinite(ms) || ms < 0) return t.unknownTime
  const hours = Math.floor(ms / 3600000)
  return hours < 1 ? t.ageUnderHour : hours < 48 ? t.ageHours.replace('{{count}}', String(hours)) : t.ageDays.replace('{{count}}', String(Math.floor(hours / 24)))
}

function ReviewList({ vessel, language, refresh, online }: { vessel: string; language: Locale; refresh: number; online: boolean }) {
  const t = copy[language], [offset, setOffset] = useState(0), [reload, setReload] = useState(0), [state, setState] = useState<SyncConflictState>('Open')
  const [page, setPage] = useState<{ key: string; data?: SyncConflictReviewPage; error?: number } | null>(null)
  const key = `${state}:${offset}:${refresh}:${reload}`
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true
    loadSyncConflictReview(vessel, state, offset, c.signal).then(data => { if (active) setPage({ key, data }) })
      .catch(error => { if (active) setPage({ key, error: error instanceof api.ApiError ? error.status : 0 }) })
    return () => { active = false; c.abort() }
  }, [vessel, state, offset, key, online])
  const current = page?.key === key ? page : null
  const label = (item: SyncConflictReviewItem) => sourceLabel(t, item)
  const actorText = (item: SyncConflictReviewItem) => item.actorNameState === 'Visible' && item.actorName ? item.actorName : `${t.actorNameStates[item.actorNameState]} ${item.actorId}`
  const reviewColumns: GridColumn<SyncConflictReviewItem>[] = [
    { key: 'source', header: t.columns.source, value: label, sortable: true, filter: { kind: 'text' }, keep: true },
    // QA-027: the record id and the server receipt wait in the column chooser; age and the source link stay in sight.
    { key: 'resource', header: t.columns.resource, value: item => item.resourceId, cell: item => <SystemValue value={item.resourceId}/>, defaultHidden: true },
    // QA-UXF-09: the person's name stays on screen but never leaves in the CSV (exported: false).
    { key: 'actor', header: t.columns.actor, value: actorText, sortable: true, filter: { kind: 'text' }, exported: false,
      cell: item => item.actorNameState === 'Visible' && item.actorName ? item.actorName : <><span>{t.actorNameStates[item.actorNameState]}</span> <SystemValue value={item.actorId}/></> },
    { key: 'captured', header: t.columns.captured, value: item => item.capturedAt, cell: item => when(item.capturedAt, t, language), sortable: true },
    { key: 'received', header: t.columns.received, value: item => item.receivedAt, cell: item => when(item.receivedAt, t, language), sortable: true, defaultHidden: true },
    { key: 'age', header: t.columns.age, value: item => current?.data ? conflictAge(current.data.readAt, item.receivedAt, t) : '' },
    { key: 'state', header: t.columns.state, value: item => item.state, text: item => t.states[item.state], keep: true,
      cell: item => <Badge tone={item.state === 'Open' ? 'warning' : 'neutral'}>{t.states[item.state]}</Badge> },
    { key: 'detail', header: t.columns.detail, searchable: false, exported: false, cell: item => { const href = conflictSourceHref(item, vessel)
      return href ? <a href={href} onClick={event => { event.preventDefault(); navigateTo(href) }} aria-label={`${t.openSource}: ${label(item)} ${item.resourceId}`}>{t.openSource}</a> : <span>{t.noAction}</span> } },
  ]
  const filter = <EnterpriseToolbar role="group" aria-label={t.stateFilter}>{conflictStates.map(value =>
    <Button key={value} size="sm" variant={value === state ? 'default' : 'outline'} aria-pressed={value === state} onClick={() => { setState(value); setOffset(0) }}>{t.stateFilters[value]}</Button>)}</EnterpriseToolbar>
  if (!current) return <section aria-label={t.reviewListLabel}>{filter}<p role="status" aria-live="polite">{t.loading}</p></section>
  if (!current.data) return <section aria-label={t.reviewListLabel}>{filter}<div role="alert"><p>{current.error === 403 ? t.reviewRightMissing : [401, 404].includes(current.error ?? 0) ? t.listDenied : t.listError}</p>
    <Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div></section>
  const data = current.data, excluded = data.sources.filter(s => s.state !== 'Included')
  return <section aria-label={t.reviewListLabel} className="conflict-center">
    {filter}
    <p role="note">{t.reviewNote}</p>
    <p className="conflict-center__meta">{t.readAt}: {when(data.readAt, t, language)}</p>
    {excluded.length > 0 && <p role="note">{t.notIncluded} {excluded.map(s => `${t.sources[s.source]} (${t.sourceStates[s.state]})`).join(', ')}</p>}
    <EntityGrid id="conflict-center-review" label={t.reviewListLabel} columns={reviewColumns} rows={data.items} rowKey={item => `${item.source}/${item.commandId}`}
      rowLabel={item => `${label(item)} ${item.resourceId}`} selection="none" language={language} exportName="material-conflicts-review"
      emptyText={offset ? t.emptyPage : t.reviewEmpty[state]}
      footer={<EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={!offset} nextDisabled={!data.hasMore || offset >= 1000}
        onPrevious={() => setOffset(n => Math.max(0, n - conflictPageSize))} onNext={() => setOffset(n => n + conflictPageSize)}/>}/>
  </section>
}

type Operation = 'idle' | 'submitting' | 'outcomeUnknown' | 'failed'
type Receipt = ResolutionResult | { kind: 'discarded' } | { kind: 'serverChanged' } | { kind: 'refused'; refusal: OfflineRefusalCode }
const asValue = (value: { kind: string; text?: string } | undefined): OfflineConflictValue =>
  value?.kind === 'known' && typeof value.text === 'string' ? { kind: 'known', text: value.text } : value?.kind === 'withheld' ? { kind: 'withheld' } : value?.kind === 'missing' ? { kind: 'missing' } : { kind: 'unknown' }

function ConflictReviewPane({ vessel, item, language, online, onClose }: { vessel: string; item: SyncConflictItem; language: Locale; online: boolean; onClose: (changed: boolean) => void }) {
  const t = copy[language], heading = useId(), confirmId = useId()
  const [state, setState] = useState<{ session?: ConflictReviewSession; failure?: ConflictReviewFailure } | null>(null)
  const [operation, setOperation] = useState<Operation>('idle'), [receipt, setReceipt] = useState<Receipt | null>(null)
  const [confirmDiscard, setConfirmDiscard] = useState(false)
  const session = useRef<ConflictReviewSession | null>(null), region = useRef<HTMLElement>(null)
  const supported = item.source === 'crewAssignment'
  useEffect(() => {
    if (!supported) return
    const c = new AbortController(); let active = true
    openCrewConflictReview(vessel, item, c.signal).then(value => {
      if (!active) { value.close(); return }
      session.current = value; setState({ session: value })
      // A retained, unconfirmed resolution from an earlier attempt or reload is never re-decided or duplicated.
      if (value.pendingResolution) setOperation('outcomeUnknown')
    }).catch(error => { if (active) setState({ failure: classifyReviewFailure(error) }) })
    return () => { active = false; c.abort(); session.current?.close(); session.current = null }
  }, [vessel, item, supported])
  useEffect(() => { region.current?.focus() }, [])
  const run = async (action: (s: ConflictReviewSession, signal: AbortSignal) => Promise<Receipt>) => {
    const s = session.current; if (!s || operation === 'submitting') return
    const c = new AbortController(); setOperation('submitting')
    try { setReceipt(await action(s, c.signal)); setOperation('idle') }
    catch (error) {
      if (error instanceof api.ApiError && error.status === 409 && error.code === 'offline_conflict_changed') {
        setOperation('idle'); setReceipt({ kind: 'serverChanged' }); return
      }
      // OFF-01 terminal refusal: nothing applied; not an unknown outcome, never re-sent.
      if (error instanceof OfflineRefusedError) { setOperation('idle'); setReceipt({ kind: 'refused', refusal: error.refusal }); return }
      // Lost response / dropped network after the frozen command was persisted: outcome is UNKNOWN, not failed or saved.
      setOperation(s.pendingResolution ? 'outcomeUnknown' : 'failed')
      if (classifyReviewFailure(error) === 'denied') setState({ failure: 'denied' })
    }
  }
  // S11 gate B1 (DEV-072, 19.01 p154-155): one SYNC_CONFLICT observation per conflict a human resolved here
  // (committed resolution or explicit local discard). Only the closed code and the vessel's mode are reported.
  const observed = <T extends Receipt>(receipt: T): T => { if (receipt.kind === 'committed' || receipt.kind === 'discarded') pilotForVessel(vessel, pilotSyncConflict); return receipt }
  const resolve = (resolution: OfflineConflictResolution) => void run(async (s, signal) => observed(await s.resolve(resolution, signal)))
  const recheck = () => void run((s, signal) => s.recheck(signal))
  const discard = () => void run(async s => { await s.discardLocal(confirmDiscard); return observed({ kind: 'discarded' } as const) })
  const detail = state?.session?.detail
  const conflict = detail ? { ...detail, fields: detail.fields.map(field => field.key === 'watch_group' ? { ...field, before: asValue(detail.base) } : field) } : null
  return <section ref={region} tabIndex={-1} className="conflict-center__review" aria-labelledby={heading} onKeyDown={event => { if (event.key === 'Escape' && operation !== 'submitting' && operation !== 'outcomeUnknown') onClose(receipt !== null) }}>
    <h2 id={heading}>{t.reviewHeading}</h2>
    {!supported ? <p role="status">{t.ownerOnly}</p>
      : !state ? <p role="status" aria-live="polite">{t.opening}</p>
      : state.failure ? <p role="alert">{state.failure === 'otherDevice' ? t.otherDevice : state.failure === 'denied' ? t.reviewDenied : state.failure === 'refused' ? offlineRefusalStatus(language) : t.reviewError}</p>
      : receipt ? <div role="status" aria-live="polite">
          {receipt.kind === 'committed' ? <p>{t.resolved} <SystemValue value={receipt.outcome.commandId}/>. {t.receiptNotApproval}</p>
            : receipt.kind === 'refused' ? <p role="alert">{offlineRefusalText(receipt.refusal, language)}</p>
            : receipt.kind === 'conflictAgain' ? <p>{t.conflictAgain}</p> : receipt.kind === 'serverChanged' ? <p>{t.serverChanged}</p> : <p>{t.discarded}</p>}
        </div>
      : conflict && <>
        <OfflineConflictReview language={language} contextKey={conflict.contextKey} state="ready" conflict={conflict}
          canResolve={detail!.resolved === null && detail!.currentVersion === Number(detail!.revision) && !state.session!.pendingResolution}
          online={online} operation={operation} reasonLimit={500} onResolve={resolve} onCheckOutcome={recheck}/>
        <fieldset className="conflict-center__discard" disabled={!online || operation === 'submitting' || operation === 'outcomeUnknown' || !state.session!.local}>
          <legend>{t.discardHeading}</legend>
          <p>{state.session!.local ? t.discardHelp : t.noLocal}</p>
          <label htmlFor={confirmId} className="offline-conflict__choice"><input id={confirmId} type="checkbox" checked={confirmDiscard} onChange={event => setConfirmDiscard(event.target.checked)}/>{t.discardConfirm}</label>
          <Button variant="outline" disabled={!confirmDiscard || !state.session!.local} onClick={discard}>{t.discard}</Button>
        </fieldset>
      </>}
    <EnterpriseActions><Button variant="ghost" disabled={operation === 'submitting' || operation === 'outcomeUnknown'} onClick={() => onClose(receipt !== null)}>{t.close}</Button></EnterpriseActions>
  </section>
}
