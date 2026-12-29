import { useCallback, useEffect, useState } from 'react'
import { localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseField, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { DecisionForm, RequiredMark, openField, useDecisionForm } from './decision-form'
import { leaveThen } from './leave-guard'
import { ApiError, session as readSession, type Session } from './api'
import type { Command } from './tug-readiness-api'
import { pilotGateApi, supportItems, supportStates, type PilotDecisionCode, type PilotGateView } from './pilot-gate-api'
import { CommandNotice, GateBadge, pilotCopy, pilotWord, useOnline, usePilotCommand, type PilotCopy } from './UatWorkspace'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { EntityGrid, type GridColumn } from '../components/patterns'
import { problemText } from './request-problem'
import { navigateTo } from './app-navigation';

// S11 WP-D DEV-075 pilot go/no-go review (18.01 row 76; DoR DoD Gates row 4; 23.03 §5). The review is advisory and
// never shows GO: UNKNOWN/DEFERRED gates and unknown/open P0 recommend NO-GO. Only the appointed Product Owner records
// a decision bound to the exact review hash; GO is offered only for a GO-eligible review.
export function PilotGateWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = pilotCopy[lang]
  const title = localizedText(lang, 'pairs.m_5b1e7c9d3a2f4e61')
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null), [data, setData] = useState<PilotGateView | null>(null)
  const offline = useOnline()
  const refresh = useCallback(() => setReload(n => n + 1), [])
  const cmd = usePilotCommand(user, offline, refresh)
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setData(null)
      if (!/^\/app\/pilot-gate\/?$/.test(window.location.pathname) || window.location.search) throw new ApiError(400, 'invalid_route')
      setUser(await readSession(c.signal))
      setData(await pilotGateApi.read(c.signal))
    })().then(() => { if (!c.signal.aborted) setLoading(false) })
      .catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [reload])
  const move = useCallback((href: string) => { if (!cmd.retained && !cmd.busy) navigateTo(href) }, [cmd])
  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  return <div className="product-shell enterprise-shell pilot-gate-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="pilot-gate-main"/>
    <main id="pilot-gate-main" tabIndex={-1} aria-busy={loading || cmd.busy} data-testid="pilot-gate">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.gateBoundary}</span>}
        actions={<RefreshButton disabled={offline || cmd.busy} onClick={() => leaveThen(refresh)} label={t.refresh}/>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <CommandNotice t={t} {...cmd} offline={offline} reload={refresh}/>
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 0 ? t.offline : problemText(error, t.error)}</p>
        {error.code !== 'invalid_route' && <Button type="button" variant="outline" onClick={refresh}>{t.retry}</Button>}</div>}
      {!loading && !error && data && <Review t={t} data={data} disabled={disabled} run={cmd.run}/>}
    </main>
  </div>
}

function Review({ t, data, disabled, run }: { t: PilotCopy; data: PilotGateView; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const r = data.review
  type Gate = PilotGateView['review']['gates'][number]
  const gateColumns: GridColumn<Gate>[] = [
    { key: 'gate', header: t.gate, value: g => pilotWord(t, 'g_' + g.gate), sortable: true, keep: true },
    { key: 'state', header: t.state, value: g => g.state, text: g => pilotWord(t, 'gate_' + g.state), cell: g => <GateBadge state={g.state} t={t}/>, sortable: true, keep: true,
      filter: { kind: 'select', options: [...new Set(r.gates.map(g => g.state))].map(s => ({ value: s, label: pilotWord(t, 'gate_' + s) })) } },
    // QA-017 (UAT 29.12.2026): the internal source name of a gate ("DeferredSource", "UatRecords") is not a business column; it stays in the export.
    { key: 'reasons', header: t.reasons, value: g => g.reasons.join(', '),
      cell: g => g.reasons.length === 0 ? '—' : <ul>{g.reasons.map(x => <li key={x}><SystemValue value={x}/></li>)}</ul> },
  ]
  type Decision = PilotGateView['decisions'][number]
  const decisionColumns: GridColumn<Decision>[] = [
    { key: 'sequence', header: '#', value: d => d.sequence, sortable: true, align: 'end' },
    { key: 'decision', header: t.decide, value: d => pilotWord(t, 'decision_' + d.decision), cell: d => <span data-decision={d.decision}>{pilotWord(t, 'decision_' + d.decision)}</span>, sortable: true, keep: true },
    { key: 'recommendation', header: t.advisory, value: d => pilotWord(t, 'rec_' + d.recommendation) },
    { key: 'validity', header: t.state, value: d => d.validity, text: d => pilotWord(t, 'validity_' + d.validity), keep: true,
      cell: d => <Badge tone={d.validity === 'STALE' ? 'warning' : 'neutral'} data-validity={d.validity}>{pilotWord(t, 'validity_' + d.validity)}</Badge> },
    { key: 'rationale', header: t.rationale, value: d => d.rationale },
    { key: 'conditions', header: t.conditions, value: d => d.conditions.join('; '), cell: d => d.conditions.length > 0 ? <ul>{d.conditions.map(c => <li key={c}>{c}</li>)}</ul> : '' },
  ]
  return <>
    <section aria-label={t.review}>
      <h2>{t.review}</h2>
      <p><Badge tone={r.recommendation === 'NO_GO_RECOMMENDED' ? 'danger' : 'info'} data-recommendation={r.recommendation}>{pilotWord(t, 'rec_' + r.recommendation)}</Badge> <small>{t.advisory}</small></p>
      <p>{t.openP0}: <strong data-count="p0">{r.openP0 === null ? t.unknown : r.openP0}</strong> · <DateTimeText value={data.assessedAt}/></p>
      {/* UXF-09: the gates in the standard grid (read only; the states come from the gate sources, never from this screen). */}
      <EntityGrid id="pilot-gates" label={t.review} columns={gateColumns} rows={r.gates} rowKey={g => g.gate} rowLabel={g => pilotWord(t, 'g_' + g.gate)}
        selection="none" exportName="pilot-gates"/>
    </section>
    <section aria-label={t.support}>
      <h2>{t.support}</h2>
      <ul>{data.support.map(s => <SupportItem key={s.item + (s.latest?.sequence ?? 0)} t={t} item={s.item} latest={s.latest} canRecord={data.canRecordSupport} disabled={disabled} run={run}/>)}</ul>
    </section>
    <section aria-label={t.decisions}>
      <h2>{t.decisions}</h2>
      <EntityGrid id="pilot-decisions" label={t.decisions} columns={decisionColumns} rows={data.decisions} rowKey={d => d.id} rowLabel={d => `#${d.sequence} ${pilotWord(t, 'decision_' + d.decision)}`}
        selection="none" exportName="pilot-decisions" emptyText={<span data-state="empty">{t.noDecisions}</span>}/>
      {data.canDecide ? <GoNoGoForm key={r.hash + data.sequence} t={t} data={data} disabled={disabled} run={run}/> : <p data-state="not-appointed">{t.notAppointed}</p>}
    </section>
  </>
}

function SupportItem({ t, item, latest, canRecord, disabled, run }: { t: PilotCopy; item: typeof supportItems[number]; latest: PilotGateView['support'][number]['latest']
  canRecord: boolean; disabled: boolean; run: (c: Command) => Promise<void> }) {
  return <li data-support={item} data-support-state={latest?.state ?? 'UNMARKED'}>
    <SystemValue value={item}/> · {latest ? <><Badge tone={latest.state === 'READY' ? 'info' : 'danger'}>{pilotWord(t, 'support_' + latest.state)}</Badge>{latest.evidenceReference && <> · <SystemValue value={latest.evidenceReference}/></>}</>
      : <Badge tone="warning">{t.unmarked}</Badge>}
    {canRecord && <SupportForm t={t} item={item} latest={latest} disabled={disabled} run={run}/>}
  </li>
}

// DESIGN-07: the support mark on the shared form layout. The state is chosen by a person (no default); READY needs an evidence reference.
function SupportForm({ t, item, latest, disabled, run }: { t: PilotCopy; item: typeof supportItems[number]; latest: PilotGateView['support'][number]['latest']; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [state, setState] = useState(''), [evidence, setEvidence] = useState(''), [note, setNote] = useState(''), id = 'pg-support-' + item
  const form = useDecisionForm({ state, evidence, note }, [!state && openField(id + '-state', t.state),
    state === 'READY' && !evidence.trim() && openField(id + '-evidence', t.evidenceReference),
    note.trim().length < 3 && openField(id + '-note', t.note, note.trim() ? 3 : 'required')])
  return <DecisionForm label={t.markSupport + ' ' + item} form={form} onSubmit={() => { if (!disabled) void run(pilotGateApi.support(item, state, evidence.trim() || null, note.trim(), latest?.sequence ?? 0)) }}
    submit={<Button type="submit" disabled={disabled}>{t.markSupport}</Button>}>
    <EnterpriseField size="short" required label={t.state} htmlFor={id + '-state'}><select {...form.input(id + '-state')} value={state} onChange={e => setState(e.target.value)}><option value="">—</option>{supportStates.map(s => <option key={s} value={s}>{pilotWord(t, 'support_' + s)}</option>)}</select>{form.error(id + '-state')}</EnterpriseField>
    <EnterpriseField required={state === 'READY'} label={t.evidenceReference} htmlFor={id + '-evidence'}><input {...form.input(id + '-evidence')} maxLength={200} value={evidence} onChange={e => setEvidence(e.target.value)}/>{form.error(id + '-evidence')}</EnterpriseField>
    <EnterpriseField required label={t.note} htmlFor={id + '-note'}><input {...form.input(id + '-note')} minLength={3} maxLength={500} value={note} onChange={e => setNote(e.target.value)}/>{form.error(id + '-note')}</EnterpriseField>
  </DecisionForm>
}

const decisionCodes = ['NO_GO', 'CONDITIONAL_GO', 'GO'] as const
// DESIGN-07: the go/no-go decision on the shared form layout. No decision is preselected; GO stays closed unless the review allows it.
function GoNoGoForm({ t, data, disabled, run }: { t: PilotCopy; data: PilotGateView; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [decision, setDecision] = useState<PilotDecisionCode | ''>(''), [rationale, setRationale] = useState(''), [conditions, setConditions] = useState('')
  const [authority, setAuthority] = useState(data.authorities.length === 1 ? data.authorities[0].id : '')
  const list = conditions.split('\n').map(x => x.trim()).filter(Boolean)
  const first = decisionCodes.find(d => data.allowedDecisions.includes(d)) ?? 'NO_GO'
  const form = useDecisionForm({ decision, rationale, conditions, authority }, [!decision && openField('pilot-decision-' + first, t.decide),
    !authority && openField('pilot-authority', t.authority),
    rationale.trim().length < 10 && openField('pilot-rationale', t.rationale, rationale.trim() ? 10 : 'required'),
    decision === 'CONDITIONAL_GO' && list.length === 0 && openField('pilot-conditions', t.conditions),
    decision !== 'CONDITIONAL_GO' && list.length > 0 && openField('pilot-conditions', t.conditions, 'invalid')])
  return <DecisionForm label={t.decide} title={t.decide} form={form} onSubmit={() => { if (!disabled && decision) void run(pilotGateApi.decide(data, decision, rationale.trim(), list, authority)) }}
    submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}>
    <fieldset className="form-choices"><legend>{t.decide}<RequiredMark/></legend>
      {decisionCodes.map(d => <label key={d}><input type="radio" id={'pilot-decision-' + d} name="pilot-decision" value={d} checked={decision === d}
        aria-invalid={d === first && !!form.of('pilot-decision-' + first) || undefined} disabled={!data.allowedDecisions.includes(d)} onChange={() => setDecision(d)}/>{pilotWord(t, 'decision_' + d)}</label>)}
      {form.error('pilot-decision-' + first)}
    </fieldset>
    {!data.allowedDecisions.includes('GO') && <p>{t.goBlocked}</p>}
    <EnterpriseField required label={t.authority} htmlFor="pilot-authority"><select {...form.input('pilot-authority')} value={authority} onChange={e => setAuthority(e.target.value)}><option value="">—</option>
      {data.authorities.map(a => <option key={a.id} value={a.id}>{t.productOwner}</option>)}</select>{form.error('pilot-authority')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.rationale} htmlFor="pilot-rationale"><textarea {...form.input('pilot-rationale')} minLength={10} maxLength={2000} value={rationale} onChange={e => setRationale(e.target.value)}/>{form.error('pilot-rationale')}</EnterpriseField>
    {/* A condition typed before the decision changed stays visible, so that it can be removed (it is never sent with another decision). */}
    {(decision === 'CONDITIONAL_GO' || conditions !== '') && <EnterpriseField size="full" required={decision === 'CONDITIONAL_GO'} label={t.conditions} htmlFor="pilot-conditions">
      <textarea {...form.input('pilot-conditions')} value={conditions} onChange={e => setConditions(e.target.value)}/>{form.error('pilot-conditions')}</EnterpriseField>}
  </DecisionForm>
}
