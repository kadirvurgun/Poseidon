import { useEffect, useState, type ReactNode } from 'react'
import { useAppLanguage } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, vessels as readVessels, type Session, type Vessel } from './api'
import { send as sendEvaluation, type Evaluation, type EvaluationResult, type Reason } from './applicability-api'
import { followUpCopyOf, refusal, useOffline, usePageRoute, type FollowUpCopy } from './follow-up-view'
import { DateField, day, Failed } from './FollowUpPageParts'
import { isGuid } from './identifiers'
import { readRegulatoryRoute, readRegulatoryScreen, type Page, type RuleRow } from './regulatory-screens-api'
import { failureKind } from './risk-api'
import { RiskBanner, type RiskIssue } from './RiskWorkspaceParts'
import { word } from './technical-screens-view'
import './analytics.css'
import './risk-workspace.css'
import { DateTimeText } from '../components/DateTimeText'
import { AboutNote } from '../components/patterns/AboutNote'

// future-regulation-sandbox; 60.03. The existing simulation runs twice for one ship: today and on a later date. It reads the rules and the ship facts as
// they are recorded today, so it is no forecast. The server stores no evaluation, and nothing on this page approves or activates a rule.
type Route = { vessel: string | null; invalid: boolean }
export function readTrialRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/future-regulation-sandbox(?:\/([^/]+))?\/?$/.exec(location.pathname), vessel = match?.[1]?.toLowerCase() ?? null, invalid = !match || vessel !== null && !isGuid(vessel) || location.search !== ''
  return { vessel: invalid ? null : vessel, invalid }
}
const inside = /^\/app\/future-regulation-sandbox(?:\/|$|\?)/, maxRules = 64
type Loaded = { user: Session; vessels: Vessel[]; rules: Page<RuleRow> | null }
type Answer = { date: string; now: Evaluation; later: Evaluation }

export function RuleTrialWorkspace() {
  const [language, setLanguage] = useAppLanguage(), [{ vessel, invalid }, go] = usePageRoute(inside, readTrialRoute), x = followUpCopyOf(language), title = x.titles.trial
  return <Surface key={vessel ?? 'fleet'} vessel={vessel} invalid={invalid} x={x} title={title} go={go} chrome={session => <EnterpriseChrome session={session} vessel={vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="trial-main"/>}/>
}

function Surface({ vessel, invalid, x, title, go, chrome }: { vessel: string | null; invalid: boolean; x: FollowUpCopy; title: string; go: (href: string) => void; chrome: (session: Session | null) => ReactNode }) {
  const { f, r: t } = x, offline = useOffline(), [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [offset, setOffset] = useState(0)
  const [chosen, setChosen] = useState<ReadonlyMap<string, string>>(new Map()), [date, setDate] = useState<string | null>(null), [answer, setAnswer] = useState<Answer | null>(null), [busy, setBusy] = useState(false), [issue, setIssue] = useState<{ kind: RiskIssue; code: string | null }>({ kind: null, code: null })
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      if (!vessel) return { user, vessels: (await readVessels(0, '', signal)).items, rules: null }
      return { user, vessels: [], rules: (await readRegulatoryScreen({ ...readRegulatoryRoute('/app/applicability-rule-builder'), offset }, signal)).rules }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } }).catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [vessel, invalid, offset, attempt])
  const reload = () => { setFailed(null); setIssue({ kind: null, code: null }); setAttempt(n => n + 1) }
  // A changed question removes the old answer, so a result never stands next to another date or rule.
  const ask = (change: () => void) => { setAnswer(null); change() }
  const ruleName = (r: RuleRow) => [x.language === 'tr' ? r.titleTr ?? r.titleEn : r.titleEn ?? r.titleTr, r.label].filter(Boolean).join(' · ') || x.g.kind_RULE
  const toggle = (r: RuleRow) => ask(() => setChosen(old => { const next = new Map(old); if (!next.delete(r.id)) next.set(r.id, ruleName(r)); return next }))
  const run = async () => {
    const csrf = loaded?.user.csrfToken; if (!csrf || !vessel || !date) return
    setBusy(true); setAnswer(null); setIssue({ kind: null, code: null })
    const simulate = async (asOf: string | null) => {
      const value = await sendEvaluation({ key: crypto.randomUUID(), path: 'applicability/simulate', method: 'POST', body: JSON.stringify({ vesselId: vessel, ruleIds: [...chosen.keys()], asOf }), kind: 'evaluate' }, csrf, new AbortController().signal) as Evaluation
      // Only a trial for this ship with exactly the chosen rules is shown.
      if (!value.simulation || value.vesselId !== vessel || value.results.length !== chosen.size || value.results.some(r => !chosen.has(r.ruleId))) throw new ApiError(502, 'invalid_applicability_contract')
      return value
    }
    try { const now = await simulate(null), later = await simulate(`${date}T00:00:00Z`); setAnswer({ date, now, later }) }
    catch (error) { setIssue({ kind: failureKind(error), code: error instanceof ApiError ? error.code : null }) } finally { setBusy(false) }
  }
  const why = refusal(issue.code, x), rules = loaded?.rules
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">{chrome(loaded?.user ?? null)}
    <main id="trial-main" tabIndex={-1} className="risk-workspace" data-testid="future-regulation-sandbox">
      <EnterprisePageHeader eyebrow={x.assurance} title={title} description={<span className="risk-gate-notice">{f.noticeTrial}</span>} actions={vessel ? <Button variant="outline" onClick={() => go('/app/future-regulation-sandbox')}>{x.changeVessel}</Button> : undefined}/>
      <AboutNote><p data-state="TRIAL">{f.trialBasis}</p></AboutNote>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {why ? <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div> : <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload}/>}
      {invalid ? <p role="alert">{x.t.invalidRoute}</p> : failed ? <Failed status={failed.status} x={x} reload={reload}/> : !loaded ? <p role="status">{t.loading}</p>
        : !vessel ? <section className="risk-panel"><p>{x.t.chooseVessel}</p>{!loaded.vessels.length ? <p role="status">{x.t.noVessels}</p> : <ul className="risk-list">{loaded.vessels.map(v => <li key={v.id}><Button variant="link" onClick={() => go(`/app/future-regulation-sandbox/${v.id}`)}>{v.code} · {v.name}</Button></li>)}</ul>}</section>
        : <>
          <section className="risk-panel" aria-labelledby="trial-rules"><h2 id="trial-rules">{x.g.kind_RULE}</h2>
            {!rules ? <p role="status">{x.g.rulesWithheld}</p> : !rules.items.length ? <p role="status">{x.g.empty}</p> : <ul className="risk-list">{rules.items.map(r => <li key={r.id} data-state={r.state}><label className="risk-check">
              <input type="checkbox" disabled={busy || r.state === 'UNREADABLE' || !chosen.has(r.id) && chosen.size >= maxRules} checked={chosen.has(r.id)} onChange={() => toggle(r)}/> {ruleName(r)}</label>
              <small> {t.effectiveFrom}: <DateTimeText value={r.effectiveFrom} language={x.language} empty={x.t.notSet}/>{r.exampleOnly && <> · {x.g.exampleOnly}</>}{r.state !== 'READABLE' && <> · {x.g[`rule_${r.state}`]}</>}</small></li>)}</ul>}
            {rules && (offset > 0 || rules.hasMore) && <EnterpriseActions><Button variant="outline" disabled={busy || offset === 0} onClick={() => setOffset(n => Math.max(0, n - rules.limit))}>{x.c.previous}</Button>
              <Button variant="outline" disabled={busy || !rules.hasMore} onClick={() => setOffset(n => n + rules.limit)}>{x.c.next}</Button></EnterpriseActions>}
            <DateField label={f.trialDate} value={date} min={day(1)} max={day(3650)} onChange={value => ask(() => setDate(value))}/>
            <Button disabled={busy || offline || !date || chosen.size === 0} onClick={() => void run()}>{f.trialRun} ({chosen.size})</Button></section>
          {answer && <section className="risk-panel" aria-labelledby="trial-result" data-testid="trial-result"><h2 id="trial-result">{x.t.result}</h2><p className="risk-note">{f.trialResultNote}</p>
            <div className="analytics-table" tabIndex={0} role="region" aria-label={x.t.result}><table><thead><tr><th scope="col">{x.g.kind_RULE}</th><th scope="col">{x.today}</th><th scope="col"><DateTimeText value={answer.date}/></th><th scope="col">{x.s.delta}</th></tr></thead>
              <tbody>{answer.now.results.map(now => { const later = answer.later.results.find(r => r.ruleId === now.ruleId)!, differs = now.prediction.result !== later.prediction.result
                return <tr key={now.ruleId} data-differs={differs}><th scope="row">{chosen.get(now.ruleId)}</th><td><Outcome result={now} x={x}/></td><td><Outcome result={later} x={x}/></td><td>{differs ? f.trialDiffers : f.trialSame}</td></tr> })}</tbody></table></div></section>}
        </>}
    </main></div>
}

// Truth 0 is UNKNOWN in the rule engine: a fact that nobody recorded, or a recorded one that cannot be used.
const unknownFields = (r: Reason): string[] => r.children.length ? r.children.flatMap(unknownFields) : r.truth === 0 && r.field ? [r.field] : []
function Outcome({ result, x }: { result: EvaluationResult; x: FollowUpCopy }) {
  const p = result.prediction, fields = [...new Set(unknownFields(p.reason))]
  return <><span className="risk-badge risk-badge-open" data-state={p.result}>{p.result === 'REVIEW_REQUIRED' ? x.t.rs_REVIEW_REQUIRED : word(x.f, 'rr_', p.result)}</span>
    {p.result !== 'NOT_CURRENT' && fields.length > 0 && <p><small>{x.g.missingInputs}: {fields.map(key => <code key={key}>{key} </code>)}</small></p>}</>
}
