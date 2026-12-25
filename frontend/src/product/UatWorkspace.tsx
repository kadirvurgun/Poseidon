import { useCallback, useEffect, useRef, useState } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { DecisionForm, openField, useDecisionForm } from './decision-form'
import { leaveThen } from './leave-guard'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { send, type Command } from './tug-readiness-api'
import { uatApi, uatOutcomes, uatScopes, uatSeverities, type GateState, type UatCatalog, type UatFinding, type UatRunDetail, type UatScope, type UatSummary } from './pilot-gate-api'
import { SystemValue } from '../components/CodeLabel'
import { EntityGrid, type GridColumn, type GridCommand } from '../components/patterns'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { navigateTo } from './app-navigation';
import { scenarioText } from '../lib/seed-text'

// S11 WP-D DEV-074 (ship) / DEV-094 (tug) role UAT records. Facilitators record participant outcomes and findings;
// another human attests a run. The summary compares human evidence to the human-agreed threshold; it is never a UAT
// acceptance or a pilot GO, and no state is shown in a green "passed" tone.
export const pilotCopy = localizedCopy('UatPilotGate_tsx_copy')
export type PilotCopy = (typeof pilotCopy)[AppLocale]
export type PilotNotice = '' | 'done' | 'uncertain' | 'conflict' | 'business' | 'denied' | 'refused' | 'failed'
export const pilotWord = (t: PilotCopy, key: string) => (t as Record<string, string>)[key] ?? key

export function GateBadge({ state, t }: { state: GateState; t: PilotCopy }) {
  return <Badge tone={state === 'FAIL' ? 'danger' : state === 'PASS' ? 'info' : 'warning'} data-gate-state={state}>{pilotWord(t, 'gate_' + state)}</Badge>
}

// One command at a time; an uncertain outcome keeps the exact key/body for an identical retry (never a fresh key).
export function usePilotCommand(user: Session | null, offline: boolean, onDone: () => void) {
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<PilotNotice>(''), [retained, setRetained] = useState<Command | null>(null)
  const [code, setCode] = useState('')
  const lock = useRef(false), mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const run = useCallback(async (command: Command) => {
    if (lock.current || offline || !navigator.onLine) return
    lock.current = true; setBusy(true); setNotice(''); setCode(''); setRetained(command)
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      await send(command, s.csrfToken, c.signal)
      if (!mounted.current) return
      setRetained(null); setNotice('done'); onDone()
    } catch (e) {
      if (!mounted.current) return
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422].includes(e.status)
      if (!sent || definite) setRetained(null)
      setCode(e instanceof ApiError ? e.code : '')
      setNotice(sent && !definite ? 'uncertain' : e instanceof ApiError && e.status === 409 ? (isVersionConflict(e.status, e.code) ? 'conflict' : 'business') : e instanceof ApiError && e.status === 422 ? 'refused'
        : e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user, onDone])
  return { run, busy, notice, code, retained, clear: () => { setNotice(''); setCode('') } }
}

export function useOnline() {
  const [offline, setOffline] = useState(!navigator.onLine)
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true)
    addEventListener('online', on); addEventListener('offline', off)
    return () => { removeEventListener('online', on); removeEventListener('offline', off) }
  }, [])
  return offline
}

export function CommandNotice({ t, notice, code, retained, busy, offline, run, reload }: { t: PilotCopy; notice: PilotNotice; code: string; retained: Command | null
  busy: boolean; offline: boolean; run: (c: Command) => Promise<void>; reload: () => void }) {
  if (!notice) return null
  return <div role={notice === 'done' ? 'status' : 'alert'} data-notice={notice}>
    {/* UAT4 item 1: a business 409 reads its own sentence (never the raw code); only a version conflict offers "reload". */}
    <p>{notice === 'business' ? businessProblemMessage(code) : <>{pilotWord(t, 'notice_' + notice)}{code && notice !== 'done' ? <> · <SystemValue value={code}/></> : null}</>}</p>
    {notice === 'uncertain' && retained && <Button type="button" disabled={busy || offline} onClick={() => void run(retained)}>{t.retry}</Button>}
    {notice === 'conflict' && <Button type="button" variant="outline" onClick={reload}>{t.reload}</Button>}
  </div>
}

export type UatRoute = { scope: UatScope; run: string | null; invalid: boolean }
export function readUatRoute(href: string): UatRoute {
  const url = new URL(href, 'http://local'), p = url.searchParams
  const scope = p.get('scope') ?? 'SHIP', runId = p.get('run')
  const invalid = !/^\/app\/role-uat\/?$/.test(url.pathname) || [...p.keys()].some(k => !['scope', 'run'].includes(k) || p.getAll(k).length !== 1) ||
    !(uatScopes as readonly string[]).includes(scope) || runId !== null && !isGuid(runId)
  return { scope: (uatScopes as readonly string[]).includes(scope) ? scope as UatScope : 'SHIP', run: runId && isGuid(runId) ? runId.toLowerCase() : null, invalid }
}
export const uatHref = (scope: UatScope, run?: string) => `/app/role-uat?scope=${scope}${run ? `&run=${run}` : ''}`

export function UatWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = pilotCopy[lang]
  const title = localizedText(lang, 'pairs.m_5b1e7c9d3a2f4e60')
  const [route, setRoute] = useState(() => readUatRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null)
  const [catalog, setCatalog] = useState<UatCatalog | null>(null), [summary, setSummary] = useState<UatSummary | null>(null), [detail, setDetail] = useState<UatRunDetail | null>(null)
  const offline = useOnline()
  const refresh = useCallback(() => setReload(n => n + 1), [])
  const cmd = usePilotCommand(user, offline, refresh)
  useEffect(() => {
    const pop = () => { setRoute(readUatRoute(window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh])
  const move = useCallback((href: string) => {
    if (cmd.retained || cmd.busy) return
    if (!/^\/app\/role-uat(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    // DESIGN-07: a move inside the page asks before unsaved entries of a form are left.
    leaveThen(() => { history.pushState(null, '', href); setRoute(readUatRoute(window.location.href)); cmd.clear(); refresh() })
  }, [cmd, refresh])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setSummary(null); setDetail(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      setUser(await readSession(c.signal))
      const [cat, sum] = await Promise.all([uatApi.catalog(c.signal), uatApi.summary(route.scope, c.signal)])
      setCatalog(cat); setSummary(sum)
      if (route.run) setDetail(await uatApi.run(route.run, c.signal))
    })().then(() => { if (!c.signal.aborted) setLoading(false) })
      .catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload])

  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  const scenarios = catalog?.scenarios.filter(s => s.scope === route.scope) ?? []
  const roles = route.scope === 'SHIP' ? catalog?.shipRoles ?? [] : catalog?.tugRoles ?? []
  type ScenarioRow = { id: string; journey: string; passProof: string; attestedRuns: number; passPercent: number | null }
  const scenarioRows: ScenarioRow[] = scenarios.map(s => { const o = summary?.gate.scenarios.find(x => x.scenarioId === s.id)
    return { id: s.id, journey: scenarioText(s.id, 'journey', s.journey, lang), passProof: scenarioText(s.id, 'passProof', s.passProof, lang), attestedRuns: o?.attestedRuns ?? 0, passPercent: o?.passPercent ?? null } })
  const scenarioColumns: GridColumn<ScenarioRow>[] = [
    { key: 'scenario', header: t.scenario, value: s => `${s.id} ${s.journey}`, cell: s => <><SystemValue value={s.id}/> {s.journey}</>, sortable: true, keep: true },
    { key: 'proof', header: t.passProof, value: s => s.passProof },
    { key: 'attested', header: t.attestedRuns, value: s => s.attestedRuns, sortable: true, align: 'end' },
    // A scenario without an attested run reads "not executed", never 0 % or a pass.
    { key: 'rate', header: t.passRate, value: s => s.passPercent, text: s => s.passPercent == null ? t.notExecuted : `${s.passPercent}%`,
      cell: s => s.passPercent == null ? t.notExecuted : `${s.passPercent}%`, sortable: true, align: 'end', keep: true },
  ]
  type RunRow = UatSummary['runs'][number]
  const runColumns: GridColumn<RunRow>[] = [
    { key: 'role', header: t.role, value: r => r.role, sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'environment', header: t.environment, value: r => r.environment, sortable: true },
    { key: 'build', header: t.build, value: r => r.buildCommit, cell: r => <SystemValue value={r.buildCommit}/> },
    { key: 'pseudonym', header: t.pseudonym, value: r => r.participantPseudonym, sortable: true },
    { key: 'state', header: t.state, value: r => r.state, text: r => pilotWord(t, 'run_' + r.state) + (r.provenance === 'SyntheticUnverified' ? ' ' + t.synthetic : ''), keep: true,
      cell: r => <span data-run-state={r.state}><Badge tone="neutral">{pilotWord(t, 'run_' + r.state)}</Badge>{r.provenance === 'SyntheticUnverified' && <> <Badge tone="warning">{t.synthetic}</Badge></>}</span> },
  ]
  const runCommands: GridCommand<RunRow>[] = [{ key: 'view', kind: 'view', run: rows => { if (rows[0]) move(uatHref(route.scope, rows[0].id)) } }]
  return <div className="product-shell enterprise-shell uat-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="uat-main"/>
    <main id="uat-main" tabIndex={-1} aria-busy={loading || cmd.busy} data-testid="role-uat">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.uatBoundary}</span>}
        actions={<RefreshButton disabled={offline || cmd.busy} onClick={() => leaveThen(refresh)} label={t.refresh}/>}/>
      <nav aria-label={t.scope}><EnterpriseActions align="start">{uatScopes.map(s =>
        <Button key={s} variant={s === route.scope ? 'default' : 'outline'} aria-current={s === route.scope ? 'page' : undefined} onClick={() => move(uatHref(s))}>{pilotWord(t, 'scope_' + s)}</Button>)}
      </EnterpriseActions></nav>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <CommandNotice t={t} {...cmd} offline={offline} reload={refresh}/>
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound : error.status === 0 ? t.offline : problemText(error, t.error)}</p>
        {error.code !== 'invalid_route' && <Button type="button" variant="outline" onClick={refresh}>{t.retry}</Button>}</div>}
      {!loading && !error && summary && <>
        <section aria-label={t.uatGate}>
          <h2>{t.uatGate}</h2>
          <p><GateBadge state={summary.gate.gateState} t={t}/> <Badge tone="neutral" data-uat-state={summary.gate.state}>{pilotWord(t, 'uat_' + summary.gate.state)}</Badge> <small>{t.notAcceptance}</small></p>
          <p>{t.openBlockers}: <strong data-count="blockers">{summary.gate.openBlockers}</strong> · {t.openMajors}: {summary.gate.openMajors} · {t.attestedRuns}: {summary.gate.attestedRuns} · {t.pendingAttestation}: {summary.gate.pendingAttestation}</p>
          {summary.threshold ? <p data-state="threshold">{t.threshold}: {summary.threshold.minScenarioPassPercent}% · {t.maxMajors}: {summary.threshold.maxOpenMajorFindings} · {t.designConformance}: {summary.threshold.requireDesignConformance ? t.yes : t.no} · <SystemValue value={summary.threshold.agreementReference}/></p>
            : <p role="status" data-state="threshold-unset">{t.thresholdUnset}</p>}
          {summary.gate.reasons.length > 0 && <ul aria-label={t.reasons}>{summary.gate.reasons.map(r => <li key={r}><SystemValue value={r}/></li>)}</ul>}
          {/* UXF-09: the scenario summary in the standard grid (read only: the outcomes come from attested human runs). */}
          <EntityGrid id="uat-scenarios" label={t.uatGate} columns={scenarioColumns} rows={scenarioRows} rowKey={row => row.id} rowLabel={row => row.id}
            selection="none" language={lang} exportName={`uat-scenarios-${route.scope.toLowerCase()}`}/>
        </section>
        {summary.canRecordThreshold && <ThresholdForm key={'t' + summary.thresholdSequence} t={t} summary={summary} disabled={disabled} run={cmd.run}/>}
        <section aria-label={t.runs}><h2>{t.runs}</h2>
          <EntityGrid id="uat-runs" label={t.runs} columns={runColumns} rows={summary.runs} rowKey={r => r.id} rowLabel={r => `${r.role} · ${r.participantPseudonym}`}
            selection="single" commands={runCommands} onOpen={r => move(uatHref(route.scope, r.id))} activeKey={route.run} language={lang}
            exportName={`uat-runs-${route.scope.toLowerCase()}`} emptyText={<span data-state="empty">{t.noRuns}</span>}/>
          {summary.canRecord && <RunForm t={t} scope={route.scope} roles={roles} environments={catalog?.environments ?? []} disabled={disabled} run={cmd.run}/>}
        </section>
        {detail && <RunPanel key={detail.run.id + detail.run.version + detail.results.length + detail.findings.length} t={t} detail={detail}
          scenarios={scenarios.map(s => s.id)} actor={user?.actorId ?? ''} disabled={disabled} run={cmd.run}/>}
        <section aria-label={t.openFindings}><h2>{t.openFindings}</h2>
          {summary.openFindings.length === 0 ? <p data-state="empty">{t.noFindings}</p> :
            <ul>{summary.openFindings.map(f => <FindingItem key={f.id + f.version} t={t} f={f} canResolve={summary.canRecord && f.reportedBy !== user?.actorId} disabled={disabled} run={cmd.run}/>)}</ul>}
        </section>
      </>}
    </main>
  </div>
}

// DESIGN-07: every form of this page stands on the shared form layout; a press with open points names them and sends nothing.
function ThresholdForm({ t, summary, disabled, run }: { t: PilotCopy; summary: UatSummary; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [pass, setPass] = useState(''), [majors, setMajors] = useState('0'), [design, setDesign] = useState(true), [ref, setRef] = useState(''), [why, setWhy] = useState('')
  const p = Number(pass), m = Number(majors)
  const form = useDecisionForm({ pass, majors, design, ref, why }, [!(Number.isInteger(p) && p >= 1 && p <= 100) && openField('uat-pass', `${t.threshold} (%)`, pass.trim() ? 'invalid' : 'required'),
    !(Number.isInteger(m) && m >= 0) && openField('uat-majors', t.maxMajors, 'invalid'),
    ref.trim().length < 3 && openField('uat-agreement', t.agreementReference, ref.trim() ? 3 : 'required'),
    why.trim().length < 10 && openField('uat-rationale', t.rationale, why.trim() ? 10 : 'required')])
  return <DecisionForm label={t.recordThreshold} title={t.recordThreshold} form={form} intro={<p>{t.thresholdHint}</p>}
    onSubmit={() => { if (!disabled) void run(uatApi.threshold(summary.scope, p, m, design, ref.trim(), why.trim(), summary.thresholdSequence)) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <EnterpriseField size="short" required label={`${t.threshold} (%)`} htmlFor="uat-pass"><input {...form.input('uat-pass')} type="number" min={1} max={100} value={pass} onChange={e => setPass(e.target.value)}/>{form.error('uat-pass')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.maxMajors} htmlFor="uat-majors"><input {...form.input('uat-majors')} type="number" min={0} value={majors} onChange={e => setMajors(e.target.value)}/>{form.error('uat-majors')}</EnterpriseField>
    <label><input type="checkbox" checked={design} onChange={e => setDesign(e.target.checked)}/>{t.designConformance}</label>
    <EnterpriseField rowStart required label={t.agreementReference} htmlFor="uat-agreement"><input {...form.input('uat-agreement')} maxLength={200} value={ref} onChange={e => setRef(e.target.value)}/>{form.error('uat-agreement')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.rationale} htmlFor="uat-rationale"><textarea {...form.input('uat-rationale')} minLength={10} maxLength={500} value={why} onChange={e => setWhy(e.target.value)}/>{form.error('uat-rationale')}</EnterpriseField>
  </DecisionForm>
}

function RunForm({ t, scope, roles, environments, disabled, run }: { t: PilotCopy; scope: UatScope; roles: string[]; environments: string[]; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [role, setRole] = useState(''), [env, setEnv] = useState(''), [commit, setCommit] = useState(''), [pseudonym, setPseudonym] = useState('')
  const form = useDecisionForm({ role, env, commit, pseudonym }, [!role && openField('uat-role', t.role), !env && openField('uat-env', t.environment),
    !/^[0-9a-f]{7,40}$/.test(commit) && openField('uat-commit', t.build, commit ? 'invalid' : 'required'),
    !/^[A-Z0-9-]{3,32}$/.test(pseudonym) && openField('uat-pseudonym', t.pseudonym, pseudonym ? 'invalid' : 'required')])
  return <DecisionForm label={t.newRun} title={t.newRun} form={form} onSubmit={() => { if (!disabled) void run(uatApi.createRun(scope, role, env, commit, pseudonym)) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <EnterpriseField required label={t.role} htmlFor="uat-role"><select {...form.input('uat-role')} value={role} onChange={e => setRole(e.target.value)}><option value="">—</option>{roles.map(r => <option key={r} value={r}>{r}</option>)}</select>{form.error('uat-role')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.environment} htmlFor="uat-env"><select {...form.input('uat-env')} value={env} onChange={e => setEnv(e.target.value)}><option value="">—</option>{environments.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('uat-env')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.build} htmlFor="uat-commit"><input {...form.input('uat-commit')} pattern="[0-9a-f]{7,40}" value={commit} onChange={e => setCommit(e.target.value.trim())}/>{form.error('uat-commit')}</EnterpriseField>
    <EnterpriseField required label={t.pseudonym} htmlFor="uat-pseudonym"><input {...form.input('uat-pseudonym', 'uat-pseudonym-hint')} value={pseudonym} onChange={e => setPseudonym(e.target.value.trim().toUpperCase())}/>
      <small id="uat-pseudonym-hint">{t.pseudonymHint}</small>{form.error('uat-pseudonym')}</EnterpriseField>
  </DecisionForm>
}

function RunPanel({ t, detail, scenarios, actor, disabled, run }: { t: PilotCopy; detail: UatRunDetail; scenarios: string[]; actor: string; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const r = detail.run
  const latest = (id: string) => detail.results.filter(x => x.scenarioId === id).sort((a, b) => b.attempt - a.attempt)[0]
  return <section aria-label={t.runDetail} data-run={r.id}>
    <h2>{t.runDetail}: {r.role} · {r.participantPseudonym} <Badge tone="neutral">{pilotWord(t, 'run_' + r.state)}</Badge></h2>
    <p>{t.facilitator}: <SystemValue value={r.facilitatorActorId === actor ? t.you : r.facilitatorActorId}/> · {t.attestation}: {r.attestedBy ? <SystemValue value={r.attestedBy}/> : <span data-state="attestation-empty">{t.attestationEmpty}</span>}</p>
    <ul aria-label={t.results}>{scenarios.map(id => { const x = latest(id)
      return <li key={id} data-scenario={id} data-outcome={x?.outcome ?? 'NOT_RUN'}><SystemValue value={id}/> · {pilotWord(t, 'outcome_' + (x?.outcome ?? 'NOT_RUN'))}
        {x?.assisted ? <> · {t.assisted}</> : null}{x?.automatedEvidenceReference ? <> · {t.automatedEvidence}: <SystemValue value={x.automatedEvidenceReference}/></> : null}</li> })}</ul>
    <p>{t.automatedNote}</p>
    {detail.canRecord && <ResultForm t={t} runId={r.id} scenarios={scenarios} disabled={disabled} run={run}/>}
    {detail.canRecord && <FindingForm t={t} runId={r.id} scenarios={scenarios} disabled={disabled} run={run}/>}
    {detail.canRecord && <EnterpriseActions aria-label={t.submitRun}><Button type="button" disabled={disabled} onClick={() => void run(uatApi.submit(r))}>{t.submitRun}</Button></EnterpriseActions>}
    {detail.canAttest && <AttestForm t={t} detail={detail} disabled={disabled} run={run}/>}
    {r.state === 'SUBMITTED' && !detail.canAttest && <p data-state="attestation-other">{t.attestOther}</p>}
  </section>
}

// The outcome of one scenario is chosen by the facilitator; nothing is preselected.
function ResultForm({ t, runId, scenarios, disabled, run }: { t: PilotCopy; runId: string; scenarios: string[]; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [scenario, setScenario] = useState(''), [outcome, setOutcome] = useState(''), [assisted, setAssisted] = useState(false), [evidence, setEvidence] = useState('')
  const form = useDecisionForm({ scenario, outcome, assisted, evidence }, [!scenario && openField('uat-scenario', t.scenario), !outcome && openField('uat-outcome', t.outcome)])
  return <DecisionForm label={t.recordResult} title={t.recordResult} form={form} onSubmit={() => { if (!disabled) void run(uatApi.result(runId, scenario, outcome, null, assisted, evidence.trim() || null, null)) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <EnterpriseField size="short" required label={t.scenario} htmlFor="uat-scenario"><select {...form.input('uat-scenario')} value={scenario} onChange={e => setScenario(e.target.value)}><option value="">—</option>{scenarios.map(s => <option key={s} value={s}>{s}</option>)}</select>{form.error('uat-scenario')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.outcome} htmlFor="uat-outcome"><select {...form.input('uat-outcome')} value={outcome} onChange={e => setOutcome(e.target.value)}><option value="">—</option>{uatOutcomes.map(o => <option key={o} value={o}>{pilotWord(t, 'outcome_' + o)}</option>)}</select>{form.error('uat-outcome')}</EnterpriseField>
    <label><input type="checkbox" checked={assisted} onChange={e => setAssisted(e.target.checked)}/>{t.assisted}</label>
    <EnterpriseField rowStart label={t.automatedEvidence} htmlFor="uat-evidence"><input id="uat-evidence" maxLength={200} value={evidence} onChange={e => setEvidence(e.target.value)}/></EnterpriseField>
  </DecisionForm>
}

// DESIGN-07: a finding names its own scenario (before, it silently took the one chosen in the outcome form above).
function FindingForm({ t, runId, scenarios, disabled, run }: { t: PilotCopy; runId: string; scenarios: string[]; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [scenario, setScenario] = useState(''), [severity, setSeverity] = useState(''), [title, setTitle] = useState(''), [ux, setUx] = useState(false), [design, setDesign] = useState(false)
  const form = useDecisionForm({ scenario, severity, title, ux, design }, [!scenario && openField('uat-finding-scenario', t.scenario), !severity && openField('uat-severity', t.severity),
    title.trim().length < 5 && openField('uat-title', t.findingTitle, title.trim() ? 5 : 'required')])
  return <DecisionForm label={t.recordFinding} title={t.recordFinding} form={form} onSubmit={() => { if (!disabled) void run(uatApi.finding(runId, scenario, severity, ux, design, title.trim())) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <EnterpriseField size="short" required label={t.scenario} htmlFor="uat-finding-scenario"><select {...form.input('uat-finding-scenario')} value={scenario} onChange={e => setScenario(e.target.value)}><option value="">—</option>{scenarios.map(s => <option key={s} value={s}>{s}</option>)}</select>{form.error('uat-finding-scenario')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.severity} htmlFor="uat-severity"><select {...form.input('uat-severity')} value={severity} onChange={e => setSeverity(e.target.value)}><option value="">—</option>{uatSeverities.map(s => <option key={s} value={s}>{pilotWord(t, 'severity_' + s)}</option>)}</select>{form.error('uat-severity')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.findingTitle} htmlFor="uat-title"><input {...form.input('uat-title')} minLength={5} maxLength={200} value={title} onChange={e => setTitle(e.target.value)}/>{form.error('uat-title')}</EnterpriseField>
    <label><input type="checkbox" checked={ux} onChange={e => setUx(e.target.checked)}/>{t.ux}</label>
    <label><input type="checkbox" checked={design} onChange={e => setDesign(e.target.checked)}/>{t.designConformance}</label>
  </DecisionForm>
}

function AttestForm({ t, detail, disabled, run }: { t: PilotCopy; detail: UatRunDetail; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [statement, setStatement] = useState('')
  const form = useDecisionForm({ statement }, [statement.trim().length < 10 && openField('uat-statement', t.statement, statement.trim() ? 10 : 'required')])
  return <DecisionForm label={t.attest} title={t.attest} form={form} intro={<p>{t.attestHint}</p>} onSubmit={() => { if (!disabled) void run(uatApi.attest(detail.run, statement.trim())) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <EnterpriseField size="full" required label={t.statement} htmlFor="uat-statement"><textarea {...form.input('uat-statement')} minLength={10} maxLength={500} value={statement} onChange={e => setStatement(e.target.value)}/>{form.error('uat-statement')}</EnterpriseField>
  </DecisionForm>
}

function FindingItem({ t, f, canResolve, disabled, run }: { t: PilotCopy; f: UatFinding; canResolve: boolean; disabled: boolean; run: (c: Command) => Promise<void> }) {
  return <li data-severity={f.severity}><Badge tone={f.severity === 'BLOCKER' ? 'danger' : 'warning'}>{pilotWord(t, 'severity_' + f.severity)}</Badge> <SystemValue value={f.scenarioId}/> · {f.title}
    {f.isUx ? <> · {t.ux}</> : null}{f.designConformance ? <> · {t.designConformance}</> : null}
    {canResolve && <ResolveForm t={t} f={f} disabled={disabled} run={run}/>}
  </li>
}

// A blocker can only be resolved, never risk-accepted; the resolution is chosen by a person.
function ResolveForm({ t, f, disabled, run }: { t: PilotCopy; f: UatFinding; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [state, setState] = useState(''), [resolution, setResolution] = useState(''), id = 'uat-resolve-' + f.id
  const states = f.severity === 'BLOCKER' ? ['RESOLVED'] : ['RESOLVED', 'ACCEPTED_RISK']
  const form = useDecisionForm({ state, resolution }, [!state && openField(id + '-state', t.resolution),
    resolution.trim().length < 10 && openField(id + '-note', t.resolutionNote, resolution.trim() ? 10 : 'required')])
  return <DecisionForm label={t.resolve} form={form} onSubmit={() => { if (!disabled) void run(uatApi.resolve(f, state, resolution.trim(), null)) }}
    submit={<Button type="submit" disabled={disabled}>{t.resolve}</Button>}>
    <EnterpriseField size="short" required label={t.resolution} htmlFor={id + '-state'}><select {...form.input(id + '-state')} value={state} onChange={e => setState(e.target.value)}><option value="">—</option>{states.map(s => <option key={s} value={s}>{pilotWord(t, 'finding_' + s)}</option>)}</select>{form.error(id + '-state')}</EnterpriseField>
    <EnterpriseField required label={t.resolutionNote} htmlFor={id + '-note'}><input {...form.input(id + '-note')} minLength={10} maxLength={500} value={resolution} onChange={e => setResolution(e.target.value)}/>{form.error(id + '-note')}</EnterpriseField>
  </DecisionForm>
}
