import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { formatDay } from '../lib/datetime'
import { FieldError, RecordFacts, RecordForm, RecordFormActions, DeleteRecord, EntityGrid, usePatternText, useGridQueryState, type GridColumn, type GridCommand, type FieldSize } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { BilingualTextField, bilingualInvalidText } from './BilingualTextField'
import { englishWordingLabel, localizedText } from './bilingual-display'
import { SaveNotice } from './FormField'
import {
  deleteEquipmentType, equipmentTypeBody, equipmentTypeRow, listEquipmentTypes, saveEquipmentType, setEquipmentTypeStatus,
  type EquipmentTypeDraft, type EquipmentTypeRow,
} from './equipment-types-api'
import { AboutNote } from '../components/patterns/AboutNote'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Ekipman tipleri", the tenant's typed equipment type catalog on
// the UX-02 shell, modelled on TrainingTypeWorkspace: grid (search, status filter, sort, paging, New / View / Edit / Delete /
// Deactivate / Export) → record → form. The code is fixed once created. Delete is offered only while no equipment uses the type
// (server canDelete, re-checked); otherwise deactivate with a reason. An empty category is shown as "not recorded".
const copy = localizedCopy('EquipmentTypeWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/equipment-types'
const codePattern = /^[A-Z0-9][A-Z0-9_.-]{0,39}$/

export function equipmentTypeFailureText(c: Copy, error: api.ApiError | null) {
  if (error?.code === 'resource_in_use') return c.inUse
  if (error?.code === 'duplicate_code') return c.duplicateCode
  if (error?.code === 'status_unchanged') return c.statusUnchanged
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
const statusBadge = (c: Copy, r: EquipmentTypeRow) => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{r.status === 'Active' ? c.statusActive : c.statusInactive}</span>

export function EquipmentTypeWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="equipment-types" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <EquipmentTypeList session={session} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newType}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session && <EquipmentTypeForm record={null} csrf={session.csrfToken} onDirty={setDirty}
          onCancel={() => go(base)} onSaved={row => { setDirty(false); go(`${base}/${row.id}`) }}/>}
      </>
      : <EquipmentTypeRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function EquipmentTypeList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listEquipmentTypes(q, signal), [])
  const list = useServerList(query, load)
  const [notice, setNotice] = useListNotice()
  const command = useCommandKey()
  const columns = useMemo<GridColumn<EquipmentTypeRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => localizedText(language, r.name, r.nameEn), sortable: true },
    { key: 'category', header: c.colCategory, value: r => r.category, cell: r => r.category ?? c.categoryUnknown, sortable: true },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true, cell: r => statusBadge(c, r),
      filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Inactive', label: c.statusInactive }] } },
  ], [c, go, language])
  const activate = async (row: EquipmentTypeRow) => {
    if (!session) return
    const body = { status: 'Active' as const, reason: null, expectedVersion: row.version }
    setNotice(null)
    try {
      await setEquipmentTypeStatus(row.id, body, session.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.statusSaved }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: equipmentTypeFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const remove = async (row: EquipmentTypeRow) => {
    if (!session) return
    setNotice(null)
    try {
      await deleteEquipmentType(row.id, row.version, session.csrfToken, command.keyFor(`${row.id}:${row.version}`), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.deleted.replace('{{code}}', row.code) }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: equipmentTypeFailureText(c, failure) })
      // A 409 (in use / stale version) means the row on screen is out of date; refresh canDelete and the version.
      if (failure?.status === 409) list.retry()
    }
  }
  const canCreate = session?.canCreate ?? false
  const commands: GridCommand<EquipmentTypeRow>[] = [
    ...(canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(list.data?.items.some(r => r.canManage) ? [
      { key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly EquipmentTypeRow[]) => rows[0]?.canManage ? null : c.forbidden, run: (rows: readonly EquipmentTypeRow[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const,
        disabledReason: (rows: readonly EquipmentTypeRow[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canDelete ? null : c.inUse,
        confirm: (rows: readonly EquipmentTypeRow[]) => c.deleteConfirm.replace('{{code}}', rows[0] ? `${rows[0].code} · ${rows[0].name}` : ''), run: (rows: readonly EquipmentTypeRow[]) => remove(rows[0]) },
      { key: 'retire', kind: 'retire' as const, selection: 'one' as const, hidden: (row: EquipmentTypeRow) => row.status === 'Inactive',
        disabledReason: (rows: readonly EquipmentTypeRow[]) => rows[0]?.canManage ? null : c.forbidden,
        run: (rows: readonly EquipmentTypeRow[]) => go(`${base}/${rows[0].id}?action=retire`) },
      { key: 'activate', kind: 'activate' as const, hidden: (row: EquipmentTypeRow) => row.status === 'Active',
        disabledReason: (rows: readonly EquipmentTypeRow[]) => rows[0]?.canManage ? null : c.forbidden,
        confirm: (rows: readonly EquipmentTypeRow[]) => c.reactivateConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly EquipmentTypeRow[]) => activate(rows[0]) },
    ] : []),
  ]
  return <>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    <EntityGrid id="equipment-types" label={c.title} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="equipment-types"
      error={list.failed ? equipmentTypeFailureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

type DraftKey = keyof EquipmentTypeDraft
function EquipmentTypeForm({ record, csrf, onDirty, onCancel, onSaved }: {
  record: EquipmentTypeRow | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: EquipmentTypeRow) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const [draft, setDraft] = useState<EquipmentTypeDraft>({ code: record?.code ?? '', name: record?.name ?? '', category: record?.category ?? '', description: record?.description ?? '', nameEn: record?.nameEn ?? '', descriptionEn: record?.descriptionEn ?? '' })
  const [errors, setErrors] = useState<Partial<Record<DraftKey, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const set = (field: DraftKey, value: string) => {
    setDraft(d => ({ ...d, [field]: field === 'code' ? value.toUpperCase() : value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true)
  }
  const submit = async () => {
    const next: typeof errors = {}
    if (!record) {
      if (!draft.code.trim()) next.code = c.required
      else if (!codePattern.test(draft.code.trim())) next.code = c.invalidCode
    }
    if (!draft.name.trim()) next.name = c.required
    setErrors(next)
    if (Object.keys(next).length) return
    const body = equipmentTypeBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveEquipmentType(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fields = apiError?.errors ?? {}
      setErrors(Object.fromEntries(Object.keys(fields).filter(key => key in draft).map(key => [key, key === 'code'
        ? (fields.code?.[0] === 'duplicate_code' ? c.duplicateCode : c.invalidCode) : key === 'nameEn' || key === 'descriptionEn' ? bilingualInvalidText(language) : c.validation])) as typeof errors)
      setFailure(equipmentTypeFailureText(c, apiError))
    } finally { setBusy(false) }
  }
  const described = (name: DraftKey, hint?: boolean) => [hint ? `eqt-${name}-hint` : '', errors[name] ? `eqt-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: DraftKey, label: string, input: ReactNode, hint?: string, size: FieldSize = 'medium', required = false) => <EnterpriseField htmlFor={`eqt-${name}`} label={label} size={size} required={required}>{input}
    {hint && <small id={`eqt-${name}-hint`}>{hint}</small>}
    <FieldError id={`eqt-${name}-error`} message={errors[name]}/>
  </EnterpriseField>
  // The code is fixed once the type exists (the server refuses a code on update); show that before the user types.
  const input = (name: DraftKey, max: number, hint = false) => <input id={`eqt-${name}`} value={draft[name]} maxLength={max} autoComplete="off"
    readOnly={name === 'code' && !!record || undefined} aria-invalid={!!errors[name] || undefined} aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  return <RecordForm columns label={record ? c.editTitle : c.newType}>{failure && <SaveNotice seen={failure}>{failure}</SaveNotice>}
  <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); void submit() }}><div className="form-grid">
    {field('code', c.colCode, input('code', 40, true), record ? c.codeFixed : c.codeHint, 'short', !record)}
    <BilingualTextField label={c.colName} csrf={csrf} language={language} disabled={busy}
      tr={{ id: 'eqt-name', value: draft.name, onChange: v => set('name', v), maxLength: 200, required: true, error: errors.name }}
      en={{ id: 'eqt-nameEn', value: draft.nameEn ?? '', onChange: v => set('nameEn', v), maxLength: 200, error: errors.nameEn }}
      renderError={(id, message) => <FieldError id={id} message={message}/>}/>
    {field('category', c.colCategory, input('category', 100, true), c.categoryHint)}
    <BilingualTextField label={c.colDescription} csrf={csrf} language={language} disabled={busy} multiline size="full"
      tr={{ id: 'eqt-description', value: draft.description, onChange: v => set('description', v), maxLength: 1000, error: errors.description }}
      en={{ id: 'eqt-descriptionEn', value: draft.descriptionEn ?? '', onChange: v => set('descriptionEn', v), maxLength: 1000, error: errors.descriptionEn }}
      renderError={(id, message) => <FieldError id={id} message={message}/>}/>
    </div>
    <RecordFormActions sticky label={record ? c.editTitle : c.newType} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function EquipmentTypeRecord({ id, edit, action, session, go, onDirty }: {
  id: string; edit: boolean; action: string | null; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const load = useCallback((recordId: string, signal: AbortSignal) => equipmentTypeRow(recordId, signal), [])
  const { record, setRecord, reload } = useRecord(id, load)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [confirmReactivate, setConfirmReactivate] = useState(false)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>

  const changeStatus = async (current: EquipmentTypeRow, status: EquipmentTypeRow['status']) => {
    if (status === 'Inactive' && reason.trim().length < 3) { setReasonError(true); return }
    if (!session) return
    const body = { status, reason: status === 'Inactive' ? reason.trim() : null, expectedVersion: current.version }
    setBusy(true); setFailure(null); setNote(null)
    try {
      const updated = await setEquipmentTypeStatus(current.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setRecord({ state: 'ready', data: updated }); setReason(''); onDirty(false); setNote(c.statusSaved)
      if (action === 'retire') history.replaceState(null, '', `${base}/${current.id}`)
    } catch (error) { setFailure(equipmentTypeFailureText(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }

  const remove = async (current: EquipmentTypeRow) => {
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try {
      await deleteEquipmentType(current.id, current.version, session.csrfToken, command.keyFor(`delete:${current.id}:${current.version}`), new AbortController().signal)
      command.done(); onDirty(false); leaveNotice({ tone: 'status', text: c.deleted.replace('{{code}}', current.code) }); go(base)
    } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(equipmentTypeFailureText(c, failed)); setBusy(false)
      if (failed?.status === 409) reload()
    }
  }

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{equipmentTypeFailureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    {back}
    {session && r.canManage ? <EquipmentTypeForm record={r} csrf={session.csrfToken} onDirty={onDirty}
      onCancel={() => go(`${base}/${r.id}`)} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}/> : <p role="alert">{c.forbidden}</p>}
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
      <Button size="sm" disabled={busy} onClick={() => { setConfirmReactivate(false); void changeStatus(r, 'Active') }}>{pt('entity.confirm')}</Button>
      <Button size="sm" variant="outline" disabled={busy} onClick={() => setConfirmReactivate(false)}>{pt('entity.cancel')}</Button>
    </div>}
    <section aria-label={c.detailsTitle}><RecordFacts groups={[{ title: c.detailsTitle, items: [
      { key: 'colCode', label: c.colCode, value: r.code },
      { key: 'colName', label: c.colName, value: r.name },
      ...(r.nameEn ? [{ key: 'nameEn', label: englishWordingLabel(language, c.colName), value: r.nameEn }] : []),
      { key: 'colCategory', label: c.colCategory, value: r.category ?? c.categoryUnknown },
      { key: 'colDescription', label: c.colDescription, value: r.description ?? '—', size: 'full' as const },
      ...(r.descriptionEn ? [{ key: 'descriptionEn', label: englishWordingLabel(language, c.colDescription), value: r.descriptionEn, size: 'full' as const }] : []),
      ...(r.status === 'Inactive' && r.statusReason ? [{ key: 'reason', label: c.reason, value: r.statusReason, size: 'full' as const }] : [])] }]}>
      {r.canManage && !r.canDelete && <p className="vessel-registry__hint">{c.inUse}</p>}
      <AboutNote><p>{c.boundary}</p></AboutNote>
    </RecordFacts></section>
    {r.canManage && r.status === 'Active' && action === 'retire' && <section className="vessel-registry__section" aria-labelledby="eqt-deactivate">
      <h2 id="eqt-deactivate">{c.deactivate}</h2>
      <p>{c.deactivateHint}</p>
      <div className="form-sheet"><div className="form-grid"><EnterpriseField htmlFor="eqt-reason" size="full" required label={c.reason}>
        <textarea id="eqt-reason" rows={3} value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'eqt-reason-error' : undefined}
          onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
        {reasonError && <span role="alert"><FieldError id="eqt-reason-error" message={c.reasonRequired}/></span>}</EnterpriseField></div>
      <RecordFormActions label={c.deactivate} start={<Button variant="outline" disabled={busy} onClick={() => go(`${base}/${r.id}`)}>{pt('entity.cancel')}</Button>}
        submit={<Button variant="destructive" disabled={busy} onClick={() => void changeStatus(r, 'Inactive')}>{c.deactivate}</Button>}/></div>
    </section>}
  </>
}
