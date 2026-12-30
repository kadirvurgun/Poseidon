import { useEffect, useRef, useState, type ReactNode } from 'react';
import { NewRecordVesselField } from './NewRecordVessel'
import { localizedCopy } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { ListHeader } from './ListHeader';
import { operationCopy } from './OperationGrid';
import { EnterpriseChrome } from './EnterpriseChrome';
import { EnterpriseActions } from './EnterprisePatterns';
import { ApiError, session, type Session } from './api';
import { isGuid } from './identifiers';
import { send, type Command } from './tug-readiness-api';
import { categories, commsStates, emptyDrydock, emptyLog, evidencePurposes, fieldOpsApi, fuelUnits, linkKinds, loadUnits, priorities, releaseResults, watches, winchStates,
  type Authority, type DrydockContent, type DrydockView, type EventInput, type ExecutionView, type JobView, type LogContent, type LogView,
  type ScopeItem } from './field-ops-api';
import { RefusedFields, TugChoiceList, TugChoiceName, TugChoicePicker, TugNamesProvider, tugRecordCopy, useTugNames } from './tug-names';
import { openField, useFormRules, useSavedSteps } from './form-rules';
import { TugFactsPanel } from './TugFactsPanel';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { ShiftHeader } from '../components/cards/timeline';
import { SystemValue } from '../components/CodeLabel';
import { TimeLane, insightsCopy, type LaneTone } from '../components/insights';
import { EntityBackLink } from './EntityWorkspace';
import { presentationText } from '../i18n/presentation';
import { navigateTo } from './app-navigation';
import { leaveThen, releaseLeaveGuards } from './leave-guard';
import { useLeaveGuard } from './use-leave-guard';
import { FieldError, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, fieldErrorText, invalidProps, patternText, useFormAttempt, usePatternText, type FieldSize, type RecordFact } from '../components/patterns';
import { businessProblemMessage, isVersionConflict } from './request-problem';
import { TugJobGrid } from './TugFleet';
import { tugJobStateLabel } from './TugJobLifecycle';
import { tugJobStates, type TugJobState } from './tug-api';
import { codeWord } from '../lib/code-label';
import { DailyLogGrid, DrydockGrid } from './TugRecordGrids';
import { RecordHead } from './OperationRecordView';
import { safetyTugFleetApi, type DrydockRow, type LogRow } from './safety-tug-fleet-api';
import type { Fleet } from './operation-records-api';
import { listStateNow, pathRecordKey, readPathRecord, vesselListHref, withRecordState, type RecordMode } from './operation-record-route';
import { AboutNote } from '../components/patterns/AboutNote';

const base = localizedCopy('FieldOps_tsx_copy'), readiness = localizedCopy('TugReadiness_tsx_copy'), pack = localizedCopy('AuditPack_tsx_copy');
const copyOf = (language: AppLocale) => ({ ...base[language], recordNo: tugRecordCopy(language).recordNo, equipment: readiness[language].cat_equipment, defectIds: base[language].link_DEFECT, targetId: pack[language].resource });
type Copy = ReturnType<typeof copyOf>;
export const fieldOpsScreens = ['towage-execution', 'tug-daily-log', 'drydock-planning'] as const;
type Screen = typeof fieldOpsScreens[number];
type Notice = '' | 'done' | 'uncertain' | 'conflict' | 'business' | 'denied' | 'failed' | 'incomplete' | 'queued';
type Sync = 'SYNCED' | 'LOCAL_PENDING' | 'CONFLICT' | 'FAILED';
const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;
const blank = (v: string) => v.trim() === '' ? null : v;

export function fieldOpsRoute(href: string) {
  const url = new URL(href, 'http://local'), params = url.searchParams;
  const match = /^\/app\/(towage-execution|tug-daily-log|drydock-planning)\/?$/.exec(url.pathname);
  // PO-UAT U-16: an address in another form keeps its own screen heading (it is refused as invalid, never shown as another screen).
  const named = /^\/app\/(towage-execution|tug-daily-log|drydock-planning)(?:\/|$)/.exec(url.pathname);
  const value = (k: string) => params.get(k) ?? '';
  const execution = match?.[1] === 'towage-execution', ids = execution ? ['vessel', 'job', 'id'] : ['vessel', 'id'], created = params.get('new');
  const { bad, mode, list } = readPathRecord(params, value('id') || value('job') || null);
  const invalid = !match || bad || [...params.keys()].some(k => !ids.includes(k) && !pathRecordKey(k) && (execution || k !== 'new') || params.getAll(k).length !== 1) || ids.some(k => value(k) !== '' && !isGuid(value(k))) ||
    created !== null && (created !== '1' || !value('vessel') || value('id') !== '') || mode !== undefined && (execution || mode === 'remove' && match?.[1] !== 'drydock-planning');
  return { screen: (match?.[1] ?? named?.[1] ?? 'towage-execution') as Screen, vessel: value('vessel'), job: value('job'), id: value('id'), invalid, ...(created ? { create: true } : {}), ...(mode ? { mode } : {}), ...(list ? { list } : {}) };
}
export const fieldOpsHref = (screen: Screen, vessel: string, extra: Record<string, string> = {}) =>
  `/app/${screen}?vessel=${vessel}${Object.entries(extra).filter(([, v]) => v).map(([k, v]) => `&${k}=${v}`).join('')}`;

// One label with its control, so that a form grid never parts the two.
const Pair = ({ children, size, rowStart }: { children: ReactNode; size?: FieldSize; rowStart?: boolean }) => <div className="tug-pair" data-size={size} data-row-start={rowStart || undefined}>{children}</div>;
type Check = ReturnType<typeof useFormRules>;
type FieldProps = { id: string; text: string; value: string | null; onChange: (v: string | null) => void; disabled: boolean; long?: boolean; max?: number; size?: FieldSize; required?: boolean; error?: string | null };
function Field({ id, text, value, onChange, disabled, long, max = 200, size, required, error }: FieldProps) {
  const t = usePatternText(), invalid = { 'aria-invalid': error ? true as const : undefined, 'aria-describedby': error ? `${id}-error` : undefined };
  return <Pair size={size}><label htmlFor={id}>{text}{required && <span className="form-field__required"> ({t('field.required')})</span>}</label>{long
    ? <textarea id={id} {...invalid} maxLength={max} disabled={disabled} value={value ?? ''} onChange={e => onChange(blank(e.target.value))}/>
    : <input id={id} {...invalid} maxLength={max} disabled={disabled} value={value ?? ''} onChange={e => onChange(blank(e.target.value))}/>}<FieldError id={`${id}-error`} message={error}/></Pair>;
}
function AuthorityPicker({ id, authorities, value, onChange, t, disabled, check }: { check: Check; id: string; authorities: Authority[]; value: string; onChange: (v: string) => void; t: Copy; disabled: boolean }) {
  return <Pair><label htmlFor={id}>{t.authority}</label>
    <select id={id} required {...check.field(id)} value={value} disabled={disabled} onChange={e => onChange(e.target.value)}>
      <option value="">—</option>{authorities.map(a => <option key={a.id} value={a.id}>{label(t, 'duty_' + a.duty)}</option>)}</select>{check.error(id)}</Pair>;
}
// A reason in business words: the screen's own label (prefix + code), else the shared code dictionary. The code stays in data-code.
function Codes({ items, empty, t, prefix }: { items: string[]; empty: string; t?: Copy; prefix?: string }) {
  const text = (b: string) => t && prefix ? (t as Record<string, string>)[prefix + b] : undefined;
  return items.length === 0 ? <p>{empty}</p> : <ul>{items.map(b => <li key={b} data-code={b}>{text(b) ?? <SystemValue value={b}/>}</li>)}</ul>;
}
// Verified/reviewed states are informational, never a green "safe" tone; open or unknown states warn.
function StateBadge({ state, t }: { state: string; t: Copy }) {
  const tone = ['VERIFIED', 'REVIEWED', 'RECONCILED', 'LINKS_CURRENT', 'COMPLETED', 'CURRENT', 'LINKED'].includes(state) ? 'info'
    : ['ABORTED', 'REJECTED', 'CONFLICT', 'FAILED', 'STALE', 'UNAVAILABLE', 'OVERDUE', 'RETURNED'].includes(state) ? 'danger' : 'warning';
  return <Badge tone={tone} data-state={state}>{label(t, 'state_' + state)}</Badge>;
}
function ReasonForm({ id, text, t, disabled, min = 10, onSubmit, title, children, points = [], unsaved = false, why, note }: { why?: string; note?: ReactNode; id: string; text: string; t: Copy; disabled: boolean; min?: number; onSubmit: (reason: string) => void; title?: string; children?: (check: Check) => ReactNode; points?: Parameters<typeof useFormRules>[0]; unsaved?: boolean }) {
  const [reason, setReason] = useState(''), steps = useSavedSteps(unsaved, undefined, why);
  const check = useFormRules([...points, reason.trim().length < min && openField(id, t.reason, reason.trim() ? min : 'required')]);
  return <form className="form-sheet" noValidate aria-label={text} onSubmit={e => { e.preventDefault(); if (!disabled && !unsaved && check.pass()) onSubmit(reason.trim()); }}>{check.summary}
    <RecordFormSection columns title={title ?? text}>{children?.(check)}
      <Pair size="full"><label htmlFor={id}>{t.reason}</label><textarea id={id} required {...check.field(id)} minLength={min} maxLength={4000} value={reason} onChange={e => setReason(e.target.value)}/>{check.error(id)}</Pair></RecordFormSection>
    <EnterpriseActions layout="form" aria-label={text}>{steps.reason ?? note}<Button type="submit" disabled={disabled} {...steps.step()}>{text}</Button></EnterpriseActions></form>;
}

export function FieldOpsWorkspace() {
  const [lang, language] = useAppLanguage(), t = copyOf(lang);
  const [refused, setRefused] = useState<string[]>([]);
  const [route, setRoute] = useState(() => fieldOpsRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0);
  const [loading, setLoading] = useState(true), [error, setError] = useState(0), [offline, setOffline] = useState(!navigator.onLine);
  // The event that a person is typing outlives the reading after a command (an abort never waits for it).
  const [typedEvent, setTypedEvent] = useState<TypedEvent | null>(null);
  const [job, setJob] = useState<JobView | null>(null), [execution, setExecution] = useState<ExecutionView | null>(null);
  const [logs, setLogs] = useState<Fleet<LogRow> | null>(null), [log, setLog] = useState<LogView | null>(null);
  const [docks, setDocks] = useState<Fleet<DrydockRow> | null>(null), [dock, setDock] = useState<DrydockView | null>(null);
  const [notice, setNotice] = useState<Notice>(''), [refusal, setRefusal] = useState<string | null>(null), [busy, setBusy] = useState(false), [retained, setRetained] = useState<Command | null>(null);
  // Daily log offline outbox: in memory only (durable tug capture is not registered); the exact key/body is kept.
  const [outbox, setOutbox] = useState<Command | null>(null), [sync, setSync] = useState<Sync>('SYNCED');
  const lock = useRef(false), mounted = useRef(true), offlineRef = useRef(!navigator.onLine), outboxRef = useRef<Command | null>(null);
  const runRef = useRef<Run | null>(null), problem = useRef<HTMLDivElement>(null);
  // The Save button of a long form stands far below the message: a refused or uncertain save takes the focus to it.
  useEffect(() => { if (notice && !['done', 'queued'].includes(notice) && !busy) problem.current?.focus(); }, [notice, busy]);
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; }; }, []);
  useEffect(() => { outboxRef.current = outbox; }, [outbox]);
  useEffect(() => {
    // Replays the queued daily-log command with its original key once the connection returns.
    const on = () => { offlineRef.current = false; setOffline(false); if (outboxRef.current) void runRef.current?.(outboxRef.current, undefined, true); };
    const off = () => { offlineRef.current = true; setOffline(true); }, pop = () => { setRoute(fieldOpsRoute(window.location.href)); setReload(n => n + 1); };
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); };
  }, []);
  // The forms of a record have their own address; a saved one returns to the read-only record.
  const go = (href: string, replace = false) => { if (replace) history.replaceState(null, '', href); else history.pushState(null, '', href); setRoute(fieldOpsRoute(window.location.href)); };
  const here = (mode?: RecordMode) => withRecordState(fieldOpsHref(route.screen, route.vessel, { id: route.id }), { mode, list: route.list });
  const move = (href: string) => { if (retained || busy || outbox) return; leaveThen(() => { history.pushState(null, '', href); setRoute(fieldOpsRoute(window.location.href)); setNotice(''); setReload(n => n + 1); }); };
  useEffect(() => {
    const c = new AbortController();
    (async () => {
      await Promise.resolve();
      if (c.signal.aborted) return;
      setLoading(true); setError(0); setJob(null); setExecution(null); setLogs(null); setLog(null); setDocks(null); setDock(null);
      if (route.invalid) throw new ApiError(400, 'invalid_route');
      setUser(await session(c.signal));
      if (route.screen === 'towage-execution') {
        if (!route.vessel) return;
        if (route.id) setExecution(await fieldOpsApi.execution(route.vessel, route.id, c.signal));
        else if (route.job) setJob(await fieldOpsApi.job(route.vessel, route.job, c.signal));
      } else if (route.screen === 'tug-daily-log') {
        if (route.id) setLog(await fieldOpsApi.log(route.vessel, route.id, c.signal)); else setLogs(await safetyTugFleetApi.dailyLogs(route.vessel || null, c.signal));
      } else if (route.id) setDock(await fieldOpsApi.drydock(route.vessel, route.id, c.signal)); else setDocks(await safetyTugFleetApi.drydock(route.vessel || null, c.signal));
    })().then(() => { if (!c.signal.aborted) setLoading(false); }).catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e.status : 500); setLoading(false); });
    return () => c.abort();
  // Opening or leaving a form of the same record reads nothing again (a daily log is also written without a connection).
  }, [route.invalid, route.screen, route.vessel, route.job, route.id, reload]);

  // One command at a time; an uncertain outcome keeps the exact key/body for an identical retry. After a
  // confirmed receipt the canonical resource id moves into the URL before any optional re-read.
  const run = async (command: Command, then?: { screen: Screen; extra: Record<string, string> }, queueOffline = false): Promise<boolean> => {
    if (lock.current) return false;
    if (offlineRef.current || !navigator.onLine) {
      if (queueOffline) { setOutbox(command); setSync('LOCAL_PENDING'); setNotice('queued'); }
      return false;
    }
    lock.current = true; setBusy(true); setNotice(''); setRefused([]); setRetained(command);
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000);
    let sent = false;
    try {
      const s = await session(c.signal);
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed');
      sent = true;
      await send(command, s.csrfToken, c.signal);
      if (!mounted.current) return false;
      setRetained(null); setOutbox(null); setSync('SYNCED'); setNotice('done'); releaseLeaveGuards();
      if (then) { history.replaceState(null, '', fieldOpsHref(then.screen, route.vessel, then.extra)); setRoute(fieldOpsRoute(window.location.href)); }
      else if (route.mode) go(here(), true);
      setReload(n => n + 1); return true;
    } catch (e) {
      if (!mounted.current) return false;
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422].includes(e.status);
      if (!sent || definite) setRetained(null);
      if (definite) setOutbox(null);
      setRefusal(e instanceof ApiError && e.status === 409 && !isVersionConflict(e.status, e.code) ? e.code : null);
      if (definite && e.status === 422) setRefused(Object.keys(e.errors));
      if (queueOffline) setSync(e instanceof ApiError && e.status === 409 && isVersionConflict(e.status, e.code) ? 'CONFLICT' : definite ? 'FAILED' : 'LOCAL_PENDING');
      setNotice(sent && !definite ? 'uncertain' : e instanceof ApiError && ['towage_start_blocked', 'towage_resume_blocked', 'towage_record_incomplete', 'daily_log_incomplete', 'drydock_record_incomplete'].includes(e.code) ? 'incomplete'
        : e instanceof ApiError && e.status === 409 ? (isVersionConflict(e.status, e.code) ? 'conflict' : 'business') : e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'failed');
      return false;
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false); }
  };
  useEffect(() => { runRef.current = run; });

  const disabled = busy || !!retained && notice !== 'uncertain';
  const titles: Record<Screen, string> = { 'towage-execution': t.screenExecution, 'tug-daily-log': t.screenDailyLog, 'drydock-planning': t.screenDrydock };
  const message = notice === 'business' ? businessProblemMessage(refusal, lang) : notice ? label(t, 'notice_' + notice) : '';
  const back = vesselListHref(`/app/${route.screen}`, route.vessel, route.list);
  const props = { vessel: route.vessel, t, disabled, offline, run, language: lang, nav: { back, go: move }, mode: route.mode, open: (mode?: RecordMode) => { if (!busy) leaveThen(() => { setNotice(''); go(here(mode)); }); } };
  const created = (id: string) => ({ id, mode: 'edit', ...(route.list?.all ? { list: 'all' } : {}) });
  // A record opens from the grid read only. New on the listed tug needs no further read, so that a daily log can be started without a connection.
  const openRow = (r: { id: string; vesselId: string }, mode?: RecordMode) => move(withRecordState(fieldOpsHref(route.screen, r.vesselId, { id: r.id }), { mode, list: listStateNow(route.vessel || null) }));
  const startNew = (v: string) => { const href = withRecordState(fieldOpsHref(route.screen, v, { new: '1' }), { list: listStateNow(route.vessel || null) }); if (v === route.vessel) go(href); else move(href); };
  const onVessel = route.vessel ? undefined : (v: string) => move(fieldOpsHref(route.screen, v));
  const listing = !route.job && !route.id && !route.create;
  const syncLine = <p>{t.syncState}: <StateBadge state={sync} t={t}/></p>;
  const mayCreate = (logs ?? docks)?.fleet.some(v => v.id === route.vessel && v.canWrite) ?? false;
  return <TugNamesProvider vessel={user && route.screen !== 'drydock-planning' ? route.vessel : ''} language={lang}><div className="product-shell enterprise-shell tug-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={href => { if (!retained && !busy && !outbox) navigateTo(href); }}
      title={titles[route.screen]} mainId="field-ops-main"/>
    <main id="field-ops-main" tabIndex={-1} aria-busy={loading || busy}>
      <ListHeader language={lang} title={titles[route.screen]} description={label(t, 'boundary_' + route.screen)} note={route.screen === 'tug-daily-log' ? 'log' : route.screen === 'drydock-planning' ? 'drydock' : 'towage'}
        onRefresh={listing ? () => setReload(n => n + 1) : undefined} refreshDisabled={loading || busy || offline}
        context={route.vessel && listing && <Button type="button" variant="link" onClick={() => move(fieldOpsHref(route.screen, ''))}>{operationCopy(lang).backToAll}</Button>}/>
      {offline && <p role="alert">{route.screen === 'tug-daily-log' ? t.offlineLog : t.offline}</p>}
      {route.screen === 'tug-daily-log' && !listing && syncLine}
      {message && <div ref={problem} tabIndex={-1} role={notice === 'done' ? 'status' : 'alert'}><p>{message}</p><RefusedFields fields={refused}/>
        {notice === 'uncertain' && retained && <Button type="button" disabled={busy || offline} onClick={() => void run(retained, undefined, route.screen === 'tug-daily-log')}>{t.retry}</Button>}
        {notice === 'conflict' && <Button type="button" variant="outline" onClick={() => { setNotice(''); setOutbox(null); setSync('SYNCED'); setReload(n => n + 1); }}>{t.reload}</Button>}</div>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error > 0 && <div role="alert"><p>{[401, 403].includes(error) ? t.denied : error === 404 || error === 400 ? t.notFound : t.unavailable}</p>
        <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>}
      {/* Every list is the same grid: of all tugs in scope, or filtered to the chosen one. */}
      {!loading && !error && route.screen === 'towage-execution' && !route.job && !route.id && <TugJobGrid key={`${route.vessel}:${reload}`} id={route.screen} language={lang} state="Submitted" vessel={route.vessel || undefined} onVessel={onVessel}
        onOpen={r => move(withRecordState(fieldOpsHref('towage-execution', r.vesselId, { job: r.id }), { list: listStateNow(route.vessel || null) }))}/>}
      {!loading && !error && (job || execution) && <EntityBackLink href={back} label={presentationText('address.backToList', undefined, lang)} go={move}/>}
      {!loading && !error && job && <JobPanel data={job} {...props} open={id => move(withRecordState(fieldOpsHref('towage-execution', route.vessel, { id }), { list: route.list }))}/>}
      {!loading && !error && execution && <ExecutionPanel key={`${execution.execution.id}:${execution.execution.version}`} data={execution} {...props} typed={typedEvent} onTyped={setTypedEvent}/>}
      {!loading && !error && logs && !route.create && <><DailyLogGrid page={logs} language={lang} open={openRow} onNew={startNew} onVessel={onVessel}/>{syncLine}</>}
      {!loading && !error && logs && route.create && <NewLog {...props} canWrite={mayCreate} created={created}/>}
      {!loading && !error && log && <LogPanel key={`${log.log.id}:${log.log.version}:${route.mode ?? 'view'}`} data={log} {...props}/>}
      {!loading && !error && docks && !route.create && <><DrydockGrid page={docks} language={lang} open={openRow} onNew={startNew} onVessel={onVessel}/>
        {route.vessel && docks.items.length > 0 && <DrydockLane items={docks.items} t={t} open={openRow}/>}</>}
      {!loading && !error && docks && route.create && <NewPackage {...props} canWrite={mayCreate} created={created}/>}
      {!loading && !error && dock && <DrydockPanel key={`${dock.package.id}:${dock.package.version}:${route.mode ?? 'view'}`} data={dock} {...props}/>}
    </main></div></TugNamesProvider>;
}

type Run = (c: Command, then?: { screen: Screen; extra: Record<string, string> }, queueOffline?: boolean) => Promise<boolean>;
type PanelProps = { vessel: string; t: Copy; disabled: boolean; offline: boolean; run: Run };
type RecordProps = PanelProps & { language: AppLocale; nav: { back: string; go: (href: string) => void }; mode?: 'edit' | 'remove'; open: (mode?: RecordMode) => void };
type NewProps = PanelProps & { language: AppLocale; nav: RecordProps['nav']; canWrite: boolean; created: (id: string) => Record<string, string> };

// ---- DEV-089 towage execution ----
function JobPanel({ data, vessel, t, disabled, offline, run, open }: PanelProps & { data: JobView; open: (id: string) => void }) {
  const [language] = useAppLanguage();
  // PO6-C: the job state in the words of the tug job lifecycle ("Submitted" was printed raw).
  const jobState = (tugJobStates as readonly string[]).includes(data.jobStatus) ? tugJobStateLabel(data.jobStatus as TugJobState, language) : codeWord(data.jobStatus, language);
  return <section aria-label={t.startGate}>
    <p>{t.job}: <strong>{data.jobNumber}</strong> · <span data-state={data.jobStatus}>{jobState}</span></p>
    {data.tugs.length === 0 && <p role="status">{t.noAssignedTugs}</p>}
    {data.tugs.map(g => <StartGatePanel key={g.tugId} gate={g} job={data.jobId} vessel={vessel} t={t} disabled={disabled || offline} run={run} open={open}/>)}
  </section>;
}
function StartGatePanel({ gate, job, vessel, t, disabled, run, open }: { gate: JobView['tugs'][number]; job: string; vessel: string; t: Copy; disabled: boolean; run: Run; open: (id: string) => void }) {
  const [authority, setAuthority] = useState(gate.authorities.length === 1 ? gate.authorities[0].id : ''), [position, setPosition] = useState<string | null>(null);
  const [id] = useState(() => crypto.randomUUID()), name = useTugNames().tug(gate.tugId);
  const check = useFormRules([!authority && openField(`start-authority-${gate.tugId}`, t.authority)]);
  return <article aria-label={`${t.tug} ${name}`} data-tug={gate.tugId}>
    <h2>{t.tug} {name}</h2>
    <p>{t.readinessDecision}: {gate.decision ? label(t, 'decision_' + gate.decision) : t.unknownValue}</p>
    <h3>{t.blockers}</h3><Codes items={gate.blockers} empty={t.noBlockers} t={t} prefix="blocker_"/>
    {gate.executionId && <p><a href={fieldOpsHref('towage-execution', vessel, { id: gate.executionId })} onClick={e => { e.preventDefault(); open(gate.executionId!); }}>{t.openExecution}</a>
      {' '}{gate.executionState && <StateBadge state={gate.executionState} t={t}/>}</p>}
    {gate.canStart && !gate.executionId && <form className="form-sheet" noValidate aria-label={t.start} onSubmit={e => { e.preventDefault(); if (check.pass()) void run(fieldOpsApi.start(vessel, id, job, gate, authority, position), { screen: 'towage-execution', extra: { id } }); }}>{check.summary}
      <RecordFormSection columns title={t.start} description={t.startConfirm}>
      <AuthorityPicker id={`start-authority-${gate.tugId}`} authorities={gate.authorities} value={authority} onChange={setAuthority} t={t} disabled={disabled} check={check}/>
      <Field id={`start-position-${gate.tugId}`} text={t.startPosition} value={position} onChange={setPosition} disabled={disabled} max={400}/></RecordFormSection>
      <EnterpriseActions layout="form" aria-label={t.start}><Button type="submit" disabled={disabled}>{t.start}</Button></EnterpriseActions></form>}
  </article>;
}

const emptyEvent = (kind: string): EventInput => ({ kind, occurredAt: '', value: null, unit: kind === 'LOAD_OBSERVED' ? 't' : null, result: null, text: null, reference: null,
  weather: kind === 'WEATHER_OBSERVED' ? { windSpeedKn: null, windDirection: null, seaState: null, visibility: null, current: null } : null });
// What an event of this kind still needs before it can be recorded.
function eventPoints(e: EventInput, t: Copy) {
  const number = (v: string) => /^\d{1,7}(?:\.\d{1,3})?$/.test(v), result = !e.result && openField('exe-result', t.result);
  switch (e.kind) {
    case 'LOAD_OBSERVED': return [(!e.value || !number(e.value)) && openField('exe-value', t.value, e.value ? 'invalid' : 'required'), !e.unit && openField('exe-unit', t.unit)];
    case 'COMMS_CHECK': case 'WINCH_STATE': case 'EMERGENCY_RELEASE_TEST': return [result];
    case 'WEATHER_OBSERVED': return [!e.weather || Object.values(e.weather).every(v => v === null) ? openField('exe-wind', label(t, 'kind_WEATHER_OBSERVED'))
      : e.weather.windSpeedKn !== null && !number(e.weather.windSpeedKn) && openField('exe-wind', t.windSpeed, 'invalid')];
    case 'POSITION': case 'NOTE': return [!e.text && openField('exe-text', t.note)];
    case 'EVIDENCE': return [result, !e.reference && openField('exe-ref', t.evidenceRef)];
    default: return [];
  }
}
type TypedEvent = { execution: string; event: EventInput };
const hasContent = (e: EventInput) => [e.value, e.result, e.text, e.reference, ...Object.values(e.weather ?? {})].some(v => v !== null);
function ExecutionPanel({ data, vessel, t, disabled, offline, run, typed, onTyped }: PanelProps & { data: ExecutionView; typed: TypedEvent | null; onTyped: (value: TypedEvent | null) => void }) {
  const x = data.execution, l = data.ledger, off = disabled || offline, names = useTugNames();
  const own = typed?.execution === x.id ? typed.event : null, unrecorded = !!own && hasContent(own), recordable = data.canRecord && (!own || data.recordableKinds.includes(own.kind));
  const event = own && recordable ? own : emptyEvent(data.recordableKinds[0] ?? 'NOTE'), setEvent = (next: EventInput) => onTyped({ execution: x.id, event: next });
  const [action, setAction] = useState(data.allowedActions[0] ?? ''), [authority, setAuthority] = useState(data.authorities.length === 1 ? data.authorities[0].id : '');
  const [endPosition, setEndPosition] = useState<string | null>(null);
  const check = useFormRules(eventPoints(event, t));
  const set = (patch: Partial<EventInput>) => setEvent({ ...event, ...patch });
  const options = (key: string) => key === 'COMMS_CHECK' ? commsStates : key === 'WINCH_STATE' ? winchStates : key === 'EMERGENCY_RELEASE_TEST' ? releaseResults : evidencePurposes;
  return <section aria-label={t.screenExecution}>
    <p><strong>{names.tug(x.tugId)}</strong> · {t.recordNo} <SystemValue value={x.id.slice(0, 8)}/></p>
    <p>{t.job}: {data.jobNumber ?? t.unknownValue} · {t.assistedVessel}: {data.assistedVessel ?? t.unknownValue}</p>
    <p>{t.state}: <StateBadge state={x.state} t={t}/> · {t.verification}: <StateBadge state={x.verificationState} t={t}/> · r{x.revision}</p>
    <AboutNote><p>{t.authorityBoundary}</p></AboutNote>
    <dl className="field-ops-ledger">
      <dt>{t.startedAt}</dt><dd><DateTimeText value={x.startedAt}/></dd>
      <dt>{t.towlineConnected}</dt><dd>{l.towlineConnectedAt ? <DateTimeText value={l.towlineConnectedAt}/> : t.notRecorded}</dd>
      <dt>{t.towlineReleased}</dt><dd>{l.towlineReleasedAt ? <DateTimeText value={l.towlineReleasedAt}/> : l.towlineConnected ? t.stillConnected : t.notRecorded}</dd>
      <dt>{t.maxLoad}</dt><dd>{l.maxTowLoad.length === 0 ? t.notRecorded : l.maxTowLoad.map(m => `${m.value} ${m.unit} (${m.samples})`).join(' · ')}</dd>
      <dt>{t.comms}</dt><dd><StateBadge state={l.communicationState} t={t}/></dd>
      <dt>{t.winch}</dt><dd><StateBadge state={l.winchState} t={t}/></dd>
      <dt>{t.releaseTest}</dt><dd><StateBadge state={l.emergencyReleaseTested} t={t}/></dd>
      <dt>{t.state_PHOTO}</dt><dd>{data.timeline.filter(e => e.kind === 'EVIDENCE' && e.result === 'PHOTO').length}</dd><dt>{t.state_AIS_OR_TIME}</dt><dd>{data.timeline.filter(e => e.kind === 'EVIDENCE' && e.result === 'AIS_OR_TIME').length}</dd>
      <dt>{t.activeMinutes}</dt><dd>{Math.round(l.activeSeconds / 60)}</dd>
      <dt>{t.safetyEvents}</dt><dd><Badge tone="warning">{t.unknownValue}</Badge></dd>
    </dl>
    {data.completeBlockers.length > 0 && <><h3>{t.completeBlockers}</h3><Codes items={data.completeBlockers} empty={t.noBlockers}/></>}
    {data.canRecord && <form className="form-sheet" noValidate aria-label={t.recordEvent} onSubmit={e => { e.preventDefault(); if (check.pass()) void run(fieldOpsApi.record(vessel, x, { ...event, occurredAt: new Date().toISOString() })).then(done => { if (done) onTyped(null); }); }}>{check.summary}
      <RecordFormSection columns title={t.recordEvent}>
      <Pair><label htmlFor="exe-kind">{t.eventKind}</label><select id="exe-kind" disabled={off} value={event.kind} onChange={e => setEvent(emptyEvent(e.target.value))}>
        {data.recordableKinds.map(k => <option key={k} value={k}>{label(t, 'kind_' + k)}</option>)}</select></Pair>
      {event.kind === 'LOAD_OBSERVED' && <><Field id="exe-value" error={check.of('exe-value')} size="short" text={t.value} value={event.value} onChange={v => set({ value: v })} disabled={off} max={12}/>
        <Pair size="short"><label htmlFor="exe-unit">{t.unit}</label><select id="exe-unit" disabled={off} value={event.unit ?? ''} onChange={e => set({ unit: e.target.value })}>{loadUnits.map(u => <option key={u} value={u}>{u}</option>)}</select></Pair></>}
      {['COMMS_CHECK', 'WINCH_STATE', 'EMERGENCY_RELEASE_TEST', 'EVIDENCE'].includes(event.kind) && <Pair><label htmlFor="exe-result">{t.result}</label>
        <select id="exe-result" {...check.field('exe-result')} disabled={off} value={event.result ?? ''} onChange={e => set({ result: e.target.value || null })}><option value="">—</option>
          {options(event.kind).map(r => <option key={r} value={r}>{label(t, 'state_' + r)}</option>)}</select>{check.error('exe-result')}</Pair>}
      {event.kind === 'WEATHER_OBSERVED' && event.weather && <>
        <Field id="exe-wind" error={check.of('exe-wind')} size="short" text={t.windSpeed} value={event.weather.windSpeedKn} onChange={v => set({ weather: { ...event.weather!, windSpeedKn: v } })} disabled={off} max={12}/>
        <Field id="exe-winddir" text={t.windDirection} value={event.weather.windDirection} onChange={v => set({ weather: { ...event.weather!, windDirection: v } })} disabled={off}/>
        <Field id="exe-sea" text={t.seaState} value={event.weather.seaState} onChange={v => set({ weather: { ...event.weather!, seaState: v } })} disabled={off}/>
        <Field id="exe-vis" text={t.visibility} value={event.weather.visibility} onChange={v => set({ weather: { ...event.weather!, visibility: v } })} disabled={off}/>
        <Field id="exe-current" text={t.current} value={event.weather.current} onChange={v => set({ weather: { ...event.weather!, current: v } })} disabled={off}/></>}
      {event.kind === 'EVIDENCE' && <Field id="exe-ref" error={check.of('exe-ref')} text={t.evidenceRef} value={event.reference} onChange={v => set({ reference: v })} disabled={off} max={400}/>}
      <Field id="exe-text" error={check.of('exe-text')} size="full" text={t.note} long value={event.text} onChange={v => set({ text: v })} disabled={off} max={4000}/></RecordFormSection>
      <EnterpriseActions layout="form" aria-label={t.recordEvent}><Button type="submit" disabled={off}>{t.recordEvent}</Button></EnterpriseActions></form>}
    {own && unrecorded && !recordable && <div role="status" data-state="event-not-recorded"><p>{t.eventNotRecorded}</p><p>{label(t, 'kind_' + own.kind)}{own.value && <> · {own.value} {own.unit}</>}{own.result && <> · {label(t, 'state_' + own.result)}</>}{own.reference && <> · <bdi>{own.reference}</bdi></>}
      {own.weather && <> · {Object.values(own.weather).filter(Boolean).join(', ')}</>}{own.text && <> · <bdi>{own.text}</bdi></>}</p></div>}
    {data.canTransition && data.allowedActions.length > 0 && <ReasonForm id="exe-transition-reason" title={t.masterActions} text={label(t, 'action_' + action)} t={t} disabled={off || !action} unsaved={unrecorded && action === 'COMPLETE'} why={t.recordEventFirst} note={unrecorded && <span className="text-sm" data-state="event-not-recorded">{t.eventNotRecorded}</span>} points={[!authority && openField('exe-authority', t.authority)]}
      min={action === 'ABORT' || action === 'COMPLETE' ? 20 : 10} onSubmit={r => void run(fieldOpsApi.transition(vessel, x, action, r, authority, endPosition))}>{reasonCheck => <>
      <Pair><label htmlFor="exe-action">{t.action}</label><select id="exe-action" disabled={off} value={action} onChange={e => setAction(e.target.value)}>
        {data.allowedActions.map(a => <option key={a} value={a}>{label(t, 'action_' + a)}</option>)}</select></Pair>
      <AuthorityPicker id="exe-authority" authorities={data.authorities} value={authority} onChange={setAuthority} t={t} disabled={off} check={reasonCheck}/>
      {(action === 'COMPLETE' || action === 'ABORT') && <Field id="exe-end" text={t.endPosition} value={endPosition} onChange={setEndPosition} disabled={off} max={400}/>}</>}
    </ReasonForm>}
    {data.canVerify && <ReasonForm id="exe-verify-reason" text={t.verify} t={t} disabled={off} onSubmit={r => void run(fieldOpsApi.verify(vessel, x, 'VERIFIED', r))}/>}
    {data.canVerify && <ReasonForm id="exe-reject-reason" text={t.rejectVerification} t={t} disabled={off} onSubmit={r => void run(fieldOpsApi.verify(vessel, x, 'REJECTED', r))}/>}
    <h2>{t.timeline}</h2>
    <ol className="field-ops-timeline">{data.timeline.map(e => <li key={e.sequence} data-kind={e.kind}>
      <DateTimeText value={e.occurredAt}/> · {label(t, 'kind_' + e.kind)}
      {e.value && <> · {e.value} {e.unit}</>}{e.result && <> · {label(t, 'state_' + e.result)}</>}{e.reference && <> · <SystemValue value={e.reference}/></>}
      {e.weather && <> · {[e.weather.windSpeedKn && `${e.weather.windSpeedKn} kn`, e.weather.windDirection, e.weather.seaState, e.weather.visibility, e.weather.current].filter(Boolean).join(', ')}</>}
      {e.position && <> · {e.position}</>}{e.reason && <> · {e.reason}</>}{e.text && <> · {e.text}</>}{e.duty && <> · {label(t, 'duty_' + e.duty)}</>}
    </li>)}</ol>
    <TugFactsPanel vessel={x.tugId} language={names.language} parts={['fuel']}/>
  </section>;
}

// ---- DEV-090 tug daily log ----
function NewLog({ vessel, t, disabled, offline, run, language, nav, canWrite, created }: NewProps) {
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10)), [watch, setWatch] = useState<string>('OTHER'), names = useTugNames();
  const [id] = useState(() => crypto.randomUUID());
  const check = useFormAttempt(date ? [] : [{ fieldId: 'log-date', label: t.logDate, message: fieldErrorText({ x: ['required'] }, 'x') ?? '' }]);
  return <section aria-label={t.createLog}>
    <RecordHead language={language} nav={nav} title={`${t.createLog} · ${names.tug(vessel)}`}/>
    {!canWrite ? <p role="alert">{t.denied}</p> : <RecordForm columns label={t.createLog} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" aria-label={t.createLog} noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) void run(fieldOpsApi.createLog(vessel, id, date, watch, emptyLog()), { screen: 'tug-daily-log', extra: created(id) }, true); }}>
      <RecordFormSection columns title={patternText('details')}>
        <Pair size="short"><label htmlFor="log-date">{t.logDate}</label><input id="log-date" type="date" required value={date} disabled={disabled} {...invalidProps(check.of('log-date'), 'log-date-error')} onChange={e => setDate(e.target.value)}/><FieldError id="log-date-error" message={check.of('log-date')}/></Pair>
        <Pair><label htmlFor="log-watch">{t.watch}</label><select id="log-watch" value={watch} disabled={disabled} onChange={e => setWatch(e.target.value)}>
          {watches.map(w => <option key={w} value={w}>{label(t, 'watch_' + w)}</option>)}</select></Pair>
      </RecordFormSection>
      <RecordFormActions sticky label={t.createLog} start={<Button type="button" variant="outline" disabled={disabled} onClick={() => nav.go(nav.back)}>{patternText('entity.cancel')}</Button>}
        submit={<Button type="submit" disabled={disabled}>{offline ? t.queueOffline : patternText('form.save')}</Button>}/></form></RecordForm>}
  </section>;
}
const numberOk = (v: string | null) => v === null || /^\d{1,9}(?:\.\d{1,2})?$/.test(v);
function LogPanel({ data: read, vessel, t, disabled, offline, run, language, nav, mode, open }: RecordProps & { data: LogView }) {
  // Read only until its form is opened; the server decides who may open it.
  const data = { ...read, canEdit: read.canEdit && mode === 'edit' };
  const l = data.log, r = data.reconciliation, names = useTugNames();
  const [form, setForm] = useState<LogContent>(() => l.content), edit = !data.canEdit || disabled;
  const [authority, setAuthority] = useState(data.authorities.length === 1 ? data.authorities[0].id : '');
  const set = (patch: Partial<LogContent>) => setForm(f => ({ ...f, ...patch }));
  // What keeps Save from sending, one entry for each field, in the order of the page. The rules are the ones Save always had.
  const problems: { fieldId: string; label: string; message: string }[] = [], bad = (fieldId: string, text: string, code: string) => problems.push({ fieldId, label: text, message: fieldErrorText({ x: [code] }, 'x') ?? '' });
  form.meters.forEach((m, i) => { if (m.meter.trim() === '') bad(`log-meter-${i}`, t.meter, 'required'); else if (form.meters.findIndex(x => x.meter.trim() === m.meter.trim()) !== i) bad(`log-meter-${i}`, t.meter, 'invalid');
    if (!numberOk(m.opening)) bad(`log-open-${i}`, t.opening, 'invalid'); if (!numberOk(m.closing)) bad(`log-close-${i}`, t.closing, 'invalid'); });
  if (!numberOk(form.fuel.quantity)) bad('log-fuel', t.value, 'invalid');
  const check = useFormAttempt(problems), unsaved = mode === 'edit' && form !== l.content, leaving = useLeaveGuard(unsaved);
  // A wrong value is named at its field at once, an empty required field after the first attempt to save.
  const errorOf = (id: string, value: string | null) => value?.trim() ? problems.find(x => x.fieldId === id)?.message : check.of(id);
  return <section aria-label={t.screenDailyLog}>
    <RecordHead language={language} nav={nav} title={<>{names.tug(l.vesselId)} · <DateTimeText value={l.logDate}/> · {label(t, 'watch_' + l.watch)}</>} edit={read.canEdit && mode !== 'edit' && !disabled ? () => open('edit') : null}
      actions={data.canSubmit && mode !== 'edit' && <Button type="button" size="sm" variant="outline" disabled={disabled || offline} onClick={() => void run(fieldOpsApi.submitLog(vessel, l), undefined, true)}>{t.submit}</Button>}/>
    <ShiftHeader title={names.tug(l.vesselId)} context={<>{t.recordNo} <SystemValue value={l.id.slice(0, 8)}/></>} shiftLabel={t.watch} shift={label(t, 'watch_' + l.watch)}
      badges={<><StateBadge state={l.state} t={t}/> <StateBadge state={data.masterReview} t={t}/></>}/>
    <p>{t.state}: <StateBadge state={l.state} t={t}/> · {t.masterReview}: <StateBadge state={data.masterReview} t={t}/> · r{l.revision}</p>
    <p>{t.capturedAt}: {l.capturedAt ? <DateTimeText value={l.capturedAt}/> : t.notRecorded} · {t.syncedAt}: <DateTimeText value={l.syncedAt}/></p>
    <h2>{t.reconciliation}</h2>
    <p><StateBadge state={r.state} t={t}/> · {t.jobsCompleted}: {r.jobsCompleted} · {t.operatingHours}: {r.operatingHours ?? t.unknownValue}{r.openInterval && ` (${t.openInterval})`}
      {' '}· {t.meterHours}: {r.meterHours ?? t.unknownValue} · {t.defectsReported}: {data.defectsReported} · {t.safetyEvents}: <Badge tone="warning">{t.unknownValue}</Badge></p>
    {r.reasons.length > 0 && <ul>{r.reasons.map((x, i) => <li key={i} data-reason={x.code}><SystemValue value={x.code}/>{x.subject && <> · {x.subject}</>}</li>)}</ul>}
    {l.state === 'DRAFT' && <><h3>{t.blockers}</h3><Codes items={data.submitBlockers} empty={t.noBlockers}/></>}
    {mode !== 'edit' ? <LogFacts content={l.content} data={data} vessel={l.vesselId} t={t}/> : <RecordForm columns label={t.screenDailyLog} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" noValidate aria-label={t.screenDailyLog} onSubmit={e => { e.preventDefault(); if (check.pass()) void run(fieldOpsApi.updateLog(vessel, l, form), undefined, true); }}>
      <RecordFormSection columns title={patternText('details')}>
        <Field id="log-tz" text={t.timeZone} value={form.timeZone} onChange={v => set({ timeZone: v })} disabled={edit} max={64}/>
        <Field id="log-summary" size="full" text={t.dailySummary} long value={form.dailySummary} onChange={v => set({ dailySummary: v })} disabled={edit} max={8000}/>
      </RecordFormSection>
      <RecordFormSection columns="rows" fieldset title={t.meters}>
        {form.meters.map((m, i) => { const up = (patch: Partial<typeof m>) => set({ meters: form.meters.map(y => y.id === m.id ? { ...y, ...patch } : y) });
          return <div key={m.id} className="form-row">
            <div className="form-row__head"><h4 className="form-row__title">{i + 1}. {m.meter || t.meter}</h4><Button type="button" size="sm" variant="outline" disabled={edit} onClick={() => set({ meters: form.meters.filter(y => y.id !== m.id) })}>{t.remove}</Button></div>
            <div className="form-grid">
            <Field id={`log-meter-${i}`} required error={errorOf(`log-meter-${i}`, m.meter)} text={t.meter} value={m.meter} onChange={v => up({ meter: v ?? '' })} disabled={edit} max={60}/>
            <Field id={`log-open-${i}`} size="short" error={errorOf(`log-open-${i}`, m.opening)} text={t.opening} value={m.opening} onChange={v => up({ opening: v })} disabled={edit} max={14}/>
            <Field id={`log-close-${i}`} size="short" error={errorOf(`log-close-${i}`, m.closing)} text={t.closing} value={m.closing} onChange={v => up({ closing: v })} disabled={edit} max={14}/>
            <Field id={`log-reset-${i}`} text={t.resetEvidence} value={m.resetEvidenceRef} onChange={v => up({ resetEvidenceRef: v })} disabled={edit} max={400}/></div></div>; })}
        <Button type="button" variant="outline" disabled={edit || form.meters.length >= 20} onClick={() => set({ meters: [...form.meters, { id: crypto.randomUUID(), meter: '', opening: null, closing: null, resetEvidenceRef: null }] })}>{t.add}</Button>
      </RecordFormSection>
      <RecordFormSection columns fieldset title={t.fuel}>
        <Field id="log-fuel" size="short" error={errorOf('log-fuel', form.fuel.quantity)} text={t.value} value={form.fuel.quantity} onChange={v => set({ fuel: { ...form.fuel, quantity: v } })} disabled={edit} max={14}/>
        <Pair size="short"><label htmlFor="log-fuel-unit">{t.unit}</label><select id="log-fuel-unit" disabled={edit} value={form.fuel.unit ?? ''} onChange={e => set({ fuel: { ...form.fuel, unit: e.target.value || null } })}>
          <option value="">{t.unknownOption}</option>{fuelUnits.map(u => <option key={u} value={u}>{u}</option>)}</select></Pair>
        <Field id="log-fuel-src" text={t.fuelSource} value={form.fuel.sourceRef} onChange={v => set({ fuel: { ...form.fuel, sourceRef: v } })} disabled={edit} max={400}/>
      </RecordFormSection>
      <fieldset className="form-section"><legend>{t.executions}</legend><div className="form-section__body form-choices">{data.executions.length === 0 ? <p>{t.noExecutions}</p> : data.executions.map(x => <label key={x.id}>
        <input type="checkbox" disabled={edit} checked={form.executionIds.includes(x.id)} onChange={e => set({ executionIds: e.target.checked ? [...form.executionIds, x.id] : form.executionIds.filter(y => y !== x.id) })}/>
        <span><DateTimeText value={x.startedAt}/> · {label(t, 'state_' + x.state)}</span></label>)}</div></fieldset>
      <TugChoiceList id="log-defects" label={t.defectIds} field="DEFECT" vessel={l.vesselId} disabled={edit} max={100} value={form.defectIds} onChange={defectIds => set({ defectIds })}/>
      <RecordFormActions sticky label={t.save} problems={check.shown} note={form !== l.content && patternText('unsaved')} start={<Button type="button" variant="outline" disabled={disabled} onClick={() => open()}>{patternText('entity.cancel')}</Button>}
        submit={data.canEdit && <Button type="submit" disabled={edit}>{offline ? t.queueOffline : t.save}</Button>}/>
    </form>{leaving}</RecordForm>}
    {data.canReview && <ReasonForm id="log-review-reason" text={t.masterVerify} t={t} disabled={disabled || offline} unsaved={unsaved} points={[!authority && openField('log-review-authority', t.authority)]} onSubmit={x => void run(fieldOpsApi.reviewLog(vessel, l, 'VERIFY', x, authority))}>
      {reasonCheck => <AuthorityPicker id="log-review-authority" authorities={data.authorities} value={authority} onChange={setAuthority} t={t} disabled={disabled} check={reasonCheck}/>}</ReasonForm>}
    {data.canReview && <ReasonForm id="log-return-reason" text={t.masterReturn} t={t} disabled={disabled || offline} unsaved={unsaved} points={[!authority && openField('log-review-authority', t.authority)]} onSubmit={x => void run(fieldOpsApi.reviewLog(vessel, l, 'RETURN', x, authority))}/>}
    <h2>{t.reviews}</h2>{data.reviews.length === 0 ? <p>{t.noReviews}</p> : <ul>{data.reviews.map(v => <li key={v.id} data-decision={v.decision}>
      {label(t, 'decision_' + v.decision)} · {label(t, 'duty_' + v.duty)} · <StateBadge state={v.reconciliation} t={t}/> · {v.reason} · <DateTimeText value={v.decidedAt}/></li>)}</ul>}
    <h2>{t.revisions}</h2><ul>{data.revisions.map(v => <li key={v.revision}>r{v.revision} · {label(t, 'state_' + v.state)} · <SystemValue value={v.reasonCode}/> · <DateTimeText value={v.syncedAt}/></li>)}</ul>
  </section>;
}

// The entered facts of a log. A fact that nobody entered is named as not recorded.
function LogFacts({ content: c, data, vessel, t }: { content: LogContent; data: LogView; vessel: string; t: Copy }) {
  const none = t.notRecorded, linked = data.executions.filter(x => c.executionIds.includes(x.id)), text = (v: string | null) => v === null ? none : <bdi>{v}</bdi>;
  const fact = (label: string, value: ReactNode, size?: FieldSize): RecordFact => ({ key: label, label, value, size });
  return <RecordFacts groups={[
    { title: patternText('details'), items: [fact(t.timeZone, c.timeZone ?? none), fact(t.dailySummary, c.dailySummary ?? none, 'full')] },
    { title: t.meters, items: c.meters.length === 0 ? [fact(t.meter, none)] : c.meters.map(m => ({ key: m.id, label: <bdi>{m.meter}</bdi>, value: <>{t.opening}: {m.opening ?? t.unknownValue} · {t.closing}: {m.closing ?? t.unknownValue}{m.resetEvidenceRef && <> · {t.resetEvidence}: <bdi>{m.resetEvidenceRef}</bdi></>}</> })) },
    { title: t.fuel, items: [fact(t.value, c.fuel.quantity === null ? none : `${c.fuel.quantity} ${c.fuel.unit ?? t.unknownValue}`), fact(t.fuelSource, text(c.fuel.sourceRef))] },
    { key: 'links', items: [fact(t.executions, linked.length === 0 ? none : <ul>{linked.map(x => <li key={x.id}><DateTimeText value={x.startedAt}/> · {label(t, 'state_' + x.state)}</li>)}</ul>),
      fact(t.defectIds, c.defectIds.length === 0 ? none : <ul>{c.defectIds.map(x => <li key={x}><TugChoiceName id={x} field="DEFECT" vessel={vessel}/></li>)}</ul>)] }]}/>;
}

// ---- DEV-111 drydock planning ----
function NewPackage({ vessel, t, disabled, offline, run, language, nav, canWrite, created }: NewProps) {
  const [id] = useState(() => crypto.randomUUID());
  // UAT QA-005: a new package used to be saved with nothing in it ("unnamed package"). It names its project reference, its yard or its
  // planned start before the first save; the rest stays a draft (server: 422 record_identity_missing).
  const [project, setProject] = useState(''), [yard, setYard] = useState(''), [start, setStart] = useState(''), [empty, setEmpty] = useState(false);
  const save = () => {
    const named = !!project.trim() || !!yard.trim() || !!start; setEmpty(!named); if (!named) return;
    void run(fieldOpsApi.saveDrydock(vessel, id, null, { ...emptyDrydock(), projectReference: project.trim() || null, yard: yard.trim() || null, plannedStart: start || null }), { screen: 'drydock-planning', extra: created(id) });
  };
  return <section aria-label={t.createPackage}><RecordHead language={language} nav={nav} title={t.createPackage}/>
    {!canWrite ? <p role="alert">{t.denied}</p> : <><form className="form-sheet" noValidate aria-label={t.createPackage} onSubmit={e => { e.preventDefault(); save(); }}>
      {empty && <p role="alert" data-testid="record-identity-missing">{businessProblemMessage('record_identity_missing', language)}</p>}
      {/* QA-007: the vessel is the first field of a new drydock package opened by New of the grid. */}
      <NewRecordVesselField language={language}/>
      <Field id="dd-new-project" text={t.projectReference} value={project} onChange={v => setProject(v ?? '')} disabled={disabled || offline}/>
      <Field id="dd-new-yard" text={t.yard} value={yard} onChange={v => setYard(v ?? '')} disabled={disabled || offline}/>
      <Pair size="short" rowStart><label htmlFor="dd-new-start">{t.plannedStart}</label><input id="dd-new-start" type="date" disabled={disabled || offline} value={start} onChange={e => setStart(e.target.value)}/></Pair></form>
      <RecordFormActions sticky label={t.createPackage} start={<Button type="button" variant="outline" onClick={() => nav.go(nav.back)}>{patternText('entity.cancel')}</Button>}
      submit={<Button type="button" disabled={disabled || offline} onClick={save}>{patternText('form.save')}</Button>}/></>}
  </section>;
}
// DESIGN-D5-20261206 (Takvim.dc.html "Havuzlama"): the packages on one time axis from their planned dates. A package without a
// planned start is "date unknown"; one without a planned finish is open-ended. The range spans the recorded dates only.
const laneTone = (state: string): LaneTone => state === 'CANCELLED' ? 'neutral' : ['COMPLETED', 'VERIFIED'].includes(state) ? 'info' : state === 'DRAFT' ? 'neutral' : 'accent';
function DrydockLane({ items, t, open }: { items: readonly DrydockRow[]; t: Copy; open: (row: DrydockRow) => void }) {
  const [lang] = useAppLanguage(), k = insightsCopy[lang], [today] = useState(() => new Date().toISOString().slice(0, 10));
  const days = items.flatMap(i => [i.plannedStart, i.plannedFinish]).filter((d): d is string => !!d).sort();
  const shift = (day: string, n: number) => new Date(Date.parse(day + 'T00:00:00Z') + n * 86400000).toISOString().slice(0, 10);
  const from = shift(days[0] ?? today, -14), to = shift(days.at(-1) ?? shift(today, 180), 14);
  const format = (day: string) => new Intl.DateTimeFormat(lang, { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'UTC' }).format(new Date(day + 'T00:00:00Z'));
  return <TimeLane data-testid="drydock-lane" label={k.laneDrydock} rowHeader={k.rowPackage} from={from} to={to} formatDay={format}
    rows={items.map(i => ({ id: i.id, label: i.projectReference ?? t.unnamed, sub: i.yard ?? t.unknownValue,
      bars: [{ id: 'plan', start: i.plannedStart, end: i.plannedFinish, label: label(t, 'state_' + i.state), tone: laneTone(i.state), onOpen: () => open(i) }] }))}/>;
}
function DrydockFacts({ data, vessel, t }: { data: DrydockView; vessel: string; t: Copy }) {
  const c = data.package.content, x = c.external, none = t.notRecorded, text = (v: string | null) => v === null ? none : <bdi>{v}</bdi>;
  const fact = (label: string, value: ReactNode, size?: FieldSize): RecordFact => ({ key: label, label, value, size });
  return <><RecordFacts groups={[
    { title: patternText('details'), items: [fact(t.projectReference, text(c.projectReference)), fact(t.yard, text(c.yard)), { ...fact(t.plannedStart, <DateTimeText value={c.plannedStart} empty={none}/>), rowStart: true }, fact(t.plannedFinish, <DateTimeText value={c.plannedFinish} empty={none}/>)] },
    { title: t.external, items: [fact(t.estimatedCost, x.estimatedCost === null ? none : `${x.estimatedCost} ${x.currency ?? ''}`), fact(t.vendor, text(x.vendor)), fact(t.budgetReference, text(x.budgetReference))] }]}>
    <p className="form-section__description"><small>{t.externalBoundary}</small></p></RecordFacts>
    <h3>{t.scopeItems}</h3>{c.items.length === 0 ? <p>{none}</p> : <ul className="field-ops-scope">{c.items.map(i => { const s = data.readiness.items.find(y => y.itemId === i.id);
      return <li key={i.id} data-item-state={s?.state ?? 'UNKNOWN'}><RecordFacts groups={[{ title: <>{i.title} {s && <StateBadge state={s.state} t={t}/>}</>,
        items: [fact(t.category, label(t, 'cat_' + i.category)), fact(t.priority, i.priority ? label(t, 'prio_' + i.priority) : none), fact(t.equipment, i.equipmentId ? <TugChoiceName id={i.equipmentId} field="ASSET" vessel={vessel} drydock/> : none),
          fact(t.workPackage, text(i.workPackage)), fact(t.classRequirement, text(i.classRequirement)), fact(t.statutoryRequirement, text(i.statutoryRequirement))] }]}>
        {i.links.length > 0 && <div><h4>{t.links}</h4><ul>{i.links.map(l => { const ls = s?.links.find(y => y.kind === l.kind && y.targetId === l.targetId);
          return <li key={l.kind + l.targetId} data-link-state={ls?.state ?? 'UNKNOWN'}>{label(t, 'link_' + l.kind)}: <TugChoiceName id={l.targetId} field={l.kind} vessel={vessel} drydock/> · r{l.pinnedRevision}{ls && <> · <StateBadge state={ls.state} t={t}/> <SystemValue value={ls.reason}/></>}</li>; })}</ul></div>}</RecordFacts></li>; })}</ul>}
    {c.completionEvidence.length > 0 && <><h3>{t.completionEvidence}</h3><ul>{c.completionEvidence.map(e => <li key={e.id}><bdi>{e.reference}</bdi>{e.note && <> · {e.note}</>}</li>)}</ul></>}</>;
}
function DrydockPanel({ data: read, vessel, t, disabled, offline, run, language, nav, mode, open }: RecordProps & { data: DrydockView }) {
  // Read only until its form is opened; the cancel step has its own address. The server decides who may take either.
  const data = { ...read, canEdit: read.canEdit && mode === 'edit' }, steps = read.allowedActions.filter(a => (a === 'CANCEL') === (mode === 'remove'));
  const p = data.package, r = data.readiness, off = disabled || offline;
  const [form, setForm] = useState<DrydockContent>(() => p.content), edit = !data.canEdit || off;
  const [action, setAction] = useState<string>(steps[0] ?? ''), [note, setNote] = useState<string | null>(null);
  const set = (patch: Partial<DrydockContent>) => setForm(f => ({ ...f, ...patch }));
  const status = (item: string) => r.items.find(i => i.itemId === item);
  // What keeps Save from sending, one entry for each field, in the order of the page. The rules are the ones Save always had.
  const problems: { fieldId: string; label: string; message: string }[] = [], bad = (fieldId: string, text: string, code: string) => problems.push({ fieldId, label: text, message: fieldErrorText({ x: [code] }, 'x') ?? '' });
  if (form.external.estimatedCost !== null && !/^\d{1,12}(?:\.\d{1,2})?$/.test(form.external.estimatedCost)) bad('dd-cost', t.estimatedCost, 'invalid');
  if (form.external.currency !== null && !/^[A-Z]{3}$/.test(form.external.currency)) bad('dd-currency', t.currency, 'invalid');
  form.items.forEach((i, n) => { if (i.title.trim() === '') bad(`dd-title-${n}`, t.itemTitle, 'required'); i.links.forEach((l, k) => { if (!isGuid(l.targetId) || l.pinnedRevision < 1) bad(`dd-lt-${n}-${k}`, t.targetId, 'required'); }); });
  form.completionEvidence.forEach((e, n) => { if (e.reference.trim() === '') bad(`dd-ev-${n}`, t.evidenceRef, 'required'); });
  const check = useFormAttempt(problems), unsaved = mode === 'edit' && form !== p.content, leaving = useLeaveGuard(unsaved);
  const stepCheck = useFormRules([action === 'CANCEL' && !note && openField('dd-note', t.note)]);
  // A wrong format is named at its field at once, an empty required field after the first attempt to save.
  const errorOf = (id: string) => ['dd-cost', 'dd-currency'].includes(id) ? problems.find(x => x.fieldId === id)?.message : check.of(id);
  const upItem = (id: string, patch: Partial<ScopeItem>) => set({ items: form.items.map(i => i.id === id ? { ...i, ...patch } : i) });
  const stepForm = steps.length > 0 && mode !== 'edit' && <form className="form-sheet" noValidate aria-label={t.transition} onSubmit={e => { e.preventDefault(); if (action && stepCheck.pass()) void run(fieldOpsApi.transitionDrydock(vessel, p, action, note)); }}>{stepCheck.summary}
      <div className="form-grid"><Pair><label htmlFor="dd-action">{t.action}</label><select id="dd-action" disabled={off} value={action} onChange={e => setAction(e.target.value)}>
        {steps.map(a => <option key={a} value={a}>{label(t, 'ddaction_' + a)}</option>)}</select></Pair>
      <Field id="dd-note" error={stepCheck.of('dd-note')} size="full" text={t.note} long value={note} onChange={setNote} disabled={off} max={1000}/></div>
      <EnterpriseActions layout="form" aria-label={t.transition}><Button type="submit" disabled={off || !action}>{label(t, 'ddaction_' + action)}</Button></EnterpriseActions></form>;
  return <section className="record-page-flow" aria-label={t.screenDrydock}>
    <RecordHead language={language} nav={nav} title={p.content.projectReference ?? t.unnamed} edit={read.canEdit && mode !== 'edit' && !off ? () => open('edit') : null}
      remove={read.allowedActions.includes('CANCEL') && mode !== 'remove' ? { label: label(t, 'ddaction_CANCEL'), run: () => open('remove') } : null}/>
    {mode === 'remove' && stepForm}
    <p>{t.state}: <StateBadge state={p.state} t={t}/> · r{p.revision} · {t.readiness}: <StateBadge state={r.state} t={t}/></p>
    <AboutNote><p>{t.readinessMeaning}</p></AboutNote>
    <p>{t.unlinked}: {r.unlinked} · {t.overdue}: {r.overdue} · {t.stale}: {r.stale} · {t.unavailableLinks}: {r.unavailable}</p>
    {r.stale > 0 && <p role="alert">{t.staleNotice}</p>}
    {data.unreadableLinkKinds.length > 0 && <p role="alert">{t.unreadableLinks}: {data.unreadableLinkKinds.map(k => label(t, 'link_' + k)).join(', ')}</p>}
    {p.state === 'DRAFT' && <><h3>{t.planBlockers}</h3><Codes items={data.planBlockers} empty={t.noBlockers}/></>}
    {p.state === 'IN_PROGRESS' && <><h3>{t.completeBlockers}</h3><Codes items={data.completeBlockers} empty={t.noBlockers}/></>}
    {mode !== 'edit' ? <DrydockFacts data={data} vessel={vessel} t={t}/> : <RecordForm columns label={t.screenDrydock} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" noValidate aria-label={t.screenDrydock} onSubmit={e => { e.preventDefault(); if (check.pass()) void run(fieldOpsApi.saveDrydock(vessel, p.id, p, form)); }}>
      <RecordFormSection columns title={patternText('details')}>
        <Field id="dd-project" text={t.projectReference} value={form.projectReference} onChange={v => set({ projectReference: v })} disabled={edit}/>
        <Field id="dd-yard" text={t.yard} value={form.yard} onChange={v => set({ yard: v })} disabled={edit}/>
        <Pair size="short" rowStart><label htmlFor="dd-start">{t.plannedStart}</label><input id="dd-start" type="date" disabled={edit} value={form.plannedStart ?? ''} onChange={e => set({ plannedStart: e.target.value || null })}/></Pair>
        <Pair size="short"><label htmlFor="dd-finish">{t.plannedFinish}</label><input id="dd-finish" type="date" disabled={edit} value={form.plannedFinish ?? ''} onChange={e => set({ plannedFinish: e.target.value || null })}/></Pair>
      </RecordFormSection>
      <RecordFormSection columns fieldset title={t.external} description={t.externalBoundary}>
        <Field id="dd-cost" size="short" error={errorOf('dd-cost')} text={t.estimatedCost} value={form.external.estimatedCost} onChange={v => set({ external: { ...form.external, estimatedCost: v } })} disabled={edit} max={15}/>
        <Field id="dd-currency" size="short" error={errorOf('dd-currency')} text={t.currency} value={form.external.currency} onChange={v => set({ external: { ...form.external, currency: v?.toUpperCase() ?? null } })} disabled={edit} max={3}/>
        <Field id="dd-vendor" text={t.vendor} value={form.external.vendor} onChange={v => set({ external: { ...form.external, vendor: v } })} disabled={edit}/>
        <Field id="dd-budget" text={t.budgetReference} value={form.external.budgetReference} onChange={v => set({ external: { ...form.external, budgetReference: v } })} disabled={edit}/>
      </RecordFormSection>
      <RecordFormSection columns="rows" fieldset title={t.scopeItems}>
        {form.items.map((i, n) => { const s = status(i.id);
          return <div key={i.id} data-item-state={s?.state ?? 'UNSAVED'} className="form-row">
            <div className="form-row__head"><h4 className="form-row__title">{n + 1}. {i.title || t.itemTitle}</h4>{s ? <StateBadge state={s.state} t={t}/> : <Badge tone="warning">{t.unsaved}</Badge>}
              <Button type="button" size="sm" variant="outline" disabled={edit} onClick={() => set({ items: form.items.filter(y => y.id !== i.id) })}>{t.remove}</Button></div>
            <div className="form-grid">
            <Pair><label htmlFor={`dd-cat-${n}`}>{t.category}</label><select id={`dd-cat-${n}`} disabled={edit} value={i.category} onChange={e => upItem(i.id, { category: e.target.value as ScopeItem['category'] })}>
              {categories.map(c => <option key={c} value={c}>{label(t, 'cat_' + c)}</option>)}</select></Pair>
            <Field id={`dd-title-${n}`} required error={errorOf(`dd-title-${n}`)} text={t.itemTitle} value={i.title} onChange={v => upItem(i.id, { title: v ?? '' })} disabled={edit}/>
            <Pair><TugChoicePicker drydock id={`dd-eq-${n}`} label={t.equipment} field="ASSET" vessel={vessel} disabled={edit} value={i.equipmentId} onChange={equipmentId => upItem(i.id, { equipmentId })}/></Pair>
            <Field id={`dd-wp-${n}`} text={t.workPackage} value={i.workPackage} onChange={v => upItem(i.id, { workPackage: v })} disabled={edit}/>
            <Field id={`dd-class-${n}`} text={t.classRequirement} value={i.classRequirement} onChange={v => upItem(i.id, { classRequirement: v })} disabled={edit} max={1000}/>
            <Field id={`dd-stat-${n}`} text={t.statutoryRequirement} value={i.statutoryRequirement} onChange={v => upItem(i.id, { statutoryRequirement: v })} disabled={edit} max={1000}/>
            <Pair size="short"><label htmlFor={`dd-prio-${n}`}>{t.priority}</label><select id={`dd-prio-${n}`} disabled={edit} value={i.priority ?? ''} onChange={e => upItem(i.id, { priority: (e.target.value || null) as ScopeItem['priority'] })}>
              <option value="">{t.unknownOption}</option>{priorities.map(c => <option key={c} value={c}>{label(t, 'prio_' + c)}</option>)}</select></Pair>
            </div>
            <fieldset><legend>{t.links}</legend>
              {i.links.map((l, k) => { const ls = s?.links.find(x => x.kind === l.kind && x.targetId === l.targetId);
                const upLink = (patch: Partial<typeof l>) => upItem(i.id, { links: i.links.map((y, j) => j === k ? { ...y, ...patch } : y) });
                return <div key={k} data-link-state={ls?.state ?? 'UNSAVED'} className="form-row">
                  <div className="form-grid">
                  <Pair><label htmlFor={`dd-lk-${n}-${k}`}>{t.linkKind}</label><select id={`dd-lk-${n}-${k}`} disabled={edit} value={l.kind} onChange={e => upLink({ kind: e.target.value as typeof l.kind, targetId: '', pinnedRevision: 1 })}>
                    {linkKinds.map(c => <option key={c} value={c}>{label(t, 'link_' + c)}</option>)}</select></Pair>
                  <Pair><TugChoicePicker key={l.kind} drydock id={`dd-lt-${n}-${k}`} label={t.targetId} field={l.kind} vessel={vessel} disabled={edit} value={l.targetId || null} onChange={(v, pinnedRevision) => upLink({ targetId: v ?? '', pinnedRevision })}/><FieldError id={`dd-lt-${n}-${k}-error`} message={errorOf(`dd-lt-${n}-${k}`)}/></Pair>
                  <div className="form-row__tail"><small>{t.pinnedRevision}: {l.pinnedRevision}</small>
                  {ls && <> <StateBadge state={ls.state} t={t}/> <SystemValue value={ls.reason}/>{ls.state === 'STALE' && ls.currentRevision !== null && !edit &&
                    <Button type="button" size="sm" variant="outline" onClick={() => upLink({ pinnedRevision: ls.currentRevision! })}>{t.repin} r{ls.currentRevision}</Button>}</>}
                  <Button type="button" size="sm" variant="outline" disabled={edit} onClick={() => upItem(i.id, { links: i.links.filter((_, j) => j !== k) })}>{t.remove}</Button></div></div></div>; })}
              <Button type="button" size="sm" variant="outline" disabled={edit || i.links.length >= 20} onClick={() => upItem(i.id, { links: [...i.links, { kind: 'WORK_ORDER', targetId: '', pinnedRevision: 1 }] })}>{t.addLink}</Button>
            </fieldset></div>; })}
        <Button type="button" variant="outline" disabled={edit || form.items.length >= 200} onClick={() => set({ items: [...form.items, { id: crypto.randomUUID(), category: 'OTHER', title: '', equipmentId: null,
          workPackage: null, classRequirement: null, statutoryRequirement: null, priority: null, links: [] }] })}>{t.addItem}</Button>
      </RecordFormSection>
      <RecordFormSection columns="rows" fieldset title={t.completionEvidence}>
        {form.completionEvidence.map((x, n) => <div key={x.id} className="form-row"><div className="form-grid"><Field id={`dd-ev-${n}`} required error={errorOf(`dd-ev-${n}`)} text={t.evidenceRef} value={x.reference} max={400} disabled={edit}
          onChange={v => set({ completionEvidence: form.completionEvidence.map(y => y.id === x.id ? { ...y, reference: v ?? '' } : y) })}/>
          <div className="form-row__tail"><Button type="button" size="sm" variant="outline" disabled={edit} onClick={() => set({ completionEvidence: form.completionEvidence.filter(y => y.id !== x.id) })}>{t.remove}</Button></div></div></div>)}
        <Button type="button" variant="outline" disabled={edit || form.completionEvidence.length >= 50} onClick={() => set({ completionEvidence: [...form.completionEvidence, { id: crypto.randomUUID(), reference: '', note: null }] })}>{t.add}</Button>
      </RecordFormSection>
      <RecordFormActions sticky label={t.save} problems={check.shown} note={form !== p.content && patternText('unsaved')} start={<Button type="button" variant="outline" disabled={disabled} onClick={() => open()}>{patternText('entity.cancel')}</Button>}
        submit={data.canEdit && <Button type="submit" disabled={edit}>{t.save}</Button>}/>
    </form>{leaving}</RecordForm>}
    {mode !== 'remove' && stepForm}
    {data.canVerify && <ReasonForm id="dd-verify" text={t.verify} t={t} disabled={off} unsaved={unsaved} onSubmit={x => void run(fieldOpsApi.verifyDrydock(vessel, p, 'VERIFY', x))}/>}
    {data.canVerify && <ReasonForm id="dd-reject" text={t.rejectVerification} t={t} disabled={off} unsaved={unsaved} onSubmit={x => void run(fieldOpsApi.verifyDrydock(vessel, p, 'REJECT', x))}/>}
    <h2>{t.timeline}</h2>
    <ol className="field-ops-timeline">
      <li>{t.plannedWindow}: <DateTimeText value={p.content.plannedStart}/> → <DateTimeText value={p.content.plannedFinish}/></li>
      {p.actualStart && <li>{t.actualStart}: <DateTimeText value={p.actualStart}/></li>}
      {p.actualFinish && <li>{t.actualFinish}: <DateTimeText value={p.actualFinish}/></li>}
      {data.timeline.map(e => <li key={e.revision} data-reason={e.reasonCode}>r{e.revision} · <SystemValue value={e.reasonCode}/> · {label(t, 'state_' + e.state)}{e.note && <> · {e.note}</>} · <DateTimeText value={e.savedAt}/></li>)}
    </ol>
  </section>;
}
