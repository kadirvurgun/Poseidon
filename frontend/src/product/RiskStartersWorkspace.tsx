import { useEffect, useState, type FormEvent } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader, EnterpriseSectionHeader } from './EnterprisePatterns'
import { copyHref, riskStarterApi as api, type RiskStarter, type RiskStarterCopy, type RiskStarterList } from './risk-starter-api'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import './record-form.css'

// NP-09: optional starter matrices and hazard templates. Each is a POSEIDON proposal with its sources; copying it creates only a DRAFT
// of the company, which another person reviews and publishes in the risk method or template library. Nothing here is approved.
const copy = localizedCopy('RiskStartersWorkspace_tsx_copy')
type Copy = typeof copy['tr']
// A refusal with its own code reads its own sentence (problem.codes); anything else the general text of its kind.
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [403, 409, 422].includes(e.status) && !isVersionConflict(e.status, e.code) ? businessProblemMessage(e.code) : problemText(e, fallback)
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)

export function RiskStartersWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base="/app/risk-starters" title={c.title} testId="risk-starters" notFound={c.notFound}>
    {({ route, session, go }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
      {session && <Starters c={c} csrf={session.csrfToken ?? ''} go={go}/>}
    </>}
  </EntityWorkspace>
}

function Starters({ c, csrf, go }: { c: Copy; csrf: string; go: (href: string) => void }) {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; data?: RiskStarterList; error?: ApiError }>()
  useEffect(() => {
    const controller = new AbortController()
    api.list(controller.signal).then(data => setState({ attempt, data }))
      .catch(error => { if (!controller.signal.aborted) setState({ attempt, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [attempt])
  if (!state || state.attempt !== attempt) return <StateMessage kind="loading" title={c.loading}/>
  if (state.error) return state.error.status === 403 ? <StateMessage kind="denied" title={c.forbidden}/>
    : <StateMessage kind="error" title={c.loadError} actions={<Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{c.retry}</Button>}/>
  const list = state.data!
  return <div className="risk-starters" data-testid="risk-starters-body">
    <p role="note" className="technical-note">{c.proposalNote}</p>
    <ul className="risk-starters__list">{list.items.map(s => <Starter key={s.code} c={c} s={s} csrf={csrf} go={go}
      canCopy={s.kind === 'METHOD' ? list.canCopyMethods : list.canCopyTemplates} copies={list.copies.filter(x => x.starterCode === s.code)} copied={() => setAttempt(n => n + 1)}/>)}</ul>
  </div>
}

function Starter({ c, s, csrf, go, canCopy, copies, copied }: { c: Copy; s: RiskStarter; csrf: string; go: (href: string) => void; canCopy: boolean; copies: RiskStarterCopy[]; copied: () => void }) {
  const [open, setOpen] = useState(false)
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<RiskStarterCopy | null>(null)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (code.trim() === '') { setError(c.codeRequired); return }
    setBusy(true); setError(null)
    try { setDone(await api.send(api.copy(s.code, code.trim()), csrf, new AbortController().signal)); setOpen(false); setCode(''); copied() }
    catch (err) { setError(refusal(err, c.copyError)) } finally { setBusy(false) }
  }
  return <li className="technical-panel" data-starter={s.code}>
    <EnterpriseSectionHeader title={s.title} description={<span>{s.kind === 'METHOD' ? fill(c.matrixSize, { l: s.likelihoods, s: s.severities }) : fill(c.hazards, { count: s.hazardCount, work: s.workType })}</span>}
      actions={canCopy && !open ? <Button onClick={() => { setOpen(true); setError(null) }}>{c.copy}</Button> : undefined}/>
    <p><Badge tone="unknown">{c.proposal}</Badge> <Badge tone="neutral">{s.kind === 'METHOD' ? c.kindMethod : c.kindTemplate}</Badge> <span className="technical-note">{s.code} · {s.version}</span></p>
    <h3>{c.sources}</h3>
    <ul>{s.sourceNotes.map(n => <li key={n}>{n}</li>)}</ul>
    {!canCopy && <p className="technical-note">{c.noCopyRight}</p>}
    {open && <form className="record-form" aria-label={`${c.copy}: ${s.title}`} onSubmit={e => void submit(e)} noValidate>
      <EnterpriseField label={c.code} htmlFor={`code-${s.code}`}><input id={`code-${s.code}`} maxLength={50} value={code} onChange={e => setCode(e.target.value)} autoComplete="off"/></EnterpriseField>
      <p className="technical-note">{c.copyHint}</p>
      {error && <p role="alert">{error}</p>}
      <EnterpriseActions layout="form"><Button type="button" variant="outline" onClick={() => setOpen(false)}>{c.cancel}</Button><Button type="submit" disabled={busy}>{c.save}</Button></EnterpriseActions>
    </form>}
    {done && <p role="status">{fill(c.copied, { code: done.targetCode ?? '' })}</p>}
    {copies.length > 0 && <>
      <h3>{c.copies}</h3>
      <ul>{copies.map(x => <li key={x.id}>{x.targetCode ?? c.removed} · {x.targetStatus ?? c.removed} · <DateTimeText value={x.copiedAt}/></li>)}</ul>
      <p><a href={copyHref} onClick={e => { e.preventDefault(); go(copyHref) }}>{c.openLibrary}</a></p>
    </>}
  </li>
}
