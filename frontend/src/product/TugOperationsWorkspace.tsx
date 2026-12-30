import { useCallback, useEffect, useRef, useState } from 'react';
import { localizedCopy } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { AboutNote } from '../components/patterns';
import { ListHeader } from './ListHeader';
import { EnterpriseChrome } from './EnterpriseChrome';
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns';
import { ApiError, session, type Session } from './api';
import { isGuid } from './identifiers';
import { historyOutcomes, loadCapability, loadHistory, queuedState, TugOperationsOfflineQueue, type CapturePayload, type HistoryFilter, type HistoryItem,
  type HistoryOutcome, type OfflineCapability, type QueuedCapture, type TugSnapshot } from './tug-operations-api';
import { TugNamesProvider, useTugNames } from './tug-names';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { SystemValue } from '../components/CodeLabel';
import { codeLabel } from '../lib/code-label';
import { formatDay } from '../lib/datetime';
import { navigateTo } from './app-navigation';
import { hasPresentationText } from '../i18n/presentation';
import { businessProblemMessage } from './request-problem';
import { TugVesselGrid, tugFleetCopy } from './TugFleet';
import { DefinitionFacts, DefinitionPanel, RecordFormActions, RecordFormSection, type GridColumn } from '../components/patterns';
import { ListGrid, occurring } from './ListGrid';
import { operationCopy, operationVesselLabel } from './OperationGrid';
import { tugFleetApi, type TugFleetVessel } from './tug-api';
import { tugLabel } from './tug-labels';
import { openField, useFormRules } from './form-rules';
import { useLeaveGuard } from './use-leave-guard';
import { JobNumber } from './TugJobNumber';

// S10 WP-B screens: DEV-091 tug-operation-history (13.02 screen 185), DEV-092 tug-operations-offline (Tug Ops offline
// queue) and DEV-119 tug-demo-journey. Server authority only: nothing here starts, releases, verifies or resolves on
// its own; "queued" is never "sent"; unknown/unverified is never shown as a green ready state.
const base = localizedCopy('TugOperations_tsx_copy'), towage = localizedCopy('Towage_tsx_copy');
const copyOf = (language: AppLocale) => ({ ...base[language], tugId: towage[language].tug });
type Copy = ReturnType<typeof copyOf>;
export const tugOperationScreens = ['tug-operation-history', 'tug-operations-offline', 'tug-demo-journey'] as const;
type Screen = typeof tugOperationScreens[number];
const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;

export function tugOperationsRoute(href: string) {
  const url = new URL(href, 'http://local'), params = url.searchParams;
  const match = /^\/app\/(tug-operation-history|tug-operations-offline|tug-demo-journey)\/?$/.exec(url.pathname);
  const value = (k: string) => params.get(k) ?? '';
  const invalid = !match || [...params.keys()].some(k => !['vessel', 'job'].includes(k) || params.getAll(k).length !== 1) || ['vessel', 'job'].some(k => value(k) !== '' && !isGuid(value(k)));
  return { screen: (match?.[1] ?? 'tug-operation-history') as Screen, vessel: value('vessel'), job: value('job'), invalid };
}
export const tugOperationsHref = (screen: Screen, vessel: string, job = '') => `/app/${screen}?vessel=${vessel}${job ? `&job=${job}` : ''}`;

// Recorded/verified states are informational (never a green "safe" tone); open, unknown or refused states warn.
function Tone({ state, t }: { state: string; t: Copy }) {
  const tone = ['COMPLETED', 'VERIFIED_WITH_EVIDENCE', 'Committed', 'ServerRetained'].includes(state) ? 'info'
    : ['ABORTED', 'CANCELLED', 'VERIFICATION_REJECTED', 'MaterialConflict', 'Rejected'].includes(state) ? 'danger' : 'warning';
  return <Badge tone={tone} data-state={state}>{label(t, 'state_' + state)}</Badge>;
}

export function TugOperationsWorkspace() {
  const [lang, language] = useAppLanguage(), t = copyOf(lang);
  const [route] = useState(() => tugOperationsRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0), [offline, setOffline] = useState(!navigator.onLine);
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true);
    addEventListener('online', on); addEventListener('offline', off);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); };
  }, []);
  useEffect(() => { const c = new AbortController(); session(c.signal).then(setUser).catch(() => setUser(null)); return () => c.abort(); }, []);
  const titles: Record<Screen, string> = { 'tug-operation-history': t.screenHistory, 'tug-operations-offline': t.screenOffline, 'tug-demo-journey': t.screenDemo };
  return <TugNamesProvider vessel={user ? route.vessel : ''} language={lang}><div className="product-shell enterprise-shell tug-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={href => navigateTo(href)}
      title={titles[route.screen]} mainId="tug-operations-main"/>
    <main id="tug-operations-main" tabIndex={-1}>
      {route.screen === 'tug-operation-history' ? <ListHeader language={lang} title={titles[route.screen]} description={label(t, 'boundary_' + route.screen)} onRefresh={() => setReload(n => n + 1)} refreshDisabled={offline} context={<><span role="note">{t.noSilentDeletion}</span>
        {route.vessel && <Button type="button" variant="link" onClick={() => navigateTo(tugOperationsHref(route.screen, ''))}>{operationCopy(lang).backToAll}</Button>}</>}/>
        : <ListHeader language={lang} title={titles[route.screen]} context={<AboutNote language={lang}><p>{label(t, 'boundary_' + route.screen)}</p></AboutNote>}/>}
      {offline && <p role="alert">{route.screen === 'tug-operations-offline' ? t.offlineQueue : t.offline}</p>}
      {route.invalid ? <p role="alert">{t.notFound}</p> : route.screen === 'tug-operation-history' ? <HistoryPanel key={reload} vessel={route.vessel} job={route.job} t={t} offline={offline} language={lang}/>
        : !route.vessel ? <TugVesselGrid id={route.screen} language={lang} onOpen={v => navigateTo(tugOperationsHref(route.screen, v))}/>
        : route.screen === 'tug-operations-offline' ? <OfflinePanel vessel={route.vessel} job={route.job} t={t} offline={offline}/>
        : <DemoPanel vessel={route.vessel} job={route.job} t={t}/>}
    </main></div></TugNamesProvider>;
}

// ---- DEV-091 history ----
// The jobs of every tug in scope, or of the chosen one. History is only read: a row opens what was recorded about the job.
function HistoryPanel({ vessel, job, t, offline, language }: { vessel: string; job: string; t: Copy; offline: boolean; language: AppLocale }) {
  const [fleet, setFleet] = useState<TugFleetVessel[]>([]), [open, setOpen] = useState<string | null>(null);
  // The names of the tugs in scope; without them a row shows what the record itself says.
  useEffect(() => { const c = new AbortController(); tugFleetApi.jobs(c.signal).then(p => { if (!c.signal.aborted) setFleet(p.fleet); }).catch(() => undefined); return () => c.abort(); }, []);
  const [filter, setFilter] = useState<HistoryFilter>({ vesselId: vessel || undefined, jobId: job || undefined });
  const [draft, setDraft] = useState({ tugId: '', from: '', to: '', outcome: '' as HistoryOutcome | '' });
  const [items, setItems] = useState<HistoryItem[]>([]), [next, setNext] = useState<string | null>(null), [readAt, setReadAt] = useState('');
  const [state, setState] = useState<'loading' | 'ready' | 'error' | 'denied' | 'invalid'>('loading'), [more, setMore] = useState(0);
  const cursor = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (offline) return;
    const c = new AbortController();
    (async () => { await Promise.resolve(); if (c.signal.aborted) return; setState('loading'); return loadHistory({ ...filter, cursor: cursor.current }, c.signal); })().then(page => {
      if (!page) return;
      setItems(previous => cursor.current ? [...previous, ...page.items] : page.items); setNext(page.nextCursor); setReadAt(page.readAt); setState('ready');
    }).catch(e => { if (c.signal.aborted) return; setState(e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : e instanceof ApiError && e.status === 400 ? 'invalid' : 'error'); });
    return () => c.abort();
  }, [filter, more, offline]);
  const apply = () => { cursor.current = undefined; setOpen(null); setFilter({ vesselId: vessel || undefined, jobId: job || undefined, tugId: draft.tugId || undefined, from: draft.from || undefined, to: draft.to || undefined,
    outcome: draft.outcome }); };
  const names = useTugNames(), tugName = (id: string) => { const v = fleet.find(x => x.id === id); return v ? operationVesselLabel(v, language) : names.tug(id); };
  const tugs = vessel ? names.directory?.tugs ?? [] : fleet, picked = items.find(i => i.jobId === open) ?? null;
  const columns: GridColumn<HistoryItem>[] = [
    { key: 'vessel', header: operationCopy(language).vessel, value: i => tugName(i.vesselId), sortable: true, filter: occurring(items, i => tugName(i.vesselId), v => v) },
    { key: 'job', keep: true, header: t.job, value: i => [i.jobNumber, i.assistedVessel].filter(Boolean).join(' · '), sortable: true, cell: i => <span><strong><JobNumber value={i.jobNumber}/></strong>{i.assistedVessel && <> · {i.assistedVessel}</>}</span> },
    { key: 'type', header: tugFleetCopy(language).jobType, value: i => i.jobType === null ? null : tugLabel(i.jobType, language), sortable: true },
    { key: 'at', header: t.when, value: i => i.at, sortable: true, cell: i => <DateTimeText value={i.at}/> },
    { key: 'outcome', keep: true, header: t.outcome, value: i => i.outcome, text: i => label(t, 'state_' + i.outcome), sortable: true, cell: i => <Tone state={i.outcome} t={t}/> },
    { key: 'evidence', header: t.evidence, value: i => i.evidence, sortable: true, cell: i => <Tone state={i.evidence} t={t}/>, filter: occurring(items, i => i.evidence, v => label(t, 'state_' + v)) },
    { key: 'executions', header: t.executions, value: i => i.executions.length, sortable: true },
    { key: 'logs', header: t.dailyLogs, value: i => i.dailyLogs.length, sortable: true },
  ];
  const filters = <form className="grid-filters" aria-label={t.filters} onSubmit={e => { e.preventDefault(); apply(); }}>
    <label>{t.tugId}<select aria-label={t.tugId} value={draft.tugId} onChange={e => setDraft({ ...draft, tugId: e.target.value })}><option value="">—</option>{tugs.map(x => <option key={x.id} value={x.id}>{tugName(x.id)}</option>)}</select></label>
    <label>{t.from}<input type="date" value={draft.from} onChange={e => setDraft({ ...draft, from: e.target.value })}/></label>
    <label>{t.to}<input type="date" value={draft.to} onChange={e => setDraft({ ...draft, to: e.target.value })}/></label>
    <label>{t.outcome}<select aria-label={t.outcome} value={draft.outcome} onChange={e => setDraft({ ...draft, outcome: e.target.value as HistoryOutcome | '' })}>
      <option value="">{t.allOutcomes}</option>{historyOutcomes.map(o => <option key={o} value={o}>{label(t, 'state_' + o)}</option>)}</select></label>
    <Button type="submit" variant="outline" disabled={offline}>{t.applyFilters}</Button>
  </form>;
  // A refused or failed read shows no empty grid, which would read as "no records"; its filters stay so that they can be changed.
  const gridShown = items.length > 0 || state === 'ready' || state === 'loading' && !offline;
  return <section aria-label={t.screenHistory}>
    {offline && <p role="status">{t.historyOffline}</p>}
    {state === 'denied' && <p role="alert">{t.denied}</p>}
    {state === 'invalid' && <p role="alert">{t.invalidFilter}</p>}
    {state === 'error' && <div role="alert"><p>{t.unavailable}</p><Button type="button" variant="outline" onClick={() => setMore(n => n + 1)}>{t.retry}</Button></div>}
    {!gridShown && <div className="list-filters">{filters}</div>}
    {gridShown && <ListGrid id="tug-operation-history" label={t.screenHistory} language={language} rows={items} columns={columns} rowKey={i => i.jobId} rowLabel={i => `${i.jobNumber} · ${tugName(i.vesselId)}`} activeKey={open}
      onOpen={i => setOpen(i.jobId)} emptyText={t.empty} exportName="tug-operation-history" loading={state === 'loading' && items.length === 0} toolbar={filters} panel={picked && <DefinitionPanel key={picked.jobId} title={picked.jobNumber} eyebrow={tugName(picked.vesselId)} language={language} onClose={() => setOpen(null)} testId="history-record">
        <DefinitionFacts items={[{ key: 'outcome', label: t.outcome, value: <Tone state={picked.outcome} t={t}/> }, { key: 'evidence', label: t.evidence, value: <Tone state={picked.evidence} t={t}/> },
          ...(picked.cancelledAt ? [{ key: 'cancelled', label: t.cancelledAt, value: <DateTimeText value={picked.cancelledAt}/> }] : []),
          { key: 'plan', label: t.plan, value: <SystemValue value={picked.planState ?? t.none}/> }, { key: 'briefing', label: t.briefing, value: <SystemValue value={picked.briefingState ?? t.none}/> },
          { key: 'safety', label: t.safetyEvents, value: <SystemValue value={picked.safetyEvents}/> },
          { key: 'executions', label: t.executions, value: picked.executions.length === 0 ? t.none : <ul>{picked.executions.map(x => <li key={x.id}><strong>{tugName(x.tugId)}</strong> · <SystemValue value={x.state}/> · <DateTimeText value={x.startedAt}/> – {x.endedAt ? <DateTimeText value={x.endedAt}/> : '…'} · {label(t, 'verification_' + x.verificationState)}
            {x.durationMinutes !== null && <> · {x.durationMinutes} {t.minutes}</>} · {t.master}: <bdi>{names.person(x.endedBy ?? x.startedBy)}</bdi> · {t.evidenceEvents}: {x.evidenceEvents}
            <br/><a href={`/app/towage-execution?vessel=${picked.vesselId}&id=${x.id}`}>{t.openExecution}</a></li>)}</ul> },
          { key: 'logs', label: t.dailyLogs, value: picked.dailyLogs.length === 0 ? t.none : <ul>{picked.dailyLogs.map(l => <li key={l.id}><a href={`/app/tug-daily-log?vessel=${l.tugId}&id=${l.id}`}>{tugName(l.tugId)} · <DateTimeText value={l.logDate}/> {l.watch}</a> · <SystemValue value={l.state}/>
            {!l.linkedToExecution && <> · {t.notLinked}</>}</li>)}</ul> }]}/>
        <p><a href={`/app/tug-job-detail/${picked.jobId}?vessel=${picked.vesselId}`}>{t.job}: {picked.jobNumber}</a></p></DefinitionPanel>}/>}
    {next && <Button type="button" variant="outline" disabled={offline || state === 'loading'} onClick={() => { cursor.current = next; setMore(n => n + 1); }}>{t.loadMore}</Button>}
    {readAt && items.length > 0 && <p>{t.readAt}: <DateTimeText value={readAt}/></p>}
  </section>;
}

// ---- DEV-092 offline queue ----
type QueueState = { queue?: TugOperationsOfflineQueue; snapshot?: TugSnapshot | null; captures: QueuedCapture[]; capability?: OfflineCapability; failure?: string };
function OfflinePanel({ vessel, job, t, offline }: { vessel: string; job: string; t: Copy; offline: boolean }) {
  const [s, setS] = useState<QueueState>({ captures: [] }), [busy, setBusy] = useState(false), [notice, setNotice] = useState('');
  const queue = useRef<TugOperationsOfflineQueue | null>(null), syncing = useRef(false);
  const refresh = useCallback(async () => {
    const q = queue.current; if (!q) return;
    const [snapshot, captures] = await Promise.all([q.latestSnapshot(), q.captures()]);
    setS(v => ({ ...v, snapshot, captures }));
  }, []);
  useEffect(() => {
    if (!job) return;
    const c = new AbortController(); let active = true;
    (async () => {
      const capability = navigator.onLine ? await loadCapability(vessel, c.signal) : undefined;
      const q = await TugOperationsOfflineQueue.open(vessel, job, c.signal);
      if (!active) { q.close(); return; }
      queue.current = q; setS(v => ({ ...v, capability, queue: q })); await refresh();
    })().catch(e => { if (active) setS(v => ({ ...v, failure: e instanceof ApiError ? String(e.status) : e instanceof Error ? e.message : 'failed' })); });
    return () => { active = false; c.abort(); queue.current?.close(); queue.current = null; };
  }, [vessel, job, refresh]);
  // Reconnect: replay every queued capture in order with its original command id; outcomes come only from the server.
  const sync = useCallback(async () => {
    const q = queue.current; if (!q || syncing.current || !navigator.onLine) return;
    syncing.current = true; setBusy(true); setNotice('');
    try {
      for (const capture of (await q.captures()).filter(c => !c.outcome && !c.failure)) {
        const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000);
        try { await q.replay(capture, c.signal); }
        catch (e) { if (!(e instanceof ApiError) || ![400, 403, 404, 409, 422].includes(e.status)) { setNotice('uncertain'); break; } }
        finally { clearTimeout(timer); }
      }
    } finally { syncing.current = false; setBusy(false); await refresh(); }
  }, [refresh]);
  useEffect(() => { if (!offline) void sync(); }, [offline, sync]);
  const prefetch = async () => {
    const q = queue.current; if (!q || offline) return;
    setBusy(true); setNotice('');
    const c = new AbortController();
    try { await q.prefetch(c.signal); await refresh(); setNotice('prefetched'); }
    catch (e) { setNotice(e instanceof ApiError && e.code === 'offline_policy_denied' ? 'policy' : 'failed'); }
    finally { setBusy(false); }
  };
  const capture = async (payload: CapturePayload, resolution?: { parentCommandId: string; choice: 'keepServer' | 'useCaptured'; reason: string }) => {
    const q = queue.current; if (!q || !s.snapshot) return;
    await q.capture(s.snapshot, payload, resolution); setNotice('queued'); await refresh();
    if (navigator.onLine) await sync();
  };
  if (!job) return <p role="status">{t.selectJob}</p>;
  const policy = s.capability?.state;
  const snap = s.snapshot;
  return <section aria-label={t.screenOffline}>
    <p>{t.policy}: <SystemValue value={policy ?? t.unknownOffline}/></p>
    {policy === 'UNAVAILABLE_POLICY' && <p role="alert">{t.policyUnavailable}</p>}
    <p>{t.onlineOnly}</p>
    {s.failure && <p role="alert">{s.failure === 'key_lost_data_retained' ? t.keyLost : t.queueUnavailable}</p>}
    <EnterpriseActions layout="form" aria-label={t.prefetch}>
      <Button type="button" disabled={busy || offline || !s.queue || policy !== 'CONFIGURED_UNVERIFIED'} onClick={() => void prefetch()}>{t.prefetch}</Button>
      <Button type="button" variant="outline" disabled={busy || offline || !s.queue} onClick={() => void sync()}>{t.syncNow}</Button></EnterpriseActions>
    {notice && <p role={notice === 'prefetched' || notice === 'queued' ? 'status' : 'alert'}>{label(t, 'notice_' + notice)}</p>}
    {snap === null && <p role="status">{t.noSnapshot}</p>}
    {snap && <SnapshotView snapshot={snap} t={t} disabled={busy} onCapture={p => void capture(p)}/>}
    <h2>{t.queue}</h2>
    {s.captures.length === 0 ? <p>{t.queueEmpty}</p> : <ul className="tug-offline-queue">{s.captures.map(c => <QueueRow key={c.commandId} capture={c} t={t} disabled={busy || !snap}
      onResolve={(choice, reason) => { const body = JSON.parse(c.body) as Record<string, unknown>;
        const payload = (body.briefingAck ? { briefingAck: body.briefingAck } : body.executionEvent ? { executionEvent: body.executionEvent } : { dailyEntry: body.dailyEntry }) as CapturePayload;
        void capture(payload, { parentCommandId: c.commandId, choice, reason }); }}/>)}</ul>}
  </section>;
}

function SnapshotView({ snapshot, t, disabled, onCapture }: { snapshot: TugSnapshot; t: Copy; disabled: boolean; onCapture: (p: CapturePayload) => void }) {
  const names = useTugNames(), [ack, setAck] = useState<'ACK' | 'DISPUTE'>('ACK'), [reason, setReason] = useState('');
  const [execution, setExecution] = useState(snapshot.executions[0]?.id ?? ''), [kind, setKind] = useState('NOTE'), [note, setNote] = useState('');
  const [log, setLog] = useState(''), [summary, setSummary] = useState('');
  const x = snapshot.executions.find(e => e.id === execution);
  const acks = useFormRules([ack === 'DISPUTE' && reason.trim().length < 10 && openField('tof-ack-reason', t.reason, reason.trim() ? 10 : 'required')]);
  const events = useFormRules([!note.trim() && openField('tof-note', t.note)]), daily = useFormRules([!log && openField('tof-log', t.dailyLog), !summary.trim() && openField('tof-summary', t.dailySummary)]);
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const timer = setInterval(() => setNow(Date.now()), 30000); return () => clearInterval(timer); }, []);
  const expired = Date.parse(snapshot.expiresAt) <= now;
  // UXF-10: typed text that is not yet queued is asked about before the page is left (a queued capture clears its field).
  const asking = !!snapshot.briefing && snapshot.briefing.participant && !snapshot.briefing.acknowledged && snapshot.briefing.state === 'ISSUED';
  const guard = useLeaveGuard(asking && ack === 'DISPUTE' && reason.trim() !== '' || note.trim() !== '' || summary.trim() !== '');
  return <section aria-label={t.snapshot}>{guard}
    <h2>{t.snapshot}</h2>
    <p>{t.job}: <strong>{snapshot.job.jobNumber}</strong> · <SystemValue value={snapshot.job.status}/> · {t.leaseUntil}: <DateTimeText value={snapshot.expiresAt}/></p>
    {expired && <p role="alert">{t.leaseExpired}</p>}
    <p><small>{t.snapshotHash}: <SystemValue value={snapshot.snapshotHash.slice(0, 16)}/> · <SystemValue value={snapshot.classification}/></small></p>
    {snapshot.briefing && snapshot.briefing.participant && !snapshot.briefing.acknowledged && snapshot.briefing.state === 'ISSUED' &&
      <form className="form-sheet" noValidate aria-label={t.ackBriefing} onSubmit={e => { e.preventDefault(); if (acks.pass())
        onCapture({ briefingAck: { briefingId: snapshot.briefing!.id, revision: snapshot.briefing!.revision, contentHash: snapshot.briefing!.contentHash, choice: ack, reason: ack === 'DISPUTE' ? reason.trim() : null } }); }}>{acks.summary}
        <RecordFormSection columns title={t.ackBriefing} description={<>{t.briefing} r{snapshot.briefing.revision} · <SystemValue value={snapshot.briefing.acknowledgementState}/></>}>
        <EnterpriseField htmlFor="tof-ack" label={t.ackChoice}><select id="tof-ack" value={ack} onChange={e => setAck(e.target.value as 'ACK' | 'DISPUTE')}>
          <option value="ACK">{t.ack}</option><option value="DISPUTE">{t.dispute}</option></select></EnterpriseField>
        {ack === 'DISPUTE' && <EnterpriseField size="full" htmlFor="tof-ack-reason" label={t.reason}><textarea id="tof-ack-reason" {...acks.field('tof-ack-reason')} minLength={10} maxLength={2000} value={reason} onChange={e => setReason(e.target.value)}/>{acks.error('tof-ack-reason')}</EnterpriseField>}</RecordFormSection>
        <RecordFormActions label={t.ackBriefing} submit={<Button type="submit" disabled={disabled || expired}>{t.queueCapture}</Button>}/></form>}
    {snapshot.executions.length > 0 && <form className="form-sheet" noValidate aria-label={t.recordEvent} onSubmit={e => { e.preventDefault(); if (!x || !events.pass()) return;
      onCapture({ executionEvent: { executionId: x.id, baseState: x.state, baseSequence: x.sequence,
        event: { kind, occurredAt: new Date().toISOString(), value: null, unit: null, result: null, text: note.trim(), reference: null, weather: null } } }); setNote(''); }}>{events.summary}
      <RecordFormSection columns title={t.recordEvent}>
      <EnterpriseField htmlFor="tof-exe" label={t.execution}><select id="tof-exe" value={execution} onChange={e => setExecution(e.target.value)}>
        {snapshot.executions.map(e => <option key={e.id} value={e.id}>{codeLabel(e.state)} · {names.tug(e.tugId)}</option>)}</select></EnterpriseField>
      <EnterpriseField htmlFor="tof-kind" label={t.eventKind}><select id="tof-kind" value={kind} onChange={e => setKind(e.target.value)}>
        {(x?.recordableKinds ?? []).filter(k => ['NOTE', 'TOWLINE_CONNECTED', 'TOWLINE_RELEASED'].includes(k)).map(k => <option key={k} value={k}>{label(t, 'kind_' + k)}</option>)}</select></EnterpriseField>
      <EnterpriseField size="full" htmlFor="tof-note" label={t.note}><textarea id="tof-note" {...events.field('tof-note')} maxLength={4000} value={note} onChange={e => setNote(e.target.value)}/>{events.error('tof-note')}</EnterpriseField></RecordFormSection>
      <RecordFormActions label={t.recordEvent} submit={<Button type="submit" disabled={disabled || expired || !x?.canRecord}>{t.queueCapture}</Button>}/></form>}
    {snapshot.writableTugs.length > 0 && <form className="form-sheet" noValidate aria-label={t.dailyEntry} onSubmit={e => { e.preventDefault(); const l = snapshot.dailyLogs.find(d => d.id === log); if (!daily.pass() || !l) return;
      onCapture({ dailyEntry: { logId: l.id, tugId: l.tugId, baseVersion: l.version, logDate: l.logDate, watch: l.watch, content: { ...l.content, dailySummary: summary.trim() } } }); setSummary(''); }}>{daily.summary}
      <RecordFormSection columns title={t.dailyEntry}>
      <EnterpriseField htmlFor="tof-log" label={t.dailyLog}><select id="tof-log" {...daily.field('tof-log')} value={log} onChange={e => setLog(e.target.value)}>
        <option value="">—</option>{snapshot.dailyLogs.filter(d => d.state === 'DRAFT' || d.state === 'RETURNED').map(d => <option key={d.id} value={d.id}>{formatDay(d.logDate)} {codeLabel(d.watch)} · {codeLabel(d.state)}</option>)}</select>{daily.error('tof-log')}</EnterpriseField>
      <EnterpriseField size="full" htmlFor="tof-summary" label={t.dailySummary}><textarea id="tof-summary" {...daily.field('tof-summary')} maxLength={4000} value={summary} onChange={e => setSummary(e.target.value)}/>{daily.error('tof-summary')}</EnterpriseField></RecordFormSection>
      <RecordFormActions label={t.dailyEntry} submit={<Button type="submit" disabled={disabled || expired}>{t.queueCapture}</Button>}/></form>}
  </section>;
}

function QueueRow({ capture, t, disabled, onResolve }: { capture: QueuedCapture; t: Copy; disabled: boolean; onResolve: (choice: 'keepServer' | 'useCaptured', reason: string) => void }) {
  const [choice, setChoice] = useState(''), state = queuedState(capture), first = `res-${capture.commandId}-0`, check = useFormRules([!choice && openField(first, t.resolve)]);
  return <li data-state={state}><SystemValue value={label(t, 'op_' + capture.operation)}/> · <Tone state={state} t={t}/>
    {/* UAT4 item 1: a refused replay with a known business code reads its sentence; other codes keep their label. */}
    {capture.failure && <> · {hasPresentationText('problem.codes.' + capture.failure) ? businessProblemMessage(capture.failure) : <SystemValue value={capture.failure}/>}</>}
    {capture.outcome?.result === 'MaterialConflict' && <form className="form-sheet" noValidate aria-label={t.resolve} onSubmit={e => { e.preventDefault(); if (!check.pass()) return;
      if (choice === 'keepServer' || choice === 'useCaptured') onResolve(choice, choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED'); }}>{check.summary}
      <p>{t.conflictFields}: {capture.outcome.conflictFields.map(f => <code key={f}>{label(t, 'field_' + f)} </code>)}</p>
      <fieldset className="form-choices"><legend>{t.resolve}</legend>{check.error(first)}{capture.outcome.choices.map((c, i) => <label key={c}><input {...(i === 0 ? { id: first, ...check.field(first) } : {})} type="radio" name={`res-${capture.commandId}`} value={c} checked={choice === c}
        onChange={() => setChoice(c)}/>{label(t, 'choice_' + c)}</label>)}</fieldset>
      <RecordFormActions label={t.resolve} submit={<Button type="submit" disabled={disabled}>{t.resolve}</Button>}/></form>}
  </li>;
}

// ---- DEV-119 demo journey ----
const demoSteps = [
  ['intake', 'tug-job-intake'], ['assignment', 'tug-assignment'], ['readiness', 'tug-readiness'], ['plan', 'towage-plan'], ['briefing', 'towage-risk-briefing'],
  ['release', 'tug-readiness'], ['execution', 'towage-execution'], ['evidence', 'towage-execution'], ['history', 'tug-operation-history'], ['offline', 'tug-operations-offline'],
] as const;
export function demoHref(screen: string, vessel: string, job: string) {
  const withJob = job && ['tug-assignment', 'tug-readiness', 'towage-plan', 'towage-risk-briefing', 'towage-execution', 'tug-operation-history', 'tug-operations-offline'].includes(screen);
  return `/app/${screen}?vessel=${vessel}${withJob ? `&job=${job}` : ''}`;
}
function DemoPanel({ vessel, job, t }: { vessel: string; job: string; t: Copy }) {
  return <section aria-label={t.screenDemo}>
    <p>{t.demoIntro}</p>
    <ol className="tug-demo-steps">{demoSteps.map(([step, screen], n) => <li key={step} data-step={step}>
      <h2>{n + 1}. {label(t, 'step_' + step)}</h2>
      <p><a href={demoHref(screen, vessel, job)}>{t.openStep}</a></p>
      <details><summary>{t.why}</summary><p>{label(t, 'why_' + step)}</p></details>
    </li>)}</ol>
    <p role="note">{t.demoBoundary}</p>
  </section>;
}
