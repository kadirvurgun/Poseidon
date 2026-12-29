import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { invalidProps, patternText, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, useFormAttempt, type GridColumn } from '../components/patterns'
import { isGuid } from './identifiers'
import { decodeServiceReport, emptyServiceContent, freezeTechnicalCommand, measurementResults, sendTechnicalCommand, servicePath, technicalApi, technicalFailure,
  textOrNull, type ServiceReport, type ServiceReportCapabilities, type ServiceReportContent, type ServiceReportPage, type TechnicalAttempt, type TechnicalIssue } from './technical-records-api'
import { label, technicalCopy, type TechnicalCopy } from './DefectLifecyclePanel'
import { RecordHead } from './OperationRecordView'
import { pathListHref, pathOpener, pathRecordHref, readPathRecord, type ListState } from './operation-record-route'
import { TechnicalBanner, TechnicalField } from './TechnicalRecordParts'
import './technical-records.css'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { problemText } from './request-problem'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo } from './app-navigation';
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { useNoticeFocus } from './FormField'
import { snapshot as technicalSnapshot } from './technical-api'
import { PersonRef } from './person-directory'
import { DefectPicker, EvidenceFilePicker, WorkOrderPicker } from './ServiceReportLinkPickers'

// DEV-103 / T-PMS2-001 Service & Engineer Report (18.01 row 104; 59.04 service-engineer-report).
// Verification is a human record by a non-author; server state is authoritative and history is immutable.
export type ServiceRoute = { vessel: string | null; id: string | null; create?: boolean; mode?: 'edit'; list?: ListState }
export function readServiceRoute(location: { pathname: string; search: string }): ServiceRoute {
  const match = /^\/app\/service-engineer-report(?:\/([0-9a-fA-F-]{36}))?\/?$/.exec(location.pathname)
  const params = new URLSearchParams(location.search), id = params.get('id')
  const vessel = match?.[1] && isGuid(match[1].toLowerCase()) ? match[1].toLowerCase() : null
  // OP-02: ?new=1 on a vessel opens the empty report form (the all-vessel list asks for the vessel first).
  const create = !!vessel && !id && params.get('new') === '1', record = vessel && id && isGuid(id.toLowerCase()) ? id.toLowerCase() : null
  // UX-OPS-GRID: the form of a report has its own address and the list keeps its query beside the record opened from it.
  const { mode, list } = readPathRecord(params, record)
  return { vessel, id: record, ...(create ? { create } : {}), ...(mode === 'edit' ? { mode } : {}), ...(list ? { list } : {}) }
}
const page = '/app/service-engineer-report', href = (route: ServiceRoute) => pathRecordHref(page, route)
export const guidLines = (value: string) => value.split(/\r?\n/).map(x => x.trim().toLowerCase()).filter(Boolean)

export function ServiceReportWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readServiceRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readServiceRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/service-engineer-report(?:\/|$|\?)/.test(target)) leaveThen(() => { window.history.pushState(null, '', target); setRoute(readServiceRoute(window.location)) })
    else navigateTo(target)
  }, [])
  return <ServiceSurface key={`${route.vessel ?? 'fleet'}:${route.id ?? ''}:${route.create ? 'new' : route.mode ?? ''}`} route={route} language={language} onLanguage={setLanguage} onNavigate={navigate}/>
}

type FleetRow = ServiceReportPage['items'][number]
type Loaded = { user: Session; caps?: ServiceReportCapabilities; page?: ServiceReportPage; record?: ServiceReport
  list?: { items: FleetRow[]; vessels: ServiceReportPage['vessels']; truncated: boolean } }
type Editor = { id: string; reportNo: string; content: ServiceReportContent; assetId: string; workOrderId: string; defects: string; evidence: string; record: ServiceReport | null }

function ServiceSurface({ route, language, onLanguage, onNavigate }: { route: ServiceRoute; language: AppLocale; onLanguage: (value: AppLocale) => void; onNavigate: (href: string) => void }) {
  const t = technicalCopy[language]
  const title = localizedText(language, 'pairs.m_8c3e1f0a5d2b7c42')
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [editor, setEditor] = useState<Editor | null>(null), [issue, setIssue] = useState<TechnicalIssue>(null), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<TechnicalAttempt | null>(null), [offline, setOffline] = useState(typeof navigator !== 'undefined' && navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      const user = await readSession(controller.signal)
      const vessel = route.vessel
      if (!vessel || !route.id && !route.create) {
        // At most eight pages are read; past it the vessel filter narrows the list.
        const read = (offset: number) => vessel ? technicalApi.serviceList(vessel, offset, controller.signal) : technicalApi.serviceListAll(offset, controller.signal)
        const items: FleetRow[] = []; let next = await read(0), pages = 1; items.push(...next.items)
        while (next.hasMore && pages < 8) { next = await read(items.length); items.push(...next.items); pages++ }
        return { user, list: { items, vessels: next.vessels, truncated: next.hasMore } } as Loaded
      }
      const [caps, record] = await Promise.all([technicalApi.serviceCapabilities(vessel, controller.signal), route.id ? technicalApi.serviceRead(vessel, route.id, controller.signal) : undefined])
      return { user, caps, record } as Loaded
    })().then(value => { if (!controller.signal.aborted) { setFailed(null); setLoaded(value)
      if (route.create && value.caps?.canWrite) setEditor(current => current ?? editFrom(null))
      if (route.mode === 'edit' && value.record?.canEdit) setEditor(current => current ?? editFrom(value.record!)) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.vessel, route.id, route.create, route.mode, attempt])
  const reload = () => { setFailed(null); setIssue(null); setPending(null); setEditor(null); setAttempt(n => n + 1) }

  const execute = async (frozen: TechnicalAttempt) => {
    if (!loaded?.user.csrfToken || !route.vessel) return
    setBusy(true); setPending(frozen); setIssue(null)
    try {
      const saved = decodeServiceReport(await sendTechnicalCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal), route.vessel)
      setPending(null); setEditor(null); releaseLeaveGuards()
      // Receipt confirmed: keep the canonical resource identity in the URL before any re-read.
      onNavigate(href({ vessel: route.vessel, id: saved.id, list: route.list })); setLoaded(current => current ? { ...current, record: saved } : current); setAttempt(n => n + 1)
    } catch (error) {
      const kind = technicalFailure(error); setIssue(kind)
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => route.vessel && execute(freezeTechnicalCommand(method, servicePath(route.vessel, suffix), body))
  const record = loaded?.record, caps = loaded?.caps
  const notice = useNoticeFocus(issue === 'offline' ? null : issue)
  const editFrom = (r: ServiceReport | null): Editor => r ? { id: r.id, reportNo: r.reportNo, content: structuredClone(r.content), assetId: r.equipment?.id ?? '', workOrderId: r.workOrder?.id ?? '',
    defects: r.defects.map(d => d.id).join('\n'), evidence: r.evidence.map(e => e.id).join('\n'), record: r }
    : { id: crypto.randomUUID(), reportNo: '', content: emptyServiceContent(), assetId: '', workOrderId: '', defects: '', evidence: '', record: null }

  return <div className="product-shell enterprise-shell technical-workspace">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={route.vessel} language={language} onLanguageChange={onLanguage} onNavigate={onNavigate} title={title} mainId="service-main"/>
    <main id="service-main" tabIndex={-1} data-testid="service-engineer-report">
      <ListHeader language={language} title={title} description={<span className="technical-note">{t.srNotice}</span>} note="serviceReport" onRefresh={!route.id && !route.create ? reload : undefined} refreshDisabled={busy || offline}
        context={route.vessel && !route.id && !route.create ? <Button variant="link" onClick={() => onNavigate(page)}>{operationCopy(language).backToAll}</Button> : undefined}/>
      {offline && <TechnicalBanner issue="offline" t={t}/>}
      {pending && issue === 'offline' && <Button variant="outline" disabled={busy || offline} onClick={() => execute(pending)}>{t.retry}</Button>}
      <div ref={notice} tabIndex={-1}><TechnicalBanner issue={issue === 'offline' ? null : issue} t={t} onReload={() => leaveThen(reload)} missing={issue === 'incomplete' ? record?.missing : undefined}/></div>
      {failed ? <div role="alert" className="technical-banner"><p>{failed.status === 403 ? t.forbidden : failed.status === 0 ? t.offline : problemText(failed, t.error)}</p><Button variant="outline" onClick={reload}>{t.reload}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : loaded.list || !route.vessel ? <Reports vessel={route.vessel} list={loaded.list ?? { items: [], vessels: [], truncated: false }} t={t} language={language} go={onNavigate}/>
        : editor ? <ServiceEditor vessel={route.vessel} language={language} csrf={loaded.user.csrfToken ?? null} editor={editor} t={t} busy={busy || offline} caps={caps!} onChange={setEditor} onCancel={() => onNavigate(route.id ? href({ vessel: route.vessel, id: route.id, list: route.list }) : pathListHref(page, route))} onSave={next => {
            const links = { assetId: textOrNull(next.assetId), workOrderId: textOrNull(next.workOrderId), defectIds: guidLines(next.defects), evidenceFileIds: guidLines(next.evidence) }
            if (next.record) command('PUT', '/' + next.record.id, { expectedVersion: next.record.version, content: next.content, links })
            else command('POST', '', { id: next.id, reportNo: next.reportNo, content: next.content, links })
          }}/>
        : route.create || !record ? <RecordHead language={language} nav={{ back: pathListHref(page, route), go: onNavigate }} title={title} badges={<span role="alert">{t.forbidden}</span>}/>
        : <ServiceDetail record={record} t={t} language={language} nav={{ back: pathListHref(page, route), go: onNavigate }} busy={busy || offline} onEdit={() => onNavigate(href({ vessel: route.vessel, id: record.id, mode: 'edit', list: route.list }))} onCommand={command}/>}
    </main>
  </div>
}

// The reports of every vessel, or of the chosen one, in the same grid.
function Reports({ vessel, list, t, language, go }: { vessel: string | null; list: NonNullable<Loaded['list']>; t: TechnicalCopy; language: AppLocale; go: (href: string) => void }) {
  const o = operationCopy(language), open = pathOpener(page, vessel, go)
  const columns: GridColumn<FleetRow>[] = [
    { key: 'reportNo', keep: true, header: t.reportNo, value: r => r.reportNo, sortable: true },
    { key: 'provider', header: t.provider, value: r => r.serviceProvider, cell: r => r.serviceProvider ?? t.notSet },
    { key: 'date', header: t.serviceDate, value: r => r.serviceDate, sortable: true, cell: r => r.serviceDate ? <DateTimeText value={r.serviceDate}/> : t.notSet },
    { key: 'savedAt', header: o.savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
    { key: 'state', keep: true, header: patternText('status'), value: r => r.state, cell: r => <Badge tone="neutral" data-state={r.state}>{label(t, 'ss_', r.state)}</Badge>,
      filter: { kind: 'select', options: [...new Set(list.items.map(r => r.state))].map(s => ({ value: s, label: label(t, 'ss_', s) })) } },
  ]
  return <OperationGrid id="service-engineer-report" label={t.srList} language={language} rows={list.items} vessels={list.vessels.filter(v => vessel === null || v.id === vessel)} columns={columns}
    rowLabel={r => `${r.reportNo} ${r.vesselCode}`} truncated={list.truncated} emptyText={t.srEmpty}
    onOpen={r => open(r.vesselId, r.id)} onNew={v => open(v, 'new')} extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') }]}
    onVessel={vessel === null ? v => go(`${page}/${v}`) : undefined}/>
}

function ServiceDetail({ record, t, language, nav, busy, onEdit, onCommand }: { record: ServiceReport; t: TechnicalCopy; language: AppLocale; nav: { back: string; go: (href: string) => void }; busy: boolean; onEdit: () => void;
  onCommand: (method: 'POST' | 'PUT', suffix: string, body: unknown) => void }) {
  const [reason, setReason] = useState('')
  const c = record.content
  const reasonOk = reason.trim().length >= 10
  return <section className="technical-panel" aria-label={record.reportNo}>
    <RecordHead language={language} nav={nav} title={record.reportNo} edit={record.canEdit && !busy ? onEdit : null}/>
    <div className="technical-status"><Badge tone="neutral" data-state={record.state}>{label(t, 'ss_', record.state)}</Badge>
      <Badge tone={record.verificationState === 'VERIFIED' ? 'neutral' : 'warning'} data-verification={record.verificationState}>{label(t, 'vs_', record.verificationState)}</Badge>
      <span>r{record.revision}</span></div>
    <RecordFacts groups={[{ title: patternText('details'), items: [{ label: t.serviceDate, size: 'short', value: c.serviceDate ? <DateTimeText value={c.serviceDate}/> : t.notSet }, { label: t.provider, rowStart: true, value: c.serviceProvider ?? t.notSet },
        { label: t.engineer, value: c.engineerName ?? t.notSet }, { label: t.scope, size: 'full', value: c.reasonScope ?? t.notSet }, { label: t.work, size: 'full', value: c.workPerformed ?? t.notSet },
        { label: t.defectsFound, size: 'full', value: c.defectsFound ?? t.notSet }, { label: t.recommendations, size: 'full', value: c.recommendations ?? t.notSet },
        { label: t.nextActionDue, size: 'short', value: c.nextActionDue ? <DateTimeText value={c.nextActionDue}/> : t.notSet }] }]}/>
    <h3>{t.parts}</h3>{c.parts.length === 0 ? <p>{t.notSet}</p> : <ul>{c.parts.map((p, i) => <li key={i}>{p.description} {p.partNumber && <SystemValue value={p.partNumber}/>} {p.quantity ?? ''} {p.unit ?? ''}</li>)}</ul>}
    <h3>{t.measurements}</h3>{c.measurements.length === 0 ? <p>{t.notSet}</p> : <ul>{c.measurements.map((m, i) => <li key={i}>{presentTitle(m.name)}: {m.value ?? t.notSet} {m.unit ?? ''}{m.result && <> · {label(t, 'mr_', m.result)}</>}</li>)}</ul>}
    <h3>{t.links}</h3><ul>
      {record.equipment && <li>{t.equipmentId}: <SystemValue value={record.equipment.id}/> r{record.equipment.revision} · {label(t, 'cu_', record.equipment.currency)}</li>}
      {record.workOrder && <li>{t.workOrderId}: <SystemValue value={record.workOrder.id}/> r{record.workOrder.revision} · {label(t, 'cu_', record.workOrder.currency)}</li>}
      {record.defects.map(d => <li key={d.id}>{t.defectLink}: <SystemValue value={d.id}/> r{d.revision} · {label(t, 'cu_', d.currency)}</li>)}
      {record.evidence.map(e => <li key={e.id}>{t.evidence}: <SystemValue value={e.id}/> r{e.revision} · {t.evidenceUnverified}</li>)}
    </ul>
    {record.missing.length > 0 && <><h3>{t.missing}</h3><ul>{record.missing.map(m => <li key={m}><SystemValue value={m}/></li>)}</ul></>}
    <div className="technical-actions">
      {record.canEdit && <Button disabled={busy || !record.canSubmit} onClick={() => onCommand('POST', `/${record.id}/submit`, { expectedVersion: record.version, contentHash: record.hash })}>{t.submitReport}</Button>}
    </div>
    {(record.canVerify || record.canAmend) && <div className="technical-form form-sheet">
      <div className="form-grid"><TechnicalField size="full" required label={t.reason} hint={t.minimumTen}><textarea rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></TechnicalField></div>
      <div className="technical-actions">
        {record.canVerify && <Button disabled={busy || !reasonOk} onClick={() => onCommand('POST', `/${record.id}/verify`, { expectedVersion: record.version, contentHash: record.hash, decision: 'VERIFY', reason })}>{t.verifyReport}</Button>}
        {record.canVerify && <Button variant="outline" disabled={busy || !reasonOk} onClick={() => onCommand('POST', `/${record.id}/verify`, { expectedVersion: record.version, contentHash: record.hash, decision: 'RETURN', reason })}>{t.returnReport}</Button>}
        {record.canAmend && <Button variant="outline" disabled={busy || !reasonOk} onClick={() => onCommand('POST', `/${record.id}/amend`, { expectedVersion: record.version, reason })}>{t.amend}</Button>}
      </div></div>}
    {record.verifications.length > 0 && <><h3>{t.verification}</h3><ul>{record.verifications.map(v => <li key={v.id}>{label(t, 'dc_', v.decision)} · r{v.revision} · <PersonRef id={v.actorId}/> · <DateTimeText value={v.decidedAt}/><p className="technical-text">{v.reason}</p></li>)}</ul></>}
    <h3>{t.revisions}</h3><ol className="technical-records">{record.revisions.map(r => <li key={r.revision}>r{r.revision} · {label(t, 'ss_', r.state)} · <SystemValue value={r.reasonCode}/> · <DateTimeText value={r.savedAt}/></li>)}</ol>
  </section>
}

// UAT2 T14: equipment was linked by typing a raw UUID and Save stayed silently disabled. The equipment of the vessel is
// offered as a list (name and code), and a disabled Save names what is still wrong.
type EquipmentChoice = { state: 'loading' } | { state: 'ok'; items: { id: string; text: string }[] } | { state: 'failed' }
function useEquipmentChoices(vessel: string): EquipmentChoice {
  const [choice, setChoice] = useState<EquipmentChoice>({ state: 'loading' })
  useEffect(() => {
    const c = new AbortController()
    technicalSnapshot(vessel, c.signal).then(s => setChoice({ state: 'ok', items: s.items.map(a => ({ id: a.id, text: [a.name, a.code].filter(Boolean).join(' · ') || a.level }))
      .sort((a, b) => a.text.localeCompare(b.text)) }), () => { if (!c.signal.aborted) setChoice({ state: 'failed' }) })
    return () => c.abort()
  }, [vessel])
  return choice
}
function ServiceEditor({ vessel, language, csrf, editor, t, busy, caps, onChange, onCancel, onSave }: { vessel: string; language: AppLocale; csrf: string | null; editor: Editor; t: TechnicalCopy; busy: boolean; caps: ServiceReportCapabilities;
  onChange: (value: Editor) => void; onCancel: () => void; onSave: (value: Editor) => void }) {
  const c = editor.content, equipment = useEquipmentChoices(vessel)
  const set = (patch: Partial<ServiceReportContent>) => onChange({ ...editor, content: { ...c, ...patch } })
  const text = (key: 'serviceProvider' | 'engineerName' | 'reasonScope' | 'workPerformed' | 'defectsFound' | 'recommendations', multiline = false) =>
    multiline ? <textarea rows={3} maxLength={4000} value={c[key] ?? ''} onChange={e => set({ [key]: textOrNull(e.target.value) })}/>
      : <input maxLength={200} value={c[key] ?? ''} onChange={e => set({ [key]: textOrNull(e.target.value) })}/>
  const badLinks = [...editor.assetId && !isGuid(editor.assetId) ? ['service-equipment'] : [], ...editor.workOrderId && !isGuid(editor.workOrderId) ? ['service-work-order'] : [],
    ...guidLines(editor.defects).every(isGuid) ? [] : ['service-defects'], ...guidLines(editor.evidence).every(isGuid) ? [] : ['service-evidence']]
  const noPart = c.parts.findIndex(p => !p.description.trim()), noMeasurement = c.measurements.findIndex(m => !m.name.trim())
  // DESIGN-06: each rule that a save must meet, with the field that answers it (the bar leads to the first one). In the order of the form.
  const problems = [...!editor.record && !editor.reportNo.trim() ? [{ fieldId: 'service-report-no', label: t.reportNo, message: t.needReportNo }] : [],
    ...noPart >= 0 ? [{ fieldId: `service-part-${noPart}`, label: t.partDescription, message: t.needPartDescription }] : [],
    ...noMeasurement >= 0 ? [{ fieldId: `service-measurement-${noMeasurement}`, label: t.measurementName, message: t.needMeasurementName }] : [],
    ...badLinks.length ? [{ fieldId: badLinks[0], label: t.links, message: t.badReference }] : []]
  const check = useFormAttempt(problems), errorOf = (id: string) => ({ id: `${id}-error`, message: check.of(id) }), invalid = (id: string) => invalidProps(check.of(id), `${id}-error`), wrong = (id: string) => badLinks.includes(id) || undefined
  const [first] = useState(() => JSON.stringify(editor)), guard = useLeaveGuard(JSON.stringify(editor) !== first)
  const part = (i: number, patch: Partial<ServiceReportContent['parts'][number]>) => set({ parts: c.parts.map((x, j) => j === i ? { ...x, ...patch } : x) })
  const measurement = (i: number, patch: Partial<ServiceReportContent['measurements'][number]>) => set({ measurements: c.measurements.map((x, j) => j === i ? { ...x, ...patch } : x) })
  const row = (name: string, i: number, remove: () => void, fields: ReactNode) => <div className="form-row" role="group" aria-label={`${name} ${i + 1}`} key={i}>
    <div className="form-grid">{fields}</div><div className="form-row__tail"><Button type="button" variant="ghost" size="sm" aria-label={`${t.remove}: ${name} ${i + 1}`} onClick={remove}>{t.remove}</Button></div></div>
  const title = editor.record ? `${t.edit} · ${editor.record.reportNo}` : t.srNew
  return <RecordForm columns label={title} title={title} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" aria-label={editor.record ? t.edit : t.srNew} noValidate onSubmit={e => { e.preventDefault(); if (!busy && check.pass()) onSave(editor) }}>{guard}
    <RecordFormSection columns title={patternText('details')}>
      {!editor.record && <TechnicalField size="short" required label={t.reportNo} error={errorOf('service-report-no')}><input id="service-report-no" {...invalid('service-report-no')} maxLength={50} value={editor.reportNo} onChange={e => onChange({ ...editor, reportNo: e.target.value })}/></TechnicalField>}
      <TechnicalField size="short" label={t.serviceDate}><input type="date" value={c.serviceDate ?? ''} onChange={e => set({ serviceDate: e.target.value || null })}/></TechnicalField>
      <TechnicalField rowStart label={t.provider}>{text('serviceProvider')}</TechnicalField>
      <TechnicalField label={t.engineer}>{text('engineerName')}</TechnicalField>
      <TechnicalField size="full" label={t.scope}>{text('reasonScope', true)}</TechnicalField>
      <TechnicalField size="full" label={t.work}>{text('workPerformed', true)}</TechnicalField>
      <TechnicalField size="full" label={t.defectsFound}>{text('defectsFound', true)}</TechnicalField>
      <TechnicalField size="full" label={t.recommendations}>{text('recommendations', true)}</TechnicalField>
      <TechnicalField size="short" label={t.nextActionDue}><input type="date" value={c.nextActionDue ?? ''} onChange={e => set({ nextActionDue: e.target.value || null })}/></TechnicalField>
    </RecordFormSection>
    <RecordFormSection columns="rows" title={t.parts}>
      {c.parts.map((p, i) => row(t.parts, i, () => set({ parts: c.parts.filter((_, j) => j !== i) }), <>
        <TechnicalField required label={t.partDescription} error={errorOf(`service-part-${i}`)}><input id={`service-part-${i}`} {...invalid(`service-part-${i}`)} value={p.description} onChange={e => part(i, { description: e.target.value })}/></TechnicalField>
        <TechnicalField size="short" label={t.partNumber}><input value={p.partNumber ?? ''} onChange={e => part(i, { partNumber: textOrNull(e.target.value) })}/></TechnicalField>
        <TechnicalField size="short" label={t.quantity}><input inputMode="decimal" value={p.quantity ?? ''} onChange={e => part(i, { quantity: textOrNull(e.target.value) })}/></TechnicalField></>))}
      <div><Button type="button" variant="outline" size="sm" onClick={() => set({ parts: [...c.parts, { description: '', partNumber: null, quantity: null, unit: null }] })}>{t.addPart}</Button></div>
    </RecordFormSection>
    <RecordFormSection columns="rows" title={t.measurements}>
      {c.measurements.map((m, i) => row(t.measurementName, i, () => set({ measurements: c.measurements.filter((_, j) => j !== i) }), <>
        <TechnicalField required label={t.measurementName} error={errorOf(`service-measurement-${i}`)}><input id={`service-measurement-${i}`} {...invalid(`service-measurement-${i}`)} value={m.name} onChange={e => measurement(i, { name: e.target.value })}/></TechnicalField>
        <TechnicalField size="short" label={t.value}><input value={m.value ?? ''} onChange={e => measurement(i, { value: textOrNull(e.target.value) })}/></TechnicalField>
        <TechnicalField size="short" label={t.result}><select value={m.result ?? ''} onChange={e => measurement(i, { result: e.target.value || null })}>
          <option value="">{t.unknown}</option>{measurementResults.map(r => <option key={r} value={r}>{label(t, 'mr_', r)}</option>)}</select></TechnicalField></>))}
      <div><Button type="button" variant="outline" size="sm" onClick={() => set({ measurements: [...c.measurements, { name: '', value: null, unit: null, result: null }] })}>{t.addMeasurement}</Button></div>
    </RecordFormSection>
    <RecordFormSection columns title={t.links}>
      <TechnicalField label={t.equipmentId}><select id="service-equipment" aria-invalid={wrong('service-equipment')} value={editor.assetId} aria-busy={equipment.state === 'loading'} onChange={e => onChange({ ...editor, assetId: e.target.value })}>
        <option value="">{t.equipmentPick}</option>
        {equipment.state === 'ok' && equipment.items.map(a => <option key={a.id} value={a.id}>{a.text}</option>)}
        {editor.assetId && !(equipment.state === 'ok' && equipment.items.some(a => a.id === editor.assetId)) && <option value={editor.assetId}>{editor.assetId}</option>}</select>
        {equipment.state === 'ok' && equipment.items.length === 0 && <small role="note">{t.equipmentNone}</small>}
        {equipment.state === 'failed' && <small role="note">{t.equipmentUnavailable}</small>}</TechnicalField>
      {/* UAT-QA-019: chosen from the vessel's records and files, never typed identifiers. */}
      {caps.canLinkWorkOrder && <div className="technical-field risk-field"><span>{t.workOrderId}</span><WorkOrderPicker id="service-work-order" label={t.workOrderId} vessel={vessel} language={language} invalid={wrong('service-work-order')} value={editor.workOrderId} onChange={v => onChange({ ...editor, workOrderId: v.toLowerCase() })}/></div>}
      {caps.canLinkDefect && <div className="technical-field risk-field" data-size="full"><span>{t.defectIds}</span><DefectPicker id="service-defects" label={t.defectIds} vessel={vessel} language={language} value={guidLines(editor.defects)} onChange={ids => onChange({ ...editor, defects: ids.join('\n') })}/></div>}
      {caps.canAttachEvidence && <div className="technical-field risk-field" data-size="full"><span>{t.evidenceIds}</span><EvidenceFilePicker id="service-evidence" label={t.evidenceIds} vessel={vessel} language={language} csrf={csrf} value={guidLines(editor.evidence)} onChange={ids => onChange({ ...editor, evidence: ids.join('\n') })}/><small>{t.evidenceUnverified}</small></div>}
    </RecordFormSection>
    <RecordFormActions sticky label={title} problems={check.shown} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{t.cancel}</Button>} submit={<Button type="submit" disabled={busy}>{t.save}</Button>}/>
  </form></RecordForm>
}
