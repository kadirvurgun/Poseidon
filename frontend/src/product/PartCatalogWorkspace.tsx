import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { formatDay } from '../lib/datetime'
import { FieldError, FormActionBar, RecordFacts, RecordForm, RecordFormActions, DeleteRecord, EntityGrid, usePatternText, useGridQueryState, type GridColumn, type GridCommand, type FieldSize } from '../components/patterns'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { SaveNotice } from './FormField'
import { BilingualTextField, bilingualInvalidText } from './BilingualTextField'
import { englishWordingLabel, localizedText } from './bilingual-display'
import { EquipmentTypeSelect, equipmentTypeSelectCopy, useEquipmentTypeOptions } from './EquipmentTypeSelect'
import type { EquipmentTypeRow } from './equipment-types-api'
import { deletePart, listParts, partBody, partRow, savePart, setPartStatus, type PartDraft, type PartRow } from './part-catalog-api'
import { AboutNote } from '../components/patterns/AboutNote'

// MD-04 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Parça kataloğu", the tenant's part master data on the
// UX-02 shell, modelled on MD-02 ClassificationWorkspace: grid (search, status filter, sort, paging, New / View / Edit / Delete /
// Deactivate / Export) → record → form. Delete is offered only while nothing uses the part (server canDelete, re-checked);
// otherwise deactivate with a reason. Every command carries CSRF, an Idempotency-Key kept per payload and the record version.
// MD-03/MD-04: the equipment type is chosen from the tenant catalog (EquipmentTypeSelect, as on the equipment form); free text from
// before the catalog is shown as "review required" until a person chooses a type, never as a type.
const copy = localizedCopy('PartCatalogWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/part-catalog'
const codePattern = /^[A-Z0-9][A-Z0-9_.-]{0,39}$/

export function partFailureText(c: Copy, error: api.ApiError | null) {
  if (error?.code === 'resource_in_use') return c.inUse
  if (error?.code === 'duplicate_code') return c.duplicateCode
  if (error?.code === 'status_unchanged') return c.statusUnchanged
  if (error?.code === 'equipment_type_inactive') return c.equipmentTypeInactive
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
// The type text, with a warning badge while it is unlinked free text (review required); none recorded is "—", never "not applicable".
function PartEquipmentType({ row }: { row: PartRow }) {
  const [language] = useAppLanguage()
  return <>{row.equipmentType ?? '—'}{row.equipmentTypeLinkState === 'ReviewRequired' &&
    <> <Badge tone="warning" data-equipment-type="review">{equipmentTypeSelectCopy[language].reviewRequiredShort}</Badge></>}</>
}
const statusBadge = (c: Copy, r: PartRow) => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{r.status === 'Active' ? c.statusActive : c.statusInactive}</span>

export function PartCatalogWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="part-catalog" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <PartList session={session} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newPart}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session && <PartForm record={null} csrf={session.csrfToken} onDirty={setDirty}
          onCancel={() => go(base)} onSaved={row => { setDirty(false); go(`${base}/${row.id}`) }}/>}
      </>
      : <PartRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function PartList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listParts(q, signal), [])
  const list = useServerList(query, load)
  const [notice, setNotice] = useListNotice()
  const command = useCommandKey()
  const columns = useMemo<GridColumn<PartRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => localizedText(language, r.name, r.nameEn), sortable: true },
    { key: 'maker', header: c.colMaker, value: r => r.maker, cell: r => r.maker ?? '—', sortable: true },
    { key: 'makerPartNumber', header: c.colMakerPartNumber, value: r => r.makerPartNumber, cell: r => r.makerPartNumber ?? '—', sortable: true },
    { key: 'unit', header: c.colUnit, value: r => r.unit, sortable: true },
    { key: 'equipmentType', header: c.colEquipmentType, defaultHidden: false /* review-required free text stays in sight */, value: r => r.equipmentType, cell: r => <PartEquipmentType row={r}/> },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true, cell: r => statusBadge(c, r),
      filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Inactive', label: c.statusInactive }] } },
  ], [c, go, language])
  const activate = async (row: PartRow) => {
    if (!session) return
    const body = { status: 'Active' as const, reason: null, expectedVersion: row.version }
    setNotice(null)
    try {
      await setPartStatus(row.id, body, session.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.statusSaved }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: partFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const remove = async (row: PartRow) => {
    if (!session) return
    setNotice(null)
    try {
      await deletePart(row.id, row.version, session.csrfToken, command.keyFor(`${row.id}:${row.version}`), new AbortController().signal)
      command.done(); setNotice({ tone: 'status', text: c.deleted.replace('{{code}}', row.code) }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: partFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const canCreate = session?.canCreate ?? false
  const commands: GridCommand<PartRow>[] = [
    ...(canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(list.data?.items.some(r => r.canManage) ? [
      { key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly PartRow[]) => rows[0]?.canManage ? null : c.forbidden, run: (rows: readonly PartRow[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const,
        disabledReason: (rows: readonly PartRow[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canDelete ? null : c.inUse,
        confirm: (rows: readonly PartRow[]) => c.deleteConfirm.replace('{{code}}', rows[0] ? `${rows[0].code} · ${rows[0].name}` : ''), run: (rows: readonly PartRow[]) => remove(rows[0]) },
      { key: 'retire', kind: 'retire' as const, selection: 'one' as const, hidden: (row: PartRow) => row.status === 'Inactive',
        disabledReason: (rows: readonly PartRow[]) => rows[0]?.canManage ? null : c.forbidden,
        run: (rows: readonly PartRow[]) => go(`${base}/${rows[0].id}?action=retire`) },
      { key: 'activate', kind: 'activate' as const, hidden: (row: PartRow) => row.status === 'Active',
        disabledReason: (rows: readonly PartRow[]) => rows[0]?.canManage ? null : c.forbidden,
        confirm: (rows: readonly PartRow[]) => c.reactivateConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly PartRow[]) => activate(rows[0]) },
    ] : []),
  ]
  return <>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    <EntityGrid id="part-catalog" label={c.title} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="part-catalog"
      error={list.failed ? partFailureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

type DraftKey = keyof PartDraft
function PartForm({ record, csrf, onDirty, onCancel, onSaved }: {
  record: PartRow | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: PartRow) => void
}) {
  const [language] = useAppLanguage(), c = copy[language]
  const [draft, setDraft] = useState<PartDraft>({ code: record?.code ?? '', name: record?.name ?? '', maker: record?.maker ?? '', makerPartNumber: record?.makerPartNumber ?? '',
    unit: record?.unit ?? '', equipmentType: record?.equipmentType ?? '', equipmentTypeId: record?.equipmentTypeId ?? null, notes: record?.notes ?? '', nameEn: record?.nameEn ?? '', notesEn: record?.notesEn ?? '' })
  const equipmentTypes = useEquipmentTypeOptions()
  const [errors, setErrors] = useState<Partial<Record<DraftKey, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  // Choosing a type stores its name; clearing the choice restores the record's original free text when it was unlinked (the
  // review-required evidence is not lost) and otherwise leaves no type.
  const changeType = (type: EquipmentTypeRow | null) => {
    const original = record && !record.equipmentTypeId ? record.equipmentType ?? '' : ''
    setDraft(d => ({ ...d, equipmentTypeId: type?.id ?? null, equipmentType: type ? type.name : original }))
    setErrors(e => ({ ...e, equipmentType: undefined, equipmentTypeId: undefined })); onDirty(true)
  }
  const set = (field: Exclude<DraftKey, 'equipmentTypeId'>, value: string) => {
    setDraft(d => ({ ...d, [field]: field === 'code' ? value.toUpperCase() : value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true)
  }
  const submit = async () => {
    const next: typeof errors = {}
    if (!draft.code.trim()) next.code = c.required
    else if (!codePattern.test(draft.code.trim())) next.code = c.invalidCode
    if (!draft.name.trim()) next.name = c.required
    if (!draft.unit.trim()) next.unit = c.required
    setErrors(next)
    if (Object.keys(next).length) return
    const body = partBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await savePart(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fields = apiError?.errors ?? {}
      setErrors(Object.fromEntries(Object.keys(fields).map(key => [key, key === 'code' ? (fields.code?.[0] === 'duplicate_code' ? c.duplicateCode : c.invalidCode)
        : key === 'equipmentTypeId' && apiError?.code === 'equipment_type_inactive' ? c.equipmentTypeInactive
        : key === 'nameEn' || key === 'notesEn' ? bilingualInvalidText(language) : c.validation])) as typeof errors)
      setFailure(partFailureText(c, apiError))
    } finally { setBusy(false) }
  }
  const described = (name: DraftKey, hint?: boolean) => [hint ? `pc-${name}-hint` : '', errors[name] ? `pc-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: DraftKey, label: string, input: ReactNode, hint?: string, size: FieldSize = 'medium', required = false) => <EnterpriseField htmlFor={`pc-${name}`} label={label} size={size} required={required}>{input}
    {hint && <small id={`pc-${name}-hint`}>{hint}</small>}
    <FieldError id={`pc-${name}-error`} message={errors[name]}/>
  </EnterpriseField>
  const input = (name: Exclude<DraftKey, 'equipmentTypeId'>, max: number, hint = false) => <input id={`pc-${name}`} value={draft[name]} maxLength={max} autoComplete="off"
    aria-invalid={!!errors[name] || undefined} aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  return <RecordForm columns label={record ? c.editTitle : c.newPart}>{failure && <SaveNotice seen={failure}>{failure}</SaveNotice>}
  <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); void submit() }}><div className="form-grid">
    {field('code', c.colCode, input('code', 40, true), c.codeHint, 'short', true)}
    <BilingualTextField label={c.colName} csrf={csrf} language={language} disabled={busy}
      tr={{ id: 'pc-name', value: draft.name, onChange: v => set('name', v), maxLength: 200, required: true, error: errors.name }}
      en={{ id: 'pc-nameEn', value: draft.nameEn ?? '', onChange: v => set('nameEn', v), maxLength: 200, error: errors.nameEn }}
      renderError={(id, message) => <FieldError id={id} message={message}/>}/>
    {field('maker', c.colMaker, input('maker', 120))}
    {field('makerPartNumber', c.colMakerPartNumber, input('makerPartNumber', 80))}
    {field('unit', c.colUnit, input('unit', 16, true), c.unitHint, 'short', true)}
    <div>
      <EquipmentTypeSelect id="pc-equipmentTypeId" value={draft.equipmentTypeId} currentId={record?.equipmentTypeId ?? null}
        recordedText={draft.equipmentType.trim() || null} options={equipmentTypes} disabled={busy} onChange={changeType}/>
      <FieldError id="pc-equipmentTypeId-error" message={errors.equipmentTypeId ?? errors.equipmentType}/>
    </div>
    <BilingualTextField label={c.colNotes} csrf={csrf} language={language} disabled={busy} multiline size="full"
      tr={{ id: 'pc-notes', value: draft.notes, onChange: v => set('notes', v), maxLength: 1000, error: errors.notes }}
      en={{ id: 'pc-notesEn', value: draft.notesEn ?? '', onChange: v => set('notesEn', v), maxLength: 1000, error: errors.notesEn }}
      renderError={(id, message) => <FieldError id={id} message={message}/>}/>
    </div>
    {/* PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window (a direct child of the form). */}
    <FormActionBar language={language} label={record ? c.editTitle : c.newPart} onCancel={onCancel} busy={busy}/>
  </form></RecordForm>
}

function PartRecord({ id, edit, action, session, go, onDirty }: {
  id: string; edit: boolean; action: string | null; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const load = useCallback((recordId: string, signal: AbortSignal) => partRow(recordId, signal), [])
  const { record, setRecord, reload } = useRecord(id, load)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [confirmReactivate, setConfirmReactivate] = useState(false)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>

  const changeStatus = async (current: PartRow, status: PartRow['status']) => {
    if (status === 'Inactive' && reason.trim().length < 3) { setReasonError(true); return }
    if (!session) return
    const body = { status, reason: status === 'Inactive' ? reason.trim() : null, expectedVersion: current.version }
    setBusy(true); setFailure(null); setNote(null)
    try {
      const updated = await setPartStatus(current.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setRecord({ state: 'ready', data: updated }); setReason(''); onDirty(false); setNote(c.statusSaved)
      if (action === 'retire') history.replaceState(null, '', `${base}/${current.id}`)
    } catch (error) { setFailure(partFailureText(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }

  const remove = async (current: PartRow) => {
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try {
      await deletePart(current.id, current.version, session.csrfToken, command.keyFor(`delete:${current.id}:${current.version}`), new AbortController().signal)
      command.done(); onDirty(false); leaveNotice({ tone: 'status', text: c.deleted.replace('{{code}}', current.code) }); go(base)
    } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(partFailureText(c, failed)); setBusy(false)
      if (failed?.status === 409) reload()
    }
  }

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{partFailureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    {back}
    {session && r.canManage ? <PartForm record={r} csrf={session.csrfToken} onDirty={onDirty}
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
      { key: 'colMaker', label: c.colMaker, value: r.maker ?? '—' },
      { key: 'colMakerPartNumber', label: c.colMakerPartNumber, value: r.makerPartNumber ?? '—' },
      { key: 'colUnit', label: c.colUnit, value: r.unit },
      { key: 'colEquipmentType', label: c.colEquipmentType, value: <PartEquipmentType row={r}/> },
      { key: 'colNotes', label: c.colNotes, value: r.notes ?? '—', size: 'full' as const },
      ...(r.notesEn ? [{ key: 'notesEn', label: englishWordingLabel(language, c.colNotes), value: r.notesEn, size: 'full' as const }] : []),
      ...(r.status === 'Inactive' && r.statusReason ? [{ key: 'reason', label: c.reason, value: r.statusReason, size: 'full' as const }] : [])] }]}>
      <AboutNote><p>{c.boundary}</p></AboutNote>
      {r.canManage && !r.canDelete && <p className="vessel-registry__hint">{c.inUse}</p>}
    </RecordFacts></section>
    {r.canManage && r.status === 'Active' && action === 'retire' && <section className="vessel-registry__section" aria-labelledby="pc-deactivate">
      <h2 id="pc-deactivate">{c.deactivate}</h2>
      <p>{c.deactivateHint}</p>
      <div className="form-sheet"><div className="form-grid"><EnterpriseField htmlFor="pc-reason" size="full" required label={c.reason}>
        <textarea id="pc-reason" rows={3} value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'pc-reason-error' : undefined}
          onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
        {reasonError && <span role="alert"><FieldError id="pc-reason-error" message={c.reasonRequired}/></span>}</EnterpriseField></div>
      <RecordFormActions label={c.deactivate} start={<Button variant="outline" disabled={busy} onClick={() => go(`${base}/${r.id}`)}>{pt('entity.cancel')}</Button>}
        submit={<Button variant="destructive" disabled={busy} onClick={() => void changeStatus(r, 'Inactive')}>{c.deactivate}</Button>}/></div>
    </section>}
  </>
}
