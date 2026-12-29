import { useEffect, useMemo, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import type { GridColumn } from '../components/patterns'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { ContextLine, DefinedRules, firstSentence, MissingRules, PageActions, shortNotice } from './ContextLine'
import { formHref } from './form-target'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { useOffline, usePageRoute } from './follow-up-view'
import { OperationGrid } from './OperationGrid'
import { fill } from './AnalyticsShell'
import {
  readFleetRestoreTests, readResilienceOverview, resilienceStatuses, restoreOutcomes, restoreStates,
  type FleetRestorePage, type FleetRestoreTest, type RequiredList, type ResilienceOverview, type ResilienceRow, type ResilienceStatus,
} from './cyber-resilience-api'

// RAD-003-B (docs/requirements/po-rad-20261210.md RAD-003, PO source L27-L38 "Yedekten geri dönüş ve felaket kurtarma testleri"):
// Uyum › Siber güvenlik › Siber dayanıklılık. Grid first across every vessel in scope (OP-01): the overview has one row per vessel,
// the restore tests view lists the CYP-006 tests of all vessels. Read-only; a row opens the vessel's own cyber control screen, where tests
// are recorded and checked. Targets and the period are the approved company list; without it every vessel is "not configured", and
// nothing unknown, unchecked or overdue is ever shown in a success tone.
const copy = localizedCopy('CyberResilienceWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/cyber-resilience'
type View = 'overview' | 'tests'
type Route = { view: View; invalid: boolean }
const gridKey = (k: string) => ['q', 'sort', 'dir', 'page', 'pageSize'].includes(k) || k.startsWith('f.')
export function readResilienceRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/cyber-resilience(?:\/(tests))?\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  if (!match || [...params.keys()].some(k => !gridKey(k))) return { view: 'overview', invalid: true }
  return { view: match[1] ? 'tests' : 'overview', invalid: false }
}
const inside = /^\/app\/cyber-resilience(?:\/|$|\?)/
const vesselScreen = (vesselId: string) => `/app/cyber-control?vessel=${encodeURIComponent(vesselId)}`

const word = (c: Copy, key: string) => (c as Record<string, string>)[key] ?? key
const statusTone: Record<ResilienceStatus, string> = { NOT_CONFIGURED: 'warning', FAILED: 'danger', REVIEW_REQUIRED: 'warning', TARGETS_MET: 'info', NO_REQUIRED_SYSTEMS: 'neutral' }
export function StatusBadge({ c, status }: { c: Copy; status: ResilienceStatus }) {
  return <span data-slot="badge" data-status={status} data-tone={statusTone[status]}>{word(c, 'st_' + status)}</span>
}
const outcomeTone: Record<string, string> = { PASS: 'info', FAIL: 'danger', UNKNOWN: 'unknown' }
export function OutcomeBadge({ c, outcome }: { c: Copy; outcome: string }) {
  return <span data-slot="badge" data-outcome={outcome} data-tone={outcomeTone[outcome] ?? 'unknown'}>{word(c, 'outcome_' + outcome)}</span>
}
const count = (n: number, tone: string) => n > 0 ? <span data-slot="badge" data-tone={tone}>{n}</span> : <>0</>
const measured = (c: Copy, value: number | null, target: number | null) => value === null
  ? <span data-slot="badge" data-tone="unknown" data-state="UNKNOWN">{c.unknown}</span>
  : <>{fill(c.minutes, { n: Math.round(value) })}{target !== null && <> / {fill(c.minutes, { n: target })}</>}</>

type Failure = { key: string; error: ApiError }
function useRead<T>(read: (signal: AbortSignal) => Promise<T>, key: string, enabled: boolean) {
  const [data, setData] = useState<{ key: string; value: T } | null>(null), [failure, setFailure] = useState<Failure | null>(null)
  useEffect(() => {
    if (!enabled) return
    const controller = new AbortController()
    read(controller.signal).then(value => { if (!controller.signal.aborted) setData({ key, value }) })
      .catch(error => { if (!controller.signal.aborted) setFailure({ key, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [read, key, enabled])
  // Data and failures belong to the read that produced them; a retry never shows the previous failure.
  return { value: data?.key === key ? data.value : null, error: failure?.key === key ? failure.error : null }
}

export function CyberResilienceWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = copy[language], [route, go] = usePageRoute(inside, readResilienceRoute), offline = useOffline()
  const [user, setUser] = useState<Session | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  const overview = useRead(readResilienceOverview, `overview#${attempt}`, !route.invalid && route.view === 'overview')
  const tests = useRead(readFleetRestoreTests, `tests#${attempt}`, !route.invalid && route.view === 'tests')
  const retry = () => setAttempt(n => n + 1)
  const failed = route.view === 'overview' ? overview.error : tests.error
  const required = route.view === 'overview' ? overview.value?.required : tests.value?.required
  const failureMessage = failed && <StateMessage kind={failed.status === 0 && offline ? 'offline' : failed.status === 403 ? 'denied' : failed.status === 404 ? 'not-found' : 'error'}
    title={failed.status === 0 && offline ? c.offline : failed.status === 403 ? c.forbidden : failed.status === 404 ? c.notFound : c.loadError}
    actions={failed.status === 403 ? undefined : <Button variant="outline" onClick={retry}>{c.retry}</Button>}/>
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="cyber-resilience-main"
      // DESIGN-02 (no in-page tab rows): the views of this screen are sub-pages listed under it in the sidebar.
      localViews={(['overview', 'tests'] as const).map(v => ({ key: v, label: v === 'overview' ? c.viewOverview : c.viewTests, href: v === 'overview' ? base : `${base}/tests`, current: route.view === v }))}/>
    <main id="cyber-resilience-main" tabIndex={-1} className="ir-page" data-testid="cyber-resilience">
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={c.intro} actions={<PageActions language={language} disabled={offline} onRefresh={retry}/>}/>
      {offline && !failed && <p role="status" data-state="OFFLINE">{c.offlineStale}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={c.invalidAddress}/>
        : failureMessage ? failureMessage
        : <>
          {required !== undefined && <RequiredNote c={c} language={language} required={required} go={go}/>}
          {route.view === 'overview' ? <OverviewGrid c={c} language={language} data={overview.value} go={go} onRetry={retry}/>
            : <TestsGrid c={c} language={language} data={tests.value} go={go} onRetry={retry}/>}
        </>}
    </main>
  </div>
}

// The approved list the targets and the period come from; without it nothing is measured against an invented value.
function RequiredNote({ c, language, required, go }: { c: Copy; language: Locale; required: RequiredList | null; go: (href: string) => void }) {
  const rules = [['CYBER_REQUIRED_CONTROLS', required?.rule ?? null]] as const
  return <section aria-label={c.targetsTitle} data-testid="resilience-targets" data-configured={required !== null}>
    <ContextLine language={language} details={<><p>{c.boundary}</p>{required === null ? <p role="note" data-state="NOT_CONFIGURED">{c.targetsMissing}</p> : <DefinedRules rules={rules} language={language} go={go}/>}</>}><span>{firstSentence(c.boundary)}</span><span>{shortNotice('declared', language)}</span>
      {required !== null && <span role="note" data-state="CONFIGURED">{fill(c.targetsSet, { rto: required.recoveryMinutes, rpo: required.dataLossMinutes, months: required.periodMonths })}</span>}</ContextLine>
    <MissingRules rules={rules} language={language} go={go}/>
  </section>
}

type OverviewRow = ResilienceRow & { id: string }
function OverviewGrid({ c, language, data, go, onRetry }: { c: Copy; language: Locale; data: ResilienceOverview | null; go: (href: string) => void; onRetry: () => void }) {
  const withheld = data?.incidentsState === 'WITHHELD'
  const columns = useMemo<GridColumn<OverviewRow>[]>(() => [
    { key: 'status', header: c.colStatus, value: r => r.status, cell: r => <StatusBadge c={c} status={r.status}/>, sortable: true,
      filter: { kind: 'select', options: resilienceStatuses.map(s => ({ value: s, label: word(c, 'st_' + s) })) } },
    { key: 'review', header: c.colReview, value: r => r.reviewRequired ? 'yes' : 'no', cell: r => r.reviewRequired ? <span data-slot="badge" data-tone="warning">{c.reviewRequired}</span> : c.reviewNotRequired,
      filter: { kind: 'select', options: [{ value: 'yes', label: c.reviewRequired }, { value: 'no', label: c.reviewNotRequired }] } },
    { key: 'requiredSystems', header: c.colRequired, value: r => r.requiredSystems, sortable: true },
    { key: 'passing', header: c.colPassing, value: r => r.passing, sortable: true },
    { key: 'failed', header: c.colFailed, value: r => r.failed, cell: r => count(r.failed, 'danger'), sortable: true },
    { key: 'overdue', header: c.colOverdue, value: r => r.overdue, cell: r => count(r.overdue, 'warning'), sortable: true },
    { key: 'missing', header: c.colMissing, value: r => r.missing, cell: r => count(r.missing, 'warning'), sortable: true },
    { key: 'notConfirmed', header: c.colNotConfirmed, value: r => r.notConfirmed, cell: r => count(r.notConfirmed, 'warning'), sortable: true },
    { key: 'unknown', header: c.colUnknown, value: r => r.unknown + r.unclassified, cell: r => count(r.unknown + r.unclassified, 'unknown'), sortable: true },
    { key: 'newestTestAt', header: c.colNewest, value: r => r.newestTestAt, cell: r => <DateTimeText value={r.newestTestAt} language={language} day empty={c.never}/>, sortable: true },
    { key: 'nextDueAt', header: c.colNextDue, value: r => r.nextDueAt, cell: r => <DateTimeText value={r.nextDueAt} language={language} day empty="—"/>, sortable: true },
    { key: 'openIncidents', header: c.colIncidents, defaultHidden: false, value: r => r.openIncidents, cell: r => r.openIncidents === null ? <span data-state="WITHHELD">{c.withheld}</span> : count(r.openIncidents, 'warning') },
  ], [c, language])
  const rows = useMemo<OverviewRow[]>(() => (data?.items ?? []).map(r => ({ ...r, id: r.vesselId })), [data])
  return <>
    {withheld && <p role="note" data-state="WITHHELD">{c.incidentsWithheld}</p>}
    {data && data.coverage.length > 0 && <p role="note" data-state="truncated">{c.vesselLimit}</p>}
    <OperationGrid id="cyber-resilience" label={c.gridOverview} language={language} rows={rows} vessels={data?.vessels ?? []} columns={columns}
      rowLabel={r => `${r.vesselCode} ${word(c, 'st_' + r.status)}`} truncated={false} loading={!data} emptyText={c.noVessels}
      onOpen={r => go(vesselScreen(r.vesselId))} onNew={null} onRetry={onRetry}/>
  </>
}

function TestsGrid({ c, language, data, go, onRetry }: { c: Copy; language: Locale; data: FleetRestorePage | null; go: (href: string) => void; onRetry: () => void }) {
  const columns = useMemo<GridColumn<FleetRestoreTest>[]>(() => [
    { key: 'asset', header: c.colAsset, value: r => r.assetCode ?? r.assetId, sortable: true,
      cell: r => r.assetCode ? <bdi>{r.assetCode}{r.assetName ? ` · ${r.assetName}` : ''}</bdi> : <span data-state="WITHHELD">{c.systemUnavailable}</span> },
    { key: 'outcome', header: c.colOutcome, value: r => r.outcome, cell: r => <OutcomeBadge c={c} outcome={r.outcome}/>, sortable: true,
      filter: { kind: 'select', options: restoreOutcomes.map(o => ({ value: o, label: word(c, 'outcome_' + o) })) } },
    { key: 'state', header: c.colState, value: r => r.state, cell: r => word(c, 'state_' + r.state), sortable: true,
      filter: { kind: 'select', options: restoreStates.map(s => ({ value: s, label: word(c, 'state_' + s) })) } },
    { key: 'recovery', header: c.colRecovery, value: r => r.recoveryMinutes, cell: r => measured(c, r.recoveryMinutes, r.targetRecoveryMinutes), sortable: true },
    { key: 'dataLoss', header: c.colDataLoss, value: r => r.dataLossMinutes, cell: r => measured(c, r.dataLossMinutes, r.targetDataLossMinutes), sortable: true },
    { key: 'completedAt', header: c.colCompleted, value: r => r.completedAt, cell: r => <DateTimeText value={r.completedAt} language={language}/>, sortable: true },
    { key: 'dueAt', header: c.colDue, value: r => r.dueAt, sortable: true,
      cell: r => <><DateTimeText value={r.dueAt} language={language} day empty="—"/>{r.overdue && <> <span data-slot="badge" data-tone="warning" data-state="OVERDUE">{c.overdue}</span></>}</> },
    { key: 'newest', header: c.colNewestTest, value: r => r.newest ? 'yes' : 'no', cell: r => r.newest ? c.yes : c.no,
      filter: { kind: 'select', options: [{ value: 'yes', label: c.yes }, { value: 'no', label: c.no }] } },
    { key: 'recordedAt', header: c.colRecorded, value: r => r.recordedAt, cell: r => <DateTimeText value={r.recordedAt} language={language}/>, sortable: true },
  ], [c, language])
  const cut = !!data && (data.truncated || data.total > data.items.length)
  return <>
    {cut && <p role="note" data-state="truncated">{fill(c.testsTruncated, { n: data!.items.length, total: data!.total })}</p>}
    {data && data.coverage.length > 0 && <p role="note" data-state="truncated">{c.vesselLimit}</p>}
    <OperationGrid id="cyber-restore-tests" label={c.gridTests} language={language} rows={data?.items ?? []} vessels={data?.vessels ?? []} columns={columns}
      rowLabel={r => `${r.vesselCode} ${r.assetCode ?? ''}`} truncated={false} loading={!data} emptyText={data?.vessels.length ? c.noTests : c.noVessels}
      onOpen={r => go(vesselScreen(r.vesselId))} onNew={vesselId => go(formHref(vesselScreen(vesselId), 'restore-new'))} onRetry={onRetry}/>
  </>
}
