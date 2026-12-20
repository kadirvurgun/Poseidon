import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader';
import { EnterpriseActions } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { RecordHead } from './OperationRecordView'
import { pathListHref, pathOpener, pathRecordHref, pathRecordKey, readPathRecord, type PathRecord } from './operation-record-route'
import { occurring } from './ListGrid'
import { OperationGrid, operationCopy } from './OperationGrid'
import { ruleCopyOf } from './CompanyRuleParts'
import { isGuid } from './identifiers'
import { decodeMoc, emptyMoc, mocApi, mocPath, mocTypes, type Moc, type MocContent, type MocPage, type MocUse } from './moc-api'
import { MocImpactSection, MocStepsSection } from './MocSteps'
import { DynamicFieldsSection } from './DynamicFieldsSection'
import { configCopy } from './ConfigShell'
import { failureKind, freezeRiskCommand, sendRiskCommand, splitList, textOrNull, type RiskAttempt } from './risk-api'
import { RiskBanner, RiskField, RiskReason, RiskTriState, reasonValid, type RiskIssue } from './RiskWorkspaceParts'
import { changeState, safetyCopyOf, utc, type SafetyCopy } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import './risk-workspace.css'
import { SystemValue } from '../components/CodeLabel'
import { problemText } from './request-problem'
import { RecordFacts, RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, StepProgress, fieldErrorText, linearSteps, patternText, useFormAttempt, type FieldSize, type GridColumn, type RecordFact } from '../components/patterns'
import { navigateTo } from './app-navigation';
import { leaveThen, releaseLeaveGuards } from './leave-guard';
import { useLeaveGuard } from './use-leave-guard';
import { useSavedSteps } from './FormField';
import { PersonRef } from './person-directory';
import { DateTimeText } from '../components/DateTimeText'

// 13.05 management-of-change; 50.01 Rev3 §14-15. The server decides every state and every allowed step. Every step is a record of a person:
// the product changes nothing on board, and an approval is no work permit.
// UX-SAFETY-GRID: a vessel shows the same grid filtered to it. A change opens read only; `mode` opens its form or its cancel step.
export type MocRoute = PathRecord & { invalid: boolean }
export function readMocRoute(location: { pathname: string; search: string }): MocRoute {
  const match = /^\/app\/management-of-change(?:\/([^/]+))?\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const vessel = match?.[1]?.toLowerCase() ?? null, id = params.get('id')?.toLowerCase() ?? null
  // OP-01: ?new=1 on a lead vessel opens the empty form (the all-vessel list asks for the vessel first).
  const create = params.get('new'), { bad, mode, list } = readPathRecord(params, id)
  const invalid = !match || vessel !== null && !isGuid(vessel) || [...params.keys()].some(k => k !== 'id' && k !== 'new' && !pathRecordKey(k)) || bad || params.getAll('id').length > 1 || id !== null && (!vessel || !isGuid(id)) ||
    params.getAll('new').length > 1 || create !== null && (create !== '1' || !vessel || id !== null)
  return invalid ? { vessel: null, id: null, invalid } : { vessel, id, invalid, ...(create ? { create: true } : {}), ...(mode ? { mode } : {}), ...(list ? { list } : {}) }
}
const path = '/app/management-of-change'
type FleetRow = MocPage['items'][number]
// At most this many pages of the all-vessel list are read; past it the vessel filter narrows the list.
const fleetPages = 8
type Loaded = { user: Session; fleet?: { items: FleetRow[]; vessels: MocPage['fleet']; truncated: boolean }; page?: MocPage; record?: Moc }
type Editor = { id: string; mocNo: string; content: MocContent; record: Moc | null }
type Issue = { kind: RiskIssue; code: string | null }
const noIssue: Issue = { kind: null, code: null }

export function ManagementOfChangeWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readMocRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readMocRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/management-of-change(?:\/|$|\?)/.test(target)) leaveThen(() => { window.history.pushState(null, '', target); setRoute(readMocRoute(window.location)) })
    else navigateTo(target)
  }, [])
  return <Surface key={route.vessel ?? 'fleet'} route={route} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route, language, onLanguage, go }: { route: MocRoute; language: Locale; onLanguage: (value: Locale) => void; go: (href: string) => void }) {
  const { vessel, id, invalid } = route, x = safetyCopyOf(language), t = x.r, title = localizedText(language, 'pairs.m_1305000000000106')
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [editor, setEditor] = useState<Editor | null>(null), [issue, setIssue] = useState<Issue>(noIssue), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<RiskAttempt | null>(null), [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      const read = (offset: number) => vessel ? mocApi.list(vessel, offset, signal) : mocApi.listAll(offset, signal)
      const [page, record] = await Promise.all([read(0), vessel && id ? mocApi.read(vessel, id, signal) : undefined])
      if (id || route.create) return { user, page, record }
      const items: FleetRow[] = [...page.items]; let next = page, pages = 1
      while (next.hasMore && pages < fleetPages) { next = await read(items.length); items.push(...next.items); pages++ }
      return { user, page, fleet: { items, vessels: next.fleet.filter(v => vessel === null || v.id === vessel), truncated: next.hasMore } }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value)
      // OP-01: the all-vessel list's New opens this lead vessel's empty form once the page says the reader may write here.
      if (route.create && vessel && value.page?.canWrite) setEditor(current => current ?? { id: crypto.randomUUID(), mocNo: '', content: emptyMoc(vessel), record: null })
      else if (route.mode === 'edit' && value.record?.canEdit) setEditor({ id: value.record.id, mocNo: value.record.mocNo, content: structuredClone(value.record.content), record: value.record }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [vessel, id, attempt, route.create, route.mode])
  // Another address (Back, a row, the list) never keeps the form of the last one.
  const place = `${id}:${route.create}:${route.mode}`, [shown, setShown] = useState(place)
  if (shown !== place) { setShown(place); setEditor(null) }
  const view = (saved: string) => pathRecordHref(path, { vessel, id: saved, list: route.list }), back = pathListHref(path, route), open = pathOpener(path, vessel, go)
  const reload = () => { setFailed(null); setIssue(noIssue); setPending(null); setEditor(null); setAttempt(n => n + 1) }

  const execute = async (frozen: RiskAttempt) => {
    if (!loaded?.user.csrfToken || !vessel) return
    setBusy(true); setPending(frozen); setIssue(noIssue)
    try {
      const saved = decodeMoc(await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal), vessel)
      setPending(null); setEditor(null); releaseLeaveGuards()
      // Receipt confirmed: keep the canonical resource identity in the URL before any re-read.
      setLoaded(current => current ? { ...current, record: saved } : current); go(view(saved.id)); setAttempt(n => n + 1)
    } catch (error) {
      const kind = failureKind(error); setIssue({ kind, code: error instanceof ApiError ? error.code : null })
      // The same key and body are kept only while the outcome is unknown (offline or transport failure).
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => { if (vessel) void execute(freezeRiskCommand(method, mocPath(vessel, suffix), body, vessel)) }
  const record = loaded?.record?.id === id ? loaded?.record : undefined, page = loaded?.page
  // A refusal that another person, another scope or a newer risk revision has to resolve says so by name.
  const reasons: Readonly<Record<string, string>> = { scope_incomplete: x.o.scopeIncomplete, moc_reviews_incomplete: x.o.pendingReviews, risk_assessment_changed: x.o.riskChanged, duplicate_code: x.o.duplicateNo, linked_resource_unavailable: t.linkUnavailable,
    change_window_closed: x.o.windowClosed, temporary_change_expired: x.o.temporaryExpired, rule_changed: ruleCopyOf(language).ruleChanged, rule_not_approved: ruleCopyOf(language).noneApproved }
  const why = issue.code && Object.hasOwn(reasons, issue.code) ? [reasons[issue.code], ...(issue.code === 'temporary_change_expired' || issue.code === 'risk_assessment_changed' && (record?.state === 'VERIFYING' || record?.state === 'VERIFIED') ? [x.o.rollbackNeeded] : [])] : undefined

  // DESIGN-D2: the shared shell wrapper (layout + U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={vessel} language={language} onLanguageChange={onLanguage} onNavigate={go} title={title} mainId="moc-main"/>
    <main id="moc-main" tabIndex={-1} className="risk-workspace" data-testid="management-of-change">
      <ListHeader language={language} title={title} description={<span className="risk-gate-notice">{x.o['notice_management-of-change']}</span>} note="moc" onRefresh={!id && !route.create ? reload : undefined} refreshDisabled={busy || offline}
        context={vessel && !invalid && !id && !route.create && <Button variant="link" onClick={() => go('/app/management-of-change')}>{operationCopy(language).backToAll}</Button>}/>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue.kind === 'offline' && <Button variant="outline" disabled={busy || offline} onClick={() => void execute(pending)}>{t.retry}</Button>}
      <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload} missing={why}/>
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? t.offline : problemText(failed, t.error)}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : !vessel || !id && !route.create ? loaded.fleet ? <FleetChanges fleet={loaded.fleet} x={x} language={language} open={open} canWrite={!offline && !!page?.canWrite} onVessel={vessel ? undefined : v => go(pathRecordHref(path, { vessel: v, id: null }))}/> : <p role="status">{t.loading}</p>
        : editor && page ? <><RecordHead language={language} nav={{ back, go }} title={editor.record ? name(editor.record.mocNo, editor.record.content.title) : x.o.newChange}/><MocEditor key={editor.id} editor={editor} page={page} x={x} busy={busy || offline} lead={vessel} onCancel={() => go(id ? view(id) : back)} onSave={next => next.record
            ? command('PUT', `/${next.record.id}/draft`, { expectedVersion: next.record.version, content: next.content }) : command('POST', '', { id: next.id, mocNo: next.mocNo, content: next.content })}/></>
        : route.create ? <><RecordHead language={language} nav={{ back, go }} title={x.o.newChange}/>{page && !page.canWrite && <p role="note">{x.t.forbidden}</p>}</>
        : record ? <MocDetail key={`${record.id}:${record.version}:${route.mode ?? 'view'}`} record={record} x={x} language={language} busy={busy || offline} go={go} back={back} onCommand={command}
            csrf={loaded.user.csrfToken ?? null} offline={offline} onReload={() => setAttempt(n => n + 1)} cancelling={route.mode === 'remove' && record.canCancel} open={mode => go(pathRecordHref(path, { vessel, id, mode, list: route.list }))}/>
        : <p role="status">{t.loading}</p>}
    </main>
  </div>
}

function FleetChanges({ fleet, x, language, open, canWrite, onVessel }: { fleet: NonNullable<Loaded['fleet']>; x: SafetyCopy; language: Locale; open: ReturnType<typeof pathOpener>; canWrite: boolean; onVessel?: (vessel: string) => void }) {
  const o = operationCopy(language)
  const columns: GridColumn<FleetRow>[] = [
    { key: 'mocNo', header: x.o.changeNo, value: r => r.mocNo, sortable: true },
    { key: 'title', header: o.title, value: r => r.title, cell: r => r.title ?? x.t.notSet },
    { key: 'type', header: x.e.actionKind, value: r => r.type, cell: r => typeName(r.type, x),
      filter: occurring(fleet.items, r => r.type, v => typeName(v, x)) },
    { key: 'state', keep: true, header: patternText('status'), value: r => r.state, sortable: true, cell: r => <><State state={r.state} x={x}/> <Use use={r.currentUse} x={x}/></>,
      filter: { kind: 'select', options: [...new Set(fleet.items.map(r => r.state))].map(v => ({ value: v, label: changeState(v, x) })) } },
    { key: 'savedAt', header: o.savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
  ]
  return <OperationGrid id="management-of-change" label={x.s.list} language={language} rows={fleet.items} vessels={fleet.vessels} columns={columns}
    rowLabel={r => `${r.mocNo} ${r.vesselCode}`} truncated={fleet.truncated} emptyText={x.r.empty}
    onOpen={r => open(r.vesselId, r.id)} onNew={canWrite ? v => open(v, 'new') : null} onVessel={onVessel}
    extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: x.o.cancelChange, hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

// Every state is a recorded human decision, never a success colour.
const State = ({ state, x }: { state: Moc['state']; x: SafetyCopy }) => <span className={`risk-badge risk-badge-${['APPROVED', 'VERIFIED', 'CLOSED', 'ROLLED_BACK'].includes(state) ? 'recorded' : ['RETURNED', 'REJECTED', 'CANCELLED'].includes(state) ? 'muted' : 'open'}`} data-state={state}>{changeState(state, x)}</span>
const Use = ({ use, x }: { use: MocUse; x: SafetyCopy }) => use === 'NOT_APPROVED' ? null : <span className="risk-badge risk-badge-open" data-use={use}>{use === 'REVIEW_REQUIRED' ? x.t.rs_REVIEW_REQUIRED : use === 'APPROVED_NOT_APPLIED' ? x.o.notApplied : use === 'APPLIED_NOT_VERIFIED' ? x.o.notVerified : changeState(use, x)}</span>
const typeName = (type: string | null, x: SafetyCopy) => type === null ? x.t.notSet : type === 'EQUIPMENT' ? x.e.fc_EQUIPMENT : type === 'PROCEDURE' ? x.e.fc_PROCEDURE : word(x.o, 'ty_', type)
const reviewName = (type: string, x: SafetyCopy) => type === 'APPROVAL' ? x.o.finalApproval : word(x.o, 'rt_', type)
const missingName = (code: string, x: SafetyCopy) => { const names: Readonly<Record<string, string>> = { type: x.e.actionKind, title: x.r.fieldTitle, description: x.e.actionDescription, justification: x.o.justification, owner_role: x.s.responsible,
  change_sources: x.o.changeSources, proposed_window: x.o.window, temporary: x.o.temporary, expiry_at: x.t.expiresAt, baseline_refs: x.o.baseline, target_refs: x.o.target, risk_assessment: x.risks, risk_assessment_not_approved: x.o.riskNotApproved,
  rollback_plan: x.o.rollback, verification_criteria: x.o.criteria, communication_plan: x.o.communication, impact_snapshot: x.o.impactMissing }; return Object.hasOwn(names, code) ? names[code] : code }

// Record flow of a change: every step is a recorded human decision or record; a returned change is back with its author.
const mocFlow = ['DRAFT', 'IN_REVIEW', 'APPROVED', 'IMPLEMENTING', 'VERIFYING', 'VERIFIED', 'CLOSED'] as const
function mocSteps(state: Moc['state'], x: SafetyCopy) {
  const at = state === 'RETURNED' ? 'DRAFT' : state
  return linearSteps(mocFlow, (mocFlow as readonly string[]).includes(at) ? at as typeof mocFlow[number] : null, s => changeState(s, x), { finished: state === 'CLOSED' })
}

function MocDetail({ record, x, language, busy, go, back, open, cancelling, onCommand, csrf, offline, onReload }: { record: Moc; x: SafetyCopy; language: Locale; busy: boolean; go: (href: string) => void; back: string; open: (mode: 'edit' | 'remove') => void; cancelling: boolean; onCommand: (method: 'POST' | 'PUT', suffix: string, body: unknown) => void
  csrf: string | null; offline: boolean; onReload: () => void }) {
  const [reason, setReason] = useState(''), c = record.content, risk = record.risk, t = x.r, ready = !busy && reasonValid(reason), bound = { contentHash: record.hash }
  // DESIGN-07: submit, the reviews, the approval and the revision act on the saved change. While added field values are typed but not saved they
  // wait and say so; the cancel step never waits.
  const [extraDirty, setExtraDirty] = useState(false), saved = useSavedSteps(extraDirty, undefined, language)
  const step = (suffix: string, extra: Record<string, unknown> = {}) => onCommand('POST', `/${record.id}/${suffix}`, { expectedVersion: record.version, ...extra, reason: reason.trim() })
  const send = (suffix: string, body: Record<string, unknown>) => onCommand('POST', `/${record.id}/${suffix}`, body)
  const fact = (label: string, value: ReactNode, size?: FieldSize): RecordFact => ({ key: label, label, value, size })
  const lines = (items: string[]) => items.length ? <ul>{items.map(i => <li key={i}>{i}</li>)}</ul> : x.t.notSet
  return <section className="risk-detail" aria-label={name(record.mocNo, c.title)}>
    <RecordHead language={language} nav={{ back, go }} title={name(record.mocNo, c.title)} edit={record.canEdit && !busy ? () => open('edit') : null} remove={record.canCancel && !cancelling ? { label: x.o.cancelChange, run: () => open('remove') } : null}/>
    {cancelling && <form className="risk-decision" aria-label={x.o.cancelChange} onSubmit={e => { e.preventDefault(); if (ready) step('cancel') }}><RiskReason value={reason} onChange={setReason} t={t}/>
      <EnterpriseActions><Button type="submit" disabled={!ready}>{x.o.cancelChange}</Button></EnterpriseActions></form>}
    {!['REJECTED', 'CANCELLED'].includes(record.state) && !record.state.startsWith('ROLL') && <StepProgress label={patternText('lifecycle')} steps={mocSteps(record.state, x)}/>}
    <p><State state={record.state} x={x}/> <Use use={record.currentUse} x={x}/> {t.revision} {record.revision}{record.provenance === 'SyntheticUnverified' && <> · <SystemValue value={record.provenance}/></>}</p>
    {record.scopeState === 'SCOPE_INCOMPLETE' && <p className="risk-banner" role="status" data-state="SCOPE_INCOMPLETE">{x.o.scopeIncomplete}</p>}
    {risk?.currency === 'STALE' && <p className="risk-banner" role="status" data-state="STALE">{x.o.riskChanged}</p>}
    {/* The same sections and columns as the form. */}
    <RecordFacts groups={[
      { title: patternText('details'), items: [fact(x.e.actionKind, typeName(c.type, x)), fact(t.fieldTitle, c.title ?? x.t.notSet), fact(x.s.responsible, c.ownerRole ?? x.t.notSet), fact(x.e.actionDescription, c.description ?? x.t.notSet, 'full'), fact(x.o.justification, c.justification ?? x.t.notSet, 'full'),
        fact(x.o.affectedVessels, record.vessels.map(v => name(v.code, v.name)).join(', '), 'full')] },
      { title: x.o.window, items: [fact(x.o.window, c.windowFrom || c.windowTo ? `${utc(c.windowFrom) ?? x.t.notSet} – ${utc(c.windowTo) ?? x.t.notSet}` : x.t.notSet), fact(x.o.temporary, c.temporary === null ? t.unknown : c.temporary ? t.yes : t.no),
        ...(c.temporary === true ? [fact(x.t.expiresAt, utc(c.expiryAt) ?? x.t.notSet)] : [])] },
      { title: x.o.affectedResources, items: [fact(x.o.affectedResources, lines(c.affectedResources)), fact(x.o.changeSources, lines(c.changeSources)), fact(x.o.baseline, lines(c.baselineRefs)), fact(x.o.target, lines(c.targetRefs))] },
      { title: x.risks, items: [fact(x.risks, risk ? <Button variant="link" onClick={() => go(`/app/risk-assessment/${record.vesselId}?id=${risk.id}`)}>{name(risk.assessmentNo, risk.title)}</Button> : c.riskAssessmentId ? x.t.sst_ACCESS_REQUIRED : x.t.notSet),
        fact(x.o.criteria, lines(c.verificationCriteria)), fact(x.o.training, lines(c.trainingRequirements)), fact(x.o.rollback, c.rollbackPlan ?? x.t.notSet, 'full'), fact(x.o.communication, c.communicationPlan ?? x.t.notSet, 'full')] }]}/>
    {/* v6 dynamic-fields: the tenant's added fields of the change form; a required one stops the submission below. */}
    {/* UAT4-FIELDS-ATTR-20261207: conditions may test the change type and the temporary flag of this record. */}
    <DynamicFieldsSection recordType="MOC" recordId={record.id} vessel={record.vesselId} csrf={csrf} language={language} offline={offline} onSaved={onReload} onDirty={setExtraDirty}
      attributes={{ type: c.type, temporary: c.temporary === null ? null : String(c.temporary) }}/>
    <MocImpactSection record={record} x={x} language={language} busy={busy} go={go} send={send} unsaved={extraDirty}/>
    {record.missing.length > 0 && <><h3>{t.blockers}</h3><ul>{record.missing.map(m => <li key={m} data-missing={m}>{m.startsWith('extra_field:') ? configCopy[language].extraFieldMissing : missingName(m, x)}</li>)}</ul></>}
    {record.pendingReviews.length > 0 && <><h3>{x.o.pendingReviews}</h3><ul>{record.pendingReviews.map(r => <li key={r}>{reviewName(r, x)}</li>)}</ul></>}
    {!cancelling && (record.canSubmit || record.canReview || record.canApprove || record.canRevise) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/>
      {saved.note && <p>{saved.note}</p>}
      {record.canSubmit && <EnterpriseActions><Button {...saved.step(!ready, () => step('submit', bound))}>{t.submit}</Button></EnterpriseActions>}
      {record.reviewTypes.map(type => <fieldset key={type} className="risk-rating"><legend>{reviewName(type, x)}</legend><EnterpriseActions>
        <Button {...saved.step(!ready, () => step('reviews', { ...bound, reviewType: type, decision: 'APPROVE' }))}>{x.e.rd_APPROVE}</Button>
        <Button variant="outline" {...saved.step(!ready, () => step('reviews', { ...bound, reviewType: type, decision: 'RETURN' }))}>{x.e.rd_RETURN}</Button>
        <Button variant="outline" {...saved.step(!ready, () => step('reviews', { ...bound, reviewType: type, decision: 'REJECT' }))}>{x.e.rd_REJECT}</Button></EnterpriseActions></fieldset>)}
      <EnterpriseActions>{record.canApprove && <Button {...saved.step(!ready, () => step('approve', bound))}>{x.o.finalApproval}</Button>}
        {record.canRevise && <Button variant="outline" {...saved.step(!ready, () => step('revise'))}>{t.revise}</Button>}</EnterpriseActions></div>}
    <MocStepsSection record={record} x={x} language={language} busy={busy} go={go} send={send} unsaved={extraDirty}/>
    {record.decisions.length > 0 && <><h3>{t.decisions}</h3><ul>{record.decisions.map(d => <li key={d.id} data-current={d.current}>{reviewName(d.reviewType, x)} · {word(x.e, 'rd_', d.decision)} · {t.revision} {d.submittedRevision}{!d.current && <> · {x.o.earlierCycle}</>} · <PersonRef id={d.actorId}/> · {utc(d.decidedAt)}<br/>{d.reason}</li>)}</ul></>}
    <details><summary>{t.revisions}</summary><ul>{record.revisions.map(r => <li key={r.revision}>{r.revision} · {changeState(r.state, x)} · {utc(r.savedAt)}{r.reason && <> · {r.reason}</>}</li>)}</ul></details>
  </section>
}

const local = (instant: string | null) => instant === null ? '' : new Date(instant).toISOString().slice(0, 16)
const tidy = (value: string | null) => value === null ? null : textOrNull(value.trim())
function MocEditor({ editor, page, x, busy, lead, onCancel, onSave }: { editor: Editor; page: MocPage; x: SafetyCopy; busy: boolean; lead: string; onCancel: () => void; onSave: (editor: Editor) => void }) {
  const [mocNo, setMocNo] = useState(editor.mocNo), [c, setContent] = useState(editor.content), t = x.r
  const set = (patch: Partial<MocContent>) => setContent(current => ({ ...current, ...patch }))
  const leaving = useLeaveGuard(c !== editor.content || mocNo !== editor.mocNo)
  const short = (label: string, key: 'title' | 'ownerRole') => <RiskField size="medium" label={label}><input value={c[key] ?? ''} maxLength={200} onChange={e => set({ [key]: textOrNull(e.target.value) })}/></RiskField>
  const long = (label: string, key: 'description' | 'justification' | 'rollbackPlan' | 'communicationPlan') => <RiskField size="full" label={label}><textarea rows={3} value={c[key] ?? ''} maxLength={4000} onChange={e => set({ [key]: textOrNull(e.target.value) })}/></RiskField>
  const many = (label: string, key: 'affectedResources' | 'changeSources' | 'baselineRefs' | 'targetRefs' | 'verificationCriteria' | 'trainingRequirements') =>
    <RiskField size="medium" label={label} hint={x.o.perLine}><textarea rows={3} defaultValue={c[key].join('\n')} onChange={e => set({ [key]: [...new Set(splitList(e.target.value))] })}/></RiskField>
  const when = (label: string, key: 'windowFrom' | 'windowTo' | 'expiryAt') => <RiskField size="short" label={`${label} (UTC)`}><input id={`moc-${key}`} type="datetime-local" aria-invalid={key === 'windowTo' && !ordered || key === 'expiryAt' && !expiry || undefined} aria-describedby={key === 'windowTo' && !ordered || key === 'expiryAt' && !expiry ? 'moc-window-error' : undefined} value={local(c[key])} onChange={e => set({ [key]: e.target.value ? `${e.target.value.slice(0, 16)}:00Z` : null })}/></RiskField>
  const ordered = !c.windowFrom || !c.windowTo || Date.parse(c.windowFrom) < Date.parse(c.windowTo), expiry = !c.expiryAt || !c.windowFrom || Date.parse(c.expiryAt) > Date.parse(c.windowFrom)
  const risks = page.approvedRisks, stored = c.riskAssessmentId !== null && !risks.some(r => r.id === c.riskAssessmentId) ? c.riskAssessmentId : null
  const check = useFormAttempt([...!mocNo.trim() ? [{ fieldId: 'moc-no', label: x.o.changeNo, message: fieldErrorText({ x: ['required'] }, 'x') ?? '' }] : [],
    ...!ordered ? [{ fieldId: 'moc-windowTo', label: `${x.o.window} · ${x.s.periodTo}`, message: x.o.windowInvalid }] : [], ...!expiry ? [{ fieldId: 'moc-expiryAt', label: x.t.expiresAt, message: x.o.windowInvalid }] : []])
  const save = () => check.pass() && onSave({ ...editor, mocNo: mocNo.trim(), content: { ...c, title: tidy(c.title), ownerRole: tidy(c.ownerRole), description: tidy(c.description), justification: tidy(c.justification), rollbackPlan: tidy(c.rollbackPlan), communicationPlan: tidy(c.communicationPlan) } })
  return <RecordForm columns label={editor.record ? t.edit : x.o.newChange} errors={check.shown} errorAttempt={check.attempt} policyNote
    status={editor.record ? { text: <>{patternText('savedAt')} · {t.revision} {editor.record.revision}</>, tone: 'success' } : { text: patternText('notSaved'), tone: 'unknown' }}
    aside={<RecordSummaryPanel title={patternText('checks')} items={[
      { key: 'risk', text: risks.length ? x.risks : x.o.riskNotApproved, tone: c.riskAssessmentId ? 'neutral' : 'unknown' },
      { key: 'temporary', text: `${x.o.temporary}: ${c.temporary === null ? t.unknown : c.temporary ? t.yes : t.no}`, tone: c.temporary === null ? 'unknown' : 'neutral' },
    ]}/>}>
  <section className="form-sheet" aria-label={editor.record ? t.edit : x.o.newChange}>
    <RecordFormSection columns title={patternText('details')}>
    {!editor.record && <RiskField size="short" required label={x.o.changeNo}><input id="moc-no" value={mocNo} maxLength={50} required aria-invalid={check.of('moc-no') ? true : undefined} aria-describedby={check.of('moc-no') ? 'moc-no-error' : undefined} onChange={e => setMocNo(e.target.value)}/>{check.of('moc-no') && <span id="moc-no-error" className="field-error">{check.of('moc-no')}</span>}</RiskField>}
    <RiskField size="medium" label={x.e.actionKind}><select value={c.type ?? ''} onChange={e => set({ type: textOrNull(e.target.value) })}><option value="">{x.t.notSet}</option>{mocTypes.map(v => <option key={v} value={v}>{typeName(v, x)}</option>)}</select></RiskField>
    {short(t.fieldTitle, 'title')}{short(x.s.responsible, 'ownerRole')}{long(x.e.actionDescription, 'description')}{long(x.o.justification, 'justification')}
    <fieldset className="enterprise-form-full form-choices"><legend>{x.o.affectedVessels}</legend>{page.vessels.map(v => <label key={v.id} className="risk-check"><input type="checkbox" checked={c.vesselIds.includes(v.id)} disabled={v.id === lead}
      onChange={e => set({ vesselIds: e.target.checked ? [...c.vesselIds, v.id] : c.vesselIds.filter(other => other !== v.id) })}/>{name(v.code, v.name)}</label>)}</fieldset>
    </RecordFormSection>
    <RecordFormSection columns title={x.o.window}>
    {when(`${x.o.window} · ${x.s.periodFrom}`, 'windowFrom')}{when(`${x.o.window} · ${x.s.periodTo}`, 'windowTo')}
    <RiskTriState size="short" label={x.o.temporary} value={c.temporary} t={t} onChange={temporary => set(temporary === true ? { temporary } : { temporary, expiryAt: null })}/>
    {c.temporary === true && when(x.t.expiresAt, 'expiryAt')}
    {(!ordered || !expiry) && <p id="moc-window-error" role="alert" className="field-error enterprise-form-full">{x.o.windowInvalid}</p>}
    </RecordFormSection>
    <RecordFormSection columns title={x.o.affectedResources}>
    {many(x.o.affectedResources, 'affectedResources')}{many(x.o.changeSources, 'changeSources')}{many(x.o.baseline, 'baselineRefs')}{many(x.o.target, 'targetRefs')}
    </RecordFormSection>
    <RecordFormSection columns title={x.risks}>
    <RiskField size="medium" label={x.risks} hint={risks.length ? undefined : x.o.riskNotApproved}><select value={c.riskAssessmentId ?? ''} onChange={e => set({ riskAssessmentId: textOrNull(e.target.value) })}><option value="">{x.t.notSet}</option>
      {stored && <option value={stored}>{editor.record?.risk?.id === stored ? name(editor.record.risk.assessmentNo, editor.record.risk.title) : stored}</option>}{risks.map(r => <option key={r.id} value={r.id}>{name(r.assessmentNo, r.title)}</option>)}</select></RiskField>
    {many(x.o.criteria, 'verificationCriteria')}{many(x.o.training, 'trainingRequirements')}{long(x.o.rollback, 'rollbackPlan')}{long(x.o.communication, 'communicationPlan')}
    </RecordFormSection>
    <RecordFormActions sticky label={t.save} problems={check.shown} note={(c !== editor.content || mocNo !== editor.mocNo) && patternText('unsaved')} start={<Button variant="outline" disabled={busy} onClick={onCancel}>{t.cancel}</Button>} draft={<Button disabled={busy} onClick={save}>{t.save}</Button>}/>
  </section>{leaving}</RecordForm>
}
