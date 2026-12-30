import { useEffect, useRef, useState } from 'react';
import { BackButton } from '../components/BackLink';
import { localizedCopy, localizedText } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { ListHeader } from './ListHeader';
import { EnterpriseChrome } from './EnterpriseChrome';
import { ApiError, session, type Session } from './api';
import { isGuid } from './identifiers';
import type { Command } from './tug-readiness-api';
import {
  barrierFunctions, barrierPerformances, categories, categoryGroups, contexts, isCategoryGroup, type CategoryGroup, decodeEvent, emptyDraft, emptyInvestigation, factorCategories, factorKinds, identityPurposes, missingFields,
  precisions, safetyApi, severities, verifications, yesNoUnknown, type FleetItem, type DraftFields, type FollowUp, type Identity, type InvestigationContent, type Page, type SafetyAction,
  type SafetyEvent,
} from './safety-events-api';
import { projectSafetyQueue, SafetyEventOfflineApplication, type SafetyPending } from './safety-event-offline';
import { OfflineRefusedError } from './offline-refusal';
import { OfflineRefusedRecords, offlineRefusalStatus } from './OfflineRefusalNotice';
import { isOfflinePolicyChanged, offlinePolicyChangedStatus } from './offline-policy-change';
import { useHrData } from './hr-shared';
import { fieldsCopy, personText, SafetyEventEvidence } from './SafetyEventEvidence';
import { evidenceApi, type SafetyPerson } from './safety-event-files-api';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { CopyButton } from '../components/CopyButton';
import { BackToList } from '../components/BackToList';
import { presentationText } from '../i18n/presentation';
import { SystemValue } from '../components/CodeLabel';
import { presentTitle } from '../lib/synthetic-text';
import { RecordFacts, FieldError, RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, RecordTypeTile, StepProgress, fixFieldsText, linearSteps, patternText, useFormAttempt, type RecordKind } from '../components/patterns';
import { CaptureChooser } from './SafetyQuickCapture';
import { FormErrorSummary } from '../components/a11y/FormErrorSummary';
import { FormField, SaveNotice, useChangedSave, useSavedSteps, type ControlProps } from './FormField';
import { useLeaveGuard } from './use-leave-guard';
import { leaveThen, releaseLeaveGuards } from './leave-guard';
import { navigateTo } from './app-navigation';
import { businessProblemMessage, fieldCodeMessage, isVersionConflict } from './request-problem';
import { PersonRef } from './person-directory';
import { OperationGrid, operationCopy, type OperationVessel } from './OperationGrid';
import { occurring } from './ListGrid';
import { isListKey, listStateNow, readListState, writeListState, type ListState, type RecordMode } from './operation-record-route';
import { RecordHead } from './OperationRecordView';
import type { GridColumn } from '../components/patterns';
import { ReadinessChangePanel, WaitingBadge } from './ReadinessChangePanel';

export const safetyCopy = localizedCopy('SafetyEvents_tsx_copy');
export type Copy = (typeof safetyCopy)[AppLocale];
export const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;

// UX-SAFETY-GRID: a report opens read only; `mode` opens its draft form or its withdrawal step. The grid keeps its query in the same address, and
// `list=all` says that the report was opened from the list of every vessel.
// /app/safety-events?vessel=<id>[&event=<id> | &new=1]. Unknown or malformed parameters are refused.
// UAT5 T39: the record pages of the other modules address a record with `id` (risk, change, defect, workflow). `id` is accepted here as
// the same record parameter as `event` (never both); the page then writes the canonical `event` address.
export function safetyRoute(href: string) {
  const url = new URL(href, 'http://local'), p = url.searchParams, value = (k: string) => k === 'event' ? p.get('event') ?? p.get('id') ?? '' : p.get(k) ?? '';
  // group = a register tab (near-miss-register, incident-register, unsafe-act); category = the preset of a new report (unsafe-act).
  const invalid = !/^\/app\/safety-events\/?$/.test(url.pathname) || [...p.keys()].some(k => !['vessel', 'event', 'id', 'new', 'group', 'category', 'mode'].includes(k) && !isListKey(k) || p.getAll(k).length !== 1) ||
    p.has('event') && p.has('id') ||
    ['vessel', 'event'].some(k => value(k) !== '' && !isGuid(value(k))) || value('new') !== '' && value('new') !== '1' || value('mode') !== '' && (value('event') === '' || !['edit', 'remove'].includes(value('mode'))) || value('list') !== '' && value('list') !== 'all' || value('event') !== '' && value('new') !== '' ||
    value('group') !== '' && !isCategoryGroup(value('group')) || value('category') !== '' && (value('new') !== '1' || !(categories as readonly string[]).includes(value('category')));
  return { vessel: value('vessel'), event: value('event'), creating: value('new') === '1', group: isCategoryGroup(value('group')) ? value('group') as CategoryGroup : null,
    category: value('category') || null, mode: (value('mode') || 'view') as RecordMode, list: readListState(p), invalid };
}
type RouteTarget = { vessel?: string; event?: string; creating?: boolean; group?: CategoryGroup | null; mode?: RecordMode; list?: ListState };
const routeHref = (r: RouteTarget) => {
  const p = new URLSearchParams(), record = !!r.event || !!r.creating;
  if (r.vessel) p.set('vessel', r.vessel);
  if (r.event) p.set('event', r.event);
  if (r.creating) p.set('new', '1');
  if (r.mode && r.mode !== 'view') p.set('mode', r.mode);
  if (r.group) p.set('group', r.group);
  if (r.list) writeListState(p, record ? r.list : { grid: r.list.grid });
  return `/app/safety-events${p.size ? `?${p}` : ''}`;
};

// Exact retained command: an uncertain outcome is retried with the SAME key and body.
export type Failure = { status: number; code: string; missing: string[] };
export async function sendCommand(command: Command, csrf: string, signal: AbortSignal): Promise<unknown> {
  const response = await fetch(`/api/v1/${command.path}`, { credentials: 'same-origin', signal, method: command.method,
    headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': command.key }, body: JSON.stringify(command.body) });
  let body: unknown = null;
  try { body = await response.json(); } catch { /* Proxy errors need not be JSON. */ }
  if (!response.ok) {
    const f = body && typeof body === 'object' ? body as Record<string, unknown> : {};
    throw Object.assign(new ApiError(response.status, typeof f.code === 'string' ? f.code : 'request_failed'), { missing: Array.isArray(f.missing) ? f.missing.filter(x => typeof x === 'string') : [] });
  }
  return body;
}

function Tone({ value, t, prefix }: { value: string; t: Copy; prefix: string }) {
  const tone = ['CRITICAL', 'HIGH', 'NOT_EFFECTIVE', 'BLOCKERS_PRESENT'].includes(value) ? 'danger'
    : ['UNASSESSED', 'UNKNOWN', 'PENDING', 'INCONCLUSIVE', 'REVIEW_REQUIRED', 'POLICY_UNCONFIGURED', 'SUBMITTED', 'RETURNED'].includes(value) ? 'warning'
      : ['EFFECTIVE'].includes(value) ? 'info' : 'neutral';
  return <Badge tone={tone} data-state={value}>{label(t, prefix + value)}</Badge>;
}

function Select({ id, value, options, onChange, t, prefix, disabled, empty = true, ...props }: ControlProps & { value: string | null; options: readonly string[]; onChange: (v: string | null) => void
  t: Copy; prefix: string; disabled?: boolean; empty?: boolean }) {
  return <select {...props} id={id} value={value ?? ''} disabled={disabled} onChange={e => onChange(e.target.value || null)}>
    {empty && <option value="">{t.notSelected}</option>}{options.map(o => <option key={o} value={o}>{label(t, prefix + o)}</option>)}</select>;
}

export function SafetyEventsWorkspace() {
  const [lang, language] = useAppLanguage(), t = safetyCopy[lang];
  const [route, setRoute] = useState(() => safetyRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null), [fleet, setFleet] = useState<{ items: FleetItem[]; vessels: OperationVessel[]; truncated: boolean } | null>(null);
  const [page, setPage] = useState<Page | null>(null), [event, setEvent] = useState<SafetyEvent | null>(null), [mine, setMine] = useState(false);
  const [loading, setLoading] = useState(true), [error, setError] = useState(0), [offline, setOffline] = useState(!navigator.onLine), [reload, setReload] = useState(0);
  const [busy, setBusy] = useState(false), [failure, setFailure] = useState<Failure | null>(null), [pending, setPending] = useState<Command | null>(null);
  const [secret, setSecret] = useState<string | null>(null), [loadedAt, setLoadedAt] = useState(() => Date.now()), [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => setRoute(safetyRoute(window.location.href));
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop);
    const timer = setInterval(() => setNow(Date.now()), 60000);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); clearInterval(timer); };
  }, []);
  useEffect(() => {
    const c = new AbortController();
    (async () => {
      await Promise.resolve(); if (c.signal.aborted) return;
      setLoading(true); setError(0);
      if (route.invalid) throw new ApiError(400, 'invalid_route');
      // UAT5 T39: an `id` address is rewritten to the canonical `event` address of this page (no new history entry).
      if (new URL(window.location.href).searchParams.has('id')) history.replaceState(null, '', routeHref(route));
      setUser(await session(c.signal));
      // OP-01: without a vessel the page opens on the events of every vessel in scope (at most 8 pages; the vessel filter narrows it).
      if (!route.vessel) {
        const items: FleetItem[] = []; let next = await safetyApi.listAll({ mine }, c.signal), pages = 1; items.push(...next.items);
        while (next.hasMore && pages < 8) { next = await safetyApi.listAll({ mine, offset: items.length }, c.signal); items.push(...next.items); pages++; }
        setFleet({ items, vessels: next.vessels, truncated: next.hasMore }); setPage(null); setEvent(null); return;
      }
      let part = await safetyApi.list(route.vessel, { mine, group: route.group }, c.signal), pages = 1; const first = part, rows = [...part.items];
      // The same grid as for every vessel, bounded in the same way; a record page needs only the first answer.
      while (part.hasMore && pages < 8 && !route.event && !route.creating) { part = await safetyApi.list(route.vessel, { mine, group: route.group, offset: rows.length }, c.signal); rows.push(...part.items); pages++; }
      setPage({ ...first, items: rows, hasMore: part.hasMore }); setFleet(null);
      setEvent(route.event ? await safetyApi.detail(route.vessel, route.event, c.signal) : null);
      setLoadedAt(Date.now());
    })().then(() => { if (!c.signal.aborted) setLoading(false); }).catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e.status : 500); setLoading(false); });
    return () => c.abort();
  }, [route, reload, mine]);
  const go = (next: RouteTarget) => follow(routeHref(next));
  // The list this record was opened from, with its query and its register.
  const backHref = routeHref({ vessel: route.list.all ? '' : route.vessel, group: route.group, list: route.list });
  const follow = (href: string) => leaveThen(() => { history.pushState(null, '', href); setRoute(safetyRoute(window.location.href)); setFailure(null); setSecret(null); });
  const open = (vessel: string, id: string, mode: RecordMode = 'view') => go({ vessel, event: id, mode, group: route.group, list: listStateNow(route.vessel || null) });
  const create = (vessel: string) => go({ vessel, creating: true, group: route.group, list: listStateNow(route.vessel || null) });
  const stale = now - loadedAt > 15 * 60000;

  // Runs one command; on success the canonical event id is put in the URL before any further read.
  const run = async (command: Command, after?: (value: unknown) => void) => {
    if (!user?.csrfToken || !route.vessel) return;
    setBusy(true); setFailure(null); setPending(command);
    try {
      const value = await sendCommand(command, user.csrfToken, new AbortController().signal);
      setPending(null);
      if (after) { after(value); return; }
      const saved = decodeEvent(value, route.vessel);
      if (saved.followUpSecret) setSecret(saved.followUpSecret);
      setEvent(saved);
      // A new draft goes on in its form; a finished step shows the record.
      const mode: RecordMode = saved.can.edit && (route.creating || route.mode === 'edit') ? 'edit' : 'view';
      if (route.event !== saved.id || route.mode !== mode) { releaseLeaveGuards(); history[route.event === saved.id ? 'replaceState' : 'pushState'](null, '', routeHref({ vessel: route.vessel, event: saved.id, mode, group: route.group, list: route.list })); setRoute(safetyRoute(window.location.href)); }
    } catch (e) {
      // A definite server answer releases the command; a network failure keeps it for an exact retry.
      if (e instanceof ApiError) { setPending(null); setFailure({ status: e.status, code: e.code, missing: (e as ApiError & { missing?: string[] }).missing ?? [] }); }
      else setFailure({ status: 0, code: 'network', missing: [] });
    } finally { setBusy(false); }
  };

  const can = page?.capabilities;
  return <div className="product-shell enterprise-shell tug-workspace safety-events">
    <EnterpriseChrome session={user} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={h => navigateTo(h)} title={t.title} mainId="safety-main"/>
    <main id="safety-main" tabIndex={-1} aria-busy={loading || busy}>
      <ListHeader language={lang} title={t.title} description={t.boundary} note="events" onRefresh={!route.event && !route.creating ? () => setReload(n => n + 1) : undefined} refreshDisabled={loading || busy || offline}
        context={route.vessel && !route.event && !route.creating && <>{!loading && !error && page && <span>{t.blockersHeading}: <Tone value={blockerDisplayState(page.blockers).state} t={t} prefix="b_"/></span>}
          <Button type="button" variant="link" onClick={() => go({ group: route.group })}>{operationCopy(lang).backToAll}</Button></>}/>
      {offline && <p role="alert">{t.offline}</p>}
      {stale && !loading && <p role="status">{t.stale} <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.reload}</Button></p>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error > 0 && <div role="alert"><p>{[401, 403].includes(error) ? t.denied : error === 404 ? t.notFound : error === 400 ? t.invalidRoute : t.unavailable}</p>
        <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button>
        {[400, 404].includes(error) && <BackToList href={isGuid(route.vessel) ? `/app/safety-events?vessel=${route.vessel}` : '/app/safety-events'} go={h => { history.pushState(null, '', h); setRoute(safetyRoute(window.location.href)); }}/>}</div>}
      {failure && <SaveNotice seen={failure} code={failure.code}>
        {/* UAT4 item 1: only a version conflict says "reload"; a business 409 reads its own sentence, never the raw code. */}
        {failure.status === 409 && !isVersionConflict(409, failure.code) ? <p>{businessProblemMessage(failure.code, lang)}</p>
        : <p>{failure.status === 409 ? t.conflict : [401, 403].includes(failure.status) ? t.forbidden : failure.status === 422 ? t.blocked : failure.status === 0 ? t.uncertain : t.failed}
          {' '}<SystemValue value={failure.code}/></p>}
        {failure.missing.length > 0 && <ul aria-label={t.missingHeading}>{failure.missing.map(m => <li key={m}>{label(t, 'f_' + m.split(':')[0])}{m.includes(':') ? ` (${m.split(':')[1].slice(0, 8)})` : ''}</li>)}</ul>}
        {failure.status === 409 && isVersionConflict(409, failure.code) && <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.reload}</Button>}
        {failure.status === 0 && pending && <Button type="button" variant="outline" disabled={busy || offline} onClick={() => void run(pending)}>{t.retryExact}</Button>}
      </SaveNotice>}
      {!loading && !error && !route.vessel && fleet && <EventGrid t={t} language={lang} rows={fleet.items} vessels={fleet.vessels} truncated={fleet.truncated} mine={mine} setMine={setMine}
        group={route.group} setGroup={group => go({ group, list: listStateNow(null) })} open={open} create={create} onVessel={vessel => go({ vessel, group: route.group })}/>}
      {!loading && !error && page && can && <>
        {secret && <section role="alert" aria-label={t.secretHeading} className="safety-secret"><h2>{t.secretHeading}</h2><p>{t.secretBody}</p><code data-testid="follow-up-secret">{secret}</code> <CopyButton value={secret}/>
          <Button type="button" variant="outline" onClick={() => setSecret(null)}>{t.secretSaved}</Button></section>}
        {route.creating ? <><RecordHead language={lang} nav={{ back: backHref, go: follow }} title={t.report}/><CaptureChooser t={t} busy={busy || offline} category={route.category} onCancel={() => follow(backHref)} onCreate={(mode, fields, contact) => void run(safetyApi.create(route.vessel, crypto.randomUUID(), mode, fields, contact))}/></>
          : event ? <EventDetail key={`${event.id}:${event.version}:${event.investigation?.version ?? 0}:${event.actions.map(a => a.revision).join('.')}`} t={t} vessel={route.vessel} event={event} busy={busy || offline} run={run} back={() => follow(backHref)}
            at={{ mode: route.mode, back: backHref, go: follow, open: mode => go({ vessel: route.vessel, event: event.id, mode, group: route.group, list: route.list }) }}/>
            : <EventGrid t={t} language={lang} rows={page.items} truncated={page.hasMore} mine={mine} setMine={can.canRead ? setMine : undefined} group={route.group}
              vessels={page.vessels?.filter(v => v.id.toLowerCase() === route.vessel.toLowerCase()) ?? [{ id: route.vessel, code: page.items[0]?.vesselCode ?? '', name: page.items[0]?.vesselName ?? '', canWrite: can.canReport, status: 'Active' }]}
              setGroup={group => go({ vessel: route.vessel, group, list: listStateNow(route.vessel) })} open={open} create={can.canReport ? create : null}/>}
        <BlockerSummary page={page} t={t}/>
        {!event && !route.creating && can.canReport && <FollowUpPanel t={t} csrf={user?.csrfToken ?? null} busy={busy || offline}/>}
        {!event && can.canReport && <OfflinePanel t={t} language={lang} vessel={route.vessel} available={can.offline.available} online={!offline} onSynced={() => setReload(n => n + 1)}/>}
      </>}
    </main></div>;
}

// N6 honesty: while the severity policy is unconfigured, "no open high-severity event" is not established (severity is
// never derived automatically), so that state is shown as review-required, never as an all-clear.
export function blockerDisplayState(b: Page['blockers']) {
  const unconfigured = b.coverage.includes('SeverityPolicyUnconfigured');
  // Matches the departure engine: any coverage gap means the all-clear is not observed.
  const allClear = b.state === 'NO_OPEN_HIGH_SEVERITY_EVENT';
  const state = allClear && unconfigured ? 'POLICY_UNCONFIGURED' : allClear && b.coverage.length > 0 ? 'REVIEW_REQUIRED' : b.state;
  return { state, unconfigured };
}

function BlockerSummary({ page, t }: { page: Page; t: Copy }) {
  const b = page.blockers, shown = blockerDisplayState(b);
  return <section aria-label={t.blockersHeading} className="safety-blockers">
    <h2>{t.blockersHeading} <Tone value={shown.state} t={t} prefix="b_"/></h2>
    {shown.unconfigured && <p role="note" data-testid="severity-policy-unconfigured">{t.policyUnconfigured}</p>}
    {b.items.length > 0 && <ul>{b.items.map(i => <li key={i.eventId} data-blocking={i.blocking}>{i.eventNo} · {label(t, 'r_' + i.reason)}{i.severity && <> · <Tone value={i.severity} t={t} prefix="sev_"/></>}{i.waiting && <> <WaitingBadge/></>}</li>)}</ul>}
    <p><small>{t.coverage}: {b.coverage.map((c, i) => <span key={c}>{i > 0 && ' · '}<SystemValue value={c}/></span>)}</small></p>
  </section>;
}

// The record type tile repeats the category the row already names (decorative).
const eventKind = (category: string | null): RecordKind => category === 'NEAR_MISS' ? 'nearMiss' : category === 'INCIDENT' || category === 'ACCIDENT' ? 'incident'
  : category === 'OBSERVATION' ? 'observation' : category === 'UNSAFE_ACT' || category === 'UNSAFE_CONDITION' ? 'unsafe' : category === 'DEFECT' ? 'defect' : 'event';
// Record flow: the server state places the event; a returned report is back with the reporter (draft step), a withdrawn one has no flow.
const eventFlow = ['DRAFT', 'SUBMITTED', 'TRIAGED', 'INVESTIGATING', 'ACTION_TRACKING', 'CLOSED'] as const;
export function eventSteps(event: Pick<SafetyEvent, 'state' | 'investigationRequired'>, t: Copy) {
  const flow = eventFlow.filter(s => s !== 'INVESTIGATING' || event.investigationRequired !== 'NO');
  const at = event.state === 'RETURNED' ? 'DRAFT' : event.state;
  return linearSteps(flow, (flow as readonly string[]).includes(at) ? at as typeof flow[number] : null, s => label(t, 's_' + s), { finished: event.state === 'CLOSED' });
}
const groupTabs: (CategoryGroup | null)[] = [null, ...Object.keys(categoryGroups) as CategoryGroup[]];
/** The reports of every vessel in scope or of the chosen one. A row opens the report read only; the draft form and the withdrawal are the reporter's own. */
function EventGrid({ t, language, rows, vessels, truncated, mine, setMine, group, setGroup, open, create, onVessel }: { t: Copy; language: AppLocale; rows: FleetItem[]; vessels: OperationVessel[]; truncated: boolean
  mine: boolean; setMine?: (v: boolean) => void; group: CategoryGroup | null; setGroup: (g: CategoryGroup | null) => void; open: (vessel: string, id: string, mode?: RecordMode) => void; create: ((vessel: string) => void) | null; onVessel?: (vessel: string) => void }) {
  const shown = group ? rows.filter(r => r.category !== null && (categoryGroups[group] as readonly string[]).includes(r.category)) : rows;
  const columns: GridColumn<FleetItem>[] = [
    { key: 'eventNo', keep: true, header: t.colNo, value: r => r.eventNo, sortable: true, cell: r => <span className="record-cell"><RecordTypeTile kind={eventKind(r.category)}/><span className="record-cell__text"><span>{r.eventNo}{r.reportingMode === 'CONFIDENTIAL' && <> <Badge tone="neutral">{t.m_CONFIDENTIAL}</Badge></>}
      {r.origin === 'OFFLINE' && <> <Badge tone="neutral">{t.originOffline}</Badge></>}</span></span></span> },
    { key: 'category', defaultHidden: true, header: t.colCategory, value: r => r.category, sortable: true, cell: r => r.category ? label(t, 'cat_' + r.category) : '—', filter: occurring(shown, r => r.category, x => label(t, 'cat_' + x)) },
    // QA-043: the summary tells the events apart (the list showed only the SE-… number); it stays in sight, the category waits in the column chooser.
    { key: 'summary', keep: true, header: t.colSummary, value: r => r.summary, cell: r => r.summary ?? '—' },
    { key: 'occurred', header: t.colOccurred, value: r => r.occurredAt ?? r.occurrenceDate, sortable: true,
      cell: r => r.occurredAt ? <DateTimeText value={r.occurredAt}/> : r.occurrenceDate ? <DateTimeText value={r.occurrenceDate}/> : (r.occurrencePrecision ? label(t, 'p_' + r.occurrencePrecision) : '—') },
    { key: 'severity', keep: true, header: t.colSeverity, value: r => r.severity, sortable: true, cell: r => <>{r.severity ? <Tone value={r.severity} t={t} prefix="sev_"/> : t.severityHidden}{r.waiting && <> <WaitingBadge language={language}/></>}</>, filter: occurring(shown, r => r.severity, x => label(t, 'sev_' + x)) },
    { key: 'state', keep: true, header: t.colState, value: r => r.state, sortable: true, cell: r => <Tone value={r.state} t={t} prefix="s_"/>, filter: occurring(shown, r => r.state, x => label(t, 's_' + x)) },
  ];
  return <section aria-label={t.listHeading}>
    {/* DESIGN-02 (List.dc.html): the category groups filter the one list; they are compact toggle chips, not a tab row. */}
    <div role="group" className="safety-tabs erp-filter-chips" aria-label={t.registerTabs}>{groupTabs.map(g => <Button key={g ?? 'ALL'} type="button" variant="outline" size="sm" className="erp-filter-chip" aria-pressed={g === group}
      data-group={g ?? 'ALL'} onClick={() => setGroup(g)}>{label(t, 'grp_' + (g ?? 'ALL'))}</Button>)}
      {setMine && <label className="safety-mine"><input type="checkbox" checked={mine} onChange={e => setMine(e.target.checked)}/> {t.mineOnly}</label>}</div>
    <OperationGrid id="safety-events" allowRetiredForNew label={t.listHeading} language={language} rows={shown} vessels={vessels} columns={columns}
      rowLabel={r => `${r.eventNo} ${r.vesselCode}`} truncated={truncated} emptyText={t.empty} onOpen={r => open(r.vesselId, r.id)} onNew={create} onVessel={onVessel}
      extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
        { key: 'withdraw', kind: 'delete', selection: 'one', label: t.withdraw, hidden: r => !r.canWithdraw, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
    {group === 'UNSAFE' && <p role="note" className="safety-note">{t.blameFree}</p>}
  </section>;
}

function DraftEditor({ t, value, onChange, disabled }: { t: Copy; value: DraftFields; onChange: (v: DraftFields) => void; disabled: boolean }) {
  const set = (patch: Partial<DraftFields>) => onChange({ ...value, ...patch });
  const exactLocal = value.occurredAt ? new Date(value.occurredAt).toISOString().slice(0, 16) : '';
  return <RecordFormSection fieldset columns disabled={disabled} title={patternText('details')}>
    <FormField id="se-category" label={t.f_category}>{c => <Select {...c} value={value.category} options={categories} onChange={v => set({ category: v })} t={t} prefix="cat_"/>}</FormField>
    <FormField id="se-context" label={t.f_operation_context}>{c => <Select {...c} value={value.operationContext} options={contexts} onChange={v => set({ operationContext: v })} t={t} prefix="ctx_"/>}</FormField>
    <FormField id="se-location" label={t.f_location}>{c => <input {...c} value={value.locationText ?? ''} maxLength={500} onChange={e => set({ locationText: e.target.value || null })}/>}</FormField>
    <FormField id="se-precision" label={t.f_occurrence_precision} rowStart>{c => <Select {...c} value={value.occurrencePrecision} options={precisions} t={t} prefix="p_"
      onChange={v => set({ occurrencePrecision: v, occurredAt: v === 'EXACT' ? value.occurredAt : null, occurrenceDate: v === 'DATE_ONLY' ? value.occurrenceDate : null, occurrenceUnknownReason: v === 'UNKNOWN' ? value.occurrenceUnknownReason : null })}/>}</FormField>
    {value.occurrencePrecision === 'EXACT' && <FormField id="se-at" label={t.f_occurred_at} size="short" hint={t.utcHint}>{c => <input {...c} type="datetime-local" value={exactLocal} onChange={e => set({ occurredAt: e.target.value ? new Date(e.target.value + 'Z').toISOString() : null })}/>}</FormField>}
    {value.occurrencePrecision === 'DATE_ONLY' && <FormField id="se-date" label={t.f_occurrence_date} size="short">{c => <input {...c} type="date" value={value.occurrenceDate ?? ''} onChange={e => set({ occurrenceDate: e.target.value || null })}/>}</FormField>}
    {value.occurrencePrecision === 'UNKNOWN' && <FormField id="se-unknown" label={t.f_occurrence_unknown_reason} size="full">{c => <textarea {...c} value={value.occurrenceUnknownReason ?? ''} maxLength={1000} onChange={e => set({ occurrenceUnknownReason: e.target.value || null })}/>}</FormField>}
    <FormField id="se-summary" label={t.f_summary} size="full">{c => <input {...c} value={value.summary ?? ''} maxLength={500} onChange={e => set({ summary: e.target.value || null })}/>}</FormField>
    <FormField id="se-narrative" label={t.f_narrative} size="full">{c => <textarea {...c} value={value.narrative ?? ''} maxLength={20000} onChange={e => set({ narrative: e.target.value || null })}/>}</FormField>
    <FormField id="se-claim" label={t.f_severity_claim} hint={t.claimHint}>{c => <Select {...c} value={value.severityClaim} options={severities} onChange={v => set({ severityClaim: v })} t={t} prefix="sev_"/>}</FormField>
    <FormField id="se-ia" label={t.f_immediate_action_taken}>{c => <Select {...c} value={value.immediateActionTaken} options={yesNoUnknown} t={t} prefix="yn_" onChange={v => set({ immediateActionTaken: v, immediateActionText: v === 'NO' ? null : value.immediateActionText })}/>}</FormField>
    {value.immediateActionTaken !== 'NO' && <FormField id="se-ia-text" label={t.f_immediate_action_text} size="full">{c => <textarea {...c} value={value.immediateActionText ?? ''} maxLength={4000} onChange={e => set({ immediateActionText: e.target.value || null })}/>}</FormField>}
  </RecordFormSection>;
}

// `confidential` is set by the confidential channel: that page offers no other mode.
export function CaptureForm({ t, busy, onCreate, confidential, category = null, onCancel }: { t: Copy; busy: boolean; confidential?: true; category?: string | null; onCancel?: () => void; onCreate: (mode: string, fields: DraftFields, contact: string | null) => void }) {
  const [fields, setFields] = useState(() => ({ ...emptyDraft(), category })), [mode, setMode] = useState<'NAMED' | 'CONFIDENTIAL'>(confidential ? 'CONFIDENTIAL' : 'NAMED'), [contact, setContact] = useState('IN_APP_FOLLOW_UP');
  const [initial] = useState(fields), guard = useLeaveGuard(JSON.stringify(fields) !== JSON.stringify(initial));
  const missing = missingFields(fields);
  return <RecordForm columns label={t.captureHeading} title={t.captureHeading} status={{ text: patternText('notSaved'), tone: 'unknown' }} policyNote
    aside={<RecordSummaryPanel title={patternText('checks')} items={[missing.length > 0 ? { key: 'missing', text: patternText('missingCount', { count: missing.length }), tone: 'warning' }
      : { key: 'complete', text: patternText('readyToSubmit'), tone: 'info' }, { key: 'mode', text: mode === 'CONFIDENTIAL' ? t.m_CONFIDENTIAL : t.m_NAMED, tone: 'neutral' }]}/>}>
  <form className="form-sheet" aria-label={t.captureHeading} onSubmit={e => { e.preventDefault(); onCreate(mode, fields, mode === 'CONFIDENTIAL' ? contact : null); }}>{guard}
    <RecordFormSection fieldset columns disabled={busy} title={t.modeLegend}>
      <div data-size="full" className="form-choices">
        {!confidential && <label><input type="radio" name="se-mode" checked={mode === 'NAMED'} onChange={() => setMode('NAMED')}/> {t.m_NAMED}</label>}
        <label><input type="radio" name="se-mode" checked={mode === 'CONFIDENTIAL'} onChange={() => setMode('CONFIDENTIAL')}/> {t.m_CONFIDENTIAL}</label></div>
      <div data-size="full"><small>{mode === 'CONFIDENTIAL' ? t.confidentialHint : t.namedHint} {t.anonymousUnavailable}</small></div>
      {mode === 'CONFIDENTIAL' && <FormField id="se-contact" label={t.contactLegend}>{c =>
        <select {...c} value={contact} onChange={e => setContact(e.target.value)}><option value="IN_APP_FOLLOW_UP">{t.contact_IN_APP_FOLLOW_UP}</option><option value="NONE">{t.contact_NONE}</option></select>}</FormField>}
    </RecordFormSection>
    <DraftEditor t={t} value={fields} onChange={setFields} disabled={busy}/>
    {missing.length > 0 && <p role="note">{t.draftIncomplete}: {missing.map(m => label(t, 'f_' + m)).join(', ')}</p>}
    <RecordFormActions sticky label={t.captureHeading} start={onCancel && <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{patternText('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={busy}>{t.saveDraft}</Button>}/>
  </form></RecordForm>;
}

type Run = (command: Command, after?: (value: unknown) => void) => Promise<void>;
function Reason({ id, labelText, value, onChange }: { id: string; labelText: string; value: string; onChange: (v: string) => void }) {
  return <FormField id={id} label={labelText} size="full">{c => <textarea {...c} value={value} maxLength={2000} onChange={e => onChange(e.target.value)}/>}</FormField>;
}

/** Where the report stands on its page. Without it (the confidential channel, which has no list) the draft form is open at once. */
type EventPlace = { mode: RecordMode; back: string; go: (href: string) => void; open: (mode: RecordMode) => void };
export function EventDetail({ t, vessel, event, busy, run, back, at }: { t: Copy; vessel: string; event: SafetyEvent; busy: boolean; run: Run; back: () => void; at?: EventPlace }) {
  const editing = event.can.edit && (!at || at.mode === 'edit'), withdrawing = event.can.withdraw && (at ? at.mode === 'remove' : editing);
  const [fields, setFields] = useState(event.fields), [reason, setReason] = useState(''), [lang] = useAppLanguage();
  // Only a reader of events may see the accounts; a reporter without that right still sees their own report.
  const people = useHrData(`safety-people:${vessel}`, signal => event.effectiveness === 'WITHHELD' ? Promise.resolve([]) : evidenceApi.people(vessel, signal)).data ?? null;
  const ok = (r: string) => r.trim().length >= 10, dirty = JSON.stringify(fields) !== JSON.stringify(event.fields);
  const guard = useLeaveGuard(editing && dirty || withdrawing && reason !== '');
  // Every step below acts on the saved report and reads it again, so none of them runs over unsaved edits of this page.
  const [inquiry, setInquiry] = useState(false), unsaved = editing && dirty || inquiry, saved = useSavedSteps(unsaved);
  // PO6-A: `Görüntüle` opens the record read only. A decision step (triage, identity, investigation) opens its form only when asked for.
  const viewOnly = !!at && at.mode === 'view', [panel, setPanelState] = useState<'triage' | 'identity' | 'investigation' | null>(null);
  // A step form opened once stays mounted (only hidden) when its button is pressed again, so typed but unsaved text is never lost.
  const [opened, setOpened] = useState<readonly string[]>([]);
  const toggle = (p: 'triage' | 'identity' | 'investigation') => { setPanelState(cur => cur === p ? null : p); setOpened(o => o.includes(p) ? o : [...o, p]); };
  const inv = event.investigation, investigable = inv ? inv.canEdit || inv.canSubmit || inv.canReview : event.can.investigate;
  const shown = (p: 'triage' | 'identity' | 'investigation') => !viewOnly || panel === p || opened.includes(p);
  const hidden = (p: 'triage' | 'identity' | 'investigation') => viewOnly && panel !== p;
  return <article aria-label={event.eventNo} data-state={event.state}>{guard}
    {at ? <RecordHead language={lang} nav={at} title={event.eventNo} badges={<Tone value={event.state} t={t} prefix="s_"/>} edit={event.can.edit && !editing ? () => at.open('edit') : null}
      remove={event.can.withdraw && at.mode !== 'remove' ? { label: t.withdraw, run: () => at.open('remove') } : null}
      actions={event.can.submit && !editing && <>{saved.note}<Button type="button" size="sm" {...saved.step(busy, () => void run(safetyApi.submit(vessel, event)))}>{t.submit}</Button></>}/>
      : <><BackButton onClick={() => leaveThen(back)}/><h2>{event.eventNo} <Tone value={event.state} t={t} prefix="s_"/></h2></>}
    {withdrawing && at && <section aria-label={t.withdraw} className="form-sheet form-sheet--card"><RecordFormSection columns><Reason id="se-withdraw" labelText={t.withdrawReason} value={reason} onChange={setReason}/></RecordFormSection>
      <RecordFormActions start={<Button type="button" variant="outline" disabled={busy} onClick={() => at.open('view')}>{patternText('entity.cancel')}</Button>}
        submit={<>{saved.note}<Button type="button" variant="destructive" {...saved.step(busy || !ok(reason), () => void run(safetyApi.withdraw(vessel, event, reason)))}>{t.withdraw}</Button></>}/></section>}
    {event.state !== 'WITHDRAWN' && <StepProgress label={patternText('lifecycle')} steps={eventSteps(event, t)}/>}
    <ReadinessChangePanel vessel={vessel} kind="SAFETY_EVENT" id={event.id} version={event.version} language={lang}/>
    <RecordFacts groups={[{ items: [
      { key: 'reporter', label: t.reporter, value: <span data-testid="reporter">{event.reportingMode === 'CONFIDENTIAL' ? (event.reporter.isCurrentActor ? t.reporterYouProtected : t.reporterProtected)
        : event.reporter.isCurrentActor ? t.reporterYou : personText(event.reporter.actorId, people, lang)}</span> },
      { key: 'severity', label: t.colSeverity, value: <>{event.severity ? <Tone value={event.severity} t={t} prefix="sev_"/> : t.notTriaged} <small>{t.severityPolicy}: {label(t, 'pol_' + event.severityPolicy)}</small></> },
      { key: 'claim', label: t.claim, value: event.severityClaim ? label(t, 'sev_' + event.severityClaim) : '—' },
      { key: 'investigation', label: t.investigationRequired, value: event.investigationRequired ? label(t, 'yn_' + event.investigationRequired) : '—' },
      { key: 'effectiveness', label: t.effectiveness, value: <Tone value={event.effectiveness} t={t} prefix="e_"/> },
      { key: 'closure', label: t.closure, value: event.state === 'CLOSED' ? <><Tone value="CLOSED" t={t} prefix="s_"/> {event.closedAt && <DateTimeText value={event.closedAt}/>}{event.closureReason && <> · {event.closureReason}</>}{event.closedBy && <> · {personText(event.closedBy, people, lang)}</>}</> : t.notClosed },
    ] }]}/>
    <p><small>{t.closedNotEffective}</small></p>
    {editing ? <RecordForm columns label={t.editHeading} title={t.editHeading} policyNote
      status={dirty ? { text: patternText('unsaved'), tone: 'warning' } : { text: <>{patternText('savedAt')} · <DateTimeText value={event.savedAt}/></>, tone: 'success' }}
      aside={<RecordSummaryPanel title={patternText('checks')} items={[event.missing.length > 0 ? { key: 'missing', text: patternText('missingCount', { count: event.missing.length }), tone: 'warning' }
        : { key: 'complete', text: patternText('readyToSubmit'), tone: 'info' }]}/>}>
    <form className="form-sheet" aria-label={t.editHeading} onSubmit={e => { e.preventDefault(); void run(safetyApi.update(vessel, event, fields)); }}>
      <DraftEditor t={t} value={fields} onChange={setFields} disabled={busy}/>
      {event.missing.length > 0 && <p role="note">{t.draftIncomplete}: {event.missing.map(m => label(t, 'f_' + m)).join(', ')}</p>}
      {withdrawing && <RecordFormSection columns title={t.withdraw}><Reason id="se-withdraw" labelText={t.withdrawReason} value={reason} onChange={setReason}/>
        <div className="form-row__tail"><Button type="button" variant="destructive" {...saved.step(busy || !ok(reason), () => void run(safetyApi.withdraw(vessel, event, reason)))}>{t.withdraw}</Button></div></RecordFormSection>}
      <RecordFormActions sticky label={t.editHeading} start={at && <Button type="button" variant="outline" disabled={busy} onClick={() => at.open('view')}>{patternText('entity.cancel')}</Button>}
        draft={<Button type="submit" variant="outline" disabled={busy}>{t.saveDraft}</Button>}
        submit={<>{saved.note}<Button type="button" {...saved.step(busy || !event.can.submit, () => void run(safetyApi.submit(vessel, event)))}>{t.submit}</Button></>}/>
    </form></RecordForm> : <RecordFacts groups={[{ key: 'details', title: patternText('details'), items: [
      { key: 'category', label: t.f_category, value: event.fields.category ? label(t, 'cat_' + event.fields.category) : '—' },
      { key: 'context', label: t.f_operation_context, value: event.fields.operationContext ? label(t, 'ctx_' + event.fields.operationContext) : '—' },
      { key: 'location', label: t.f_location, value: event.fields.locationText ?? '—' },
      { key: 'when', label: t.f_occurrence_precision, size: 'full', value: <>{event.fields.occurrencePrecision ? label(t, 'p_' + event.fields.occurrencePrecision) : '—'} {event.fields.occurredAt || event.fields.occurrenceDate ? <DateTimeText value={event.fields.occurredAt ?? event.fields.occurrenceDate}/> : event.fields.occurrenceUnknownReason ?? ''}</> },
      { key: 'summary', label: t.f_summary, size: 'full', value: event.fields.summary ?? '—' },
      { key: 'narrative', label: t.f_narrative, size: 'full', value: <span className="safety-narrative">{event.fields.narrative ?? '—'}</span> },
      { key: 'immediate', label: t.f_immediate_action_taken, size: 'full', value: <>{event.fields.immediateActionTaken ? label(t, 'yn_' + event.fields.immediateActionTaken) : '—'} {event.fields.immediateActionText ?? ''}</> },
    ] }]}/>}
    <SafetyEventEvidence vessel={vessel} event={event} people={people} disabled={busy}/>
    {viewOnly && (event.can.triage || event.can.readIdentity || investigable) && <div role="group" aria-label={t.steps} className="record-steps" data-testid="safety-steps">
      {event.can.triage && <Button type="button" variant={panel === 'triage' ? 'default' : 'outline'} size="sm" aria-pressed={panel === 'triage'} onClick={() => toggle('triage')}>{t.triageHeading}</Button>}
      {investigable && <Button type="button" variant={panel === 'investigation' ? 'default' : 'outline'} size="sm" aria-pressed={panel === 'investigation'} onClick={() => toggle('investigation')}>{inv ? t.workInvestigation : t.openInvestigation}</Button>}
      {event.can.readIdentity && <Button type="button" variant={panel === 'identity' ? 'default' : 'outline'} size="sm" aria-pressed={panel === 'identity'} onClick={() => toggle('identity')}>{t.identityHeading}</Button>}
    </div>}
    {event.can.triage && shown('triage') && <div hidden={hidden('triage')}><TriagePanel t={t} vessel={vessel} event={event} busy={busy} run={run} unsaved={unsaved}/></div>}
    {event.triages.length > 0 && <section className="safety-card" aria-label={t.triageHistory}><h3>{t.triageHistory}</h3><ul>{event.triages.map(x => <li key={x.id}>{label(t, 'td_' + x.decision)}
      {x.severity && <> · <Tone value={x.severity} t={t} prefix="sev_"/></>} · {x.reason} · {personText(x.actorId, people, lang)} · <DateTimeText value={x.decidedAt}/></li>)}</ul></section>}
    {event.can.readIdentity && shown('identity') && <div hidden={hidden('identity')}><IdentityPanel t={t} vessel={vessel} event={event} busy={busy} run={run}/></div>}
    {(inv || event.can.investigate) && shown('investigation') && <div hidden={hidden('investigation')}><InvestigationPanel t={t} vessel={vessel} event={event} people={people} busy={busy} run={run} onUnsaved={setInquiry}/></div>}
    {inv && hidden('investigation') && <InvestigationSummary t={t} event={event} people={people}/>}
    {(event.actions.length > 0 || event.can.createAction) && <ActionsPanel t={t} vessel={vessel} event={event} people={people} busy={busy} run={run} unsaved={unsaved}/>}
    {['TRIAGED', 'ACTION_TRACKING'].includes(event.state) && <ClosurePanel t={t} vessel={vessel} event={event} busy={busy} run={run} unsaved={unsaved}/>}
    <MessagesPanel t={t} vessel={vessel} event={event} busy={busy} run={run} unsaved={unsaved}/>
  </article>;
}

function TriagePanel({ t, vessel, event, busy, run, unsaved }: { t: Copy; vessel: string; event: SafetyEvent; busy: boolean; run: Run; unsaved: boolean }) {
  const saved = useSavedSteps(unsaved);
  const [severity, setSeverity] = useState<string | null>(event.severity), [need, setNeed] = useState<string | null>(event.investigationRequired), [reason, setReason] = useState('');
  return <section className="safety-card" aria-label={t.triageHeading}><h3>{t.triageHeading}</h3><p><small>{t.triageHint}</small></p>
    <div className="form-sheet"><RecordFormSection columns>
    <FormField id="se-sev" label={t.colSeverity}>{c => <Select {...c} value={severity} options={severities} onChange={setSeverity} t={t} prefix="sev_" disabled={busy}/>}</FormField>
    <FormField id="se-need" label={t.investigationRequired}>{c => <Select {...c} value={need} options={yesNoUnknown} onChange={setNeed} t={t} prefix="yn_" disabled={busy}/>}</FormField>
    <Reason id="se-triage-reason" labelText={t.reason} value={reason} onChange={setReason}/></RecordFormSection>
    <RecordFormActions submit={<>{saved.note}<Button type="button" {...saved.step(busy || !severity || !need || reason.trim().length < 10, () => void run(safetyApi.triage(vessel, event, 'TRIAGE', severity, need, reason)))}>{t.triage}</Button></>}
      start={event.state === 'SUBMITTED' && <Button type="button" variant="outline" {...saved.step(busy || reason.trim().length < 10, () => void run(safetyApi.triage(vessel, event, 'RETURN', null, null, reason)))}>{t.returnToReporter}</Button>}/></div>
  </section>;
}

function IdentityPanel({ t, vessel, event, busy, run }: { t: Copy; vessel: string; event: SafetyEvent; busy: boolean; run: Run }) {
  const [purpose, setPurpose] = useState<string | null>(null), [reason, setReason] = useState(''), [identity, setIdentity] = useState<Identity | null>(null);
  return <section className="safety-card" aria-label={t.identityHeading}><h3>{t.identityHeading}</h3><p><small>{t.identityHint}</small></p>
    <div className="form-sheet"><RecordFormSection columns>
    <FormField id="se-purpose" label={t.purpose}>{c => <Select {...c} value={purpose} options={identityPurposes} onChange={setPurpose} t={t} prefix="pu_" disabled={busy}/>}</FormField>
    <Reason id="se-identity-reason" labelText={t.reason} value={reason} onChange={setReason}/></RecordFormSection>
    <RecordFormActions submit={<Button type="button" disabled={busy || !purpose || reason.trim().length < 10} onClick={() => void run(safetyApi.identity(vessel, event, purpose!, reason), v => setIdentity(v as Identity))}>{t.revealIdentity}</Button>}/></div>
    {identity && <p role="status" data-testid="identity">{t.reporter}: <PersonRef id={identity.reporterActorId}/> · {label(t, 'contact_' + identity.contactPreference)}</p>}
  </section>;
}

const recordsCopy = localizedCopy('SafetyRecords_tsx_copy'), technicalWords = localizedCopy('TechnicalRecords_tsx_copy');
const newId = () => crypto.randomUUID();
type People = readonly SafetyPerson[] | null;
// PO6-A: the investigation as read on the view page; its form opens from the step buttons.
function InvestigationSummary({ t, event, people }: { t: Copy; event: SafetyEvent; people: People }) {
  const [lang] = useAppLanguage(), x = fieldsCopy[lang], inv = event.investigation!, c = inv.content;
  const list = (items: string[]) => items.length === 0 ? '—' : <ul>{items.map((s, i) => <li key={i}>{s || '—'}</li>)}</ul>;
  return <section className="safety-card" aria-label={t.investigationHeading} data-state="read-only"><h3>{t.investigationHeading} <Badge tone={inv.state === 'APPROVED' ? 'info' : 'warning'}>{label(t, 'is_' + inv.state)}</Badge></h3>
    <RecordFacts groups={[{ key: 'investigation', items: [
      { key: 'scope', label: t.scope, size: 'full', value: c.scope ?? '—' },
      { key: 'factors', label: t.factors, size: 'full', value: list(c.factors.map(f => `${f.statement} · ${label(t, 'fk_' + f.kind)} · ${label(t, 'fc_' + f.category)}`)) },
      { key: 'causes', label: t.rootCauses, size: 'full', value: list(c.rootCauses.map(r => `${r.statement} · ${label(t, 'v_' + r.verification)}`)) },
      { key: 'barriers', label: t.barriers, size: 'full', value: list(c.barriers.map(b => `${b.name} · ${label(t, 'bf_' + b.function)} · ${label(t, 'bp_' + b.performance)}`)) },
      { key: 'uncertainties', label: t.uncertainties, size: 'full', value: list(c.uncertainties) },
      ...(c.requirementReference ? [{ key: 'requirement', label: x.requirement, size: 'full' as const, value: c.requirementReference }] : []),
      ...(c.fleetChange ? [{ key: 'fleet', label: x.fleetChange, size: 'full' as const, value: c.fleetChange }] : []),
      ...(c.notes ? [{ key: 'notes', label: x.notes, size: 'full' as const, value: c.notes }] : []),
    ] }]}/>
    <p><small>{x.writtenBy}: {inv.authors.map(a => personText(a, people, lang)).join(' · ')}</small></p>
    {inv.missing.length > 0 && <p role="note">{t.draftIncomplete}: {inv.missing.map(m => label(t, 'f_' + m)).join(', ')}</p>}
    {inv.decisions.length > 0 && <ul aria-label={t.reviewHeading}>{inv.decisions.map(d => <li key={d.id}>{label(t, 'rd_' + d.decision)} · {d.reason} · {personText(d.actorId, people, lang)} · <DateTimeText value={d.decidedAt}/></li>)}</ul>}
    {inv.state === 'SUBMITTED' && !inv.canReview && <p role="note" data-state="review-by-other">{t.reviewByOther}{event.reporter.isCurrentActor && <> {t.reviewNotReporter}</>}</p>}
  </section>;
}

function InvestigationPanel({ t, vessel, event, people, busy, run, onUnsaved }: { t: Copy; vessel: string; event: SafetyEvent; people: People; busy: boolean; run: Run; onUnsaved: (unsaved: boolean) => void }) {
  const [lang] = useAppLanguage(), x = fieldsCopy[lang];
  const inv = event.investigation, editable = inv ? inv.canEdit : event.can.investigate;
  const [content, setContent] = useState<InvestigationContent>(inv?.content ?? emptyInvestigation()), [reason, setReason] = useState('');
  const set = (patch: Partial<InvestigationContent>) => setContent({ ...content, ...patch });
  // An empty remark is left out, as in the stored text.
  const remark = (key: 'requirementReference' | 'fleetChange' | 'notes', value: string) => setContent(old => { const next = { ...old }; if (value) next[key] = value; else delete next[key]; return next });
  const dirty = JSON.stringify(content) !== JSON.stringify(inv?.content ?? emptyInvestigation());
  const open = editable && dirty, guard = useLeaveGuard(open), saved = useSavedSteps(open), change = useChangedSave(dirty);
  useEffect(() => { onUnsaved(open); return () => onUnsaved(false); }, [open, onUnsaved]);
  return <section className="safety-card" aria-label={t.investigationHeading}>{guard}<h3>{t.investigationHeading} {inv && <Badge tone={inv.state === 'APPROVED' ? 'info' : 'warning'}>{label(t, 'is_' + inv.state)}</Badge>}</h3>
    <p><small>{t.rootCauseHint}</small></p>
    <div className="form-sheet"><RecordFormSection fieldset columns disabled={busy || !editable}>
      <FormField id="si-scope" label={t.scope} size="full">{c => <textarea {...c} value={content.scope ?? ''} maxLength={4000} onChange={e => set({ scope: e.target.value || null })}/>}</FormField></RecordFormSection>
    <RecordFormSection fieldset columns="rows" disabled={busy || !editable} title={t.factors}>
      {content.factors.map((f, i) => <div key={f.id} className="form-row"><div className="form-grid">
        <FormField id={`si-fs-${i}`} label={`${t.statement} ${i + 1}`} size="full">{c => <input {...c} value={f.statement} maxLength={4000} onChange={e => set({ factors: content.factors.map(x => x.id === f.id ? { ...x, statement: e.target.value } : x) })}/>}</FormField>
        <FormField id={`si-fk-${i}`} label={t.actionKind}>{c => <Select {...c} value={f.kind} options={factorKinds} t={t} prefix="fk_" empty={false} onChange={v => set({ factors: content.factors.map(x => x.id === f.id ? { ...x, kind: v ?? 'FACT' } : x) })}/>}</FormField>
        <FormField id={`si-fc-${i}`} label={t.colCategory}>{c => <Select {...c} value={f.category} options={factorCategories} t={t} prefix="fc_" empty={false} onChange={v => set({ factors: content.factors.map(x => x.id === f.id ? { ...x, category: v ?? 'UNKNOWN' } : x) })}/>}</FormField>
        <div className="form-row__tail"><Button type="button" variant="ghost" aria-label={`${t.remove}: ${t.statement} ${i + 1}`} onClick={() => set({ factors: content.factors.filter(x => x.id !== f.id), rootCauses: content.rootCauses.map(r => ({ ...r, factorIds: r.factorIds.filter(id => id !== f.id) })) })}>{t.remove}</Button></div></div></div>)}
      <Button type="button" variant="outline" onClick={() => set({ factors: [...content.factors, { id: newId(), kind: 'FACT', category: 'UNKNOWN', statement: '' }] })}>{t.addFactor}</Button></RecordFormSection>
    <RecordFormSection fieldset columns="rows" disabled={busy || !editable} title={t.rootCauses}>
      {content.rootCauses.map((r, i) => <div key={r.id} className="form-row"><div className="form-grid">
        <FormField id={`si-rs-${i}`} label={`${t.rootCause} ${i + 1}`} size="full">{c => <input {...c} value={r.statement} maxLength={4000} onChange={e => set({ rootCauses: content.rootCauses.map(x => x.id === r.id ? { ...x, statement: e.target.value } : x) })}/>}</FormField>
        <FormField id={`si-rv-${i}`} label={localizedText(lang, 'pairs.m_97b1dbbc4d46611d')}>{c => <Select {...c} value={r.verification} options={verifications} t={t} prefix="v_" empty={false} onChange={v => set({ rootCauses: content.rootCauses.map(x => x.id === r.id ? { ...x, verification: v ?? 'UNVERIFIED' } : x) })}/>}</FormField>
        <div className="form-row__tail"><Button type="button" variant="ghost" aria-label={`${t.remove}: ${t.rootCause} ${i + 1}`} onClick={() => set({ rootCauses: content.rootCauses.filter(x => x.id !== r.id) })}>{t.remove}</Button></div></div>
        <fieldset className="form-choices"><legend>{t.linkedFactors}</legend>{content.factors.map(f => <label key={f.id}><input type="checkbox" checked={r.factorIds.includes(f.id)}
          onChange={e => set({ rootCauses: content.rootCauses.map(x => x.id === r.id ? { ...x, factorIds: e.target.checked ? [...x.factorIds, f.id] : x.factorIds.filter(id => id !== f.id) } : x) })}/> {f.statement.slice(0, 40) || '—'}</label>)}</fieldset></div>)}
      <Button type="button" variant="outline" onClick={() => set({ rootCauses: [...content.rootCauses, { id: newId(), statement: '', factorIds: [], verification: 'UNVERIFIED' }] })}>{t.addRootCause}</Button></RecordFormSection>
    <RecordFormSection fieldset columns="rows" disabled={busy || !editable} title={t.barriers}>
      {content.barriers.map((b, i) => <div key={b.id} className="form-row"><div className="form-grid">
        <FormField id={`si-bn-${i}`} label={`${t.barrier} ${i + 1}`} size="full">{c => <input {...c} value={b.name} maxLength={200} onChange={e => set({ barriers: content.barriers.map(x => x.id === b.id ? { ...x, name: e.target.value } : x) })}/>}</FormField>
        <FormField id={`si-bf-${i}`} label={recordsCopy[lang].contactFunction}>{c => <Select {...c} value={b.function} options={barrierFunctions} t={t} prefix="bf_" empty={false} onChange={v => set({ barriers: content.barriers.map(x => x.id === b.id ? { ...x, function: v ?? 'UNKNOWN' } : x) })}/>}</FormField>
        <FormField id={`si-bp-${i}`} label={recordsCopy[lang].performance}>{c => <Select {...c} value={b.performance} options={barrierPerformances} t={t} prefix="bp_" empty={false} onChange={v => set({ barriers: content.barriers.map(x => x.id === b.id ? { ...x, performance: v ?? 'UNKNOWN' } : x) })}/>}</FormField>
        <div className="form-row__tail"><Button type="button" variant="ghost" aria-label={`${t.remove}: ${t.barrier} ${i + 1}`} onClick={() => set({ barriers: content.barriers.filter(x => x.id !== b.id) })}>{t.remove}</Button></div></div></div>)}
      <Button type="button" variant="outline" onClick={() => set({ barriers: [...content.barriers, { id: newId(), name: '', function: 'UNKNOWN', performance: 'UNKNOWN', riskBarrierRef: null }] })}>{t.addBarrier}</Button></RecordFormSection>
    <RecordFormSection fieldset columns="rows" disabled={busy || !editable} title={t.uncertainties}>
      {content.uncertainties.map((u, i) => <div key={i} className="form-row"><div className="form-grid">
        <FormField id={`si-un-${i}`} label={`${t.uncertainty} ${i + 1}`} size="full">{c => <input {...c} value={u} maxLength={4000} onChange={e => set({ uncertainties: content.uncertainties.map((x, j) => j === i ? e.target.value : x) })}/>}</FormField>
        <div className="form-row__tail"><Button type="button" variant="ghost" aria-label={`${t.remove}: ${t.uncertainty} ${i + 1}`} onClick={() => set({ uncertainties: content.uncertainties.filter((_, j) => j !== i) })}>{t.remove}</Button></div></div></div>)}
      <Button type="button" variant="outline" onClick={() => set({ uncertainties: [...content.uncertainties, ''] })}>{t.addUncertainty}</Button></RecordFormSection>
    <RecordFormSection fieldset columns disabled={busy || !editable}>
      <FormField id="si-requirement" label={x.requirement} size="full">{c => <input {...c} value={content.requirementReference ?? ''} maxLength={500} onChange={e => remark('requirementReference', e.target.value)}/>}</FormField>
      <FormField id="si-fleet" label={x.fleetChange} size="full" hint={x.fleetChangeHint}>{c => <textarea {...c} value={content.fleetChange ?? ''} maxLength={4000} onChange={e => remark('fleetChange', e.target.value)}/>}</FormField>
      <FormField id="si-notes" label={x.notes} size="full">{c => <textarea {...c} value={content.notes ?? ''} maxLength={4000} onChange={e => remark('notes', e.target.value)}/>}</FormField>
    </RecordFormSection></div>
    {inv && !editable && <p role="note" data-state="read-only">{t.investigationReadOnly}</p>}
    {/* UAT2 T40: a submitted investigation names who may decide on it instead of leaving the reader without an action. */}
    {inv?.state === 'SUBMITTED' && !inv.canReview && <p role="note" data-state="review-by-other">{t.reviewByOther}{event.reporter.isCurrentActor && <> {t.reviewNotReporter}</>}</p>}
    {inv && <p><small>{x.writtenBy}: {inv.authors.map(a => personText(a, people, lang)).join(' · ')}</small></p>}
    {inv && inv.decisions.length > 0 && <ul aria-label={t.reviewHeading}>{inv.decisions.map(d => <li key={d.id}>{label(t, 'rd_' + d.decision)} · {d.reason} · {personText(d.actorId, people, lang)} · <DateTimeText value={d.decidedAt}/></li>)}</ul>}
    {inv && inv.missing.length > 0 && <p role="note">{t.draftIncomplete}: {inv.missing.map(m => label(t, 'f_' + m)).join(', ')}</p>}
    {editable && <RecordFormActions draft={<>{change.note}<Button type="button" disabled={busy} onClick={() => { if (change.pass()) void run(safetyApi.saveInvestigation(vessel, event, content)); }}>{inv ? t.saveInvestigation : t.openInvestigation}</Button></>}
      submit={inv && <>{saved.note}<Button type="button" variant="outline" {...saved.step(busy || !inv.canSubmit, () => void run(safetyApi.submitInvestigation(vessel, event)))}>{t.submitInvestigation}</Button></>}/>}
    {inv?.canReview && <div role="group" aria-label={t.reviewHeading} className="form-sheet"><RecordFormSection columns title={t.reviewHeading}><Reason id="si-review" labelText={t.reason} value={reason} onChange={setReason}/></RecordFormSection>
      <RecordFormActions submit={(['APPROVE', 'RETURN', 'REJECT'] as const).map(d => <Button key={d} type="button" variant={d === 'APPROVE' ? 'default' : 'outline'} disabled={busy || reason.trim().length < 10}
        onClick={() => void run(safetyApi.reviewInvestigation(vessel, event, d, reason))}>{label(t, 'rd_' + d)}</Button>)}/></div>}
  </section>;
}

function ActionsPanel({ t, vessel, event, people, busy, run, unsaved }: { t: Copy; vessel: string; event: SafetyEvent; people: People; busy: boolean; run: Run; unsaved: boolean }) {
  const [lang] = useAppLanguage(), owners = people?.filter(p => p.canOwn) ?? [];
  const approved = event.investigation?.state === 'APPROVED' ? event.investigation.content : null;
  const [draft, setDraft] = useState({ kind: 'CORRECTIVE', title: '', description: '', ownerId: '', dueDate: '', rootCauseIds: [] as string[], barrierIds: [] as string[], followUpOf: null as string | null });
  const saved = useSavedSteps(unsaved), empty = fieldCodeMessage('required');
  const check = useFormAttempt([...draft.title.trim().length >= 3 ? [] : [{ fieldId: 'sa-title', label: t.actionTitle, message: empty }],
    ...draft.description.trim().length >= 10 ? [] : [{ fieldId: 'sa-desc', label: t.actionDescription, message: draft.description.trim() ? technicalWords[lang].minimumTen : empty }],
    ...isGuid(draft.ownerId) ? [] : [{ fieldId: 'sa-owner', label: t.owner, message: empty }], ...draft.dueDate ? [] : [{ fieldId: 'sa-due', label: t.due, message: empty }],
    ...draft.rootCauseIds.length + draft.barrierIds.length > 0 ? [] : [{ fieldId: 'sa-links', label: t.linkedTo, message: empty }]]);
  return <section className="safety-card" aria-label={t.actionsHeading}><h3>{t.actionsHeading}</h3><p><small>{t.actionsHint}</small></p>
    {event.actions.length === 0 ? <p role="status">{t.noActions}</p> : <ul className="safety-actions">{event.actions.map(a => <ActionRow key={a.id} t={t} vessel={vessel} event={event} people={people} action={a} busy={busy} run={run} unsaved={unsaved}/>)}</ul>}
    {event.can.createAction && approved && <form className="form-sheet" aria-label={t.addAction} noValidate onSubmit={e => { e.preventDefault(); if (!unsaved && !busy && check.pass()) void run(safetyApi.createAction(vessel, event, draft)); }}>
      <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/>
      <RecordFormSection fieldset columns disabled={busy} title={t.addAction}>
        <FormField id="sa-title" error={check.of('sa-title')} label={t.actionTitle} size="full">{c => <input {...c} value={draft.title} maxLength={200} onChange={e => setDraft({ ...draft, title: e.target.value })}/>}</FormField>
        <FormField id="sa-desc" error={check.of('sa-desc')} label={t.actionDescription} size="full">{c => <textarea {...c} value={draft.description} maxLength={4000} onChange={e => setDraft({ ...draft, description: e.target.value })}/>}</FormField>
        <FormField id="sa-kind" label={t.actionKind}>{c => <select {...c} value={draft.kind} onChange={e => setDraft({ ...draft, kind: e.target.value })}>
          <option value="CORRECTIVE">{t.ak_CORRECTIVE}</option><option value="PREVENTIVE">{t.ak_PREVENTIVE}</option></select>}</FormField>
        <FormField id="sa-owner" error={check.of('sa-owner')} label={t.owner} hint={fieldsCopy[lang].ownerHint}>{c => <select {...c} value={draft.ownerId} onChange={e => setDraft({ ...draft, ownerId: e.target.value })}><option value="">{t.notSelected}</option>
          {owners.map(p => <option key={p.id} value={p.id}>{personText(p.id, people, lang)}</option>)}</select>}</FormField>
        <FormField id="sa-due" error={check.of('sa-due')} label={t.due} size="short">{c => <input {...c} type="date" value={draft.dueDate} onChange={e => setDraft({ ...draft, dueDate: e.target.value })}/>}</FormField>
        {event.actions.some(a => a.effectiveness === 'NOT_EFFECTIVE') && <FormField id="sa-follow" label={t.followUpOf}>{c =>
          <select {...c} value={draft.followUpOf ?? ''} onChange={e => setDraft({ ...draft, followUpOf: e.target.value || null })}><option value="">{t.notSelected}</option>
            {event.actions.filter(a => a.effectiveness === 'NOT_EFFECTIVE').map(a => <option key={a.id} value={a.id}>{presentTitle(a.title)}</option>)}</select>}</FormField>}
        <div data-size="full"><fieldset id="sa-links" tabIndex={-1} aria-describedby={check.of('sa-links') ? 'sa-links-error' : undefined} className="form-choices"><legend>{t.linkedTo}</legend><FieldError id="sa-links-error" message={check.of('sa-links')}/>
          {approved.rootCauses.map(r => <label key={r.id}><input type="checkbox" checked={draft.rootCauseIds.includes(r.id)} onChange={e => setDraft({ ...draft,
            rootCauseIds: e.target.checked ? [...draft.rootCauseIds, r.id] : draft.rootCauseIds.filter(x => x !== r.id) })}/> {t.rootCause}: {r.statement.slice(0, 60)}</label>)}
          {approved.barriers.map(b => <label key={b.id}><input type="checkbox" checked={draft.barrierIds.includes(b.id)} onChange={e => setDraft({ ...draft,
            barrierIds: e.target.checked ? [...draft.barrierIds, b.id] : draft.barrierIds.filter(x => x !== b.id) })}/> {t.barrier}: {presentTitle(b.name)} ({label(t, 'bp_' + b.performance)})</label>)}
        </fieldset></div>
      </RecordFormSection>
      <RecordFormActions submit={<>{saved.note}{unsaved ? <Button type="button" {...saved.step(busy, () => {})}>{t.addAction}</Button> : <Button type="submit" disabled={busy}>{t.addAction}</Button>}</>}/>
    </form>}
  </section>;
}

function ActionRow({ t, vessel, event, people, action, busy, run, unsaved }: { t: Copy; vessel: string; event: SafetyEvent; people: People; action: SafetyAction; busy: boolean; run: Run; unsaved: boolean }) {
  const saved = useSavedSteps(unsaved);
  const [lang] = useAppLanguage();
  const [text, setText] = useState(''), [outcome, setOutcome] = useState<string>('');
  const kind = action.allowedSteps[0] ?? null;
  const outcomes = kind === 'VERIFY' ? ['VERIFIED', 'NOT_VERIFIED'] : kind === 'EFFECTIVENESS' ? ['EFFECTIVE', 'NOT_EFFECTIVE', 'INCONCLUSIVE'] : [];
  return <li data-action-state={action.state} data-effectiveness={action.effectiveness}>
    <strong>{presentTitle(action.title)}</strong> · {label(t, 'ak_' + action.kind)} · {t.owner}: {personText(action.ownerId, people, lang)} · {t.due}: <DateTimeText value={action.dueDate}/>
    {action.overdue && <> <Badge tone="danger">{t.overdue}</Badge></>} · <Badge tone="neutral">{label(t, 'as_' + action.state)}</Badge> <Tone value={action.effectiveness} t={t} prefix="e_"/>
    {/* T31: the measure itself, not only its title, so the reader knows what is to be done. */}
    <p className="safety-action-description"><span className="sr-only">{t.actionDescription}: </span>{action.description}</p>
    {action.steps.length > 0 && <ol>{action.steps.map(s => <li key={s.id}>{label(t, 'sk_' + s.kind)}{s.outcome && <> · {label(t, 'o_' + s.outcome)}</>} · {s.text} · {personText(s.actorId, people, lang)} · <DateTimeText value={s.recordedAt}/></li>)}</ol>}
    {kind && event.state === 'ACTION_TRACKING' && <div className="form-sheet"><RecordFormSection columns>
      <Reason id={`sa-step-${action.id}`} labelText={label(t, 'sk_' + kind)} value={text} onChange={setText}/>
      {outcomes.length > 0 && <FormField label={t.outcome}>{c => <select {...c} value={outcome} onChange={e => setOutcome(e.target.value)}><option value="">{t.notSelected}</option>
        {outcomes.map(o => <option key={o} value={o}>{label(t, 'o_' + o)}</option>)}</select>}</FormField>}</RecordFormSection>
      <RecordFormActions submit={<>{saved.note}<Button type="button" {...saved.step(busy || text.trim().length < 10 || outcomes.length > 0 && !outcome, () => void run(safetyApi.step(vessel, event, action, kind, outcomes.length ? outcome : null, text)))}>{label(t, 'sk_' + kind)}</Button></>}/>
    </div>}
  </li>;
}

function ClosurePanel({ t, vessel, event, busy, run, unsaved }: { t: Copy; vessel: string; event: SafetyEvent; busy: boolean; run: Run; unsaved: boolean }) {
  const [reason, setReason] = useState(''), saved = useSavedSteps(unsaved);
  return <section className="safety-card" aria-label={t.closureHeading}><h3>{t.closureHeading}</h3>
    {event.closureBlockers.length > 0 ? <ul aria-label={t.closureBlockers}>{event.closureBlockers.map(b => <li key={b}>{label(t, 'f_' + b.split(':')[0])}</li>)}</ul> : <p role="status">{t.noClosureBlockers}</p>}
    {event.can.close && <div className="form-sheet"><RecordFormSection columns><Reason id="se-close" labelText={t.reason} value={reason} onChange={setReason}/></RecordFormSection>
      <RecordFormActions submit={<>{saved.note}<Button type="button" {...saved.step(busy || reason.trim().length < 10, () => void run(safetyApi.close(vessel, event, reason)))}>{t.close}</Button></>}/></div>}
  </section>;
}

function MessagesPanel({ t, vessel, event, busy, run, unsaved }: { t: Copy; vessel: string; event: SafetyEvent; busy: boolean; run: Run; unsaved: boolean }) {
  const saved = useSavedSteps(unsaved), [body, setBody] = useState(''), [visibility, setVisibility] = useState('TEAM_ONLY');
  return <section className="safety-card" aria-label={t.messagesHeading}><h3>{t.messagesHeading}</h3>
    {event.messages.length === 0 ? <p role="status">{t.noMessages}</p> : <ul>{event.messages.map(m => <li key={m.id}><Badge tone="neutral">{label(t, 'mv_' + m.visibility)}</Badge>{' '}
      {m.authorKind === 'REPORTER' ? t.fromReporter : t.fromTeam}: {m.body}</li>)}</ul>}
    {event.can.message && <div className="form-sheet"><RecordFormSection columns>
      <FormField id="se-msg" label={t.message} size="full">{c => <textarea {...c} value={body} maxLength={4000} onChange={e => setBody(e.target.value)}/>}</FormField>
      <FormField id="se-msg-visibility" label={t.visibility}>{c => <select {...c} value={visibility} onChange={e => setVisibility(e.target.value)}><option value="TEAM_ONLY">{t.mv_TEAM_ONLY}</option><option value="REPORTER_SHARED">{t.mv_REPORTER_SHARED}</option></select>}</FormField></RecordFormSection>
      <RecordFormActions submit={<>{saved.note}<Button type="button" {...saved.step(busy || !body.trim(), () => void run(safetyApi.message(vessel, event, visibility, body)))}>{t.send}</Button></>}/></div>}
  </section>;
}

// The reporter keeps the token themselves; it is held only in component memory here, never stored or put in the URL.
// UAT5 T41: the code field is cleared as soon as the report opens; the code of the open report is kept in memory only for its messages
// and dropped when the person closes the report.
export function FollowUpPanel({ t, csrf, busy }: { t: Copy; csrf: string | null; busy: boolean }) {
  const [language] = useAppLanguage();
  const [token, setToken] = useState(''), [opened, setOpened] = useState<string | null>(null), [view, setView] = useState<FollowUp | null>(null), [body, setBody] = useState(''), [state, setState] = useState<'idle' | 'error' | 'loading'>('idle');
  const act = async (f: () => Promise<FollowUp>, code: string) => {
    setState('loading');
    try { setView(await f()); setOpened(code); setToken(''); setState('idle'); } catch { setView(null); setOpened(null); setState('error'); }
  };
  const close = () => { setView(null); setOpened(null); setBody(''); setState('idle'); };
  return <section className="safety-card" aria-label={t.followUpHeading}><h3>{t.followUpHeading}</h3><p><small>{t.followUpHint}</small></p>
    <div className="form-sheet"><RecordFormSection columns>
    <FormField id="se-token" label={t.followUpToken}>{c => <input {...c} type="password" autoComplete="off" value={token} onChange={e => setToken(e.target.value.trim())}/>}</FormField>
    <div className="form-row__tail"><Button type="button" variant="outline" disabled={busy || token.length < 24 || state === 'loading'} onClick={() => { const code = token; void act(() => safetyApi.followUp(code, new AbortController().signal), code); }}>{t.followUpOpen}</Button></div></RecordFormSection></div>
    {state === 'error' && <p role="alert">{t.followUpUnavailable}</p>}
    {view && opened && <div><p>{view.eventNo} · {label(t, 's_' + view.state)}</p>
      <p role="status" data-testid="follow-up-cleared"><small>{presentationText('followUp.cleared', undefined, language)}</small></p>
      {view.messages.length === 0 ? <p role="status">{t.noMessages}</p> : <ul>{view.messages.map(m => <li key={m.id}>{m.authorKind === 'REPORTER' ? t.fromYou : t.fromTeam}: {m.body}</li>)}</ul>}
      <div className="form-sheet"><RecordFormSection columns><FormField id="se-fu-msg" label={t.message} size="full">{c => <textarea {...c} value={body} maxLength={4000} onChange={e => setBody(e.target.value)}/>}</FormField></RecordFormSection>
      <RecordFormActions submit={<Button type="button" disabled={busy || !csrf || !body.trim() || state === 'loading'} onClick={() => void act(async () => { const v = await safetyApi.followUpMessage(opened, body, csrf!, new AbortController().signal); setBody(''); return v; }, opened)}>{t.send}</Button>}
        start={<Button type="button" variant="ghost" onClick={close}>{presentationText('followUp.close', undefined, language)}</Button>}/></div></div>}
  </section>;
}

function OfflinePanel({ t, language, vessel, available, online, onSynced }: { t: Copy; language: AppLocale; vessel: string; available: boolean; online: boolean; onSynced: () => void }) {
  const [app, setApp] = useState<SafetyEventOfflineApplication | null>(null), [rows, setRows] = useState<SafetyPending[]>([]), [draft, setDraft] = useState(emptyDraft());
  const [status, setStatus] = useState<string | null>(null), [busy, setBusy] = useState(false); const handle = useRef<SafetyEventOfflineApplication | null>(null);
  useEffect(() => () => handle.current?.close(), []);
  const guard = async (action: () => Promise<void>) => {
    setBusy(true); setStatus(null);
    try { await action(); } catch (e) {
      const m = e instanceof Error ? e.message : '';
      if (e instanceof OfflineRefusedError) { if (handle.current) setRows(await handle.current.captures().catch(() => rows)); setStatus(offlineRefusalStatus(language)); return; }
      setStatus(m === 'reauthorization_required_data_retained' ? t.offlineReauthorize : m === 'key_lost_data_retained' ? t.offlineKeyLost : t.offlineFailed);
    } finally { setBusy(false); }
  };
  const refresh = async (value: SafetyEventOfflineApplication) => setRows(await value.captures());
  const queue = projectSafetyQueue(rows);
  return <section className="safety-card" aria-label={t.offlineHeading} aria-busy={busy}><h3>{t.offlineHeading}</h3><p><small>{t.offlineIntro}</small></p>
    {status && <p role="status">{status}</p>}
    {!available ? <p role="note" data-testid="offline-unavailable">{t.offlineUnavailable}</p> : !app ?
      <Button type="button" variant="outline" disabled={busy || !online} onClick={() => void guard(async () => {
        const value = await SafetyEventOfflineApplication.authorize(vessel, null, new AbortController().signal); handle.current?.close(); handle.current = value; setApp(value); await refresh(value); setStatus(t.offlinePrepared); })}>{t.offlinePrepare}</Button> : <>
        <p><Badge tone={queue.pending ? 'warning' : 'neutral'}>{t.offlinePending}: {queue.pending}</Badge></p>
        <div className="form-sheet"><DraftEditor t={t} value={draft} onChange={setDraft} disabled={busy}/></div>
        <Button type="button" disabled={busy} onClick={() => void guard(async () => { await app.capture(draft); setDraft(emptyDraft()); await refresh(app); setStatus(t.offlineQueued); })}>{t.offlineCapture}</Button>{' '}
        <Button type="button" variant="outline" disabled={busy || !online || queue.pending === 0} onClick={() => void guard(async () => {
          // OFF-01: refused records are terminal (never re-sent); a refusal does not stop the other captures.
          // OFF-09 QA: a changed offline policy stops the pass with an explicit "renew the enrollment" status; the queue stays.
          let refused = false, policy = false;
          for (const row of (await app.captures()).filter(r => !r.outcome && !r.refusal)) {
            try { await app.replay(row, new AbortController().signal); } catch (error) {
              if (isOfflinePolicyChanged(error)) { policy = true; break; }
              if (!(error instanceof OfflineRefusedError)) throw error; refused = true; }
          }
          await refresh(app); setStatus(policy ? offlinePolicyChangedStatus(language) : refused ? offlineRefusalStatus(language) : t.offlineSynced); onSynced(); })}>{t.offlineSync}</Button>{' '}
        <Button type="button" variant="ghost" disabled={busy || !online} onClick={() => void guard(async () => { await app.revoke(false, new AbortController().signal); setApp(null); handle.current = null; setStatus(t.offlineRevoked); })}>{t.offlineRevoke}</Button>
        <OfflineRefusedRecords rows={rows} language={language} busy={busy} onDiscard={commandId => guard(async () => {
          const row = rows.find(r => r.commandId === commandId); if (row) { await app.discard(row, true); await refresh(app); } })}/>
        {queue.committed.length > 0 && <ul aria-label={t.offlineSynced}>{queue.committed.map(o => <li key={o.commandId}>{o.eventNo}</li>)}</ul>}
      </>}
  </section>;
}
