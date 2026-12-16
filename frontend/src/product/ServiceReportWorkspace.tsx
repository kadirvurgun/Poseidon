import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { patternText, type GridColumn } from '../components/patterns'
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
import { snapshot as technicalSnapshot } from './technical-api'
import { PersonRef } from './person-directory'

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
    if (/^\/app\/service-engineer-report(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setRoute(readServiceRoute(window.location)) }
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
      setPending(null); setEditor(null)
      // Receipt confirmed: keep the canonical resource identity in the URL before any re-read.
      onNavigate(href({ vessel: route.vessel, id: saved.id, list: route.list })); setLoaded(current => current ? { ...current, record: saved } : current); setAttempt(n => n + 1)
    } catch (error) {
      const kind = technicalFailure(error); setIssue(kind)
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => route.vessel && execute(freezeTechnicalCommand(method, servicePath(route.vessel, suffix), body))
  const record = loaded?.record, caps = loaded?.caps
  const editFrom = (r: ServiceReport | null): Editor => r ? { id: r.id, reportNo: r.reportNo, content: structuredClone(r.content), assetId: r.equipment?.id ?? '', workOrderId: r.workOrder?.id ?? '',
    defects: r.defects.map(d => d.id).join('\n'), evidence: r.evidence.map(e => e.id).join('\n'), record: r }
    : { id: crypto.randomUUID(), reportNo: '', content: emptyServiceContent(), assetId: '', workOrderId: '', defects: '', evidence: '', record: null }

  return <div className="product-shell enterprise-shell technical-workspace">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={route.vessel} language={language} onLanguageChange={onLanguage} onNavigate={onNavigate} title={title} mainId="service-main"/>
    <main id="service-main" tabIndex={-1} data-testid="service-engineer-report">
      <ListHeader language={language} title={title} description={<span className="technical-note">{t.srNotice}</span>} onRefresh={!route.id && !route.create ? reload : undefined} refreshDisabled={busy || offline}
        context={route.vessel && !route.id && !route.create ? <Button variant="link" onClick={() => onNavigate(page)}>{operationCopy(language).backToAll}</Button> : undefined}/>
      {offline && <TechnicalBanner issue="offline" t={t}/>}
      {pending && issue === 'offline' && <Button variant="outline" disabled={busy || offline} onClick={() => execute(pending)}>{t.retry}</Button>}
      <TechnicalBanner issue={issue === 'offline' ? null : issue} t={t} onReload={reload} missing={issue === 'incomplete' ? record?.missing : undefined}/>
      {failed ? <div role="alert" className="technical-banner"><p>{failed.status === 403 ? t.forbidden : failed.status === 0 ? t.offline : problemText(failed, t.error)}</p><Button variant="outline" onClick={reload}>{t.reload}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : loaded.list || !route.vessel ? <Reports vessel={route.vessel} list={loaded.list ?? { items: [], vessels: [], truncated: false }} t={t} language={language} go={onNavigate}/>
        : editor ? <ServiceEditor vessel={route.vessel} editor={editor} t={t} busy={busy || offline} caps={caps!} onChange={setEditor} onCancel={() => onNavigate(route.id ? href({ vessel: route.vessel, id: route.id, list: route.list }) : pathListHref(page, route))} onSave={next => {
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
    <dl className="technical-facts">
      <dt>{t.provider}</dt><dd>{c.serviceProvider ?? t.notSet}</dd><dt>{t.engineer}</dt><dd>{c.engineerName ?? t.notSet}</dd>
      <dt>{t.serviceDate}</dt><dd>{c.serviceDate ? <DateTimeText value={c.serviceDate}/> : t.notSet}</dd><dt>{t.scope}</dt><dd>{c.reasonScope ?? t.notSet}</dd>
      <dt>{t.work}</dt><dd>{c.workPerformed ?? t.notSet}</dd><dt>{t.defectsFound}</dt><dd>{c.defectsFound ?? t.notSet}</dd>
      <dt>{t.recommendations}</dt><dd>{c.recommendations ?? t.notSet}</dd><dt>{t.nextActionDue}</dt><dd>{c.nextActionDue ?? t.notSet}</dd>
    </dl>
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
    {(record.canVerify || record.canAmend) && <div className="technical-form">
      <TechnicalField label={t.reason} hint={t.minimumTen}><textarea rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></TechnicalField>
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
function ServiceEditor({ vessel, editor, t, busy, caps, onChange, onCancel, onSave }: { vessel: string; editor: Editor; t: TechnicalCopy; busy: boolean; caps: ServiceReportCapabilities;
  onChange: (value: Editor) => void; onCancel: () => void; onSave: (value: Editor) => void }) {
  const c = editor.content, equipment = useEquipmentChoices(vessel)
  const set = (patch: Partial<ServiceReportContent>) => onChange({ ...editor, content: { ...c, ...patch } })
  const text = (key: 'serviceProvider' | 'engineerName' | 'reasonScope' | 'workPerformed' | 'defectsFound' | 'recommendations', multiline = false) =>
    multiline ? <textarea rows={3} maxLength={4000} value={c[key] ?? ''} onChange={e => set({ [key]: textOrNull(e.target.value) })}/>
      : <input maxLength={200} value={c[key] ?? ''} onChange={e => set({ [key]: textOrNull(e.target.value) })}/>
  const ids = [editor.assetId, editor.workOrderId].filter(Boolean).concat(guidLines(editor.defects), guidLines(editor.evidence))
  const problems = [...!editor.record && !editor.reportNo.trim() ? [t.needReportNo] : [], ...ids.every(isGuid) ? [] : [t.badReference],
    ...c.parts.every(p => p.description.trim()) ? [] : [t.needPartDescription], ...c.measurements.every(m => m.name.trim()) ? [] : [t.needMeasurementName]]
  const valid = problems.length === 0
  return <form className="technical-panel" aria-label={editor.record ? t.edit : t.srNew} onSubmit={e => { e.preventDefault(); if (valid) onSave(editor) }}>
    {!editor.record && <TechnicalField label={t.reportNo}><input maxLength={50} value={editor.reportNo} onChange={e => onChange({ ...editor, reportNo: e.target.value })}/></TechnicalField>}
    <TechnicalField label={t.provider}>{text('serviceProvider')}</TechnicalField>
    <TechnicalField label={t.engineer}>{text('engineerName')}</TechnicalField>
    <TechnicalField label={t.serviceDate}><input type="date" value={c.serviceDate ?? ''} onChange={e => set({ serviceDate: e.target.value || null })}/></TechnicalField>
    <TechnicalField label={t.scope}>{text('reasonScope', true)}</TechnicalField>
    <TechnicalField label={t.work}>{text('workPerformed', true)}</TechnicalField>
    <h3>{t.parts}</h3>
    {c.parts.map((p, i) => <div className="technical-row" key={i}>
      <TechnicalField label={t.partDescription}><input value={p.description} onChange={e => set({ parts: c.parts.map((x, j) => j === i ? { ...x, description: e.target.value } : x) })}/></TechnicalField>
      <TechnicalField label={t.partNumber}><input value={p.partNumber ?? ''} onChange={e => set({ parts: c.parts.map((x, j) => j === i ? { ...x, partNumber: textOrNull(e.target.value) } : x) })}/></TechnicalField>
      <TechnicalField label={t.quantity}><input inputMode="decimal" value={p.quantity ?? ''} onChange={e => set({ parts: c.parts.map((x, j) => j === i ? { ...x, quantity: textOrNull(e.target.value) } : x) })}/></TechnicalField>
      <Button variant="outline" size="sm" onClick={() => set({ parts: c.parts.filter((_, j) => j !== i) })}>{t.remove}</Button></div>)}
    <Button variant="outline" size="sm" onClick={() => set({ parts: [...c.parts, { description: '', partNumber: null, quantity: null, unit: null }] })}>{t.addPart}</Button>
    <h3>{t.measurements}</h3>
    {c.measurements.map((m, i) => <div className="technical-row" key={i}>
      <TechnicalField label={t.measurementName}><input value={m.name} onChange={e => set({ measurements: c.measurements.map((x, j) => j === i ? { ...x, name: e.target.value } : x) })}/></TechnicalField>
      <TechnicalField label={t.value}><input value={m.value ?? ''} onChange={e => set({ measurements: c.measurements.map((x, j) => j === i ? { ...x, value: textOrNull(e.target.value) } : x) })}/></TechnicalField>
      <TechnicalField label={t.result}><select value={m.result ?? ''} onChange={e => set({ measurements: c.measurements.map((x, j) => j === i ? { ...x, result: e.target.value || null } : x) })}>
        <option value="">{t.unknown}</option>{measurementResults.map(r => <option key={r} value={r}>{label(t, 'mr_', r)}</option>)}</select></TechnicalField>
      <Button variant="outline" size="sm" onClick={() => set({ measurements: c.measurements.filter((_, j) => j !== i) })}>{t.remove}</Button></div>)}
    <Button variant="outline" size="sm" onClick={() => set({ measurements: [...c.measurements, { name: '', value: null, unit: null, result: null }] })}>{t.addMeasurement}</Button>
    <TechnicalField label={t.defectsFound}>{text('defectsFound', true)}</TechnicalField>
    <TechnicalField label={t.recommendations}>{text('recommendations', true)}</TechnicalField>
    <TechnicalField label={t.nextActionDue}><input type="date" value={c.nextActionDue ?? ''} onChange={e => set({ nextActionDue: e.target.value || null })}/></TechnicalField>
    <h3>{t.links}</h3>
    <TechnicalField label={t.equipmentId}><select value={editor.assetId} aria-busy={equipment.state === 'loading'} onChange={e => onChange({ ...editor, assetId: e.target.value })}>
      <option value="">{t.equipmentPick}</option>
      {equipment.state === 'ok' && equipment.items.map(a => <option key={a.id} value={a.id}>{a.text}</option>)}
      {editor.assetId && !(equipment.state === 'ok' && equipment.items.some(a => a.id === editor.assetId)) && <option value={editor.assetId}>{editor.assetId}</option>}</select>
      {equipment.state === 'ok' && equipment.items.length === 0 && <small role="note">{t.equipmentNone}</small>}
      {equipment.state === 'failed' && <small role="note">{t.equipmentUnavailable}</small>}</TechnicalField>
    {caps.canLinkWorkOrder && <TechnicalField label={t.workOrderId}><input value={editor.workOrderId} onChange={e => onChange({ ...editor, workOrderId: e.target.value.trim().toLowerCase() })}/></TechnicalField>}
    {caps.canLinkDefect && <TechnicalField label={t.defectIds}><textarea rows={2} value={editor.defects} onChange={e => onChange({ ...editor, defects: e.target.value })}/></TechnicalField>}
    {caps.canAttachEvidence && <TechnicalField label={t.evidenceIds} hint={t.evidenceUnverified}><textarea rows={2} value={editor.evidence} onChange={e => onChange({ ...editor, evidence: e.target.value })}/></TechnicalField>}
    {!valid && <div role="status" data-state="cannot-save"><p>{t.cannotSave}</p><ul>{problems.map(p => <li key={p}>{p}</li>)}</ul></div>}
    <div className="technical-actions"><Button type="submit" disabled={busy || !valid}>{t.save}</Button><Button variant="outline" disabled={busy} onClick={onCancel}>{t.cancel}</Button></div>
  </form>
}
