import { DateTimeText } from '../components/DateTimeText'
import { useEffect, useMemo, useState } from 'react'
import { RefreshButton } from './EnterprisePatterns'
import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { formatInstant } from '../lib/datetime'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { SystemValue } from '../components/CodeLabel'
import { StateMessage } from '../components/ui/state-message'
import { ApiError } from './api'
import { planningCopy, ReasonText } from './crew-planning-shared'
import { suitability, type CrewSuitability, type SuitabilityFactorCode, type SuitabilityResult, type SuitabilityState } from './crew-suitability-api'

// RAD-004: the six assignment factors of one assignment on one panel. Only PASS is green; MISSING and UNKNOWN are never
// shown as positive. "Eligible" is advisory: the assignment decision stays with an authorised person.
const words = localizedCopy('CrewSuitabilityPanel_tsx_copy')
type Words = (typeof words)['en']
const stateTone: Record<SuitabilityState, BadgeTone> = { PASS: 'success', FAIL: 'danger', MISSING: 'warning', UNKNOWN: 'unknown' }
const resultTone: Record<SuitabilityResult, BadgeTone> = { ELIGIBLE: 'success', NOT_ELIGIBLE: 'danger', REVIEW_REQUIRED: 'warning' }
// Where each factor's records are kept and corrected.
const sourcePage: Record<SuitabilityFactorCode, string> = {
  STCW_COMPETENCY: 'crew-certificates', MEDICAL_FITNESS: 'crew-certificates', VESSEL_TYPE: 'training-position-matrix',
  MANDATORY_TRAINING: 'competency-management', REST_HOURS: 'watchkeeping', POSITION_COMPETENCE: 'competency-management',
}
const configPage = 'training-position-matrix'
const configReasons = ['REQUIREMENT_NOT_CONFIGURED_FOR_POSITION', 'VESSEL_TYPE_REQUIREMENT_NOT_CONFIGURED']

function Reason({ w, plan, code }: { w: Words; plan: ReturnType<typeof planningCopy>; code: string }) {
  const own = (w as Record<string, string>)['r_' + code]
  return own ? <>{own} <bdi dir="ltr"><SystemValue value={code}/></bdi></> : <ReasonText t={plan} code={code}/>
}

export function CrewSuitabilityPanel({ vessel, assignment, language, refresh = 0 }: { vessel: string; assignment: string; language: AppLocale; refresh?: number }) {
  const w = words[language], plan = useMemo(() => planningCopy(language), [language])
  const [view, setView] = useState<CrewSuitability | null>(null), [failure, setFailure] = useState<'denied' | 'error' | null>(null), [generation, reload] = useState(0)
  const scope = `${vessel}:${assignment}:${refresh}:${generation}`
  const [previous, setPrevious] = useState(scope)
  // A changed scope withdraws the previous answer in the same render; a stale "eligible" is never shown.
  if (previous !== scope) { setPrevious(scope); setView(null); setFailure(null) }
  useEffect(() => {
    const c = new AbortController()
    suitability(vessel, assignment, c.signal).then(v => { if (!c.signal.aborted) setView(v) }).catch(e => {
      if (!c.signal.aborted) setFailure(e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'error')
    })
    return () => c.abort()
  }, [vessel, assignment, refresh, generation])
  const page = (screen: string) => `/app/${screen}/${encodeURIComponent(vessel)}`
  return <section className="crew-suitability" aria-labelledby="crew-suitability-title">
    <h2 id="crew-suitability-title">{w.title}</h2>
    <p>{w.intro}</p>
    {!view && !failure && <p role="status">{w.loading}</p>}
    {failure && <p role="alert">{failure === 'denied' ? w.denied : w.error}</p>}
    <RefreshButton onClick={() => reload(x => x + 1)} label={w.refresh}/>
    {view && <>
      <p><span>{w.result}: </span><Badge tone={resultTone[view.result]} data-testid="crew-suitability-result">{w['result_' + view.result as keyof Words]}</Badge></p>
      {/* ADVISORY: this tenant's gate only warns, so "cannot be completed" would be untrue; the warning says so instead. */}
      {view.enforcement === 'ADVISORY'
        ? <StateMessage kind="warning" title={w.advisory} data-testid="crew-suitability-advisory"/>
        : view.result !== 'ELIGIBLE' && <p role="status">{w.blocked}</p>}
      <p><strong>{w.decisionNote}</strong></p>
      <dl className="crew-suitability-context">
        <div><dt>{w.window}</dt><dd>{view.window ? <><DateTimeText value={view.window.from} language={language}/> – <DateTimeText value={view.window.to} language={language}/></> : w.notRecorded}</dd></div>
        <div><dt>{w.vesselType}</dt><dd>{view.vesselTypeCode ? <bdi dir="ltr">{view.vesselTypeCode}</bdi> : w.notRecorded}</dd></div>
        <div><dt>{w.asOf}</dt><dd>{formatInstant(view.evaluatedAt, { locale: language })}</dd></div>
      </dl>
      {view.reasons.length > 0 && <ul>{view.reasons.map(r => <li key={r}><Reason w={w} plan={plan} code={r}/></li>)}</ul>}
      <table className="crew-suitability-factors">
        <caption className="sr-only">{w.title}</caption>
        <thead><tr><th scope="col">{w.factor}</th><th scope="col">{w.state}</th><th scope="col">{w.reasons}</th><th scope="col">{w.sources}</th></tr></thead>
        <tbody>{view.factors.map(f => <tr key={f.code} data-factor={f.code}>
          <th scope="row">{w['f_' + f.code as keyof Words]}</th>
          <td><Badge tone={stateTone[f.state]}>{w['s_' + f.state as keyof Words]}</Badge></td>
          <td>{f.reasons.length === 0 ? '—' : <ul>{f.reasons.map(r => <li key={r}><Reason w={w} plan={plan} code={r}/></li>)}</ul>}</td>
          <td>
            <a href={page(f.reasons.some(r => configReasons.includes(r)) ? configPage : sourcePage[f.code])}>{w.openSource}</a>
            {f.sources.length > 0 && <details><summary>{w.sourceCount.replace('{{count}}', String(f.sources.length))}</summary><ul>{f.sources.map(s => <li key={s.requirementId}>
              <span>{w.requirement}: <bdi dir="ltr"><SystemValue value={s.requirementType}/></bdi> </span>
              <Badge tone={stateTone[s.state]}>{w['s_' + s.state as keyof Words]}</Badge> <Reason w={w} plan={plan} code={s.reason}/>
              {s.recordId && <> · {w.record}: <bdi dir="ltr">{s.recordId.slice(0, 8)}</bdi></>}
            </li>)}</ul></details>}
          </td>
        </tr>)}</tbody>
      </table>
    </>}
  </section>
}
