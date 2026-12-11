import { useCallback, useMemo, useState } from 'react'
import { EntityGrid, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import * as api from './api'
import { DirectoryEditor } from './DirectoryEditor'
import { EntityBackLink, EntityWorkspace, failureKind, useCommandKey, useRecord, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { listRegistry, registryRow, setVesselStatus, type RegistryRow } from './vessel-registry-api'

// MD-01 (docs/analysis/product-ux-gap-20261211.md): "Tanımlamalar › Gemiler ve römorkörler".
// The customer defines its own fleet here: the page opens on the fleet-wide grid (search, column filters, sort, paging,
// New / View / Edit / Retire / Export), a row opens the definition record and the particulars (IMO, flag, type, class,
// tonnage) stay in the regulatory profile with their source (one source of truth, no second copy). Every command is
// re-checked by the server; a retired vessel is never deleted. The page frame and address rule are the UX-02 shell.
const registryCopy = localizedCopy('VesselRegistryWorkspace_tsx_copy')
const base = '/app/vessel-registry'
const failureText = (c: typeof registryCopy['tr'], error: api.ApiError | null) =>
  ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]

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

function BackLink({ go }: { go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language]
  return <EntityBackLink href={base} label={c.backToList} go={go}/>
}

function RegistryList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const list = useServerList(query, listRegistry)
  const kindLabel = useCallback((kind: RegistryRow['kind']) => kind === 'Ship' ? c.kindShip : c.kindTug, [c])
  const statusLabel = useCallback((status: RegistryRow['status']) => status === 'Active' ? c.statusActive : c.statusRetired, [c])
  const particular = useCallback((row: RegistryRow, value: string | number | null) => row.particularsWithheld ? c.withheld : value ?? '—', [c])
  const columns = useMemo<GridColumn<RegistryRow>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.code, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.code}</a> },
    { key: 'name', header: c.colName, value: r => r.name, sortable: true },
    { key: 'kind', header: c.colKind, value: r => r.kind, cell: r => kindLabel(r.kind), sortable: true,
      filter: { kind: 'select', options: [{ value: 'Ship', label: c.kindShip }, { value: 'Tug', label: c.kindTug }] } },
    { key: 'company', header: c.colCompany, value: r => r.companyName || r.companyCode, sortable: true },
    { key: 'imo', header: c.colImo, value: r => r.imo, cell: r => particular(r, r.imo), sortable: true },
    { key: 'flag', header: c.colFlag, value: r => r.flag, cell: r => particular(r, r.flag), sortable: true },
    { key: 'shipType', header: c.colType, value: r => r.shipType, cell: r => particular(r, r.shipType), sortable: true },
    { key: 'gt', header: c.colGt, value: r => r.grossTonnage, cell: r => particular(r, r.grossTonnage), sortable: true, align: 'end' },
    { key: 'status', header: c.colStatus, value: r => r.status, cell: r => <span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>{statusLabel(r.status)}</span>,
      sortable: true, filter: { kind: 'select', options: [{ value: 'Active', label: c.statusActive }, { value: 'Retired', label: c.statusRetired }] } },
  ], [c, go, kindLabel, statusLabel, particular])
  const commands: GridCommand<RegistryRow>[] = [
    ...(session?.canCreate ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    { key: 'edit', kind: 'edit', disabledReason: rows => rows[0]?.canEdit ? null : c.forbidden, run: rows => go(`${base}/${rows[0].id}/edit`) },
    { key: 'retire', kind: 'retire', selection: 'one', disabledReason: rows => !rows[0]?.canManage ? c.forbidden : rows[0].status === 'Retired' ? c.statusRetired : null,
      run: rows => go(`${base}/${rows[0].id}?action=retire`) },
  ]
  const data = list.data
  return <EntityGrid id="vessel-registry" label={c.listLabel} mode="server" columns={columns} rows={data?.items ?? []} total={data?.total ?? 0}
    rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} query={query} onQueryChange={setQuery} commands={commands} selection="single"
    onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="gemiler-romorkorler"
    error={list.failed ? failureText(c, list.error) : null} onRetry={list.retry}
    emptyText={c.empty} language={language}/>
}

function RegistryRecord({ id, edit, retire, session, go, onDirty }: { id: string; edit: boolean; retire: boolean; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = registryCopy[language], pt = usePatternText(language)
  const { record: row, setRecord: setRow, reload } = useRecord(id, registryRow)
  const loadVessel = useCallback((vesselId: string, signal: AbortSignal) => edit ? api.vessel(vesselId, signal) : Promise.resolve(null), [edit])
  const { record: vesselLoad } = useRecord(id, loadVessel)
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

  if (row.state === 'loading') return <><BackLink go={go}/><p role="status">…</p></>
  if (row.state === 'error') return <><BackLink go={go}/><div role="alert"><p>{failureText(c, row.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = row.data
  if (vesselLoad.state === 'error') return <><BackLink go={go}/><p role="alert">{failureText(c, vesselLoad.error)}</p></>
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.code} · {r.name}</span>}/>
    <BackLink go={go}/>
    {session && vessel ? <DirectoryEditor target={{ resource: 'vessels', record: vessel }} language={language} csrf={session.csrfToken} onDirty={onDirty} onSaving={() => {}}
      onCancel={() => { onDirty(false); go(`${base}/${r.id}`) }} onReload={reload} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}/> : <p role="status">…</p>}
  </>
  const fact = (label: string, value: string | number | null) => <div><dt>{label}</dt><dd>{r.particularsWithheld && label !== c.colCode ? c.withheld : value ?? '—'}</dd></div>
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${r.code} · ${r.name}`} description={<span data-slot="badge" data-tone={r.status === 'Active' ? 'success' : 'neutral'}>
      {r.status === 'Active' ? c.statusActive : c.statusRetired}{r.statusChangedAt ? ' · ' + c.statusSince.replace('{{date}}', new Date(r.statusChangedAt).toLocaleDateString(language)) : ''}</span>}
      actions={<>
        {r.canEdit && <Button variant="outline" onClick={() => go(`${base}/${r.id}/edit`)}>{pt('entity.command.edit')}</Button>}
        {r.canManage && r.status === 'Retired' && <Button variant="outline" disabled={statusBusy} onClick={() => setConfirmReactivate(true)}>{c.reactivate}</Button>}
      </>}/>
    <BackLink go={go}/>
    {statusNote && <p role="status">{statusNote}</p>}
    {statusError && <p role="alert">{statusError}</p>}
    {confirmReactivate && r.status === 'Retired' && <div className="entity-grid__confirm" role="alertdialog" aria-label={c.reactivate}>
      <p>{c.reactivateConfirm.replace('{{name}}', r.name)}</p>
      <Button size="sm" disabled={statusBusy} onClick={() => { setConfirmReactivate(false); void changeStatus(r, 'Active') }}>{pt('entity.confirm')}</Button>
      <Button size="sm" variant="outline" disabled={statusBusy} onClick={() => setConfirmReactivate(false)}>{c.cancel}</Button>
    </div>}
    <section className="vessel-registry__section" aria-labelledby="vr-definition">
      <h2 id="vr-definition">{c.detailsTitle}</h2>
      <dl className="vessel-registry__facts">
        <div><dt>{c.colCode}</dt><dd>{r.code}</dd></div>
        <div><dt>{c.colName}</dt><dd>{r.name}</dd></div>
        <div><dt>{c.colKind}</dt><dd>{r.kind === 'Ship' ? c.kindShip : c.kindTug}</dd></div>
        <div><dt>{c.colCompany}</dt><dd>{r.companyName || r.companyCode}</dd></div>
        {r.status === 'Retired' && r.statusReason && <div><dt>{c.retireReason}</dt><dd>{r.statusReason}</dd></div>}
      </dl>
    </section>
    <section className="vessel-registry__section" aria-labelledby="vr-particulars">
      <h2 id="vr-particulars">{c.particularsTitle}</h2>
      <dl className="vessel-registry__facts">
        {fact(c.colImo, r.imo)}{fact(c.colFlag, r.flag)}{fact(c.colType, r.shipType)}{fact(c.colClass, r.classSociety)}{fact(c.colGt, r.grossTonnage)}
      </dl>
      <p className="vessel-registry__hint">{c.profileHint}</p>
      <p><a href={`/app/fleet/${r.id}/profile`} onClick={e => { e.preventDefault(); go(`/app/fleet/${r.id}/profile`) }}>{c.profileLink}</a></p>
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
