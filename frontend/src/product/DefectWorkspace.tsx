import { localizedLabel, localizedText } from "../i18n/messages";
import { useAppLanguage, type Locale as AppLocale } from "../i18n";
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Button } from '../components/ui/button';
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns';
import { EnterpriseChrome } from './EnterpriseChrome';
import { DraftConfirmation } from './DraftConfirmation';
import { ApiError, session, vessel as readVessel, type Session, type Vessel } from './api';
import { isGuid } from './identifiers';
import { defectFieldInfo, emptyDefectFields, type DefectFields } from './defect-fields';
import { defectApi, defectInputErrors, defectStatesFact, freezeDefectCommand, type DefectAttempt, type DefectAssetContext, type DefectAssetPin, type DefectCapabilities, type DefectHistory, type DefectRecord } from './defect-api';
import { readDefectLocation, defectLocationPath, useDefectLocation, type DefectLocation } from './defect-location';
import { DefectFieldsForm, defectFieldError } from './DefectFieldsForm';
import { DefectLifecyclePanel, defectLifecycleCopy, defectStageHeading } from './DefectLifecyclePanel';
import { DefectAssetAside, DefectRecordFacts, DefectRecordHistory, DefectSourceSummary, DefectTemporalTimeline } from './DefectRecordView';
import { useRevalidationPending, useWorkspaceRevalidation } from './use-workspace-revalidation';
import { DowntimeSourceLaunch } from './DowntimeSourceLaunch';
import { unsavedState, useUnsavedChangesSource } from './unsaved-changes';
import { clearParkedCommand, parkCommand, readParkedCommand } from './command-outcome';
import { UncertainOutcomePanel } from './UncertainOutcomePanel';
import { operationCopy } from './OperationGrid';
import { ListHeader } from './ListHeader';
import { listStateNow } from './operation-record-route';
import { RecordHead } from './OperationRecordView';
import { useRecordCancellation } from './RecordCancellation';
import { DefectGrid } from './TechnicalRecordGrids';
import { RequestProblemNotice } from './RequestProblemNotice';
import { presentationText } from '../i18n/presentation';
import { RecordForm, RecordFormActions, patternText, useFailureCount, useSuccessToast } from '../components/patterns';
import { navigateTo } from './app-navigation';
import { PhotoDefectPanel, photoDefectCopy } from './PhotoDefectPanel';
import { businessProblemMessage, isVersionConflict } from './request-problem';
// U-07: a parked defect command is offered back only when it still has the exact frozen shape.
const isDefectAttempt = (value: unknown): value is DefectAttempt => !!value && typeof value === 'object' && ['owner', 'vessel', 'id', 'key', 'body'].every(key => typeof (value as Record<string, unknown>)[key] === 'string') &&
    Number.isInteger((value as Record<string, unknown>).expectedVersion) && isGuid((value as DefectAttempt).vessel) && isGuid((value as DefectAttempt).id);
const parkedScope = (vessel: string) => 'defect/' + vessel;
type Editor = {
    owner: string;
    id: string;
    fields: DefectFields;
    record: DefectRecord | null;
    asset: DefectAssetPin | null;
    dirty: boolean;
};
type Source = {
    scope: string;
    user?: Session;
    vessel?: Vessel;
    caps?: DefectCapabilities;
    record?: DefectRecord;
    history?: DefectHistory;
    assetContext?: DefectAssetContext;
    assetIssue?: 'stale' | 'unavailable';
    failed?: boolean;
};
const identity = (user?: Session) => user?.authenticated && user.canRead && isGuid(user.actorId) && isGuid(user.tenantId) ? user.tenantId + '/' + user.actorId : null;
const mutable = (record: DefectRecord): DefectFields => structuredClone(record.fields);
export function DefectWorkspace() {
    const [language, setLanguage] = useAppLanguage(), [pending, setPending] = useState<(() => void) | null>(null), [instance, setInstance] = useState(0);
    const dirty = useRef(false), saving = useRef(false);
    useUnsavedChangesSource(() => unsavedState(dirty.current, saving.current));
    const onDirty = useCallback((value: boolean) => { dirty.current = value; }, []), onSaving = useCallback((value: boolean) => { saving.current = value; }, []);
    const clear = () => { dirty.current = false; setInstance(n => n + 1); };
    const guard = (action: () => void) => { if (saving.current)
        return; if (dirty.current)
        setPending(() => action);
    else
        action(); };
    const { route, move } = useDefectLocation(guard, clear);
    const navigate = (href: string, committed?: () => void) => {
        if (href !== '/app' && !href.startsWith('/app/') || /[\\\p{Cc}]/u.test(href))
            return;
        const next = readDefectLocation(href);
        guard(() => { committed?.(); clear(); if (next.invalid)
            navigateTo(href);
        else
            move(next); });
    };
    const canonical = (id: string) => { dirty.current = false; saving.current = false; move({ vessel: route.vessel, id, offset: 0, grid: route.grid, all: route.all }, true); };
    useEffect(() => { const unload = (event: BeforeUnloadEvent) => { if (dirty.current || saving.current)
        event.preventDefault(); }; window.addEventListener('beforeunload', unload); return () => window.removeEventListener('beforeunload', unload); }, []);
    return <><DefectSurface key={route.vessel + '/' + instance} route={route} language={language} onLanguage={setLanguage} onNavigate={navigate} onCanonical={canonical} onDirty={onDirty} onSaving={onSaving}/>{pending && <DraftConfirmation language={language} onStay={() => setPending(null)} onDiscard={() => { const action = pending; setPending(null); clear(); action(); }}/>}</>;
}
function DefectSurface({ route, language, onLanguage, onNavigate, onCanonical, onDirty, onSaving }: {
    route: DefectLocation;
    language: AppLocale;
    onLanguage: (value: AppLocale) => void;
    onNavigate: (href: string, committed?: () => void) => void;
    onCanonical: (id: string) => void;
    onDirty: (value: boolean) => void;
    onSaving: (value: boolean) => void;
}) {
    const en = language === 'en', epoch = useWorkspaceRevalidation(), [attempt, retry] = useState(0), [historyOffset, setHistoryOffset] = useState(0);
    const [draftId] = useState(() => crypto.randomUUID()), [resumed, setResumed] = useState(false), [edited, setEdited] = useState(false);
    const [source, setSource] = useState<Source | null>(null), [editor, setEditor] = useState<Editor | null>(null), [frozen, setFrozen] = useState<DefectAttempt | null>(null);
    // RAD-007-S2: the photo defect draft panel of the selected vessel, opened on request (nothing is read until then).
    const [photoOpen, setPhotoOpen] = useState(false), [photoTick, setPhotoTick] = useState(0);
    const [lifecycle, setLifecycle] = useState<{ defect: string; stage: string | null } | null>(null);
    const onLifecycleStage = useCallback((defect: string, stage: string | null) => setLifecycle(previous => previous?.defect === defect && previous.stage === stage ? previous : { defect, stage }), []);
    const toast = useSuccessToast(language);
    const [busy, setBusy] = useState(false), [failure, setFailure] = useState<ApiError | null>(null), [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({}), [receipt, setReceipt] = useState<{
        owner: string;
        value: DefectRecord;
    } | null>(null);
    const mounted = useRef(false), running = useRef(false), writer = useRef<AbortController | null>(null), committed = useRef({ owner: null as string | null, scope: '' });
    const online = navigator.onLine, visible = document.visibilityState !== 'hidden', scope = defectLocationPath(route) + '/' + attempt + '/' + historyOffset;
    // DESIGN-02: a revalidation keeps the list on screen; an open or retained editor is withheld until the identity is read again.
    const pending = useRevalidationPending(source, epoch);
    const current = source?.scope === scope && (!pending || !editor && !frozen) && online && visible ? source : null, user = current?.user, owner = identity(user);
    const title = (localizedText(en, "pairs.m_12ecbc7ff21b0959")), sameOwner = !editor || editor.owner === owner, sameAttempt = !frozen || frozen.owner === owner;
    const sourceChanged = !!editor?.record && !!current?.record && (editor.record.version !== current.record.version || editor.record.revision !== current.record.revision);
    const conflict = !frozen && (failure?.status === 409 && isVersionConflict(failure.status, failure.code) || sourceChanged), denied = !!failure && [401, 403, 404].includes(failure.status);
    const assetBlocked = !!editor && !editor.record && !!route.asset && (!editor.asset || !current?.assetContext || current.assetContext.pin.version !== editor.asset.version || current.assetContext.pin.hash !== editor.asset.hash);
    const closed = !!editor?.record && lifecycle?.defect === editor.record.id && lifecycle.stage === 'CLOSED';
    const headEditable = !editor?.record || editor.record.currentRevision && editor.record.canEdit && !closed;
    const editable = !!owner && sameOwner && sameAttempt && !!current?.caps?.canWrite && headEditable && !busy && !frozen && !conflict && !denied;
    const base = defectLocationPath({ vessel: route.all ? null : route.vessel, id: null, offset: 0, grid: route.grid });
    // UX-OPS-GRID: the address opens the record to read; its form opens with Edit, its cancel form with Cancel.
    const reading = !!route.id && !route.edit && !!editor?.record && !editor.dirty && !frozen;
    const opened = (vessel: string, rest: Partial<DefectLocation>) => onNavigate(defectLocationPath({ vessel, id: null, offset: 0, ...rest, ...listStateNow(route.vessel) }));
    const cancelDone = useCallback(() => retry(n => n + 1), []);
    const cancel = useRecordCancellation({ vessel: reading ? route.vessel : null, module: 'defects', id: route.id, version: editor?.record?.version, language, open: !!route.remove, onDone: cancelDone,
        show: () => onNavigate(defectLocationPath({ ...route, edit: false, remove: true })) });
    // T34: an opened defect names its current lifecycle stage in the page heading, as the server returned it.
    const stage = editor?.record && lifecycle?.defect === editor.record.id && lifecycle.stage ? lifecycle.stage : null;
    const heading = stage ? title + ' · ' + defectStageHeading(language, stage) : title;
    useLayoutEffect(() => { committed.current = { owner, scope }; if (!online || !visible)
        writer.current?.abort(); }, [owner, scope, online, visible]);
    useEffect(() => { mounted.current = true; return () => { mounted.current = false; writer.current?.abort(); }; }, []);
    useEffect(() => { document.title = 'POSEIDON · ' + title; }, [language, title]);
    useEffect(() => {
        if (!online || !visible || route.invalid)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        async function load() {
            const user = await session(c.signal), original = identity(user);
            if (!original)
                throw new ApiError(403);
            const ensureOwner = async () => { if (identity(await session(c.signal)) !== original)
                throw new ApiError(403, 'identity_changed'); };
            if (!route.vessel) {
                // UX-OPS-GRID: the grid of every vessel reads its own rows.
                if (active)
                    setSource({ scope, user });
                return;
            }
            const [caps, vessel] = await Promise.all([defectApi.capabilities(route.vessel, c.signal), readVessel(route.vessel, c.signal)]);
            if (!caps.canRead || vessel.id !== route.vessel)
                throw new ApiError(403);
            async function context(pin: {
                id: string;
                revision: number;
            }, expected?: DefectAssetPin): Promise<{
                assetContext?: DefectAssetContext;
                assetIssue?: 'stale' | 'unavailable';
            }> {
                try {
                    return { assetContext: await defectApi.assetContext(vessel.id, pin.id, pin.revision, c.signal, expected) };
                }
                catch (error) {
                    if (error instanceof ApiError && [401, 403].includes(error.status))
                        throw error;
                    return { assetIssue: error instanceof ApiError && error.status === 409 ? 'stale' : 'unavailable' };
                }
            }
            if (route.id) {
                const [record, history] = await Promise.all([defectApi.read(route.vessel, route.id, c.signal), defectApi.history(route.vessel, route.id, historyOffset, c.signal)]);
                const asset = record.asset ? await context(record.asset, record.asset) : {};
                await ensureOwner();
                if (active) {
                    setSource({ scope, user, vessel, caps, record, history, ...asset });
                    setEditor(previous => !previous ? { owner: original, id: record.id, fields: mutable(record), record, asset: record.asset, dirty: false } : previous.owner === original && previous.id === record.id && !previous.dirty && previous.record && !previous.record.currentRevision ? { ...previous, record, fields: mutable(record), asset: record.asset } : previous);
                }
            }
            else if (route.asset) {
                const asset = await context(route.asset);
                await ensureOwner();
                if (active) {
                    setSource({ scope, user, vessel, caps, ...asset });
                    if (caps.canWrite)
                        setEditor(previous => previous ?? { owner: original, id: draftId, fields: emptyDefectFields(), record: null, asset: asset.assetContext?.pin ?? null, dirty: false });
                }
            }
            else {
                await ensureOwner();
                if (active) {
                    setSource({ scope, user, vessel, caps });
                    if (route.create && caps.canWrite)
                        setEditor(previous => previous ?? { owner: original, id: draftId, fields: emptyDefectFields(), record: null, asset: null, dirty: false });
                }
            }
            if (active)
                setFailure(previous => previous && [401, 403, 404].includes(previous.status) ? null : previous);
        }
        load().catch(() => { if (active)
            setSource({ scope, failed: true }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [route, scope, epoch, route.vessel, historyOffset, online, visible, draftId]);
    // U-07: a save with an unknown result that the user left is offered again on return: same fields, same record id and Idempotency-Key.
    const parked = route.vessel && owner && current?.caps?.canWrite && !editor && !frozen ? readParkedCommand(parkedScope(route.vessel), owner, isDefectAttempt) : null;
    const checkAfterResume = useRef(false);
    const resumeParked = (check: boolean) => {
        if (!parked || !owner || parked.vessel !== route.vessel)
            return;
        try {
            const body = JSON.parse(parked.body) as { fields?: DefectFields; asset?: DefectAssetPin | null };
            if (!body.fields)
                throw new Error('invalid_parked_command');
            checkAfterResume.current = check;
            setEditor({ owner, id: parked.id, fields: body.fields, record: null, asset: body.asset ?? null, dirty: true });
            setFrozen(parked);
            setResumed(true);
            onDirty(true);
        }
        catch {
            clearParkedCommand(parkedScope(parked.vessel));
            retry(n => n + 1);
        }
    };
    useEffect(() => { if (frozen && editor && checkAfterResume.current) {
        checkAfterResume.current = false;
        void save();
    } });
    const change = (fields: DefectFields) => { if (!editable || !editor)
        return; setEditor({ ...editor, fields, dirty: true }); onDirty(true); setFieldErrors({}); setFailure(null); setReceipt(null); };
    async function save() {
        if (!editor || !route.vessel || !owner || !sameOwner || !sameAttempt || !current?.caps?.canWrite || running.current || busy || denied || conflict || !frozen && (!editable || assetBlocked))
            return;
        let command: DefectAttempt;
        try {
            if (frozen)
                command = frozen;
            else {
                const errors = defectInputErrors(editor.fields);
                if (Object.keys(errors).length) {
                    setFieldErrors(errors);
                    setFailure(new ApiError(400, 'invalid_draft_input', errors));
                    return;
                }
                // PO6-A: a draft may stay incomplete, but a save that states nothing is not a defect declaration (server: 422).
                if (!defectStatesFact(editor.fields, editor.asset)) {
                    setFieldErrors({});
                    setFailure(new ApiError(422, 'defect_identity_missing'));
                    return;
                }
                command = freezeDefectCommand(route.vessel, editor.id, owner, editor.fields, editor.record, editor.asset);
            }
        }
        catch (error) {
            setFailure(error instanceof ApiError ? error : new ApiError(400));
            return;
        }
        const wasUnknown = !!frozen, originalScope = scope;
        setEdited(false);
        running.current = true;
        setBusy(true);
        onSaving(true);
        setFrozen(command);
        setFailure(null);
        setReceipt(null);
        const c = new AbortController();
        writer.current = c;
        const timer = setTimeout(() => c.abort(), 20000);
        let sent = false, receiptReceived = false, confirmed = false, uncertain = wasUnknown;
        try {
            const fresh = await session(c.signal);
            if (identity(fresh) !== command.owner)
                throw new ApiError(403, 'identity_changed');
            sent = true;
            const outcome = await defectApi.save(command, fresh.csrfToken, c.signal);
            receiptReceived = true;
            if (identity(await session(c.signal)) !== command.owner)
                throw new ApiError(403, 'identity_changed');
            if (!mounted.current || committed.current.scope !== originalScope || committed.current.owner !== command.owner) {
                uncertain = true;
                return;
            }
            confirmed = true;
            uncertain = false;
            clearParkedCommand(parkedScope(command.vessel));
            setResumed(false);
            setFrozen(null);
            onDirty(false);
            setReceipt({ owner: command.owner, value: outcome });
            // T34: a confirmed save says so in a toast; the receipt line below keeps the revision for the record.
            toast.show(defectLifecycleCopy[language].declarationSaved.replaceAll('{{revision}}', String(outcome.revision)));
            setEditor({ ...editor, record: outcome, fields: mutable(outcome), asset: outcome.asset, dirty: false });
            // Persist the confirmed resource identity before optional readback. A
            // failed current GET must never reopen as a different new draft UUID.
            // The canonical source loader alone establishes fresh current/edit rights.
            onCanonical(outcome.id);
            retry(n => n + 1);
        }
        catch (error) {
            if (!mounted.current)
                return;
            const problem = error instanceof ApiError ? error : new ApiError(0);
            uncertain = !confirmed && (wasUnknown || receiptReceived || sent && (problem.status === 0 || problem.status >= 500));
            setFrozen(uncertain ? command : null);
            setFailure(problem);
            if ([401, 403, 404].includes(problem.status)) {
                setSource({ scope, failed: true });
                retry(n => n + 1);
            }
        }
        finally {
            clearTimeout(timer);
            writer.current = null;
            running.current = false;
            if (mounted.current) {
                setBusy(false);
                if (uncertain) {
                    setFrozen(command);
                    setFailure(new ApiError(0, 'outcome_unknown'));
                    // U-07: parked, not locked. Navigation stays open; the same command can be checked later from this tab.
                    parkCommand(parkedScope(command.vessel), command.owner, command);
                }
                onSaving(false);
            }
        }
    }
    // Leaving the form shows the record; leaving a new one goes back to the list.
    const readCurrent = () => onNavigate(editor?.record || route.id ? defectLocationPath({ vessel: route.vessel, id: editor?.record?.id ?? route.id, offset: 0, grid: route.grid, all: route.all }) : base);
    // U-07: leaving keeps the parked command and the draft; no discard prompt because nothing is lost.
    const leave = () => { if (frozen)
        parkCommand(parkedScope(frozen.vessel), frozen.owner, frozen); onDirty(false); onNavigate(base); };
    // U-07: stop checking and edit. The record id is kept, so a later save cannot create a second record.
    const editAgain = () => { if (!frozen)
        return; clearParkedCommand(parkedScope(frozen.vessel)); setFrozen(null); setFailure(null); setResumed(false); setEdited(true); };
    // U-14: a 409 keeps the draft; the latest server record becomes the base and the draft's fields are applied on top.
    const reloadLatest = async () => {
        if (!editor?.record || !route.vessel)
            return;
        try {
            const latest = await defectApi.read(route.vessel, editor.record.id, new AbortController().signal);
            setEditor({ ...editor, record: latest, dirty: true });
            setFailure(null);
            retry(n => n + 1);
        }
        catch (error) {
            setFailure(error instanceof ApiError ? error : new ApiError(0));
        }
    };
    const savedRecord = editor?.record;
    // Every field that a save named, with its link; the summary takes the focus after each failed save.
    const failures = useFailureCount(failure), namedErrors = { ...failure?.errors, ...fieldErrors };
    const fieldProblems = frozen ? [] : defectFieldInfo().filter(info => (namedErrors[info.key] ?? namedErrors['fields.' + info.key])?.length).map(info => ({ fieldId: 'defect-form-' + info.key, label: localizedLabel(info, en), message: defectFieldError(language) }));
    const snapshot = savedRecord && (current?.record?.version === savedRecord.version ? current.record : current?.history?.items.find(record => record.version === savedRecord.version) ?? savedRecord);
    const assetContext = current?.assetContext && (!editor?.asset || current.assetContext.pin.id === editor.asset.id && current.assetContext.pin.revision === editor.asset.revision && current.assetContext.pin.version === editor.asset.version && current.assetContext.pin.hash === editor.asset.hash) ? current.assetContext : undefined;
    const grid = <DefectGrid key={`${route.vessel}:${attempt}:${photoTick}`} onVessel={id => onNavigate(defectLocationPath({ vessel: id, id: null, offset: 0 }))} vessel={route.vessel} label={title} language={language} canNew={!!owner && (!route.vessel || !!current?.caps?.canWrite)}
        open={(vessel, record, mode) => opened(vessel, record === 'new' ? { create: true } : { id: record, edit: mode === 'edit', remove: mode === 'remove' })}/>;
    const listing = !route.invalid && !route.id && !route.create && !route.asset;
    return <div className="product-shell enterprise-shell defect-workspace">
    <EnterpriseChrome session={user ?? null} vessel={route.vessel} language={language} onLanguageChange={onLanguage} onNavigate={onNavigate} title={title} mainId="defect-main"/>
    <main id="defect-main" tabIndex={-1}>
      {toast.node}
      {listing ? <ListHeader language={language} title={heading} description={localizedText(en, "pairs.m_84ca8f84148764ed")} context={route.vessel ? <>{current?.vessel && <strong>{current.vessel.code} · {current.vessel.name}</strong>}<Button variant="link" onClick={() => onNavigate(defectLocationPath({ vessel: null, id: null, offset: 0 }))}>{operationCopy(language).backToAll}</Button></> : undefined} onRefresh={() => retry(n => n + 1)} refreshDisabled={!online}/>
        : <EnterprisePageHeader eyebrow={localizedText(en, "pairs.m_b8558d2f2b0907ac")} title={heading} description={current?.vessel ? current.vessel.code + ' · ' + current.vessel.name : (localizedText(en, "pairs.m_84ca8f84148764ed"))} actionsLabel={localizedText(en, "pairs.m_18eedcbac7ec94d9")} actions={reading ? undefined : editor ? <Button variant="outline" disabled={busy} onClick={() => frozen ? leave() : onNavigate(base)}>{presentationText('address.backToList', undefined, language)}</Button> : undefined}/>}
      {route.invalid ? <p role="alert">{localizedText(en, "pairs.m_19a491edb1a111a0")}</p>
            : !online || !visible ? <p role="status">{localizedText(en, "pairs.m_6a398444bbca90b9")}</p>
                : !current ? <p role="status">{localizedText(en, "pairs.m_d55645954836eb66")}</p>
                    : current.failed ? <div role="alert"><p>{localizedText(en, "pairs.m_9cb56bde8a79b479")}</p><Button variant="outline" onClick={() => retry(n => n + 1)}>{localizedText(en, "pairs.m_542619365a11df9d")}</Button></div>
                        : !route.vessel ? grid
                            : !sameOwner || !sameAttempt ? <p role="alert">{localizedText(en, "pairs.m_1110a2b47b9eb7dd")}</p>
                                : editor && current.caps ? <section aria-label={localizedText(en, "pairs.m_3edd5aa85a8ec320")}>
          {receipt && receipt.owner === owner && <p role="status">{localizedText(en, "pairs.m_f363e66e4c4a45e2")}{receipt.value.revision}{localizedText(en, "pairs.m_01575d702e2b5209")}</p>}
          {reading && snapshot ? <>
          <RecordHead language={language} nav={{ back: base, go: onNavigate }} title={<bdi>{snapshot.fields.defect_no.value ?? title} · r{snapshot.revision}</bdi>} remove={cancel.remove}
            edit={current.caps.canWrite && headEditable && !cancel.cancelled && !conflict && !denied ? () => onNavigate(defectLocationPath({ ...route, remove: false, edit: true })) : null}/>
          {cancel.node}{conflict && <p role="alert">{localizedText(en, "pairs.m_142c8c9f3d69e323")}</p>}
          {snapshot && <DefectSourceSummary value={sourceChanged ? { ...snapshot, currentRevision: false, canEdit: false } : snapshot} language={language} beside/>}
              {(editor.asset || route.asset) && <DefectAssetAside value={assetContext} retained={editor.asset} issue={current.assetIssue ?? (editor.asset && current.assetContext && !assetContext ? 'stale' : undefined)} language={language} onNavigate={onNavigate}/>}
          <DefectRecordFacts value={snapshot} language={language}/></> :
          <RecordForm columns errors={failure && failure.code !== 'invalid_draft_input' ? undefined : fieldProblems} errorAttempt={failures} label={localizedText(en, "pairs.m_f64db53251a3d18c")} language={language} status={frozen ? { text: patternText('unsaved', undefined, language), tone: 'unknown' } : editor.dirty ? { text: patternText('unsaved', undefined, language), tone: 'warning' }
            : editor.record ? { text: <>{patternText('savedAt', undefined, language)} · r{editor.record.revision}</>, tone: 'success' } : { text: patternText('notSaved', undefined, language), tone: 'unknown' }}
            aside={(snapshot || editor.asset || route.asset) ? <>{snapshot && <DefectSourceSummary value={sourceChanged ? { ...snapshot, currentRevision: false, canEdit: false } : snapshot} language={language}/>}
              {(editor.asset || route.asset) && <DefectAssetAside value={assetContext} retained={editor.asset} issue={current.assetIssue ?? (editor.asset && current.assetContext && !assetContext ? 'stale' : undefined)} language={language} onNavigate={onNavigate}/>}</> : undefined}>
          {assetBlocked && !frozen && <div role="alert"><p>{localizedText(en, "pairs.m_fa066fdde72f3a3a")}</p>{current.assetContext && <Button variant="outline" onClick={() => { if (editable && current.assetContext) {
                                    setEditor({ ...editor, asset: current.assetContext.pin, dirty: true });
                                    onDirty(true);
                                } }}>{localizedText(en, "pairs.m_594b0e2650ebdc6b")}</Button>}<Button variant="outline" onClick={() => onNavigate(base)}>{localizedText(en, "pairs.m_7c544ca3804a76d8")}</Button></div>}
          {frozen ? <UncertainOutcomePanel busy={busy} parked={resumed} language={language} onCheck={() => void save()} onEdit={editAgain} onLeave={leave}/>
            : sourceChanged && !failure ? <p role="alert">{localizedText(en, "pairs.m_142c8c9f3d69e323")}</p>
            : failure?.code === 'defect_identity_missing' ? <p role="alert" data-testid="defect-identity-missing">{businessProblemMessage(failure.code, language)}</p>
            : failure && failure.code !== 'invalid_draft_input' ? <RequestProblemNotice error={failure} language={language} attempt={failures} fieldId={path => 'defect-form-' + path.replace(/^fields\./, '')} fieldLabel={path => { const info = defectFieldInfo().find(f => path === f.key || path === 'fields.' + f.key); return info && localizedLabel(info, en); }} onRetry={failure.status === 409 ? undefined : () => void save()} onReloadLatest={editor.record ? () => void reloadLatest() : undefined}/>
            : failure && <p role="alert">{presentationText('problem.validation', undefined, language)}</p>}
          {edited && !frozen && <p role="status">{presentationText('outcome.edited', undefined, language)}</p>}
          {closed ? <p role="note" data-state="closed">{localizedText(en, "pairs.m_f15859b65bdb4cde")}</p> : !editable && !frozen && <p>{localizedText(en, "pairs.m_4fe3ab054e101b0d")}</p>}
          <form noValidate className="form-sheet" aria-label={localizedText(en, "pairs.m_f64db53251a3d18c")} aria-busy={busy} onSubmit={event => { event.preventDefault(); void save(); }}>
            <DefectFieldsForm idPrefix="defect-form" fields={editor.fields} schema={current.caps.schema} language={language} disabled={!editable} errors={namedErrors} onChange={change}/>
            <RecordFormActions sticky label={localizedText(en, "pairs.m_e8d34212e8c5cddc")} start={<Button variant="outline" disabled={busy || !!frozen} onClick={readCurrent}>{localizedText(en, "pairs.m_dad8ecb8343080c2")}</Button>} submit={current.caps.canWrite && <Button type="submit" disabled={busy || denied || conflict || !frozen && (!editable || assetBlocked)}>{frozen ? (localizedText(en, "pairs.m_f52ba103834d2858")) : busy ? (localizedText(en, "pairs.m_5b598bccc6931d54")) : (localizedText(en, "pairs.m_7e0cdba2e467dbec"))}</Button>}/>
          </form>
          </RecordForm>}
          {user && !cancel.cancelled && editor.record?.currentRevision && !editor.dirty && !sourceChanged && <DowntimeSourceLaunch session={user} vessel={route.vessel!} kind="Defect" sourceId={editor.record.id} revision={editor.record.revision} language={language} disabled={busy || !!frozen || !sameOwner || !sameAttempt} onNavigate={href => onNavigate(href)}/>}
          {editor.record && <EnterpriseActions align="start" aria-label={localizedText(en, "pairs.m_bdd59ff85a0d5483")}><Button variant="outline" disabled={busy || !!frozen} onClick={readCurrent}>{localizedText(en, "pairs.m_1a67815de6333b5c")}</Button></EnterpriseActions>}
          {snapshot ? <DefectTemporalTimeline value={snapshot} language={language} dirty={editor.dirty}/> : <p className="defect-hint">{localizedText(en, "pairs.m_b962307455b94e1f")}</p>}
          {editor.record && route.vessel && !cancel.cancelled && user?.csrfToken && <DefectLifecyclePanel vessel={route.vessel} defect={editor.record.id} defectRevision={editor.record.revision} csrf={user.csrfToken} language={language} unsaved={editor.dirty} onStage={onLifecycleStage}/>}
          {current.history && <DefectRecordHistory value={current.history} offset={historyOffset} disabled={busy || !!frozen || editor.dirty} language={language} onOffset={setHistoryOffset}/>}
        </section>
                                    : current.caps && !route.asset && !route.create ? <>{parked && <UncertainOutcomePanel busy={busy} parked language={language} onCheck={() => resumeParked(true)} onEdit={() => resumeParked(false)}/>}
                                        <EnterpriseActions align="start" aria-label={photoDefectCopy[language].title}><Button type="button" variant="outline" aria-expanded={photoOpen} aria-controls="defect-photo-panel" onClick={() => setPhotoOpen(open => !open)}>{photoDefectCopy[language].title}</Button></EnterpriseActions>
                                        {photoOpen && <div id="defect-photo-panel"><PhotoDefectPanel vessel={route.vessel} language={language} onChanged={() => setPhotoTick(n => n + 1)} onOpenDefect={href => onNavigate(href)} onClose={() => setPhotoOpen(false)}/></div>}
                                        {grid}</>
                                        : <p role="alert">{localizedText(en, "pairs.m_0f163a15832b452a")}</p>}
    </main>
  </div>;
}
