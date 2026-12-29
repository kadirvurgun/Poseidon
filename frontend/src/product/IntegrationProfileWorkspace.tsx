import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { formatInstant } from '../lib/datetime'
import { DeleteRecord, EntityGrid, FormActionBar, defaultGridQuery, usePatternText, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, failureKind, leaveNotice, useCommandKey, useListNotice, useRecord, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import {
  deleteProfile, draftOf, emptyDraft, erpSystems, erpTemplates, httpTypes, listProfiles, profileAuthTypes, profileBody, profileDeliveries, profileDirections, profileOptions,
  profileSchedules, profileStatuses, profileTypes, readProfile, saveProfile, setProfileStatus, testProfile,
  type DeliveryPage, type ErpTemplate, type IntegrationProfile, type ProfileDelivery, type ProfileDraft, type ProfileOptions,
} from './integration-profiles-api'

// UXF-05 (docs/tasks/ux-feedback-20261221.md, user feedback 21.12.2026 "Entegrasyonlar ekranı … profil tanımlanmalı gridde gözükmeli
// detaylar güncelle yeni sil görüntüle olmalı gerçek entegrasyon yapılabilmeli"): /app/integration-hub opens on the integration profile
// grid (search, status/type/direction filters, sort, paging; New / View / Edit / Test / Pasifleştir / Etkinleştir / Delete) → record with
// tabs Genel, Bağlantı, Eşleştirme, Olaylar → form. An enabled profile is switched off before it is edited or deleted; switching on needs
// a complete profile and a successful connection test of the same revision. The connector catalog, mapping and run screens stay as the
// advanced tools and are linked from here. Secrets are never typed here: only the name of the operator's secret store entry.
const copy = localizedCopy('IntegrationProfileWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/integration-hub'
const tabs = ['general', 'connection', 'mapping', 'events'] as const
type Tab = typeof tabs[number]

export function profileFailureText(c: Copy, error: api.ApiError | null) {
  const code = error?.code
  if (code === 'duplicate_name') return c.duplicateName
  if (code === 'profile_enabled') return c.disableFirst
  if (code === 'profile_incomplete') return c.incomplete
  if (code === 'profile_test_required') return c.testRequired
  if (code === 'test_too_frequent') return c.testTooFrequent
  if (code === 'test_not_supported') return c.testNotSupported
  if (code === 'connector_unavailable') return c.connectorUnavailable
  if (code === 'company_unavailable') return c.companyUnavailable
  if (code === 'secret_material_not_allowed') return c.secretMaterial
  if (code === 'status_unchanged') return c.statusUnchanged
  if (code === 'endpoint_not_allowed') return c.endpointNotAllowed
  if (error?.status === 400) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
const label = (c: Copy, prefix: 'type' | 'dir' | 'auth' | 'sched' | 'status' | 'event' | 'missing' | 'result' | 'delivery' | 'erp' | 'tplEntity' | 'tplDir', code: string) =>
  (c as Record<string, string>)[`${prefix}_${code}`] ?? code
const statusBadge = (c: Copy, p: IntegrationProfile) =>
  <span data-slot="badge" data-tone={p.status === 'ENABLED' ? 'success' : p.status === 'DISABLED' ? 'neutral' : 'warning'}>{label(c, 'status', p.status)}</span>
const date = (value: string | null, language: string) => value ? formatInstant(new Date(value), { locale: language }) : '—'
function testText(c: Copy, p: IntegrationProfile, language: string) {
  const t = p.lastTest
  if (!t) return c.testNever
  const outcome = t.outcome === 'OK' ? c.testOk : `${c.testFailed}: ${label(c, 'result', t.errorCode ?? 'CONNECTION_FAILED')}`
  return `${outcome} · ${date(t.at, language)}${t.current ? '' : ' · ' + c.testOutdated}`
}

export function IntegrationProfileWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="integration-profiles" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <ProfileList session={session} go={go}/>
        <AdvancedLinks c={c} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newProfile}/>
        <EntityBackLink href={base} label={c.backToList} go={go}/>
        {session && <ProfileForm record={null} csrf={session.csrfToken} onDirty={setDirty}
          onCancel={() => { setDirty(false); go(base) }} onSaved={p => { setDirty(false); go(`${base}/${p.id}`) }}/>}
      </>
      : <ProfileRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} session={session} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function AdvancedLinks({ c, go }: { c: Copy; go: (href: string) => void }) {
  const link = (href: string, text: string) => <li><a href={href} onClick={e => { e.preventDefault(); go(href) }}>{text}</a></li>
  return <section className="vessel-registry__section" aria-labelledby="ip-advanced">
    <h2 id="ip-advanced">{c.advancedTitle}</h2>
    <p className="vessel-registry__hint">{c.advancedHint}</p>
    <ul>{link('/app/connector-catalog', c.linkCatalog)}{link('/app/integration-mapping', c.linkMapping)}{link('/app/integration-events', c.linkEvents)}</ul>
  </section>
}

function ProfileList({ session, go }: { session: api.Session | null; go: (href: string) => void }) {
  const [language] = useAppLanguage(), c = copy[language]
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'name' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listProfiles(q, signal), [])
  const list = useServerList(query, load)
  const [notice, setNotice] = useListNotice()
  const command = useCommandKey()
  const columns = useMemo<GridColumn<IntegrationProfile>[]>(() => [
    { key: 'name', header: c.colName, value: r => r.name, sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{r.name}</a> },
    { key: 'company', header: c.colCompany, value: r => r.companyName },
    { key: 'connectorType', header: c.colType, value: r => label(c, 'type', r.connectorType), sortable: true,
      filter: { kind: 'select', options: profileTypes.map(value => ({ value, label: label(c, 'type', value) })) } },
    { key: 'direction', header: c.colDirection, value: r => label(c, 'dir', r.direction), sortable: true,
      filter: { kind: 'select', options: profileDirections.map(value => ({ value, label: label(c, 'dir', value) })) } },
    { key: 'status', header: c.colStatus, value: r => r.status, sortable: true, cell: r => statusBadge(c, r),
      filter: { kind: 'select', options: profileStatuses.map(value => ({ value, label: label(c, 'status', value) })) } },
    { key: 'lastTestAt', header: c.colLastTest, value: r => r.lastTest?.at ?? null, cell: r => testText(c, r, language), sortable: true },
    { key: 'updatedAt', header: c.colUpdated, value: r => r.updatedAt, cell: r => date(r.updatedAt, language), sortable: true },
  ], [c, go, language])
  const run = async (action: () => Promise<unknown>, success: string) => {
    if (!session) return
    setNotice(null)
    try { await action(); command.done(); setNotice({ tone: 'status', text: success }); list.retry() }
    catch (error) {
      if (error instanceof TestFailure) { setNotice({ tone: 'alert', text: error.text }); list.retry(); return }
      const failure = error instanceof api.ApiError ? error : null
      setNotice({ tone: 'alert', text: profileFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const status = (row: IntegrationProfile, next: 'ENABLED' | 'DISABLED') => run(() => {
    const body = { status: next, expectedVersion: row.version }
    return setProfileStatus(row.id, body, session!.csrfToken, command.keyFor(row.id + JSON.stringify(body)), new AbortController().signal)
  }, next === 'ENABLED' ? c.enabled.replace('{{name}}', row.name) : c.disabled.replace('{{name}}', row.name))
  const test = (row: IntegrationProfile) => run(async () => {
    const tested = await testProfile(row.id, session!.csrfToken, new AbortController().signal)
    if (tested.lastTest?.outcome !== 'OK') throw new TestFailure(testText(c, tested, language))
  }, c.testDone.replace('{{name}}', row.name))
  const remove = (row: IntegrationProfile) => run(() =>
    deleteProfile(row.id, row.version, session!.csrfToken, command.keyFor(`${row.id}:${row.version}`), new AbortController().signal), c.deleted.replace('{{name}}', row.name))
  const manage = list.data?.canManage ?? false
  const commands: GridCommand<IntegrationProfile>[] = [
    ...(manage ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(manage ? [
      { key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly IntegrationProfile[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canEdit ? null : c.disableFirst,
        run: (rows: readonly IntegrationProfile[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'test', kind: 'custom' as const, label: c.testConnection, selection: 'one' as const,
        disabledReason: (rows: readonly IntegrationProfile[]) => rows[0]?.canTest ? null : c.testNotSupported, run: (rows: readonly IntegrationProfile[]) => test(rows[0]) },
      { key: 'retire', kind: 'retire' as const, label: c.disable, selection: 'one' as const, hidden: (row: IntegrationProfile) => row.status !== 'ENABLED',
        confirm: (rows: readonly IntegrationProfile[]) => c.disableConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly IntegrationProfile[]) => status(rows[0], 'DISABLED') },
      { key: 'activate', kind: 'activate' as const, label: c.enable, hidden: (row: IntegrationProfile) => row.status === 'ENABLED',
        disabledReason: (rows: readonly IntegrationProfile[]) => rows[0]?.missing.length ? c.incomplete : null,
        confirm: (rows: readonly IntegrationProfile[]) => c.enableConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly IntegrationProfile[]) => status(rows[0], 'ENABLED') },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const,
        disabledReason: (rows: readonly IntegrationProfile[]) => !rows[0]?.canManage ? c.forbidden : rows[0].canDelete ? null : c.disableFirst,
        confirm: (rows: readonly IntegrationProfile[]) => c.deleteConfirm.replace('{{name}}', rows[0]?.name ?? ''), run: (rows: readonly IntegrationProfile[]) => remove(rows[0]) },
    ] : []),
  ]
  return <>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    <EntityGrid id="integration-profiles" label={c.title} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
      rowKey={r => r.id} rowLabel={r => r.name} query={query} onQueryChange={setQuery} commands={commands} selection="single"
      onOpen={r => go(`${base}/${r.id}`)} loading={list.loading} exportName="integration-profiles"
      error={list.failed ? profileFailureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
  </>
}

/** A test that reached the server but whose call failed: shown as the result, not as a request failure. */
class TestFailure extends api.ApiError {
  constructor(readonly text: string) { super(200, 'test_failed') }
}

type DraftKey = Exclude<keyof ProfileDraft, 'events'> | 'events'
function useOptions() {
  const [options, setOptions] = useState<ProfileOptions | null>(null)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    profileOptions(controller.signal).then(setOptions).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [])
  return { options, failed }
}

function ProfileForm({ record, csrf, onDirty, onCancel, onSaved }: {
  record: IntegrationProfile | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (p: IntegrationProfile) => void
}) {
  const [language] = useAppLanguage(), c = copy[language]
  const { options, failed } = useOptions()
  const [draft, setDraft] = useState<ProfileDraft>(() => record ? draftOf(record) : emptyDraft())
  const [errors, setErrors] = useState<Partial<Record<DraftKey, string>>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  useEffect(() => {
    if (!record && options?.companies.length === 1) setDraft(d => d.companyId ? d : { ...d, companyId: options.companies[0].id })
  }, [options, record])
  const set = <K extends keyof ProfileDraft>(field: K, value: ProfileDraft[K]) => {
    setDraft(d => {
      const next = { ...d, [field]: value }
      if (field === 'connectorType' && (value === 'WEBHOOK_OUT' || value === 'EMAIL')) next.direction = 'OUTBOUND'
      if (field === 'connectorType' && value !== 'WEBHOOK_OUT' && next.authType === 'HMAC_SIGNATURE') next.authType = 'NONE'
      return next
    })
    setErrors(e => ({ ...e, [field]: undefined })); onDirty(true)
  }
  const fieldText = (code: string | undefined) => code === 'required' ? c.required : code === 'length' ? c.tooLong : code === 'secret_material_not_allowed' ? c.secretMaterial
    : code === 'secret_reference_invalid' ? c.secretReferenceInvalid : code === 'not_allowed' ? c.notAllowed : code === 'connector_unavailable' ? c.connectorUnavailable
    : code === 'company_unavailable' ? c.companyUnavailable : c.invalid
  const submit = async () => {
    const next: typeof errors = {}
    const name = draft.name.trim()
    if (!name) next.name = c.required; else if (name.length < 2 || name.length > 120) next.name = c.nameLength
    if (!draft.companyId) next.companyId = c.required
    if (!draft.connectorType) next.connectorType = c.required
    const url = draft.endpointUrl.trim()
    if (url && httpTypes.includes(draft.connectorType as never) && !/^https:\/\/[^\s/]+/i.test(url)) next.endpointUrl = c.httpsOnly
    if (draft.authType !== 'NONE' && (draft.secretId.trim() || draft.secretVersion.trim()) && !(draft.secretId.trim() && draft.secretVersion.trim()))
      next[draft.secretId.trim() ? 'secretVersion' : 'secretId'] = c.required
    setErrors(next)
    if (Object.keys(next).length) return
    const body = profileBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveProfile(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); onDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fields = apiError?.errors ?? {}
      setErrors(Object.fromEntries(Object.keys(fields).map(key => [key, fieldText(fields[key]?.[0])])) as typeof errors)
      setFailure(profileFailureText(c, apiError))
    } finally { setBusy(false) }
  }
  const described = (name: DraftKey, hint?: boolean) => [hint ? `ip-${name}-hint` : '', errors[name] ? `ip-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: DraftKey, text: string, input: ReactNode, hint?: string) => <div className="form-field classification-form__field">
    <label htmlFor={`ip-${name}`}>{text}</label>{input}
    {hint && <p id={`ip-${name}-hint`} className="vessel-registry__hint">{hint}</p>}
    {errors[name] && <p id={`ip-${name}-error`} role="alert">{errors[name]}</p>}
  </div>
  const input = (name: 'name' | 'endpointUrl' | 'secretId' | 'secretVersion', max: number, hint = false) => <input id={`ip-${name}`} value={draft[name]} maxLength={max}
    autoComplete="off" spellCheck={false} aria-invalid={!!errors[name] || undefined} aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  const select = (name: 'companyId' | 'connectorType' | 'direction' | 'authType' | 'schedule' | 'catalogConnectorId' | 'erpSystem', choices: readonly { value: string; text: string }[],
    empty: string | null, disabled = false) => <select id={`ip-${name}`} value={draft[name]} disabled={disabled} aria-invalid={!!errors[name] || undefined}
      aria-describedby={described(name, true)} onChange={e => set(name, e.target.value)}>
      {empty !== null && <option value="">{empty}</option>}
      {choices.map(o => <option key={o.value} value={o.value}>{o.text}</option>)}
    </select>
  const outboundOnly = draft.connectorType === 'WEBHOOK_OUT' || draft.connectorType === 'EMAIL'
  const authChoices = profileAuthTypes.filter(a => a !== 'HMAC_SIGNATURE' || draft.connectorType === 'WEBHOOK_OUT')
  const connectors = (options?.connectors ?? []).filter(x => x.companyId === draft.companyId)
  const toggleEvent = (code: string, on: boolean) => set('events', on ? [...draft.events, code] : draft.events.filter(x => x !== code))
  const endpointHint = draft.connectorType === 'SFTP_CSV' ? c.endpointHintSftp : draft.connectorType === 'EMAIL' ? c.endpointHintEmail
    : `${options?.allowPrivateAddresses ? c.endpointHintPrivate : c.endpointHint} ${c.endpointAllowListHint}`
  return <form className="form-sheet form-sheet--card" noValidate onSubmit={e => { e.preventDefault(); void submit() }}>
    {failure && <p role="alert">{failure}</p>}
    {failed && <p role="alert">{c.optionsError}</p>}
    <fieldset className="form-grid"><legend>{c.tabGeneral}</legend>
      {field('name', c.colName, input('name', 120))}
      {field('companyId', c.colCompany, select('companyId', (options?.companies ?? []).map(x => ({ value: x.id, text: `${x.code} · ${x.name}` })), c.choose, !!record), record ? c.companyFixed : c.companyHint)}
      {field('connectorType', c.colType, select('connectorType', profileTypes.map(v => ({ value: v, text: label(c, 'type', v) })), c.choose), c.typeHint)}
      {draft.connectorType === 'ERP' && field('erpSystem', c.colErpSystem, select('erpSystem', erpSystems.map(v => ({ value: v, text: label(c, 'erp', v) })), c.notChosen), c.erpSystemHint)}
      {field('direction', c.colDirection, select('direction', profileDirections.map(v => ({ value: v, text: label(c, 'dir', v) })), null, outboundOnly), outboundOnly ? c.outboundOnly : c.directionHint)}
      {field('schedule', c.colSchedule, select('schedule', profileSchedules.map(v => ({ value: v, text: label(c, 'sched', v) })), c.notChosen), c.scheduleHint)}
      {field('notes', c.colNotes, <textarea id="ip-notes" value={draft.notes} maxLength={1000} onChange={e => set('notes', e.target.value)}/>)}
    </fieldset>
    <fieldset className="form-grid"><legend>{c.tabConnection}</legend>
      {field('endpointUrl', c.colEndpoint, input('endpointUrl', 2048, true), endpointHint)}
      {field('authType', c.colAuth, select('authType', authChoices.map(v => ({ value: v, text: label(c, 'auth', v) })), null), c.authHint)}
      {draft.authType !== 'NONE' && <>
        {field('secretId', c.colSecretId, input('secretId', 120, true), c.secretHint)}
        {field('secretVersion', c.colSecretVersion, input('secretVersion', 40, true), c.secretVersionHint)}
      </>}
    </fieldset>
    <fieldset className="form-grid"><legend>{c.tabMapping}</legend>
      {field('catalogConnectorId', c.colCatalogConnector, select('catalogConnectorId', connectors.map(x => ({ value: x.id, text: x.code })), c.notLinked), c.catalogHint)}
      {draft.direction === 'OUTBOUND' ? <div className="form-field classification-form__field" role="group" aria-labelledby="ip-events-label" aria-describedby={described('events', true)}>
        <span id="ip-events-label">{c.colEvents}</span>
        {(options?.events ?? []).map(e => <label key={e.code} className="checkbox-row">
          <input type="checkbox" checked={draft.events.includes(e.code)} onChange={x => toggleEvent(e.code, x.target.checked)}/>
          {label(c, 'event', e.code)}{!e.delivered && <span data-slot="badge" data-tone="neutral"> {c.notDeliveredYet}</span>}
        </label>)}
        <p id="ip-events-hint" className="vessel-registry__hint">{c.eventsHint}</p>
        {errors.events && <p id="ip-events-error" role="alert">{errors.events}</p>}
      </div> : <p className="vessel-registry__hint">{c.inboundNoEvents}</p>}
    </fieldset>
    {/* PO6-D form action standard: Cancel · Save side by side at the bottom right, fixed to the window. */}
    <FormActionBar label={record ? c.editTitle : c.newProfile} language={language} onCancel={onCancel} busy={busy}/>
  </form>
}

function ProfileRecord({ id, edit, session, go, onDirty }: {
  id: string; edit: boolean; session: api.Session | null; go: (href: string) => void; onDirty: (dirty: boolean) => void
}) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const load = useCallback((recordId: string, signal: AbortSignal) => readProfile(recordId, signal), [])
  const { record, setRecord, reload } = useRecord(id, load)
  const [tab, setTab] = useState<Tab>('general')
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [confirm, setConfirm] = useState<'ENABLED' | 'DISABLED' | null>(null)
  const command = useCommandKey()
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>

  const act = async (work: () => Promise<void>) => {
    if (!session) return
    setBusy(true); setFailure(null); setNote(null)
    try { await work() } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(profileFailureText(c, failed))
      if (failed?.status === 409) reload()
    } finally { setBusy(false) }
  }
  const changeStatus = (p: IntegrationProfile, status: 'ENABLED' | 'DISABLED') => act(async () => {
    const body = { status, expectedVersion: p.version }
    const updated = await setProfileStatus(p.id, body, session!.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)
    command.done(); setRecord({ state: 'ready', data: updated }); setNote(status === 'ENABLED' ? c.enabled.replace('{{name}}', p.name) : c.disabled.replace('{{name}}', p.name))
  })
  const test = (p: IntegrationProfile) => act(async () => {
    const tested = await testProfile(p.id, session!.csrfToken, new AbortController().signal)
    setRecord({ state: 'ready', data: tested }); setTab('connection')
    if (tested.lastTest?.outcome === 'OK') setNote(c.testDone.replace('{{name}}', p.name)); else setFailure(testText(c, tested, language))
  })
  const remove = (p: IntegrationProfile) => act(async () => {
    await deleteProfile(p.id, p.version, session!.csrfToken, command.keyFor(`delete:${p.id}:${p.version}`), new AbortController().signal)
    command.done(); onDirty(false); leaveNotice({ tone: 'status', text: c.deleted.replace('{{name}}', p.name) }); go(base)
  })

  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{profileFailureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const p = record.data
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.editTitle} description={<span>{p.name}</span>}/>
    {back}
    {session && p.canManage && p.canEdit ? <ProfileForm record={p} csrf={session.csrfToken} onDirty={onDirty}
      onCancel={() => { onDirty(false); go(`${base}/${p.id}`) }} onSaved={saved => { onDirty(false); go(`${base}/${saved.id}`) }}/>
      : <p role="alert">{p.canManage ? c.disableFirst : c.forbidden}</p>}
  </>
  const fact = (term: string, value: ReactNode) => <div><dt>{term}</dt><dd>{value}</dd></div>
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={p.name}
      description={<span>{statusBadge(c, p)} · {p.companyName} · {label(c, 'type', p.connectorType)}</span>}
      actions={p.canManage ? <>
        <Button variant="outline" disabled={!p.canEdit} title={p.canEdit ? undefined : c.disableFirst} onClick={() => go(`${base}/${p.id}/edit`)}>{pt('entity.command.edit')}</Button>
        <Button variant="outline" disabled={busy || !p.canTest} title={p.canTest ? undefined : c.testNotSupported} onClick={() => void test(p)}>{c.testConnection}</Button>
        {p.status === 'ENABLED'
          ? <Button variant="outline" disabled={busy} onClick={() => setConfirm('DISABLED')}>{c.disable}</Button>
          : <Button variant="outline" disabled={busy} onClick={() => setConfirm('ENABLED')}>{c.enable}</Button>}
        <DeleteRecord confirm={c.deleteConfirm.replace('{{name}}', p.name)} blocked={p.canDelete ? null : c.disableFirst} busy={busy} onDelete={() => void remove(p)} language={language}/>
      </> : undefined}/>
    {back}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
    {confirm && <div className="entity-grid__confirm" role="alertdialog" aria-label={confirm === 'ENABLED' ? c.enable : c.disable}>
      <p>{(confirm === 'ENABLED' ? c.enableConfirm : c.disableConfirm).replace('{{name}}', p.name)}</p>
      <Button size="sm" disabled={busy} onClick={() => { const next = confirm; setConfirm(null); void changeStatus(p, next) }}>{pt('entity.confirm')}</Button>
      <Button size="sm" variant="outline" disabled={busy} onClick={() => setConfirm(null)}>{pt('entity.cancel')}</Button>
    </div>}
    {p.missing.length > 0 && <p className="vessel-registry__hint" data-testid="ip-missing">{c.missingLead} {p.missing.map(m => label(c, 'missing', m)).join(', ')}</p>}
    <div role="tablist" aria-label={c.title} className="entity-tabs">
      {tabs.map(t => <button key={t} type="button" role="tab" id={`ip-tab-${t}`} aria-selected={tab === t} aria-controls={`ip-panel-${t}`}
        onClick={() => setTab(t)}>{({ general: c.tabGeneral, connection: c.tabConnection, mapping: c.tabMapping, events: c.tabEvents })[t]}</button>)}
    </div>
    <section role="tabpanel" id={`ip-panel-${tab}`} aria-labelledby={`ip-tab-${tab}`} className="vessel-registry__section">
      {tab === 'general' && <dl className="vessel-registry__facts">
        {fact(c.colName, p.name)}{fact(c.colCompany, p.companyName)}{fact(c.colType, label(c, 'type', p.connectorType))}
        {p.connectorType === 'ERP' && fact(c.colErpSystem, p.erpSystem ? label(c, 'erp', p.erpSystem) : c.notChosen)}
        {fact(c.colDirection, label(c, 'dir', p.direction))}{fact(c.colStatus, statusBadge(c, p))}
        {fact(c.colSchedule, p.schedule ? label(c, 'sched', p.schedule) : c.notChosen)}{fact(c.colNotes, p.notes ?? '—')}
        {fact(c.colUpdated, date(p.updatedAt, language))}
        {p.provenance === 'SyntheticUnverified' && fact(c.colProvenance, c.synthetic)}
      </dl>}
      {tab === 'connection' && <>
        <dl className="vessel-registry__facts">
          {fact(c.colEndpoint, p.endpointUrl ?? c.notEntered)}{p.endpointUrl && p.connectorType !== 'SFTP_CSV' && p.connectorType !== 'EMAIL' && fact(c.colEndpointListed, p.endpointListed ? c.endpointListed : c.endpointNotListed)}{fact(c.colAuth, label(c, 'auth', p.authType))}
          {p.authType !== 'NONE' && fact(c.colSecretId, p.secretId ? `${p.secretId} · ${p.secretVersion ?? ''}` : c.notEntered)}
          {p.authType !== 'NONE' && p.secretId && fact(c.colSecretState, p.secretAvailable ? c.secretAvailable : c.secretMissing)}
          {fact(c.colLastTest, testText(c, p, language))}
          {p.lastTest?.statusCode != null && fact(c.colStatusCode, String(p.lastTest.statusCode))}
          {p.lastTest?.durationMs != null && fact(c.colDuration, `${p.lastTest.durationMs} ms`)}
        </dl>
        <p className="vessel-registry__hint">{p.canTest ? c.testHint : c.testNotSupported}</p>
      </>}
      {tab === 'mapping' && <>
        <dl className="vessel-registry__facts">
          {fact(c.colCatalogConnector, p.catalogConnectorCode ?? c.notLinked)}
          {fact(c.colEvents, p.events.length ? p.events.map(e => label(c, 'event', e)).join(', ') : c.noEvents)}
        </dl>
        {p.connectorType === 'ERP' && <ErpTemplatePanel profile={p} c={c}/>}
        <p className="vessel-registry__hint">{c.mappingHint} <a href="/app/integration-mapping" onClick={e => { e.preventDefault(); go('/app/integration-mapping') }}>{c.linkMapping}</a></p>
      </>}
      {tab === 'events' && <DeliveryList id={p.id} c={c} language={language} go={go}/>}
    </section>
  </>
}

function DeliveryList({ id, c, language, go }: { id: string; c: Copy; language: Locale; go: (href: string) => void }) {
  // UXF-09: the deliveries of the profile in the standard grid (server mode: the server pages, newest first; page size and CSV of the page).
  const [query, setQuery] = useState<GridQuery>(defaultGridQuery)
  const [page, setPage] = useState<DeliveryPage | null>(null)
  const [failed, setFailed] = useState(false), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    profileDeliveries(id, (query.page - 1) * query.pageSize, controller.signal, query.pageSize).then(next => { setFailed(false); setPage(next) }).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [id, query.page, query.pageSize, attempt])
  const columns = useMemo<GridColumn<ProfileDelivery>[]>(() => [
    { key: 'eventType', header: c.colEvent, value: d => label(c, 'event', d.eventType) },
    { key: 'occurredAt', header: c.colOccurred, value: d => d.occurredAt, cell: d => date(d.occurredAt, language) },
    { key: 'state', header: c.colState, value: d => label(c, 'delivery', d.state) },
    { key: 'attempts', header: c.colAttempts, value: d => d.attempts, align: 'end' },
    { key: 'lastResult', header: c.colLastResult, value: d => d.errorCode ? label(c, 'result', d.errorCode) : d.statusCode != null ? `HTTP ${d.statusCode}` : '' },
  ], [c, language])
  return <>
    <p className="vessel-registry__hint">{c.deliveriesHint} <a href="/app/integration-events" onClick={e => { e.preventDefault(); go('/app/integration-events') }}>{c.linkEvents}</a></p>
    <EntityGrid id="integration-profile-deliveries" label={c.tabEvents} mode="server" columns={columns} rows={page?.items ?? []} total={page?.total ?? 0}
      rowKey={d => d.id} rowLabel={d => `${label(c, 'event', d.eventType)} · ${date(d.occurredAt, language)}`} query={query} onQueryChange={setQuery} selection="none" searchable={false}
      loading={!page && !failed} error={failed ? c.loadError : null} onRetry={() => { setFailed(false); setAttempt(n => n + 1) }} emptyText={c.noDeliveries}
      exportName={`integration-deliveries-${id}`} language={language}/>
  </>
}

/**
 * NP-08: the mapping template of the chosen ERP system. A template is a proposal from public vendor documentation: it is always shown as NOT verified
 * (warning tone, never green), also after a successful connection test of the profile, because no real customer system was used to check the field names.
 */
function ErpTemplatePanel({ profile, c }: { profile: IntegrationProfile; c: Copy }) {
  const [templates, setTemplates] = useState<readonly ErpTemplate[] | null>(null)
  const [failed, setFailed] = useState(false)
  const system = profile.erpSystem
  useEffect(() => {
    if (!system) return
    const controller = new AbortController()
    erpTemplates(controller.signal).then(setTemplates).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [system])
  if (!system) return <p className="vessel-registry__hint" data-testid="erp-template-choose">{c.tplChooseSystem}</p>
  if (failed) return <p role="alert">{c.tplError}</p>
  if (!templates) return <p role="status">…</p>
  const template = templates.find(t => t.system === system)
  if (!template) return <p className="vessel-registry__hint">{c.tplNone}</p>
  return <section aria-labelledby="ip-erp-template" data-testid="erp-template">
    <h3 id="ip-erp-template">{c.tplTitle}: {template.product}</h3>
    <p role="note" data-state="NOT_VERIFIED"><span data-slot="badge" data-tone="warning">{c.tplNotVerifiedBadge}</span> — {c.tplNotVerified}</p>
    <dl className="vessel-registry__facts">
      <div><dt>{c.tplApi}</dt><dd>{template.apiFamily}</dd></div>
      <div><dt>{c.tplDocs}</dt><dd>{template.documentation}</dd></div>
    </dl>
    {template.entities.map(entity => <div key={entity.entity + entity.erpObject} className="purchasing-table" role="group" aria-label={label(c, 'tplEntity', entity.entity)} tabIndex={0}>
      <h4>{label(c, 'tplEntity', entity.entity)} · <code dir="ltr">{entity.erpObject}</code> · {label(c, 'tplDir', entity.direction)}</h4>
      <table><thead><tr><th scope="col">{c.tplPoseidonField}</th><th scope="col">{c.tplErpField}</th><th scope="col">{c.tplRequired}</th><th scope="col">{c.tplNote}</th></tr></thead>
        <tbody>{entity.fields.map(f => <tr key={f.poseidonField + f.erpField}><td><code dir="ltr">{f.poseidonField}</code></td><td><code dir="ltr">{f.erpField}</code></td>
          <td>{f.required ? c.tplYes : c.tplNo}</td><td>{f.note ?? '—'}</td></tr>)}</tbody></table>
    </div>)}
  </section>
}
