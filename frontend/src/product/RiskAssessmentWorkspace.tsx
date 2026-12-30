import { localizedText } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader';
import { EnterpriseActions } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { assessmentPath, decodeRiskAssessment, emptyAssessment, emptyControl, emptyHazard, failureKind, freezeRiskCommand, riskApi, riskLinkField, riskLinkKinds, riskParticipantRoles, riskWorkTypes,
  sendAssessmentCommand, splitList, textOrNull, type RiskApplicableTemplates, type RiskAssessment, type RiskAssessmentContent, type RiskAssessmentPage, type RiskAttempt,
  type RiskCapabilities, type RiskLinkRequest, type RiskMethod, type RiskRating } from './risk-api'
import { RiskBanner, RiskField, RiskRatingResult, RiskReason, RiskState, RiskTriState, reasonValid, riskCopy, type RiskCopy, type RiskIssue } from './RiskWorkspaceParts'
import { RecordReferenceSelect, ReferenceNames, ReferenceText, linkRefusal } from './RecordReferences'
import { personText } from './SafetyEventEvidence'
import { ControlBarrierFields, ControlMatrix, ResidualPreview, pruneEvidence, type EvidenceOption } from './RiskControlMatrix'
import { recordCopy } from './SafetyRecords'
import type { SafetyPerson } from './safety-event-files-api'
import './risk-workspace.css'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { codeLabel } from '../lib/code-label'
import { presentTitle } from '../lib/synthetic-text'
import { businessProblemMessage, problemText } from './request-problem'
import { RecordFacts, RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, StepProgress, invalidProps, linearSteps, patternText, useFormAttempt } from '../components/patterns'
import { navigateTo } from './app-navigation';
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { useNoticeFocus } from './FormField'
import { useLeaveGuard } from './use-leave-guard'
import { RecordHead } from './OperationRecordView'
import { pathListHref, pathOpener, pathRecordHref, readPathRecord, type PathRecord } from './operation-record-route'
import { occurring } from './ListGrid'
import { OperationGrid, operationCopy } from './OperationGrid'
import { StateMessage } from '../components/ui/state-message'
import { RiskAssessmentOfflinePanel, RiskOutboxNotice, riskOfflineCopy, riskOfflineFailure } from './RiskAssessmentOfflinePanel'
import { changedEffectivenessClaims, newEffectivenessClaims, riskQueuedDraft, type RiskAssessmentOfflineApplication, type RiskPending } from './risk-assessment-offline'
import { forgetRiskAttempt, pendingRiskAttempts, riskOutcomeUnknown, storeRiskAttempt, type RiskOutboxEntry, type RiskOutboxOwner } from './risk-command-outbox'
import type { GridColumn } from '../components/patterns'

// DEV-105 / T-RISK2-001 risk-assessment screen (18.01 row 106; 50.01 Rev3 §5-6). Server state is
// authoritative: approval, acknowledgement and rating badges come from the owning API only.
// UX-SAFETY-GRID: a vessel shows the same grid filtered to it. An assessment opens read only and `mode=edit` opens its form; it has no cancel step.
export type RiskRoute = PathRecord
export function readRiskRoute(location: { pathname: string; search: string }): RiskRoute {
  const match = /^\/app\/risk-assessment(?:\/([0-9a-fA-F-]{36}))?\/?$/.exec(location.pathname)
  const params = new URLSearchParams(location.search), id = params.get('id')
  const vessel = match?.[1] && isGuid(match[1].toLowerCase()) ? match[1].toLowerCase() : null
  // OP-01: ?new=1 on a vessel opens the empty form (the all-vessel list asks for the vessel first).
  const record = vessel && id && isGuid(id.toLowerCase()) ? id.toLowerCase() : null, { mode, list } = readPathRecord(params, record)
  return { vessel, id: record, create: !!vessel && !id && params.get('new') === '1', ...(mode === 'edit' ? { mode } : {}), ...(list ? { list } : {}) }
}
// A link as the shared picker writes it: module:record@revision.
const linkToken = (l: { kind: string; id: string; revision: number }) => `${riskLinkField[l.kind]?.source ?? 'unknown'}:${l.id}@${l.revision}`
const linkRequest = (l: LinkDraft): RiskLinkRequest => ({ kind: l.kind, id: l.token.slice(l.token.indexOf(':') + 1, l.token.indexOf('@')) })
const linkFacts = (links: readonly LinkDraft[]) => links.filter(l => l.token && riskLinkField[l.kind]).map(l => ({ [riskLinkField[l.kind].field]: { state: 'Known', value: l.token } }))
// The Evidence links a control may name as its evidence (UAT-RISK-02).
const evidenceOptions = (links: readonly LinkDraft[]): EvidenceOption[] => links.filter(l => l.kind === 'Evidence' && l.token).map(l => ({ id: linkRequest(l).id, token: l.token }))
const word = (t: RiskCopy, prefix: string, code: string) => (t as Readonly<Record<string, string>>)[prefix + code] ?? code
const fieldWord = (t: RiskCopy, field: string) => field === 'participants' ? t.participants : word(t, 'lk_', Object.keys(riskLinkField).find(k => riskLinkField[k].field === field) ?? field)
const blockerText = (t: RiskCopy, code: string) => code.startsWith('link_') ? `${fieldWord(t, code.slice(5))}: ${t.linkBroken}` : code
const path = '/app/risk-assessment', href = (route: RiskRoute) => pathRecordHref(path, route)

type LinkDraft = { kind: string; token: string }
type FleetRow = RiskAssessmentPage['items'][number]
// At most this many pages of 25 are read for the all-vessel list; past it the vessel filter narrows the list.
const fleetPages = 8
type Loaded = { user: Session; people?: SafetyPerson[] | null; caps?: RiskCapabilities; page?: RiskAssessmentPage; record?: RiskAssessment; methods: RiskMethod[]
  fleet?: { items: FleetRow[]; vessels: RiskAssessmentPage['vessels']; truncated: boolean } }
// queued: the device-queued offline change this editor opened from (QA OFF-06 #1), null = the server copy or a new draft.
type Editor = { id: string; assessmentNo: string; content: RiskAssessmentContent; links: LinkDraft[]; record: RiskAssessment | null; template: { id: string; revision: number } | null
  queued: { commandId: string; capturedAt: string } | null }
const blankEditor = (): Editor => ({ id: crypto.randomUUID(), assessmentNo: '', content: emptyAssessment(), links: [], record: null, template: null, queued: null })
const recordEditor = (r: RiskAssessment): Editor => ({ id: r.id, assessmentNo: r.assessmentNo, content: structuredClone(r.content), links: r.links.map(l => ({ kind: l.kind, token: linkToken(l) })), record: r, template: null, queued: null })
// A link of a queued capture keeps its pinned revision when the read still names it (else it is shown by id until re-chosen).
const capturedLink = (l: RiskLinkRequest, record: RiskAssessment): LinkDraft => {
  const known = record.links.find(x => x.kind === l.kind && x.id === l.id)
  return { kind: l.kind, token: known ? linkToken(known) : `${riskLinkField[l.kind]?.source ?? 'unknown'}:${l.id}@0` }
}
// QA OFF-06 #4: rejected offline content reopened as a NEW draft. A PASS effectiveness is a statement about the old record:
// it starts as UNKNOWN again (never silently effective); linked records are chosen again (their revisions are not kept).
const reopenedContent = (c: RiskAssessmentContent): RiskAssessmentContent => ({ ...structuredClone(c),
  hazards: c.hazards.map(h => ({ ...structuredClone(h), controls: h.controls.map(x => x.effectiveness === 'PASS' ? { ...structuredClone(x), effectiveness: 'UNKNOWN' } : structuredClone(x)) })) })
// QA OFF-06 #6: what a waiting command does, named with the workspace's own action words; workflow steps need a re-confirmation.
function outboxAction(a: RiskAttempt, t: RiskCopy): { text: string; decision: boolean } {
  const step = /^hse\/risk-assessments(?:\/[0-9a-f-]{36}(?:\/([a-z]+))?)?\?/.exec(a.path)?.[1]
  let body: Record<string, unknown> = {}; try { body = JSON.parse(a.body) as Record<string, unknown> } catch { /* unreadable body: named generically */ }
  if (!step) return { text: a.method === 'POST' ? t.newAssessment : t.edit, decision: false }
  const text = step === 'submit' ? t.submit : step === 'amend' ? t.amend : step === 'review' ? body.decision === 'APPROVE' ? t.approve : t.returnAction
    : step === 'acknowledgements' ? body.choice === 'ACK' ? t.acknowledge : t.dispute : step
  return { text, decision: true }
}

export function RiskAssessmentWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readRiskRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readRiskRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/risk-assessment(?:\/|$|\?)/.test(target)) leaveThen(() => { window.history.pushState(null, '', target); setRoute(readRiskRoute(window.location)) })
    else navigateTo(target)
  }, [])
  return <RiskAssessmentSurface key={route.vessel ?? 'fleet'} route={route} language={language} onLanguage={setLanguage} onNavigate={navigate}/>
}

function RiskAssessmentSurface({ route, language, onLanguage, onNavigate }: { route: RiskRoute; language: AppLocale; onLanguage: (value: AppLocale) => void; onNavigate: (href: string) => void }) {
  const t = riskCopy[language]
  const title = localizedText(language, 'pairs.m_2ba46e791f65fb5f')
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [editor, setEditor] = useState<Editor | null>(null), [issue, setIssue] = useState<RiskIssue>(null), [refused, setRefused] = useState<ApiError | null>(null), [busy, setBusy] = useState(false)
  const [outbox, setOutbox] = useState<RiskOutboxEntry[]>([]), [offline, setOffline] = useState(typeof navigator !== 'undefined' && navigator.onLine === false)
  const [templates, setTemplates] = useState<RiskApplicableTemplates | null>(null)
  // OFF-06 (RAD-001-AC3): a device prepared online keeps an encrypted queue of draft captures for this vessel.
  const [offlineApp, setOfflineApp] = useState<RiskAssessmentOfflineApplication | null>(null), [offlineRows, setOfflineRows] = useState<RiskPending[]>([])
  const [offlineNotice, setOfflineNotice] = useState<string | null>(null)
  useEffect(() => () => offlineApp?.close(), [offlineApp])
  const vesselApp = offlineApp?.context.vesselId === route.vessel ? offlineApp : null, vesselRows = vesselApp ? offlineRows : []
  const capture = offline && !!vesselApp && vesselApp.active()
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      const user = await readSession(controller.signal)
      const vessel = route.vessel, read = (offset: number) => vessel ? riskApi.list(vessel, offset, controller.signal) : riskApi.listAll(offset, controller.signal)
      const fleetOf = async (first: RiskAssessmentPage) => {
        const items: FleetRow[] = [...first.items]; let page = first, pages = 1
        while (page.hasMore && pages < fleetPages) { page = await read(items.length); items.push(...page.items); pages++ }
        return { items, vessels: page.vessels.filter(v => vessel === null || v.id === vessel), truncated: page.hasMore }
      }
      if (!route.vessel) return { user, methods: [], fleet: await fleetOf(await read(0)) } as Loaded
      const [caps, page, methods, people] = await Promise.all([riskApi.capabilities(route.vessel, controller.signal), riskApi.list(route.vessel, 0, controller.signal),
        riskApi.methods(controller.signal).then(m => m.items).catch(() => [] as RiskMethod[]), riskApi.people(route.vessel, controller.signal).catch(() => null)])
      const record = route.id ? await riskApi.read(route.vessel, route.id, controller.signal) : undefined
      return { user, caps, page, methods, record, people, fleet: route.id || route.create ? undefined : await fleetOf(page) } as Loaded
    })().then(value => { if (!controller.signal.aborted) { setFailed(null); setLoaded(value)
        // OFF-06: a frozen command whose outcome was unknown before a reload or tab close is offered again, unchanged (same key).
        const owner = outboxOwner(value.user, route.vessel)
        if (owner) void pendingRiskAttempts(owner).then(list => { if (!controller.signal.aborted) setOutbox(current => [...current, ...list.filter(e => !current.some(c => c.attempt.key === e.attempt.key))]) }).catch(() => undefined)
        // OP-01: the all-vessel list's New opens this vessel's empty form when the capabilities say the reader may write here.
        if (route.create && value.caps?.canWrite) setEditor(current => current ?? blankEditor())
        else if (route.mode === 'edit' && value.record?.canEdit) setEditor(recordEditor(value.record)) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.vessel, route.id, route.create, route.mode, attempt])
  // Another address (Back, a row, the list) never keeps the form of the last one.
  const place = `${route.id}:${route.create}:${route.mode}`, [shown, setShown] = useState(place)
  if (shown !== place) { setShown(place); setEditor(null) }
  const reload = () => { setFailed(null); setIssue(null); setRefused(null); setEditor(null); setAttempt(n => n + 1) }

  const owner = loaded ? outboxOwner(loaded.user, route.vessel) : null
  const forget = async (key: string) => { if (owner) await forgetRiskAttempt(owner, key).catch(() => undefined); setOutbox(list => list.filter(e => e.attempt.key !== key)) }
  const execute = async (entry: RiskOutboxEntry) => {
    if (!loaded?.user.csrfToken || !route.vessel) return
    const frozen = entry.attempt
    setBusy(true); setIssue(null); setRefused(null)
    // Durable first: the frozen command is sealed on the device before it is sent, so a reload or closed tab cannot lose it.
    if (owner) await storeRiskAttempt(owner, frozen, entry).catch(() => undefined)
    try {
      const saved = decodeRiskAssessment(await sendAssessmentCommand(frozen, loaded.user.csrfToken, new AbortController().signal), route.vessel)
      await forget(frozen.key); releaseLeaveGuards(); setEditor(null)
      // Receipt confirmed: keep the canonical resource identity in the URL before any re-read.
      onNavigate(href({ vessel: route.vessel, id: saved.id, list: route.list })); setLoaded(current => current ? { ...current, record: saved } : current); setAttempt(n => n + 1)
    } catch (error) {
      const kind = failureKind(error); setIssue(kind); setRefused(error instanceof ApiError ? error : null)
      // QA OFF-06 #7: the same key/body is kept (in memory and sealed on the device) while the outcome is unknown (transport,
      // 5xx, 503 command_outcome_withheld, timeout, rate limit, ended session); only a definitive answer forgets it.
      if (riskOutcomeUnknown(error)) setOutbox(list => list.some(e => e.attempt.key === frozen.key) ? list : [...list, entry])
      else await forget(frozen.key)
    } finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => {
    if (!route.vessel) return
    const no = (body as { assessmentNo?: unknown }).assessmentNo
    void execute({ attempt: freezeRiskCommand(method, assessmentPath(route.vessel, suffix), body, route.vessel), storedAt: new Date().toISOString(),
      label: typeof no === 'string' ? no : loaded?.record?.assessmentNo ?? null })
  }
  const discardWaiting = async (key: string) => { await forget(key); setIssue(null) }
  // Offline on a prepared device: a new draft or a DRAFT edit goes to the encrypted device queue; nothing else is captured.
  const o = riskOfflineCopy[language]
  const captureOffline = async (next: Editor) => {
    const app = vesselApp; if (!app || !route.vessel) return
    setBusy(true); setOfflineNotice(null)
    try {
      if (next.template) throw new Error('template_online')
      if (next.record && next.record.state !== 'DRAFT') throw new Error('returned_online')
      if (changedEffectivenessClaims(next.record?.content ?? null, next.content).length > 0) throw new Error('effectiveness_changed')
      if (newEffectivenessClaims(next.record?.content ?? null, next.content).length > 0) throw new Error('effectiveness_online')
      const linked = next.links.map(linkRequest)
      if (next.record) await app.captureEdit({ id: next.record.id, version: next.record.version, revision: next.record.revision }, next.content, linked, next.queued?.commandId)
      else await app.captureCreate(next.assessmentNo, next.content, linked, next.id)
      setOfflineRows(await app.captures()); releaseLeaveGuards(); setEditor(null); setOfflineNotice(o.savedLocally)
    } catch (error) {
      const m = error instanceof Error ? error.message : ''
      setOfflineNotice(m === 'template_online' ? o.templateOnline : m === 'returned_online' ? o.returnedOnline : m === 'effectiveness_online' ? o.effectivenessOnline
        : m === 'effectiveness_changed' ? o.effectivenessChanged : riskOfflineFailure(o, error))
    } finally { setBusy(false) }
  }

  const record = loaded?.record?.id === route.id ? loaded?.record : undefined, caps = loaded?.caps, back = pathListHref(path, route), open = pathOpener(path, route.vessel, onNavigate)
  // Without a connection the form opens in place: its address would need the server.
  const mayWrite = !!caps?.canWrite && (!offline || capture), startNew = () => offline ? setEditor(blankEditor()) : open(route.vessel!, 'new')
  const closeEditor = () => leaveThen(() => { setEditor(null); if (!offline && route.create) onNavigate(back); else if (!offline && route.mode) onNavigate(href({ vessel: route.vessel, id: route.id, list: route.list })) })
  // QA OFF-06 #1: offline, a DRAFT with a queued change on this device is edited from that queued content, never the server copy.
  const openEditor = (r: RiskAssessment) => {
    const queued = capture ? riskQueuedDraft(vesselRows, r.id, r.version) : undefined
    if (!offline) { onNavigate(href({ vessel: route.vessel, id: r.id, mode: 'edit', list: route.list })); return }
    const server = recordEditor(r)
    setEditor(queued ? { ...server, content: structuredClone(queued.capture.content ?? r.content), links: queued.capture.links ? queued.capture.links.map(l => capturedLink(l, r)) : server.links,
      queued: { commandId: queued.commandId, capturedAt: queued.capture.capturedAt } } : server)
  }
  const reopen = (row: RiskPending) => {
    if (!row.capture.content) return
    setEditor({ ...blankEditor(), content: reopenedContent(row.capture.content) }); setOfflineNotice(o.reopened)
  }
  // B1: a new assessment on a retired vessel is refused (409 vessel_retired) with the shared problem wording.
  const refusal = refused?.code === 'vessel_retired' ? businessProblemMessage(refused.code, language) : linkRefusal(refused, field => fieldWord(t, field), language)
  const missing = refused && Object.keys(refused.errors).length > 0 ? Object.keys(refused.errors) : record?.blockers
  // What a refused save said stands above the form; it takes the focus, because Save stands at the end of the form.
  const notice = useNoticeFocus(refused ?? (issue === 'offline' ? null : issue))
  const description = <span className="risk-gate-notice">{t.gateNotice}</span>
  // DESIGN-D2: the shared shell wrapper (layout + U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={route.vessel} language={language} onLanguageChange={onLanguage} onNavigate={onNavigate} title={title} mainId="risk-main"/>
    <main id="risk-main" tabIndex={-1} className="risk-workspace">
      <ListHeader language={language} title={title} description={description} note="risk" onRefresh={!route.id && !route.create && !editor ? reload : undefined} refreshDisabled={busy || offline}
        context={route.vessel && !route.id && !route.create && !editor && <Button variant="link" onClick={() => onNavigate('/app/risk-assessment')}>{operationCopy(language).backToAll}</Button>}/>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {offline && capture && <StateMessage kind="offline" title={o.offlineDraftText}/>}
      {offline && <StateMessage kind="offline" title={o.onlineOnly} data-testid="risk-steps-offline"/>}
      {offlineNotice && <StateMessage kind="info" title={offlineNotice} data-testid="risk-offline-notice"/>}
      {outbox.length > 0 && !busy && <RiskOutboxNotice language={language} busy={busy} online={!offline}
        entries={outbox.map(e => ({ key: e.attempt.key, storedAt: e.storedAt, assessment: e.label, ...outboxAction(e.attempt, t) }))}
        onSend={key => { const entry = outbox.find(e => e.attempt.key === key); if (entry) void execute(entry) }} onDiscard={key => void discardWaiting(key)}/>}
      <div ref={notice} tabIndex={-1}>{refusal ? <div className="risk-banner risk-banner-error" role="alert"><p>{refusal}</p></div> : <RiskBanner issue={issue === 'offline' ? null : issue} t={t} onReload={reload} missing={issue === 'incomplete' ? missing?.map(b => blockerText(t, b)) : undefined}/>}</div>
      {failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 0 ? t.offline : problemText(failed, t.error)}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : route.vessel && editor ? <><RecordHead language={language} nav={{ back, go: href => leaveThen(() => { setEditor(null); onNavigate(href) }) }} title={editor.record ? `${editor.record.assessmentNo} · ${editor.record.content.title ?? t.unknown}` : t.newAssessment}/><AssessmentEditor editor={editor} caps={caps!} methods={loaded.methods} people={loaded.people ?? null} me={loaded.user.actorId ?? null} language={language} t={t} busy={busy || offline && !capture} offline={offline} vessel={route.vessel} templates={templates}
            onTemplates={workType => riskApi.applicable(route.vessel!, workType, new AbortController().signal).then(setTemplates).catch(() => setTemplates({ vesselId: route.vessel!, items: [] }))}
            onCancel={closeEditor} onSave={next => offline ? void captureOffline(next) : next.record
              ? command('PUT', '/' + next.record.id, { expectedVersion: next.record.version, content: next.content, links: next.links.map(linkRequest) })
              : command('POST', '', next.template ? { id: next.id, assessmentNo: next.assessmentNo, content: null, links: next.links.map(linkRequest), templateId: next.template.id, templateRevision: next.template.revision }
                : { id: next.id, assessmentNo: next.assessmentNo, content: next.content, links: next.links.map(linkRequest) })}/></>
        : route.create ? <><RecordHead language={language} nav={{ back, go: onNavigate }} title={t.newAssessment}/>{caps && !caps.canWrite && <p role="note">{t.forbidden}</p>}</>
        : route.id ? record && caps ? <AssessmentDetail record={record} caps={caps} people={loaded.people ?? null} language={language} t={t} busy={busy || offline} editBusy={busy || offline && !(capture && record.state === 'DRAFT')} nav={{ back, go: onNavigate }} onEdit={() => openEditor(record)} onCommand={command}/> : <p role="status">{t.loading}</p>
        : loaded.fleet ? <FleetAssessments fleet={loaded.fleet} language={language} t={t} open={open} onNew={!route.vessel ? v => open(v, 'new') : mayWrite ? startNew : null}
            onVessel={route.vessel ? undefined : v => onNavigate(href({ vessel: v, id: null }))}/> : <p role="status">{t.loading}</p>}
      {route.vessel && loaded && caps && (caps.offlineDraft === 'CONFIGURED_UNVERIFIED' || vesselApp) &&
        <RiskAssessmentOfflinePanel vessel={route.vessel} language={language} online={!offline} app={vesselApp} rows={vesselRows} onApp={setOfflineApp} onRows={setOfflineRows}
          onReopen={caps.canWrite && !editor && (!offline || capture) ? reopen : undefined}
          labels={Object.fromEntries([...(loaded.page?.items ?? []).map(i => [i.id, i.assessmentNo]), ...(record ? [[record.id, record.assessmentNo]] : [])])} onSynced={() => setAttempt(n => n + 1)}/>}
    </main>
  </div>
}

// The opaque device outbox binding: the signed-in person on this vessel (null when unknown; nothing is then stored).
function outboxOwner(user: Session, vessel: string | null): RiskOutboxOwner | null {
  return vessel && user.authenticated && user.tenantId && user.actorId && isGuid(user.tenantId) && isGuid(user.actorId) ? { tenantId: user.tenantId, actorId: user.actorId, vesselId: vessel } : null
}

function FleetAssessments({ fleet, language, t, open, onNew, onVessel }: { fleet: NonNullable<Loaded['fleet']>; language: AppLocale; t: RiskCopy; open: ReturnType<typeof pathOpener>; onNew: ((vessel: string) => void) | null; onVessel?: (vessel: string) => void }) {
  const o = operationCopy(language)
  const columns: GridColumn<FleetRow>[] = [
    { key: 'assessmentNo', header: t.assessmentNo, value: r => r.assessmentNo, sortable: true },
    { key: 'title', header: o.title, value: r => r.title, cell: r => presentTitle(r.title) ?? t.unknown },
    { key: 'state', keep: true, header: patternText('status'), value: r => r.state, sortable: true, cell: r => <RiskState value={r.state} t={t}/>,
      filter: { kind: 'select', options: [...new Set(fleet.items.map(r => r.state))].map(s => ({ value: s, label: word(t, 'st_', s) })) } },
    { key: 'stopWork', header: t.stopWork, value: r => r.stopWorkRequired === null ? 'UNKNOWN' : String(r.stopWorkRequired),
      cell: r => r.stopWorkRequired === null ? <span className="risk-badge risk-badge-unknown">{t.unknown}</span> : r.stopWorkRequired ? t.yes : t.no,
      filter: occurring(fleet.items, r => r.stopWorkRequired === null ? 'UNKNOWN' : String(r.stopWorkRequired), v => v === 'UNKNOWN' ? t.unknown : v === 'true' ? t.yes : t.no) },
    { key: 'savedAt', header: o.savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
  ]
  return <OperationGrid id="risk-assessment" label={patternText('recordList')} language={language} rows={fleet.items} vessels={fleet.vessels} columns={columns}
    rowLabel={r => `${r.assessmentNo} ${r.vesselCode}`} truncated={fleet.truncated} emptyText={t.empty}
    onOpen={r => open(r.vesselId, r.id)} onNew={onNew} onVessel={onVessel}
    extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') }]}/>
}

// Record flow of an assessment. The last step is named by its human action ("Approve (human review record)"), never as
// an approved state while the record is not approved; a returned record is back with the preparer.
const riskFlow = ['DRAFT', 'IN_REVIEW', 'APPROVED'] as const
function riskSteps(state: string, t: RiskCopy) {
  const at = state === 'RETURNED' ? 'DRAFT' : state
  return linearSteps(riskFlow, (riskFlow as readonly string[]).includes(at) ? at as typeof riskFlow[number] : null,
    s => s === 'APPROVED' ? t.approve : word(t, 'st_', s), { finished: state === 'APPROVED' })
}

// busy: every workflow step (online only); editBusy: the draft edit (also offline on a prepared device for a DRAFT).
function AssessmentDetail({ record, caps, people, language, t, busy, editBusy, nav, onEdit, onCommand }: { record: RiskAssessment; caps: RiskCapabilities; people: SafetyPerson[] | null; language: AppLocale; t: RiskCopy; busy: boolean; editBusy: boolean; nav: { back: string; go: (href: string) => void }; onEdit: () => void;
  onCommand: (method: 'POST' | 'PUT', suffix: string, body: unknown) => void }) {
  const [reason, setReason] = useState('')
  const c = record.content
  const ackKey = ('ack_' + record.acknowledgementState) as keyof RiskCopy
  const name = (id: string) => personText(id, people, language), links = record.links.map(l => ({ kind: l.kind, token: linkToken(l) }))
  // The answer of one person on the approved revision. Before the approval nobody is asked.
  const answer = (id: string) => record.state !== 'APPROVED' ? null : word(t, 'pa_', record.acknowledgements.find(a => a.actorId === id && a.revision === record.revision)?.choice ?? 'PENDING')
  return <section className="risk-panel risk-detail" aria-label={`${record.assessmentNo} · ${c.title ?? t.unknown}`}>
    <RecordHead language={language} nav={nav} title={`${record.assessmentNo} · ${c.title ?? t.unknown}`} edit={record.canEdit && !editBusy ? onEdit : null}
      actions={record.canSubmit && <Button type="button" size="sm" disabled={busy} onClick={() => onCommand('POST', `/${record.id}/submit`, { expectedVersion: record.version, contentHash: record.hash })}>{t.submit}</Button>}/>
    <StepProgress label={patternText('lifecycle')} steps={riskSteps(record.state, t)}/>
    <p><RiskState value={record.state} t={t}/> {t.revision} {record.revision}{record.approvedRevision ? ` · ${t.st_APPROVED} ${record.approvedRevision}` : ''}</p>
    <p className="risk-ack" data-state={record.acknowledgementState}>{t[ackKey] as string}</p>
    {!record.method && <p className="risk-note">{t.methodUnconfigured}</p>}
    <div className="record-plain"><RecordFacts groups={[{ items: [
      { key: 'context', label: t.operationContext, value: c.operationContext ?? t.unknown, size: 'full' },
      { key: 'type', label: t.workType, value: c.workType ? codeLabel(c.workType, language) : t.unknown },
      { key: 'method', label: t.method, value: record.method ? `${record.method.code} r${record.method.revision}` : t.methodMissing },
      { key: 'stop', label: t.stopWork, value: c.stopWorkRequired === null ? t.unknown : c.stopWorkRequired ? t.yes : t.no },
    ] }]}/></div>
    {c.stopWorkConditions.length > 0 && <ul>{c.stopWorkConditions.map(s => <li key={s.id}>{s.description}</li>)}</ul>}
    <h3>{t.hazards}</h3>
    {c.hazards.length === 0 ? <p>{t.empty}</p> : <ol className="risk-hazards">{c.hazards.map(h => {
      const result = record.results.find(r => r.hazardId === h.id)
      return <li key={h.id}><strong>{h.description}</strong>{h.step && <span> · {h.step}</span>}
        <p>{t.consequences}: {h.consequences.join('; ') || t.unknown}</p>
        <p>{t.initialRisk}: {result ? <RiskRatingResult result={result.initial} t={t}/> : t.notAssessed}</p>
        <ControlMatrix hazard={h} residual={result?.residual ?? null} basis={result?.residualBasis ?? null} review={result?.residualReviewRequired ?? true} evidence={evidenceOptions(links)} vessel={record.vesselId} t={t}/>
        {h.barrierRefs.length > 0 && <p>{t.barriers}: {h.barrierRefs.join(', ')}</p>}
      </li>
    })}</ol>}
    {c.participants.length > 0 && <><h3>{t.participants}</h3><ul data-testid="risk-participants">{c.participants.map(p => <li key={p.actorId + p.role}>{word(t, 'pr_', p.role)}: {name(p.actorId)}{answer(p.actorId) && ` · ${answer(p.actorId)}`}</li>)}</ul></>}
    {record.links.length > 0 && <ReferenceNames vessel={record.vesselId} kind="Risk" records={linkFacts(links)}><h3>{t.links}</h3><ul>{record.links.map((l, i) => <li key={l.kind + l.id} data-currency={l.currency}>{word(t, 'lk_', l.kind)}: <ReferenceText field={riskLinkField[l.kind]?.field ?? ''} value={links[i].token}/> · {t.revision} {l.revision}
      {l.currency === 'STALE' && <span className="risk-badge risk-badge-unknown">{t.linkStale}</span>}{l.currency === 'UNAVAILABLE' && <span className="risk-badge risk-badge-unknown">{t.linkUnavailable}</span>}</li>)}</ul></ReferenceNames>}
    {record.blockers.length > 0 && record.state !== 'APPROVED' && <><h3>{t.blockers}</h3><ul>{record.blockers.map(b => <li key={b}>{b.startsWith('link_') ? blockerText(t, b) : <SystemValue value={b}/>}</li>)}</ul></>}
    {(record.canReview || record.canAmend || record.canAcknowledge) && <div className="risk-decision form-sheet">
      <div className="form-grid"><RiskReason value={reason} onChange={setReason} t={t}/></div>
      <EnterpriseActions>
        {record.canReview && caps.canApprove && <><Button disabled={busy || !reasonValid(reason)} onClick={() => onCommand('POST', `/${record.id}/review`, { expectedVersion: record.version, contentHash: record.hash, decision: 'APPROVE', reason })}>{t.approve}</Button>
          <Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand('POST', `/${record.id}/review`, { expectedVersion: record.version, contentHash: record.hash, decision: 'RETURN', reason })}>{t.returnAction}</Button></>}
        {record.canAmend && <Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand('POST', `/${record.id}/amend`, { expectedVersion: record.version, reason })}>{t.amend}</Button>}
        {record.canAcknowledge && <><Button disabled={busy} onClick={() => onCommand('POST', `/${record.id}/acknowledgements`, { revision: record.revision, contentHash: record.hash, choice: 'ACK', reason: reasonValid(reason) ? reason : null })}>{t.acknowledge}</Button>
          <Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand('POST', `/${record.id}/acknowledgements`, { revision: record.revision, contentHash: record.hash, choice: 'DISPUTE', reason })}>{t.dispute}</Button></>}
      </EnterpriseActions>
    </div>}
    {record.decisions.length > 0 && <><h3>{t.decisions}</h3><ul>{record.decisions.map(d => <li key={d.id}>{d.decision === 'APPROVE' ? t.st_APPROVED : d.decision === 'RETURN' ? t.st_RETURNED : d.decision} · {t.revision} {d.revision} · {name(d.actorId)} · {d.decidedAt}<br/>{d.reason}</li>)}</ul></>}
    {record.acknowledgements.length > 0 && <><h3>{t.acknowledgements}</h3><ul>{record.acknowledgements.map(a => <li key={a.actorId + a.revision}>{word(t, 'pa_', a.choice)} · {t.revision} {a.revision} · {name(a.actorId)} · <DateTimeText value={a.recordedAt}/>{a.reason ? ` · ${a.reason}` : ''}</li>)}</ul></>}
    <details><summary>{t.revisions}</summary><ul>{record.revisions.map(r => <li key={r.revision}>r{r.revision} · <RiskState value={r.state} t={t}/> · <SystemValue value={r.reasonCode}/> · <DateTimeText value={r.savedAt}/></li>)}</ul></details>
  </section>
}

function AssessmentEditor({ editor, caps, methods, people, me, language, t, busy, offline, vessel, templates, onTemplates, onCancel, onSave }: { editor: Editor; caps: RiskCapabilities; methods: RiskMethod[]; people: SafetyPerson[] | null; me: string | null; language: AppLocale; t: RiskCopy;
  busy: boolean; offline: boolean; vessel: string; templates: RiskApplicableTemplates | null; onTemplates: (workType: string | null) => void; onCancel: () => void; onSave: (editor: Editor) => void }) {
  const [state, setState] = useState(editor), guard = useLeaveGuard(JSON.stringify(state) !== JSON.stringify(editor))
  const c = state.content
  const set = (patch: Partial<RiskAssessmentContent>) => setState(s => ({ ...s, content: { ...s.content, ...patch } }))
  const method = methods.find(m => m.id === c.methodId && m.status === 'PUBLISHED')
  const setHazard = (index: number, patch: Partial<RiskAssessmentContent['hazards'][number]>) => set({ hazards: c.hazards.map((h, i) => i === index ? { ...h, ...patch } : h) })
  const r = recordCopy[language], setPerson = (index: number, patch: Partial<RiskAssessmentContent['participants'][number]>) => set({ participants: c.participants.map((p, i) => i === index ? { ...p, ...patch } : p) })
  const setLink = (index: number, value: LinkDraft) => setState(s => ({ ...s, links: s.links.map((y, j) => j === index ? value : y) })), once = (keys: string[]) => new Set(keys).size === keys.length
  // New people are chosen from the accounts that can acknowledge; a person of an older version stays in the list.
  const choices = (id: string) => [...(people ?? []).filter(p => p.canOwn || p.id === me || p.id === id).map(p => p.id), ...(id && !people?.some(p => p.id === id) ? [id] : [])]
  // The same rules as `open` below, so that a refused save always names its fields; the stop-work fields belong to the form without a template.
  const valid = isGuid(vessel) && (state.record !== null || state.assessmentNo.trim().length > 0) && (state.template !== null || c.hazards.every(h => h.description.trim() && h.controls.every(x => x.description.trim()))) &&
    c.participants.every(p => isGuid(p.actorId)) && once(c.participants.map(p => p.actorId + p.role)) && state.links.every(l => l.token) && once(state.links.map(l => l.kind + linkRequest(l).id)) && (state.template !== null || !(c.stopWorkRequired === false && c.stopWorkConditions.length > 0))
  const evidence = evidenceOptions(state.links)
  const codes = (kind: 'likelihoods' | 'severities') => method ? method.content[kind] : []
  const rating = (index: number, which: 'initial' | 'residual') => {
    const h = c.hazards[index], r = h[which]
    const put = (value: RiskRating) => setHazard(index, which === 'initial' ? { initial: value } : { residual: value })
    return <fieldset><legend>{which === 'initial' ? t.initialRisk : t.residualRisk}</legend><div className="form-grid">
      <RiskField label={t.likelihood}><select disabled={!method} value={r.likelihood ?? ''} onChange={e => put({ ...r, likelihood: textOrNull(e.target.value) })}>
        <option value="">{t.unknown}</option>{codes('likelihoods').map(x => <option key={x.code} value={x.code}>{x.code} · {x.label}</option>)}</select></RiskField>
      <RiskField label={t.severity}><select disabled={!method} value={r.severity ?? ''} onChange={e => put({ ...r, severity: textOrNull(e.target.value) })}>
        <option value="">{t.unknown}</option>{codes('severities').map(x => <option key={x.code} value={x.code}>{x.code} · {x.label}</option>)}</select></RiskField>
      <RiskField label={t.rationale} size="full"><input value={r.reason ?? ''} maxLength={4000} onChange={e => put({ ...r, reason: textOrNull(e.target.value) })}/></RiskField>
    </div></fieldset>
  }
  const checks = [
    { key: 'method', text: method ? `${t.method}: ${method.code} r${method.revision}` : t.methodMissing, tone: method ? 'info' as const : 'unknown' as const },
    { key: 'hazards', text: `${t.hazards}: ${c.hazards.length}`, tone: c.hazards.length ? 'neutral' as const : 'warning' as const },
    { key: 'participants', text: `${t.participants}: ${c.participants.length}`, tone: 'neutral' as const },
    { key: 'stop', text: `${t.stopWork}: ${c.stopWorkRequired === null ? t.unknown : c.stopWorkRequired ? t.yes : t.no}`, tone: c.stopWorkRequired === null ? 'unknown' as const : 'neutral' as const },
  ]
  // The fields that a save still needs, in the order of the form; a repeated person or record is named like an empty one.
  const open = [
    ...(!state.record && !state.assessmentNo.trim() ? [{ fieldId: 'risk-no', label: t.assessmentNo }] : []),
    ...(!state.template && c.stopWorkRequired === false && c.stopWorkConditions.length > 0 ? [{ fieldId: 'risk-stop-conditions', label: t.stopConditions }] : []),
    ...c.participants.flatMap((p, i) => isGuid(p.actorId) && c.participants.findIndex(x => x.actorId === p.actorId && x.role === p.role) === i ? [] : [{ fieldId: `risk-person-${i}`, label: `${t.participants} ${i + 1}` }]),
    ...(state.template ? [] : c.hazards.flatMap((h, i) => [...(h.description.trim() ? [] : [{ fieldId: `risk-hazard-${i}`, label: `${t.hazard} ${i + 1}` }]),
      ...h.controls.flatMap((x, j) => x.description.trim() ? [] : [{ fieldId: `risk-control-${i}-${j}`, label: `${t.hazard} ${i + 1} · ${t.controls} ${j + 1}` }])])),
    ...state.links.flatMap((l, i) => l.token && state.links.findIndex(x => x.kind === l.kind && linkRequest(x).id === linkRequest(l).id) === i ? [] : [{ fieldId: `risk-link-${i}`, label: `${t.links} ${i + 1}` }]),
  ].map(x => ({ ...x, message: patternText('field.required') })), check = useFormAttempt(open)
  const errorOf = (id: string) => ({ id: `${id}-error`, message: check.of(id) }), invalid = (id: string) => invalidProps(check.of(id), `${id}-error`)
  // QA-007: the editor also opens in place (offline); only an assessment that has no record yet is a new one.
  return <RecordForm columns newRecord={!state.record} label={t.edit} className="risk-editor-frame" errors={check.shown} errorAttempt={check.attempt} policyNote aside={<RecordSummaryPanel title={patternText('checks')} items={checks}/>}>
  <section className="risk-editor form-sheet" aria-label={t.edit}>{guard}
    {editor.queued && <StateMessage kind="info" data-testid="risk-editor-queued"
      title={riskOfflineCopy[language].editorFromQueue.replace('{{time}}', formatInstant(new Date(editor.queued.capturedAt), { locale: language }))}/>}
    <RecordFormSection columns title={patternText('details')}>
    {!state.record && <RiskField label={t.assessmentNo} required error={errorOf('risk-no')}><input id="risk-no" {...invalid('risk-no')} value={state.assessmentNo} maxLength={50} required onChange={e => setState(s => ({ ...s, assessmentNo: e.target.value }))}/></RiskField>}
    {!state.record && <div className="form-row__tail">
      <Button variant="outline" disabled={busy || offline} onClick={() => onTemplates(c.workType)}>{t.fromTemplate}</Button>
      {templates && (templates.items.length === 0 ? <p role="status">{t.noTemplates}</p> : <select aria-label={t.fromTemplate} value={state.template ? state.template.id + ':' + state.template.revision : ''}
        onChange={e => { const [id, revision] = e.target.value.split(':'); setState(s => ({ ...s, template: id ? { id, revision: Number(revision) } : null })) }}>
        <option value="">—</option>{templates.items.map(x => <option key={x.templateId} value={x.templateId + ':' + x.revision}>{x.templateCode} r{x.revision} · {x.title ?? ''}</option>)}</select>)}
    </div>}
    {state.template ? <p className="risk-note" data-size="full">{t.fromTemplate}</p> : <>
    <RiskField label={t.fieldTitle} size="full"><input value={c.title ?? ''} maxLength={200} onChange={e => set({ title: textOrNull(e.target.value) })}/></RiskField>
    <RiskField label={t.workType}><select value={c.workType ?? ''} onChange={e => set({ workType: textOrNull(e.target.value) })}><option value="">{t.unknown}</option>{riskWorkTypes.map(w => <option key={w} value={w}>{codeLabel(w)}</option>)}</select></RiskField>
    <RiskField label={t.method} hint={caps.methodConfigured ? undefined : t.methodUnconfigured}><select value={c.methodId ?? ''} onChange={e => set({ methodId: textOrNull(e.target.value) })}>
      <option value="">{t.methodMissing}</option>{methods.filter(m => m.status === 'PUBLISHED').map(m => <option key={m.id} value={m.id}>{m.code} r{m.revision} · {presentTitle(m.content.title)}</option>)}</select></RiskField>
    <RiskField label={t.operationContext} size="full"><textarea rows={2} value={c.operationContext ?? ''} maxLength={4000} onChange={e => set({ operationContext: textOrNull(e.target.value) })}/></RiskField>
    <RiskField label={t.workScope} size="full"><textarea rows={2} value={c.workScope ?? ''} maxLength={4000} onChange={e => set({ workScope: textOrNull(e.target.value) })}/></RiskField>
    <RiskTriState label={t.stopWork} value={c.stopWorkRequired} t={t} onChange={value => set({ stopWorkRequired: value })}/>
    <RiskField label={t.stopConditions} size="full" error={errorOf('risk-stop-conditions')}><textarea id="risk-stop-conditions" {...invalid('risk-stop-conditions')} rows={2} value={c.stopWorkConditions.map(s => s.description).join('\n')}
      onChange={e => set({ stopWorkConditions: splitList(e.target.value).map((description, i) => ({ id: c.stopWorkConditions[i]?.id ?? crypto.randomUUID(), description })) })}/></RiskField></>}
    </RecordFormSection>
    {!state.template && <>
    <RecordFormSection columns="rows" title={t.participants}>{!people && <p role="alert">{t.peopleFailed}</p>}
    {c.participants.map((p, i) => <div key={i} className="form-row" role="group" aria-label={`${t.participants} ${i + 1}`}><div className="form-grid">
      <RiskField label={t.role}><select value={p.role} onChange={e => setPerson(i, { role: e.target.value })}>{riskParticipantRoles.map(x => <option key={x} value={x}>{word(t, 'pr_', x)}</option>)}</select></RiskField>
      <RiskField label={r.person} required error={errorOf(`risk-person-${i}`)}><select id={`risk-person-${i}`} {...invalid(`risk-person-${i}`)} value={p.actorId} onChange={e => setPerson(i, { actorId: e.target.value })}><option value="">—</option>{choices(p.actorId).map(id => <option key={id} value={id}>{personText(id, people, language)}</option>)}</select></RiskField>
      <div className="form-row__tail"><Button variant="ghost" size="sm" aria-label={`${t.remove}: ${t.participants} ${i + 1}`} onClick={() => set({ participants: c.participants.filter((_, j) => j !== i) })}>{t.remove}</Button></div>
    </div></div>)}
    <Button variant="outline" size="sm" disabled={!people || c.participants.length >= 50} onClick={() => set({ participants: [...c.participants, { actorId: '', role: 'PARTICIPANT' }] })}>{r.add}: {t.participants}</Button>
    </RecordFormSection>
    <RecordFormSection columns="rows" title={t.hazards}>
    {c.hazards.map((h, index) => <div key={h.id} className="form-row" role="group" aria-label={`${t.hazard} ${index + 1}`}>
      <div className="form-row__head"><h4 className="form-row__title">{t.hazard} {index + 1}</h4>
        <Button variant="ghost" size="sm" aria-label={`${t.remove}: ${t.hazard} ${index + 1}`} onClick={() => set({ hazards: c.hazards.filter((_, i) => i !== index) })}>{t.remove}</Button></div>
      <div className="form-grid">
      <RiskField label={t.step}><input value={h.step ?? ''} maxLength={200} onChange={e => setHazard(index, { step: textOrNull(e.target.value) })}/></RiskField>
      <RiskField label={t.hazard} size="full" required error={errorOf(`risk-hazard-${index}`)}><textarea id={`risk-hazard-${index}`} {...invalid(`risk-hazard-${index}`)} rows={2} value={h.description} maxLength={4000} required onChange={e => setHazard(index, { description: e.target.value })}/></RiskField>
      <RiskField label={t.consequences} size="full"><textarea rows={2} value={h.consequences.join('\n')} onChange={e => setHazard(index, { consequences: splitList(e.target.value) })}/></RiskField></div>
      {rating(index, 'initial')}
      <fieldset><legend>{t.controls}</legend>
      {h.controls.map((x, ci) => <div key={x.id} className="form-row"><div className="form-grid">
        <RiskField label={t.controls} size="full" required error={errorOf(`risk-control-${index}-${ci}`)}><input id={`risk-control-${index}-${ci}`} {...invalid(`risk-control-${index}-${ci}`)} value={x.description} maxLength={4000} required onChange={e => setHazard(index, { controls: h.controls.map((y, j) => j === ci ? { ...y, description: e.target.value } : y) })}/></RiskField>
        <RiskField label={t.controlKind}><select value={x.kind} onChange={e => setHazard(index, { controls: h.controls.map((y, j) => j === ci ? { ...y, kind: e.target.value } : y) })}>{['EXISTING', 'PROPOSED'].map(k => <option key={k} value={k}>{codeLabel(k)}</option>)}</select></RiskField>
        <RiskField label={t.controlOwner}><input value={x.owner ?? ''} maxLength={200} onChange={e => setHazard(index, { controls: h.controls.map((y, j) => j === ci ? { ...y, owner: textOrNull(e.target.value) } : y) })}/></RiskField>
        <div className="form-row__tail"><label className="risk-check"><input type="checkbox" checked={x.required} onChange={e => setHazard(index, { controls: h.controls.map((y, j) => j === ci ? { ...y, required: e.target.checked } : y) })}/>{t.required}</label>
          <Button variant="ghost" size="sm" aria-label={`${t.remove}: ${t.controls} ${ci + 1}`} onClick={() => setHazard(index, { controls: h.controls.filter((_, j) => j !== ci) })}>{t.remove}</Button></div>
        <ControlBarrierFields control={x} evidence={evidence} vessel={vessel} t={t} onChange={patch => setHazard(index, { controls: h.controls.map((y, j) => j === ci ? { ...y, ...patch } : y) })}/>
      </div></div>)}
      <Button variant="outline" size="sm" onClick={() => setHazard(index, { controls: [...h.controls, emptyControl()] })}>{t.addControl}</Button></fieldset>
      {rating(index, 'residual')}
      <ResidualPreview hazard={h} method={method} t={t}/>
      <div className="form-grid"><RiskField label={t.barriers} size="full"><textarea rows={2} value={h.barrierRefs.join('\n')} onChange={e => setHazard(index, { barrierRefs: splitList(e.target.value) })}/></RiskField></div>
    </div>)}
    <Button variant="outline" onClick={() => set({ hazards: [...c.hazards, emptyHazard()] })}>{t.addHazard}</Button>
    </RecordFormSection>
    </>}
    <RecordFormSection columns="rows" title={t.links}>
    <ReferenceNames vessel={vessel} kind="Risk" records={linkFacts(editor.links)}>{state.links.map((l, i) => <div key={i} className="form-row" role="group" aria-label={`${t.links} ${i + 1}`}><div className="form-grid">
      <RiskField label={t.linkKind}><select value={l.kind} onChange={e => setLink(i, { kind: e.target.value, token: '' })}>{riskLinkKinds.map(k => <option key={k} value={k}>{word(t, 'lk_', k)}</option>)}</select></RiskField>
      {riskLinkField[l.kind] && <div className="form-field"><label htmlFor={`risk-link-${i}`}>{word(t, 'lk_', l.kind)}</label><RecordReferenceSelect key={l.kind} id={`risk-link-${i}`} vessel={vessel} kind="Risk" field={riskLinkField[l.kind].field} label={word(t, 'lk_', l.kind)} known={false} value={l.token || null} disabled={busy} onChange={token => setLink(i, { kind: l.kind, token })}/></div>}
      <div className="form-row__tail"><Button variant="ghost" size="sm" aria-label={`${t.remove}: ${t.links} ${i + 1}`} onClick={() => setState(s => ({ ...s, links: s.links.filter((_, j) => j !== i) }))}>{t.remove}</Button></div>
    </div></div>)}</ReferenceNames>
    <Button variant="outline" size="sm" disabled={state.links.length >= 20} onClick={() => setState(s => ({ ...s, links: [...s.links, { kind: 'WorkOrder', token: '' }] }))}>{t.addLink}</Button>
    </RecordFormSection>
    <RecordFormActions sticky label={t.edit} problems={check.shown} start={<Button variant="outline" disabled={busy} onClick={onCancel}>{t.cancel}</Button>}
      draft={<Button disabled={busy} onClick={() => check.pass() && valid && onSave({ ...state, content: pruneEvidence(state.content, evidence.map(e => e.id)) })}>{t.save}</Button>}/>
  </section></RecordForm>
}
