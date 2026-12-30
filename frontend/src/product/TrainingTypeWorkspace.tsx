import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { formatDay } from '../lib/datetime'
import { DeleteRecord, EntityGrid, RecordForm, RecordFormActions, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { BilingualTextField, bilingualInvalidText } from './BilingualTextField'
import { englishWordingLabel, localizedText } from './bilingual-display'
import {
  deleteTrainingType, listTrainingTypes, saveTrainingType, setTrainingTypeStatus, trainingCategories, trainingTypeBody, trainingTypeRow,
  type TrainingCategory, type TrainingTypeDraft, type TrainingTypeRow,
} from './training-types-api'
import { AboutNote } from '../components/patterns/AboutNote'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Eğitim tipleri", the tenant's typed training type catalog on
// the UX-02 shell, modelled on MD-04 PartCatalogWorkspace: grid (search, category and status filters, sort, paging, New / View / Edit /
// Delete / Deactivate / Export) → record → form. Delete is offered only while nothing uses the type (server canDelete, re-checked);
// otherwise deactivate with a reason. An unknown validity is shown as "not recorded", never as a number.
const copy = localizedCopy('TrainingTypeWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/training-types'
const codePattern = /^[A-Z0-9][A-Z0-9_.-]{0,39}$/

export function trainingTypeFailureText(c: Copy, error: api.ApiError | null) {
  if (error?.code === 'resource_in_use') return c.inUse
  if (error?.code === 'code_in_use') return c.codeInUse
  if (error?.code === 'duplicate_code') return c.duplicateCode
  if (error?.code === 'status_unchanged') return c.statusUnchanged
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
const categoryLabel = (c: Copy, category: TrainingCategory) => ({ Stcw: c.categoryStcw, Company: c.categoryCompany, Familiarization: c.categoryFamiliarization, Other: c.categoryOther })[category]
const validityText = (c: Copy, months: number | null) => months === null ? c.validityUnknown : c.validityMonthsValue.replace('{{n}}', String(months))
const statusBadge = (c: Copy, r: TrainingTypeRow) => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{r.status === 'Active' ? c.statusActive : c.statusInactive}</span>

export function TrainingTypeWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="training-types" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <TrainingTypeList session={session} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newType}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session && <TrainingTypeForm record={null} csrf={session.csrfToken} onDirty={setDirty}
          onCancel={() => { setDirty(false); go(base) }} onSaved={row => { setDirty(false); go(`${base}/${row.id}`) }}/>}
      </>
      : <TrainingTypeRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function TrainingTypeList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listTrainingTypes(q, signal), [])
  const list = useServerList(query, load)
  const [notice, setNotice] = useListNotice()
  const command = useCommandKey()
  const columns = useMemo<GridColumn<TrainingTypeRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => localizedText(language, r.name, r.nameEn), sortable: true },
    { key: 'category', header: c.colCategory, value: r => categoryLabel(c, r.category), sortable: true,
      filter: { kind: 'select', options: trainingCategories.map(value => ({ value, label: categoryLabel(c, value) })) } },
    { key: 'validityMonths', header: c.colValidity, value: r => r.validityMonths, cell: r => validityText(c, r.validityMonths), sortable: true },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true, cell: r => statusBadge(c, r),
      filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Inactive', label: c.statusInactive }] } },
  ], [c, go, language])
  const activate = async (row: TrainingTypeRow) => {
    if (!session) return
    const body = { status: 'Active' as const, reason: null, expectedVersion: row.version }
    setNotice(null)
    try {
      await setTrainingTypeStatus(row.id, body, session.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.statusSaved }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: trainingTypeFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const remove = async (row: TrainingTypeRow) => {
    if (!session) return
    setNotice(null)
    try {
      await deleteTrainingType(row.id, row.version, session.csrfToken, command.keyFor(`${row.id}:${row.version}`), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.deleted.replace('{{code}}', row.code) }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: trainingTypeFailureText(c, failure) })
      // QA 13.12.2026: a 409 (in use / stale version) means the row on screen is out of date; refresh canDelete and the version.
      if (failure?.status === 409) list.retry()
    }
  }
  const canCreate = session?.canCreate ?? false
  const commands: GridCommand<TrainingTypeRow>[] = [
    ...(canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(list.data?.items.some(r => r.canManage) ? [
      { key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly TrainingTypeRow[]) => rows[0]?.canManage ? null : c.forbidden, run: (rows: readonly TrainingTypeRow[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const,
        disabledReason: (rows: readonly TrainingTypeRow[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canDelete ? null : c.inUse,
        confirm: (rows: readonly TrainingTypeRow[]) => c.deleteConfirm.replace('{{code}}', rows[0] ? `${rows[0].code} · ${rows[0].name}` : ''), run: (rows: readonly TrainingTypeRow[]) => remove(rows[0]) },
      { key: 'retire', kind: 'retire' as const, selection: 'one' as const, hidden: (row: TrainingTypeRow) => row.status === 'Inactive',
        disabledReason: (rows: readonly TrainingTypeRow[]) => rows[0]?.canManage ? null : c.forbidden,
        run: (rows: readonly TrainingTypeRow[]) => go(`${base}/${rows[0].id}?action=retire`) },
      { key: 'activate', kind: 'activate' as const, hidden: (row: TrainingTypeRow) => row.status === 'Active',
        disabledReason: (rows: readonly TrainingTypeRow[]) => rows[0]?.canManage ? null : c.forbidden,
        confirm: (rows: readonly TrainingTypeRow[]) => c.reactivateConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly TrainingTypeRow[]) => activate(rows[0]) },
    ] : []),
  ]
  return <>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    <EntityGrid id="training-types" label={c.title} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="training-types"
      error={list.failed ? trainingTypeFailureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

type DraftKey = keyof TrainingTypeDraft
function TrainingTypeForm({ record, csrf, onDirty, onCancel, onSaved }: {
  record: TrainingTypeRow | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: TrainingTypeRow) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const [draft, setDraft] = useState<TrainingTypeDraft>({ code: record?.code ?? '', name: record?.name ?? '', category: record?.category ?? '',
    validityMonths: record?.validityMonths === null || record?.validityMonths === undefined ? '' : String(record.validityMonths), notes: record?.notes ?? '', nameEn: record?.nameEn ?? '', notesEn: record?.notesEn ?? '' })
  const [errors, setErrors] = useState<Partial<Record<DraftKey, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const set = (field: DraftKey, value: string) => {
    setDraft(d => ({ ...d, [field]: field === 'code' ? value.toUpperCase() : value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true)
  }
  const submit = async () => {
    const next: typeof errors = {}
    if (!draft.code.trim()) next.code = c.required
    else if (!codePattern.test(draft.code.trim())) next.code = c.invalidCode
    if (!draft.name.trim()) next.name = c.required
    if (!draft.category) next.category = c.required
    const months = draft.validityMonths.trim()
    if (months !== '' && !(/^\d{1,3}$/.test(months) && Number(months) >= 1 && Number(months) <= 240)) next.validityMonths = c.validityInvalid
    setErrors(next)
    if (Object.keys(next).length) return
    const body = trainingTypeBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveTrainingType(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fields = apiError?.errors ?? {}
      setErrors(Object.fromEntries(Object.keys(fields).map(key => [key, key === 'code'
        ? (fields.code?.[0] === 'duplicate_code' ? c.duplicateCode : fields.code?.[0] === 'code_in_use' ? c.codeInUse : c.invalidCode)
        : key === 'validityMonths' ? c.validityInvalid : key === 'nameEn' || key === 'notesEn' ? bilingualInvalidText(language) : c.validation])) as typeof errors)
      setFailure(trainingTypeFailureText(c, apiError))
    } finally { setBusy(false) }
  }
  const described = (name: DraftKey, hint?: boolean) => [hint ? `tt-${name}-hint` : '', errors[name] ? `tt-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: DraftKey, label: string, input: ReactNode, hint?: string) => <div className="form-field classification-form__field">
    <label htmlFor={`tt-${name}`}>{label}</label>{input}
    {hint && <p id={`tt-${name}-hint`} className="vessel-registry__hint">{hint}</p>}
    {errors[name] && <p id={`tt-${name}-error`} role="alert">{errors[name]}</p>}
  </div>
  // QA 13.12.2026: a referenced type keeps its code (the server refuses code_in_use); show that before the user types.
  const codeLocked = !!record && !record.canDelete
  const input = (name: DraftKey, max: number, hint = false, inputMode?: 'numeric') => <input id={`tt-${name}`} value={draft[name]} maxLength={max} autoComplete="off"
    readOnly={name === 'code' && codeLocked || undefined} inputMode={inputMode} aria-invalid={!!errors[name] || undefined} aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  return <RecordForm columns label={record ? c.editTitle : c.newType}>{failure && <p role="alert">{failure}</p>}
  <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); void submit() }}>
    <div className="form-grid">{field('code', c.colCode, input('code', 40, true), codeLocked ? c.codeInUse : c.codeHint)}
    <BilingualTextField label={c.colName} csrf={csrf} language={language} disabled={busy}
      tr={{ id: 'tt-name', value: draft.name, onChange: v => set('name', v), maxLength: 200, error: errors.name }}
      en={{ id: 'tt-nameEn', value: draft.nameEn ?? '', onChange: v => set('nameEn', v), maxLength: 200, error: errors.nameEn }}/>
    {field('category', c.colCategory, <select id="tt-category" value={draft.category} aria-invalid={!!errors.category || undefined}
      aria-describedby={described('category', true)} onChange={e => set('category', e.target.value)}>
      <option value="">{c.categoryChoose}</option>
      {trainingCategories.map(value => <option key={value} value={value}>{categoryLabel(c, value)}</option>)}
    </select>, c.categoryHint)}
    {field('validityMonths', c.colValidity, input('validityMonths', 3, true, 'numeric'), c.validityHint)}
    <BilingualTextField label={c.colNotes} csrf={csrf} language={language} disabled={busy} multiline size="full"
      tr={{ id: 'tt-notes', value: draft.notes, onChange: v => set('notes', v), maxLength: 1000, error: errors.notes }}
      en={{ id: 'tt-notesEn', value: draft.notesEn ?? '', onChange: v => set('notesEn', v), maxLength: 1000, error: errors.notesEn }}/></div>
    <RecordFormActions sticky label={record ? c.editTitle : c.newType} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function TrainingTypeRecord({ id, edit, action, session, go, onDirty }: {
  id: string; edit: boolean; action: string | null; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const load = useCallback((recordId: string, signal: AbortSignal) => trainingTypeRow(recordId, signal), [])
  const { record, setRecord, reload } = useRecord(id, load)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [confirmReactivate, setConfirmReactivate] = useState(false)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>

  const changeStatus = async (current: TrainingTypeRow, status: TrainingTypeRow['status']) => {
    if (status === 'Inactive' && reason.trim().length < 3) { setReasonError(true); return }
    if (!session) return
    const body = { status, reason: status === 'Inactive' ? reason.trim() : null, expectedVersion: current.version }
    setBusy(true); setFailure(null); setNote(null)
    try {
      const updated = await setTrainingTypeStatus(current.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setRecord({ state: 'ready', data: updated }); setReason(''); onDirty(false); setNote(c.statusSaved)
      if (action === 'retire') history.replaceState(null, '', `${base}/${current.id}`)
    } catch (error) { setFailure(trainingTypeFailureText(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }

  const remove = async (current: TrainingTypeRow) => {
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try {
      await deleteTrainingType(current.id, current.version, session.csrfToken, command.keyFor(`delete:${current.id}:${current.version}`), new AbortController().signal)
      command.done(); onDirty(false); leaveNotice({ tone: 'status', text: c.deleted.replace('{{code}}', current.code) }); go(base)
    } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(trainingTypeFailureText(c, failed)); setBusy(false)
      if (failed?.status === 409) reload()
    }
  }

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{trainingTypeFailureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    {back}
    {session && r.canManage ? <TrainingTypeForm record={r} csrf={session.csrfToken} onDirty={onDirty}
      onCancel={() => { onDirty(false); go(`${base}/${r.id}`) }} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}/> : <p role="alert">{c.forbidden}</p>}
  </>
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${r.code} · ${r.name}`}
      description={<span>{statusBadge(c, r)}{r.statusChangedAt ? ' · ' + c.statusSince.replace('{{date}}', formatDay(r.statusChangedAt, { locale: language })) : ''}</span>}
      actions={r.canManage ? <>
        <Button variant="outline" onClick={() => go(`${base}/${r.id}/edit`)}>{pt('entity.command.edit')}</Button>
        {r.status === 'Active' && <Button variant="outline" onClick={() => go(`${base}/${r.id}?action=retire`)}>{c.deactivate}</Button>}
        {r.status === 'Inactive' && <Button variant="outline" disabled={busy} onClick={() => setConfirmReactivate(true)}>{c.reactivate}</Button>}
        <DeleteRecord confirm={c.deleteConfirm.replace('{{code}}', `${r.code} · ${r.name}`)} blocked={r.canDelete ? null : c.inUse} busy={busy} onDelete={() => void remove(r)} language={language}/>
      </> : undefined}/>
    {back}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
    {confirmReactivate && r.status === 'Inactive' && <div className="entity-grid__confirm" role="alertdialog" aria-label={c.reactivate}>
      <p>{c.reactivateConfirm.replace('{{name}}', r.name)}</p>
      <RecordFormActions label={c.reactivate} start={<Button size="sm" variant="outline" disabled={busy} onClick={() => setConfirmReactivate(false)}>{pt('entity.cancel')}</Button>}
        submit={<Button size="sm" disabled={busy} onClick={() => { setConfirmReactivate(false); void changeStatus(r, 'Active') }}>{pt('entity.confirm')}</Button>}/>
    </div>}
    <section className="vessel-registry__section" aria-labelledby="tt-details">
      <h2 id="tt-details">{c.detailsTitle}</h2>
      <dl className="vessel-registry__facts">
        <div><dt>{c.colCode}</dt><dd>{r.code}</dd></div>
        <div><dt>{c.colName}</dt><dd>{r.name}</dd></div>
        {r.nameEn && <div><dt>{englishWordingLabel(language, c.colName)}</dt><dd lang="en">{r.nameEn}</dd></div>}
        <div><dt>{c.colCategory}</dt><dd>{categoryLabel(c, r.category)}</dd></div>
        <div><dt>{c.colValidity}</dt><dd>{validityText(c, r.validityMonths)}</dd></div>
        <div><dt>{c.colNotes}</dt><dd>{r.notes ?? '—'}</dd></div>
        {r.notesEn && <div><dt>{englishWordingLabel(language, c.colNotes)}</dt><dd lang="en">{r.notesEn}</dd></div>}
        {r.status === 'Inactive' && r.statusReason && <div><dt>{c.reason}</dt><dd>{r.statusReason}</dd></div>}
      </dl>
      {r.canManage && !r.canDelete && <p className="vessel-registry__hint">{c.inUse}</p>}
      <AboutNote><p>{c.boundary}</p></AboutNote>
    </section>
    {r.canManage && r.status === 'Active' && action === 'retire' && <section className="vessel-registry__section" aria-labelledby="tt-deactivate">
      <h2 id="tt-deactivate">{c.deactivate}</h2>
      <p>{c.deactivateHint}</p>
      <label htmlFor="tt-reason">{c.reason}</label>
      <textarea id="tt-reason" value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'tt-reason-error' : undefined}
        onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
      {reasonError && <p id="tt-reason-error" role="alert">{c.reasonRequired}</p>}
      <RecordFormActions label={c.deactivate} start={<Button variant="outline" disabled={busy} onClick={() => { onDirty(false); go(`${base}/${r.id}`) }}>{pt('entity.cancel')}</Button>}
        submit={<Button variant="destructive" disabled={busy} onClick={() => void changeStatus(r, 'Inactive')}>{c.deactivate}</Button>}/>
    </section>}
  </>
}
