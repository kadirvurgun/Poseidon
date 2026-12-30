import { useEffect, useState, type FormEvent } from 'react'
import { seedText } from '../lib/seed-text'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import { DefinitionFacts, DefinitionPanel, RecordForm, RecordFormActions, RecordFormSection, type GridColumn, type GridCommand } from '../components/patterns'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { ListGrid } from './ListGrid'
import { copyHref, riskStarterApi as api, type RiskStarter, type RiskStarterCopy, type RiskStarterList } from './risk-starter-api'
import { openField, useFormRules } from './form-rules'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { useLeaveGuard } from './use-leave-guard'
import './record-form.css'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-09: optional starter matrices and hazard templates. Each is a POSEIDON proposal with its sources; copying it creates only a DRAFT
// of the company, which another person reviews and publishes in the risk method or template library. Nothing here is approved.
// UXF-10: the starters are the standard grid (search, sort, filter by kind, pages); View opens the sources and the company drafts beside the
// list, "Copy as draft" opens the record form there. The server's two copy rights decide for which kinds the copy is offered.
const copy = localizedCopy('RiskStartersWorkspace_tsx_copy'), more = localizedCopy('Uxf10CRiskStarters')
// The page words win over the UXF-10 additions; the added "Kod" is only the header of the code column.
type Copy = typeof more['tr'] & typeof copy['tr'] & { codeColumn: string }
// A refusal with its own code reads its own sentence (problem.codes); anything else the general text of its kind.
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [403, 409, 422].includes(e.status) && !isVersionConflict(e.status, e.code) ? businessProblemMessage(e.code) : problemText(e, fallback)
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)

export function RiskStartersWorkspace() {
  const [language] = useAppLanguage()
  const c: Copy = { ...more[language as Locale], ...copy[language as Locale], codeColumn: more[language as Locale].code }
  return <EntityWorkspace base="/app/risk-starters" title={c.title} testId="risk-starters" notFound={c.notFound}>
    {({ route, session, go }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
      {session && <Starters c={c} language={language as Locale} csrf={session.csrfToken ?? ''} go={go}/>}
    </>}
  </EntityWorkspace>
}

const kindText = (c: Copy, s: RiskStarter) => s.kind === 'METHOD' ? c.kindMethod : c.kindTemplate
const scopeText = (c: Copy, s: RiskStarter) => s.kind === 'METHOD' ? fill(c.matrixSize, { l: s.likelihoods, s: s.severities }) : fill(c.hazards, { count: s.hazardCount, work: s.workType })

function Starters({ c, language, csrf, go }: { c: Copy; language: Locale; csrf: string; go: (href: string) => void }) {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; data?: RiskStarterList; error?: ApiError }>()
  const [panel, setPanel] = useState<{ code: string; copying: boolean } | null>(null)
  const [done, setDone] = useState<RiskStarterCopy | null>(null)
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
  const canCopy = (s: RiskStarter) => s.kind === 'METHOD' ? list.canCopyMethods : list.canCopyTemplates
  const copiesOf = (s: RiskStarter) => list.copies.filter(x => x.starterCode === s.code)
  const open = panel ? list.items.find(s => s.code === panel.code) ?? null : null
  const columns: GridColumn<RiskStarter>[] = [
    { key: 'title', header: c.starter, value: s => seedText(s.title, language), sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'kind', header: c.kind, value: s => s.kind, text: s => `${c.proposal}, ${kindText(c, s)}`, sortable: true,
      filter: { kind: 'select', options: [...new Set(list.items.map(s => s.kind))].map(k => ({ value: k, label: k === 'METHOD' ? c.kindMethod : c.kindTemplate })) },
      cell: s => <><Badge tone="unknown">{c.proposal}</Badge> <Badge tone="neutral">{kindText(c, s)}</Badge></> },
    { key: 'scope', header: c.scope, value: s => scopeText(c, s) },
    { key: 'code', header: c.codeColumn, value: s => s.code, sortable: true },
    { key: 'version', header: c.version, value: s => s.version },
    { key: 'copies', header: c.copyCount, value: s => copiesOf(s).length, sortable: true, align: 'end' },
  ]
  const commands: GridCommand<RiskStarter>[] = [
    { key: 'copy', kind: 'custom', selection: 'one', label: c.copy, hidden: s => !canCopy(s), run: ([s]) => { setDone(null); setPanel({ code: s.code, copying: true }) } },
  ]
  const close = () => setPanel(null)
  return <div className="risk-starters" data-testid="risk-starters-body">
    <AboutNote><p>{c.proposalNote}</p></AboutNote>
    {done && <p role="status">{fill(c.copied, { code: done.targetCode ?? '' })}</p>}
    <ListGrid id="risk-starters-grid" label={c.title} language={language} rows={list.items} columns={columns} rowKey={s => s.code} rowLabel={s => seedText(s.title, language)}
      activeKey={open?.code ?? null} onOpen={s => setPanel({ code: s.code, copying: false })} commands={commands}
      panel={open ? <DefinitionPanel title={seedText(open.title, language)} code={`${open.code} · ${open.version}`} onClose={close} language={language} testId="risk-starter-panel">
        <p data-starter={open.code}><Badge tone="unknown">{c.proposal}</Badge> <Badge tone="neutral">{kindText(c, open)}</Badge></p>
        <DefinitionFacts items={[{ key: 'scope', label: c.scope, value: scopeText(c, open) }]}/>
        <h3>{c.sources}</h3>
        <ul>{open.sourceNotes.map(n => <li key={n}>{n}</li>)}</ul>
        {!canCopy(open) && <p className="technical-note">{c.noCopyRight}</p>}
        {canCopy(open) && (panel?.copying
          ? <CopyForm key={open.code} c={c} language={language} s={open} csrf={csrf} onCancel={() => setPanel({ code: open.code, copying: false })}
            onCopied={x => { setDone(x); setPanel({ code: open.code, copying: false }); setAttempt(n => n + 1) }}/>
          : <Button onClick={() => { setDone(null); setPanel({ code: open.code, copying: true }) }}>{c.copy}</Button>)}
        {copiesOf(open).length > 0 && <>
          <h3>{c.copies}</h3>
          <ul>{copiesOf(open).map(x => <li key={x.id}>{x.targetCode ?? c.removed} · {x.targetStatus ?? c.removed} · <DateTimeText value={x.copiedAt}/></li>)}</ul>
          <p><a href={copyHref} onClick={e => { e.preventDefault(); go(copyHref) }}>{c.openLibrary}</a></p>
        </>}
      </DefinitionPanel> : null}/>
  </div>
}

function CopyForm({ c, language, s, csrf, onCancel, onCopied }: { c: Copy; language: Locale; s: RiskStarter; csrf: string; onCancel: () => void; onCopied: (copy: RiskStarterCopy) => void }) {
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const id = `code-${s.code}`, guard = useLeaveGuard(code.trim() !== '' && !busy)
  const rules = useFormRules([code.trim() === '' && openField(id, c.code, 'required', language)], language)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!rules.pass()) return
    setBusy(true); setError(null)
    try { const copied = await api.send(api.copy(s.code, code.trim()), csrf, new AbortController().signal); setCode(''); onCopied(copied) }
    catch (err) { setError(refusal(err, c.copyError)) } finally { setBusy(false) }
  }
  return <RecordForm label={`${c.copy}: ${s.title}`} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
    <form className="form-sheet" aria-label={`${c.copy}: ${s.title}`} onSubmit={e => void submit(e)} noValidate>{guard}
      <RecordFormSection title={c.copy} description={c.copyHint} columns>
        <EnterpriseField label={c.code} htmlFor={id} required size="short"><input id={id} maxLength={50} value={code} onChange={e => setCode(e.target.value)} autoComplete="off" {...rules.field(id)}/>{rules.error(id)}</EnterpriseField>
      </RecordFormSection>
      {error && <p role="alert">{error}</p>}
      <RecordFormActions label={c.copy} language={language} problems={rules.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{c.cancel}</Button>}
        submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
    </form>
  </RecordForm>
}
