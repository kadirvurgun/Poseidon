import { useCallback, useMemo, useState } from 'react'
import { formatDay } from '../lib/datetime'
import { EntityGrid, RecordForm, RecordFormActions, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, useCommandKey, useRecord, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import {
  companyBody, companyRow, legalEntityHref, listCompanies, nextStatuses, saveCompany, setCompanyStatus,
  type CompanyDraft, type CompanyRow, type CompanyStatus,
} from './company-registry-api'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Şirketler" on the UX-02 shell: grid (search, status filter,
// sort, paging, View / Edit / Activate / Deactivate / Export) → record → form. A company is never deleted: the records that
// name it keep it, so it is deactivated with a reason instead (the HR legal entity status command; another right than renaming).
// UXF-07 (PO 21.12.2026 "every screen: grid, detail, New"): a tenant may hold several companies (Company is keyed by TenantId + Id and
// the vessel form picks one), so New opens the company form (POST /api/v1/companies, directory manager). A new company starts as a draft;
// its legal details are completed on the legal entity card before it is activated.
const newCopy = localizedCopy('CompaniesWorkspaceNew_copy')
const copy = localizedCopy('CompaniesWorkspace_tsx_copy'), shared = localizedCopy('ClassificationWorkspace_tsx_copy')
const base = '/app/companies'
type Copy = typeof copy['tr'] & typeof shared['tr']
const copyOf = (language: keyof typeof copy): Copy => ({ ...shared[language], ...copy[language] })
const statusText = (c: Copy, s: CompanyStatus) => s === 'Draft' ? c.stDraft : s === 'Active' ? c.stActive : c.stInactive
const tone = (s: CompanyStatus) => s === 'Active' ? 'success' : s === 'Draft' ? 'warning' : 'neutral'
const missingText = (c: Copy, field: string) => (({ legalName: c.colLegalName, countryCode: c.colCountry, hrTimeZone: c.fTimeZone, baseLocale: c.fLocale, effectiveFrom: c.fEffective }) as Record<string, string>)[field] ?? field

export function failureText(c: Copy, error: api.ApiError | null) {
  if (error?.code === 'duplicate_code') return c.duplicateCode
  if (error?.code === 'hr_reference_incomplete') return c.incomplete.replace('{{fields}}', Object.keys(error.errors ?? {}).map(f => missingText(c, f)).join(', '))
  if (error?.code === 'invalid_transition') return c.invalidTransition
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}

export function CompaniesWorkspace() {
  const [language] = useAppLanguage()
  const c = copyOf(language), title = localizedText(language, 'pairs.m_3ff4996c5348b429')
  return <EntityWorkspace base={base} title={title} testId="companies-registry" className="companies-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={title} description={<span>{c.intro}</span>}/>
        <CompanyList go={go} canCreate={session?.canCreate === true}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={newCopy[language].newTitle} description={<span>{c.intro}</span>}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session?.canCreate ? <CompanyForm record={null} csrf={session.csrfToken} onDirty={setDirty} onCancel={() => { setDirty(false); go(base) }}
          onSaved={saved => { setDirty(false); go(`${base}/${saved}`) }}/> : <p role="alert">{c.forbidden}</p>}
      </>
      : <CompanyRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function CompanyList({ go, canCreate }: { go: (href: string) => void; canCreate: boolean }) {
  const [language] = useAppLanguage(), c = copyOf(language)
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listCompanies(q, signal), [])
  const list = useServerList(query, load)
  const columns = useMemo<GridColumn<CompanyRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => r.name, sortable: true },
    { key: 'legalName', header: c.colLegalName, value: r => r.legalName, cell: r => r.legalName ?? '—' },
    { key: 'country', header: c.colCountry, value: r => r.countryCode, cell: r => r.countryCode ?? '—' },
    { key: 'vessels', header: c.colVessels, value: r => r.vesselCount, sortable: true, align: 'end' },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true, cell: r => <span data-slot="badge" data-tone={tone(r.status)}>{statusText(c, r.status)}</span>,
      filter: { kind: 'select', options: (['Draft', 'Active', 'Inactive'] as const).map(s => ({ value: s, label: statusText(c, s) })) } },
  ], [c, go])
  const rows = list.data?.items ?? []
  const commands: GridCommand<CompanyRow>[] = [
    ...(canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: picked => go(`${base}/${picked[0].id}`) },
    ...(rows.some(r => r.canEdit) ? [{ key: 'edit', kind: 'edit' as const, disabledReason: (picked: readonly CompanyRow[]) => picked[0]?.canEdit ? null : c.forbidden,
      run: (picked: readonly CompanyRow[]) => go(`${base}/${picked[0].id}/edit`) }] : []),
    ...(rows.some(r => r.canChangeStatus) ? [{ key: 'retire', kind: 'retire' as const, selection: 'one' as const, hidden: (row: CompanyRow) => row.status !== 'Active',
      disabledReason: (picked: readonly CompanyRow[]) => picked[0]?.canChangeStatus ? null : c.forbidden,
      run: (picked: readonly CompanyRow[]) => go(`${base}/${picked[0].id}?action=status`) },
    // Activation needs a reason as well, so it opens the same status form of the record.
    { key: 'activate', kind: 'activate' as const, hidden: (row: CompanyRow) => row.status === 'Active',
      disabledReason: (picked: readonly CompanyRow[]) => picked[0]?.canChangeStatus ? null : c.forbidden,
      run: (picked: readonly CompanyRow[]) => go(`${base}/${picked[0].id}?action=activate`) }] : []),
  ]
  return <>
    <p role="note" data-state="no-delete">{c.noDelete}</p>
    <EntityGrid id="companies" label={c.eyebrow} mode="server" columns={columns} rows={rows} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="companies"
      error={list.failed ? failureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

function CompanyForm({ record, csrf, onDirty, onCancel, onSaved }: {
  record: CompanyRow | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (id: string) => void
}) {
  const [language] = useAppLanguage(), c = copyOf(language), pt = usePatternText(language)
  const [draft, setDraft] = useState<CompanyDraft>({ code: record?.code ?? '', name: record?.name ?? '' })
  const [errors, setErrors] = useState<Partial<Record<keyof CompanyDraft, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const set = (field: keyof CompanyDraft, value: string) => { setDraft(d => ({ ...d, [field]: value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true) }
  const submit = async () => {
    const next: typeof errors = {}
    if (!draft.code.trim()) next.code = c.required
    if (!draft.name.trim()) next.name = c.required
    setErrors(next)
    if (Object.keys(next).length) return
    const body = companyBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveCompany(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved.id)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null, fields = apiError?.errors ?? {}
      setErrors({ code: fields.code?.length ? (fields.code.includes('duplicate_code') ? c.duplicateCode : c.validation) : undefined, name: fields.name?.length ? c.validation : undefined })
      setFailure(failureText(c, apiError))
    } finally { setBusy(false) }
  }
  const field = (name: keyof CompanyDraft, label: string, max: number) => <div className="form-field classification-form__field">
    <label htmlFor={`co-${name}`}>{label}</label>
    <input id={`co-${name}`} value={draft[name]} maxLength={max} autoComplete="off" aria-invalid={!!errors[name] || undefined}
      aria-describedby={errors[name] ? `co-${name}-error` : undefined} onChange={e => set(name, e.target.value)}/>
    {errors[name] && <p id={`co-${name}-error`} role="alert">{errors[name]}</p>}
  </div>
  const label = record ? c.editTitle : newCopy[language].newTitle
  return <RecordForm columns label={label}>{failure && <p role="alert">{failure}</p>}
  <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); void submit() }}>
    <div className="form-grid">{field('code', c.colCode, 64)}
    {field('name', c.colName, 200)}</div>
    {!record && <p className="vessel-registry__hint">{c.draftHint}</p>}
    <RecordFormActions sticky label={label} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function CompanyRecord({ id, edit, action, session, go, onDirty }: {
  id: string; edit: boolean; action: string | null; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copyOf(language), pt = usePatternText(language)
  const { record, reload } = useRecord(id, companyRow)
  const [target, setTarget] = useState<CompanyStatus | null>(action === 'status' ? 'Inactive' : action === 'activate' ? 'Active' : null)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>
  const link = (href: string, text: string) => <a href={href} onClick={e => { e.preventDefault(); go(href) }}>{text}</a>

  const changeStatus = async (current: CompanyRow, next: CompanyStatus) => {
    if (!reason.trim()) { setReasonError(true); return }
    if (!session) return
    const body = { expectedVersion: current.version, targetState: next, reason: reason.trim() }
    setBusy(true); setFailure(null); setNote(null)
    try {
      await setCompanyStatus(current.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setReason(''); setTarget(null); onDirty(false); setNote(c.statusSaved)
      if (action) history.replaceState(null, '', `${base}/${current.id}`)
      reload()
    } catch (error) { setFailure(failureText(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{failureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    {back}
    {session && r.canEdit ? <CompanyForm record={r} csrf={session.csrfToken} onDirty={onDirty}
      onCancel={() => { onDirty(false); go(`${base}/${r.id}`) }} onSaved={saved => { onDirty(false); go(`${base}/${saved}`) }}/> : <p role="alert">{c.forbidden}</p>}
  </>
  const chosen = target && r.canChangeStatus && nextStatuses(r.status).includes(target) ? target : null
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${r.code} · ${r.name}`}
      description={<span data-slot="badge" data-tone={tone(r.status)}>{statusText(c, r.status)}</span>}
      actions={<>
        {r.canEdit && <Button variant="outline" onClick={() => go(`${base}/${r.id}/edit`)}>{pt('entity.command.edit')}</Button>}
        {r.canChangeStatus && nextStatuses(r.status).map(s => <Button key={s} variant="outline" disabled={busy} onClick={() => { setTarget(s); setFailure(null) }}>{s === 'Inactive' ? c.actInactive : c.actActive}</Button>)}
      </>}/>
    {back}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
    <section className="vessel-registry__section" aria-labelledby="co-details">
      <h2 id="co-details">{c.detailsTitle}</h2>
      <dl className="vessel-registry__facts">
        <div><dt>{c.colCode}</dt><dd>{r.code}</dd></div>
        <div><dt>{c.colName}</dt><dd>{r.name}</dd></div>
        <div><dt>{c.colLegalName}</dt><dd>{r.legalName ?? '—'}</dd></div>
        <div><dt>{c.colCountry}</dt><dd>{r.countryCode ?? '—'}</dd></div>
        <div><dt>{c.fEffective}</dt><dd>{r.effectiveFrom ? formatDay(r.effectiveFrom, { locale: language }) : '—'}{r.effectiveTo ? ' – ' + formatDay(r.effectiveTo, { locale: language }) : ''}</dd></div>
        <div><dt>{c.colVessels}</dt><dd>{r.vesselCount}</dd></div>
      </dl>
      <p>{link(legalEntityHref(r.id), c.legalCard)} · {link(`/app/vessel-registry?f.company=${r.id}`, c.showVessels)}</p>
    </section>
    {chosen && <section className="vessel-registry__section" aria-labelledby="co-status">
      <h2 id="co-status">{chosen === 'Inactive' ? c.actInactive : c.actActive}</h2>
      <p>{c.statusHint}</p>
      <label htmlFor="co-reason">{c.retireReason}</label>
      <textarea id="co-reason" value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'co-reason-error' : undefined}
        onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
      {reasonError && <p id="co-reason-error" role="alert">{c.reasonRequired}</p>}
      <RecordFormActions label={chosen === 'Inactive' ? c.actInactive : c.actActive}
        start={<Button variant="outline" disabled={busy} onClick={() => { setTarget(null); setReason(''); onDirty(false); if (action) history.replaceState(null, '', `${base}/${r.id}`) }}>{pt('entity.cancel')}</Button>}
        submit={<Button variant={chosen === 'Inactive' ? 'destructive' : 'default'} disabled={busy} onClick={() => void changeStatus(r, chosen)}>{chosen === 'Inactive' ? c.actInactive : c.actActive}</Button>}/>
    </section>}
  </>
}
