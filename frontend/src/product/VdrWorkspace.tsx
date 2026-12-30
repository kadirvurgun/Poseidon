import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from 'react'
import type { GridColumn } from '../components/patterns'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { EntityBackLink, EntityWorkspace, useCommandKey } from './EntityWorkspace'
import { isGuid } from './identifiers'
import { ListGrid, occurring } from './ListGrid'
import {
  addEntry, addStatement, aiLabel, applicabilities, askAiSummary, decideIntake, decideSetting, proposeSetting, readExport, readIntakes, readSettings, sendIntake, assessApplicability, checkPackage, decideReview, deviceStatuses, entrySources, hasZone, isSha256, linkTugJob, openTask, planTest, readCase, readCases, readDashboard,
  readDevice, readFleet, readTimeline, recordTest, registerPackage, saveDevice, saveReview, supports, testResults, timeQualities,
  type AiSummary, type Intake, type SettingContent, type SettingRevision, type Settings,
  type Case, type CaseRow, type Channel, type Dashboard, type DeviceView, type Fleet, type FleetRow, type Task, type Timeline,
} from './vdr-api'
import { AboutNote } from '../components/patterns/AboutNote'

// PS-VDR-AN-01 Phase 1 (test-po/5, screens E01-E07): "Seyir kayıtları (VDR)". E01 fleet device list and the device profile with its annual
// test, E02-E05 the preservation task, packages, timeline and review of one safety event, E07 the DPA dashboard. Boundaries shown on the
// page: POSEIDON never commands the recorder and never receives audio. Phases 2-3 (G22, opened by the product owner 23.12.2026, expert
// verification pending): automatic intake of an onboard export and the AI draft summary are company settings, off until a second person
// approves; an intake stays "automatically received, not reviewed" until a person decides, and the draft is labelled as not an assessment. "No device" never becomes an exemption; an unverified channel or a test without certificate is never shown green.
const copy = localizedCopy('VdrWorkspace_tsx_copy')
type Copy = typeof copy['tr']
const base = '/app/vdr'
type Tab = 'fleet' | 'cases' | 'intakes' | 'dashboard' | 'settings'
const tabs0 = ['fleet', 'cases', 'intakes', 'dashboard', 'settings'] as const
const word = (c: Copy, prefix: string, value: string | null | undefined) => value == null ? c.unknown : (c as Record<string, string>)[prefix + value] ?? value
const opt = (v: string) => v.trim() === '' ? null : v.trim()
const tone = (value: string) => ['CONFIRMATION_VERIFIED', 'READY_FOR_REVIEW', 'VERIFIED', 'PLANNED', 'PRESENT', 'APPROVED', 'HUMAN_REVIEWED'].includes(value) ? 'neutral'
  : ['NOT_PRESERVED', 'QUARANTINED', 'OVERDUE', 'FAILED', 'ABSENT', 'RETURNED', 'REJECTED'].includes(value) ? 'danger' : 'warning'
function Badge({ c, prefix, value }: { c: Copy; prefix: string; value: string | null }) {
  return <span className="status-badge" data-tone={value ? tone(value) : 'warning'} data-value={value ?? 'UNKNOWN'}>{word(c, prefix, value)}</span>
}
export function vdrFailureText(c: Copy, error: unknown) {
  if (!(error instanceof api.ApiError)) return c.failed
  if (error.status === 0 || error.code === 'network') return c.offline
  const known = (c as Record<string, string>)['err_' + error.code]
  if (known) return known
  if (error.status === 403) return c.err_permission_denied
  if (error.status === 404) return c.notFound
  if (error.status === 409) return c.err_version_conflict
  if (error.errors && Object.keys(error.errors).length) return `${c.invalid} (${Object.keys(error.errors).join(', ')})`
  return c.failed
}
function useRead<T>(load: (signal: AbortSignal) => Promise<T>, deps: readonly unknown[]) {
  const [state, setState] = useState<{ data: T | null; error: unknown }>({ data: null, error: null }), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    load(controller.signal).then(data => { if (!controller.signal.aborted) setState({ data, error: null }) })
      .catch(error => { if (!controller.signal.aborted) setState(s => ({ data: s.data, error })) })
    return () => controller.abort()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [...deps, attempt])
  return { ...state, set: (data: T) => setState({ data, error: null }), retry: () => setAttempt(n => n + 1) }
}
function ReadFailure({ c, error, retry }: { c: Copy; error: unknown; retry: () => void }) {
  return <StateMessage kind="error" title={c.failedTitle} actions={<Button type="button" variant="outline" onClick={retry}>{c.retry}</Button>}>{vdrFailureText(c, error)}</StateMessage>
}

export function VdrWorkspace() {
  return <EntityWorkspace base={base} title={copy.tr.title} testId="vdr" notFound={copy.tr.invalidAddress}>
    {({ route, session, language, go }) => {
      const c = copy[language], search = new URLSearchParams(window.location.search), vessel = search.get('vessel')?.toLowerCase() ?? null
      if (route.view === 'record') return vessel && isGuid(vessel) ? <CaseView key={route.id} c={c} language={language} vesselId={vessel} caseId={route.id} csrf={session?.csrfToken ?? null} go={go}/>
        : <StateMessage kind="not-found" title={c.invalidAddress}>{c.invalidAddressText}</StateMessage>
      if (route.view !== 'list') return <StateMessage kind="not-found" title={c.invalidAddress}>{c.invalidAddressText}</StateMessage>
      const tab = tabs0.find(t => t === search.get('tab')) ?? 'fleet', device = search.get('device')?.toLowerCase() ?? null
      return <Home c={c} language={language} tab={tab} device={device && isGuid(device) ? device : null} csrf={session?.csrfToken ?? null} go={go}/>
    }}
  </EntityWorkspace>
}

function Boundary({ c }: { c: Copy }) {
  return <AboutNote><p data-testid="vdr-boundary"><strong>{c.boundaryTitle}</strong> {c.boundary} <span data-testid="vdr-phases">{c.phasesOff}</span></p></AboutNote>
}

function Home({ c, language, tab, device, csrf, go }: { c: Copy; language: Locale; tab: Tab; device: string | null; csrf: string | null; go: (href: string) => void }) {
  const link = (t: Tab) => `${base}?tab=${t}`
  return <section className="entity-workspace" aria-labelledby="vdr-title">
    <header className="entity-workspace__header"><p className="eyebrow">{c.eyebrow}</p><h1 id="vdr-title">{c.title}</h1><p>{c.intro}</p></header>
    <Boundary c={c}/>
    <nav role="tablist" aria-label={c.title} className="tab-row">
      {tabs0.map(t => <a key={t} role="tab" aria-selected={t === tab} href={link(t)} onClick={e => { e.preventDefault(); go(link(t)) }}>{c['tab_' + t as 'tab_fleet']}</a>)}
    </nav>
    {tab === 'fleet' ? (device ? <DeviceView c={c} vesselId={device} csrf={csrf} go={go}/> : <FleetList c={c} language={language} go={go}/>)
      : tab === 'cases' ? <CaseList c={c} language={language} go={go}/> : tab === 'intakes' ? <IntakeQueue c={c} language={language} csrf={csrf} go={go}/>
      : tab === 'settings' ? <SettingsView c={c} csrf={csrf}/> : <DashboardView c={c} go={go}/>}
  </section>
}

function FleetList({ c, language, go }: { c: Copy; language: Locale; go: (href: string) => void }) {
  const read = useRead<Fleet>(readFleet, [])
  if (!read.data) return read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>
  const rows = read.data.items
  const columns: GridColumn<FleetRow>[] = [
    { key: 'vessel', header: c.vessel, value: r => r.vesselName, sortable: true },
    { key: 'kind', header: c.kind, value: r => r.kind, sortable: true, filter: occurring(rows, r => r.kind, v => v) },
    { key: 'device', keep: true, header: c.deviceStatus, value: r => r.deviceStatus, text: r => word(c, 'ds_', r.deviceStatus), cell: r => <Badge c={c} prefix="ds_" value={r.deviceStatus}/>, sortable: true,
      filter: occurring(rows, r => r.deviceStatus, v => word(c, 'ds_', v)) },
    { key: 'applicability', header: c.applicability, value: r => r.applicability, text: r => word(c, 'ap_', r.applicability), cell: r => <Badge c={c} prefix="ap_" value={r.applicability}/>, sortable: true },
    { key: 'lastTest', header: c.lastTest, value: r => r.lastTestedOn ?? '', cell: r => r.lastTestedOn ? `${r.lastTestedOn} · ${word(c, 'tr_', r.lastResult)}` : c.none, sortable: true },
    { key: 'due', header: c.testDue, value: r => r.testDueState, text: r => word(c, 'due_', r.testDueState), cell: r => <Badge c={c} prefix="due_" value={r.testDueState}/>, sortable: true },
    { key: 'tasks', header: c.openTasks, value: r => r.openTasks, sortable: true },
    { key: 'missing', header: c.missing, value: r => r.missingCount, sortable: true },
  ]
  return <ListGrid id="vdr-fleet" label={c.tab_fleet} language={language} rows={rows} columns={columns} rowKey={r => r.vesselId} rowLabel={r => r.vesselName} url exportName="vdr-fleet"
    onOpen={r => go(`${base}?tab=fleet&device=${r.vesselId}`)} emptyText={<strong>{c.noVessels}</strong>}/>
}

type DeviceDraft = { status: string; reason: string; sourceDate: string; manufacturer: string; model: string; serialNo: string; installedOn: string; fileProfile: string; profileVersion: string; plan: string; channels: Channel[] }
function draftOf(v: DeviceView): DeviceDraft {
  const d = v.device
  const channels = v.channels.map(ch => d?.channels.find(x => x.channel === ch) ?? { channel: ch, support: 'UNVERIFIED' as const })
  return { status: d?.deviceStatus ?? 'UNKNOWN', reason: d?.statusReason ?? '', sourceDate: d?.statusSourceDate ?? '', manufacturer: d?.manufacturer ?? '', model: d?.model ?? '', serialNo: d?.serialNo ?? '',
    installedOn: d?.installedOn ?? '', fileProfile: d?.fileProfile ?? '', profileVersion: d?.profileVersion ?? '', plan: d?.maintenancePlanRef ?? '', channels }
}

function DeviceView({ c, vesselId, csrf, go }: { c: Copy; vesselId: string; csrf: string | null; go: (href: string) => void }) {
  const read = useRead<DeviceView>(signal => readDevice(vesselId, signal), [vesselId])
  const [edit, setEdit] = useState<{ key: string; draft: DeviceDraft } | null>(null), [error, setError] = useState<unknown>(null), [notice, setNotice] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const command = useCommandKey()
  const run = useCallback(async (payload: unknown, action: (key: string) => Promise<DeviceView>, done: string) => {
    if (!csrf) return false
    setBusy(true); setError(null); setNotice(null)
    try { const next = await action(command.keyFor(JSON.stringify(payload))); command.done(); read.set(next); setNotice(done); return true } catch (e) { setError(e); return false } finally { setBusy(false) }
  }, [csrf, command, read])
  const back = <EntityBackLink href={`${base}?tab=fleet`} label={c.backToFleet} go={go}/>
  const draftKey = read.data ? `${read.data.device?.id ?? 'none'}:${read.data.device?.version ?? 0}` : ''
  // A saved version replaces the form values; edits belong to the version they were made on.
  const draft = read.data ? (edit && edit.key === draftKey ? edit.draft : draftOf(read.data)) : null
  if (!read.data || !draft) return <>{back}{read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>}</>
  const v = read.data, d = v.device, present = draft.status === 'VDR' || draft.status === 'S_VDR'
  const set = (patch: Partial<DeviceDraft>) => setEdit({ key: draftKey, draft: { ...draft, ...patch } })
  const save = (e: FormEvent) => {
    e.preventDefault()
    const body = { expectedVersion: d?.version ?? null, deviceStatus: draft.status, statusReason: present ? null : opt(draft.reason), statusSourceDate: present ? null : opt(draft.sourceDate), equipmentId: d?.equipmentId ?? null,
      manufacturer: present ? opt(draft.manufacturer) : null, model: present ? opt(draft.model) : null, serialNo: present ? opt(draft.serialNo) : null, installedOn: present ? opt(draft.installedOn) : null,
      fileProfile: present ? opt(draft.fileProfile) : null, profileVersion: present ? opt(draft.profileVersion) : null, channels: present ? draft.channels : [], maintenancePlanRef: opt(draft.plan) }
    void run(body, key => saveDevice(vesselId, body, csrf!, key), c.saved)
  }
  return <section aria-labelledby="vdr-device-title" data-testid="vdr-device">
    {back}
    <h2 id="vdr-device-title">{v.vesselName} · {c.deviceProfile}</h2>
    <dl className="record-facts">
      <dt>{c.deviceStatus}</dt><dd><Badge c={c} prefix="ds_" value={d?.deviceStatus ?? null}/></dd>
      <dt>{c.applicability}</dt><dd><Badge c={c} prefix="ap_" value={d?.applicability ?? 'REVIEW_REQUIRED'}/>{d?.applicabilityBasis && <> · {d.applicabilityBasis}</>}</dd>
      <dt>{c.testDue}</dt><dd><Badge c={c} prefix="due_" value={v.testDueState}/></dd>
      <dt>{c.automaticReading}</dt><dd>{d?.automaticReading ? c.automaticReadingPossible : c.automaticReadingNo}</dd>
      {d && <><dt>{c.provenance}</dt><dd>{word(c, 'pv_', d.provenance)}</dd></>}
    </dl>
    {d && d.missing.length > 0 && <p role="status" data-testid="vdr-missing">{c.missingFields}: {d.missing.map(m => word(c, 'f_', m)).join(', ')}</p>}
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    {notice && <p role="status">{notice}</p>}
    {v.canEdit && <form onSubmit={save} aria-label={c.deviceProfile} className="record-form">
      <label>{c.deviceStatus} <select value={draft.status} onChange={e => set({ status: e.target.value })}>{deviceStatuses.map(s => <option key={s} value={s}>{word(c, 'ds_', s)}</option>)}</select></label>
      {present ? <>
        <label>{c.manufacturer} <input value={draft.manufacturer} onChange={e => set({ manufacturer: e.target.value })} maxLength={120}/></label>
        <label>{c.model} <input value={draft.model} onChange={e => set({ model: e.target.value })} maxLength={120}/></label>
        <label>{c.serialNo} <input value={draft.serialNo} onChange={e => set({ serialNo: e.target.value })} maxLength={120}/></label>
        <label>{c.installedOn} <input type="date" value={draft.installedOn} onChange={e => set({ installedOn: e.target.value })}/></label>
        <label>{c.fileProfile} <input value={draft.fileProfile} onChange={e => set({ fileProfile: e.target.value })} maxLength={120}/></label>
        <label>{c.profileVersion} <input value={draft.profileVersion} onChange={e => set({ profileVersion: e.target.value })} maxLength={40}/></label>
        <fieldset><legend>{c.channels}</legend><p className="ir-note">{c.channelsNote}</p>
          {draft.channels.map((ch, i) => <label key={ch.channel}>{word(c, 'ch_', ch.channel)}{v.audioChannels.includes(ch.channel) && <> ({c.audioOnboard})</>}
            <select value={ch.support} onChange={e => set({ channels: draft.channels.map((x, j) => j === i ? { ...x, support: e.target.value as Channel['support'] } : x) })}>
              {supports.map(s => <option key={s} value={s}>{word(c, 'sp_', s)}</option>)}</select></label>)}
        </fieldset>
      </> : <>
        <p className="ir-note">{c.noDeviceNote}</p>
        <label>{c.statusReason} <textarea value={draft.reason} onChange={e => set({ reason: e.target.value })} maxLength={1000}/></label>
        <label>{c.statusSourceDate} <input type="date" value={draft.sourceDate} onChange={e => set({ sourceDate: e.target.value })}/></label>
      </>}
      <label>{c.maintenancePlan} <input value={draft.plan} onChange={e => set({ plan: e.target.value })} maxLength={120}/></label>
      <Button type="submit" disabled={busy || !csrf}>{c.save}</Button>
    </form>}
    {v.canAssess && d && <ApplicabilityForm c={c} version={d.version} busy={busy} onSubmit={body => void run(body, key => assessApplicability(vesselId, body, csrf!, key), c.saved)}/>}
    <TestSection c={c} view={v} busy={busy || !csrf}
      onPlan={body => run(body, key => planTest(vesselId, body, csrf!, key), c.saved)} onRecord={body => run(body, key => recordTest(vesselId, body, csrf!, key), c.saved)}/>
  </section>
}

function ApplicabilityForm({ c, version, busy, onSubmit }: { c: Copy; version: number; busy: boolean; onSubmit: (body: { expectedVersion: number; state: string; basis: string | null; exemptionRef: string | null }) => void }) {
  const [state, setState] = useState('REVIEW_REQUIRED'), [basis, setBasis] = useState(''), [ref, setRef] = useState('')
  return <form aria-label={c.assess} className="record-form" onSubmit={e => { e.preventDefault(); onSubmit({ expectedVersion: version, state, basis: opt(basis), exemptionRef: state === 'DOCUMENTED_EXEMPTION' ? opt(ref) : null }) }}>
    <h3>{c.assess}</h3><p className="ir-note">{c.assessNote}</p>
    <label>{c.applicability} <select value={state} onChange={e => setState(e.target.value)}>{applicabilities.map(s => <option key={s} value={s}>{word(c, 'ap_', s)}</option>)}</select></label>
    <label>{c.basis} <textarea value={basis} onChange={e => setBasis(e.target.value)} maxLength={2000}/></label>
    {state === 'DOCUMENTED_EXEMPTION' && <label>{c.exemptionRef} <input value={ref} onChange={e => setRef(e.target.value)} maxLength={120}/></label>}
    <Button type="submit" variant="outline" disabled={busy}>{c.saveAssessment}</Button>
  </form>
}

function TestSection({ c, view, busy, onPlan, onRecord }: { c: Copy; view: DeviceView; busy: boolean
  onPlan: (body: { id: string; period: string; dueOn: string | null }) => Promise<boolean>
  onRecord: (body: { id: string; testedOn: string; result: string; organisation: string | null; certificateNo: string | null; evidenceRef: string | null; validityBasis: string | null }) => Promise<boolean> }) {
  const [period, setPeriod] = useState(String(new Date().getFullYear())), [due, setDue] = useState('')
  const [t, setT] = useState({ testedOn: '', result: 'PASSED', organisation: '', certificateNo: '', evidenceRef: '', validityBasis: '' })
  const [ids, setIds] = useState(() => ({ plan: crypto.randomUUID(), test: crypto.randomUUID() }))
  return <section aria-labelledby="vdr-tests"><h3 id="vdr-tests">{c.annualTest}</h3>
    {view.openTestTask ? <p>{c.openTestTask}: {view.openTestTask.period} · {view.openTestTask.dueOn ?? c.dueUnknown}</p>
      : view.canEdit && view.device && <form aria-label={c.planTest} className="record-form" onSubmit={async e => { e.preventDefault(); if (await onPlan({ id: ids.plan, period: period.trim(), dueOn: opt(due) })) setIds({ ...ids, plan: crypto.randomUUID() }) }}>
        <label>{c.period} <input value={period} onChange={e => setPeriod(e.target.value)} maxLength={20} required/></label>
        <label>{c.dueOn} <input type="date" value={due} onChange={e => setDue(e.target.value)}/></label>
        <Button type="submit" variant="outline" disabled={busy}>{c.planTest}</Button></form>}
    {view.canEdit && view.device && <form aria-label={c.recordTest} className="record-form" onSubmit={async e => { e.preventDefault()
      if (await onRecord({ id: ids.test, testedOn: t.testedOn, result: t.result, organisation: opt(t.organisation), certificateNo: opt(t.certificateNo), evidenceRef: opt(t.evidenceRef), validityBasis: opt(t.validityBasis) })) setIds({ ...ids, test: crypto.randomUUID() }) }}>
      <label>{c.testedOn} <input type="date" value={t.testedOn} onChange={e => setT({ ...t, testedOn: e.target.value })} required/></label>
      <label>{c.result} <select value={t.result} onChange={e => setT({ ...t, result: e.target.value })}>{testResults.map(r => <option key={r} value={r}>{word(c, 'tr_', r)}</option>)}</select></label>
      <label>{c.organisation} <input value={t.organisation} onChange={e => setT({ ...t, organisation: e.target.value })} maxLength={200}/></label>
      <label>{c.certificateNo} <input value={t.certificateNo} onChange={e => setT({ ...t, certificateNo: e.target.value })} maxLength={120}/></label>
      <label>{c.evidenceRef} <input value={t.evidenceRef} onChange={e => setT({ ...t, evidenceRef: e.target.value })} maxLength={200}/></label>
      <label>{c.validityBasis} <input value={t.validityBasis} onChange={e => setT({ ...t, validityBasis: e.target.value })} maxLength={500}/></label>
      <p className="ir-note">{c.certificateNote}</p>
      <Button type="submit" variant="outline" disabled={busy}>{c.recordTest}</Button></form>}
    {view.tests.length === 0 ? <p>{c.noTests}</p> : <table className="data-table"><caption className="sr-only">{c.annualTest}</caption>
      <thead><tr><th scope="col">{c.testedOn}</th><th scope="col">{c.result}</th><th scope="col">{c.organisation}</th><th scope="col">{c.certificate}</th></tr></thead>
      <tbody>{view.tests.map(x => <tr key={x.id}><td>{x.testedOn}</td><td><Badge c={c} prefix="tr_" value={x.result}/>{x.technicalReviewRequired && <> · {c.technicalReview}</>}</td>
        <td>{x.organisation ?? c.none}</td><td><Badge c={c} prefix="cs_" value={x.certificateState}/></td></tr>)}</tbody></table>}
  </section>
}

function CaseList({ c, language, go }: { c: Copy; language: Locale; go: (href: string) => void }) {
  const read = useRead(readCases, [])
  if (!read.data) return read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>
  const rows = read.data.items
  const columns: GridColumn<CaseRow>[] = [
    { key: 'event', header: c.event, value: r => r.eventNo, sortable: true },
    { key: 'vessel', header: c.vessel, value: r => r.vesselName, sortable: true, filter: occurring(rows, r => r.vesselName, v => v) },
    { key: 'category', header: c.category, value: r => r.category ?? '', sortable: true },
    { key: 'task', keep: true, header: c.preservation, value: r => r.taskState ?? '', text: r => word(c, 'ts_', r.taskState), cell: r => r.taskState ? <Badge c={c} prefix="ts_" value={r.taskState}/> : c.noTask, sortable: true,
      filter: occurring(rows, r => r.taskState ?? '', v => v ? word(c, 'ts_', v) : c.noTask) },
    { key: 'packages', header: c.packages, value: r => r.packages, sortable: true },
    { key: 'review', header: c.review, value: r => r.reviewState ?? '', cell: r => r.reviewState ? <Badge c={c} prefix="rs_" value={r.reviewState}/> : c.none, sortable: true },
  ]
  return <ListGrid id="vdr-cases" label={c.tab_cases} language={language} rows={rows} columns={columns} rowKey={r => r.caseId} rowLabel={r => `${r.eventNo} · ${r.vesselName}`} url exportName="vdr-cases"
    onOpen={r => go(`${base}/${r.caseId}?vessel=${r.vesselId}`)} emptyText={<><strong>{c.noCases}</strong> {c.noCasesText}</>}/>
}

function DashboardView({ c, go }: { c: Copy; go: (href: string) => void }) {
  const read = useRead<Dashboard>(readDashboard, [])
  if (!read.data) return read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>
  const d = read.data
  const tiles: [string, ReactNode][] = [[c.awaiting, d.awaitingPreservation], [c.notPreservedCount, d.notPreserved], [c.verifiedCount, d.verified],
    [c.verifiedRatio, d.verifiedRatio === null ? c.noData : `%${d.verifiedRatio}`], [c.testsDue, d.testsDue], [c.testsDateUnknown, d.testsDateUnknown], [c.transferProblems, d.transferProblems], [c.technicalReviews, d.technicalReviews]]
  const list = (title: string, items: Dashboard['waiting']) => <section><h3>{title}</h3>{items.length === 0 ? <p>{c.none}</p> : <ul>{items.map(t =>
    <li key={t.taskId}><a href={`${base}/${t.caseId}?vessel=${t.vesselId}`} onClick={e => { e.preventDefault(); go(`${base}/${t.caseId}?vessel=${t.vesselId}`) }}>{t.eventNo} · {t.vesselName}</a> · <Badge c={c} prefix="ts_" value={t.state}/></li>)}</ul>}</section>
  return <section aria-label={c.tab_dashboard} data-testid="vdr-dashboard">
    <dl className="metric-tiles">{tiles.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
    <p className="ir-note">{c.ratioNote}</p>
    {list(c.waitingList, d.waiting)}{list(c.exceptionList, d.exceptions)}
  </section>
}

type CaseTab = 'task' | 'packages' | 'intake' | 'timeline' | 'review' | 'ai'
function CaseView({ c, language, vesselId, caseId, csrf, go }: { c: Copy; language: Locale; vesselId: string; caseId: string; csrf: string | null; go: (href: string) => void }) {
  const read = useRead<Case>(signal => readCase(vesselId, caseId, signal), [vesselId, caseId])
  const [tab, setTab] = useState<CaseTab>('task'), [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false)
  const command = useCommandKey()
  const back = <EntityBackLink href={`${base}?tab=cases`} label={c.backToCases} go={go}/>
  if (!read.data) return <>{back}{read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>}</>
  const v = read.data
  const run = async (payload: unknown, action: (key: string) => Promise<Case>) => {
    if (!csrf) return false
    setBusy(true); setError(null)
    try { const next = await action(command.keyFor(JSON.stringify(payload))); command.done(); read.set(next); return true } catch (e) { setError(e); return false } finally { setBusy(false) }
  }
  const tabs: CaseTab[] = ['task', 'packages', 'intake', 'timeline', 'review', 'ai']
  return <section aria-labelledby="vdr-case-title" data-testid="vdr-case">
    {back}
    <h2 id="vdr-case-title">{v.eventNo} · {c.caseTitle}</h2>
    {v.restricted && <p role="note">{c.restricted}</p>}
    <Boundary c={c}/>
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    <div role="tablist" aria-label={c.caseTitle} className="tab-row">{tabs.map(t => <button key={t} type="button" role="tab" aria-selected={t === tab} onClick={() => setTab(t)}>{c['ct_' + t as 'ct_task']}</button>)}</div>
    {tab === 'task' ? <TaskPanel c={c} v={v} busy={busy || !csrf} run={run} vesselId={vesselId} csrf={csrf ?? ''}/>
      : tab === 'packages' ? <PackagePanel c={c} v={v} busy={busy || !csrf} run={run} vesselId={vesselId} csrf={csrf ?? ''}/>
      : tab === 'intake' ? <IntakePanel c={c} v={v} csrf={csrf} reload={read.retry}/>
      : tab === 'ai' ? <AiPanel c={c} v={v} vesselId={vesselId} csrf={csrf} language={language}/>
      : tab === 'timeline' ? <TimelinePanel c={c} v={v} busy={busy || !csrf} run={run} vesselId={vesselId} csrf={csrf ?? ''}/>
      : <ReviewPanel c={c} v={v} busy={busy || !csrf} run={run} vesselId={vesselId} csrf={csrf ?? ''}/>}
  </section>
}
type PanelProps = { c: Copy; v: Case; busy: boolean; vesselId: string; csrf: string; run: (payload: unknown, action: (key: string) => Promise<Case>) => Promise<boolean> }

function TaskPanel({ c, v, busy, run, vesselId, csrf }: PanelProps) {
  const [reason, setReason] = useState(''), [policy, setPolicy] = useState(''), [openId, setOpenId] = useState(() => crypto.randomUUID())
  const open = v.tasks.find(t => !['CONFIRMATION_VERIFIED', 'NOT_PRESERVED', 'NOT_APPLICABLE'].includes(t.state))
  return <section aria-label={c.ct_task}>
    {v.tasks.length === 0 && <p>{c.noTaskText}</p>}
    {v.tasks.map(t => <TaskCard key={t.id} c={c} t={t} busy={busy} run={run} vesselId={vesselId} csrf={csrf}/>)}
    {!open && v.rights.openTask && <form aria-label={c.openTask} className="record-form" onSubmit={e => { e.preventDefault()
      const body = { id: openId, deviceId: v.device?.id ?? null, policyRef: opt(policy), reason: reason.trim(), assigneeId: null, dueAt: null }
      void run(body, key => openTask(vesselId, v.caseId, body, csrf, key)).then(ok => { if (ok) { setOpenId(crypto.randomUUID()); setReason(''); setPolicy('') } }) }}>
      <h3>{c.openTask}</h3><p className="ir-note">{c.openTaskNote}</p>
      <label>{c.reason} <textarea value={reason} onChange={e => setReason(e.target.value)} required minLength={10} maxLength={1000}/></label>
      <label>{c.policyRef} <input value={policy} onChange={e => setPolicy(e.target.value)} maxLength={120}/></label>
      <Button type="submit" disabled={busy || reason.trim().length < 10}>{c.openTask}</Button>
    </form>}
  </section>
}

function TaskCard({ c, t, busy, run, vesselId, csrf }: Omit<PanelProps, "v"> & { t: Task }) {
  const [kind, setKind] = useState(''), [f, setF] = useState({ occurredAt: '', method: '', evidenceRef: '', reason: '', alternativeSource: '' }), [id, setId] = useState(() => crypto.randomUUID())
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    const body = { id, expectedRevision: t.revision, kind, occurredAt: opt(f.occurredAt), method: opt(f.method), evidenceRef: opt(f.evidenceRef), reason: opt(f.reason), alternativeSource: opt(f.alternativeSource) }
    if (await run(body, key => addStatement(vesselId, t.id, body, csrf, key))) { setKind(''); setId(crypto.randomUUID()); setF({ occurredAt: '', method: '', evidenceRef: '', reason: '', alternativeSource: '' }) }
  }
  return <article className="record-card" data-testid="vdr-task" data-state={t.state}>
    <h3>{c.attempt} {t.attemptNo} · <Badge c={c} prefix="ts_" value={t.state}/>{t.exceptionReviewed && <> · {c.exceptionReviewed}</>}</h3>
    <p>{c.reason}: {t.openReason}{t.policyRef && <> · {c.policyRef}: {t.policyRef}</>}</p>
    <ol className="statement-list">{t.statements.map(s => <li key={s.id}>{word(c, 'sk_', s.kind)} · {word(c, 'ts_', s.fromState)} → {word(c, 'ts_', s.toState)} · {s.savedAt.slice(0, 16).replace('T', ' ')} UTC
      {s.occurredAtSource && <> · {c.occurredAt}: {s.occurredAtSource}</>}{s.method && <> · {word(c, 'm_', s.method)}</>}{s.evidenceRef && <> · {s.evidenceRef}</>}{s.reason && <> · {s.reason}</>}
      {s.alternativeSource && <> · {c.alternativeSource}: {s.alternativeSource}</>}</li>)}</ol>
    {t.allowed.length > 0 && <form aria-label={c.addStatement} className="record-form" onSubmit={submit}>
      <label>{c.statementKind} <select value={kind} onChange={e => setKind(e.target.value)} required><option value="">{c.choose}</option>
        {t.allowed.map(k => <option key={k} value={k}>{word(c, 'sk_', k)}</option>)}</select></label>
      {kind === 'REPORT' && <>
        <label>{c.occurredAt} <input value={f.occurredAt} onChange={e => setF({ ...f, occurredAt: e.target.value })} placeholder="2026-12-15T13:14:18+03:00" required/></label>
        {f.occurredAt && !hasZone(f.occurredAt) && <p role="status">{c.zoneMissing}</p>}
        <label>{c.method} <select value={f.method} onChange={e => setF({ ...f, method: e.target.value })} required><option value="">{c.choose}</option>
          {['MANUFACTURER_SAVE_FUNCTION', 'REMOVABLE_MEDIA_COPY', 'LONG_TERM_MEDIUM_RETAINED', 'POWER_KEPT_PER_PROCEDURE', 'OTHER'].map(m => <option key={m} value={m}>{word(c, 'm_', m)}</option>)}</select></label>
        <label>{c.evidenceRef} <input value={f.evidenceRef} onChange={e => setF({ ...f, evidenceRef: e.target.value })} maxLength={200} required/></label>
      </>}
      {['RETURN', 'NOT_PRESERVED', 'NOT_APPLICABLE', 'EXCEPTION_REVIEW', 'VERIFY'].includes(kind) &&
        <label>{c.reason} <textarea value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} required={kind !== 'VERIFY'} maxLength={1000}/></label>}
      {kind === 'NOT_PRESERVED' && <label>{c.alternativeSource} <input value={f.alternativeSource} onChange={e => setF({ ...f, alternativeSource: e.target.value })} maxLength={500} required/></label>}
      {kind === 'VERIFY' && <p className="ir-note">{c.verifyNote}</p>}
      <Button type="submit" disabled={busy || !kind}>{c.save}</Button>
    </form>}
  </article>
}

function PackagePanel({ c, v, busy, run, vesselId, csrf }: PanelProps) {
  const empty = { sha256: '', sourceSha256: '', byteCount: '', contentClass: '', format: 'POSEIDON_DERIVED_CSV_1', sourceVersion: '', rangeFrom: '', rangeTo: '', scanResult: '', localRef: '', reason: '' }
  const [f, setF] = useState(empty), [id, setId] = useState(() => crypto.randomUUID())
  const valid = isSha256(f.sha256) && (f.sourceSha256 === '' || isSha256(f.sourceSha256)) && /^\d+$/.test(f.byteCount) && f.localRef.trim() !== '' && f.reason.trim().length >= 10 && f.contentClass !== '' && f.scanResult !== '' && !!v.device
  return <section aria-label={c.ct_packages}>
    <p className="ir-note">{c.packagesNote}</p>
    {v.packages.length === 0 ? <p>{c.noPackages}</p> : <table className="data-table"><caption className="sr-only">{c.ct_packages}</caption>
      <thead><tr><th scope="col">{c.sha}</th><th scope="col">{c.state}</th><th scope="col">{c.hashBasis}</th><th scope="col">{c.contentClass}</th><th scope="col">{c.range}</th><th scope="col">{c.copies}</th></tr></thead>
      <tbody>{v.packages.map(p => <tr key={p.id} data-state={p.state}><td><code title={p.sha256}>{p.sha256.slice(0, 12)}…</code></td><td><Badge c={c} prefix="ps_" value={p.state}/>{p.errorCode && <> · {word(c, 'pe_', p.errorCode)}</>}{p.intake && <> · <Badge c={c} prefix="is_" value={p.intake}/></>}</td>
        <td>{word(c, 'hb_', p.hashBasis)}</td><td>{word(c, 'cc_', p.contentClass)}</td><td>{p.rangeFrom ?? '?'} – {p.rangeTo ?? '?'}</td>
        <td>{p.copies.length === 0 ? c.none : p.copies.map(k => `${k.mappingRevision} (${word(c, 'cp_', k.state)}, ${k.sampleCount})`).join('; ')}</td></tr>)}</tbody></table>}
    {v.rights.import && v.packages.filter(p => p.state === 'QUEUED' || p.state === 'VERIFYING' || p.contentClass === 'UNKNOWN' && p.state !== 'QUARANTINED').map(p =>
      <PackageCheck key={p.id} c={c} p={p} busy={busy} onSubmit={body => run(body, key => checkPackage(vesselId, v.caseId, body, csrf, key))}/>)}
    {v.rights.import && (v.device ? <form aria-label={c.registerPackage} className="record-form" onSubmit={async e => { e.preventDefault()
      const body = { id, deviceId: v.device!.id, sha256: f.sha256.trim().toLowerCase(), sourceSha256: opt(f.sourceSha256)?.toLowerCase() ?? null, byteCount: Number(f.byteCount), contentClass: f.contentClass, format: f.format.trim(),
        sourceVersion: opt(f.sourceVersion), rangeFrom: opt(f.rangeFrom), rangeTo: opt(f.rangeTo), scanResult: f.scanResult, localRef: f.localRef.trim(), reason: f.reason.trim() }
      if (await run(body, key => registerPackage(vesselId, v.caseId, body, csrf, key))) { setF(empty); setId(crypto.randomUUID()) } }}>
      <h3>{c.registerPackage}</h3>
      <label>{c.sha} <input value={f.sha256} onChange={e => setF({ ...f, sha256: e.target.value })} maxLength={64} required/></label>
      <label>{c.sourceSha} <input value={f.sourceSha256} onChange={e => setF({ ...f, sourceSha256: e.target.value })} maxLength={64}/></label>
      <label>{c.byteCount} <input inputMode="numeric" value={f.byteCount} onChange={e => setF({ ...f, byteCount: e.target.value })} required/></label>
      <label>{c.contentClass} <select value={f.contentClass} onChange={e => setF({ ...f, contentClass: e.target.value })} required><option value="">{c.choose}</option>{['UNKNOWN', 'NO_AUDIO', 'AUDIO'].map(x => <option key={x} value={x}>{word(c, 'cc_', x)}</option>)}</select></label>
      <label>{c.format} <input value={f.format} onChange={e => setF({ ...f, format: e.target.value })} maxLength={80} required/></label>
      <label>{c.rangeFrom} <input value={f.rangeFrom} onChange={e => setF({ ...f, rangeFrom: e.target.value })} placeholder="2026-12-15T10:00:00Z"/></label>
      <label>{c.rangeTo} <input value={f.rangeTo} onChange={e => setF({ ...f, rangeTo: e.target.value })} placeholder="2026-12-15T11:00:00Z"/></label>
      <label>{c.scanResult} <select value={f.scanResult} onChange={e => setF({ ...f, scanResult: e.target.value })} required><option value="">{c.choose}</option>{['NOT_SCANNED', 'CLEAN', 'INFECTED'].map(x => <option key={x} value={x}>{word(c, 'sc_', x)}</option>)}</select></label>
      <label>{c.localRef} <input value={f.localRef} onChange={e => setF({ ...f, localRef: e.target.value })} maxLength={300} required/></label>
      <label>{c.reason} <textarea value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} maxLength={1000} required/></label>
      <Button type="submit" disabled={busy || !valid}>{c.registerPackage}</Button>
    </form> : <p role="status">{c.noDeviceForPackage}</p>)}
  </section>
}

function PackageCheck({ c, p, busy, onSubmit }: { c: Copy; p: Case['packages'][number]; busy: boolean
  onSubmit: (body: { packageId: string; scanResult: string | null; contentClass: string | null }) => Promise<boolean> }) {
  const scanning = p.state === 'QUEUED' || p.state === 'VERIFYING', classifying = p.contentClass === 'UNKNOWN'
  const [scan, setScan] = useState(''), [cls, setCls] = useState('')
  return <form aria-label={`${c.checkPackage} ${p.sha256.slice(0, 12)}`} className="record-form" data-testid="vdr-package-check" onSubmit={async e => { e.preventDefault()
    if (await onSubmit({ packageId: p.id, scanResult: opt(scan), contentClass: opt(cls) })) { setScan(''); setCls('') } }}>
    <h3>{c.checkPackage} · <code>{p.sha256.slice(0, 12)}…</code></h3><p className="ir-note">{c.checkNote}</p>
    {scanning && <label>{c.scanResult} <select value={scan} onChange={e => setScan(e.target.value)}><option value="">{c.choose}</option>
      {['CLEAN', 'INFECTED'].map(x => <option key={x} value={x}>{word(c, 'sc_', x)}</option>)}</select></label>}
    {classifying && <label>{c.contentClass} <select value={cls} onChange={e => setCls(e.target.value)}><option value="">{c.choose}</option>
      {['NO_AUDIO', 'AUDIO'].map(x => <option key={x} value={x}>{word(c, 'cc_', x)}</option>)}</select></label>}
    <Button type="submit" variant="outline" disabled={busy || scan === '' && cls === ''}>{c.checkPackage}</Button>
  </form>
}

function TimelinePanel({ c, v, busy, run, vesselId, csrf }: PanelProps) {
  const [range, setRange] = useState({ from: '', to: '' }), [shown, setShown] = useState<Timeline | null>(null), [error, setError] = useState<unknown>(null)
  const [e, setE] = useState({ source: 'MASTER_STATEMENT', tugJobId: '', sourceTime: '', timeQuality: 'APPROXIMATE', observation: '', value: '', unit: '', evidenceRef: '' }), [entryId, setEntryId] = useState(() => crypto.randomUUID())
  const [link, setLink] = useState({ tugJobId: '', reason: '' }), [linkId, setLinkId] = useState(() => crypto.randomUUID())
  const load = async (cursor: string | null) => {
    setError(null)
    try { setShown(await readTimeline(vesselId, v.caseId, new Date(range.from).toISOString(), new Date(range.to).toISOString(), cursor, new AbortController().signal)) } catch (x) { setError(x) }
  }
  const summary = e.source === 'JOB_SUMMARY'
  return <section aria-label={c.ct_timeline}>
    <p className="ir-note">{c.timelineNote}</p>
    {v.rights.readTimeline && <form aria-label={c.showTimeline} className="record-form" onSubmit={x => { x.preventDefault(); void load(null) }}>
      <label>{c.fromUtc} <input type="datetime-local" value={range.from} onChange={x => setRange({ ...range, from: x.target.value })} required/></label>
      <label>{c.toUtc} <input type="datetime-local" value={range.to} onChange={x => setRange({ ...range, to: x.target.value })} required/></label>
      <Button type="submit" variant="outline">{c.showTimeline}</Button>
    </form>}
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    {shown && <div data-testid="vdr-timeline">
      {!shown.exactOrdering && <p role="status">{c.notExact}</p>}
      {shown.gaps.length > 0 && <p role="status">{c.gaps}: {shown.gaps.map(g => word(c, 'ch_', g)).join(', ')}</p>}
      {shown.items.length === 0 ? <p>{c.noTimeline}</p> : <table className="data-table"><caption className="sr-only">{c.ct_timeline}</caption>
        <thead><tr><th scope="col">UTC</th><th scope="col">{c.sourceTime}</th><th scope="col">{c.source}</th><th scope="col">{c.value}</th><th scope="col">{c.quality}</th></tr></thead>
        <tbody>{shown.items.map((r, i) => <tr key={`${r.sourceId}-${r.channel}-${i}`} data-quality={r.quality}><td>{r.utc?.replace('T', ' ').slice(0, 19) ?? c.unknown}</td><td>{r.sourceTime ?? c.unknown}</td>
          <td>{r.kind === 'SAMPLE' ? word(c, 'ch_', r.channel) : word(c, 'es_', r.source)}</td>
          <td>{r.value !== null ? `${r.value}${r.unit ? ' ' + r.unit : ''}` : r.text ?? c.empty}</td><td>{word(c, 'q_', r.quality)} · {word(c, 'tq_', r.timeQuality)}
            {r.intake && <> · <Badge c={c} prefix="is_" value={r.intake}/></>}</td></tr>)}</tbody></table>}
      {shown.nextCursor && <Button type="button" variant="outline" onClick={() => void load(shown.nextCursor)}>{c.next}</Button>}
      {shown.unresolved.length > 0 && <section><h3>{c.unresolved}</h3><ul>{shown.unresolved.map((r, i) => <li key={i}>{r.kind === 'SAMPLE' ? word(c, 'ch_', r.channel) : word(c, 'es_', r.source)} · {r.sourceTime ?? c.unknown}</li>)}</ul></section>}
      {shown.summaries.length > 0 && <section><h3>{c.summaries}</h3><ul>{shown.summaries.map((r, i) => <li key={i}>{r.text} {r.value !== null && <>· {r.value} {r.unit}</>}</li>)}</ul></section>}
    </div>}
    <h3>{c.tugLinks}</h3>
    {v.tugLinks.length === 0 ? <p>{c.none}</p> : <ul>{v.tugLinks.map(l => <li key={l.id}>{l.jobNumber ?? l.tugJobId} · {l.tugName ?? c.unknown} · {l.reason}</li>)}</ul>}
    {v.rights.draft && <form aria-label={c.linkTug} className="record-form" onSubmit={async x => { x.preventDefault()
      const body = { id: linkId, tugJobId: link.tugJobId.trim().toLowerCase(), reason: link.reason.trim() }
      if (await run(body, key => linkTugJob(vesselId, v.caseId, body, csrf, key))) { setLink({ tugJobId: '', reason: '' }); setLinkId(crypto.randomUUID()) } }}>
      <label>{c.tugJobId} <input value={link.tugJobId} onChange={x => setLink({ ...link, tugJobId: x.target.value })} required/></label>
      <label>{c.reason} <input value={link.reason} onChange={x => setLink({ ...link, reason: x.target.value })} maxLength={500} required/></label>
      <Button type="submit" variant="outline" disabled={busy || !isGuid(link.tugJobId.trim())}>{c.linkTug}</Button>
    </form>}
    {v.rights.draft && <form aria-label={c.addEntry} className="record-form" onSubmit={async x => { x.preventDefault()
      const body = { id: entryId, source: e.source, tugJobId: opt(e.tugJobId)?.toLowerCase() ?? null, sourceTime: summary ? null : opt(e.sourceTime), timeQuality: summary ? 'UNKNOWN' : e.timeQuality,
        observation: e.observation.trim(), value: e.value.trim() === '' ? null : Number(e.value), unit: opt(e.unit), evidenceRef: opt(e.evidenceRef) }
      if (await run(body, key => addEntry(vesselId, v.caseId, body, csrf, key))) { setE({ ...e, sourceTime: '', observation: '', value: '', unit: '', evidenceRef: '' }); setEntryId(crypto.randomUUID()) } }}>
      <h3>{c.addEntry}</h3>
      <label>{c.source} <select value={e.source} onChange={x => setE({ ...e, source: x.target.value })}>{entrySources.map(s => <option key={s} value={s}>{word(c, 'es_', s)}</option>)}</select></label>
      {(e.source === 'TUG_LOG' || summary) && <label>{c.tugJobId} <select value={e.tugJobId} onChange={x => setE({ ...e, tugJobId: x.target.value })} required><option value="">{c.choose}</option>
        {v.tugLinks.map(l => <option key={l.id} value={l.tugJobId}>{l.jobNumber ?? l.tugJobId}</option>)}</select></label>}
      {summary ? <p className="ir-note">{c.summaryNote}</p> : <>
        <label>{c.sourceTime} <input value={e.sourceTime} onChange={x => setE({ ...e, sourceTime: x.target.value })} placeholder="2026-12-15T13:14:18+03:00"/></label>
        <label>{c.timeQuality} <select value={e.timeQuality} onChange={x => setE({ ...e, timeQuality: x.target.value })}>{timeQualities.map(q => <option key={q} value={q}>{word(c, 'tq_', q)}</option>)}</select></label>
      </>}
      <label>{c.observation} <textarea value={e.observation} onChange={x => setE({ ...e, observation: x.target.value })} maxLength={2000} required/></label>
      <label>{c.value} <input inputMode="decimal" value={e.value} onChange={x => setE({ ...e, value: x.target.value })}/></label>
      <label>{c.unit} <input value={e.unit} onChange={x => setE({ ...e, unit: x.target.value })} maxLength={20}/></label>
      <label>{c.evidenceRef} <input value={e.evidenceRef} onChange={x => setE({ ...e, evidenceRef: x.target.value })} maxLength={200}/></label>
      <Button type="submit" disabled={busy || e.observation.trim() === ''}>{c.addEntry}</Button>
    </form>}
  </section>
}

function ReviewPanel({ c, v, busy, run, vesselId, csrf }: PanelProps) {
  const current = v.reviews.find(r => r.state === 'DRAFT' || r.state === 'SUBMITTED') ?? null
  const sealedCopies = v.packages.flatMap(p => p.copies).filter(k => k.state === 'SEALED')
  const [f, setF] = useState({ observations: current?.observations ?? '', limitations: current?.limitations ?? '', gaps: current?.gaps.join('\n') ?? '' }), [freshId, setFreshId] = useState(() => crypto.randomUUID())
  // The open review keeps its id; after a decision the next revision is a new record.
  const id = current?.id ?? freshId
  const [copyIds, setCopyIds] = useState<string[]>(current?.copyIds ?? []), [decision, setDecision] = useState({ kind: '', reason: '' })
  return <section aria-label={c.ct_review}>
    <p className="ir-note">{c.reviewNote}</p>
    {v.reviews.map(r => <article key={r.id} className="record-card" data-state={r.state}><h3>{c.revision} {r.revision} · <Badge c={c} prefix="rs_" value={r.state}/>{r.stale && <> · {c.stale}</>}</h3>
      <p>{r.observations}</p>{r.limitations && <p>{c.limitations}: {r.limitations}</p>}{r.gaps.length > 0 && <p>{c.gaps}: {r.gaps.join('; ')}</p>}
      {r.decisionReason && <p>{c.decisionReason}: {r.decisionReason}</p>}</article>)}
    {v.rights.draft && (!current || current.state === 'DRAFT') && <form aria-label={c.saveReview} className="record-form" onSubmit={async x => { x.preventDefault()
      const body = { id, expectedVersion: current?.version ?? null, copyIds, timeRules: [], gaps: f.gaps.split('\n').map(g => g.trim()).filter(Boolean), observations: f.observations.trim(), limitations: opt(f.limitations) }
      await run(body, key => saveReview(vesselId, v.caseId, body, csrf, key)) }}>
      <fieldset><legend>{c.copies}</legend>{sealedCopies.length === 0 ? <p>{c.noSealedCopies}</p> : sealedCopies.map(k => <label key={k.id}>
        <input type="checkbox" checked={copyIds.includes(k.id)} onChange={x => setCopyIds(x.target.checked ? [...copyIds, k.id] : copyIds.filter(i => i !== k.id))}/> {k.mappingRevision} · {k.sampleCount}</label>)}</fieldset>
      <label>{c.observations} <textarea value={f.observations} onChange={x => setF({ ...f, observations: x.target.value })} maxLength={4000} required/></label>
      <label>{c.limitations} <textarea value={f.limitations} onChange={x => setF({ ...f, limitations: x.target.value })} maxLength={2000}/></label>
      <label>{c.gapsInput} <textarea value={f.gaps} onChange={x => setF({ ...f, gaps: x.target.value })} maxLength={4000}/></label>
      <Button type="submit" disabled={busy || f.observations.trim() === ''}>{c.saveReview}</Button>
    </form>}
    {current && (current.state === 'DRAFT' && v.rights.draft || current.state === 'SUBMITTED' && v.rights.reviewDecide) && <form aria-label={c.decide} className="record-form" onSubmit={async x => { x.preventDefault()
      const body = { expectedVersion: current.version, decision: decision.kind, reason: opt(decision.reason) }
      if (await run(body, key => decideReview(vesselId, current.id, body, csrf, key))) { setDecision({ kind: '', reason: '' }); setFreshId(crypto.randomUUID()) } }}>
      <label>{c.decision} <select value={decision.kind} onChange={x => setDecision({ ...decision, kind: x.target.value })} required><option value="">{c.choose}</option>
        {(current.state === 'DRAFT' ? ['SUBMIT'] : ['VERIFY', 'RETURN']).map(k => <option key={k} value={k}>{word(c, 'rd_', k)}</option>)}</select></label>
      {current.state === 'SUBMITTED' && <><label>{c.reason} <textarea value={decision.reason} onChange={x => setDecision({ ...decision, reason: x.target.value })} maxLength={1000} required/></label>
        <p className="ir-note">{c.verifyNote}</p></>}
      <Button type="submit" disabled={busy || !decision.kind}>{c.save}</Button>
    </form>}
  </section>
}

// ---- phases 2-3 (G22) -------------------------------------------------------------------------------------------------------------
const reasonOk = (v: string) => v.trim().length >= 10
const onOff = (c: Copy, v: boolean) => v ? c.on : c.off
function Switches({ c, s }: { c: Copy; s: SettingContent }) {
  return <ul className="ir-list">
    <li>{c.sw_automaticIntake}: <strong>{onOff(c, s.automaticIntake)}</strong>{s.intakeConsentRef && <> · {c.intakeConsentRef}: <code>{s.intakeConsentRef}</code></>}</li>
    <li>{c.sw_aiSummary}: <strong>{onOff(c, s.aiSummary)}</strong></li>
    <li>{c.sw_aiObservationText}: <strong>{onOff(c, s.aiObservationText)}</strong></li>
  </ul>
}

function SettingsView({ c, csrf }: { c: Copy; csrf: string | null }) {
  const read = useRead<Settings>(readSettings, [])
  const command = useCommandKey()
  const [f, setF] = useState<SettingContent & { reason: string }>({ automaticIntake: false, aiSummary: false, aiObservationText: false, intakeConsentRef: null, reason: '' })
  const [id, setId] = useState(() => crypto.randomUUID()), [why, setWhy] = useState(''), [busy, setBusy] = useState(false), [error, setError] = useState<unknown>(null)
  if (!read.data) return read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>
  const s = read.data
  const act = async (payload: unknown, action: (key: string) => Promise<SettingRevision>) => {
    if (!csrf) return
    setBusy(true); setError(null)
    try { await action(command.keyFor(JSON.stringify(payload))); command.done(); setId(crypto.randomUUID()); setWhy(''); read.retry() } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const content: SettingContent = { automaticIntake: f.automaticIntake, aiSummary: f.aiSummary, aiObservationText: f.aiSummary && f.aiObservationText,
    intakeConsentRef: f.automaticIntake ? opt(f.intakeConsentRef ?? '') : null }
  const valid = reasonOk(f.reason) && (!content.automaticIntake || content.intakeConsentRef !== null)
  const p = s.pending
  const decide = (decision: 'APPROVE' | 'REJECT' | 'WITHDRAW') => p && act({ id: p.id, decision, why }, key => decideSetting(p.id, { expectedVersion: p.version, contentHash: p.hash, decision, reason: why.trim() }, csrf ?? '', key))
  return <section aria-label={c.tab_settings} data-testid="vdr-settings">
    <p className="ir-note">{c.settingsNote}</p>
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    <h3>{c.effectiveNow}</h3>
    <Switches c={c} s={s.effective}/>
    {s.effective.aiSummary && s.aiBlocker && <p role="status" data-testid="vdr-ai-blocker">{c.aiBlocked}: {word(c, 'ab_', s.aiBlocker)}</p>}
    <h3>{c.pendingRevision}</h3>
    {!p ? <p>{c.noPending}</p> : <div data-testid="vdr-setting-pending">
      <p><Badge c={c} prefix="ss_" value={p.state}/> · {p.proposedByMe ? c.proposedByMe : c.proposedByOther} · {p.proposalReason}</p>
      {p.content && <Switches c={c} s={p.content}/>}
      {p.approveBlockedReason && <p role="status">{word(c, 'err_', p.approveBlockedReason)}</p>}
      {(p.canApprove || p.canReject || p.canWithdraw) && <div className="record-form">
        <label>{c.decisionReason} <textarea value={why} onChange={e => setWhy(e.target.value)} maxLength={1000}/></label>
        {p.canApprove && <Button type="button" disabled={busy || !csrf || !reasonOk(why)} onClick={() => void decide('APPROVE')}>{c.approve}</Button>}
        {p.canReject && <Button type="button" variant="outline" disabled={busy || !csrf || !reasonOk(why)} onClick={() => void decide('REJECT')}>{c.reject}</Button>}
        {p.canWithdraw && <Button type="button" variant="outline" disabled={busy || !csrf || !reasonOk(why)} onClick={() => void decide('WITHDRAW')}>{c.withdraw}</Button>}
      </div>}
    </div>}
    {s.canPropose && !p && <form aria-label={c.proposeSetting} className="record-form" onSubmit={e => { e.preventDefault()
      const body = { id, expectedApprovedVersion: s.approved?.version ?? null, content, reason: f.reason.trim() }
      void act(body, key => proposeSetting(body, csrf ?? '', key)) }}>
      <h3>{c.proposeSetting}</h3>
      <label><input type="checkbox" checked={f.automaticIntake} onChange={e => setF({ ...f, automaticIntake: e.target.checked })}/> {c.sw_automaticIntake}</label>
      {f.automaticIntake && <label>{c.intakeConsentRef} <input value={f.intakeConsentRef ?? ''} onChange={e => setF({ ...f, intakeConsentRef: e.target.value })} maxLength={200} required/></label>}
      <label><input type="checkbox" checked={f.aiSummary} onChange={e => setF({ ...f, aiSummary: e.target.checked })}/> {c.sw_aiSummary}</label>
      {f.aiSummary && <label><input type="checkbox" checked={f.aiObservationText} onChange={e => setF({ ...f, aiObservationText: e.target.checked })}/> {c.sw_aiObservationText}</label>}
      <p className="ir-note">{c.minimiseNote} {c.minimiseCaveat}</p>
      <label>{c.reason} <textarea value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} maxLength={1000} required/></label>
      <Button type="submit" disabled={busy || !csrf || !valid}>{c.proposeSetting}</Button>
    </form>}
    <h3>{c.history}</h3>
    {s.history.length === 0 ? <p>{c.none}</p> : <table className="data-table"><caption className="sr-only">{c.history}</caption>
      <thead><tr><th scope="col">#</th><th scope="col">{c.state}</th><th scope="col">{c.reason}</th><th scope="col">{c.decisionReason}</th></tr></thead>
      <tbody>{s.history.map(r => <tr key={r.id}><td>{r.revision}</td><td><Badge c={c} prefix="ss_" value={r.state}/></td><td>{r.proposalReason}</td><td>{r.decisionReason ?? c.none}</td></tr>)}</tbody></table>}
  </section>
}

function IntakeDecision({ c, i, csrf, done }: { c: Copy; i: Intake; csrf: string | null; done: () => void }) {
  const command = useCommandKey()
  const [note, setNote] = useState(''), [busy, setBusy] = useState(false), [error, setError] = useState<unknown>(null)
  const act = async (decision: 'ACCEPT_FOR_REVIEW' | 'REJECT') => {
    if (!csrf) return
    const body = { expectedVersion: i.version, decision, note: opt(note) }
    setBusy(true); setError(null)
    try { await decideIntake(i.vesselId, i.id, body, csrf, command.keyFor(JSON.stringify({ id: i.id, ...body }))); command.done(); done() } catch (e) { setError(e) } finally { setBusy(false) }
  }
  return <div className="record-form" data-testid="vdr-intake-decision">
    <p className="ir-note">{c.intakeDecisionNote}</p>
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    <label>{c.decisionNote} <textarea value={note} onChange={e => setNote(e.target.value)} maxLength={1000}/></label>
    <Button type="button" disabled={busy || !csrf} onClick={() => void act('ACCEPT_FOR_REVIEW')}>{c.acceptForReview}</Button>
    <Button type="button" variant="outline" disabled={busy || !csrf || !reasonOk(note)} onClick={() => void act('REJECT')}>{c.rejectIntake}</Button>
  </div>
}

function IntakeQueue({ c, language, csrf, go }: { c: Copy; language: Locale; csrf: string | null; go: (href: string) => void }) {
  const read = useRead(readIntakes, [])
  const [selected, setSelected] = useState<string | null>(null)
  if (!read.data) return read.error ? <ReadFailure c={c} error={read.error} retry={read.retry}/> : <StateMessage kind="loading" title={c.loading}/>
  const rows = read.data.items, chosen = rows.find(r => r.id === selected) ?? null
  const columns: GridColumn<Intake>[] = [
    { key: 'received', header: c.receivedAt, value: r => r.receivedAt, cell: r => r.receivedAt.replace('T', ' ').slice(0, 16), sortable: true },
    { key: 'event', header: c.event, value: r => r.eventNo, sortable: true },
    { key: 'vessel', header: c.vessel, value: r => r.vesselName, sortable: true, filter: occurring(rows, r => r.vesselName, v => v) },
    { key: 'state', keep: true, header: c.state, value: r => r.state, text: r => word(c, 'is_', r.state), cell: r => <Badge c={c} prefix="is_" value={r.state}/>, sortable: true,
      filter: occurring(rows, r => r.state, v => word(c, 'is_', v)) },
    { key: 'error', header: c.intakeError, value: r => r.errorCode ?? '', cell: r => r.errorCode ? word(c, 'pe_', r.errorCode) : c.none },
    { key: 'samples', header: c.samples, value: r => r.sampleCount, sortable: true },
    { key: 'excluded', header: c.excluded, value: r => r.excludedCount, sortable: true },
  ]
  return <section aria-label={c.tab_intakes} data-testid="vdr-intakes">
    <p className="ir-note">{read.data.automaticIntake ? c.intakeNote : c.intakeOff}</p>
    <ListGrid id="vdr-intakes" label={c.tab_intakes} language={language} rows={rows} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.eventNo} · ${r.vesselName}`} url exportName="vdr-intakes"
      onOpen={r => setSelected(r.id)} openOnClick activeKey={selected ?? undefined} emptyText={<><strong>{c.noIntakes}</strong> {c.intakeOff}</>}/>
    {chosen && <section aria-label={c.intakeDetail} data-testid="vdr-intake-detail">
      <h3>{chosen.eventNo} · <Badge c={c} prefix="is_" value={chosen.state}/></h3>
      <p><code title={chosen.sha256}>{chosen.sha256.slice(0, 12)}…</code> · {chosen.byteCount} B · {chosen.receivedByMe ? c.receivedByMe : c.receivedByOther}{chosen.decisionNote && <> · {chosen.decisionNote}</>}</p>
      <a href={`${base}/${chosen.caseId}?vessel=${chosen.vesselId}`} onClick={e => { e.preventDefault(); go(`${base}/${chosen.caseId}?vessel=${chosen.vesselId}`) }}>{c.openCase}</a>
      {chosen.canDecide && <IntakeDecision c={c} i={chosen} csrf={csrf} done={read.retry}/>}
    </section>}
  </section>
}

function IntakePanel({ c, v, csrf, reload }: { c: Copy; v: Case; csrf: string | null; reload: () => void }) {
  const command = useCommandKey()
  const [file, setFile] = useState<File | null>(null), [localRef, setLocalRef] = useState(''), [busy, setBusy] = useState(false), [error, setError] = useState<unknown>(null)
  const [id, setId] = useState(() => crypto.randomUUID()), [sent, setSent] = useState<Intake | null>(null)
  const send = async (e: FormEvent) => {
    e.preventDefault()
    if (!csrf || !file || !v.device) return
    setBusy(true); setError(null)
    try {
      const x = await readExport(file)
      const body = { id, deviceId: v.device.id, sha256: x.sha256, sourceSha256: null, contentBase64: x.base64, localRef: localRef.trim() }
      setSent(await sendIntake(v.vesselId, v.caseId, body, csrf, command.keyFor(JSON.stringify({ id, sha: x.sha256 }))))
      command.done(); setId(crypto.randomUUID()); setFile(null); reload()
    } catch (x) { setError(x) } finally { setBusy(false) }
  }
  return <section aria-label={c.ct_intake} data-testid="vdr-case-intake">
    <p className="ir-note">{v.automaticIntake ? c.intakeNote : c.intakeOff}</p>
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    {sent && <p role="status">{c.intakeSent}: <Badge c={c} prefix="is_" value={sent.state}/>{sent.errorCode && <> · {word(c, 'pe_', sent.errorCode)}</>}</p>}
    {v.intakes.length === 0 ? <p>{c.noIntakes}</p> : <table className="data-table"><caption className="sr-only">{c.ct_intake}</caption>
      <thead><tr><th scope="col">{c.receivedAt}</th><th scope="col">{c.state}</th><th scope="col">{c.samples}</th><th scope="col">{c.excluded}</th><th scope="col">{c.decisionNote}</th></tr></thead>
      <tbody>{v.intakes.map(i => <tr key={i.id} data-state={i.state}><td>{i.receivedAt.replace('T', ' ').slice(0, 16)}</td>
        <td><Badge c={c} prefix="is_" value={i.state}/>{i.errorCode && <> · {word(c, 'pe_', i.errorCode)}</>}</td><td>{i.sampleCount}</td><td>{i.excludedCount}</td><td>{i.decisionNote ?? c.none}</td></tr>)}</tbody></table>}
    {v.intakes.filter(i => i.canDecide).map(i => <IntakeDecision key={i.id} c={c} i={i} csrf={csrf} done={reload}/>)}
    {v.automaticIntake && v.rights.import && (v.device ? <form aria-label={c.intakeUpload} className="record-form" onSubmit={e => void send(e)}>
      <h3>{c.intakeUpload}</h3>
      <label>{c.exportFile} <input type="file" accept=".csv,text/csv" onChange={e => setFile(e.target.files?.[0] ?? null)} required/></label>
      <label>{c.localRef} <input value={localRef} onChange={e => setLocalRef(e.target.value)} maxLength={300} required/></label>
      <Button type="submit" disabled={busy || !csrf || !file || localRef.trim() === ''}>{c.intakeUpload}</Button>
    </form> : <p role="status">{c.noDeviceForPackage}</p>)}
  </section>
}

function AiPanel({ c, v, vesselId, csrf, language }: { c: Copy; v: Case; vesselId: string; csrf: string | null; language: Locale }) {
  const [draft, setDraft] = useState<AiSummary | null>(null), [busy, setBusy] = useState(false), [error, setError] = useState<unknown>(null)
  const ask = async () => {
    if (!csrf) return
    setBusy(true); setError(null)
    try { setDraft(await askAiSummary(vesselId, v.caseId, language, csrf)) } catch (e) { setError(e) } finally { setBusy(false) }
  }
  return <section aria-label={c.ct_ai} data-testid="vdr-ai">
    <p role="note" className="ir-note" data-testid="vdr-ai-label"><strong>{c.aiLabel}</strong></p>
    <p className="ir-note">{v.aiSummary ? c.aiNote : c.aiOff}</p>
    {error != null && <p role="alert">{vdrFailureText(c, error)}</p>}
    {v.aiSummary && v.rights.readTimeline && <Button type="button" disabled={busy || !csrf} onClick={() => void ask()}>{c.aiAsk}</Button>}
    {draft && draft.label === aiLabel && <article data-testid="vdr-ai-draft" data-status={draft.status}>
      <p role="note"><strong>{c.aiLabel}</strong></p>
      {draft.status === 'INCOMPLETE' && <p role="status" data-testid="vdr-ai-incomplete">{draft.incompleteReason === 'UNCITED' ? c.aiUncited : c.aiIncomplete}</p>}
      {draft.partial && <p role="status" data-testid="vdr-ai-partial">{c.aiPartial}</p>}
      {draft.status === 'BLOCKED' && <p role="status">{c.aiBlockedReply}</p>}
      {draft.status === 'EMPTY' && <p role="status">{c.aiEmpty}</p>}
      {draft.text && <div className="ir-prose" style={{ whiteSpace: 'pre-wrap' }}>{draft.text}</div>}
      {draft.unreviewedIncluded && <p role="status">{c.aiUnreviewed}</p>}
      <p className="ir-note">{c.aiRowsSent}: {draft.rowsSent} · {c.aiRowsWithheld}: {draft.rowsWithheld} · {draft.observationTextSent ? c.aiObservationSent : c.aiObservationNotSent}{draft.model && <> · {draft.model}</>}</p>
      <h3>{c.aiCitations}</h3>
      {draft.citations.length === 0 ? <p>{c.none}</p> : <ul>{draft.citations.map((x, i) => <li key={i}>{x.kind === 'SAMPLES' ? word(c, 'ch_', x.channel) : word(c, 'es_', x.source)}
        {' · '}{x.fromUtc?.replace('T', ' ').slice(0, 19) ?? c.unknown}{x.toUtc && x.toUtc !== x.fromUtc && <> – {x.toUtc.replace('T', ' ').slice(0, 19)}</>}
        {x.intake && <> · <Badge c={c} prefix="is_" value={x.intake}/></>}</li>)}</ul>}
    </article>}
  </section>
}
