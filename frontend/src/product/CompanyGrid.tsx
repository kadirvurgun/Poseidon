import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ConfirmAction, DefinitionFacts, DefinitionGrid, DefinitionPanel, FormField, fieldProps, useSuccessToast,
  type DefinitionColumn } from '../components/patterns/DefinitionGrid'
import { EnterprisePagination } from './EnterprisePatterns'
import { presentTitle } from '../lib/synthetic-text'
import * as api from './api'
import { hrCommand, sendHr, type HrCommand } from './hr-api'
import { businessProblemMessage, isVersionConflict } from './request-problem'

// UAT5-SCREENS-20261207 (PO 004 "Kayıt listesi ve detay", 021/022 definition pattern): the companies list as a grid with a side
// panel. Code and name come from the company directory (GET /companies, its own tenant scope and canEdit); the legal-entity status
// and its change come from the 52.01 legal-entity API (hr.legal_entity.read / hr.legal_entity.write, version checked, reason
// required). A company with history is never deleted: it is made inactive and can be made active again. Nothing is decided here
// that the server does not allow; an unreadable status stays "not visible", never "active".
const copy = localizedCopy('CompanyGrid_copy')
type Copy = (typeof copy)[Locale]
export const companyStatuses = ['Draft', 'Active', 'Inactive'] as const
type Status = typeof companyStatuses[number]
type Page = api.Page<api.Company>
export type Loadable<T> = { state: 'loading' } | { state: 'ok'; data: T } | { state: 'error'; status: number }
type Entity = { id: string; status: Status; version: number; canEdit: boolean; missingForActivation: string[] }

const isStatus = (v: unknown): v is Status => typeof v === 'string' && (companyStatuses as readonly string[]).includes(v)
/** The status of each listed legal entity, or null when the caller may not read them (or the answer is not the contract). */
export function decodeStatuses(v: unknown): Map<string, Status> | null {
  if (!v || typeof v !== 'object' || !Array.isArray((v as { items?: unknown }).items)) return null
  const out = new Map<string, Status>()
  for (const item of (v as { items: unknown[] }).items) {
    if (!item || typeof item !== 'object') return null
    const { id, status } = item as { id?: unknown; status?: unknown }
    if (typeof id !== 'string' || !isStatus(status)) return null
    out.set(id.toLowerCase(), status)
  }
  return out
}
export function decodeEntity(v: unknown): Entity | null {
  if (!v || typeof v !== 'object') return null
  const e = v as Record<string, unknown>
  if (typeof e.id !== 'string' || !isStatus(e.status) || typeof e.version !== 'number' || typeof e.canEdit !== 'boolean' || !Array.isArray(e.missingForActivation) ||
    !e.missingForActivation.every(x => typeof x === 'string')) return null
  return { id: e.id, status: e.status, version: e.version, canEdit: e.canEdit, missingForActivation: e.missingForActivation as string[] }
}

const statusTone = { Active: 'info', Draft: 'neutral', Inactive: 'warning' } as const
function StatusBadge({ t, status }: { t: Copy; status: Status | null | undefined }) {
  return status ? <Badge tone={statusTone[status]} data-status={status}>{t[`status${status}`]}</Badge> : <Badge tone="unknown" data-status="unknown">{t.statusHidden}</Badge>
}

export function CompanyGrid({ language, csrf, records, detail, selected, searchInput, onSearchInput, offset, onPage, onSelect, onClose, onEdit, editor,
  creating, saving, onRetry, onChanged, failure, emptyText }: {
  language: Locale; csrf: string; records: Loadable<Page>; detail: Loadable<api.Company> | null; selected: string | null
  searchInput: string; onSearchInput: (value: string) => void; offset: number; onPage: (offset: number) => void
  onSelect: (id: string) => void; onClose: () => void; onEdit: (record: api.Company) => void
  /** The DirectoryEditor for a new or changed company; shown in the panel while it is open. */
  editor: ReactNode | null; creating: boolean; saving: boolean; onRetry: () => void; onChanged: () => void
  /** The directory's own words for a failed list read (sign-in link, forbidden, unavailable) and for an empty directory. */
  failure: (status: number) => ReactNode; emptyText: string
}) {
  const t = copy[language]
  const [statuses, setStatuses] = useState<Map<string, Status> | null | undefined>(undefined)
  const [category, setCategory] = useState('all')
  const [statusAttempt, setStatusAttempt] = useState(0)
  useEffect(() => {
    if (records.state !== 'ok') return
    const c = new AbortController()
    api.request<unknown>('hr/legal-entities', c.signal).then(v => setStatuses(decodeStatuses(v))).catch(() => { if (!c.signal.aborted) setStatuses(null) })
    return () => c.abort()
  }, [records, statusAttempt])
  const rows = useMemo(() => records.state !== 'ok' ? [] : records.data.items.filter(r => category === 'all' || statuses?.get(r.id.toLowerCase()) === category),
    [records, statuses, category])
  const categories = statuses && records.state === 'ok' ? [{ key: 'all', label: t.all, count: records.data.items.length },
    ...companyStatuses.map(s => ({ key: s, label: t[`status${s}`], count: records.data.items.filter(r => statuses.get(r.id.toLowerCase()) === s).length }))] : undefined
  const columns: DefinitionColumn<api.Company>[] = [{ key: 'code', header: t.code, cell: r => <bdi dir="ltr" translate="no">{r.code}</bdi> },
    { key: 'status', header: t.status, cell: r => statuses === undefined ? <span role="status">{t.loading}</span> : <StatusBadge t={t} status={statuses?.get(r.id.toLowerCase())}/> }]
  const panel = editor ? <DefinitionPanel title={creating ? t.create : t.edit} eyebrow={t.companies} language={language} testId="company-panel" onClose={saving ? undefined : onClose}>{editor}</DefinitionPanel>
    : selected && detail ? <CompanyPanel key={selected} t={t} language={language} csrf={csrf} detail={detail} saving={saving} onClose={onClose} onEdit={onEdit} onRetry={onRetry}
      onChanged={() => { setStatusAttempt(v => v + 1); onChanged() }}/> : null
  if (records.state === 'loading') return <p role="status">{t.loading}</p>
  if (records.state === 'error') return <>{failure(records.status)}</>
  return <section aria-label={t.companies} data-testid="company-grid">
    <DefinitionGrid id="companies" label={t.companies} language={language} rows={rows} rowKey={r => r.id} titleHeader={t.name}
      rowTitle={r => presentTitle(r.name)} columns={columns} selected={selected} onSelect={onSelect}
      categories={categories} category={category} onCategory={setCategory}
      search={searchInput} onSearch={onSearchInput} searchPlaceholder={t.searchPlaceholder}
      empty={searchInput.trim() || category !== 'all' ? t.noMatch : emptyText} panel={panel}/>
    <EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={offset === 0} nextDisabled={!records.data.hasMore}
      onPrevious={() => onPage(Math.max(0, offset - 25))} onNext={() => onPage(offset + 25)}>{t.page} {offset / 25 + 1}</EnterprisePagination>
  </section>
}

type Outcome = '' | 'done' | 'conflict' | 'incomplete' | 'refused' | 'denied' | 'uncertain'
function CompanyPanel({ t, language, csrf, detail, saving, onClose, onEdit, onRetry, onChanged }: {
  t: Copy; language: Locale; csrf: string; detail: Loadable<api.Company>; saving: boolean; onClose: () => void; onEdit: (record: api.Company) => void
  onRetry: () => void; onChanged: () => void
}) {
  const record = detail.state === 'ok' ? detail.data : null
  const [entity, setEntity] = useState<Entity | null | undefined>(undefined)
  const [attempt, setAttempt] = useState(0)
  const [reason, setReason] = useState(''), [reasonError, setReasonError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false), [outcome, setOutcome] = useState<Outcome>(''), [code, setCode] = useState(''), [missing, setMissing] = useState<string[]>([])
  const [retained, setRetained] = useState<HrCommand | null>(null)
  const toast = useSuccessToast(language)
  const id = record?.id, version = record?.version
  useEffect(() => {
    if (!id) return
    const c = new AbortController()
    // The legal-entity read has its own permission: a refusal leaves the status "not visible" and offers no status change.
    api.request<unknown>(`hr/legal-entities/${encodeURIComponent(id)}`, c.signal).then(v => setEntity(decodeEntity(v))).catch(() => { if (!c.signal.aborted) setEntity(null) })
    return () => c.abort()
  }, [id, version, attempt])
  const send = useCallback(async (command: HrCommand) => {
    setBusy(true); setOutcome(''); setCode(''); setMissing([])
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    try {
      await sendHr(command, csrf, c.signal)
      setRetained(null); setReason(''); setOutcome('done'); toast.show(t.statusChanged); setAttempt(v => v + 1); onChanged()
    } catch (e) {
      const error = e instanceof api.ApiError ? e : new api.ApiError(0)
      const definite = [400, 401, 403, 404, 409, 422].includes(error.status)
      // A lost answer may follow a committed change: the retry sends the same command with the same key.
      setRetained(definite ? null : command); setCode(error.code)
      setMissing(error.status === 422 ? Object.keys(error.errors ?? {}) : [])
      setOutcome(!definite ? 'uncertain' : error.status === 409 && isVersionConflict(error.status, error.code) ? 'conflict' : error.status === 422 ? 'incomplete'
        : error.status === 401 || error.status === 403 || error.status === 404 ? 'denied' : 'refused')
    } finally { clearTimeout(timer); setBusy(false) }
  }, [csrf, onChanged, t.statusChanged, toast])
  if (!record) return <DefinitionPanel title={t.details} eyebrow={t.companies} language={language} testId="company-panel" onClose={onClose}>
    {detail.state === 'loading' ? <p role="status">{t.loading}</p> : <div role="alert"><p>{detail.state === 'error' && detail.status === 404 ? t.empty : t.unavailable}</p>
      <Button variant="outline" onClick={onRetry}>{t.retry}</Button></div>}
  </DefinitionPanel>
  const status = entity?.status
  const target: Status | null = status === 'Active' ? 'Inactive' : status === 'Inactive' || status === 'Draft' ? 'Active' : null
  const actionLabel = status === 'Active' ? t.deactivate : status === 'Inactive' ? t.reactivate : t.activate
  const change = () => {
    if (!entity || !target) return
    if (!reason.trim()) { setReasonError(t.reasonRequired); return }
    setReasonError(null)
    void send(hrCommand('POST', `legal-entities/${entity.id}/status`, { expectedVersion: entity.version, targetState: target, reason: reason.trim() }))
  }
  const message = outcome === 'done' ? t.statusChanged : outcome === 'conflict' ? t.conflict : outcome === 'incomplete' ? t.incomplete
    : outcome === 'denied' ? t.forbidden : outcome === 'uncertain' ? t.uncertain : outcome === 'refused' ? (code === 'invalid_transition' ? t.invalidTransition : businessProblemMessage(code, language)) : ''
  return <DefinitionPanel title={presentTitle(record.name)} eyebrow={t.companies} code={<bdi dir="ltr" translate="no">{record.code}</bdi>} language={language} testId="company-panel" onClose={onClose}
    actions={<>
      {record.canEdit && <Button variant="outline" disabled={saving || busy} onClick={() => onEdit(record)}>{t.edit}</Button>}
      {entity?.canEdit && target && <ConfirmAction label={actionLabel} variant={target === 'Inactive' ? 'destructive' : 'default'} disabled={busy || saving || !!retained}
        title={actionLabel} description={target === 'Inactive' ? t.deactivateBody : t.activateBody} language={language} onConfirm={change}/>}
    </>}>
    <DefinitionFacts items={[{ key: 'code', label: t.code, value: <bdi dir="ltr" translate="no">{record.code}</bdi> }, { key: 'name', label: t.name, value: presentTitle(record.name) },
      { key: 'status', label: t.status, value: entity === undefined ? <span role="status">{t.loading}</span> : <StatusBadge t={t} status={status}/> },
      { key: 'version', label: t.version, value: record.version }]}/>
    {entity && entity.status !== 'Active' && entity.missingForActivation.length > 0 && <p role="note" data-state="incomplete">{t.missingForActivation}: {entity.missingForActivation.join(', ')}</p>}
    <p className="definition-panel__note" role="note">{t.noDelete}</p>
    {entity?.canEdit && target && <FormField id="company-status-reason" label={t.reason} hint={t.reasonHint} error={reasonError} required language={language}>
      <textarea {...fieldProps('company-status-reason', reasonError, true)} maxLength={500} rows={2} value={reason} disabled={busy || !!retained}
        onChange={e => { setReason(e.target.value); setReasonError(null) }}/>
    </FormField>}
    {entity === null && <p role="note" data-state="status-hidden">{t.statusHiddenNote}</p>}
    {outcome && outcome !== 'done' && <div role="alert" data-outcome={outcome}><p>{message}</p>
      {outcome === 'incomplete' && missing.length > 0 && <p>{t.missingForActivation}: {missing.join(', ')}</p>}
      {outcome === 'conflict' && <Button variant="outline" onClick={() => { setOutcome(''); onRetry() }}>{t.reload}</Button>}
      {outcome === 'uncertain' && retained && <Button disabled={busy} onClick={() => void send(retained)}>{t.retry}</Button>}</div>}
    {toast.node}
  </DefinitionPanel>
}
