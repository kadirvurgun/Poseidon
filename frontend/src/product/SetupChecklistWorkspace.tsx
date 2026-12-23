import { useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, request } from './api'
import { decodeEnterpriseNavigation } from './enterprise-navigation'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { loadSetupChecklist, nextSetupStep, setupStepDestination, type SetupChecklist, type SetupStep } from './setup-checklist-api'

// SET-01 (docs/analysis/product-ux-gap-20261211.md §2.1 Altyapı): "İlk kurulum" lists the master data a tenant defines after
// purchase, in order, with the server's count per step. Read-only. A step the caller may not read is "not readable", never
// "missing"; a link is offered only when the server navigation grants that step's page, and that page re-checks access.
const copy = localizedCopy('SetupChecklistWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/setup-checklist'
type Loaded = { checklist: SetupChecklist; granted: ReadonlyMap<string, string> }
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)
const stepTitle = (c: Copy, step: SetupStep) => (c as Record<string, string>)[`step_${step.key.replace(/-/g, '_')}`]
const stepHint = (c: Copy, step: SetupStep) => (c as Record<string, string>)[`hint_${step.key.replace(/-/g, '_')}`]

export function SetupChecklistWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="setup-checklist" className="setup-checklist-workspace" notFound={c.notFound}>
    {({ route, session, go }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
      {session && <Checklist c={c} go={go}/>}
    </>}
  </EntityWorkspace>
}

function Checklist({ c, go }: { c: Copy; go: (href: string) => void }) {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; data?: Loaded; error?: ApiError }>()
  useEffect(() => {
    const controller = new AbortController()
    Promise.all([loadSetupChecklist(controller.signal), request<unknown>('workspace', controller.signal).then(decodeEnterpriseNavigation)])
      .then(([checklist, navigation]) => setState({ attempt, data: { checklist, granted: new Map(navigation.destinations.map(d => [d.key, d.href])) } }))
      .catch(error => { if (!controller.signal.aborted) setState({ attempt, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [attempt])
  if (!state || state.attempt !== attempt) return <StateMessage kind="loading" title={c.loading}/>
  if (state.error) return state.error.status === 403 ? <StateMessage kind="denied" title={c.forbidden}/>
    : <StateMessage kind="error" title={c.loadError} actions={<Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{c.retry}</Button>}/>
  const { checklist, granted } = state.data!
  const done = checklist.steps.filter(s => s.state === 'COMPLETE').length, unreadable = checklist.steps.filter(s => s.state === 'NOT_READABLE').length
  const next = nextSetupStep(checklist)
  return <section className="technical-panel" aria-labelledby="setup-checklist-summary">
    <p id="setup-checklist-summary" role="status" data-testid="setup-summary">
      {fill(c.summary, { done, total: checklist.steps.length })}{unreadable > 0 && <> · {fill(c.unreadableSummary, { count: unreadable })}</>}
      {next === null && unreadable === 0 && <> · {c.allDone}</>}
    </p>
    <p className="technical-note">{c.asOf}: <DateTimeText value={checklist.asOf}/> · {c.basis}</p>
    <ol className="setup-checklist" data-testid="setup-steps">{checklist.steps.map((step, index) => {
      const href = granted.get(setupStepDestination[step.key])
      return <li key={step.key} data-step={step.key} data-state={step.state} aria-current={step.key === next ? 'step' : undefined}>
        <h3>{index + 1}. {stepTitle(c, step)} {step.key === next && <Badge tone="info">{c.nextStep}</Badge>}</h3>
        <p>{stepHint(c, step)}</p>
        <p>{step.state === 'COMPLETE' ? <Badge tone="success">{c.stateComplete}</Badge> : step.state === 'MISSING' ? <Badge tone="warning">{c.stateMissing}</Badge>
          : <Badge tone="unknown">{c.stateNotReadable}</Badge>}{' '}
          {step.count !== null && <span>{fill(c.countText, { count: step.count })}</span>}</p>
        {href ? <Button variant={step.key === next ? 'default' : 'outline'} size="sm" aria-label={`${c.open}: ${stepTitle(c, step)}`} onClick={() => go(href)}>{c.open}</Button>
          : <p className="technical-note">{c.noAccessLink}</p>}
      </li>
    })}</ol>
  </section>
}
