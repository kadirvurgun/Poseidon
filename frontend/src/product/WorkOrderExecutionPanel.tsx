import { localizedCopy } from '../i18n/messages'
import { type Locale as AppLocale } from '../i18n'
import { useCallback, useEffect, useId, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { RecordFormActions, RecordFormSection, fixFieldsText, patternText, useFormAttempt } from '../components/patterns'
import { EnterpriseActions } from './EnterprisePatterns'
import { FormField, useChangedSave, useSavedSteps } from './FormField'
import { ApiError, session, type Session } from './api'
import { isGuid } from './identifiers'
import { CertificateDocumentPicker } from './CertificateDocumentPicker'
import { criticalSpareApi } from './critical-spares-api'
import { emptyEvidence, evidenceKinds, freezeEvidence, freezeTransition, lexicalNumber, positiveQuantity, returnReasons, validEvidence, workOrderExecutionApi,
  type Evidence, type EvidenceKind, type Execution, type ExecutionAction, type ExecutionCommand, type ExecutionView, type ReturnReason, type TransitionInput } from './work-order-execution-api'
import { detailsCopy, roleNames } from './technical-details'
import { copyOf, word } from './technical-screens-view'
import { riskCopy } from './RiskWorkspaceParts'
import { WorkOrderCompletionRequests, WorkOrderOfflinePanel } from './WorkOrderOfflinePanel'
import { SystemValue } from '../components/CodeLabel'
import { businessProblemMessage, fieldCodeMessage, isVersionConflict } from './request-problem'
import { presentationText } from '../i18n/presentation'

// DEV-054 / T-S8-003 work-order-detail execution and evidence. The server decides every gate (state,
// required evidence, verifier/closer != executor, Human-only, version and evidence-hash fences).
// No state renders as a green "done": CLOSED is a recorded human closure, not return to service.
export const executionCopy = localizedCopy('WorkOrderExecution_tsx_copy')
export type ExecutionCopy = (typeof executionCopy)['en']
type SpareChoice = { id: string; revision: number; label: string }
const identity = (user?: Session | null) => user?.authenticated && isGuid(user.tenantId) && isGuid(user.actorId) ? user.tenantId + '/' + user.actorId : null
const tone = (state: string) => state === 'EVIDENCE_SUBMITTED' || state === 'VERIFIED' || state === 'CLOSED' ? 'info' : state === 'RELEASED' ? 'neutral' : 'warning'

function useOnline() {
  const [online, setOnline] = useState(() => navigator.onLine)
  useEffect(() => {
    const on = () => setOnline(true), off = () => setOnline(false)
    window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) }
  }, [])
  return online
}

/** What the evidence still needs before it can be saved, with the field that answers it. `prefix` keeps the two editors of one page apart. */
export function evidenceProblems(value: Evidence, t: ExecutionCopy, prefix: string) {
  const empty = fieldCodeMessage('required'), wrong = fieldCodeMessage('invalid')
  const found = [...value.readings.flatMap((r, i) => [...!r.code.trim() || value.readings.findIndex(x => x.code === r.code) !== i ? [{ fieldId: `${prefix}-code-${i}`, label: `${t.readingCode} ${i + 1}`, message: r.code.trim() ? wrong : empty }] : [],
      ...lexicalNumber(r.value) ? [] : [{ fieldId: `${prefix}-value-${i}`, label: `${t.readingValue} ${i + 1}`, message: r.value ? wrong : empty }]]),
    ...value.spares.flatMap((s, i) => [...positiveQuantity(s.quantity) ? [] : [{ fieldId: `${prefix}-quantity-${i}`, label: `${t.spareQuantity} ${i + 1}`, message: s.quantity ? wrong : empty }],
      ...s.spareId === null && s.description === null ? [{ fieldId: `${prefix}-description-${i}`, label: `${t.spareDescription} ${i + 1}`, message: empty }] : []])]
  return found.length || validEvidence(value) ? found : [{ fieldId: `${prefix}-work`, label: t.evidenceHeading, message: t.evidenceInvalid }]
}
export function EvidenceEditor({ value, prefix, errorOf, onChange, disabled, vessel, owner, spares, language, t }: { prefix: string; errorOf: (id: string) => string | null; value: Evidence; onChange: (value: Evidence) => void; disabled: boolean; vessel: string
  owner: string; spares: SpareChoice[] | null; language: AppLocale; t: ExecutionCopy }) {
  const [picking, setPicking] = useState<'PHOTO' | 'DOCUMENT' | null>(null)
  const set = (patch: Partial<Evidence>) => onChange({ ...value, ...patch })
  const remove = (name: string, run: () => void) => <div className="form-row__tail"><Button type="button" variant="outline" size="sm" aria-label={`${t.remove}: ${name}`} onClick={run}>{t.remove}</Button></div>
  return <fieldset className="work-order-evidence form-sections" disabled={disabled}>
    <legend className="sr-only">{t.evidenceHeading}</legend>
    <RecordFormSection columns="rows" title={t.readings} description={t.readingHint}>
    {value.readings.map((r, i) => <div key={i} className="form-row"><div className="form-grid">
      <FormField id={`${prefix}-code-${i}`} error={errorOf(`${prefix}-code-${i}`)} label={t.readingCode}>{c => <input {...c} value={r.code} maxLength={64} onChange={e => set({ readings: value.readings.map((x, j) => j === i ? { ...x, code: e.target.value } : x) })}/>}</FormField>
      <FormField id={`${prefix}-value-${i}`} error={errorOf(`${prefix}-value-${i}`)} size="short" label={t.readingValue}>{c => <input {...c} value={r.value} maxLength={48} inputMode="decimal" onChange={e => set({ readings: value.readings.map((x, j) => j === i ? { ...x, value: e.target.value } : x) })}/>}</FormField>
      <FormField size="short" label={t.readingUnit}>{c => <input {...c} value={r.unit ?? ''} maxLength={32} onChange={e => set({ readings: value.readings.map((x, j) => j === i ? { ...x, unit: e.target.value || null } : x) })}/>}</FormField>
      {remove(r.code || `${t.readings} ${i + 1}`, () => set({ readings: value.readings.filter((_, j) => j !== i) }))}
    </div></div>)}
    <Button type="button" variant="outline" size="sm" disabled={value.readings.length >= 50} onClick={() => set({ readings: [...value.readings, { code: '', value: '', unit: null, takenAt: null, note: null }] })}>{t.addReading}</Button>
    </RecordFormSection>
    <RecordFormSection columns="rows" title={t.spares}>
    {value.spares.map((s, i) => <div key={i} className="form-row"><div className="form-grid">
      <FormField label={t.spareItem}>{c => <select {...c} value={s.spareId ?? ''} onChange={e => { const choice = spares?.find(x => x.id === e.target.value)
        set({ spares: value.spares.map((x, j) => j === i ? { ...x, spareId: choice?.id ?? null, spareRevision: choice?.revision ?? null } : x) }) }}>
        <option value="">{t.spareUncatalogued}</option>
        {s.spareId && !spares?.some(x => x.id === s.spareId) && <option value={s.spareId}>{s.spareId.slice(0, 8)} r{s.spareRevision}</option>}
        {(spares ?? []).map(x => <option key={x.id} value={x.id}>{x.label}</option>)}
      </select>}</FormField>
      <FormField id={`${prefix}-quantity-${i}`} error={errorOf(`${prefix}-quantity-${i}`)} size="short" label={t.spareQuantity}>{c => <input {...c} value={s.quantity} inputMode="decimal" maxLength={30} onChange={e => set({ spares: value.spares.map((x, j) => j === i ? { ...x, quantity: e.target.value } : x) })}/>}</FormField>
      <FormField id={`${prefix}-description-${i}`} error={errorOf(`${prefix}-description-${i}`)} label={t.spareDescription}>{c => <input {...c} value={s.description ?? ''} maxLength={200} onChange={e => set({ spares: value.spares.map((x, j) => j === i ? { ...x, description: e.target.value || null } : x) })}/>}</FormField>
      {remove(`${t.spares} ${i + 1}`, () => set({ spares: value.spares.filter((_, j) => j !== i) }))}
    </div></div>)}
    <Button type="button" variant="outline" size="sm" disabled={value.spares.length >= 50} onClick={() => set({ spares: [...value.spares, { spareId: null, spareRevision: null, quantity: '1', description: null }] })}>{t.addSpare}</Button>
    {spares === null && <p className="work-order-hint">{t.sparesCatalogUnavailable}</p>}
    </RecordFormSection>
    <RecordFormSection columns="rows" title={t.files} description={t.filesHint}>
    {value.files.length ? <ul>{value.files.map(f => <li key={f.file.id}><Badge tone="neutral">{f.kind === 'PHOTO' ? t.photo : t.document}</Badge> <code>{f.file.id.slice(0, 8)} r{f.file.revision}</code>{' '}
      <Button type="button" variant="outline" size="sm" aria-label={`${t.remove}: ${f.file.id.slice(0, 8)}`} onClick={() => set({ files: value.files.filter(x => x.file.id !== f.file.id) })}>{t.remove}</Button></li>)}</ul> : <p>{t.noFiles}</p>}
    <EnterpriseActions align="start" aria-label={t.files}>
      <Button type="button" variant="outline" size="sm" disabled={value.files.length >= 20} onClick={() => setPicking(picking === 'PHOTO' ? null : 'PHOTO')}>{t.addPhoto}</Button>
      <Button type="button" variant="outline" size="sm" disabled={value.files.length >= 20} onClick={() => setPicking(picking === 'DOCUMENT' ? null : 'DOCUMENT')}>{t.addDocument}</Button>
    </EnterpriseActions>
    {picking && <CertificateDocumentPicker vessel={vessel} owner={owner} value={null} language={language} disabled={disabled}
      onChange={pin => { if (pin && !value.files.some(f => f.file.id === pin.id)) set({ files: [...value.files, { kind: picking, file: pin, caption: null }] }); setPicking(null) }}/>}
    </RecordFormSection>
    <RecordFormSection columns title={t.workDone}>
    <FormField id={`${prefix}-work`} error={errorOf(`${prefix}-work`)} size="full" label={t.workDone}>{c => <textarea {...c} rows={3} maxLength={4000} value={value.workDone ?? ''} onChange={e => set({ workDone: e.target.value || null })}/>}</FormField>
    <FormField size="full" label={t.findings}>{c => <textarea {...c} rows={3} maxLength={4000} value={value.findings ?? ''} onChange={e => set({ findings: e.target.value || null })}/>}</FormField>
    </RecordFormSection>
  </fieldset>
}

export function WorkOrderExecutionPanel({ vessel, workOrder, language, unsaved = false }: { vessel: string; workOrder: string; language: AppLocale; /** The work order form above holds unsaved edits: every step waits for its save. */ unsaved?: boolean }) {
  const t = executionCopy[language], heading = useId(), online = useOnline()
  const [view, setView] = useState<ExecutionView | null>(null), [loadError, setLoadError] = useState<number | null>(null), [reload, setReload] = useState(0)
  const [owner, setOwner] = useState<string | null>(null), [spares, setSpares] = useState<SpareChoice[] | null>(null)
  const [evidence, setEvidence] = useState<Evidence>(emptyEvidence()), [required, setRequired] = useState<EvidenceKind[]>([]), [configured, setConfigured] = useState(false)
  const [reason, setReason] = useState<ReturnReason | ''>(''), [pending, setPending] = useState<ExecutionCommand | null>(null), [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiError | null>(null), [receipt, setReceipt] = useState<Execution | null>(null)
  const mounted = useRef(false), writer = useRef<AbortController | null>(null)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; writer.current?.abort() } }, [])
  useEffect(() => {
    if (!online) return
    const c = new AbortController()
    Promise.all([workOrderExecutionApi.view(vessel, workOrder, c.signal), session(c.signal)]).then(([value, user]) => {
      if (!mounted.current) return
      setView(value); setOwner(identity(user)); setLoadError(null)
      setEvidence(value.current ? structuredClone(value.current.evidence) : emptyEvidence())
      setRequired(value.current?.requiredEvidence ?? []); setConfigured(!!value.current?.requiredEvidence)
    }).catch(error => { if (mounted.current) setLoadError(error instanceof ApiError ? error.status : 0) })
    criticalSpareApi.list(vessel, 0, c.signal).then(page => { if (mounted.current) setSpares(page.items.map(s => ({ id: s.id, revision: s.revision, label: `${s.definition.partNumber} · ${s.definition.name} (${s.definition.unit})` }))) })
      .catch(() => { if (mounted.current) setSpares(null) })
    return () => c.abort()
  }, [vessel, workOrder, reload, online])

  const d = detailsCopy[language], x = copyOf(language), current = view?.current ?? null, caps = view?.capabilities
  const dirty = !!current && JSON.stringify(evidence) !== JSON.stringify(current.evidence)
  const check = useFormAttempt(evidenceProblems(evidence, t, 'work-order')), change = useChangedSave(dirty || !!pending), evidenceOpen = dirty && !pending, saved = useSavedSteps(evidenceOpen || unsaved && !pending, evidenceOpen ? t.saveBeforeSubmit : undefined)
  // UAT4 item 1: only a version conflict locks the panel behind "reload"; a business 409 reads its own sentence.
  const conflict = failure?.status === 409 && isVersionConflict(409, failure.code) && !pending
  const business = failure?.status === 409 && !conflict && !pending
  const may = online && !!owner && !busy && !conflict
  const run = useCallback(async (make: () => ExecutionCommand) => {
    if (!owner || busy || !online) return
    const c = new AbortController(); writer.current = c; const timer = setTimeout(() => c.abort(), 20000)
    setBusy(true); setFailure(null); let attempt = pending, sent = false
    try {
      attempt ??= make()
      const fresh = await session(c.signal)
      if (identity(fresh) !== owner) throw new ApiError(403, 'identity_changed')
      setPending(attempt); sent = true
      const saved = await workOrderExecutionApi.send(attempt, fresh.csrfToken, c.signal)
      if (!mounted.current) return
      setPending(null); setReceipt(saved); setReload(n => n + 1)
    } catch (error) {
      if (!mounted.current) return
      const problem = error instanceof ApiError ? error : new ApiError(0)
      setFailure(problem)
      // A definite 4xx releases the attempt; network/5xx keep the exact key and body for a same-key retry.
      if (!sent || problem.status > 0 && problem.status < 500) setPending(null)
    } finally { clearTimeout(timer); writer.current = null; if (mounted.current) setBusy(false) }
  }, [owner, busy, online, pending])
  const pendingAction = pending?.kind === 'transition' ? (JSON.parse(pending.body) as { action: ExecutionAction }).action : null
  const transition = (input: TransitionInput) => view && void run(() => freezeTransition(vessel, view, input))

  if (!online && !view) return <section className="work-order-execution" aria-labelledby={heading}><h2 id={heading}>{t.title}</h2><p role="status">{t.offlineNoData}</p>
    <WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state={null} language={language} t={t}/></section>
  if (loadError !== null) return <section className="work-order-execution" aria-labelledby={heading}><h2 id={heading}>{t.title}</h2>
    {[401, 403].includes(loadError) ? <p role="status" data-state="forbidden">{t.forbidden}</p> : <p role="alert">{loadError === 404 ? t.notFound : t.loadError}</p>}
    <Button variant="outline" disabled={!online} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></section>
  if (!view || !caps) return <section className="work-order-execution" aria-labelledby={heading}><h2 id={heading}>{t.title}</h2><p role="status" aria-live="polite">{t.loading}</p></section>
  const stale = !!current && !current.currentRevision
  const toggle = (kind: EvidenceKind) => setRequired(list => list.includes(kind) ? list.filter(k => k !== kind) : evidenceKinds.filter(k => k === kind || list.includes(k)))
  const requirementPicker = <div className="form-sheet"><fieldset className="work-order-required form-choices" disabled={!may}>
    <legend>{t.requiredHeading}</legend>
    <label><input type="radio" checked={!configured} onChange={() => setConfigured(false)}/>{t.requiredUnconfigured}</label>
    <label><input type="radio" checked={configured} onChange={() => setConfigured(true)}/>{t.requiredDeclare}</label>
    {configured && evidenceKinds.map(kind => <label key={kind}><input type="checkbox" checked={required.includes(kind)} onChange={() => toggle(kind)}/>{t[`kind${kind}`]}</label>)}
  </fieldset><p className="work-order-hint">{t.requiredHint}</p></div>
  const act = (action: ExecutionAction, label: string, extra?: Partial<TransitionInput>, disabled = false) =>
    <Button type="button" variant={action === 'RETURN' ? 'outline' : 'default'} {...saved.step(!may || stale || (pending ? pendingAction !== action : disabled))} onClick={() => { if (!saved.held) transition({ action, ...extra }) }}>
      {pendingAction === action ? t.retrySame : label}</Button>

  return <section className="work-order-execution" aria-labelledby={heading} aria-busy={busy}>
    <h2 id={heading}>{t.title}</h2>
    <p className="work-order-hint">{t.qualification}</p>
    {!online && <p role="status">{t.offlineReadOnly}</p>}
    {stale && <p role="alert">{t.stale}</p>}
    {failure && <p role="alert" data-code={failure.code}>{business ? businessProblemMessage(failure.code, language) : failure.status === 409 ? t.conflict : [401, 403].includes(failure.status) ? t.denied : failure.status === 422 ? t.gateRejected : failure.status >= 500 || failure.status === 0 ? t.uncertain : t.invalid}
      {failure.code && !business ? <> <SystemValue value={failure.code}/></> : null}</p>}
    {receipt && !failure && <p role="status">{t.recorded} r{receipt.revision}</p>}
    {!(current?.state === 'IN_PROGRESS' && caps.canExecute) && saved.note}
    <dl className="work-order-summary-grid" aria-label={d.context}>
      <div><dt>{d.executedBy}</dt><dd>{view.context.executedBy.map(r => roleNames(r, language)).join(' · ') || x.t.notSet}</dd></div>
      <div><dt>{x.s.f_VERIFIER}</dt><dd>{view.context.verifiedBy ? roleNames(view.context.verifiedBy, language) : x.t.notSet}</dd></div>
      <div><dt>{d.permit}</dt><dd data-state="UNKNOWN">{d.permitUnknown}</dd></div>
      <div><dt>{d.risks}</dt><dd>{view.context.riskState === 'ACCESS_REQUIRED' ? x.t.sst_ACCESS_REQUIRED : !view.context.risks.length ? d.noRisk : view.context.risks.map(r => <a key={r.id} href={`/app/risk-assessment/${vessel}?id=${r.id}`}>{r.assessmentNo} · {word(riskCopy[language], 'st_', r.state)} </a>)}</dd></div>
    </dl>
    {!current ? <>
      <p role="status">{t.notReleased}</p>
      {caps.canRelease && view.preparedByCurrentActor ? <p role="note" data-state="separation">{presentationText('fourEyes.preparerCannotRelease', undefined, language)}</p>
        : caps.canRelease ? <>{requirementPicker}<EnterpriseActions align="start" aria-label={t.release}>{act('RELEASE', t.release, { requiredEvidence: configured ? required : null }, configured && required.length === 0)}</EnterpriseActions></>
        : <p>{t.releaseNotPermitted}</p>}
    </> : <>
      <dl className="work-order-summary-grid">
        <div><dt>{t.state}</dt><dd><Badge tone={tone(current.state)} data-state={current.state}>{t[`state${current.state}`]}</Badge></dd></div>
        <div><dt>{t.gate}</dt><dd><Badge tone={current.gate.state === 'MISSING' ? 'danger' : 'warning'} data-gate={current.gate.state}>{t[`gate${current.gate.state}`]}</Badge></dd></div>
        <div><dt>{t.required}</dt><dd>{current.requiredEvidence ? current.requiredEvidence.map(k => t[`kind${k}`]).join(', ') : t.requiredUnconfigured}</dd></div>
        {current.gate.missing.length > 0 && <div><dt>{t.missing}</dt><dd>{current.gate.missing.map(k => t[`kind${k}`]).join(', ')}</dd></div>}
        <div><dt>{t.revision}</dt><dd>r{current.revision} · {t.workOrderRevision} r{current.workOrderRevision}</dd></div>
        {current.returnReason && <div><dt>{t.returned}</dt><dd>{t[`reason${current.returnReason}`]}</dd></div>}
      </dl>
      {current.executedByCurrentActor && <p className="work-order-hint">{t.youExecuted}</p>}
      <details><summary>{t.blockers}</summary><ul>{current.blockers.map(code => <li key={code}><SystemValue value={code}/></li>)}</ul></details>
      {current.state === 'IN_PROGRESS' && caps.canExecute ? <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); if (current && change.pass() && check.pass() && validEvidence(evidence)) void run(() => freezeEvidence(vessel, current, evidence)) }}>
        <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/>
        <EvidenceEditor prefix="work-order" errorOf={check.of} value={evidence} onChange={setEvidence} disabled={!may || stale || pending?.kind === 'transition'} vessel={vessel} owner={owner ?? ''} spares={spares} language={language} t={t}/>
        <RecordFormActions label={t.saveEvidence} start={<>{change.note}{saved.note}{conflict && <Button type="button" variant="outline" onClick={() => { setFailure(null); setReload(n => n + 1) }}>{t.reload}</Button>}</>}
          draft={<Button type="submit" disabled={!may || stale || pending?.kind === 'transition'}>{pending?.kind === 'evidence' ? t.retrySame : t.saveEvidence}</Button>}
          submit={<>{act('SUBMIT', t.submit, undefined, current.gate.state === 'MISSING')}</>}/>
      </form> : <EvidenceSummary value={current.evidence} spares={spares} t={t}/>}
      <EnterpriseActions align="start" aria-label={t.actions}>
        {current.state === 'RELEASED' && caps.canExecute && act('START', t.start)}
        {current.state === 'EVIDENCE_SUBMITTED' && caps.canVerify && !current.executedByCurrentActor && <>
          {act('VERIFY', t.verify, undefined, current.gate.state !== 'PRESENT_PENDING_HUMAN_VERIFICATION')}
          <FormField label={t.returnReason}>{c => <select {...c} value={reason} disabled={!may} onChange={e => setReason(e.target.value as ReturnReason | '')}><option value="">—</option>
            {returnReasons.map(r => <option key={r} value={r}>{t[`reason${r}`]}</option>)}</select>}</FormField>
          {act('RETURN', t.returnWork, { reasonCode: reason || null }, !reason)}
        </>}
        {current.state === 'VERIFIED' && caps.canClose && !current.executedByCurrentActor && act('CLOSE', t.close)}
      </EnterpriseActions>
      {current.state === 'EVIDENCE_SUBMITTED' && current.gate.state === 'REVIEW_REQUIRED' && <p role="note">{t.verifyNeedsPolicy}</p>}
      {caps.canRelease && current.state !== 'VERIFIED' && current.state !== 'CLOSED' && !current.executedByCurrentActor && <details><summary>{t.changeRequired}</summary>{requirementPicker}
        <EnterpriseActions align="start" aria-label={t.changeRequired}>{act('REQUIREMENTS', t.saveRequired, { requiredEvidence: required }, !configured || required.length === 0)}</EnterpriseActions></details>}
      {caps.offline.supported && <WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state={current.state} revision={current.revision} language={language} t={t} onSynced={() => setReload(n => n + 1)}/>}
      {!caps.offline.supported && <p className="work-order-hint">{t.offlineUnavailable}</p>}
      {online && <WorkOrderCompletionRequests vessel={vessel} workOrder={workOrder} t={t} reload={reload}/>}
    </>}
  </section>
}

export function EvidenceSummary({ value, spares, t }: { value: Evidence; spares?: { id: string; label: string }[] | null; t: ExecutionCopy }) {
  return <section className="work-order-evidence-summary" aria-label={t.evidenceHeading}>
    <h3>{t.evidenceHeading}</h3>
    {value.readings.length > 0 && <ul>{value.readings.map(r => <li key={r.code}>{r.code}: {r.value}{r.unit ? ' ' + r.unit : ''}</li>)}</ul>}
    {value.spares.length > 0 && <ul>{value.spares.map((s, i) => <li key={i}>{s.spareId ? spares?.find(x => x.id === s.spareId)?.label ?? s.description ?? t.sparesCatalogUnavailable : s.description} × {s.quantity}</li>)}</ul>}
    {value.files.length > 0 && <ul>{value.files.map(f => <li key={f.file.id}>{f.kind === 'PHOTO' ? t.photo : t.document} <code>{f.file.id.slice(0, 8)} r{f.file.revision}</code></li>)}</ul>}
    {value.workDone && <p>{t.workDone}: {value.workDone}</p>}
    {value.findings && <p>{t.findings}: {value.findings}</p>}
    {!value.readings.length && !value.spares.length && !value.files.length && !value.workDone && !value.findings && <p>{t.noEvidence}</p>}
  </section>
}
