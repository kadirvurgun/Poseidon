import { useEffect, useMemo, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import type { GridColumn } from '../components/patterns'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOffline, usePageRoute } from './follow-up-view'
import { OperationGrid } from './OperationGrid'
import {
  emissionOutcomes, emissionRegimes, readEmissionFleet, readEmissionVessel,
  type EmissionFleet, type EmissionOutcome, type EmissionResult, type EmissionRow, type EmissionStatus, type EmissionVesselDetail, type ReasonNode,
} from './emission-applicability-api'

// RAD-012 (docs/analysis/rad-012-emission-applicability-20261214.md): Uyum › Mevzuat › Emisyon mevzuatı uygulanabilirliği. Grid first:
// every vessel in the reader's scope × FuelEU Maritime / EU ETS / EU MRV / IMO DCS / IMO CII with regime, outcome, kind and review filters;
// a row opens the vessel's inputs and reason trees. Read-only. A regime is a DRAFT candidate ("aday/bilgi") unless the tenant's rule is
// IN_FORCE through RAD-015, and only then can it be a mandatory control. Unknown and candidate badges are never the success tone;
// nothing here computes an emission or a cost.
const copy = localizedCopy('EmissionApplicabilityWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/emission-applicability'
type Route = { vessel: string | null; invalid: boolean }
const gridKey = (k: string) => ['q', 'sort', 'dir', 'page', 'pageSize'].includes(k) || k.startsWith('f.')
export function readEmissionRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/emission-applicability(?:\/([^/]+))?\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const vessel = match?.[1]?.toLowerCase() ?? null
  const invalid = !match || vessel !== null && !isGuid(vessel) || [...params.keys()].some(k => vessel !== null || !gridKey(k))
  return invalid ? { vessel: null, invalid: true } : { vessel, invalid: false }
}
const inside = /^\/app\/emission-applicability(?:\/|$|\?)/

const word = (c: Copy, key: string) => (c as Record<string, string>)[key] ?? key
const outcomeTone: Record<EmissionOutcome, string> = { APPLIES: 'info', DOES_NOT_APPLY: 'neutral', UNKNOWN: 'unknown' }
export function OutcomeBadge({ c, outcome }: { c: Copy; outcome: EmissionOutcome }) {
  return <span data-slot="badge" data-outcome={outcome} data-tone={outcomeTone[outcome]}>{word(c, 'outcome_' + outcome)}</span>
}
export function StatusBadge({ c, status }: { c: Copy; status: EmissionStatus }) {
  return <span data-slot="badge" data-status={status} data-tone={status === 'IN_FORCE' ? 'info' : 'neutral'}>{word(c, 'status_' + status)}</span>
}
const regimeName = (c: Copy, code: string) => word(c, 'regime_' + code)
const fieldName = (c: Copy, field: string) => ({ 'context.mode': c.fieldMode, 'vessel.type': c.fieldType, 'vessel.gt': c.fieldGt, 'voyage.euPortCall': c.fieldEuPortCall } as Record<string, string>)[field] ?? field
const fields = (c: Copy, list: readonly string[]) => list.length ? list.map(f => fieldName(c, f)).join(', ') : '—'

export function EmissionApplicabilityWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = copy[language], [route, go] = usePageRoute(inside, readEmissionRoute), offline = useOffline()
  const [user, setUser] = useState<Session | null>(null), [attempt, setAttempt] = useState(0)
  const [fleet, setFleet] = useState<(EmissionFleet & { truncated: boolean }) | null>(null), [detail, setDetail] = useState<EmissionVesselDetail | null>(null)
  // A failure belongs to the read that produced it (route + attempt); another address or a retry never shows it.
  const [failure, setFailure] = useState<{ key: string; error: ApiError } | null>(null)
  const readKey = `${route.vessel ?? ''}#${attempt}`, failed = failure?.key === readKey ? failure.error : null
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    if (route.invalid) return
    const controller = new AbortController(), signal = controller.signal, key = `${route.vessel ?? ''}#${attempt}`
    const read = route.vessel ? readEmissionVessel(route.vessel, signal).then(d => { if (!signal.aborted) setDetail(d) })
      : readEmissionFleet(signal).then(f => { if (!signal.aborted) setFleet(f) })
    read.catch(error => { if (!signal.aborted) setFailure({ key, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [route.invalid, route.vessel, attempt])
  const retry = () => setAttempt(n => n + 1)
  // The data of another vessel is never shown while the chosen one is read.
  const shown = route.vessel && detail?.vessel.id === route.vessel ? detail : null
  const failureMessage = failed && <StateMessage kind={failed.status === 0 && offline ? 'offline' : failed.status === 403 ? 'denied' : failed.status === 404 ? 'not-found' : 'error'}
    title={failed.status === 0 && offline ? c.offline : failed.status === 403 ? c.forbidden : failed.status === 404 ? c.notFound : c.loadError}
    actions={failed.status === 403 || failed.status === 404 ? undefined : <Button variant="outline" onClick={retry}>{c.retry}</Button>}/>
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="emission-applicability-main"/>
    <main id="emission-applicability-main" tabIndex={-1} className="ir-page" data-testid="emission-applicability">
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={c.intro}/>
      <p role="note" data-state="CANDIDATE">{c.candidateNotice}</p>
      {offline && !failed && <p role="status" data-state="OFFLINE">{c.offlineStale}</p>}
      {route.vessel && !route.invalid && <p><Button variant="link" onClick={() => go(base)}>{c.backToFleet}</Button></p>}
      {route.invalid ? <StateMessage kind="not-found" title={c.invalidAddress}/>
        : failureMessage ? failureMessage
        : route.vessel ? (shown ? <VesselDetail c={c} detail={shown}/> : <StateMessage kind="loading" title={c.loading}/>)
        : <FleetGrid c={c} language={language} fleet={fleet} go={go} onRetry={retry}/>}
      <p className="ir-note">{c.noComputed}</p>
    </main>
  </div>
}

function FleetGrid({ c, language, fleet, go, onRetry }: { c: Copy; language: Locale; fleet: (EmissionFleet & { truncated: boolean }) | null; go: (href: string) => void; onRetry: () => void }) {
  const columns = useMemo<GridColumn<EmissionRow>[]>(() => [
    { key: 'kind', header: c.colKind, value: r => r.kind, cell: r => r.kind === 'TUG' ? c.kindTug : c.kindShip,
      filter: { kind: 'select', options: [{ value: 'SHIP', label: c.kindShip }, { value: 'TUG', label: c.kindTug }] } },
    { key: 'regime', header: c.colRegime, value: r => r.regime, cell: r => regimeName(c, r.regime), sortable: true,
      filter: { kind: 'select', options: emissionRegimes.map(x => ({ value: x, label: regimeName(c, x) })) } },
    { key: 'outcome', header: c.colOutcome, value: r => r.outcome, cell: r => <OutcomeBadge c={c} outcome={r.outcome}/>, sortable: true,
      filter: { kind: 'select', options: emissionOutcomes.map(x => ({ value: x, label: word(c, 'outcome_' + x) })) } },
    { key: 'status', header: c.colStatus, value: r => r.status, cell: r => <StatusBadge c={c} status={r.status}/>,
      filter: { kind: 'select', options: [{ value: 'CANDIDATE', label: c.status_CANDIDATE }, { value: 'IN_FORCE', label: c.status_IN_FORCE }] } },
    { key: 'review', header: c.colReview, value: r => r.reviewRequired ? 'yes' : 'no', cell: r => r.reviewRequired ? <span data-slot="badge" data-tone="warning">{c.reviewRequired}</span> : c.reviewNotRequired,
      filter: { kind: 'select', options: [{ value: 'yes', label: c.reviewRequired }, { value: 'no', label: c.reviewNotRequired }] } },
    { key: 'mandatory', header: c.colMandatory, value: r => r.mandatoryControl ? 'yes' : 'no', cell: r => r.mandatoryControl ? c.mandatoryYes : c.mandatoryNo },
    { key: 'unknown', header: c.colUnknown, value: r => fields(c, r.unknownInputs) },
  ], [c])
  if (!fleet) return <OperationGrid id="emission-applicability" label={c.gridLabel} language={language} rows={[]} vessels={[]} columns={columns} rowLabel={() => ''}
    truncated={false} onOpen={() => undefined} onNew={null} loading emptyText={c.empty} error={null} onRetry={onRetry}/>
  return <>
    <p className="ir-note">{c.asOf}: <DateTimeText value={fleet.asOf}/></p>
    {fleet.truncated && <p role="note" data-state="truncated">{c.truncated}</p>}
    {fleet.regimes.filter(r => r.blockers.includes('SOURCE_CONFLICT')).map(r =>
      <p key={r.code} role="note" data-state="SOURCE_CONFLICT" data-regime={r.code}>{regimeName(c, r.code)}: {c.blocker_SOURCE_CONFLICT}</p>)}
    <OperationGrid id="emission-applicability" label={c.gridLabel} language={language} rows={fleet.items} vessels={fleet.vessels.map(v => ({ ...v, canWrite: false }))} columns={columns}
      rowLabel={r => `${r.vesselCode} ${regimeName(c, r.regime)}`} truncated={false} emptyText={fleet.vessels.length ? c.empty : c.noVessels}
      onOpen={r => go(`${base}/${r.vesselId}`)} onNew={null}/>
  </>
}

function inputValue(c: Copy, field: string, value: unknown) {
  if (value === null || value === undefined) return c.notRecorded
  if (field === 'context.mode') return value === 'TUG' ? c.kindTug : c.kindShip
  if (typeof value === 'boolean') return value ? c.yes : c.no
  return String(value)
}

function VesselDetail({ c, detail }: { c: Copy; detail: EmissionVesselDetail }) {
  return <section className="ir-panel" aria-label={`${detail.vessel.code} · ${detail.vessel.name}`}>
    <h2>{detail.vessel.code} · {detail.vessel.name} ({detail.vessel.kind === 'TUG' ? c.kindTug : c.kindShip})</h2>
    <p className="ir-note">{c.asOf}: <DateTimeText value={detail.asOf}/>{detail.profileRevision === null && <> · <strong data-state="UNKNOWN">{c.noProfile}</strong></>}</p>
    <h3>{c.inputs}</h3>
    <table className="ir-table"><thead><tr><th scope="col">{c.inputField}</th><th scope="col">{c.inputKnowledge}</th><th scope="col">{c.inputValue}</th><th scope="col">{c.inputProvenance}</th></tr></thead>
      <tbody>{detail.inputs.map(i => <tr key={i.field} data-field={i.field} data-knowledge={i.knowledge}>
        <td>{fieldName(c, i.field)}</td>
        <td><span data-slot="badge" data-tone={i.knowledge === 'Known' ? 'neutral' : 'unknown'}>{word(c, 'knowledge_' + i.knowledge)}</span></td>
        <td>{inputValue(c, i.field, i.value)}</td><td>{i.provenance}</td></tr>)}</tbody></table>
    <h3>{c.regimeResults}</h3>
    {detail.results.map(r => <RegimeCard key={r.regime} c={c} result={r}/>)}
  </section>
}

function RegimeCard({ c, result }: { c: Copy; result: EmissionResult }) {
  return <article className="ir-panel" data-regime={result.regime} aria-label={regimeName(c, result.regime)}>
    <h4>{regimeName(c, result.regime)} <OutcomeBadge c={c} outcome={result.outcome}/> <StatusBadge c={c} status={result.status}/>
      {result.reviewRequired && <> <span data-slot="badge" data-tone="warning">{c.reviewRequired}</span></>}</h4>
    <p>{c.colMandatory}: <strong>{result.mandatoryControl ? c.mandatoryYes : c.mandatoryNo}</strong></p>
    {result.unknownInputs.length > 0 && <p data-state="UNKNOWN">{c.unknownInputs}: {fields(c, result.unknownInputs)}</p>}
    {result.unverifiedInputs.length > 0 && <p data-state="UNVERIFIED">{c.unverifiedInputs}: {fields(c, result.unverifiedInputs)}</p>}
    <p>{c.blockers}: {result.blockers.map(b => word(c, 'blocker_' + b)).join(' · ') || '—'}</p>
    <details><summary>{c.criteria}</summary>
      <ul>{result.criteria.map((k, i) => <li key={i} data-verification={k.verification}>{fieldName(c, k.field)} {k.operator} {k.value === null ? '' : JSON.stringify(k.value)}
        {k.verification !== 'VERIFIED' && <> · <em>{c.criteriaUnverified}</em></>}</li>)}</ul>
      <p className="ir-note">{c.source}: {result.sourceId} — {result.sourceLocator} ({result.sourceVerificationStatus})</p>
    </details>
    <details><summary>{c.reasonTree}</summary><ReasonTree c={c} node={result.reason}/></details>
  </article>
}

function ReasonTree({ c, node }: { c: Copy; node: ReasonNode }) {
  return <ul className="technical-list"><li data-truth={node.truth}>
    <span data-slot="badge" data-tone={node.truth === 'Unknown' ? 'unknown' : 'neutral'}>{word(c, 'truth_' + node.truth)}</span>{' '}
    {node.field ? `${fieldName(c, node.field)} ${node.operator ?? ''}` : `${node.path} (${node.operator ?? ''})`}{node.truth === 'Unknown' && node.field ? ` — ${word(c, 'reason_' + node.reason)}` : ''}
    {node.children.map((child, i) => <ReasonTree key={i} c={c} node={child}/>)}
  </li></ul>
}
