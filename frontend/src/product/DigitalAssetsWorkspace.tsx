import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useNewRecordOpen } from './new-record-vessel'
import { FieldError, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, usePatternText, type FieldSize, type GridColumn, type GridCommand, type RecordFact } from '../components/patterns'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, useCommandKey } from './EntityWorkspace'
import { EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { SaveNotice } from './FormField'
import { isGuid } from './identifiers'
import { fill } from './AnalyticsShell'
import { rulesHref } from './CompanyRuleParts'
import { OperationGrid, newRecordVessels, operationVesselLabel, type OperationRow } from './OperationGrid'
import {
  connectionStates, contentOf, criticalities, deviceClasses, digitalAssetHistory, draftOf, emptyDraft, itOtClasses, listDigitalAssets, saveDigitalAsset, setDigitalAssetState, vesselEquipment,
  type DigitalAssetDraft, type DigitalAssetPage, type DigitalAssetRow,
} from './digital-assets-api'
import { AboutNote } from '../components/patterns/AboutNote'

// RAD-005 (docs/requirements/po-rad-20261210.md, PO source L43-L46): "Dijital altyapı envanteri" – network devices, servers, workstations,
// OT controllers, navigation, communication and satellite terminals of every vessel in scope, on the UX-02 shell with the OP-01 vessel
// column and filter. The rows are the SCREENS-CYBER systems (CYP-004); New/Edit/Retire use their vessel commands. Nothing here scans a
// network or proves a system secure: an undeclared field is UNKNOWN and keeps the entry REVIEW_REQUIRED, and DECLARED_COMPLETE (every field
// filled by a person) is shown neutral, never green.
const copy = localizedCopy('DigitalAssetsWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/digital-assets'
const codePattern = /^[A-Z0-9_-]{2,40}$/
type Row = OperationRow & { row: DigitalAssetRow }

const word = (c: Copy, prefix: string, value: string | null) => value === null ? c.unknown : (c as Record<string, string>)[prefix + value] ?? value
export function digitalAssetFailureText(c: Copy, error: api.ApiError | null) {
  const code = error?.code
  if (error?.status === 0 || code === 'network') return c.offline
  if (code === 'duplicate_code') return c.duplicateCode
  if (code === 'invalid_transition') return c.invalidTransition
  if (code === 'vessel_retired') return c.vesselRetired
  if (code === 'secret_material_not_allowed') return c.secret
  if (code === 'network_detail_not_allowed') return c.network
  if (code === 'exploit_detail_not_allowed') return c.exploit
  if (code === 'linked_resource_unavailable') return c.linkUnavailable
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
/** UNKNOWN or REVIEW_REQUIRED is a warning (neutral on a retired entry: nothing to review on equipment out of service); a full declaration is neutral information, never a success tone. */
const reviewBadge = (c: Copy, r: DigitalAssetRow) => <span data-slot="badge" data-tone={r.asset.inventoryReview === 'REVIEW_REQUIRED' && r.asset.state !== 'RETIRED' ? 'warning' : 'neutral'}
  data-review={r.asset.inventoryReview}>{word(c, 'rv_', r.asset.inventoryReview)}</span>
const unknownBadge = (c: Copy) => <span data-slot="badge" data-tone="unknown" data-state="UNKNOWN">{c.unknown}</span>
const valueOrUnknown = (c: Copy, value: string | null, show: (v: string) => ReactNode = v => <bdi>{v}</bdi>) => value === null ? unknownBadge(c) : show(value)
const stateBadge = (c: Copy, r: DigitalAssetRow) => <span data-slot="badge" data-tone="neutral">{word(c, 'st_', r.asset.state)}</span>
const showDay = (language: Locale, day: string) => new Date(day + 'T00:00:00Z').toLocaleDateString(language, { timeZone: 'UTC' })

function useFleet() {
  const [data, setData] = useState<DigitalAssetPage | null>(null)
  const [error, setError] = useState<api.ApiError | null>(null)
  const [attempt, setAttempt] = useState(0)
  const [loading, setLoading] = useState(true)
  useEffect(() => {
    const controller = new AbortController()
    listDigitalAssets(controller.signal).then(page => { if (!controller.signal.aborted) { setData(page); setError(null); setLoading(false) } })
      .catch(failure => { if (!controller.signal.aborted) { setError(failure instanceof api.ApiError ? failure : new api.ApiError(0, 'network')); setLoading(false) } })
    return () => controller.abort()
  }, [attempt])
  const retry = useCallback(() => { setLoading(true); setAttempt(n => n + 1) }, [])
  return { data, error, loading, retry }
}

/**
 * QA RAD-005 m1/m2: the company's approved CYBER_INVENTORY_RULE as this page applies it. Without an approved age limit the page says so: an
 * old check day then never makes an entry review-required, and no number of days is assumed. The rule itself is entered and approved by two
 * people on the company rules page.
 */
function InventoryRuleNote({ c, page, go }: { c: Copy; page: DigitalAssetPage; go: (href: string) => void }) {
  const rule = page.inventoryRule, days = rule ? page.verificationMaxAgeDays : null
  return <section className="vessel-registry__section" aria-labelledby="da-rule" data-testid="digital-asset-rule" data-max-age={days ?? 'none'} data-dotted={rule !== null && page.dottedVersionsAllowed}>
    <h2 id="da-rule">{c.ruleTitle}</h2>
    <p role="note" data-state={days === null ? 'not-configured' : 'configured'}>{days === null ? c.maxAgeNone : fill(c.maxAgeSet, { days, revision: rule!.revision })}</p>
    <p>{rule !== null && page.dottedVersionsAllowed ? c.dottedAllowed : c.dottedRefused}</p>
    <p><a href={rulesHref} onClick={e => { e.preventDefault(); go(rulesHref) }}>{c.openRules}</a></p>
  </section>
}

function OfflineNote({ c }: { c: Copy }) {
  const [online, setOnline] = useState(() => typeof navigator === 'undefined' || navigator.onLine)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    addEventListener('online', update); addEventListener('offline', update)
    return () => { removeEventListener('online', update); removeEventListener('offline', update) }
  }, [])
  return online ? null : <StateMessage kind="offline" title={c.offlineTitle} data-state="offline">{c.offline}</StateMessage>
}

export function DigitalAssetsWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="digital-assets" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => <>
      <OfflineNote c={c}/>
      {route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <DigitalAssetList go={go}/>
        <AboutNote><p>{c.boundary}</p></AboutNote>
      </> : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newTitle}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        <NewDigitalAsset session={session} go={go} onDirty={setDirty}/>
      </> : <DigitalAssetRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} go={go} onDirty={setDirty}/>}
    </>}
  </EntityWorkspace>
}

function DigitalAssetList({ go }: { go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language]
  const fleet = useFleet()
  const rows = useMemo<Row[]>(() => (fleet.data?.items ?? []).map(r => ({ id: r.asset.id, vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName, row: r })), [fleet.data])
  const writable = useMemo(() => new Set((fleet.data?.vessels ?? []).filter(v => v.canWrite).map(v => v.id)), [fleet.data])
  const columns = useMemo<GridColumn<Row>[]>(() => [
    { key: 'code', header: c.colCode, value: r => r.row.asset.content.code, sortable: true,
      cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.row.asset.content.code}</a> },
    { key: 'name', header: c.colName, value: r => r.row.asset.content.name, sortable: true },
    { key: 'deviceClass', header: c.colDeviceClass, value: r => r.row.asset.content.deviceClass ?? 'UNKNOWN', sortable: true,
      cell: r => valueOrUnknown(c, r.row.asset.content.deviceClass, v => word(c, 'dc_', v)),
      filter: { kind: 'select', options: [...deviceClasses.map(v => ({ value: v, label: word(c, 'dc_', v) })), { value: 'UNKNOWN', label: c.unknown }] } },
    // QA-027: maker and software wait in the column chooser; criticality, last verification and review stay in sight (UNKNOWN visible).
    { key: 'maker', header: c.colMaker, defaultHidden: true, value: r => [r.row.asset.content.manufacturer, r.row.asset.content.model].filter(Boolean).join(' · ') || null,
      cell: r => r.row.asset.content.manufacturer || r.row.asset.content.model ? <bdi>{[r.row.asset.content.manufacturer, r.row.asset.content.model].filter(Boolean).join(' · ')}</bdi> : unknownBadge(c) },
    { key: 'softwareVersion', header: c.colSoftware, defaultHidden: true, value: r => r.row.asset.content.softwareVersion, sortable: true, cell: r => valueOrUnknown(c, r.row.asset.content.softwareVersion) },
    { key: 'connectionState', header: c.colConnection, value: r => r.row.asset.content.connectionState ?? 'UNKNOWN', cell: r => valueOrUnknown(c, r.row.asset.content.connectionState, v => word(c, 'cs_', v)),
      filter: { kind: 'select', options: [...connectionStates.map(v => ({ value: v, label: word(c, 'cs_', v) })), { value: 'UNKNOWN', label: c.unknown }] } },
    { key: 'criticality', header: c.colCriticality, defaultHidden: false, value: r => r.row.asset.content.criticality, sortable: true,
      cell: r => r.row.asset.content.criticality === 'UNKNOWN' ? unknownBadge(c) : word(c, 'cr_', r.row.asset.content.criticality),
      filter: { kind: 'select', options: criticalities.map(v => ({ value: v, label: word(c, 'cr_', v) })) } },
    { key: 'lastVerifiedOn', header: c.colLastVerified, defaultHidden: false, value: r => r.row.asset.content.lastVerifiedOn, sortable: true,
      cell: r => valueOrUnknown(c, r.row.asset.content.lastVerifiedOn, v => showDay(language, v)) },
    { key: 'review', header: c.colReview, defaultHidden: false, value: r => r.row.asset.inventoryReview, cell: r => reviewBadge(c, r.row),
      filter: { kind: 'select', options: ['REVIEW_REQUIRED', 'DECLARED_COMPLETE'].map(v => ({ value: v, label: word(c, 'rv_', v) })) } },
    { key: 'state', header: c.colState, value: r => r.row.asset.state, cell: r => stateBadge(c, r.row),
      filter: { kind: 'select', options: ['DECLARED', 'RETIRED'].map(v => ({ value: v, label: word(c, 'st_', v) })) } },
  ], [c, go, language])
  const canChange = (r: Row | undefined) => !!r && writable.has(r.vesselId)
  const extra: GridCommand<Row>[] = fleet.data?.vessels.some(v => v.canWrite) ? [
    { key: 'edit', kind: 'edit', disabledReason: picked => !canChange(picked[0]) ? c.forbidden : picked[0].row.asset.state === 'RETIRED' ? c.invalidTransition : null,
      run: picked => go(`${base}/${picked[0].id}/edit`) },
    { key: 'retire', kind: 'retire', selection: 'one', disabledReason: picked => !canChange(picked[0]) ? c.forbidden : picked[0].row.asset.state === 'RETIRED' ? c.st_RETIRED : null,
      run: picked => go(`${base}/${picked[0].id}?action=retire`) },
  ] : []
  return <>
    {fleet.data?.coverage.includes('VesselScopeLimitExceeded') && <p role="note">{c.vesselLimit}</p>}
    {fleet.data && <InventoryRuleNote c={c} page={fleet.data} go={go}/>}
    <OperationGrid id="digital-assets" label={c.title} language={language} rows={rows} vessels={fleet.data?.vessels ?? []} columns={columns}
      rowLabel={r => `${r.vesselCode} ${r.row.asset.content.code} ${r.row.asset.content.name}`} truncated={fleet.data?.truncated ?? false}
      onOpen={r => go(`${base}/${r.id}`)} onNew={fleet.data?.canWrite ? vessel => go(`${base}/new?vessel=${vessel}`) : null}
      emptyText={c.empty} loading={fleet.loading && !fleet.data} error={fleet.error ? digitalAssetFailureText(c, fleet.error) : null} onRetry={fleet.retry} extraCommands={extra}/>
  </>
}

function NewDigitalAsset({ session, go, onDirty }: { session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const fleet = useFleet()
  const asked = new URLSearchParams(window.location.search).get('vessel')?.toLowerCase() ?? ''
  const [vessel, setVessel] = useState(isGuid(asked) ? asked : ''), handover = useNewRecordOpen()
  if (!fleet.data) return fleet.error ? <div role="alert"><p>{digitalAssetFailureText(c, fleet.error)}</p><Button variant="outline" size="sm" onClick={fleet.retry}>{pt('entity.retry')}</Button></div>
    : <p role="status">{c.loading}</p>
  const writable = newRecordVessels(fleet.data.vessels)
  if (writable.length === 0) return <p role="alert">{c.forbidden}</p>
  const chosen = writable.find(v => v.id === vessel)
  // QA-007: opened by New of the grid, the vessel is the first field of the form itself (NewRecordVesselField); this choice is only for an
  // address that names no vessel New opened.
  return <>
    {!(handover && chosen) && <div className="form-sheet form-sheet--card"><div className="form-grid"><EnterpriseField htmlFor="da-vessel" label={c.vessel} required>
      <select id="da-vessel" value={chosen?.id ?? ''} onChange={e => setVessel(e.target.value)}>
        <option value="">{c.chooseVessel}</option>
        {writable.map(v => <option key={v.id} value={v.id}>{operationVesselLabel(v, language)}</option>)}
      </select>
    </EnterpriseField></div></div>}
    {chosen && session && <DigitalAssetForm key={chosen.id} vesselId={chosen.id} record={null} csrf={session.csrfToken} equipmentReadable={fleet.data.equipmentState === 'AVAILABLE'} dotted={fleet.data.dottedVersionsAllowed} onDirty={onDirty}
      onCancel={() => go(base)} onSaved={id => { onDirty(false); go(`${base}/${id}`) }}/>}
  </>
}

type FieldKey = keyof DigitalAssetDraft
function DigitalAssetForm({ vesselId, record, csrf, equipmentReadable, dotted, onDirty, onCancel, onSaved }: {
  vesselId: string; record: DigitalAssetRow | null; csrf: string; equipmentReadable: boolean; dotted: boolean; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (id: string) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const [draft, setDraft] = useState<DigitalAssetDraft>(record ? draftOf(record.asset.content) : emptyDraft)
  const [errors, setErrors] = useState<Partial<Record<FieldKey, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null), [attempts, setAttempts] = useState(0)
  const [equipment, setEquipment] = useState<{ id: string; label: string }[]>([])
  const [id] = useState(() => record?.asset.id ?? crypto.randomUUID())
  const command = useCommandKey()
  // The equipment link is optional; it is offered only when the reader may open the equipment register.
  useEffect(() => {
    if (!equipmentReadable) return
    const controller = new AbortController()
    vesselEquipment(vesselId, controller.signal).then(list => { if (!controller.signal.aborted) setEquipment(list) }).catch(() => { /* The link stays optional. */ })
    return () => controller.abort()
  }, [vesselId, equipmentReadable])
  const set = (field: FieldKey, value: string) => { setDraft(d => ({ ...d, [field]: field === 'code' ? value.toUpperCase() : value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true) }
  // QA m3: the user's local calendar day (the server accepts any day up to the latest one on Earth).
  const now = new Date(), today = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`
  const submit = async () => {
    const next: typeof errors = {}
    if (!draft.code.trim()) next.code = c.required
    else if (!codePattern.test(draft.code.trim())) next.code = c.invalidCode
    if (!draft.name.trim()) next.name = c.required
    if (draft.lastVerifiedOn && draft.lastVerifiedOn > today) next.lastVerifiedOn = c.futureDate
    setErrors(next)
    if (Object.keys(next).length) { setAttempts(n => n + 1); return }
    const content = contentOf(draft, record?.asset.content ?? null)
    const expected = record?.asset.version ?? null
    setBusy(true); setFailure(null)
    try {
      await saveDigitalAsset(vesselId, id, expected, content, csrf, command.keyFor(JSON.stringify({ id, expected, content })), new AbortController().signal)
      command.done(); onDirty(false); onSaved(id)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      if (apiError?.errors?.lastVerifiedOn) setErrors(e => ({ ...e, lastVerifiedOn: c.futureDate }))
      if (apiError?.code === 'duplicate_code') setErrors(e => ({ ...e, code: c.duplicateCode }))
      setFailure(digitalAssetFailureText(c, apiError ?? new api.ApiError(0, 'network')))
    } finally { setBusy(false) }
  }
  const described = (name: FieldKey, hint?: boolean) => [hint ? `da-${name}-hint` : '', errors[name] ? `da-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: FieldKey, label: string, input: ReactNode, hint?: string, size: FieldSize = 'medium', required = false) => <EnterpriseField key={name} htmlFor={`da-${name}`} label={label} size={size} required={required}>{input}
    {hint && <small id={`da-${name}-hint`}>{hint}</small>}
    <FieldError id={`da-${name}-error`} message={errors[name]}/>
  </EnterpriseField>
  const text = (name: FieldKey, max: number, hint = false) => <input id={`da-${name}`} value={draft[name]} maxLength={max} autoComplete="off" aria-invalid={!!errors[name] || undefined}
    aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  const choice = (name: FieldKey, prefix: string, values: readonly string[], empty: string | null) => <select id={`da-${name}`} value={draft[name]} aria-invalid={!!errors[name] || undefined}
    aria-describedby={described(name)} onChange={e => set(name, e.target.value)}>
    {empty !== null && <option value="">{empty}</option>}
    {values.map(v => <option key={v} value={v}>{word(c, prefix, v)}</option>)}
  </select>
  const linked = draft.equipmentId
  const equipmentOptions = [...equipment, ...(linked && !equipment.some(e => e.id === linked) ? [{ id: linked, label: linked.slice(0, 8) }] : [])]
  const labels: Partial<Record<FieldKey, string>> = { code: c.colCode, name: c.colName, lastVerifiedOn: c.colLastVerified }
  const problems = (['code', 'name', 'lastVerifiedOn'] as const).filter(name => errors[name]).map(name => ({ fieldId: `da-${name}`, label: labels[name]!, message: errors[name]! }))
  return <RecordForm columns label={record ? c.editTitle : c.newTitle} errors={problems} errorAttempt={attempts}>
    {failure && <SaveNotice seen={failure}>{failure}</SaveNotice>}
    <form className="form-sheet" noValidate aria-label={record ? c.editTitle : c.newTitle} onSubmit={e => { e.preventDefault(); void submit() }}>
    <RecordFormSection columns title={pt('details')}>
      {field('code', c.colCode, text('code', 40, true), c.codeHint, 'short', true)}
      {field('name', c.colName, text('name', 160), undefined, 'medium', true)}
      {field('deviceClass', c.colDeviceClass, choice('deviceClass', 'dc_', deviceClasses, c.choose))}
      {field('manufacturer', c.colMaker, text('manufacturer', 120))}
      {field('model', c.colModel, text('model', 120))}
      {field('typeApproval', c.colTypeApproval, text('typeApproval', 160, true), c.typeApprovalHint)}
    </RecordFormSection>
    <RecordFormSection columns title={c.colConnection} description={c.noSecrets}>
      {field('connectionState', c.colConnection, choice('connectionState', 'cs_', connectionStates, c.choose))}
      {field('softwareVersion', c.colSoftware, text('softwareVersion', 80, true), dotted ? c.softwareHintDotted : c.softwareHint)}
      {field('lastVerifiedOn', c.colLastVerified, <input id="da-lastVerifiedOn" type="date" value={draft.lastVerifiedOn} max={today} aria-invalid={!!errors.lastVerifiedOn || undefined}
        aria-describedby={described('lastVerifiedOn', true)} onChange={e => set('lastVerifiedOn', e.target.value)}/>, c.lastVerifiedHint, 'short')}
      {field('zoneName', c.colZone, text('zoneName', 120))}
      {field('itOt', c.colItOt, choice('itOt', 'it_', itOtClasses, c.choose))}
      {field('criticality', c.colCriticality, choice('criticality', 'cr_', criticalities, null))}
      {equipmentReadable && field('equipmentId', c.colEquipment, <select id="da-equipmentId" value={draft.equipmentId} onChange={e => set('equipmentId', e.target.value)}>
        <option value="">{c.none}</option>{equipmentOptions.map(e => <option key={e.id} value={e.id}>{e.label}</option>)}</select>)}
      {field('notes', c.colNotes, <textarea id="da-notes" rows={3} value={draft.notes} maxLength={2000} onChange={e => set('notes', e.target.value)}/>, undefined, 'full')}
    </RecordFormSection>
    <RecordFormActions sticky label={record ? c.editTitle : c.newTitle} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function DigitalAssetRecord({ id, edit, action, session, go, onDirty }: {
  id: string; edit: boolean; action: string | null; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const fleet = useFleet()
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>
  const r = fleet.data?.items.find(i => i.asset.id === id) ?? null
  const vessel = r ? fleet.data!.vessels.find(v => v.id === r.vesselId) : undefined
  const canWrite = !!vessel?.canWrite
  if (!fleet.data) return <>{back}{fleet.error ? <div role="alert"><p>{digitalAssetFailureText(c, fleet.error)}</p>
    <Button variant="outline" size="sm" onClick={fleet.retry}>{pt('entity.retry')}</Button></div> : <p role="status">{c.loading}</p>}</>
  if (!r) return <>{back}<p role="alert">{c.notFound}</p></>
  const a = r.asset, content = a.content
  const changeState = async (next: 'RETIRE' | 'RESTORE') => {
    if (reason.trim().length < 10) { setReasonError(true); return }
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try {
      await setDigitalAssetState(r.vesselId, a.id, a.version, next, reason.trim(), session.csrfToken, command.keyFor(`${a.id}:${a.version}:${next}:${reason.trim()}`), new AbortController().signal)
      command.done(); setReason(''); onDirty(false); setNote(c.stateSaved); history.replaceState(null, '', `${base}/${a.id}`); fleet.retry()
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      setFailure(digitalAssetFailureText(c, apiError ?? new api.ApiError(0, 'network')))
      if (apiError?.status === 409) fleet.retry()
    } finally { setBusy(false) }
  }
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{r.vesselCode} · {content.code} · {content.name}</span>}/>
    {back}
    {session && canWrite && a.state === 'DECLARED' ? <DigitalAssetForm vesselId={r.vesselId} record={r} csrf={session.csrfToken} equipmentReadable={fleet.data.equipmentState === 'AVAILABLE'} dotted={fleet.data.dottedVersionsAllowed} onDirty={onDirty}
      onCancel={() => go(`${base}/${a.id}`)} onSaved={saved => { onDirty(false); go(`${base}/${saved}`) }}/> : <p role="alert">{a.state === 'RETIRED' ? c.invalidTransition : c.forbidden}</p>}
  </>
  const stateAction = a.state === 'DECLARED' ? 'RETIRE' as const : 'RESTORE' as const
  const showState = canWrite && (action === 'retire' && a.state === 'DECLARED' || action === 'restore' && a.state === 'RETIRED')
  const equipment = a.equipmentState === 'WITHHELD' ? c.equipmentWithheld : a.equipmentLabel ? <bdi>{a.equipmentLabel}</bdi> : content.equipmentId ? content.equipmentId.slice(0, 8) : c.none
  const fact = (label: string, value: ReactNode, size?: FieldSize): RecordFact => ({ key: label, label, value, size })
  // The same sections and columns as the form.
  const facts = [{ key: 'details', title: c.detailsTitle, items: [fact(c.vessel, vessel ? operationVesselLabel(vessel, language) : `${r.vesselCode} · ${r.vesselName}`),
    fact(c.colDeviceClass, valueOrUnknown(c, content.deviceClass, v => word(c, 'dc_', v))), fact(c.colMaker, valueOrUnknown(c, content.manufacturer)), fact(c.colModel, valueOrUnknown(c, content.model)), fact(c.colTypeApproval, valueOrUnknown(c, content.typeApproval))] },
  { key: 'connection', title: c.colConnection, items: [fact(c.colConnection, valueOrUnknown(c, content.connectionState, v => word(c, 'cs_', v))), fact(c.colSoftware, valueOrUnknown(c, content.softwareVersion)),
    fact(c.colLastVerified, valueOrUnknown(c, content.lastVerifiedOn, v => showDay(language, v))), fact(c.colZone, content.zoneName ? <bdi>{content.zoneName}</bdi> : c.none), fact(c.colItOt, valueOrUnknown(c, content.itOt, v => word(c, 'it_', v))),
    fact(c.colCriticality, content.criticality === 'UNKNOWN' ? unknownBadge(c) : word(c, 'cr_', content.criticality)), fact(c.colEquipment, equipment), fact(c.colNotes, content.notes ? <bdi>{content.notes}</bdi> : c.none, 'full')] }]
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={`${content.code} · ${content.name}`} description={<span>{reviewBadge(c, r)} {stateBadge(c, r)}</span>}
      actions={canWrite ? <>
        {a.state === 'DECLARED' && <Button variant="outline" onClick={() => go(`${base}/${a.id}/edit`)}>{pt('entity.command.edit')}</Button>}
        {a.state === 'DECLARED' && <Button variant="outline" onClick={() => go(`${base}/${a.id}?action=retire`)}>{c.retire}</Button>}
        {a.state === 'RETIRED' && <Button variant="outline" onClick={() => go(`${base}/${a.id}?action=restore`)}>{c.restore}</Button>}
      </> : undefined}/>
    {back}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
    <section aria-label={c.detailsTitle}><RecordFacts groups={facts}>
      {a.inventoryGaps.length > 0 && a.state !== 'RETIRED' && <StateMessage kind="warning" title={c.gapsTitle} data-testid="digital-asset-gaps">
        {a.inventoryGaps.map(g => (c as Record<string, string>)['gap_' + g] ?? g).join(', ')}</StateMessage>}
      <AboutNote><p>{c.boundary}</p></AboutNote>
    </RecordFacts></section>
    <InventoryRuleNote c={c} page={fleet.data} go={go}/>
    {showState && <section className="vessel-registry__section" aria-labelledby="da-state">
      <h2 id="da-state">{stateAction === 'RETIRE' ? c.retire : c.restore}</h2>
      <p>{stateAction === 'RETIRE' ? c.retireHint : c.restoreHint}</p>
      <div className="form-sheet"><div className="form-grid"><EnterpriseField htmlFor="da-reason" size="full" required label={c.reason}>
        <textarea id="da-reason" rows={3} value={reason} maxLength={2000} aria-invalid={reasonError || undefined} aria-describedby={reasonError ? 'da-reason-error' : undefined}
          onChange={e => { setReason(e.target.value); setReasonError(false); onDirty(e.target.value.trim() !== '') }}/>
        <FieldError id="da-reason-error" message={reasonError ? c.reasonRequired : null}/></EnterpriseField></div>
      <RecordFormActions label={stateAction === 'RETIRE' ? c.retire : c.restore} start={<Button variant="outline" disabled={busy} onClick={() => go(`${base}/${a.id}`)}>{pt('entity.cancel')}</Button>}
        submit={<Button variant={stateAction === 'RETIRE' ? 'destructive' : 'default'} disabled={busy} onClick={() => void changeState(stateAction)}>{stateAction === 'RETIRE' ? c.retire : c.restore}</Button>}/></div>
    </section>}
    <DigitalAssetHistory vesselId={r.vesselId} id={a.id} revision={a.revision}/>
  </>
}

function DigitalAssetHistory({ vesselId, id, revision }: { vesselId: string; id: string; revision: number }) {
  const [language] = useAppLanguage(), c = copy[language]
  const [rows, setRows] = useState<Awaited<ReturnType<typeof digitalAssetHistory>> | null>(null)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    digitalAssetHistory(vesselId, id, controller.signal).then(h => { if (!controller.signal.aborted) setRows(h) }).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [vesselId, id, revision])
  return <section className="vessel-registry__section" aria-labelledby="da-history">
    <h2 id="da-history">{c.history}</h2>
    {failed ? <p role="alert">{c.loadError}</p> : !rows ? <p role="status">{c.loading}</p> : rows.history.length === 0 ? <p>{c.historyEmpty}</p>
      : <ol className="technical-list">{rows.history.map(h => <li key={h.revision}>r{h.revision} · {word(c, 'a_', h.action)} · {word(c, 'st_', h.state)} · {new Date(h.savedAt).toLocaleString(language)}
        {h.actorIsYou ? ` · ${c.you}` : ''}{h.reason ? <> · <bdi>{h.reason}</bdi></> : null}</li>)}</ol>}
  </section>
}
