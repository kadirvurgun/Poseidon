import { localizedCopy, localizedText } from "../i18n/messages";
import { ListHeader } from './ListHeader';
import { operationCopy } from './OperationGrid';
import { pilotJourneyAttempt, pilotJourneyCompleted } from './pilot-telemetry';
import { useAppLanguage } from "../i18n";
import { EnterpriseChrome } from './EnterpriseChrome';
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { AboutNote, RecordForm, RecordFormActions, patternText, useFailureCount } from '../components/patterns';
import { FormErrorSummary } from '../components/a11y/FormErrorSummary';
import { isGuid } from './identifiers';
import { TugRequestFields } from './TugRequestFields';
import { TugProfileContext } from './TugProfileContext';
import { TugBoardView, tugBoardHref } from './TugBoardView';
import { TugRequestSummary } from './TugRequestSummary';
import { Button } from '../components/ui/button';
import { Plus } from 'lucide-react';
import './tug.css';
import { TugPlanningPanel } from './TugPlanningPanel';
import { DraftConfirmation } from './DraftConfirmation';
import { ApiError, session, type Session } from './api';
import { emptyTugInputs, finalJobState, tugApi, tugBoardWindows, tugJobStates, type TugAttempt, type TugBoard, type TugBoardWindow, type TugContext, type TugFleetJob, type TugInputs, type TugJobState, type TugRequest } from './tug-api';
import { TugJobLifecycle, tugLifecycleCopy } from './TugJobLifecycle';
import { TugNamesProvider } from './tug-names';
import { TugRecordPanel } from './TugRecordPanel';
import { TugFactsPanel } from './TugFactsPanel';
import { unsavedState, useUnsavedChangesSource } from './unsaved-changes';
import { presentTitle } from '../lib/synthetic-text';
import { navigateTo } from './app-navigation';
import { businessProblemMessage, fieldCodeMessage, isVersionConflict } from './request-problem';
import { presentationText } from '../i18n/presentation';
import { tugRequestFieldId, tugRequestFieldLabel } from './TugRequestFields';
import { TugJobGrid, tugFleetCopy, TugVesselGrid } from './TugFleet';
import { EntityBackLink } from './EntityWorkspace';
import { listStateNow, pathRecordKey, readPathRecord, vesselListHref, withRecordState, type RecordMode } from './operation-record-route';
import { cardsCopy } from '../components/cards/cards-copy';
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const text = localizedCopy("TugWorkspace_tsx_text");
const readinessLink = localizedCopy("TugReadiness_tsx_copy");
function location() {
    const url = new URL(window.location.href), params = url.searchParams;
    const match = /^\/app\/(tug-command|tug-job-board|tug-job-intake|tug-job-detail)(?:\/([0-9a-f-]+))?\/?$/i.exec(url.pathname);
    const vessel = params.get('vessel') ?? '', id = match?.[2] ?? '';
    const offset = Number(params.get('offset') ?? '0'), view = params.get('view');
    // The empty form is its own page, so the list it was opened from may be named there too.
    const { bad, mode, list } = readPathRecord(params, id || (match?.[1] === 'tug-job-intake' ? 'new' : null));
    const invalid = !match || (vessel !== '' && !uuid.test(vessel)) || (id !== '' && !uuid.test(id)) ||
        (match?.[1] === 'tug-job-detail' ? !id : !!id) || !Number.isSafeInteger(offset) || offset < 0 || offset > 100000 ||
        bad || mode !== undefined && match?.[1] !== 'tug-job-detail' || view !== null && (view !== 'board' || match?.[1] !== 'tug-job-board') ||
        [...params.keys()].some(k => !['vessel', 'priority', 'q', 'offset', 'state', 'window', 'view'].includes(k) && !pathRecordKey(k) || params.getAll(k).length !== 1);
    // UX-SAFETY-GRID: a tug shows its jobs in the same grid as the list of every tug; `view=board` (and an older link with a board filter) shows the readiness board.
    const board = match?.[1] === 'tug-job-board' && vessel !== '' && (view === 'board' || ['priority', 'state', 'window', 'offset'].some(k => params.has(k)));
    // DEV-082 board filters are closed server codes; anything else is an invalid route, never a silent default.
    const state = params.get('state') ?? '', boardWindow = params.get('window') ?? '';
    const filterInvalid = state !== '' && !tugJobStates.includes(state as TugJobState) || boardWindow !== '' && !tugBoardWindows.includes(boardWindow as TugBoardWindow);
    return { screen: match?.[1], vessel, id, priority: params.get('priority') ?? '', q: params.get('q') ?? '', offset, state: state as TugJobState | '', window: boardWindow as TugBoardWindow | '', invalid: invalid || filterInvalid, board, at: url.pathname + url.search, ...(mode ? { mode } : {}), ...(list ? { list } : {}) };
}
export function TugWorkspace() {
    const [lang, language] = useAppLanguage(), t = text[lang];
    const [route, setRoute] = useState(location), [reload, setReload] = useState(0);
    const [user, setUser] = useState<Session | null>(null);
    const [ctx, context] = useState<TugContext | null>(null);
    const [board, setBoard] = useState<TugBoard | null>(null), [record, setRecord] = useState<TugRequest | null>(null);
    const [inputs, setInputs] = useState<TugInputs>(emptyTugInputs), [csrf, setCsrf] = useState('');
    const [loading, setLoading] = useState(true), [error, setError] = useState(0), [notice, setNotice] = useState('');
    const [editing, setEditing] = useState(route.screen === 'tug-job-intake'), [dirty, setDirty] = useState(false), [busy, setBusy] = useState(false);
    const [attempt, setAttempt] = useState<TugAttempt | null>(null), [conflict, setConflict] = useState(false);
    const [pending, setPending] = useState<(() => void) | null>(null), [offline, setOffline] = useState(!navigator.onLine);
    const [planningDirty, setPlanningDirty] = useState(false), [lifecyclePending, setLifecyclePending] = useState(false);
    const locks = useRef({ dirty: false, planning: false, busy: false, attempt: false, lifecycle: false });
    const uncertain = useRef(false);
    // DEV-021 AC-07: an uncertain write outcome blocks a shell context switch like an in-flight save.
    useUnsavedChangesSource(() => unsavedState(locks.current.dirty || locks.current.planning || locks.current.attempt || locks.current.lifecycle, locks.current.busy || uncertain.current));
    const [uncertainOutcome, setUncertainOutcome] = useState(false);
    const markUncertain = (value: boolean) => { uncertain.current = value; setUncertainOutcome(value); };
    const active = useRef(false), writer = useRef<AbortController | null>(null);
    const authorityGeneration = useRef(0), editorOwner = useRef<string | null>(null);
    const authorityReady = useRef(false);
    const [authorityAvailable, setAuthorityAvailable] = useState(false);
    const markAuthority = (value: boolean) => { authorityReady.current = value; setAuthorityAvailable(value); };
    const [authorityRetry, retryAuthority] = useState(0), [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({});
    const markDirty = (value: boolean) => { locks.current.dirty = value; setDirty(value); };
    const refreshRecord = useCallback(() => setReload(n => n + 1), []);
    const markPlanning = useCallback((value: boolean) => { locks.current.planning = value; setPlanningDirty(value); }, []);
    const markAttempt = (value: TugAttempt | null) => { locks.current.attempt = !!value; setAttempt(value); };
    // A pending or uncertain lifecycle command is retained like an unsaved draft.
    const markLifecycle = useCallback((value: boolean) => { locks.current.lifecycle = value; setLifecyclePending(value); }, []);
    const hasRetained = () => locks.current.dirty || locks.current.planning || locks.current.attempt || locks.current.lifecycle;
    const guard = (action: () => void) => { if (locks.current.busy)
        return; if (hasRetained())
        setPending(() => action);
    else
        action(); };
    const move = (href: string) => guard(() => { history.pushState(null, '', href); setRoute(location()); setReload(n => n + 1); });
    const jobHref = (job: string, mode?: RecordMode) => withRecordState(`/app/tug-job-detail/${job}?vessel=${route.vessel}`, { mode, list: route.list });
    const openJob = (r: TugFleetJob, mode?: RecordMode) => move(withRecordState(`/app/tug-job-detail/${r.id}?vessel=${r.vesselId}`, { mode, list: listStateNow(route.vessel || null) }));
    const href = (screen: string) => `/app/${screen}${route.vessel ? `?vessel=${route.vessel}` : ''}`;
    useEffect(() => {
        if (!route.board && route.screen !== 'tug-command' || dirty || planningDirty || busy || attempt)
            return;
        const refresh = () => { if (hasRetained() || locks.current.busy)
            return; setBoard(null); if (navigator.onLine)
            setReload(n => n + 1); };
        const timer = window.setInterval(refresh, 30000);
        window.addEventListener('focus', refresh);
        window.addEventListener('online', refresh);
        window.addEventListener('offline', refresh);
        return () => { window.clearInterval(timer); window.removeEventListener('focus', refresh); window.removeEventListener('online', refresh); window.removeEventListener('offline', refresh); };
    }, [route.screen, route.board, dirty, planningDirty, busy, attempt]);
    useEffect(() => {
        const pop = () => { const target = window.location.href; if (locks.current.busy || hasRetained()) {
            history.pushState(null, '', route.at);
            if (!locks.current.busy)
                setPending(() => () => { history.pushState(null, '', target); setRoute(location()); setReload(n => n + 1); });
        }
        else {
            setRoute(location());
            setReload(n => n + 1);
        } };
        const unload = (e: BeforeUnloadEvent) => { if (hasRetained() || locks.current.busy) {
            e.preventDefault();
            e.returnValue = '';
        } };
        const network = () => setOffline(!navigator.onLine);
        window.addEventListener('popstate', pop);
        window.addEventListener('beforeunload', unload);
        window.addEventListener('online', network);
        window.addEventListener('offline', network);
        return () => { window.removeEventListener('popstate', pop); window.removeEventListener('beforeunload', unload); window.removeEventListener('online', network); window.removeEventListener('offline', network); };
    }, [dirty, planningDirty, busy, attempt, route]);
    useEffect(() => { const epoch = authorityGeneration; active.current = true; return () => { active.current = false; writer.current?.abort(); epoch.current++; }; }, []);
    useEffect(() => {
        document.title = `POSEIDON · ${t.title}`;
    }, [lang, t.title]);
    const resetScope1 = [route, reload] as const;
    const [previousScope1, setPreviousScope1] = useState(resetScope1);
    // Withdraw stale state in the same render that changes the request scope.
    if (!Object.is(previousScope1[0], route) || !Object.is(previousScope1[1], reload)) {
        setPreviousScope1(resetScope1);
        setUncertainOutcome(false);
        setFieldErrors({});
        setAuthorityAvailable(false);
        setLoading(true);
        setError(0);
        setUser(null);
        context(null);
        setBoard(null);
        setRecord(null);
        setEditing(route.screen === 'tug-job-intake');
        setDirty(false);
        setAttempt(null);
        setConflict(false);
        setInputs(emptyTugInputs());
    }
    // Hide projections synchronously above; reset event guards after commit, before paint.
    useLayoutEffect(() => {
        authorityGeneration.current++;
        editorOwner.current = null;
        authorityReady.current = false;
        locks.current.dirty = false;
        locks.current.attempt = false;
        uncertain.current = false;
    }, [route, reload]);
    useEffect(() => {
        const c = new AbortController();
        let active = true;
        const timeout = setTimeout(() => c.abort(), 10000);
        async function load() {
            if (route.invalid)
                throw new ApiError(400);
            const s = await session(c.signal);
            if (!s.authenticated || !s.canRead || !isGuid(s.actorId) || !isGuid(s.tenantId))
                throw new ApiError(403);
            if (active) {
                setCsrf(s.csrfToken);
                setUser(s);
            }
            // OP-05: without a tug the page renders the fleet grid, which reads its own list.
            if (!route.vessel)
                return;
            const v = await tugApi.context(route.vessel, c.signal, s.tenantId ?? undefined);
            if (!active)
                return;
            context(v);
            editorOwner.current = `${s.tenantId}/${s.actorId}`;
            markAuthority(true);
            if (route.board) {
                const b = await tugApi.board(route.vessel, route.priority, route.q, route.offset, c.signal, route.state, route.window);
                if (active)
                    setBoard(b);
            }
            if (route.screen === 'tug-job-detail') {
                const r = await tugApi.detail(route.id, route.vessel, c.signal);
                if (active) {
                    setRecord(r);
                    setInputs(r.inputs);
                    // Only an open request has a form; the server refuses the save of any other.
                    setEditing(route.mode === 'edit' && v.canWrite && r.state === 'Draft');
                }
            }
        }
        load().catch(e => { if (active)
            setError(e instanceof ApiError ? e.status : 503); }).finally(() => { if (active)
            setLoading(false); clearTimeout(timeout); });
        return () => { active = false; c.abort(); clearTimeout(timeout); };
    }, [route, reload]);
    // Recheck identity without replacing the retained editor or its original base version.
    useEffect(() => {
        if (!route.vessel || loading || error || !editing)
            return;
        const c = new AbortController(), epoch = authorityGeneration;
        const refresh = async () => {
            if (locks.current.busy || !editorOwner.current)
                return;
            const generation = ++authorityGeneration.current, expected = editorOwner.current;
            markAuthority(false);
            try {
                if (!navigator.onLine)
                    return;
                const signal = AbortSignal.any([c.signal, AbortSignal.timeout(10000)]);
                const s = await session(signal);
                if (!s.authenticated || !s.canRead || `${s.tenantId}/${s.actorId}` !== expected)
                    throw new ApiError(403);
                const v = await tugApi.context(route.vessel, signal, s.tenantId ?? undefined);
                if (!c.signal.aborted && generation === authorityGeneration.current) {
                    setUser(s);
                    setCsrf(s.csrfToken);
                    context(v);
                    markAuthority(true);
                }
            }
            catch { /* Retain the original editor and command, but withdraw all private projections. */ }
        };
        const timer = window.setInterval(() => { void refresh(); }, 30000);
        if (authorityRetry)
            void refresh();
        window.addEventListener('focus', refresh);
        window.addEventListener('online', refresh);
        window.addEventListener('offline', refresh);
        return () => { c.abort(); epoch.current++; window.clearInterval(timer); window.removeEventListener('focus', refresh); window.removeEventListener('online', refresh); window.removeEventListener('offline', refresh); };
    }, [route.vessel, loading, error, editing, authorityRetry]);
    const change = (key: keyof TugInputs, value: string | number | null) => { if (locks.current.busy || locks.current.attempt || !authorityReady.current || conflict)
        return; setInputs(x => ({ ...x, [key]: value })); markDirty(true); setNotice(''); setFieldErrors({}); };
    const save = async () => {
        if (locks.current.busy || !ctx?.canWrite || !authorityReady.current || conflict || !editorOwner.current || locks.current.planning || !navigator.onLine)
            return;
        const next = attempt ?? { key: crypto.randomUUID(), body: { clientId: record?.id ?? crypto.randomUUID(), baseVersion: record?.version ?? null, inputs: structuredClone(inputs) }, update: !!record };
        const expectedOwner = editorOwner.current, generation = authorityGeneration.current;
        markAttempt(next);
        locks.current.busy = true;
        setBusy(true);
        setNotice('');
        const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000);
        writer.current = c;
        let sent = false, responseReceived = false;
        const checkIdentity = async () => {
            const s = await session(c.signal);
            if (!s.authenticated || !s.canRead || `${s.tenantId}/${s.actorId}` !== expectedOwner)
                throw new ApiError(403, 'identity_boundary_changed');
            const v = await tugApi.context(route.vessel, c.signal, s.tenantId ?? undefined);
            if (!v.canWrite || generation !== authorityGeneration.current || !active.current)
                throw new ApiError(403, 'write_scope_changed');
            return s.csrfToken;
        };
        try {
            const currentCsrf = await checkIdentity();
            sent = true;
            if (!next.update) pilotJourneyAttempt('TUG', 'TUG_JOB');
            const r = await tugApi.save(route.vessel, next, currentCsrf, c.signal);
            responseReceived = true;
            if (!next.update) pilotJourneyCompleted('TUG', 'TUG_JOB');
            // A successful HTTP response is shown only to the same currently authorized editor.
            await checkIdentity();
            if (!active.current)
                return;
            markUncertain(false);
            markAttempt(null);
            markDirty(false);
            setEditing(false);
            setRecord(r);
            setInputs(r.inputs);
            setNotice('saved');
            history.pushState(null, '', jobHref(r.id));
            setRoute(location());
        }
        catch (e) {
            if (!active.current)
                return;
            const rejected = e instanceof ApiError && [400, 401, 403, 404, 409].includes(e.status);
            // A later denial/validation response cannot erase a prior potentially committed attempt.
            markUncertain(uncertain.current || responseReceived || sent && !rejected);
            if (e instanceof ApiError && [401, 403, 404].includes(e.status))
                markAuthority(false);
            if (uncertain.current)
                setNotice('uncertain');
            else if (e instanceof ApiError && e.status === 400) {
                markAttempt(null);
                setFieldErrors(e.errors);
                // UAT3 B-11: the alert names the fields in words; the server code (validation_failed) is never shown.
                setNotice('invalid');
            }
            else if (e instanceof ApiError && e.status === 409 && !isVersionConflict(e.status, e.code)) {
                // UAT3 B-08: a business refusal keeps the editor open and says why; it is not a version conflict.
                markAttempt(null);
                setNotice('rule:' + e.code);
            }
            else if (e instanceof ApiError && e.status === 409) {
                setConflict(true);
                setNotice('conflict');
            }
            else
                setNotice('uncertain');
        }
        finally {
            clearTimeout(timeout);
            if (writer.current === c)
                writer.current = null;
            locks.current.busy = false;
            if (active.current)
                setBusy(false);
        }
    };
    // A refused or uncertain save takes the focus to its message; named fields are linked from it.
    const noticeBox = useRef<HTMLDivElement>(null), refusals = useFailureCount(Object.keys(fieldErrors).length > 0 ? fieldErrors : null);
    const fieldProblems = Object.entries(fieldErrors).map(([path, codes]) => ({ fieldId: tugRequestFieldId(path), label: tugRequestFieldLabel(path, lang) ?? presentationText('problem.validation', undefined, lang), message: Array.from(new Set(codes.map(code => fieldCodeMessage(code, lang)))).join(' ') }));
    useEffect(() => { if (notice && notice !== 'saved' && !(notice === 'invalid' && refusals)) noticeBox.current?.focus(); }, [notice, refusals]);
    const formOpen = ctx?.canWrite && editing, jobList = route.screen === 'tug-job-board' && !route.board;
    const pageTitle = route.screen === 'tug-job-board' ? t.board : route.screen === 'tug-job-intake' ? t.intake : route.screen === 'tug-job-detail' ? t.detail : t.title;
    return <TugNamesProvider vessel={authorityAvailable ? route.vessel : ''} language={lang}><div className="product-shell enterprise-shell tug-workspace">
    <EnterpriseChrome session={!route.vessel || authorityAvailable ? user : null} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={(href, committed) => guard(() => { committed?.(); navigateTo(href); })} title={pageTitle} mainId="tug-main"/>
    <main id="tug-main" tabIndex={-1}><ListHeader language={lang} title={pageTitle} description={<>{localizedText(lang, "pairs.m_7650a9d70b658ff3")} {t.boundary} {tugFleetCopy(lang).entered}</>} note={jobList || route.board ? 'tug' : undefined} onRefresh={jobList ? () => guard(() => setReload(n => n + 1)) : undefined} refreshDisabled={loading || offline}
        actions={<>{!loading && !error && route.vessel && authorityAvailable && route.screen === 'tug-job-board' && <div className="tug-board-view-toggle" role="group" aria-label={cardsCopy[lang].viewLabel}>
          <button type="button" aria-pressed={!route.board} onClick={() => move(href('tug-job-board'))}>{cardsCopy[lang].viewList}</button>
          <button type="button" aria-pressed={route.board} onClick={() => move(tugBoardHref(route.vessel, { q: '', priority: '', offset: 0 }))}>{t.board}</button></div>}
          {!loading && !error && ctx?.canWrite && (route.screen === 'tug-command' || route.board) && <Button onClick={() => move(href('tug-job-intake'))}><Plus />{localizedText(lang, "pairs.m_8e8286012600f519")}</Button>}</>}
        context={!jobList && !route.board ? <AboutNote language={lang}><p>{t.boundary}</p></AboutNote> : route.vessel && jobList && <Button type="button" variant="link" onClick={() => guard(() => navigateTo('/app/tug-job-board'))}>{operationCopy(lang).backToAll}</Button>}/>
      {offline && <p role="alert">{t.offline}</p>}
      {loading && <p role="status">{t.loading}</p>}{error > 0 && <div role="alert"><p>{[401, 403, 404].includes(error) ? t.denied : t.unavailable}</p><button onClick={() => guard(() => setReload(n => n + 1))}>{t.retry}</button></div>}
      {/* OP-05: without a tug the command page lists the tugs, the job pages the jobs of every tug in scope. */}
      {!loading && !error && !route.vessel && route.screen === 'tug-command' && <TugVesselGrid id="tug-command-tugs" language={lang} onOpen={v => move(`/app/tug-command?vessel=${v}`)}/>}
      {!loading && !error && (!route.vessel && route.screen !== 'tug-command' || route.vessel && authorityAvailable && route.screen === 'tug-job-board' && !route.board) && <TugJobGrid key={`${route.vessel}:${reload}`} id="tug-jobs" language={lang} vessel={route.vessel || undefined}
        onVessel={route.vessel ? undefined : v => move(`/app/tug-job-board?vessel=${v}`)} onOpen={r => openJob(r)} onNew={v => move(withRecordState(`/app/tug-job-intake?vessel=${v}`, { list: listStateNow(route.vessel || null) }))}
        extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => openJob(r, 'edit') },
          { key: 'cancel', kind: 'delete', selection: 'one', label: tugLifecycleCopy(lang).cancel, hidden: r => !r.canCancel, run: ([r]) => openJob(r, 'remove') }]}/>}
      {!loading && !error && route.vessel && !authorityAvailable && <div role="alert"><p>{localizedText(lang, "pairs.m_485e91b0c4a27e9f")}</p><Button variant="outline" disabled={busy || offline} onClick={() => retryAuthority(n => n + 1)}>{localizedText(lang, "pairs.m_7c6221de9ba4a937")}</Button></div>}
      {!loading && !error && authorityAvailable && ctx && !jobList && <><p>{t.context}: <strong>{ctx.vessel.code} · {presentTitle(ctx.vessel.name)}</strong> · {ctx.mode}</p>
        <nav aria-label={t.title}>{(['tug-command', 'tug-job-board', ...(ctx.canWrite ? ['tug-job-intake'] : [])] as const).map((s, i) => <a key={s} aria-current={route.screen === s ? 'page' : undefined} href={href(s)} onClick={e => { e.preventDefault(); move(href(s)); }}>{[t.context, t.board, t.intake][i]} </a>)}</nav>
        {route.screen === 'tug-command' && <><TugProfileContext context={ctx} language={lang} offline={offline}/><TugFactsPanel vessel={route.vessel} language={lang}/></>}
        {notice && <div role="alert" ref={noticeBox} tabIndex={-1} data-notice={notice.startsWith('rule:') ? 'rule' : notice}><p>{notice === 'saved' ? t.saved : notice === 'uncertain' ? t.uncertain : notice === 'conflict' ? t.conflict
            : notice.startsWith('rule:') ? businessProblemMessage(notice.slice(5), lang) : presentationText('problem.validation', undefined, lang)}</p>
          {notice === 'invalid' && <FormErrorSummary title={presentationText('problem.fieldsTitle', undefined, lang)} errors={fieldProblems} attempt={refusals}/>}</div>}
        {route.board && <TugBoardView board={board} priorities={ctx.priorities} filter={{ q: route.q, priority: route.priority, offset: route.offset, state: route.state, window: route.window }} language={lang} offline={offline} onFilter={filter => move(tugBoardHref(route.vessel, filter))} onNavigate={move} onRefresh={() => guard(() => setReload(n => n + 1))}/>}
        {(route.screen === 'tug-job-detail' || route.screen === 'tug-job-intake') && <EntityBackLink href={vesselListHref('/app/tug-job-board', route.vessel, route.list)} label={presentationText('address.backToList', undefined, lang)} go={move}/>}
        {route.screen === 'tug-job-detail' && record && <TugRequestSummary record={record} language={lang} editing={editing} onEdit={ctx.canWrite && record.state === 'Draft' && !lifecyclePending ? () => move(jobHref(record.id, 'edit')) : undefined}/>}
        {route.screen === 'tug-job-detail' && record && !editing && <TugJobLifecycle unsaved={planningDirty} cancelling={route.mode === 'remove'} key={`lifecycle/${user?.tenantId}/${user?.actorId}/${record.id}/${route.mode === 'remove'}`} record={record} vessel={route.vessel} canWrite={ctx.canWrite} offline={offline} language={lang}
          owner={user ? `${user.tenantId}/${user.actorId}` : null} onChanged={r => { setRecord(r); setInputs(r.inputs); }} onReload={() => guard(() => setReload(n => n + 1))} onPending={markLifecycle}/>}
        {route.screen === 'tug-job-detail' && record && record.state === 'Submitted' && <p><a href={`/app/tug-assignment?vessel=${route.vessel}&job=${record.id}`}>{readinessLink[lang].openFromJob}</a></p>}
        {route.screen === 'tug-job-detail' && record && !editing && !finalJobState(record.state) && <TugPlanningPanel key={`planning/${user?.tenantId}/${user?.actorId}/${record.id}`} id={record.id} vessel={route.vessel} requestVersion={record.version} csrf={csrf} language={lang} onDirty={markPlanning}/>}
        {route.screen === 'tug-job-detail' && record && !editing && record.state !== 'Draft' && <TugRecordPanel unsaved={planningDirty} vessel={route.vessel} job={record.id} version={record.version} language={lang} user={user} offline={offline} onChanged={refreshRecord}/>}
        {route.screen === 'tug-job-intake' && !ctx.canWrite && <p role="alert">{t.denied}</p>}
        {formOpen && <RecordForm columns label={t.intake} language={lang} newRecord={route.screen === 'tug-job-intake'}><form className="form-sheet" noValidate aria-busy={busy} onSubmit={e => { e.preventDefault(); void save(); }} aria-label={t.intake}>
          <TugRequestFields inputs={inputs} context={ctx} language={lang} disabled={busy || !!attempt || conflict} errors={fieldErrors} onChange={change}/>
          <RecordFormActions sticky label={localizedText(lang, "pairs.m_0d2019ef29952a82")} language={lang} problems={fieldProblems} note={dirty && patternText('unsaved', undefined, lang)}
            start={<Button type="button" variant="outline" disabled={busy} onClick={() => guard(() => { markDirty(false); markAttempt(null); markUncertain(false); if (route.screen === 'tug-job-intake') { navigateTo(vesselListHref('/app/tug-job-board', route.vessel, route.list)); return; } if (route.mode) { history.pushState(null, '', jobHref(route.id)); setRoute(location()); } setReload(n => n + 1); })}>{patternText('entity.cancel', undefined, lang)}</Button>}
            submit={<Button type="submit" disabled={busy || offline || conflict}>{busy ? (localizedText(lang, "pairs.m_5b598bccc6931d54")) : attempt ? t.retry : t.save}</Button>}/>
        </form></RecordForm>}
      </>}
      {pending && <DraftConfirmation language={lang} description={uncertainOutcome ? (localizedText(lang, "pairs.m_242a936491b2f803")) : undefined} onStay={() => setPending(null)} onDiscard={() => { const action = pending; setPending(null); markDirty(false); markAttempt(null); markUncertain(false); action(); }}/>}
    </main></div></TugNamesProvider>;
}
