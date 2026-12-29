import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { formatDay } from '../lib/datetime'
import { DeleteRecord, EntityGrid, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { BilingualTextField, bilingualInvalidText } from './BilingualTextField'
import { englishWordingLabel, localizedOptionalText, localizedText } from './bilingual-display'
import {
  classificationBody, classificationRow, deleteClassification, listClassification, saveClassification, setClassificationStatus,
  type ClassificationDraft, type ClassificationResource, type ClassificationRow,
} from './classification-api'

// MD-02 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Filo grupları" and "Tanımlamalar › Gemi tipleri".
// One list-first page per resource on the UX-02 shell: grid (search, status/kind filters, sort, paging, New / View / Edit /
// Delete / Retire / Export) → record → form. Delete is offered only while nothing uses the record (the server decides
// canDelete and re-checks; a used record answers 409 resource_in_use and is retired instead). Every command carries CSRF,
// an Idempotency-Key kept per payload and the record version.
const copy = localizedCopy('ClassificationWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const bases: Record<ClassificationResource, string> = { 'fleet-groups': '/app/fleet-groups', 'vessel-types': '/app/vessel-types' }
const codePattern = /^[A-Z0-9][A-Z0-9_.-]{0,39}$/

export function failureText(c: Copy, error: api.ApiError | null) {
  if (error?.code === 'resource_in_use') return c.inUse
  if (error?.code === 'duplicate_code') return c.duplicateCode
  if (error?.code === 'status_unchanged') return c.statusUnchanged
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
const titleOf = (c: Copy, resource: ClassificationResource) => resource === 'fleet-groups' ? c.titleGroups : c.titleTypes

export function ClassificationWorkspace({ resource }: { resource: ClassificationResource }) {
  const [language] = useAppLanguage()
  const c = copy[language], base = bases[resource], title = titleOf(c, resource)
  return <EntityWorkspace base={base} title={title} testId={resource} className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={title} description={<span>{resource === 'fleet-groups' ? c.introGroups : c.introTypes}</span>}/>
        <ClassificationList resource={resource} session={session} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={resource === 'fleet-groups' ? c.newGroup : c.newType}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session && <ClassificationForm resource={resource} record={null} csrf={session.csrfToken} onDirty={setDirty}
          onCancel={() => { setDirty(false); go(base) }} onSaved={row => { setDirty(false); go(`${base}/${row.id}`) }}/>}
      </>
      : <ClassificationRecord key={route.id + (route.edit ? ':edit' : '')} resource={resource} id={route.id} edit={route.edit} action={route.action}
          session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function ClassificationList({ resource, session, go }: { resource: ClassificationResource; session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language], base = bases[resource]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listClassification(resource, q, signal), [resource])
  const list = useServerList(query, load)
  const [notice, setNotice] = useListNotice()
  const command = useCommandKey()
  const columns = useMemo<GridColumn<ClassificationRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => localizedText(language, r.name, r.nameEn), sortable: true },
    ...(resource === 'vessel-types' ? [{ key: 'kind', header: c.colKind, value: (r: ClassificationRow) => r.kind, cell: (r: ClassificationRow) => r.kind === 'Ship' ? c.kindShip : c.kindTug, sortable: true,
      filter: { kind: 'select' as const, options: [{ value: 'Ship', label: c.kindShip }, { value: 'Tug', label: c.kindTug }] } }]
      : [{ key: 'description', header: c.colDescription, value: (r: ClassificationRow) => localizedOptionalText(language, r.description, r.descriptionEn), cell: (r: ClassificationRow) => localizedOptionalText(language, r.description, r.descriptionEn) ?? '—' }]),
    { key: 'vessels', header: c.colVessels, value: r => r.vesselCount, sortable: true, align: 'end' },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true,
      cell: r => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{r.status === 'Active' ? c.statusActive : c.statusRetired}</span>,
      filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Retired', label: c.statusRetired }] } },
  ], [c, base, go, resource, language])
  const activate = async (row: ClassificationRow) => {
    if (!session) return
    const body = { status: 'Active' as const, reason: null, expectedVersion: row.version }
    setNotice(null)
    try {
      await setClassificationStatus(resource, row.id, body, session.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.statusSaved }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: failureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const remove = async (row: ClassificationRow) => {
    if (!session) return
    const payload = `${row.id}:${row.version}`
    setNotice(null)
    try {
      await deleteClassification(resource, row.id, row.version, session.csrfToken, command.keyFor(payload), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.deleted.replace('{{code}}', row.code) }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: failureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  // New needs the directory create right; the row commands follow each row's canManage / canDelete (server re-checks all).
  const canCreate = session?.canCreate ?? false
  const commands: GridCommand<ClassificationRow>[] = [
    ...(canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(list.data?.items.some(r => r.canManage) ? [
      { key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly ClassificationRow[]) => rows[0]?.canManage ? null : c.forbidden, run: (rows: readonly ClassificationRow[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const,
        disabledReason: (rows: readonly ClassificationRow[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canDelete ? null : c.inUse,
        confirm: (rows: readonly ClassificationRow[]) => c.deleteConfirm.replace('{{code}}', rows[0] ? `${rows[0].code} · ${rows[0].name}` : ''), run: (rows: readonly ClassificationRow[]) => remove(rows[0]) },
      { key: 'retire', kind: 'retire' as const, selection: 'one' as const, hidden: (row: ClassificationRow) => row.status === 'Retired',
        disabledReason: (rows: readonly ClassificationRow[]) => rows[0]?.canManage ? null : c.forbidden,
        run: (rows: readonly ClassificationRow[]) => go(`${base}/${rows[0].id}?action=retire`) },
      { key: 'activate', kind: 'activate' as const, hidden: (row: ClassificationRow) => row.status === 'Active',
        disabledReason: (rows: readonly ClassificationRow[]) => rows[0]?.canManage ? null : c.forbidden,
        confirm: (rows: readonly ClassificationRow[]) => c.reactivateConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly ClassificationRow[]) => activate(rows[0]) },
    ] : []),
  ]
  return <>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    <EntityGrid id={resource} label={titleOf(c, resource)} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName={resource}
      error={list.failed ? failureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

function ClassificationForm({ resource, record, csrf, onDirty, onCancel, onSaved }: {
  resource: ClassificationResource; record: ClassificationRow | null; csrf: string
  onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: ClassificationRow) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const [draft, setDraft] = useState<ClassificationDraft>({ code: record?.code ?? '', name: record?.name ?? '', description: record?.description ?? '', kind: record?.kind ?? '', nameEn: record?.nameEn ?? '', descriptionEn: record?.descriptionEn ?? '' })
  const [errors, setErrors] = useState<Partial<Record<keyof ClassificationDraft, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const set = (field: keyof ClassificationDraft, value: string) => {
    setDraft(d => ({ ...d, [field]: field === 'code' ? value.toUpperCase() : value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true)
  }
  const submit = async () => {
    const next: typeof errors = {}
    if (!draft.code.trim()) next.code = c.required
    else if (!codePattern.test(draft.code.trim())) next.code = c.invalidCode
    if (!draft.name.trim()) next.name = c.required
    if (resource === 'vessel-types' && !record && !draft.kind) next.kind = c.required
    setErrors(next)
    const first = (['code', 'name', 'kind'] as const).find(key => next[key])
    if (first) { document.getElementById(`cf-${first}`)?.focus(); return }
    const body = classificationBody(resource, draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveClassification(resource, record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fieldErrors = apiError?.errors ?? {}
      setErrors({ code: fieldErrors.code?.length ? c.invalidCode : undefined, name: fieldErrors.name?.length ? c.required : undefined, nameEn: fieldErrors.nameEn?.length ? bilingualInvalidText(language) : undefined,
        descriptionEn: fieldErrors.descriptionEn?.length ? bilingualInvalidText(language) : undefined })
      setFailure(failureText(c, apiError))
    } finally { setBusy(false) }
  }
  const field = (name: keyof ClassificationDraft, label: string, input: ReactNode, hint?: string) => <EnterpriseField htmlFor={`cf-${name}`} size={name === 'code' ? 'short' : name === 'description' ? 'full' : 'medium'} required={name !== 'description'} label={label}>{input}
    {hint && <small id={`cf-${name}-hint`}>{hint}</small>}
    {errors[name] && <small id={`cf-${name}-error`} className="field-error">{errors[name]}</small>}
  </EnterpriseField>
  const described = (name: keyof ClassificationDraft, hint?: boolean) => [hint ? `cf-${name}-hint` : '', errors[name] ? `cf-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  return <RecordForm columns label={c.detailsTitle} language={language}>{failure && <p role="alert">{failure}</p>}
  <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); void submit() }}><RecordFormSection columns title={c.detailsTitle}>
    {field('code', c.colCode, <input id="cf-code" value={draft.code} maxLength={40} autoComplete="off" aria-invalid={!!errors.code || undefined}
      aria-describedby={described('code', true)} onChange={e => set('code', e.target.value)}/>, c.codeHint)}
    <BilingualTextField label={c.colName} csrf={csrf} language={language} disabled={busy}
      tr={{ id: 'cf-name', value: draft.name, onChange: v => set('name', v), maxLength: 120, required: true, error: errors.name }}
      en={{ id: 'cf-nameEn', value: draft.nameEn ?? '', onChange: v => set('nameEn', v), maxLength: 120, error: errors.nameEn }}/>
    {resource === 'fleet-groups' && <BilingualTextField label={c.colDescription} csrf={csrf} language={language} disabled={busy} multiline size="full"
      tr={{ id: 'cf-description', value: draft.description, onChange: v => set('description', v), maxLength: 500 }}
      en={{ id: 'cf-descriptionEn', value: draft.descriptionEn ?? '', onChange: v => set('descriptionEn', v), maxLength: 500, error: errors.descriptionEn }}/>}
    {resource === 'vessel-types' && (record
      ? <EnterpriseField htmlFor="cf-kind" label={c.colKind}><output id="cf-kind">{record.kind === 'Ship' ? c.kindShip : c.kindTug}</output><small>{c.kindFixed}</small></EnterpriseField>
      : field('kind', c.colKind, <select id="cf-kind" value={draft.kind} aria-invalid={!!errors.kind || undefined} aria-describedby={described('kind')} onChange={e => set('kind', e.target.value)}>
          <option value="">—</option><option value="Ship">{c.kindShip}</option><option value="Tug">{c.kindTug}</option>
        </select>))}
    </RecordFormSection><RecordFormActions sticky label={c.detailsTitle} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>} submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function ClassificationRecord({ resource, id, edit, action, session, go, onDirty }: {
  resource: ClassificationResource; id: string; edit: boolean; action: string | null; session: api.Session | null
  go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language), base = bases[resource]
  const load = useCallback((recordId: string, signal: AbortSignal) => classificationRow(resource, recordId, signal), [resource])
  const { record, setRecord, reload } = useRecord(id, load)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [confirmReactivate, setConfirmReactivate] = useState(false)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>

  const changeStatus = async (current: ClassificationRow, status: ClassificationRow['status']) => {
    if (status === 'Retired' && !reason.trim()) { setReasonError(true); document.getElementById('cr-reason')?.focus(); return }
    if (!session) return
    const body = { status, reason: status === 'Retired' ? reason.trim() : null, expectedVersion: current.version }
    setBusy(true); setFailure(null); setNote(null)
    try {
      const updated = await setClassificationStatus(resource, current.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setRecord({ state: 'ready', data: updated }); setReason(''); onDirty(false); setNote(c.statusSaved)
      if (action === 'retire') history.replaceState(null, '', `${base}/${current.id}`)
    } catch (error) { setFailure(failureText(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }

  const remove = async (current: ClassificationRow) => {
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try {
      await deleteClassification(resource, current.id, current.version, session.csrfToken, command.keyFor(`delete:${current.id}:${current.version}`), new AbortController().signal)
      command.done(); onDirty(false); leaveNotice({ tone: 'status', text: c.deleted.replace('{{code}}', current.code) }); go(base)
    } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(failureText(c, failed)); setBusy(false)
      if (failed?.status === 409) reload()
    }
  }

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{failureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    {back}
    {session && r.canManage ? <ClassificationForm resource={resource} record={r} csrf={session.csrfToken} onDirty={onDirty}
      onCancel={() => { onDirty(false); go(`${base}/${r.id}`) }} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}/> : <p role="alert">{c.forbidden}</p>}
  </>
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${r.code} · ${r.name}`}
      description={<span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{r.status === 'Active' ? c.statusActive : c.statusRetired}
        {r.statusChangedAt ? ' · ' + c.statusSince.replace('{{date}}', formatDay(r.statusChangedAt, { locale: language })) : ''}</span>}
      actions={r.canManage ? <>
        <Button variant="outline" onClick={() => go(`${base}/${r.id}/edit`)}>{pt('entity.command.edit')}</Button>
        {r.status === 'Active' && <Button variant="outline" onClick={() => go(`${base}/${r.id}?action=retire`)}>{pt('entity.command.retire')}</Button>}
        {r.status === 'Retired' && <Button variant="outline" disabled={busy} onClick={() => setConfirmReactivate(true)}>{c.reactivate}</Button>}
        <DeleteRecord confirm={c.deleteConfirm.replace('{{code}}', `${r.code} · ${r.name}`)} blocked={r.canDelete ? null : c.inUse} busy={busy} onDelete={() => void remove(r)} language={language}/>
      </> : undefined}/>
    {back}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
    {confirmReactivate && r.status === 'Retired' && <div className="entity-grid__confirm" role="alertdialog" aria-label={c.reactivate}>
      <p>{c.reactivateConfirm.replace('{{name}}', r.name)}</p>
      <Button size="sm" disabled={busy} onClick={() => { setConfirmReactivate(false); void changeStatus(r, 'Active') }}>{pt('entity.confirm')}</Button>
      <Button size="sm" variant="outline" disabled={busy} onClick={() => setConfirmReactivate(false)}>{pt('entity.cancel')}</Button>
    </div>}
    <RecordFacts groups={[{ title: c.detailsTitle, items: [{ label: c.colCode, value: r.code }, { label: c.colName, value: r.name },
      ...(r.nameEn ? [{ label: englishWordingLabel(language, c.colName), value: r.nameEn }] : []),
      ...(resource === 'vessel-types' ? [{ label: c.colKind, value: r.kind === 'Ship' ? c.kindShip : c.kindTug }] : []), { label: c.colVessels, value: r.vesselCount },
      ...(resource === 'vessel-types' ? [] : [{ label: c.colDescription, value: r.description ?? '—', size: 'full' as const }]),
      ...(resource !== 'vessel-types' && r.descriptionEn ? [{ label: englishWordingLabel(language, c.colDescription), value: r.descriptionEn, size: 'full' as const }] : []),
      ...(r.status === 'Retired' && r.statusReason ? [{ label: c.retireReason, value: r.statusReason, size: 'full' as const }] : [])] }]}>
      <p className="entity-workspace__link"><a href={`/app/vessel-registry?f.${resource === 'fleet-groups' ? 'fleetGroup' : 'vesselType'}=${r.id}`}
        onClick={e => { e.preventDefault(); go(`/app/vessel-registry?f.${resource === 'fleet-groups' ? 'fleetGroup' : 'vesselType'}=${r.id}`) }}>{c.showVessels}</a></p>
      {r.canManage && !r.canDelete && <p className="vessel-registry__hint">{c.inUse}</p>}
    </RecordFacts>
    {r.canManage && r.status === 'Active' && action === 'retire' && <section className="vessel-registry__section form-sheet" aria-labelledby="cr-retire">
      <h2 id="cr-retire">{c.retireTitle}</h2>
      <p>{c.retireHint}</p>
      <div className="form-grid"><EnterpriseField required size="full" htmlFor="cr-reason" label={c.retireReason}>
      <textarea id="cr-reason" value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'cr-reason-error' : undefined}
        onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
      {reasonError && <small id="cr-reason-error" className="field-error">{c.reasonRequired}</small>}</EnterpriseField></div>
      <EnterpriseActions layout="form" aria-label={c.retireTitle}>
        <Button variant="outline" disabled={busy} onClick={() => { onDirty(false); go(`${base}/${r.id}`) }}>{pt('entity.cancel')}</Button>
        <Button variant="destructive" disabled={busy} onClick={() => void changeStatus(r, 'Retired')}>{c.retireTitle}</Button>
      </EnterpriseActions>
    </section>}
  </>
}
