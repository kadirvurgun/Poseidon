import { cloneElement, useCallback, useEffect, useMemo, useState, type ReactElement } from 'react'
import { formatInstant } from '../lib/datetime'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { TriangleAlert } from 'lucide-react'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterpriseActions } from './EnterprisePatterns'
import { ListHeader } from './ListHeader'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { businessProblemMessage, fieldCodeMessage } from './request-problem'
import { answers, emptyControl, emptyHazard, emptyPermit, emptySimopsReview, exactSimopsMatches, hazardsFromRisk, parseReading, permitApi, permitFieldErrors, permitPath, permitScreens, permitStates, reasonSteps, simopsPath, teamRoles,
  decodePermit, type Permit, type PermitListItem, type PermitCheck, type PermitContent, type PermitEquipment, type PermitOptions, type PermitPage, type PermitScreen, type PermitStep, type SimopsReview,
  type SimopsReviewContent } from './permit-api'
import { failureKind, freezeRiskCommand, sendAssessmentCommand } from './risk-api'
import './risk-workspace.css'
import './permit-to-work.css'
import { RangeMeter, ReadingState, readingState } from '../components/manage'
import { FieldError, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, StepProgress, fieldErrorItems, fixFieldsText, patternText, useFailureCount, useFormAttempt, type FieldSize, type GridColumn, type RecordFact } from '../components/patterns'
import { navigateTo } from './app-navigation';
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { FormField, useNoticeFocus, useSavedSteps } from './FormField'
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { OperationGrid, operationCopy, type OperationVessel } from './OperationGrid'
import { isListKey, listStateNow, readListState, writeListState, type ListState } from './operation-record-route'
import { RecordHead } from './OperationRecordView'
import { PermitToWorkOfflinePanel, permitOfflineCopy, permitOfflineFailure } from './PermitToWorkOfflinePanel'
import { permitQueuedDraft, type PermitToWorkOfflineApplication, type PermitPending } from './permit-to-work-offline'

// PTW (50.01 Rev3 paragraphs 20, 152, 468-668, 856, 888, N19-N39, PF01-PF05). Seven screens over one permit record: register (KayitListe),
// application (KayitForm), hazards and controls, isolation points, gas test (TabletGaz), approval (KararKapisi) and close-out.
// The server decides every state, every gate row and every allowed step. Information only in the ISM/SOLAS context: no legal permit authority,
// no automatic approval or activation, and UNKNOWN is never shown as ready.
const copy = localizedCopy('PermitToWork_tsx_copy')
type Copy = (typeof copy)[Locale]
const sid = (screen: string) => screen.replace(/-/g, '_')
const say = (t: Copy, key: string, fallback?: string): string => (t as Record<string, string>)[key] ?? fallback ?? (t as Record<string, string>).unknownCode

export type PermitRoute = { screen: PermitScreen; vessel: string | null; permit: string | null; workType: string | null; stage: string | null; invalid: boolean; remove?: boolean } & ListState
export function readPermitRoute(location: { pathname: string; search: string }): PermitRoute {
  const match = /^\/app\/(ptw-[a-z-]+)\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const screen = (match && (permitScreens as readonly string[]).includes(match[1]) ? match[1] : 'ptw-center') as PermitScreen
  const allowed = screen === 'ptw-center' ? ['vessel', 'workType', 'stage', 'permit', 'remove'] : ['vessel', 'permit']
  const vessel = params.get('vessel')?.toLowerCase() ?? null, permit = params.get('permit')?.toLowerCase() ?? null
  const workType = params.get('workType'), stage = params.get('stage'), remove = params.get('remove'), list = params.get('list')
  const invalid = !match || [...params.keys()].some(k => !allowed.includes(k) && !isListKey(k) || params.getAll(k).length > 1) || vessel !== null && !isGuid(vessel) || permit !== null && (!isGuid(permit) || vessel === null) ||
    workType !== null && !/^[A-Z0-9][A-Z0-9_-]{0,39}$/.test(workType) || stage !== null && !/^[A-Z_]{1,20}$/.test(stage) ||
    remove !== null && (remove !== '1' || permit === null) || list !== null && (list !== 'all' || permit === null)
  return invalid ? { screen, vessel: null, permit: null, workType: null, stage: null, invalid } : { screen, vessel, permit, workType, stage, invalid, ...(remove ? { remove: true } : {}), ...readListState(params) }
}
export const permitHref = (screen: PermitScreen, vessel: string | null, permit?: string | null, extra: Record<string, string | null> = {}, list: ListState = {}) => {
  const q = new URLSearchParams()
  if (vessel) q.set('vessel', vessel)
  if (permit) q.set('permit', permit)
  for (const [k, v] of Object.entries(extra)) if (v) q.set(k, v)
  writeListState(q, list)
  const s = q.toString(); return `/app/${screen}${s ? `?${s}` : ''}`
}

// Tone of a state: a human record is never green; VALID is the only success tone and UNKNOWN keeps its own dashed look.
export const authorizationTone = (a: string): BadgeTone => a === 'VALID' ? 'success' : a === 'SUSPENDED' || a === 'EXPIRED' ? 'danger' : a === 'REVIEW_REQUIRED' ? 'warning' : a === 'UNCONFIRMED' ? 'unknown' : 'neutral'
export const checkTone = (s: string): BadgeTone => s === 'OK' ? 'success' : s === 'BLOCKED' ? 'danger' : s === 'MISSING' ? 'warning' : 'unknown'
const resultTone = (r: string): BadgeTone => r === 'WITHIN' ? 'success' : r === 'OUTSIDE' || r === 'CALIBRATION_EXPIRED' ? 'danger' : 'unknown'
// OFF-05: a reading captured offline is never gate evidence, so it never takes the success tone (an OUTSIDE one still warns).
export const gasReadingTone = (r: { result: string; capturedOffline: boolean }): BadgeTone => r.capturedOffline && resultTone(r.result) === 'success' ? 'unknown' : resultTone(r.result)

type Loaded = { user: Session; page?: PermitPage; options?: PermitOptions; permit?: Permit }
type Issue = { kind: ReturnType<typeof failureKind> | null; code: string | null; missing: string[] }
const noIssue: Issue = { kind: null, code: null, missing: [] }

export function PermitToWorkWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readPermitRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readPermitRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const go = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/ptw-[a-z-]+(?:\?|$)/.test(target)) leaveThen(() => { window.history.pushState(null, '', target); setRoute(readPermitRoute(window.location)) })
    else navigateTo(target)
  }, [])
  return <Surface route={route} language={language} onLanguage={setLanguage} go={go}/>
}

function Surface({ route, language, onLanguage, go }: { route: PermitRoute; language: Locale; onLanguage: (l: Locale) => void; go: (href: string) => void }) {
  const t = copy[language], { screen, vessel, permit, invalid } = route
  const title = say(t, 'screen_' + sid(screen))
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [issue, setIssue] = useState<Issue>(noIssue), [busy, setBusy] = useState(false), [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      // The register lists every vessel in scope; a record screen without a permit lists the permits to choose from, a permit on the register is its record page.
      const page = !permit ? await permitApi.list({ vesselId: vessel, workType: route.workType, stage: route.stage }, signal) : undefined
      const options = vessel && (screen !== 'ptw-center' || permit) ? await permitApi.options(vessel, signal) : undefined
      const record = vessel && permit ? await permitApi.read(vessel, permit, signal) : undefined
      return { user, page, options, permit: record }
    })().then(v => { if (!signal.aborted) { setFailed(null); setLoaded(v) } })
      .catch(e => { if (!signal.aborted) setFailed(e instanceof ApiError ? e : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [screen, vessel, permit, route.workType, route.stage, attempt, invalid])
  const reload = () => { setFailed(null); setIssue(noIssue); setAttempt(n => n + 1) }
  // OFF-05 (RAD-001-AC2): a device prepared online keeps an encrypted queue of draft captures for this vessel.
  const [offlineApp, setOfflineApp] = useState<PermitToWorkOfflineApplication | null>(null), [offlineRows, setOfflineRows] = useState<PermitPending[]>([])
  const [offlineNotice, setOfflineNotice] = useState<string | null>(null)
  useEffect(() => () => offlineApp?.close(), [offlineApp])
  // A device enrollment is per vessel: another vessel in the route shows no queue and captures nothing.
  const vesselApp = offlineApp?.context.vesselId === vessel ? offlineApp : null, vesselRows = vesselApp ? offlineRows : []
  const record = loaded?.permit?.id === permit ? loaded?.permit : undefined
  const capture = offline && !!vesselApp && vesselApp.active()
  // QA OFF-06 #8 (analogue of OFF-06 #1): offline, the draft fields of a permit with a content change queued on this device open
  // from that queued content (labelled), never from the server copy; a save then chains on it with its digest.
  const queued = capture && record ? permitQueuedDraft(vesselRows, record.id, record.version) : undefined
  const shown = record && queued?.capture.content ? { ...record, content: queued.capture.content } : record
  // Offline: only the draft captures go to the device queue; every other command stays online (the caller disables it).
  const captureOffline = async (method: 'POST' | 'PUT', suffix: string, body: unknown, resource: 'permit' | 'simops') => {
    const app = vesselApp!, b = body as Record<string, unknown>, base = record ? { id: record.id, version: record.version, revision: record.revision } : null
    if (resource === 'permit' && method === 'POST' && suffix === '' && !record) await app.captureCreate(String(b.permitNo), b.content as PermitContent)
    else if (resource === 'permit' && base && method === 'PUT' && suffix === `/${base.id}/draft`) await app.captureEdit(base, b.content as PermitContent, queued?.commandId)
    else if (resource === 'permit' && base && method === 'POST' && suffix === `/${base.id}/gas-readings`) await app.captureGas(base, { id: String(b.id), measuredAt: String(b.measuredAt),
      location: String(b.location), o2: b.o2 as number | null, lel: b.lel as number | null, h2s: b.h2s as number | null, co: b.co as number | null, device: String(b.device), calibrationDueOn: (b.calibrationDueOn as string | null) ?? null })
    else if (resource === 'permit' && base && method === 'POST' && suffix === `/${base.id}/isolations` && b.action === 'ADD') await app.captureIsolation(base, { pointId: String(b.pointId),
      description: String(b.description), method: String(b.method), assetId: (b.assetId as string | null) ?? null })
    else throw new Error('online_only')
    setOfflineRows(await app.captures())
  }

  // One command at a time; a new key per attempt. A refusal names its fields and gate rows; the outcome is read again from the server.
  const send = async (method: 'POST' | 'PUT', suffix: string, body: unknown, next?: PermitScreen, resource: 'permit' | 'simops' = 'permit') => {
    if (!loaded?.user.csrfToken || !vessel || busy) return
    if (offline) {
      if (!capture) return
      setBusy(true); setIssue(noIssue); setOfflineNotice(null)
      try { await captureOffline(method, suffix, body, resource); releaseLeaveGuards(); setOfflineNotice(permitOfflineCopy[language].savedLocally) }
      catch (e) { setOfflineNotice(permitOfflineFailure(permitOfflineCopy[language], e)) }
      finally { setBusy(false) }
      return
    }
    setBusy(true); setIssue(noIssue)
    try {
      // SIMOPS review commands have their own resource and answer with the subject permit, like every permit command.
      const path = resource === 'simops' ? simopsPath(vessel, suffix) : permitPath(vessel, suffix)
      const saved = decodePermit(await sendAssessmentCommand(freezeRiskCommand(method, path, body, vessel), loaded.user.csrfToken, new AbortController().signal), vessel)
      setLoaded(current => current ? { ...current, permit: saved } : current); releaseLeaveGuards()
      go(permitHref(next ?? (screen === 'ptw-center' ? 'ptw-application' : screen), vessel, saved.id)); setAttempt(n => n + 1)
    } catch (e) {
      setIssue({ kind: failureKind(e), code: e instanceof ApiError ? e.code : null, missing: e instanceof ApiError ? Object.keys(e.errors ?? {}) : [] })
    } finally { setBusy(false) }
  }
  // A refusal takes the focus; the application form shows its own list of fields instead.
  const notice = useNoticeFocus(issue.kind && !(screen === 'ptw-application' && issue.missing.some(m => applicationFields.includes(m))) ? issue : null)
  // Workflow steps never run offline; draft fields stay editable offline only on a prepared device.
  const disabled = busy || offline, draftDisabled = busy || offline && !capture

  // DESIGN-D2: the shared shell wrapper (layout + U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={vessel} language={language} onLanguageChange={onLanguage} onNavigate={go} title={title} mainId="ptw-main"/>
    <main id="ptw-main" tabIndex={-1} className="risk-workspace ptw-workspace" data-testid="permit-to-work" data-screen={screen}>
      <ListHeader language={language} title={title} description={<span className="risk-gate-notice">{t.notice}</span>} note="permit" onRefresh={!permit ? reload : undefined} refreshDisabled={disabled}/>
      {(screen !== 'ptw-center' || permit) && <StepNav t={t} screen={screen} vessel={vessel} permit={permit} record={record} go={go}/>}
      {offline && <StateMessage kind="offline" title={t.offline}>{capture ? t.offlineDraftText : t.offlineText}</StateMessage>}
      {offlineNotice && <StateMessage kind="info" title={offlineNotice} data-testid="ptw-offline-notice"/>}
      {queued && <StateMessage kind="info" data-testid="ptw-editor-queued"
        title={permitOfflineCopy[language].editorFromQueue.replace('{{time}}', formatInstant(new Date(queued.capture.capturedAt), { locale: language }))}/>}
      <div ref={notice} tabIndex={-1}>{issue.kind && <IssueMessage t={t} issue={issue} onReload={() => leaveThen(reload)}/>}</div>
      {invalid ? <StateMessage kind="not-found" title={t.invalidRoute} actions={<Button variant="outline" onClick={() => go('/app/ptw-center')}>{t.openRegister}</Button>}/>
        : failed ? <StateMessage kind={failed.status === 403 ? 'denied' : failed.status === 0 ? 'offline' : 'error'} title={failed.status === 403 ? t.forbidden : failed.status === 404 ? t.notFound : t.error}
            actions={<Button variant="outline" onClick={reload}>{t.retry}</Button>} supportCode={failed.code}/>
        : !loaded ? <StateMessage kind="loading" title={t.loading}/>
        : !permit && !(screen === 'ptw-application' && vessel) ? !loaded.page ? <StateMessage kind="loading" title={t.loading}/> : <Register t={t} language={language} route={route} page={loaded.page} go={go} offline={offline}/>
        : !permit ? !loaded.options ? <StateMessage kind="loading" title={t.loading}/>
            : <ApplicationForm key={`new:${vessel}`} t={t} options={loaded.options} record={null} disabled={disabled || !loaded.options.canWrite} draftDisabled={draftDisabled || !loaded.options.canWrite} offline={offline} issue={issue} send={send} vessel={vessel} go={go}/>
        : !shown || !loaded.options ? <StateMessage kind="loading" title={t.loading}/>
        : screen === 'ptw-center' ? <PermitRecordView t={t} language={language} route={route} record={shown} options={loaded.options} disabled={disabled} send={send} go={go}/>
        : <PermitScreenView key={queued?.commandId ?? 'server'} t={t} language={language} screen={screen} record={shown} options={loaded.options} disabled={disabled} draftDisabled={draftDisabled} offline={offline} issue={issue} send={send} go={go}/>}
      {vessel && !invalid && screen !== 'ptw-center' && loaded?.options && (loaded.options.offlineDraft === 'CONFIGURED_UNVERIFIED' || vesselApp) &&
        <PermitToWorkOfflinePanel vessel={vessel} language={language} online={!offline} app={vesselApp} rows={vesselRows} onApp={setOfflineApp} onRows={setOfflineRows}
          labels={Object.fromEntries([...(loaded.page?.items ?? []).map(i => [i.id, i.permitNo]), ...(record ? [[record.id, record.permitNo]] : [])])} onSynced={() => setAttempt(n => n + 1)}/>}
    </main>
  </div>
}

function IssueMessage({ t, issue, onReload }: { t: Copy; issue: Issue; onReload: () => void }) {
  // B1: a new permit on a retired vessel is refused (409 vessel_retired); the shared problem wording names that, not a generic error.
  const title = issue.code === 'vessel_retired' ? businessProblemMessage(issue.code) : issue.code ? say(t, 'e_' + issue.code, t.error) : t.error
  return <StateMessage kind={issue.kind === 'offline' ? 'offline' : issue.kind === 'incomplete' ? 'warning' : 'error'} title={title}
    actions={issue.kind === 'conflict' || issue.kind === 'stale' ? <Button variant="outline" onClick={onReload}>{t.reload}</Button> : undefined}>
    {issue.missing.length > 0 && <ul className="ptw-reasons" data-testid="refusal-reasons">{issue.missing.map(m => <li key={m}>{say(t, 'r_' + m, say(t, 'f_' + m))}</li>)}</ul>}
  </StateMessage>
}

// Adım göstergesi: the six record screens of one permit, the current stage marked.
const flow: PermitScreen[] = ['ptw-application', 'ptw-hazard-controls', 'ptw-isolation', 'ptw-gas-check', 'ptw-approval', 'ptw-closeout']
const stageScreen: Record<string, PermitScreen> = { APPLICATION: 'ptw-application', HAZARDS: 'ptw-hazard-controls', ISOLATION: 'ptw-isolation', GAS: 'ptw-gas-check', APPROVAL: 'ptw-approval',
  ISSUED: 'ptw-approval', ACTIVE: 'ptw-closeout', SUSPENDED: 'ptw-closeout', HANDBACK: 'ptw-closeout', CLOSED: 'ptw-closeout', ENDED: 'ptw-closeout' }
// The step state comes from the record's server stage (a new application is at its first step); the open screen is marked
// separately. A suspended permit shows its close-out step as blocked; an unknown stage leaves every step unknown, never done.
function StepNav({ t, screen, vessel, permit, record, go }: { t: Copy; screen: PermitScreen; vessel: string | null; permit: string | null; record?: Permit; go: (h: string) => void }) {
  const at = record ? flow.indexOf(stageScreen[record.stage]) : permit ? -1 : 0
  const finished = record ? ['CLOSED', 'ENDED'].includes(record.stage) : false
  const steps = flow.map((s, i) => ({ key: s, label: say(t, 'tab_' + sid(s)), selected: s === screen, disabled: !vessel,
    state: at < 0 ? 'unknown' as const : record?.stage === 'SUSPENDED' && i === at ? 'blocked' as const : i < at || finished && i === at ? 'done' as const : i === at ? 'current' as const : 'todo' as const }))
  return <div className="ptw-steps">
    <Button variant="link" onClick={() => go(permitHref('ptw-center', vessel, null))}>{t.screen_ptw_center_short}</Button>
    <StepProgress label={t.steps} steps={steps} onSelect={s => go(permitHref(s as PermitScreen, vessel, permit))}/>
  </div>
}

function StateBadges({ t, state, stage, authorization, expired }: { t: Copy; state: string; stage?: string; authorization: string; expired: boolean }) {
  return <span className="ptw-badges">
    <Badge tone="neutral" data-state={state}>{say(t, 'st_' + state)}</Badge>
    {stage && <Badge tone="info" data-stage={stage}>{say(t, 'sg_' + stage)}</Badge>}
    <Badge tone={authorizationTone(authorization)} data-authorization={authorization}>{say(t, 'au_' + authorization)}</Badge>
    {expired && <Badge tone="danger">{t.expired}</Badge>}
  </span>
}
/**
 * QA-042: a register row shows one status. The state of the permit, and in the same badge what limits it now (suspended, expired, not in force,
 * review needed); an overlap with other permits is a mark beside it with its words for screen readers and on hover. The record page keeps every badge.
 */
const quietAuthorizations = ['VALID', 'NONE', 'CLOSED']
export function ListStatus({ t, state, authorization, expired, simopsConflicts, simopsState }: { t: Copy; state: string; authorization: string; expired: boolean; simopsConflicts: number; simopsState: string }) {
  const limit = expired ? t.expired : quietAuthorizations.includes(authorization) ? null : say(t, 'au_' + authorization)
  const tone: BadgeTone = expired ? 'danger' : limit ? authorizationTone(authorization) : 'neutral'
  const overlap = simopsConflicts === 0 && simopsState === 'OK' ? null : simopsConflicts > 0 ? t.simopsWarning.replace('{{count}}', String(simopsConflicts)) : say(t, 'c_simops')
  return <span className="ptw-badges">
    <Badge tone={tone} data-state={state} data-authorization={authorization}>{say(t, 'st_' + state)}{limit && <> · {limit}</>}</Badge>
    {overlap && <span className="ptw-overlap" data-simops={simopsState} title={overlap}><TriangleAlert aria-hidden="true" size={14}/><span className="sr-only">{overlap}</span></span>}
  </span>
}
export const listStatusText = (t: Copy, r: { state: string; authorization: string; expired: boolean }) =>
  [say(t, 'st_' + r.state), r.expired ? t.expired : quietAuthorizations.includes(r.authorization) ? null : say(t, 'au_' + r.authorization)].filter(Boolean).join(' · ')
const when = (language: Locale, iso: string | null | undefined, t: Copy) => iso ? formatInstant(new Date(iso), { locale: language }) : t.notSet

// ---- ptw-center: register (KayitListe) -------------------------------------------------------------
// UX-OPS-GRID: the permits of every vessel in scope, or of the chosen one, in the standard grid. A row opens its record page on the register, or
// the chosen step on a step screen. Edit and cancel are offered only where the server says so: an approved, active or ended permit is locked.
function Register({ t, language, route, page, go, offline }: { t: Copy; language: Locale; route: PermitRoute; page: PermitPage; go: (h: string) => void; offline: boolean }) {
  const { screen, vessel } = route, center = screen === 'ptw-center', picked = { workType: route.workType, stage: route.stage }
  const filter = (patch: Record<string, string | null>) => go(permitHref(screen, vessel, null, { ...picked, ...patch }))
  const openRecord = (row: PermitListItem, remove = false) => go(permitHref(center || remove ? 'ptw-center' : screen, row.vesselId, row.id, center ? { ...picked, remove: remove ? '1' : null } : remove ? { remove: '1' } : {}, center ? listStateNow(vessel) : {}))
  const columns = useMemo<GridColumn<PermitListItem>[]>(() => {
    const workTypeName = (code: string | null) => code === null ? t.notSet : page.workTypes.find(w => w.code === code)?.label ?? code
    const words = (prefix: string, values: readonly string[]) => values.map(value => ({ value, label: say(t, prefix + value) }))
    return [
      { key: 'permitNo', keep: true, header: t.colPermit, value: r => r.permitNo, cell: r => <bdi>{r.permitNo}</bdi>, sortable: true },
      { key: 'title', keep: true, header: t.title, value: r => r.title ?? '', cell: r => r.title ?? t.notSet, sortable: true },
      { key: 'workType', header: t.workType, value: r => workTypeName(r.workType), sortable: true, filter: { kind: 'text' } },
      { key: 'plannedFrom', header: t.plannedFrom, value: r => r.plannedFrom ?? '', cell: r => when(language, r.plannedFrom, t), sortable: true },
      { key: 'plannedTo', header: t.plannedTo, value: r => r.plannedTo ?? '', cell: r => when(language, r.plannedTo, t), sortable: true },
      { key: 'stage', keep: true, header: t.stage, value: r => r.stage, text: r => say(t, 'sg_' + r.stage), cell: r => <span data-stage={r.stage}>{say(t, 'sg_' + r.stage)}</span>, sortable: true },
      { key: 'state', keep: true, header: t.colStatus, value: r => r.state, text: r => listStatusText(t, r), sortable: true, filter: { kind: 'select', options: words('st_', permitStates) },
        cell: r => <ListStatus t={t} state={r.state} authorization={r.authorization} expired={r.expired} simopsConflicts={r.simopsConflicts} simopsState={r.simopsState}/> }]
  }, [t, language, page.workTypes])
  const vessels: OperationVessel[] = page.vessels.filter(v => vessel === null || v.id === vessel)
  // A company rule that is not approved makes the gate unknown: it is said in one line above the list, never left out.
  const rules = [...page.coverage.includes('WorkTypeRuleNotApproved') ? [t.workTypeRuleMissing] : [], ...page.coverage.includes('GasLimitsRuleNotApproved') ? [t.gasRuleMissing] : []]
  const toAll = <Button variant="link" onClick={() => go(permitHref(screen, null, null, center ? picked : {}))}>{operationCopy(language).backToAll}</Button>
  const filters = center && <div className="grid-filters" role="group" aria-label={t.filters}>
      <label>{t.workType}<select value={route.workType ?? ''} onChange={e => filter({ workType: e.target.value || null })}><option value="">{t.all}</option>
        {page.workTypes.map(w => <option key={w.code} value={w.code}>{w.label}</option>)}</select></label>
      <label>{t.stage}<select value={route.stage ?? ''} onChange={e => filter({ stage: e.target.value || null })}><option value="">{t.all}</option>
        {page.stages.map(s => <option key={s} value={s}>{say(t, 'sg_' + s)}</option>)}</select></label>
    </div>
  return <>
    {(rules.length > 0 || vessel) && <div className="list-header__context">{rules.length > 0 && <p role="note" data-state="unknown">{rules.map(rule => <span key={rule}><strong>{rule}</strong> </span>)}<span>{t.ruleHint}</span></p>}{vessel && toAll}</div>}
    {page.coverage.includes('PermitSourceLimitExceeded') && <StateMessage kind="warning" title={t.limitExceeded}/>}
    {!center && <p>{t.choosePermit}</p>}
    <section aria-label={t.register} data-record-grid="permits">
      <OperationGrid key={vessel} id="ptw-center" label={t.register} language={language} rows={page.items} vessels={vessels} columns={columns} rowLabel={r => `${r.permitNo} · ${r.vesselCode}`} truncated={page.hasMore} emptyText={t.empty} toolbar={filters || undefined}
        onOpen={r => openRecord(r)} onNew={offline ? null : v => go(permitHref('ptw-application', v))} onVessel={vessel === null ? v => go(permitHref(screen, v, null, center ? picked : {})) : undefined}
        extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => go(permitHref('ptw-application', r.vesselId, r.id)) },
          { key: 'cancel', kind: 'delete', selection: 'one', label: t.s_CANCEL, hidden: r => !r.canCancel, run: ([r]) => openRecord(r, true) }]}/>
    </section>
  </>
}

// The record page of a permit: what was entered, to read, with its state and history. The steps stay on their own screens.
function PermitRecordView({ t, language, route, record, options, disabled, send, go }: { t: Copy; language: Locale; route: PermitRoute; record: Permit; options: PermitOptions; disabled: boolean; send: Send; go: (h: string) => void }) {
  const [reason, setReason] = useState(''), c = record.content, picked = { workType: route.workType, stage: route.stage }
  const back = permitHref('ptw-center', route.all ? null : record.vesselId, null, picked, { grid: route.grid }), self = (remove: boolean) => permitHref('ptw-center', record.vesselId, record.id, { ...picked, remove: remove ? '1' : null }, { grid: route.grid, all: route.all })
  const canCancel = record.actions.includes('CANCEL') && openStates.includes(record.state), text = (v: string | null) => v ?? t.notSet, answer = (v: string | null) => v ? say(t, 'a_' + v) : t.notAnswered
  const risk = record.risk, team = teamRoles.map(role => [role, c.team.filter(x => x.role === role)] as const).filter(([, rows]) => rows.length > 0)
  const facts: RecordFact[] = ([[t.workType, c.workType === null ? t.notSet : options.workTypes.find(w => w.code === c.workType)?.label ?? c.workType], [t.location, text(c.location)], [t.equipment, text(c.equipment)],
    [t.plannedFrom, when(language, c.plannedFrom, t)], [t.plannedTo, when(language, c.plannedTo, t)],
    [t.riskAssessment, risk ? `${risk.assessmentNo} · ${risk.title ?? t.notSet}` : c.riskAssessmentId ? t.riskNotReadable : t.notSet], [t.isolationRequired, answer(c.isolationRequired)], [t.gasRequired, answer(c.gasTestRequired)]] as [string, string][]).map(([name, value]) => ({ label: name, value, rowStart: name === t.plannedFrom || name === t.isolationRequired }))
  const people: RecordFact[] = team.map(([role, rows]) => ({ label: say(t, 'tr_' + role), value: rows.length, size: 'short' }))
  return <div className="ptw-record" data-record={record.id}>
    <RecordHead language={language} nav={{ back, go }} title={<><bdi>{record.permitNo}</bdi> · {c.title ?? t.notSet}</>} badges={<StateBadges t={t} state={record.state} stage={record.stage} authorization={record.authorization} expired={record.expired}/>}
      edit={record.canEdit ? () => go(permitHref('ptw-application', record.vesselId, record.id)) : null} remove={canCancel && !route.remove ? { label: t.s_CANCEL, run: () => go(self(true)) } : null}
      actions={<Button type="button" size="sm" variant="outline" onClick={() => go(permitHref(stageScreen[record.stage] ?? 'ptw-application', record.vesselId, record.id))}>{t.openStage}</Button>}/>
    {route.remove && canCancel && <section className="risk-panel form-sheet" aria-label={t.s_CANCEL}><h3>{t.s_CANCEL}</h3><div className="form-grid"><Reason t={t} value={reason} onChange={setReason} disabled={disabled} required/></div>
      <RecordFormActions label={t.s_CANCEL} start={<Cancel onClick={() => go(self(false))}/>} submit={<StepButton t={t} record={record} step="CANCEL" reason={reason} disabled={disabled} send={send} next="ptw-center"/>}/></section>}
    <section className="risk-panel record-plain" aria-label={t.tab_ptw_application}>
      {record.authorizationReasons.length > 0 && <p className="risk-note">{t.authorizationWhy}: {record.authorizationReasons.map(r => say(t, 'r_' + r)).join(' · ')}</p>}
      <p className="risk-note">{record.vesselCode} · {record.vesselName} · {t.revision} {record.revision} · {when(language, record.savedAt, t)}{record.provenance === 'SyntheticUnverified' && <> · {t.fictional}</>}</p>
      {record.simops.conflicts.length > 0 && !record.simops.reviewed && <StateMessage kind="warning" data-testid="simops-head" title={record.simops.stale ? t.simopsStale : t.simopsWarning.replace('{{count}}', String(record.simops.conflicts.length))}
        actions={<Button variant="outline" onClick={() => go(permitHref('ptw-approval', record.vesselId, record.id))}>{t.simopsOpen}</Button>}>{t.simopsHint}</StateMessage>}
      <RecordFacts groups={[{ title: patternText('details'), items: [...facts.slice(0, 3), { label: t.workScope, value: text(c.workScope), size: 'full' }, ...facts.slice(3)] }, ...people.length ? [{ title: t.team, items: people }] : []]}/>
    </section>
    <section className="risk-panel" aria-label={t.tab_ptw_hazard_controls}><h3>{t.tab_ptw_hazard_controls}</h3>{c.hazards.length === 0 ? <p>{t.noHazards}</p>
      : <ul className="risk-list">{c.hazards.map(h => <li key={h.id}>{h.description}{h.controls.length > 0 && <ul>{h.controls.map(k => <li key={k.id}>{k.description} · {answer(k.confirmation)}</li>)}</ul>}</li>)}</ul>}</section>
    <History t={t} language={language} record={record}/>
  </div>
}
// Open before its approval; from the approval on a permit leaves force only in its own steps.
const openStates: readonly string[] = ['DRAFT', 'RETURNED', 'SUBMITTED']

type Send = (method: 'POST' | 'PUT', suffix: string, body: unknown, next?: PermitScreen, resource?: 'permit' | 'simops') => Promise<void>
// disabled: workflow steps (never offline); draftDisabled: draft fields, gas reading and a new isolation point (offline on a prepared device).
type ViewProps = { t: Copy; language: Locale; record: Permit; options: PermitOptions; disabled: boolean; draftDisabled: boolean; offline: boolean; issue: Issue; send: Send; go: (h: string) => void }

function PermitScreenView(props: ViewProps & { screen: PermitScreen }) {
  const { t, language, record, screen } = props
  return <div className="ptw-record">
    <section className="risk-panel ptw-head" aria-label={record.permitNo}>
      <h2>{record.permitNo} · {record.content.title ?? t.notSet}</h2>
      <StateBadges t={t} state={record.state} stage={record.stage} authorization={record.authorization} expired={record.expired}/>
      {record.authorizationReasons.length > 0 && <p className="risk-note">{t.authorizationWhy}: {record.authorizationReasons.map(r => say(t, 'r_' + r)).join(' · ')}</p>}
      <p className="risk-note">{record.vesselCode} · {record.vesselName} · {t.revision} {record.revision} · {when(language, record.savedAt, t)}{record.provenance === 'SyntheticUnverified' && <> · {t.fictional}</>}</p>
      {screen !== 'ptw-approval' && record.simops.conflicts.length > 0 && !record.simops.reviewed && <StateMessage kind="warning" data-testid="simops-head"
        title={record.simops.stale ? t.simopsStale : t.simopsWarning.replace('{{count}}', String(record.simops.conflicts.length))}
        actions={<Button variant="outline" onClick={() => props.go(permitHref('ptw-approval', record.vesselId, record.id))}>{t.simopsOpen}</Button>}/>}
      {screen !== 'ptw-approval' && record.simops.review && <SimopsSummary t={t} language={language} review={record.simops.review}/>}
      {props.offline && <StateMessage kind="offline" title={t.stepsOffline} data-testid="ptw-steps-offline"/>}
    </section>
    {screen === 'ptw-application' && <ApplicationForm key={`${record.id}:${record.version}`} {...props} record={record}/>}
    {screen === 'ptw-hazard-controls' && <HazardEditor key={`${record.id}:${record.version}`} {...props}/>}
    {screen === 'ptw-isolation' && <IsolationView {...props}/>}
    {screen === 'ptw-gas-check' && <GasView key={`${record.id}:${record.version}`} {...props}/>}
    {screen === 'ptw-approval' && <ApprovalGate key={`${record.id}:${record.version}`} {...props}/>}
    {screen === 'ptw-closeout' && <Closeout key={`${record.id}:${record.version}`} {...props}/>}
    <History t={t} language={language} record={record}/>
  </div>
}

// ---- ptw-application (KayitForm) -----------------------------------------------------------------
const localInput = (iso: string | null) => { if (!iso) return ''; const d = new Date(iso); const p = (n: number) => String(n).padStart(2, '0'); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}` }
const fromLocal = (value: string) => value ? new Date(value).toISOString() : null
const nullable = (v: string) => v.trim() === '' ? null : v
const personLabel = (t: Copy, options: PermitOptions, id: string, index: number) => {
  const p = options.people.find(x => x.id === id)
  return `${t.person} ${index + 1}${p && p.roles.length ? ' · ' + p.roles.map(r => say(t, 'role_' + r, r)).join(', ') : ''}`
}

// DESIGN-06: the shared field of the form layout; the ids (`ptw-...`) are what the refusal summary links to.
function Field({ id, label, errors, t, children, hint, size, rowStart, required }: { id: string; label: string; errors?: string[]; t: Copy; children: ReactElement<Record<string, unknown>>; hint?: string; size?: FieldSize; rowStart?: boolean; required?: boolean }) {
  return <FormField id={`ptw-${id}`} data-field={id} label={label} size={size} rowStart={rowStart} required={required} hint={hint} error={errors?.length ? errors.map(e => say(t, 'fe_' + e, say(t, 'r_' + e))).join(' · ') : null}>
    {control => cloneElement(children, control)}</FormField>
}
// The way out of a step form: the permit itself, or the list for a permit that is not saved yet.
const Cancel = ({ onClick }: { onClick: () => void }) => <Button type="button" variant="outline" onClick={onClick}>{patternText('entity.cancel')}</Button>
const recordPage = (record: Permit) => permitHref('ptw-center', record.vesselId, record.id)

const applicationFields = ['permit_no', 'work_type', 'title', 'location', 'equipment', 'equipment_refs', 'work_scope', 'planned_from', 'planned_to', 'risk_assessment']
// Equipment register references (UAT4, N21 equipment_ids[]): optional, from the vessel's register; only a reader with the equipment read right sees names.
// The place stays free text: there is no structured vessel-space register yet.
const equipmentLabel = (t: Copy, e: PermitEquipment) => !e.available ? t.equipmentGone : e.code || e.name ? [e.code, e.name].filter(Boolean).join(' · ') : t.equipmentHidden
function EquipmentRefs({ t, options, record, value, disabled, errors, onChange }: { t: Copy; options: PermitOptions; record: Permit | null; value: string[]; disabled: boolean; errors: string[]; onChange: (ids: string[]) => void }) {
  const known = (id: string) => options.equipment.find(e => e.id === id) ?? record?.equipment.find(e => e.id === id)
  const free = options.equipment.filter(e => !value.includes(e.id))
  return <div className="form-field" data-field="equipment_refs" data-size="full">
    <label htmlFor="ptw-equipment_refs">{t.equipmentRefs}</label>
    {value.length > 0 && <ul className="risk-list" data-testid="equipment-refs">{value.map(id => { const e = known(id); return <li key={id}>{e ? equipmentLabel(t, e) : t.equipmentHidden}
      {!disabled && <Button type="button" variant="ghost" size="sm" aria-label={`${t.remove}: ${e ? equipmentLabel(t, e) : t.equipmentHidden}`} onClick={() => onChange(value.filter(x => x !== id))}>{t.remove}</Button>}</li> })}</ul>}
    {!options.equipmentReadable ? <small>{t.equipmentNoRight}</small> : !disabled && <select id="ptw-equipment_refs" value="" onChange={e => { if (e.target.value) onChange([...value, e.target.value]) }}>
      <option value="">{options.equipment.length === 0 ? t.equipmentNone : t.equipmentAdd}</option>
      {free.map(e => <option key={e.id} value={e.id}>{equipmentLabel(t, e)}</option>)}</select>}
    <small>{t.equipmentRefsHint}</small>
    <FieldError id="ptw-equipment_refs-error" message={errors.map(e => say(t, 'fe_' + e)).join(' · ')}/>
  </div>
}
function ApplicationForm({ t, options, record, disabled, draftDisabled, issue, send, go, vessel }: { vessel?: string | null; t: Copy; options: PermitOptions; record: Permit | null; disabled: boolean; draftDisabled: boolean; offline?: boolean; issue: Issue; send: Send; go: (h: string) => void }) {
  const [content, setContent] = useState<PermitContent>(() => record ? structuredClone(record.content) : emptyPermit())
  const [permitNo, setPermitNo] = useState(''), [reason, setReason] = useState(''), [first] = useState(() => JSON.stringify(content))
  const set = <K extends keyof PermitContent>(k: K, v: PermitContent[K]) => setContent(c => ({ ...c, [k]: v }))
  const editable = record === null ? options.canWrite : record.canEdit
  const local = permitFieldErrors(content)
  // Field errors: the client mirror plus what the server named in its refusal (submission or link).
  const refusal = (field: string) => issue.code === 'linked_resource_unavailable' ? 'unavailable' : issue.code === 'work_type_not_in_lookup' && field === 'work_type' ? 'not_in_lookup' : 'required'
  // B-04: a stored code outside the approved list is shown as invalid, never as a filled field.
  const errors = (field: string) => [...(check.attempt > 0 ? local[field] ?? [] : []), ...(issue.missing.includes(field) ? [refusal(field)] : []),
    ...(field === 'work_type' && record?.missing.includes('work_type_invalid') && !issue.missing.includes(field) ? ['not_in_lookup'] : [])]
  const missing = record ? record.missing : []
  const team = (role: string) => content.team.filter(x => x.role === role).map(x => x.actorId)
  const toggle = (role: string, actor: string) => set('team', content.team.some(x => x.role === role && x.actorId === actor)
    ? content.team.filter(x => !(x.role === role && x.actorId === actor)) : [...content.team, { actorId: actor, role }])
  const save = () => record ? void send('PUT', `/${record.id}/draft`, { expectedVersion: record.version, content })
    : void send('POST', '', { id: crypto.randomUUID(), permitNo: permitNo.trim(), content })
  const ro = draftDisabled || !editable
  const risk = options.riskAssessments.find(r => r.id === content.riskAssessmentId)
  // Field errors from the server refusal, summarised on top with links to the fields (U-14 errors:{path:[code]}).
  const summary = fieldErrorItems(Object.fromEntries(issue.missing.filter(m => applicationFields.includes(m)).map(m => [m, [issue.code === 'linked_resource_unavailable' || issue.code === 'work_type_not_in_lookup' ? 'invalid' : 'required']])),
    m => say(t, 'f_' + m, say(t, 'r_' + m)), m => `ptw-${m}`)
  const checks = [
    { key: 'rule', text: options.workTypeRule === 'APPROVED' ? t.workType : t.workTypeRuleMissing, tone: options.workTypeRule === 'APPROVED' ? 'info' as const : 'unknown' as const },
    ...(record ? [missing.length > 0 ? { key: 'missing', text: patternText('missingCount', { count: missing.length }), tone: 'warning' as const } : { key: 'ready', text: t.submitReady, tone: 'info' as const }] : []),
    { key: 'isolation', text: `${t.isolationRequired}: ${content.isolationRequired ? say(t, 'a_' + content.isolationRequired) : t.notAnswered}`, tone: content.isolationRequired ? 'neutral' as const : 'unknown' as const },
    { key: 'gas', text: `${t.gasRequired}: ${content.gasTestRequired ? say(t, 'a_' + content.gasTestRequired) : t.notAnswered}`, tone: content.gasTestRequired ? 'neutral' as const : 'unknown' as const },
  ]
  const dirty = editable && (JSON.stringify(content) !== first || permitNo !== ''), guard = useLeaveGuard(dirty), saved = useSavedSteps(dirty)
  const attempt = useFailureCount(issue.missing.length > 0 ? issue : null)
  // What a save still needs, with the field that answers it (a hazard without text is answered on its own step).
  const problems = [...!record && permitNo.trim() === '' ? [{ fieldId: 'ptw-permit_no', label: t.permitNo, message: t.fe_required }] : [],
    ...Object.entries(local).filter(([field]) => applicationFields.includes(field)).map(([field, codes]) => ({ fieldId: `ptw-${field}`, label: say(t, 'f_' + field), message: say(t, 'fe_' + codes[0]) })),
    ...Object.keys(local).some(field => field.startsWith('hazards.')) ? [{ fieldId: 'ptw-title', label: say(t, 'c_hazards'), message: t.fe_required }] : []], check = useFormAttempt(problems)
  return <><RecordForm columns label={t.tab_ptw_application} title={t.tab_ptw_application} errors={check.shown.length ? check.shown : summary} errorAttempt={attempt + check.attempt} policyNote={editable}
    status={record ? { text: <>{patternText('savedAt')} · r{record.revision}</>, tone: 'success' } : { text: patternText('notSaved'), tone: 'unknown' }}
    aside={<RecordSummaryPanel title={patternText('checks')} items={checks}/>}>
    {!editable && record && <StateMessage kind="info" title={t.readOnly}>{say(t, 'st_' + record.state)}</StateMessage>}
    {options.workTypeRule !== 'APPROVED' && <StateMessage kind="unknown" title={t.workTypeRuleMissing}>{t.ruleHint}</StateMessage>}
    <form className="form-sheet" aria-label={t.tab_ptw_application} onSubmit={e => { e.preventDefault(); if (!draftDisabled && check.pass()) save() }} noValidate>{guard}
      <RecordFormSection columns title={patternText('details')}>
        {!record && <Field id="permit_no" size="short" required label={t.permitNo} t={t} errors={issue.code === 'duplicate_code' ? ['duplicate'] : check.of('ptw-permit_no') ? ['required'] : []}>
          <input maxLength={50} value={permitNo} disabled={ro} onChange={e => setPermitNo(e.target.value)}/></Field>}
        <Field id="title" label={t.title} t={t} errors={errors('title')}><input maxLength={200} value={content.title ?? ''} disabled={ro} onChange={e => set('title', nullable(e.target.value))}/></Field>
        <Field id="work_type" label={t.workType} t={t} errors={errors('work_type')}>
          <select value={content.workType ?? ''} disabled={ro} onChange={e => set('workType', e.target.value || null)}><option value="">{t.notSet}</option>
            {options.workTypes.map(w => <option key={w.code} value={w.code}>{w.label}</option>)}
            {content.workType && !options.workTypes.some(w => w.code === content.workType) && <option value={content.workType}>{t.notListed}</option>}</select></Field>
        <Field id="work_scope" size="full" label={t.workScope} t={t} errors={errors('work_scope')}><textarea maxLength={4000} rows={3} value={content.workScope ?? ''} disabled={ro} onChange={e => set('workScope', nullable(e.target.value))}/></Field>
        <Field id="planned_from" size="short" rowStart label={t.plannedFrom} t={t} errors={errors('planned_from')}><input type="datetime-local" value={localInput(content.plannedFrom)} disabled={ro} onChange={e => set('plannedFrom', fromLocal(e.target.value))}/></Field>
        <Field id="planned_to" size="short" label={t.plannedTo} t={t} errors={errors('planned_to')} hint={t.windowHint}><input type="datetime-local" value={localInput(content.plannedTo)} disabled={ro} onChange={e => set('plannedTo', fromLocal(e.target.value))}/></Field>
        <Field id="risk_assessment" rowStart label={t.riskAssessment} t={t} errors={errors('risk_assessment')} hint={t.riskHint}>
          <select value={content.riskAssessmentId ?? ''} disabled={ro} onChange={e => set('riskAssessmentId', e.target.value || null)}><option value="">{t.notSet}</option>
            {options.riskAssessments.map(r => <option key={r.id} value={r.id}>{r.assessmentNo} · {r.title ?? t.notSet} · {say(t, 'ra_' + r.state, r.state)}</option>)}
            {content.riskAssessmentId && !risk && <option value={content.riskAssessmentId}>{t.riskNotReadable}</option>}</select></Field>
      </RecordFormSection>
      <RecordFormSection columns title={`${t.location} · ${t.equipment}`}>
        <Field id="location" label={t.location} t={t} errors={errors('location')}><input maxLength={200} value={content.location ?? ''} disabled={ro} onChange={e => set('location', nullable(e.target.value))}/></Field>
        <Field id="equipment" label={t.equipment} t={t} errors={errors('equipment')}><input maxLength={200} value={content.equipment ?? ''} disabled={ro} onChange={e => set('equipment', nullable(e.target.value))}/></Field>
        <EquipmentRefs t={t} options={options} record={record} value={content.equipmentIds ?? []} disabled={ro} errors={issue.missing.includes('equipment_refs') ? ['unavailable'] : []}
          onChange={ids => set('equipmentIds', ids.length ? ids : null)}/>
      </RecordFormSection>
      <RecordFormSection columns="rows" fieldset disabled={ro} title={t.team}>
        {errors('team_performer').length > 0 || errors('team_supervisor').length > 0 || issue.missing.includes('team') ? <FieldError id="ptw-team-error" message={[...(missing.includes('team_performer') || issue.missing.includes('team_performer') ? [t.r_team_performer] : []), ...(missing.includes('team_supervisor') || issue.missing.includes('team_supervisor') ? [t.r_team_supervisor] : []), ...(issue.missing.includes('team') ? [t.r_team] : [])].join(' · ')}/> : null}
        {options.people.length === 0 ? <p className="risk-note">{t.noPeople}</p> : <div className="form-table"><table className="ptw-table"><thead><tr><th>{t.person}</th>{teamRoles.map(r => <th key={r}>{say(t, 'tr_' + r)}</th>)}</tr></thead>
          <tbody>{options.people.map((p, i) => <tr key={p.id}><td>{personLabel(t, options, p.id, i)}{!p.canOwn && <span className="risk-note"> · {t.cannotJoin}</span>}</td>
            {teamRoles.map(r => <td key={r}><label className="ptw-tick"><input type="checkbox" aria-label={`${personLabel(t, options, p.id, i)} ${say(t, 'tr_' + r)}`} checked={team(r).includes(p.id)} disabled={!p.canOwn && !team(r).includes(p.id)} onChange={() => toggle(r, p.id)}/></label></td>)}</tr>)}</tbody></table></div>}
      </RecordFormSection>
      <RecordFormSection columns="rows" title={`${t.tab_ptw_isolation} · ${t.tab_ptw_gas_check}`}>
        <Answer id="isolation_required" label={t.isolationRequired} value={content.isolationRequired} t={t} disabled={ro} errors={errors('isolation_required')} onChange={v => set('isolationRequired', v)}/>
        <Answer id="gas_test_required" label={t.gasRequired} value={content.gasTestRequired} t={t} disabled={ro} errors={errors('gas_test_required')} onChange={v => set('gasTestRequired', v)}/>
      </RecordFormSection>
      {!record && editable && <p className="risk-note" data-state="save-first">{t.saveFirstForHazards}</p>}
      {editable && <RecordFormActions sticky label={t.tab_ptw_application} problems={check.shown} start={<Cancel onClick={() => go(record ? recordPage(record) : permitHref('ptw-center', vessel ?? null))}/>}
        draft={<Button type="submit" disabled={draftDisabled}>{t.saveDraft}</Button>}/>}
    </form>
  </RecordForm>
    {record && editable && <section className="risk-panel form-sheet" aria-label={t.submitTitle}>
      <h3>{t.submitTitle}</h3>
      {missing.length > 0 ? <div><p>{t.submitBlocked}</p><ul className="ptw-reasons">{missing.map(m => <li key={m}>{say(t, 'r_' + m)}</li>)}</ul></div> : <p className="risk-note">{t.submitReady}</p>}
      {/* UAT2 T06: hazards are entered on the draft before submission; the way there is named, not implied. */}
      {missing.some(m => m === 'hazards' || m === 'hazard_without_control') && <div data-state="hazards-before-submit"><p className="risk-note">{t.hazardsBeforeSubmit}</p>
        <Button type="button" variant="outline" onClick={() => go(permitHref('ptw-hazard-controls', record.vesselId, record.id))}>{t.goHazards}</Button></div>}
      {reasonSteps.includes('SUBMIT') && <div className="form-grid"><Reason t={t} value={reason} onChange={setReason} disabled={disabled} required/></div>}
      <RecordFormActions label={t.submitTitle} submit={<>{saved.note}<StepButton t={t} record={record} step="SUBMIT" reason={reason} disabled={disabled || missing.length > 0} saved={saved} send={send} next="ptw-hazard-controls"/></>}/>
    </section>}
  </>
}

function Answer({ id, label, value, onChange, t, disabled, errors }: { id: string; label: string; value: string | null; onChange: (v: string | null) => void; t: Copy; disabled: boolean; errors: string[] }) {
  return <fieldset className="form-choices" id={`ptw-${id}`} tabIndex={-1} data-field={id} disabled={disabled} aria-describedby={errors.length ? `ptw-${id}-error` : undefined}><legend>{label}</legend>
    {answers.map(a => <label key={a} className="risk-check"><input type="radio" name={`ptw-${id}`} checked={value === a} onChange={() => onChange(a)}/>{say(t, 'a_' + a)}</label>)}
    <label className="risk-check"><input type="radio" name={`ptw-${id}`} checked={value === null} onChange={() => onChange(null)}/>{t.notAnswered}</label>
    <FieldError id={`ptw-${id}-error`} message={errors.map(e => say(t, 'fe_' + e, say(t, 'r_' + e))).join(' · ')}/>
  </fieldset>
}

// ---- ptw-hazard-controls --------------------------------------------------------------------------
function HazardEditor({ t, record, options, draftDisabled, send, go }: ViewProps) {
  const [hazards, setHazards] = useState(() => structuredClone(record.content.hazards))
  const ro = draftDisabled || !record.canEdit, risk = options.riskAssessments.find(r => r.id === record.content.riskAssessmentId)
  const local = permitFieldErrors({ ...record.content, hazards })
  const patch = (i: number, f: (h: typeof hazards[number]) => typeof hazards[number]) => setHazards(hs => hs.map((h, j) => j === i ? f(h) : h))
  const gate = record.gate.find(g => g.key === 'hazards')
  const guard = useLeaveGuard(!ro && JSON.stringify(hazards) !== JSON.stringify(record.content.hazards))
  const control = (i: number, j: number, value: Partial<typeof hazards[number]['controls'][number]>) => patch(i, x => ({ ...x, controls: x.controls.map((y, k) => k === j ? { ...y, ...value } : y) }))
  const problems = Object.keys(local).filter(field => field.startsWith('hazards.')).map(field => ({ fieldId: `ptw-${field}`, label: field.includes('.controls.') ? t.control : t.hazardDescription, message: t.fe_required })), check = useFormAttempt(problems)
  const errorsOf = (field: string) => check.of(`ptw-${field}`) ? local[field] : undefined
  return <section className="risk-panel" aria-label={t.tab_ptw_hazard_controls}>
    {gate && <GateRow t={t} check={gate}/>}
    <p className="risk-note">{t.hazardHint}</p>
    {!risk && <p className="risk-note">{t.noRiskLinked}</p>}
    <form className="form-sheet" aria-label={t.tab_ptw_hazard_controls} noValidate onSubmit={e => { e.preventDefault(); if (!ro && check.pass()) void send('PUT', `/${record.id}/draft`, { expectedVersion: record.version, content: { ...record.content, hazards } }) }}>{guard}<AttemptSummary check={check}/>
      {!ro && risk && risk.hazards.length > 0 && <div><Button type="button" variant="outline" onClick={() => setHazards(hs => [...hs, ...hazardsFromRisk(risk).filter(h => !hs.some(x => x.sourceHazardId === h.sourceHazardId))])}>{t.copyFromRisk}</Button></div>}
      {hazards.length === 0 && <StateMessage kind="empty" title={t.noHazards}/>}
      <div className="form-rows">
        {hazards.map((h, i) => <fieldset key={h.id} className="form-row" disabled={ro} data-hazard={h.id} aria-label={`${t.hazard} ${i + 1}`}>
          <div className="form-row__head"><h3 className="form-row__title">{t.hazard} {i + 1}{h.sourceHazardId && <> · {t.fromRisk}</>}</h3>
            {!ro && <Button type="button" variant="ghost" size="sm" aria-label={`${t.removeHazard}: ${i + 1}`} onClick={() => setHazards(hs => hs.filter((_, k) => k !== i))}>{t.removeHazard}</Button>}</div>
          <div className="form-grid"><Field id={`hazards.${i}`} size="full" required label={t.hazardDescription} t={t} errors={errorsOf(`hazards.${i}`)}><textarea rows={2} value={h.description} onChange={e => patch(i, x => ({ ...x, description: e.target.value }))}/></Field></div>
          {h.controls.map((c, j) => <fieldset key={c.id} aria-label={`${t.control} ${j + 1}`}><div className="form-grid">
            <Field id={`hazards.${i}.controls.${j}`} size="full" required label={`${t.control} ${j + 1}`} t={t} errors={errorsOf(`hazards.${i}.controls.${j}`)}><input value={c.description} onChange={e => control(i, j, { description: e.target.value })}/></Field>
            <Field id={`hazards.${i}.controls.${j}.place`} size="short" label={t.inPlace} t={t}><select value={c.confirmation ?? ''} onChange={e => control(i, j, { confirmation: e.target.value || null })}>
              <option value="">{t.notAnswered}</option>{answers.map(a => <option key={a} value={a}>{say(t, 'a_' + a)}</option>)}</select></Field>
            <div className="form-row__tail"><label><input type="checkbox" checked={c.required} onChange={e => control(i, j, { required: e.target.checked })}/>{t.required}</label>
              {!ro && <Button type="button" variant="ghost" size="sm" aria-label={`${t.remove}: ${t.control} ${j + 1}`} onClick={() => patch(i, x => ({ ...x, controls: x.controls.filter((_, k) => k !== j) }))}>{t.remove}</Button>}</div></div></fieldset>)}
          {!ro && <div className="ptw-add"><Button type="button" variant="outline" size="sm" onClick={() => patch(i, x => ({ ...x, controls: [...x.controls, emptyControl()] }))}>{t.addControl}</Button></div>}
        </fieldset>)}
        {!ro && <div><Button type="button" variant="outline" onClick={() => setHazards(hs => [...hs, emptyHazard()])}>{t.addHazard}</Button></div>}
      </div>
      {!ro && <RecordFormActions sticky label={t.tab_ptw_hazard_controls} problems={check.shown} start={<Cancel onClick={() => go(recordPage(record))}/>} draft={<Button type="submit" disabled={ro}>{t.saveDraft}</Button>}/>}
    </form>
    {!record.canEdit && <p className="risk-note">{t.hazardsLocked}</p>}
  </section>
}

// ---- ptw-isolation (LOTO) -------------------------------------------------------------------------
function IsolationView({ t, language, record, options, disabled, draftDisabled, send }: ViewProps) {
  const [description, setDescription] = useState(''), [method, setMethod] = useState(''), [asset, setAsset] = useState('')
  const gate = record.gate.find(g => g.key === 'isolation'), add = ['DRAFT', 'RETURNED', 'SUBMITTED'].includes(record.state) && record.canIsolate
  const guard = useLeaveGuard(add && (description !== '' || method !== '' || asset !== ''))
  const check = useFormAttempt([...description.trim() ? [] : [{ fieldId: 'ptw-isolation_point', label: t.isolationPoint, message: t.fe_required }], ...method.trim() ? [] : [{ fieldId: 'ptw-isolation_method', label: t.isolationMethod, message: t.fe_required }]])
  const act = (pointId: string, action: string) => void send('POST', `/${record.id}/isolations`, { expectedVersion: record.version, pointId, action, description: null, method: null })
  return <section className="risk-panel" aria-label={t.tab_ptw_isolation}>
    {gate && <GateRow t={t} check={gate}/>}
    <p className="risk-note">{t.isolationHint}</p>
    {record.isolations.length === 0 ? <StateMessage kind="empty" title={t.noIsolations}/> :
      <div className="form-table"><table className="ptw-table"><thead><tr><th>{t.isolationPoint}</th><th>{t.isolationMethod}</th><th>{t.colStatus}</th><th>{t.applied}</th><th>{t.verified}</th><th/></tr></thead>
        <tbody>{record.isolations.map(p => <tr key={p.id} data-point={p.id} data-state={p.state}>
          <td>{p.description}{p.asset && <div className="risk-note" data-asset={p.asset.id}>{equipmentLabel(t, p.asset)}</div>}</td><td>{p.method}</td><td><Badge tone={p.state === 'VERIFIED' ? 'success' : p.state === 'REMOVED' ? 'neutral' : 'warning'}>{say(t, 'is_' + p.state)}</Badge>
            {p.capturedOffline && <> <Badge tone="warning" data-testid="captured-offline" title={t.capturedOfflineHint}>{t.capturedOffline}</Badge></>}</td>
          <td>{p.appliedAt ? `${when(language, p.appliedAt, t)}${p.appliedByYou ? ' · ' + t.you : ''}` : t.notSet}</td>
          <td>{p.verifiedAt ? `${when(language, p.verifiedAt, t)}${p.verifiedByYou ? ' · ' + t.you : ''}` : p.state === 'APPLIED' && p.appliedByYou ? t.otherPersonVerifies : t.notSet}</td>
          <td>{p.actions.map(a => <Button key={a} size="sm" variant={a === 'VERIFY' ? 'default' : 'outline'} disabled={disabled} onClick={() => act(p.id, a)}>{say(t, 'ia_' + a)}</Button>)}</td></tr>)}</tbody></table></div>}
    {add && <form className="form-sheet ptw-more" aria-label={t.addPoint} noValidate onSubmit={e => { e.preventDefault(); if (!draftDisabled && check.pass()) void send('POST', `/${record.id}/isolations`, { expectedVersion: record.version, pointId: crypto.randomUUID(), action: 'ADD', description: description.trim(), method: method.trim(), assetId: asset || null }) }}>
      {guard}<h3>{t.addPoint}</h3><AttemptSummary check={check}/><div className="form-grid">
        <Field id="isolation_point" required label={t.isolationPoint} t={t} errors={check.of('ptw-isolation_point') ? ['required'] : []}><input maxLength={200} value={description} disabled={draftDisabled} onChange={e => setDescription(e.target.value)}/></Field>
        <Field id="isolation_method" required label={t.isolationMethod} t={t} errors={check.of('ptw-isolation_method') ? ['required'] : []} hint={t.isolationMethodHint}><input maxLength={200} value={method} disabled={draftDisabled} onChange={e => setMethod(e.target.value)}/></Field>
        {options.equipmentReadable && options.equipment.length > 0 && <Field id="isolation_asset" label={t.isolationAsset} t={t} hint={t.isolationAssetHint}>
          <select value={asset} disabled={draftDisabled} onChange={e => setAsset(e.target.value)}><option value="">{t.notSet}</option>
            {options.equipment.map(e => <option key={e.id} value={e.id}>{equipmentLabel(t, e)}</option>)}</select></Field>}</div>
      <RecordFormActions label={t.addPoint} submit={<Button type="submit" disabled={draftDisabled}>{t.addPoint}</Button>}/>
    </form>}
  </section>
}

// ---- ptw-gas-check (TabletGaz) --------------------------------------------------------------------
const gases = [{ key: 'o2', unit: '%' }, { key: 'lel', unit: '% LEL' }, { key: 'h2s', unit: 'ppm' }, { key: 'co', unit: 'ppm' }] as const
// Scale of the decorative band only (oxygen in volume %, others to twice the declared maximum); it shows no verdict.
const gasScale = (key: string, max: number) => key === 'o2' ? 25 : Math.max(max * 2, 1)
function GasView({ t, language, record, draftDisabled: disabled, send, go }: ViewProps) {
  const [values, setValues] = useState<Record<string, string>>({ o2: '', lel: '', h2s: '', co: '' })
  const [measuredAt, setMeasuredAt] = useState(() => localInput(new Date().toISOString())), [location, setLocation] = useState(''), [device, setDevice] = useState(''), [calibration, setCalibration] = useState('')
  const limits = record.gasLimits, gate = record.gate.find(g => g.key === 'gas')
  const parsed = Object.fromEntries(gases.map(g => [g.key, parseReading(values[g.key])])) as Record<string, number | null | 'invalid'>
  const invalid = Object.values(parsed).some(v => v === 'invalid'), none = Object.values(parsed).every(v => v === null)
  const range = (key: string) => !limits ? t.limitUnknown : key === 'o2' ? `${limits.o2Min} – ${limits.o2Max}` : `≤ ${key === 'lel' ? limits.lelMax : key === 'h2s' ? limits.h2sMax : limits.coMax}`
  // DESIGN-D6-20261206 (TabletGaz): the declared limits only; inside them is information, never a green pass (the server evaluates the reading).
  const bounds = (key: string) => !limits ? null : key === 'o2' ? { min: limits.o2Min, max: limits.o2Max } : { min: null, max: key === 'lel' ? limits.lelMax : key === 'h2s' ? limits.h2sMax : limits.coMax }
  const outside = (key: string) => readingState(parsed[key], bounds(key)) === 'outside'
  const step = (key: string, delta: number) => setValues(v => { const n = parseReading(v[key]); const base = typeof n === 'number' ? n : 0; return { ...v, [key]: String(Math.max(0, Math.round((base + delta) * 10) / 10)) } })
  const guard = useLeaveGuard(record.canRecordGas && (!none || invalid || location !== '' || device !== '' || calibration !== ''))
  const check = useFormAttempt([...gases.filter(g => parsed[g.key] === 'invalid').map(g => ({ fieldId: `ptw-gas-${g.key}`, label: say(t, 'gas_' + g.key), message: fieldCodeMessage('invalid') })),
    ...none ? [{ fieldId: 'ptw-gas-o2', label: t.tab_ptw_gas_check, message: t.fe_required }] : [],
    ...([['measured_at', t.measuredAt, measuredAt], ['sample_location', t.sampleLocation, location], ['device', t.device, device]] as const).filter(([,, value]) => !value.trim()).map(([id, label]) => ({ fieldId: `ptw-${id}`, label, message: t.fe_required }))])
  const needed = (id: string) => check.of(`ptw-${id}`) ? ['required'] : []
  const save = () => void send('POST', `/${record.id}/gas-readings`, { expectedVersion: record.version, id: crypto.randomUUID(), measuredAt: fromLocal(measuredAt), location: location.trim(), device: device.trim(),
    calibrationDueOn: calibration || null, o2: parsed.o2, lel: parsed.lel, h2s: parsed.h2s, co: parsed.co })
  return <section className="risk-panel ptw-gas tablet-surface" aria-label={t.tab_ptw_gas_check} data-layout="tablet">
    {gate && <GateRow t={t} check={gate}/>}
    {!limits && <StateMessage kind="unknown" title={t.gasRuleMissing}>{t.ruleHint}</StateMessage>}
    {limits && <p className="risk-note">{t.retestEvery.replace('{{minutes}}', String(limits.retestMinutes))}</p>}
    {record.canRecordGas ? <form className="form-sheet" aria-label={t.tab_ptw_gas_check} noValidate onSubmit={e => { e.preventDefault(); if (!disabled && check.pass()) save() }}>{guard}<AttemptSummary check={check}/>
      <div className="ptw-gas-grid">{gases.map(g => <div key={g.key} className="ptw-gas-tile" data-gas={g.key} data-outside={outside(g.key) || undefined}>
        <div className="ptw-gas-head"><label htmlFor={`ptw-gas-${g.key}`}>{say(t, 'gas_' + g.key)}</label><ReadingState state={readingState(parsed[g.key], bounds(g.key))}/></div>
        <div className="ptw-gas-input"><Button type="button" variant="outline" aria-label={`${say(t, 'gas_' + g.key)} −`} onClick={() => step(g.key, -0.1)} disabled={disabled}>−</Button>
          <input id={`ptw-gas-${g.key}`} inputMode="decimal" value={values[g.key]} disabled={disabled} aria-invalid={parsed[g.key] === 'invalid' || outside(g.key) || !!check.of(`ptw-gas-${g.key}`)} aria-describedby={check.of(`ptw-gas-${g.key}`) ? `ptw-gas-${g.key}-error` : undefined} onChange={e => setValues(v => ({ ...v, [g.key]: e.target.value }))}/>
          <span>{g.unit}</span><Button type="button" variant="outline" aria-label={`${say(t, 'gas_' + g.key)} +`} onClick={() => step(g.key, 0.1)} disabled={disabled}>+</Button></div>
        {(() => { const b = bounds(g.key), v = parsed[g.key]; return b && <RangeMeter min={b.min} max={b.max} scaleMax={gasScale(g.key, b.max)} value={typeof v === 'number' ? v : null}/> })()}
        <small>{t.allowedRange} {range(g.key)}</small>
        {check.of(`ptw-gas-${g.key}`) && <FieldError id={`ptw-gas-${g.key}-error`} message={check.of(`ptw-gas-${g.key}`)}/>}
        {parsed[g.key] === null && <small className="risk-note">{t.notMeasured}</small>}
        {outside(g.key) && <small role="alert" className="ptw-error">{t.outsideLimit}</small>}
      </div>)}</div>
      <div className="form-grid">
        <Field id="measured_at" size="short" required label={t.measuredAt} t={t} errors={needed('measured_at')}><input type="datetime-local" value={measuredAt} disabled={disabled} onChange={e => setMeasuredAt(e.target.value)}/></Field>
        <Field id="sample_location" required label={t.sampleLocation} t={t} errors={needed('sample_location')}><input maxLength={200} value={location} disabled={disabled} onChange={e => setLocation(e.target.value)}/></Field>
        <Field id="device" rowStart required label={t.device} t={t} errors={needed('device')}><input maxLength={200} value={device} disabled={disabled} onChange={e => setDevice(e.target.value)}/></Field>
        <Field id="calibration" size="short" label={t.calibrationDue} t={t} hint={t.calibrationHint}><input type="date" value={calibration} disabled={disabled} onChange={e => setCalibration(e.target.value)}/></Field>
      </div>
      <p className="risk-note">{t.measuredByYou}</p>
      <RecordFormActions sticky label={t.tab_ptw_gas_check} problems={check.shown} start={<Cancel onClick={() => go(recordPage(record))}/>} submit={<Button type="submit" disabled={disabled}>{t.saveReading}</Button>}/>
    </form> : <p className="risk-note">{t.gasLocked}</p>}
    <h3>{t.readings}</h3>
    {record.gasReadings.length === 0 ? <StateMessage kind="empty" title={t.noReadings}/> :
      <div className="form-table"><table className="ptw-table"><thead><tr><th>{t.measuredAt}</th>{gases.map(g => <th key={g.key}>{say(t, 'gas_' + g.key)}</th>)}<th>{t.device}</th><th>{t.result}</th></tr></thead>
        <tbody>{record.gasReadings.map(r => <tr key={r.id} data-result={r.result}><td>{when(language, r.measuredAt, t)}<div className="risk-note">{r.location}{r.measuredByYou ? ' · ' + t.you : ''}</div></td>
          <td>{r.o2 ?? t.notMeasured}</td><td>{r.lel ?? t.notMeasured}</td><td>{r.h2s ?? t.notMeasured}</td><td>{r.co ?? t.notMeasured}</td>
          <td>{r.device}<div className="risk-note">{t.calibrationDue}: {r.calibrationDueOn ? new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(r.calibrationDueOn + 'T00:00:00')) : t.notSet}</div></td>
          <td><Badge tone={gasReadingTone(r)}>{say(t, 'g_' + r.result)}</Badge>
            {r.capturedOffline && <> <Badge tone="warning" data-testid="captured-offline" title={t.capturedOfflineHint}>{t.capturedOffline}</Badge></>}</td></tr>)}</tbody></table></div>}
  </section>
}

// ---- ptw-approval (KararKapisi) -------------------------------------------------------------------
function GateRow({ t, check }: { t: Copy; check: PermitCheck }) {
  return <div className="ptw-gate-row" data-check={check.key} data-state={check.state}>
    <span className="ptw-gate-name">{say(t, 'c_' + check.key)}</span><Badge tone={checkTone(check.state)}>{say(t, 'cs_' + check.state)}</Badge>
    {check.reasons.length > 0 && <span className="risk-note">{check.reasons.map(r => say(t, 'r_' + r)).join(' · ')}</span>}
  </div>
}
function ApprovalGate({ t, language, record, options, disabled, send, go }: ViewProps) {
  const [reason, setReason] = useState(''), [reviewOpen, setReviewOpen] = useState(false), saved = useSavedSteps(reviewOpen)
  const open = record.gate.every(g => g.state === 'OK'), blockers = record.gate.filter(g => g.state !== 'OK')
  const decide = (['APPROVE', 'RETURN', 'REJECT', 'ACTIVATE', 'RESUME'] as PermitStep[]).filter(s => record.actions.includes(s))
  const approverKnown = record.gate.some(g => g.key === 'independence')
  return <section className="risk-panel ptw-gate" aria-label={t.tab_ptw_approval}>
    <h3>{t.gateTitle}</h3>
    <p className="risk-note">{t.gateHint}</p>
    <div className="ptw-gate-list" role="list">{record.gate.map(g => <div role="listitem" key={g.key}><GateRow t={t} check={g}/></div>)}</div>
    {!approverKnown && <p className="risk-note">{options.canApprove ? t.approverNotHuman : t.noApproveRight}</p>}
    <SimopsPanel t={t} language={language} record={record} options={options} disabled={disabled} send={send} go={go} onUnsaved={setReviewOpen}/>
    {record.state === 'SUBMITTED' && !open && <StateMessage kind="warning" title={t.approveBlocked} data-testid="approve-blocked">
      <ul className="ptw-reasons">{blockers.map(b => <li key={b.key}>{say(t, 'c_' + b.key)}: {b.reasons.map(r => say(t, 'r_' + r)).join(' · ') || say(t, 'cs_' + b.state)}</li>)}</ul></StateMessage>}
    <div className="risk-decision form-sheet">
      <h3>{t.decisionTitle}</h3>
      <p className="risk-note">{t.humanDecision}</p>
      {decide.length === 0 && <p>{record.state === 'SUBMITTED' ? t.noDecisionForYou : say(t, 'st_' + record.state)}</p>}
      {decide.length > 0 && <div className="form-grid"><Reason t={t} value={reason} onChange={setReason} disabled={disabled} required={decide.some(s => reasonSteps.includes(s))}/></div>}
      <EnterpriseActions align="start">{decide.length > 0 && saved.note}{decide.map(s => <StepButton key={s} t={t} record={record} step={s} reason={reason}
        disabled={disabled || (s === 'APPROVE' || s === 'RESUME' || s === 'ACTIVATE') && !(s === 'ACTIVATE' ? activationOpen(record.gate) : open)} saved={saved} send={send}/>)}</EnterpriseActions>
    </div>
  </section>
}
// ---- SIMOPS / overlapping permits (B-03, 50.01 Rev3 paragraphs 175-177, N29, SIM-01) ---------------------------------------------
// The overlapping permits are listed with why they are listed. The product never says the combination is safe: an independent person with
// the approval right records a review with a reason, for exactly this set; a later change of the set makes the review stale.
export function SimopsBadge({ t, count, state }: { t: Copy; count: number; state: string }) {
  if (count === 0 && state === 'OK') return null
  return <Badge tone={state === 'OK' ? 'neutral' : 'warning'} data-simops={state}>{count > 0 ? t.simopsWarning.replace('{{count}}', String(count)) : say(t, 'c_simops')}</Badge>
}
function SimopsPanel({ t, language, record, options, disabled, send, go, onUnsaved }: Omit<ViewProps, 'issue' | 'draftDisabled' | 'offline'> & { onUnsaved: (unsaved: boolean) => void }) {
  const s = record.simops, check = record.gate.find(g => g.key === 'simops')
  const workType = (code: string | null) => code === null ? t.notSet : options.workTypes.find(w => w.code === code)?.label ?? code
  return <section className="risk-decision ptw-simops" aria-label={t.simopsTitle} data-testid="simops">
    <h3>{t.simopsTitle}</h3>
    {check && <GateRow t={t} check={check}/>}
    <p className="risk-note">{t.simopsHint}</p>
    {s.conflicts.length === 0 ? check?.state === 'OK' && <p className="risk-note">{t.simopsNone}</p> :
      <StateMessage kind="warning" title={t.simopsWarning.replace('{{count}}', String(s.conflicts.length))}>
        <SimopsTable t={t} language={language} rows={s.conflicts} workType={workType} open={id => go(permitHref('ptw-approval', record.vesselId, id))} testId="simops-conflicts"/>
      </StateMessage>}
    {s.stale && <StateMessage kind="warning" title={t.simopsStale}/>}
    {s.review ? <SimopsRecord key={`${s.review.id}:${s.review.version}`} t={t} language={language} record={record} review={s.review} workType={workType} disabled={disabled} send={send} go={go} onUnsaved={onUnsaved}/>
      : s.canCreate ? s.conflicts.length > 0 && <div data-state="simops-create">
          <p className="risk-note">{t.simopsCreateHint}</p>
          <EnterpriseActions align="start"><Button data-action="simops-create" disabled={disabled}
            onClick={() => void send('POST', '', { id: crypto.randomUUID(), permitId: record.id, content: emptySimopsReview() }, 'ptw-approval', 'simops')}>{t.simopsCreate}</Button></EnterpriseActions></div>
      : s.conflicts.length > 0 && <p className="risk-note" data-state="simops-no-right">{t.simopsNoRight}</p>}
    {s.history.length > 0 && <details className="ptw-simops-history" data-testid="simops-history"><summary>{t.simopsHistory} ({s.history.length})</summary>
      {s.history.map(h => <SimopsSummary key={h.id} t={t} language={language} review={h} events/>)}</details>}
  </section>
}

function SimopsTable({ t, language, rows, workType, open, testId, measures }: { t: Copy; language: Locale; rows: Permit['simops']['conflicts']; workType: (c: string | null) => string; open: (id: string) => void;
  testId: string; measures?: SimopsReviewContent['measures'] }) {
  return <div className="form-table"><table className="ptw-table" data-testid={testId}><thead><tr><th>{t.colPermit}</th><th>{t.workType}</th><th>{t.window}</th><th>{t.location}</th><th>{t.simopsMatch}</th><th>{t.colStatus}</th>
    {measures && <th>{t.simopsMeasure}</th>}</tr></thead>
    <tbody>{rows.map(c => <tr key={c.permitId} data-conflict={c.permitId}>
      <td><Button variant="link" onClick={() => open(c.permitId)}>{c.permitNo}</Button></td><td>{workType(c.workType)}</td>
      <td>{when(language, c.plannedFrom, t)} – {when(language, c.plannedTo, t)}</td><td>{c.location ?? t.notSet}</td>
      <td>{c.matches.map(m => <Badge key={m} tone={exactSimopsMatches.includes(m) ? 'danger' : 'warning'} data-match={m}>{say(t, 'sm_' + m)}</Badge>)}</td><td>{say(t, 'st_' + c.state)}</td>
      {measures && <td>{measures.find(m => m.permitId === c.permitId)?.controls ?? t.notSet}</td>}</tr>)}</tbody></table></div>
}

const reviewTone = (r: SimopsReview) => r.use === 'CURRENT' ? 'success' as const : r.use === 'REVIEW_REQUIRED' || r.state === 'REJECTED' || r.state === 'RETURNED' ? 'warning' as const : r.state === 'WITHDRAWN' ? 'neutral' as const : 'unknown' as const
// Compact record: state, current use, decision with its reason and time, and (optionally) the history of the record.
function SimopsSummary({ t, language, review, events }: { t: Copy; language: Locale; review: SimopsReview; events?: boolean }) {
  return <div className="ptw-simops-summary" data-review={review.id} data-review-state={review.state}>
    <span className="ptw-badges"><Badge tone={reviewTone(review)} data-use={review.use}>{say(t, 'srs_' + review.state)}</Badge>
      {review.state === 'APPROVED' && <Badge tone={review.use === 'CURRENT' ? 'success' : 'warning'}>{say(t, 'sru_' + review.use)}</Badge>} <span className="risk-note">r{review.revision}</span></span>
    {review.decision && <p className="risk-note">{say(t, 'srd_' + review.decision)} · {when(language, review.decidedAt, t)}{review.decidedByYou ? ' · ' + t.you : ''}
      {review.deciderRoles.length > 0 && <> · {review.deciderRoles.map(r => say(t, 'role_' + r, r)).join(', ')}</>}</p>}
    {review.decisionReason && <p className="risk-note risk-text">{review.decisionReason}</p>}
    {events && <SimopsEvents t={t} language={language} review={review}/>}
  </div>
}
function SimopsEvents({ t, language, review }: { t: Copy; language: Locale; review: SimopsReview }) {
  return <ol className="risk-list" data-testid="simops-events">{review.events.map(e => <li key={e.revision} data-action={e.action}>{when(language, e.recordedAt, t)} · {say(t, 'sre_' + e.action)} · {say(t, 'srs_' + e.state)}{e.actorIsYou ? ' · ' + t.you : ''}
    {e.reason && <div className="risk-note risk-text">{e.reason}</div>}</li>)}</ol>
}

// The SIMOPS review record (50.01 Rev3 paragraphs 176-177): coordinator, communication, common controls and one measure per overlapping permit, the
// frozen membership once submitted, the independent coordinator's decision with its reason, and the record's history. Commands follow the server's actions.
function SimopsRecord({ t, language, record, review, workType, disabled, send, go, onUnsaved }: { t: Copy; language: Locale; record: Permit; review: SimopsReview; workType: (c: string | null) => string;
  disabled: boolean; send: Send; go: (h: string) => void; onUnsaved: (unsaved: boolean) => void }) {
  const [content, setContent] = useState<SimopsReviewContent>(() => structuredClone(review.content)), [reason, setReason] = useState('')
  const editable = review.actions.includes('EDIT') && !disabled
  const dirty = review.actions.includes('EDIT') && JSON.stringify(content) !== JSON.stringify(review.content), guard = useLeaveGuard(dirty), saved = useSavedSteps(dirty)
  useEffect(() => { onUnsaved(dirty); return () => onUnsaved(false) }, [dirty, onUnsaved])
  const rows = review.membershipFrozen ? review.participants : record.simops.conflicts
  const measure = (id: string) => content.measures.find(m => m.permitId === id)?.controls ?? ''
  const setMeasure = (id: string, text: string) => setContent(c => ({ ...c, measures: [...c.measures.filter(m => m.permitId !== id), ...(text.trim() ? [{ permitId: id, controls: text }] : [])] }))
  const text = (v: string) => v.trim() === '' ? null : v
  const ready = reason.trim().length >= 10, short = reason.trim().length > 0 && !ready
  const act = (suffix: string, body: Record<string, unknown>) => void send('POST', `/${review.id}/${suffix}`, { expectedVersion: review.version, ...body, reason: reason.trim() }, 'ptw-approval', 'simops')
  const commands = review.actions.filter(a => a !== 'EDIT' && a !== 'CREATE')
  return <div className="ptw-simops-record" data-testid="simops-review" data-review-state={review.state}>
    <h4>{t.simopsRecordTitle}</h4>
    <SimopsSummary t={t} language={language} review={review}/>
    {review.use === 'REVIEW_REQUIRED' && <StateMessage kind="warning" title={t.simopsUseReviewRequired}>{t.simopsReviseHint}</StateMessage>}
    {review.state === 'IN_REVIEW' && review.independence && review.independence !== 'OK' && <p className="risk-note" data-state="simops-not-independent">{say(t, 'sri_' + review.independence)}</p>}
    <p className="risk-note">{review.membershipFrozen ? t.simopsFrozen : t.simopsLive}</p>
    <SimopsTable t={t} language={language} rows={rows} workType={workType} open={id => go(permitHref('ptw-approval', record.vesselId, id))} testId="simops-participants" measures={editable ? undefined : content.measures}/>
    <form className="form-sheet ptw-more" aria-label={t.simopsRecordTitle} onSubmit={e => { e.preventDefault(); void send('PUT', `/${review.id}/draft`, { expectedVersion: review.version, content }, 'ptw-approval', 'simops') }} noValidate>
      {guard}<fieldset className="form-grid" disabled={!editable}>
        <Field id="simops_coordinator" label={t.simopsCoordinator} t={t} hint={t.simopsCoordinatorHint}>
          <input maxLength={200} value={content.coordinator ?? ''} onChange={e => setContent(c => ({ ...c, coordinator: text(e.target.value) }))}/></Field>
        <Field id="simops_communication" size="full" label={t.simopsCommunication} t={t}>
          <textarea rows={2} maxLength={4000} value={content.communication ?? ''} onChange={e => setContent(c => ({ ...c, communication: text(e.target.value) }))}/></Field>
        <Field id="simops_controls" size="full" label={t.simopsControls} t={t}>
          <textarea rows={2} maxLength={4000} value={content.controls ?? ''} onChange={e => setContent(c => ({ ...c, controls: text(e.target.value) }))}/></Field>
        {editable && rows.map(r => <Field key={r.permitId} id={`simops_measure_${r.permitId}`} size="full" label={`${t.simopsMeasure}: ${r.permitNo}`} t={t}>
          <textarea rows={2} maxLength={4000} value={measure(r.permitId)} onChange={e => setMeasure(r.permitId, e.target.value)}/></Field>)}
      </fieldset>
      {editable && <RecordFormActions label={t.simopsRecordTitle} draft={<Button type="submit" variant="outline" data-action="simops-save">{t.saveDraft}</Button>}/>}
    </form>
    {review.missing.length > 0 && review.actions.includes('EDIT') && <p className="risk-note" data-state="simops-missing">{t.simopsSubmitBlocked}: {review.missing.map(m => say(t, 'r_' + m)).join(' · ')}</p>}
    {commands.length > 0 && <div className="form-sheet ptw-more">
      {commands.some(a => a === 'APPROVE' || a === 'RETURN' || a === 'REJECT') && <p className="risk-note">{t.simopsDecideHint}</p>}
      <div className="form-grid"><FormField id="ptw-simops-reason" size="full" required label={t.reason} error={short ? t.reasonShort : null}>{control =>
        <textarea {...control} rows={3} maxLength={1000} value={reason} disabled={disabled} onChange={e => setReason(e.target.value)}/>}</FormField></div>
      <EnterpriseActions align="start">{saved.note}{commands.map(a => <Button key={a} data-action={'simops-' + a.toLowerCase()}
        variant={a === 'APPROVE' || a === 'SUBMIT' ? 'default' : 'outline'}
        {...saved.step(disabled || !ready, () => a === 'SUBMIT' ? act('submit', { contentHash: review.contentHash }) : a === 'REVISE' ? act('revise', {}) : a === 'WITHDRAW' ? act('withdraw', {})
          : act('review', { decision: a, contentHash: review.contentHash }))}>{say(t, 'sra_' + a)}</Button>)}</EnterpriseActions>
    </div>}
    {commands.length === 0 && review.state === 'IN_REVIEW' && <p className="risk-note" data-state="simops-no-decision">{t.simopsNoRight}</p>}
    <h4>{t.history}</h4>
    <SimopsEvents t={t} language={language} review={review}/>
  </div>
}

// Activation re-reads the current evidence; the approver's own independence row is not asked here.
const activationOpen = (gate: PermitCheck[]) => gate.filter(g => g.key !== 'independence').every(g => g.state === 'OK')

function Reason({ t, value, onChange, disabled, required }: { t: Copy; value: string; onChange: (v: string) => void; disabled: boolean; required: boolean }) {
  return <FormField id="ptw-reason" size="full" required={required} label={t.reason} error={required && value.trim().length > 0 && value.trim().length < 10 ? t.reasonShort : null}>{control =>
    <textarea {...control} rows={3} maxLength={1000} value={value} disabled={disabled} onChange={e => onChange(e.target.value)}/>}</FormField>
}
// What an attempt to save still needs, for the step forms without a RecordForm around them.
function AttemptSummary({ check }: { check: ReturnType<typeof useFormAttempt> }) {
  return check.shown.length > 0 ? <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/> : null
}
// One step of the workflow. Its reason stands in the form around it. `saved` holds it back while the page has unsaved edits.
function StepButton({ t, record, step, reason, disabled, send, next, handback, saved }: { saved?: ReturnType<typeof useSavedSteps>; t: Copy; record: Permit; step: PermitStep; reason: string; disabled: boolean; send: Send; next?: PermitScreen; handback?: unknown }) {
  const needs = reasonSteps.includes(step), ready = !needs || reason.trim().length >= 10
  const closed = disabled || !ready || !record.actions.includes(step), run = () => void send('POST', `/${record.id}/steps`, { expectedVersion: record.version, contentHash: record.hash, action: step, reason: needs ? reason.trim() : null, handback: handback ?? null }, next)
  return <Button type="button" variant={step === 'REJECT' || step === 'CANCEL' || step === 'SUSPEND' ? 'outline' : 'default'} data-step={step} {...(saved ? saved.step(closed, run) : { disabled: closed, onClick: run })}>{say(t, 's_' + step)}</Button>
}

// ---- ptw-closeout ---------------------------------------------------------------------------------
function Closeout({ t, record, disabled, send, go }: ViewProps) {
  const [reason, setReason] = useState(''), [h, setH] = useState({ personnelAccounted: 'UNKNOWN', toolsRemoved: 'UNKNOWN', siteRestored: 'UNKNOWN', remarks: '' })
  const inPlace = record.isolations.filter(p => p.state === 'APPLIED' || p.state === 'VERIFIED')
  const steps = (['SUSPEND', 'RESUME', 'CANCEL', 'CLOSE'] as PermitStep[]).filter(s => record.actions.includes(s))
  const handback = { personnelAccounted: h.personnelAccounted, toolsRemoved: h.toolsRemoved, siteRestored: h.siteRestored, remarks: h.remarks.trim() || null }
  const stored = record.handback
  const guard = useLeaveGuard(h.remarks !== '' || [h.personnelAccounted, h.toolsRemoved, h.siteRestored].some(v => v !== 'UNKNOWN'))
  return <section className="risk-panel" aria-label={t.tab_ptw_closeout}>{guard}
    <p className="risk-note">{t.closeoutHint}</p>
    {inPlace.length > 0 && <StateMessage kind="warning" title={t.isolationStillInPlace} actions={<Button variant="outline" onClick={() => go(permitHref('ptw-isolation', record.vesselId, record.id))}>{t.tab_ptw_isolation}</Button>}>
      <ul className="ptw-reasons">{inPlace.map(p => <li key={p.id}>{p.description}</li>)}</ul></StateMessage>}
    {record.actions.includes('HANDBACK') && <div className="risk-decision form-sheet"><fieldset className="form-grid" disabled={disabled}><legend>{t.handbackTitle}</legend>
      {(['personnelAccounted', 'toolsRemoved', 'siteRestored'] as const).map(k => <fieldset key={k} className="form-choices"><legend>{say(t, 'hb_' + k)}</legend>
        {answers.map(a => <label key={a}><input type="radio" name={`ptw-${k}`} checked={h[k] === a} onChange={() => setH(x => ({ ...x, [k]: a }))}/>{say(t, 'a_' + a)}</label>)}</fieldset>)}
      <Field id="remarks" size="full" label={t.remarks} t={t}><textarea rows={2} maxLength={4000} value={h.remarks} onChange={e => setH(x => ({ ...x, remarks: e.target.value }))}/></Field></fieldset>
      <p className="risk-note">{t.handbackHint}</p>
      <RecordFormActions label={t.handbackTitle} submit={<StepButton t={t} record={record} step="HANDBACK" reason="" disabled={disabled} send={send} handback={handback}/>}/>
    </div>}
    {stored && <div className="record-plain"><RecordFacts data-testid="handback" groups={[{ title: t.handbackTitle, items: [...(['personnelAccounted', 'toolsRemoved', 'siteRestored'] as const).map(k => ({ label: say(t, 'hb_' + k),
      value: <Badge tone={stored[k] === 'YES' ? 'success' : stored[k] === 'NO' ? 'danger' : 'unknown'}>{say(t, 'a_' + stored[k])}</Badge> })), ...stored.remarks ? [{ label: t.remarks, value: stored.remarks, size: 'full' as const }] : []] }]}>
      {record.handbackByYou && <p className="risk-note">{t.closeByOther}</p>}</RecordFacts></div>}
    {steps.length > 0 && <div className="risk-decision form-sheet"><div className="form-grid"><Reason t={t} value={reason} onChange={setReason} disabled={disabled} required/></div>
      <EnterpriseActions align="start">{steps.map(s => <StepButton key={s} t={t} record={record} step={s} reason={reason} disabled={disabled} send={send}/>)}</EnterpriseActions></div>}
    {steps.length === 0 && !record.actions.includes('HANDBACK') && <p>{say(t, 'st_' + record.state)}</p>}
  </section>
}

function History({ t, language, record }: { t: Copy; language: Locale; record: Permit }) {
  const [open, setOpen] = useState(false)
  const rows = useMemo(() => open ? record.events : record.events.slice(0, 5), [open, record.events])
  return <section className="risk-panel" aria-label={t.history}><h3>{t.history}</h3>
    <ol className="risk-list">{rows.map(e => <li key={e.revision} data-action={e.action}>{when(language, e.recordedAt, t)} · {say(t, 'ev_' + e.action, say(t, 's_' + e.action))} · {say(t, 'st_' + e.state)}{e.actorIsYou ? ' · ' + t.you : ''}
      {e.reason && <div className="risk-note risk-text">{e.reason}</div>}</li>)}</ol>
    {record.events.length > 5 && <Button variant="link" onClick={() => setOpen(o => !o)}>{open ? t.showLess : t.showAll}</Button>}
  </section>
}
