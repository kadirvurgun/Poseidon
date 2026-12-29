import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EntityGrid, type GridColumn, type GridCommand } from '../components/patterns/EntityGrid'
import { RecordFacts, RecordForm, RecordFormActions, usePatternText } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { EntityBackLink, EntityWorkspace, useCommandKey } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import {
  completionModule, decideOfflinePolicy, loadOfflinePolicySettings, proposalDiff, proposalDraft, proposalErrors, proposeOfflinePolicy,
  type OfflineModuleSetting, type OfflinePolicyDiffRow, type OfflinePolicyDecision, type OfflinePolicyModule, type OfflinePolicyModuleRow, type OfflinePolicyRevision, type OfflinePolicySettings,
} from './offline-policy-settings-api'

// OFF-09 (docs/analysis/rad-001-002-gap-20261213.md OFF-09, Altyapı): the offline modules as a customer setting. Grid first: one row per
// module with the operator upper bound, the approved customer setting and what is effective now (computed by the server). A change is
// a proposal with a reason; a DIFFERENT person approves or rejects it. A proposal enables nothing; the proposer can never approve it.
const copy = localizedCopy('OfflinePolicySettingsWorkspace_tsx_copy')
type Copy = typeof copy['tr']
export const offlinePolicySettingsPath = '/app/offline-policy-settings'
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)
const moduleLabel = (c: Copy, module: OfflinePolicyModule) => (c as Record<string, string>)[`module_${module.replace(/-/g, '_')}`]
const stateLabel = (c: Copy, state: OfflinePolicyRevision['state']) => (c as Record<string, string>)[`state_${state.toLowerCase()}`]
// QA fix: a lease that is not a whole number of minutes is shown in seconds (never rounded, never "1.5").
const duration = (c: Copy, seconds: number | null) => seconds === null ? '—' : seconds % 60 === 0 ? fill(c.minutes, { n: seconds / 60 }) : fill(c.seconds, { n: seconds })
const completionText = (c: Copy, r: OfflinePolicyModuleRow) => r.operatorAllowCompletionRequest === null ? '—'
  : !r.operatorAllowCompletionRequest ? c.completionOperatorOff : r.effectiveAllowCompletionRequest ? c.completionOn : c.completionRestricted
const errorText = (c: Copy, code: string | undefined) => code === 'offline_policy_setting_unreadable' ? c.unreadable : code === 'required' ? c.errRequired : code === 'out_of_range' ? c.errRange
  : code === 'not_allowed' ? c.errNotAllowed : code === 'invalid_reason' ? c.errReason : code ? c.errText : undefined

function useSettings() {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<{ attempt: number; data?: OfflinePolicySettings; error?: ApiError }>()
  useEffect(() => {
    const controller = new AbortController()
    loadOfflinePolicySettings(controller.signal).then(data => setState({ attempt, data }))
      .catch(error => { if (!controller.signal.aborted) setState({ attempt, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [attempt])
  const reload = useCallback(() => setAttempt(n => n + 1), [])
  return { loading: !state || state.attempt !== attempt, data: state?.attempt === attempt ? state.data : undefined, error: state?.attempt === attempt ? state.error : undefined, reload }
}

export function OfflinePolicySettingsWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={offlinePolicySettingsPath} title={c.title} testId="offline-policy-settings" className="offline-policy-settings" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
      {route.view === 'list' ? <PolicyList c={c} csrf={session?.csrfToken ?? null} go={go}/>
        : route.view === 'new' ? <ProposalForm c={c} csrf={session?.csrfToken ?? null} go={go} setDirty={setDirty}/>
        : <p role="alert">{c.notFound}</p>}
    </>}
  </EntityWorkspace>
}

function Failure({ c, error, retry }: { c: Copy; error: ApiError; retry: () => void }) {
  return error.status === 403 ? <StateMessage kind="denied" title={c.forbidden}/>
    : <StateMessage kind="error" title={c.loadError} actions={<Button variant="outline" onClick={retry}>{c.retry}</Button>}/>
}

function PolicyList({ c, csrf, go }: { c: Copy; csrf: string | null; go: (href: string) => void }) {
  const [language] = useAppLanguage()
  const settings = useSettings()
  const p = usePatternText(language)
  // UXF-09: View opens the read-only facts of one module beside the grid (the modules have no record address of their own).
  const [viewing, setViewing] = useState<OfflinePolicyModule | null>(null)
  const columns = useMemo<GridColumn<OfflinePolicyModuleRow>[]>(() => [
    { key: 'module', header: c.colModule, value: r => moduleLabel(c, r.module), sortable: true },
    { key: 'operator', header: c.colOperator, value: r => r.operatorAvailable ? duration(c, r.operatorLeaseSeconds) : c.operatorOff,
      cell: r => r.operatorAvailable ? <span>{duration(c, r.operatorLeaseSeconds)}{r.operatorQuota !== null && <> · {fill(c.quotaText, { n: r.operatorQuota })}</>}</span>
        : <Badge tone="neutral">{c.operatorOff}</Badge> },
    { key: 'tenant', header: c.colTenant, value: r => r.approved === null ? c.tenantNone : r.approved.enabled ? c.tenantOpen : c.tenantClosed,
      cell: r => r.approved === null ? <span>{c.tenantNone}</span> : r.approved.enabled
        ? <span>{c.tenantOpen}{r.approved.leaseSeconds !== null && <> · {duration(c, r.approved.leaseSeconds)}</>}{r.approved.quota !== null && <> · {fill(c.quotaText, { n: r.approved.quota })}</>}</span>
        : <Badge tone="neutral">{c.tenantClosed}</Badge> },
    // "Open" is a configured, unverified offline capability: info tone, never the success tone.
    { key: 'effective', header: c.colEffective, value: r => r.effectiveEnabled ? c.effectiveOpen : c.effectiveClosed, sortable: true,
      filter: { kind: 'select', options: [{ value: c.effectiveOpen, label: c.effectiveOpen }, { value: c.effectiveClosed, label: c.effectiveClosed }] },
      cell: r => <Badge tone={r.effectiveEnabled ? 'info' : 'neutral'} data-effective={r.effectiveEnabled ? 'open' : 'closed'}>{r.effectiveEnabled ? c.effectiveOpen : c.effectiveClosed}</Badge> },
    { key: 'lease', header: c.colLease, value: r => r.effectiveLeaseSeconds, cell: r => duration(c, r.effectiveLeaseSeconds), align: 'end', sortable: true },
    { key: 'quota', header: c.colQuota, value: r => r.effectiveQuota, cell: r => r.effectiveQuota === null ? '—' : String(r.effectiveQuota), align: 'end' },
    { key: 'completion', header: c.colCompletion, defaultHidden: false /* what may be completed offline stays in sight */, value: r => completionText(c, r) },
    { key: 'reference', header: c.colReference, value: r => r.approved?.classificationReference ?? '' },
    { key: 'source', header: c.colSource, value: r => r.source === 'TENANT_SETTING' ? c.sourceTenant : c.sourceOperator },
  ], [c])
  if (settings.loading) return <StateMessage kind="loading" title={c.loading}/>
  if (settings.error || !settings.data) return <Failure c={c} error={settings.error ?? new ApiError(0, 'network')} retry={settings.reload}/>
  const data = settings.data
  const commands: GridCommand<OfflinePolicyModuleRow>[] = [...data.canPropose ? [{ key: 'propose', kind: 'new' as const, label: c.propose,
    disabledReason: () => data.pending ? c.pendingExists : null, run: () => go(`${offlinePolicySettingsPath}/new`) }] : [],
    { key: 'view', kind: 'view', run: rows => { if (rows[0]) setViewing(rows[0].module) } }]
  const viewed = viewing ? data.modules.find(m => m.module === viewing) ?? null : null
  const historyColumns: GridColumn<OfflinePolicyRevision>[] = [
    { key: 'revision', header: c.historyTitle, value: r => r.revision, text: r => fill(c.revisionText, { revision: r.revision }), cell: r => fill(c.revisionText, { revision: r.revision }), sortable: true, keep: true },
    // An unreadable revision says so; it is never shown as a plain decided state.
    { key: 'state', header: p('status'), value: r => stateLabel(c, r.state) + (r.contentState === 'UNREADABLE' ? ' · ' + c.unreadableState : ''), sortable: true, keep: true,
      cell: r => <span data-state={r.state}>{stateLabel(c, r.state)}{r.contentState === 'UNREADABLE' && <> · <Badge tone="danger">{c.unreadableState}</Badge></>} · <DateTimeText value={r.decidedAt ?? r.proposedAt}/></span> },
  ]
  return <>
    <p className="technical-note" role="status" data-testid="offline-policy-approved">
      {data.approved ? <>{fill(c.approvedLine, { revision: data.approved.revision })} <DateTimeText value={data.approved.decidedAt}/></> : c.noApproved}
    </p>
    <p className="technical-note">{c.renewNote}</p>
    <p className="technical-note" data-testid="offline-policy-reference-help">{c.referenceHelp}</p>
    {data.pending && <PendingProposal c={c} revision={data.pending} approved={data.approved} catalog={data.modules} csrf={csrf} onDecided={settings.reload}/>}
    <EntityGrid id="offline-policy-modules" label={c.gridLabel} columns={columns} rows={data.modules} rowKey={r => r.module} rowLabel={r => moduleLabel(c, r.module)}
      commands={commands} selection="single" onOpen={r => setViewing(r.module)} activeKey={viewing} emptyText={c.empty} exportName="offline-policies" language={language}/>
    {viewed && <ModuleFacts c={c} row={viewed} close={p('panel.close')} onClose={() => setViewing(null)}/>}
    {data.history.length > 0 && <section aria-labelledby="offline-policy-history" className="technical-panel">
      <h2 id="offline-policy-history">{c.historyTitle}</h2>
      <div data-testid="offline-policy-history"><EntityGrid id="offline-policy-history-grid" label={c.historyTitle} columns={historyColumns} rows={data.history} rowKey={r => r.id}
        rowLabel={r => fill(c.revisionText, { revision: r.revision })} selection="none" exportName="offline-policy-history" language={language}/></div>
    </section>}
  </>
}

function ModuleFacts({ c, row, close, onClose }: { c: Copy; row: OfflinePolicyModuleRow; close: string; onClose: () => void }) {
  return <section className="technical-panel" aria-labelledby="offline-policy-module-view" data-testid="offline-policy-module-view">
    <h2 id="offline-policy-module-view">{moduleLabel(c, row.module)}</h2>
    <RecordFacts groups={[{ items: [
      { key: 'operator', label: c.colOperator, value: row.operatorAvailable ? <>{duration(c, row.operatorLeaseSeconds)}{row.operatorQuota !== null && <> · {fill(c.quotaText, { n: row.operatorQuota })}</>}</> : c.operatorOff },
      { key: 'tenant', label: c.colTenant, value: row.approved === null ? c.tenantNone : row.approved.enabled ? c.tenantOpen : c.tenantClosed },
      { key: 'effective', label: c.colEffective, value: <Badge tone={row.effectiveEnabled ? 'info' : 'neutral'}>{row.effectiveEnabled ? c.effectiveOpen : c.effectiveClosed}</Badge> },
      { key: 'lease', label: c.colLease, value: duration(c, row.effectiveLeaseSeconds), size: 'short' },
      { key: 'quota', label: c.colQuota, value: row.effectiveQuota === null ? '—' : String(row.effectiveQuota), size: 'short' },
      { key: 'completion', label: c.colCompletion, value: completionText(c, row) },
      { key: 'reference', label: c.colReference, value: row.approved?.classificationReference ?? '—' },
      { key: 'source', label: c.colSource, value: row.source === 'TENANT_SETTING' ? c.sourceTenant : c.sourceOperator },
    ] }]}/>
    <RecordFormActions label={close} start={<Button type="button" variant="outline" onClick={onClose}>{close}</Button>}/>
  </section>
}

const completionValue = (c: Copy, r: Pick<OfflineModuleSetting, 'module' | 'allowCompletionRequest'>) =>
  r.module !== completionModule ? '—' : r.allowCompletionRequest === false ? c.completionRestricted : c.operatorValue

function ModuleTable({ c, rows }: { c: Copy; rows: readonly OfflineModuleSetting[] }) {
  return <table className="data-table" data-testid="offline-policy-proposal-rows">
    <thead><tr><th scope="col">{c.colModule}</th><th scope="col">{c.enabled}</th><th scope="col">{c.colLease}</th><th scope="col">{c.colQuota}</th><th scope="col">{c.colReference}</th>
      <th scope="col">{c.colCompletion}</th></tr></thead>
    <tbody>{rows.map(r => <tr key={r.module}><th scope="row">{moduleLabel(c, r.module)}</th><td>{r.enabled ? c.tenantOpen : c.tenantClosed}</td>
      <td>{r.leaseSeconds === null ? c.operatorValue : duration(c, r.leaseSeconds)}</td><td>{r.quota === null ? c.operatorValue : r.quota}</td><td>{r.classificationReference ?? '—'}</td>
      <td>{completionValue(c, r)}</td></tr>)}</tbody>
  </table>
}

// QA fix: the approver sees exactly what changes against the approved revision (module, field, approved value, proposed value).
function diffValue(c: Copy, row: OfflinePolicyDiffRow, value: OfflinePolicyDiffRow['approved']) {
  if (row.field === 'enabled') return value ? c.tenantOpen : c.tenantClosed
  if (row.field === 'allowCompletionRequest') return completionValue(c, { module: row.module, allowCompletionRequest: value as boolean | null })
  if (value === null) return row.field === 'classificationReference' ? '—' : c.operatorValue
  return row.field === 'leaseSeconds' ? duration(c, value as number) : String(value)
}
function ProposalDiff({ c, revision, approved }: { c: Copy; revision: readonly OfflineModuleSetting[]; approved: OfflinePolicyRevision | null }) {
  if (!approved?.modules) return <p className="technical-note" data-testid="offline-policy-diff-none">{c.diffNoApproved}</p>
  const rows = proposalDiff(revision, approved.modules)
  const field = (f: OfflinePolicyDiffRow['field']) => f === 'enabled' ? c.enabled : f === 'leaseSeconds' ? c.colLease : f === 'quota' ? c.colQuota
    : f === 'classificationReference' ? c.colReference : c.colCompletion
  return <section aria-label={c.diffTitle}>
    <h3>{c.diffTitle}</h3>
    {rows.length === 0 ? <p data-testid="offline-policy-diff-empty">{c.diffNone}</p> : <table className="data-table" data-testid="offline-policy-diff">
      <thead><tr><th scope="col">{c.colModule}</th><th scope="col">{c.diffField}</th><th scope="col">{c.diffApproved}</th><th scope="col">{c.diffProposed}</th></tr></thead>
      <tbody>{rows.map(r => <tr key={`${r.module}:${r.field}`} data-module={r.module} data-field={r.field}><th scope="row">{moduleLabel(c, r.module)}</th><td>{field(r.field)}</td>
        <td>{diffValue(c, r, r.approved)}</td><td><strong>{diffValue(c, r, r.proposed)}</strong></td></tr>)}</tbody>
    </table>}
  </section>
}

function PendingProposal({ c, revision, approved, catalog, csrf, onDecided }: {
  c: Copy; revision: OfflinePolicyRevision; approved: OfflinePolicyRevision | null; catalog: readonly OfflinePolicyModuleRow[]; csrf: string | null; onDecided: () => void
}) {
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const decide = async (decision: OfflinePolicyDecision) => {
    if (!csrf) return
    if (reason.trim().length < 10) { setFailure(c.errReason); return }
    const body = { expectedVersion: revision.version, contentHash: revision.hash, decision, reason }
    setBusy(true); setFailure(null)
    try { await decideOfflinePolicy(revision.id, body, csrf, command.keyFor(JSON.stringify([revision.id, body]))); command.done(); onDecided() }
    catch (error) {
      const e = error instanceof ApiError ? error : null
      setFailure(e?.code === 'separation_of_duties' ? c.selfApprovalBlocked : e?.code === 'offline_policy_setting_unreadable' ? c.unreadable : e?.status === 409 ? c.conflict : e?.status === 403 ? c.forbiddenDecision : c.saveFailed)
    } finally { setBusy(false) }
  }
  const any = revision.canApprove || revision.canReject || revision.canWithdraw
  const p = usePatternText()
  return <section className="technical-panel" aria-labelledby="offline-policy-pending" data-testid="offline-policy-pending">
    <h2 id="offline-policy-pending">{fill(c.pendingTitle, { revision: revision.revision })} <Badge tone="warning">{c.state_proposed}</Badge></h2>
    <p>{revision.proposedByMe ? c.pendingMine : c.pendingOther} · <DateTimeText value={revision.proposedAt}/></p>
    <p><strong>{c.proposalReason}:</strong> {revision.proposalReason}</p>
    {revision.modules === null ? <StateMessage kind="error" title={c.unreadable}/> : <>
      <ProposalDiff c={c} revision={revision.modules} approved={approved}/>
      <ModuleTable c={c} rows={catalog.map(m => revision.modules!.find(r => r.module === m.module)!).filter(Boolean)}/>
    </>}
    {revision.proposedByMe && revision.approveBlockedReason === 'separation_of_duties' && <p role="note" data-testid="offline-policy-self-approval">{c.selfApprovalBlocked}</p>}
    {any && csrf ? <div className="form-sheet">
      <div className="form-grid"><div className="form-field classification-form__field">
        <label htmlFor="offline-policy-decision-reason">{c.decisionReason}</label>
        <textarea id="offline-policy-decision-reason" value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/>
      </div></div>
      {failure && <p role="alert">{failure}</p>}
      {/* UXF-09: the shared action bar. Withdraw at the start, Reject and Approve at the end; each stays only where the server allows it. */}
      <RecordFormActions label={p('panel.actions')}
        start={revision.canWithdraw ? <Button variant="outline" disabled={busy} onClick={() => void decide('WITHDRAW')}>{c.withdraw}</Button> : undefined}
        draft={revision.canReject ? <Button variant="outline" disabled={busy} onClick={() => void decide('REJECT')}>{c.reject}</Button> : undefined}
        submit={revision.canApprove ? <Button disabled={busy} onClick={() => void decide('APPROVE')}>{c.approve}</Button> : undefined}/>
    </div> : !revision.proposedByMe && <p className="technical-note">{c.noDecisionRight}</p>}
  </section>
}

// QA fix: the lease is edited in seconds, so every approved value (e.g. 90 s) round-trips exactly.
type DraftRow = { module: OfflinePolicyModule; enabled: boolean; leaseSeconds: string; quota: string; reference: string; completion: boolean | null }
const toDraft = (r: OfflineModuleSetting): DraftRow => ({ module: r.module, enabled: r.enabled, leaseSeconds: r.leaseSeconds === null ? '' : String(r.leaseSeconds),
  quota: r.quota === null ? '' : String(r.quota), reference: r.classificationReference ?? '', completion: r.allowCompletionRequest })
const number = (value: string) => value.trim() === '' ? null : /^\d{1,7}$/.test(value.trim()) ? Number(value.trim()) : Number.NaN
const fromDraft = (r: DraftRow): OfflineModuleSetting => {
  return { module: r.module, enabled: r.enabled, leaseSeconds: number(r.leaseSeconds), quota: number(r.quota),
    classificationReference: r.reference.trim() === '' ? null : r.reference, allowCompletionRequest: r.module === completionModule ? r.completion : null }
}

function ProposalForm({ c, csrf, go, setDirty }: { c: Copy; csrf: string | null; go: (href: string) => void; setDirty: (dirty: boolean) => void }) {
  const settings = useSettings()
  if (settings.loading) return <StateMessage kind="loading" title={c.loading}/>
  if (settings.error || !settings.data) return <Failure c={c} error={settings.error ?? new ApiError(0, 'network')} retry={settings.reload}/>
  const back = <EntityBackLink href={offlinePolicySettingsPath} label={c.backToList} go={go}/>
  if (!settings.data.canPropose) return <>{back}<StateMessage kind="denied" title={c.forbiddenPropose}/></>
  if (settings.data.pending) return <>{back}<StateMessage kind="info" title={c.pendingExists}/></>
  return <>{back}<ProposalEditor c={c} csrf={csrf} settings={settings.data} go={go} setDirty={setDirty}/></>
}

function ProposalEditor({ c, csrf, settings, go, setDirty }: {
  c: Copy; csrf: string | null; settings: OfflinePolicySettings; go: (href: string) => void; setDirty: (dirty: boolean) => void
}) {
  const [rows, setRows] = useState<DraftRow[]>(() => proposalDraft(settings).map(toDraft))
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const update = (index: number, patch: Partial<DraftRow>) => { setRows(all => all.map((r, i) => i === index ? { ...r, ...patch } : r)); setDirty(true) }
  const submit = async () => {
    if (!csrf) return
    const modules = rows.map(fromDraft)
    const local = proposalErrors(modules.map(m => ({ ...m, leaseSeconds: Number.isNaN(m.leaseSeconds) ? -1 : m.leaseSeconds, quota: Number.isNaN(m.quota) ? -1 : m.quota })), settings.modules, reason)
    setErrors(local)
    if (Object.keys(local).length) { setFailure(c.fixErrors); return }
    const payload = { content: { modules }, reason, expectedApprovedVersion: settings.approved?.version ?? null }
    const key = command.keyFor(JSON.stringify(payload))
    setBusy(true); setFailure(null)
    try {
      await proposeOfflinePolicy({ id: key, ...payload }, csrf, key)
      command.done(); setDirty(false); go(offlinePolicySettingsPath)
    } catch (error) {
      const e = error instanceof ApiError ? error : null
      const server: Record<string, string> = {}
      for (const [path, codes] of Object.entries(e?.errors ?? {})) if (codes[0]) server[path] = codes[0]
      setErrors(server)
      setFailure(e?.code === 'pending_change_exists' ? c.pendingExists : e?.status === 409 ? c.conflict : e?.status === 403 ? c.forbiddenPropose
        : Object.keys(server).length ? c.fixErrors : c.saveFailed)
    } finally { setBusy(false) }
  }
  const err = (path: string) => errorText(c, errors[path])
  return <RecordForm label={c.formTitle} title={c.formTitle}>
  <form className="form-sheet form-sheet--card" aria-label={c.formTitle} noValidate onSubmit={e => { e.preventDefault(); void submit() }} data-testid="offline-policy-proposal">
    <p className="technical-note">{c.formIntro}</p>
    <div className="form-table"><table className="data-table">
      <thead><tr><th scope="col">{c.colModule}</th><th scope="col">{c.colOperator}</th><th scope="col">{c.enabled}</th><th scope="col">{c.leaseSeconds}</th>
        <th scope="col">{c.colQuota}</th><th scope="col">{c.colReference}</th><th scope="col">{c.colCompletion}</th></tr></thead>
      <tbody>{rows.map((row, i) => {
        const info = settings.modules.find(m => m.module === row.module)!
        const label = moduleLabel(c, row.module)
        const cell = (path: string, input: ReactNode) => <td>{input}{err(`modules[${i}].${path}`) && <p role="alert" id={`opf-${i}-${path}-error`}>{err(`modules[${i}].${path}`)}</p>}</td>
        return <tr key={row.module} data-module={row.module}>
          <th scope="row">{label}</th>
          <td>{info.operatorAvailable ? duration(c, info.operatorLeaseSeconds) : <Badge tone="neutral">{c.operatorOff}</Badge>}</td>
          <td><input type="checkbox" aria-label={`${c.enabled}: ${label}`} checked={row.enabled} onChange={e => update(i, { enabled: e.target.checked })}/></td>
          {cell('leaseSeconds', <input inputMode="numeric" aria-label={`${c.leaseSeconds}: ${label}`} placeholder={c.operatorValue} value={row.leaseSeconds}
            aria-invalid={!!err(`modules[${i}].leaseSeconds`) || undefined} onChange={e => update(i, { leaseSeconds: e.target.value })}/>)}
          {cell('quota', info.minQuota === null ? <span>—</span> : <input inputMode="numeric" aria-label={`${c.colQuota}: ${label}`} placeholder={c.operatorValue}
            value={row.quota} aria-invalid={!!err(`modules[${i}].quota`) || undefined} onChange={e => update(i, { quota: e.target.value })}/>)}
          {cell('classificationReference', <input aria-label={`${c.colReference}: ${label}`} value={row.reference} maxLength={256}
            aria-invalid={!!err(`modules[${i}].classificationReference`) || undefined} onChange={e => update(i, { reference: e.target.value })}/>)}
          {cell('allowCompletionRequest', row.module !== completionModule ? <span>—</span> : info.operatorAllowCompletionRequest === false
            ? <span>{c.completionOperatorOff}</span>
            // Checked = not restricted (the operator opt-in applies); unchecked = the tenant blocks completion requests. Never loosens.
            : <input type="checkbox" aria-label={`${c.completionLabel}: ${label}`} checked={row.completion !== false}
              onChange={e => update(i, { completion: e.target.checked ? null : false })}/>)}
        </tr>
      })}</tbody>
    </table></div>
    <p className="technical-note">{c.boundNote}</p>
    <p className="technical-note">{c.referenceHelp}</p>
    <p className="technical-note">{c.completionHelp}</p>
    <div className="form-grid"><div className="form-field classification-form__field">
      <label htmlFor="offline-policy-reason">{c.reasonLabel}</label>
      <textarea id="offline-policy-reason" value={reason} maxLength={1000} aria-invalid={!!errors.reason || undefined}
        onChange={e => { setReason(e.target.value); setDirty(true) }}/>
      {errors.reason && <p role="alert">{c.errReason}</p>}
    </div></div>
    <p className="technical-note">{c.renewNote}</p>
    {failure && <p role="alert" data-testid="offline-policy-failure">{failure}</p>}
    <RecordFormActions sticky label={c.formTitle}
      start={<Button type="button" variant="outline" disabled={busy} onClick={() => go(offlinePolicySettingsPath)}>{c.cancel}</Button>}
      submit={<Button type="submit" disabled={busy || !csrf}>{c.submit}</Button>}/>
  </form>
  </RecordForm>
}
