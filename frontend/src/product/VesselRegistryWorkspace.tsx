import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { seedText } from '../lib/seed-text'
import { formatDay } from '../lib/datetime'
import { defaultGridQuery, DeleteRecord, EntityGrid, RecordFacts, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import * as api from './api'
import { DirectoryEditor, type DirectoryExtra } from './DirectoryEditor'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { VesselIdentityHistorySection } from './VesselIdentityHistorySection'
import { ReadinessChangePanel, WaitingBadge } from './ReadinessChangePanel'
import { listClassification, type ClassificationResource, type ClassificationRow } from './classification-api'
import { deleteVessel, listRegistry, particularsDraft, readParticulars, registryRow, setRegistryParticulars, setVesselClassification, setVesselStatus,
  type ParticularsDraft, type ParticularsField, type RegistryRef, type RegistryRow } from './vessel-registry-api'

// MD-01 (docs/analysis/product-ux-gap-20261211.md): "Tanımlamalar › Gemiler ve römorkörler".
// The customer defines its own fleet here: the page opens on the fleet-wide grid (search, column filters, sort, paging,
// New / View / Edit / Retire / Export), a row opens the definition record. The registry particulars (IMO number with check
// digit, MMSI, call sign, tonnages, build year, port of registry, tug bollard pull) are the company's declared master data on
// the definition; the regulatory profile keeps the particulars applicability uses, with their source and verification state,
// and a disagreement between the two IMO numbers is shown, never silently reconciled. Every command is re-checked by the
// server; a vessel that any record names is retired, never deleted (only one entered by mistake can be deleted). The page frame and address rule are the UX-02 shell.
const registryCopy = localizedCopy('VesselRegistryWorkspace_tsx_copy')
const base = '/app/vessel-registry'
// MD-02 field codes of POST /vessels/{id}/classification (FleetClassificationPolicy): say what is wrong with the choice.
export const classificationFailure = (c: typeof registryCopy['tr'], error: api.ApiError | null) => {
  if (error?.status !== 400) return failureText(c, error)
  const codes = Object.values(error.errors ?? {}).flat()
  return codes.includes('kind_mismatch') ? c.classKindMismatch : codes.includes('retired') ? c.classRetired : codes.includes('unknown_reference') ? c.classUnknown : c.classInvalid
}
const failureText = (c: typeof registryCopy['tr'], error: api.ApiError | null) =>
  ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]

const commandFailure = (c: typeof registryCopy['tr'], inUse: string, error: api.ApiError | null) => error?.code === 'resource_in_use' ? inUse : failureText(c, error)

export function VesselRegistryWorkspace() {
  const [language] = useAppLanguage()
  const c = registryCopy[language]
  const title = localizedText(language, 'pairs.m_d3f1000000000001')
  return <EntityWorkspace base={base} title={title} testId="vessel-registry" className="vessel-registry-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={title} description={<span>{c.intro}</span>}/>
        <RegistryList session={session} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newTitle}/>
        <BackLink go={go}/>
        {session && <DirectoryEditor target={{ resource: 'vessels' }} language={language} csrf={session.csrfToken} onDirty={setDirty} onSaving={() => {}}
          onCancel={() => { setDirty(false); go(base) }} onReload={() => go(base)} onSaved={record => { setDirty(false); go(`${base}/${record.id}`) }}/>}
      </>
      : <RegistryRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} retire={route.action === 'retire'} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

/**
 * MD-02 options: every fleet group and vessel type of the tenant (every status), read page by page in code order, for filters and
 * assignment. QA B6 (13.12.2026): no silent cut at 100 rows; a failed read is reported (the server still decides on save).
 */
export const classificationOptionPageLimit = 20
export async function loadAllClassification(resource: ClassificationResource, signal: AbortSignal): Promise<readonly ClassificationRow[]> {
  const rows: ClassificationRow[] = []
  for (let page = 1; page <= classificationOptionPageLimit; page++) {
    const result = await listClassification(resource, { ...defaultGridQuery, sort: 'code', pageSize: 100, page }, signal)
    rows.push(...result.items)
    if (result.items.length === 0 || rows.length >= result.total) break
  }
  return rows
}
function useClassificationOptions(resource: ClassificationResource) {
  const [state, setState] = useState<{ rows: readonly ClassificationRow[]; failed: boolean }>({ rows: [], failed: false })
  useEffect(() => {
    const controller = new AbortController()
    loadAllClassification(resource, controller.signal)
      .then(rows => { if (!controller.signal.aborted) setState({ rows, failed: false }) })
      .catch(() => { if (!controller.signal.aborted) setState({ rows: [], failed: true }) })
    return () => controller.abort()
  }, [resource])
  return state
}
const refLabel = (c: typeof registryCopy['tr'], ref: RegistryRef | null) => ref ? `${ref.code} · ${ref.name}${ref.status === 'Retired' ? ` (${c.statusRetired})` : ''}` : '—'

function BackLink({ go }: { go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language]
  return <EntityBackLink href={base} label={c.backToList} go={go}/>
}

function RegistryList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language], pt = usePatternText(language)
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const list = useServerList(query, listRegistry)
  const [notice, setNotice] = useListNotice(), command = useCommandKey()
  const send = async (done: string, run: () => Promise<unknown>) => {
    setNotice(null)
    try { await run(); command.done(); setNotice({ tone: 'status', text: done }); list.retry() }
    catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: commandFailure(c, pt('entity.inUse'), failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const groups = useClassificationOptions('fleet-groups').rows, types = useClassificationOptions('vessel-types').rows
  const kindLabel = useCallback((kind: RegistryRow['kind']) => kind === 'Ship' ? c.kindShip : c.kindTug, [c])
  const statusLabel = useCallback((status: RegistryRow['status']) => status === 'Active' ? c.statusActive : c.statusRetired, [c])
  const particular = useCallback((row: RegistryRow, value: string | number | null) => row.particularsWithheld ? c.withheld : value ?? '—', [c])
  const columns = useMemo<GridColumn<RegistryRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => r.name, sortable: true },
    { key: 'kind', header: c.colKind, value: r => r.kind, cell: r => kindLabel(r.kind), sortable: true,
      filter: { kind: 'select', options: [{ value: 'Ship', label: c.kindShip }, { value: 'Tug', label: c.kindTug }] } },
    { key: 'company', header: c.colCompany, value: r => r.companyName || r.companyCode, sortable: true },
    // MD-01 registry particulars (recorded on the definition; readable with the row).
    { key: 'imoNumber', header: c.colImo, value: r => r.registryParticulars.imoNumber, cell: r => r.registryParticulars.imoNumber ?? '—', sortable: true },
    { key: 'mmsi', header: c.colMmsi, value: r => r.registryParticulars.mmsi, cell: r => r.registryParticulars.mmsi ?? '—', sortable: true },
    { key: 'callSign', header: c.colCallSign, value: r => r.registryParticulars.callSign, cell: r => r.registryParticulars.callSign ?? '—', sortable: true },
    { key: 'flag', header: c.colFlag, value: r => r.flag, cell: r => particular(r, r.flag), sortable: true },
    { key: 'shipType', header: c.colType, value: r => seedText(r.shipType), cell: r => particular(r, seedText(r.shipType)), sortable: true },
    { key: 'gt', header: c.colGt, value: r => r.grossTonnage, cell: r => particular(r, r.grossTonnage), sortable: true, align: 'end' },
    { key: 'fleetGroup', header: c.colFleetGroup, value: r => r.fleetGroup?.code ?? null, cell: r => refLabel(c, r.fleetGroup), sortable: true,
      filter: { kind: 'select', options: [{ value: 'none', label: c.unassigned }, ...groups.map(g => ({ value: g.id, label: `${g.code} · ${g.name}` }))] } },
    { key: 'vesselType', header: c.colVesselType, value: r => r.vesselType?.code ?? null, cell: r => <>{refLabel(c, r.vesselType)}{r.typeWaiting && <> <WaitingBadge/></>}</>, sortable: true,
      filter: { kind: 'select', options: [{ value: 'none', label: c.unassigned }, ...types.map(t => ({ value: t.id, label: `${t.code} · ${t.name}` }))] } },
    { key: 'status', header: c.colStatus, value: r => r.status, cell: r => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{statusLabel(r.status)}</span>,
      sortable: true, filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Retired', label: c.statusRetired }] } },
  ], [c, go, kindLabel, statusLabel, particular, groups, types])
  const commands: GridCommand<RegistryRow>[] = [
    ...(session?.canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    { key: 'edit', kind: 'edit', disabledReason: rows => rows[0]?.canEdit ? null : c.forbidden, run: rows => go(`${base}/${rows[0].id}/edit`) },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: row => row.status === 'Retired', disabledReason: rows => rows[0]?.canManage ? null : c.forbidden,
      run: rows => go(`${base}/${rows[0].id}?action=retire`) },
    { key: 'activate', kind: 'activate', hidden: row => row.status === 'Active', disabledReason: rows => rows[0]?.canManage ? null : c.forbidden,
      confirm: rows => c.reactivateConfirm.replace('{{name}}', rows[0]?.name ?? ''),
      run: async rows => { const row = rows[0], body = { status: 'Active' as const, reason: null, expectedVersion: row.version }
        if (session) await send(c.statusSaved, () => setVesselStatus(row.id, body, session.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)) } },
    { key: 'delete', kind: 'delete', selection: 'one', disabledReason: rows => rows[0]?.canManage ? null : c.forbidden,
      confirm: rows => pt('entity.deleteConfirm', { name: `${rows[0]?.code} · ${rows[0]?.name}` }),
      run: async rows => { const row = rows[0]
        if (session) await send(pt('entity.deleted', { name: row.code }), () => deleteVessel(row.id, row.version, session.csrfToken, command.keyFor(`delete:${row.id}:${row.version}`), new AbortController().signal)) } },
  ]
  const data = list.data
  return <>{notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}<EntityGrid id="vessel-registry" label={c.listLabel} mode="server" columns={columns} rows={data?.items ?? []} total={data?.total ?? 0}
    rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
    onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="gemiler-romorkorler"
    error={list.failed ? failureText(c, list.error) : null} onRetry={list.retry}
    emptyText={c.empty} language={language}/></>
}

function RegistryRecord({ id, edit, retire, session, go, onDirty }: { id: string; edit: boolean; retire: boolean; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language], pt = usePatternText(language)
  const { record: row, setRecord: setRow, reload } = useRecord(id, registryRow)
  const loadVessel = useCallback((vesselId: string, signal: AbortSignal) => edit ? api.vessel(vesselId, signal) : Promise.resolve(null), [edit])
  const { record: vesselLoad, setRecord: setVesselLoad } = useRecord(id, loadVessel)
  // QA 13.12.2026: the edit page has two forms on one vessel row. Each keeps its own dirty flag so saving one never clears the
  // other's leave guard, and a particulars save refreshes the directory editor's version (xmin) without resetting its fields.
  const dirtyParts = useRef({ directory: false, particulars: false, identity: false })
  const directoryDirty = useCallback((dirty: boolean) => {
    dirtyParts.current.directory = dirty; onDirty(dirty || dirtyParts.current.particulars)
  }, [onDirty])
  const particularsDirty = useCallback((dirty: boolean) => {
    dirtyParts.current.particulars = dirty; onDirty(dirty || dirtyParts.current.directory)
  }, [onDirty])
  // QA RAD-006 #5: the identity history draft keeps its own part, so saving another section never clears its leave guard.
  const identityDirty = useCallback((dirty: boolean) => {
    dirtyParts.current.identity = dirty; onDirty(dirty || dirtyParts.current.directory || dirtyParts.current.particulars)
  }, [onDirty])
  const otherDirty = useCallback((dirty: boolean) => onDirty(dirty || dirtyParts.current.identity), [onDirty])
  const refreshVessel = () => {
    if (!edit) return
    api.vessel(id, new AbortController().signal).then(fresh => { if (fresh) setVesselLoad({ state: 'ready', data: fresh }) })
      .catch(() => { /* the directory save then reports version_conflict with its reload action */ })
  }
  const vessel = vesselLoad.state === 'ready' ? vesselLoad.data : null
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [statusBusy, setStatusBusy] = useState(false)
  const [statusNote, setStatusNote] = useState<string | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)
  const [confirmReactivate, setConfirmReactivate] = useState(false)
  const command = useCommandKey()

  const changeStatus = async (current: RegistryRow, status: RegistryRow['status']) => {
    if (status === 'Retired' && !reason.trim()) { setReasonError(true); return }
    if (!session) return
    const body = { status, reason: status === 'Retired' ? reason.trim() : null, expectedVersion: current.version }
    const payload = JSON.stringify(body)
    setStatusBusy(true); setStatusError(null); setStatusNote(null)
    try {
      const updated = await setVesselStatus(current.id, body, session.csrfToken, command.keyFor(payload), new AbortController().signal)
      command.done()
      setRow({ state: 'ready', data: updated }); setReason(''); onDirty(false); setStatusNote(c.statusSaved)
      if (retire) history.replaceState(null, '', `${base}/${current.id}`)
    } catch (error) {
      setStatusError(failureText(c, error instanceof api.ApiError ? error : null))
    } finally { setStatusBusy(false) }
  }

  const remove = async (current: RegistryRow) => {
    if (!session) return
    setStatusBusy(true); setStatusError(null); setStatusNote(null)
    try {
      await deleteVessel(current.id, current.version, session.csrfToken, command.keyFor(`delete:${current.id}:${current.version}`), new AbortController().signal)
      command.done(); onDirty(false); leaveNotice({ tone: 'status', text: pt('entity.deleted', { name: current.code }) }); go(base)
    } catch (error) { setStatusError(commandFailure(c, pt('entity.inUse'), error instanceof api.ApiError ? error : null)); setStatusBusy(false) }
  }

  if (row.state === 'loading') return <><BackLink go={go}/><p role="status">…</p></>
  if (row.state === 'error') return <><BackLink go={go}/><div role="alert"><p>{failureText(c, row.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = row.data
  if (vesselLoad.state === 'error') return <><BackLink go={go}/><p role="alert">{failureText(c, vesselLoad.error)}</p></>
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    <BackLink go={go}/>
    {/* PO6-D: one form, one Save for the general fields and the registry particulars (sent one after the other, each with the record version). */}
    {session && vessel ? <VesselEditForm row={r} vessel={vessel} session={session} language={language} onDirectoryDirty={directoryDirty} onParticularsDirty={particularsDirty}
      onCancel={() => { onDirty(false); go(`${base}/${r.id}`) }} onReload={() => { reload(); refreshVessel() }} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}
      onParticularsSaved={updated => { setRow({ state: 'ready', data: updated }); refreshVessel() }}/> : <p role="status">…</p>}
  </>
  const fact = (label: string, value: string | number | null) => ({ label, value: r.particularsWithheld && label !== c.colCode ? c.withheld : value ?? '—' })
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${r.code} · ${r.name}`} description={<span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>
      {r.status === 'Active' ? c.statusActive : c.statusRetired}{r.statusChangedAt ? ' · ' + c.statusSince.replace('{{date}}', formatDay(r.statusChangedAt, { locale: language })) : ''}</span>}
      actions={<>
        {r.canEdit && <Button variant="outline" onClick={() => go(`${base}/${r.id}/edit`)}>{pt('entity.command.edit')}</Button>}
        {r.canManage && r.status === 'Active' && !retire && <Button variant="outline" disabled={statusBusy} onClick={() => go(`${base}/${r.id}?action=retire`)}>{pt('entity.command.retire')}</Button>}
        {r.canManage && r.status === 'Retired' && <Button variant="outline" disabled={statusBusy} onClick={() => setConfirmReactivate(true)}>{c.reactivate}</Button>}
        {r.canManage && <DeleteRecord confirm={pt('entity.deleteConfirm', { name: `${r.code} · ${r.name}` })} blocked={null} busy={statusBusy} onDelete={() => void remove(r)} language={language}/>}
      </>}/>
    <BackLink go={go}/>
    {statusNote && <p role="status">{statusNote}</p>}
    {statusError && <p role="alert">{statusError}</p>}
    {confirmReactivate && r.status === 'Retired' && <div className="entity-grid__confirm" role="alertdialog" aria-label={c.reactivate}>
      <p>{c.reactivateConfirm.replace('{{name}}', r.name)}</p>
      <Button size="sm" disabled={statusBusy} onClick={() => { setConfirmReactivate(false); void changeStatus(r, 'Active') }}>{pt('entity.confirm')}</Button>
      <Button size="sm" variant="outline" disabled={statusBusy} onClick={() => setConfirmReactivate(false)}>{c.cancel}</Button>
    </div>}
    <section className="vessel-registry__section record-plain" aria-labelledby="vr-definition">
      <h2 id="vr-definition">{c.detailsTitle}</h2>
      <RecordFacts groups={[{ items: [{ label: c.colCode, value: r.code }, { label: c.colName, value: r.name }, { label: c.colKind, value: r.kind === 'Ship' ? c.kindShip : c.kindTug },
        { label: c.colCompany, value: r.companyName || r.companyCode }, ...r.status === 'Retired' && r.statusReason ? [{ label: c.retireReason, value: r.statusReason, size: 'full' as const }] : []] }]}/>
    </section>
    <RegistryParticularsView row={r} go={go}/>
    <VesselIdentityHistorySection vesselId={r.id} session={session} onDirty={identityDirty}/>
    <ReadinessChangePanel vessel={r.id} kind="VESSEL_TYPE" id={r.id} version={r.version}/>
    <ClassificationSection row={r} session={session} onSaved={updated => setRow({ state: 'ready', data: updated })} onDirty={otherDirty}/>
    <section className="vessel-registry__section record-plain" aria-labelledby="vr-particulars">
      <h2 id="vr-particulars">{c.particularsTitle}</h2>
      <RecordFacts groups={[{ items: [fact(c.colImo, r.imo), fact(c.colFlag, r.flag), fact(c.colType, seedText(r.shipType)), fact(c.colClass, r.classSociety), fact(c.colGt, r.grossTonnage)] }]}/>
      <p className="vessel-registry__hint">{c.profileHint}</p>
      <p className="entity-workspace__link"><a href={`/app/fleet/${r.id}/profile`} onClick={e => { e.preventDefault(); go(`/app/fleet/${r.id}/profile`) }}>{c.profileLink}</a></p>
    </section>
    {r.canManage && r.status === 'Active' && retire && <section className="vessel-registry__section" aria-labelledby="vr-retire">
      <h2 id="vr-retire">{c.retireTitle}</h2>
      <p>{c.retireHint}</p>
      <label htmlFor="vr-reason">{c.retireReason}</label>
      <textarea id="vr-reason" value={reason} maxLength={500} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'vr-reason-error' : undefined}
        onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
      {reasonError && <p id="vr-reason-error" role="alert">{c.reasonRequired}</p>}
      <div className="vessel-registry__actions">
        <Button variant="destructive" disabled={statusBusy} onClick={() => void changeStatus(r, 'Retired')}>{c.retireTitle}</Button>
        <Button variant="outline" disabled={statusBusy} onClick={() => { onDirty(false); go(`${base}/${r.id}`) }}>{c.cancel}</Button>
      </div>
    </section>}
  </>
}

/** MD-02: the vessel's fleet group and vessel type. Only active records of the vessel's kind are offered; a retired one it already carries stays listed. */
function ClassificationSection({ row, session, onSaved, onDirty }: { row: RegistryRow; session: api.Session | null; onSaved: (row: RegistryRow) => void; onDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language]
  const groupState = useClassificationOptions('fleet-groups'), typeState = useClassificationOptions('vessel-types')
  const groups = groupState.rows, types = typeState.rows
  const [group, setGroup] = useState(row.fleetGroup?.id ?? '')
  const [type, setType] = useState(row.vesselType?.id ?? '')
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const groupOptions = groups.filter(g => g.status === 'Active' || g.id === row.fleetGroup?.id)
  const typeOptions = types.filter(t => t.kind === row.kind && (t.status === 'Active' || t.id === row.vesselType?.id))
  const changed = group !== (row.fleetGroup?.id ?? '') || type !== (row.vesselType?.id ?? '')
  const save = async () => {
    if (!session) return
    const body = { fleetGroupId: group || null, vesselTypeId: type || null, expectedVersion: row.version }
    setBusy(true); setNote(null); setFailure(null)
    try {
      const updated = await setVesselClassification(row.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(updated); setNote(c.classificationSaved)
    } catch (error) { setFailure(classificationFailure(c, error instanceof api.ApiError ? error : null)) } finally { setBusy(false) }
  }
  return <section className="vessel-registry__section" aria-labelledby="vr-classification">
    <h2 id="vr-classification">{c.classificationTitle}</h2>
    {!row.canManage ? <dl className="vessel-registry__facts">
        <div><dt>{c.colFleetGroup}</dt><dd>{refLabel(c, row.fleetGroup)}</dd></div>
        <div><dt>{c.colVesselType}</dt><dd>{refLabel(c, row.vesselType)}</dd></div>
      </dl>
      : <>
        <p className="vessel-registry__hint">{c.classificationHint}</p>
        {(groupState.failed || typeState.failed) && <p role="alert">{c.classOptionsFailed}</p>}
        <div className="vessel-registry__facts">
          <div><label htmlFor="vr-group">{c.colFleetGroup}</label>
            <select id="vr-group" value={group} onChange={e => { setGroup(e.target.value); onDirty(true) }}>
              <option value="">{c.unassigned}</option>
              {row.fleetGroup && !groupOptions.some(g => g.id === row.fleetGroup!.id) && <option value={row.fleetGroup.id}>{refLabel(c, row.fleetGroup)}</option>}
              {groupOptions.map(g => <option key={g.id} value={g.id}>{g.code} · {g.name}{g.status === 'Retired' ? ` (${c.statusRetired})` : ''}</option>)}
            </select></div>
          <div><label htmlFor="vr-type">{c.colVesselType}</label>
            <select id="vr-type" value={type} onChange={e => { setType(e.target.value); onDirty(true) }}>
              <option value="">{c.unassigned}</option>
              {row.vesselType && !typeOptions.some(t => t.id === row.vesselType!.id) && <option value={row.vesselType.id}>{refLabel(c, row.vesselType)}</option>}
              {typeOptions.map(t => <option key={t.id} value={t.id}>{t.code} · {t.name}{t.status === 'Retired' ? ` (${c.statusRetired})` : ''}</option>)}
            </select></div>
        </div>
        <div className="vessel-registry__actions"><Button disabled={busy || !changed} onClick={() => void save()}>{c.saveClassification}</Button></div>
      </>}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
  </section>
}

const formatAmount = (language: string, value: number | null, unit = '') => value === null ? '—' : value.toLocaleString(language) + unit

/** MD-01 registry particulars, read view. An unrecorded value is "—" (unknown), never 0. */
function RegistryParticularsView({ row, go }: { row: RegistryRow; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language]
  const p = row.registryParticulars
  // The regulatory profile keeps its own IMO with its source; a different value is said, not reconciled.
  const differs = p.imoNumber !== null && !row.particularsWithheld && row.imo !== null && row.imo !== p.imoNumber
  return <section className="vessel-registry__section" aria-labelledby="vr-registry">
    <h2 id="vr-registry">{c.registryTitle}</h2>
    <dl className="vessel-registry__facts">
      <div><dt>{c.colImo}</dt><dd>{p.imoNumber ?? '—'}</dd></div>
      <div><dt>{c.colMmsi}</dt><dd>{p.mmsi ?? '—'}</dd></div>
      <div><dt>{c.colCallSign}</dt><dd>{p.callSign ?? '—'}</dd></div>
      <div><dt>{c.colPort}</dt><dd>{p.portOfRegistry ?? '—'}</dd></div>
      <div><dt>{c.colBuildYear}</dt><dd>{p.buildYear ?? '—'}</dd></div>
      <div><dt>{c.colGt}</dt><dd>{formatAmount(language, p.grossTonnage)}</dd></div>
      <div><dt>{c.colNt}</dt><dd>{formatAmount(language, p.netTonnage)}</dd></div>
      <div><dt>{c.colDwt}</dt><dd>{formatAmount(language, p.deadweight, ' t')}</dd></div>
      {row.kind === 'Tug' && <div><dt>{c.colBollardPull}</dt><dd>{formatAmount(language, p.bollardPullTonnes, ' t')}</dd></div>}
    </dl>
    {differs && <p role="note" data-tone="warning">{c.imoDiffers.replace('{{value}}', row.imo!)}</p>}
    <p className="vessel-registry__hint">{c.registryHint}</p>
    {row.canEdit && <p className="entity-workspace__link"><a href={`${base}/${row.id}/edit`} onClick={e => { e.preventDefault(); go(`${base}/${row.id}/edit`) }}>{c.registryEdit}</a></p>}
  </section>
}

/** Server/client field codes of the registry particulars → the sentence under the field. */
export const particularsFieldText = (c: typeof registryCopy['tr'], field: ParticularsField, code: string, currentYear: number) => field === 'buildYear' && code === 'out_of_range'
  ? c.errBuildYear.replace('{{max}}', String(currentYear + 5)) : ({
  seven_digits_required: c.errImoDigits, invalid_check_digit: c.errImoCheck, duplicate_imo: c.errImoDuplicate, nine_digits_required: c.errMmsi,
  invalid_call_sign: c.errCallSign, out_of_range: c.errRange, too_many_decimals: c.errDecimals, exceeds_gross_tonnage: c.errNtExceedsGt,
  invalid_length_or_control: c.errPort, tug_only: c.errTugOnly,
} as Record<string, string>)[code] ?? c.registryInvalid

const particularFields: readonly { key: ParticularsField; label: (c: typeof registryCopy['tr']) => string; mode: 'text' | 'numeric' | 'decimal'; max: number; tug?: true }[] = [
  { key: 'imoNumber', label: c => c.colImo, mode: 'numeric', max: 12 },
  { key: 'mmsi', label: c => c.colMmsi, mode: 'numeric', max: 9 },
  { key: 'callSign', label: c => c.colCallSign, mode: 'text', max: 16 },
  { key: 'portOfRegistry', label: c => c.colPort, mode: 'text', max: 100 },
  { key: 'buildYear', label: c => c.colBuildYear, mode: 'numeric', max: 4 },
  { key: 'grossTonnage', label: c => c.colGt, mode: 'decimal', max: 16 },
  { key: 'netTonnage', label: c => c.colNt, mode: 'decimal', max: 16 },
  { key: 'deadweight', label: c => c.colDwt, mode: 'decimal', max: 16 },
  { key: 'bollardPullTonnes', label: c => c.colBollardPull, mode: 'decimal', max: 10, tug: true },
]

/**
 * MD-01 registry particulars on the edit address. Every field is optional; an empty field is saved as unknown, never 0.
 * PO6-D (UAT 23.12.2026: two saves, "Kaydet" and "Tescil bilgilerini kaydet"): the section has no button of its own. It is part of the vessel
 * form and the one Save of that form sends it first (when it changed), then the general fields with the version it left. Its own errors and
 * its saved note stay in the section.
 */
export function useRegistryParticulars({ row, session, onSaved, onDirty }: { row: RegistryRow; session: api.Session | null; onSaved: (row: RegistryRow) => void; onDirty: (dirty: boolean) => void }): DirectoryExtra {
  const [language] = useAppLanguage(), c = registryCopy[language]
  const [draft, setDraft] = useState<ParticularsDraft>(() => particularsDraft(row.registryParticulars))
  const [changed, setChanged] = useState(false)
  const [errors, setErrors] = useState<Partial<Record<ParticularsField, string>>>({})
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const year = new Date().getFullYear()
  const tug = row.kind === 'Tug'
  const check = () => {
    const read = readParticulars(draft, tug, year)
    setErrors(read.errors); setNote(null); setFailure(null)
    return read.value !== null
  }
  const save = async (): Promise<{ ok: true; version: number | null } | { ok: false }> => {
    if (!changed) return { ok: true, version: null }
    const read = readParticulars(draft, tug, year)
    if (!read.value || !session) { setErrors(read.errors); return { ok: false } }
    const body = { ...read.value, expectedVersion: row.version }
    try {
      const updated = await setRegistryParticulars(row.id, body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setChanged(false); onDirty(false); onSaved(updated); setDraft(particularsDraft(updated.registryParticulars)); setNote(c.registrySaved)
      return { ok: true, version: updated.version }
    } catch (error) {
      const problem = error instanceof api.ApiError ? error : null
      const fields = Object.entries(problem?.errors ?? {}).filter(([key]) => particularFields.some(f => f.key === key))
      // 409 duplicate_imo is a business refusal on the IMO field, not a version conflict.
      if (problem?.code === 'duplicate_imo') setErrors({ imoNumber: 'duplicate_imo' })
      else if (problem?.status === 400 && fields.length > 0)
        setErrors(Object.fromEntries(fields.map(([key, codes]) => [key, codes[0]])) as Partial<Record<ParticularsField, string>>)
      else setFailure(problem?.status === 400 ? c.registryInvalid : failureText(c, problem))
      return { ok: false }
    }
  }
  const node = <section className="vessel-registry__section" aria-labelledby="vr-registry-edit">
    <h2 id="vr-registry-edit">{c.registryTitle}</h2>
    <p className="vessel-registry__hint">{c.registryHint}</p>
    <div className="form-grid">
      {particularFields.filter(f => !f.tug || tug).map(f => {
        const id = `vr-p-${f.key}`, error = errors[f.key]
        return <div key={f.key} className="form-field"><label htmlFor={id}>{f.label(c)}</label>
          <input id={id} value={draft[f.key]} inputMode={f.mode === 'text' ? undefined : f.mode} maxLength={f.max} autoComplete="off"
            aria-invalid={error ? true : undefined} aria-describedby={error ? id + '-error' : undefined}
            onChange={e => { setDraft({ ...draft, [f.key]: e.target.value }); setErrors({ ...errors, [f.key]: undefined }); setChanged(true); setNote(null); onDirty(true) }}/>
          {error && <p id={id + '-error'} role="alert" className="field-error">{particularsFieldText(c, f.key, error, year)}</p>}
        </div>
      })}
    </div>
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
  </section>
  return { node, check, save }
}

/** The edit page of a vessel: the general fields and the registry particulars in one form with one Save (PO6-D). */
function VesselEditForm({ row, vessel, session, language, onCancel, onReload, onSaved, onParticularsSaved, onDirectoryDirty, onParticularsDirty }: {
  row: RegistryRow; vessel: api.DirectoryRecord; session: api.Session; language: ReturnType<typeof useAppLanguage>[0]; onCancel: () => void; onReload: () => void
  onSaved: (record: api.DirectoryRecord) => void; onParticularsSaved: (row: RegistryRow) => void; onDirectoryDirty: (dirty: boolean) => void; onParticularsDirty: (dirty: boolean) => void }) {
  const particulars = useRegistryParticulars({ row, session, onSaved: onParticularsSaved, onDirty: onParticularsDirty })
  return <DirectoryEditor target={{ resource: 'vessels', record: vessel }} language={language} csrf={session.csrfToken} onDirty={onDirectoryDirty} onSaving={() => {}}
    onCancel={onCancel} onReload={onReload} onSaved={onSaved} extra={row.canEdit ? particulars : undefined}/>
}
