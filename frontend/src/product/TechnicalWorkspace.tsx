import { localizedLabel } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import { useAppLanguage, type Locale } from "../i18n";
import { EnterpriseChrome } from './EnterpriseChrome';
import { MaintenanceObservations } from './MaintenanceObservations';
import { DefectEquipmentLaunch } from './DefectEquipmentLaunch';
import { screensCopy } from './technical-screens-view';
import { WorkOrderPlanLaunch } from './WorkOrderPlanLaunch';
import { ReadinessChangePanel } from './ReadinessChangePanel';
import { MeasurementPointsPanel, PostponementPanel, pmsCopy } from './PmsPanels';
import { dueReason, dueState } from './maintenance-copy';
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { ApiError, session } from './api';
import type { Session } from './directory-contract';
import { EquipmentHierarchyTree } from './EquipmentHierarchyTree';
import { EquipmentLifecyclePanel } from './EquipmentLifecyclePanel';
import { localizedCopy } from '../i18n/messages';
import { assetFields, planFields } from './technical-fields';
import { AssetDetailsList, TechnicalOverview, TechnicalEmptyDetail, EquipmentSummary, MaintenancePlanSummary } from './TechnicalReadViews';
import { Button } from '../components/ui/button';
import { Plus } from 'lucide-react';
import { patternText, RecordForm, RecordFormActions, SegmentedControl, type FieldSize } from '../components/patterns';
import { FormField, SaveNotice } from './FormField';
import { copyOf, Grid, name } from './technical-screens-view';
import { equipmentColumns, equipmentRow, equipmentSteps, planColumns, planRow, planSteps } from './TechnicalAssetGrids';
import { listStateNow, pathListHref, pathRecordHref, pathRecordKey, readPathRecord, type ListState } from './operation-record-route';
import { EntityBackLink } from './EntityWorkspace';
import { presentationText } from '../i18n/presentation';
import * as api from './technical-api';
import { detailsCopy, ownerRoleName, type AssetDetails } from './technical-details';
import { linkRefusal } from './RecordReferences';
import { AssetDetailsFields, assetLinkLabel } from './TechnicalDetailFields';
import './technical-workspace.css';
import { EnterpriseActions, EnterpriseFormGrid } from './EnterprisePatterns';
import { ListHeader } from './ListHeader';
import { operationCopy } from './OperationGrid';
import { useWorkspaceRevalidation } from './use-workspace-revalidation';
import { isGuid } from './identifiers';
import { unsavedState, useUnsavedChangesSource } from './unsaved-changes';
import { DateTimeText } from '../components/DateTimeText';
import { technicalValue } from './technical-words';
import { SystemValue } from '../components/CodeLabel';
import { presentTitle } from '../lib/synthetic-text';
import { navigateTo } from './app-navigation';
import { businessProblemMessage, isVersionConflict } from './request-problem';
import { EquipmentTypeSelect, useEquipmentTypeOptions } from './EquipmentTypeSelect';
import type { EquipmentTypeRow } from './equipment-types-api';
import { PhotoNameplatePanel, photoNameplateCopy } from './PhotoNameplatePanel';
type Route = {
    vessel: string;
    plan: boolean;
    id: string | null;
    // The forms of a record have their own address; the list keeps its query beside the record opened from it.
    mode?: 'new' | 'edit';
    list?: ListState;
};
const viewCopy = localizedCopy('EquipmentViews_tsx_copy');
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
function read(): Route | null {
    const match = /^\/app\/(equipment-hierarchy|maintenance-plan)\/([0-9a-f-]{36})\/?$/i.exec(location.pathname);
    const params = new URLSearchParams(location.search), id = params.get('id'), create = params.has('new'), { bad, mode, list } = readPathRecord(params, id);
    return match && guid.test(match[2]) && (!id || guid.test(id)) && [...params.keys()].every(x => x === 'id' || x === 'new' || pathRecordKey(x)) && params.getAll('id').length <= 1 &&
        !bad && mode !== 'remove' && (!create || !id && params.getAll('new').length === 1 && params.get('new') === '1')
        ? { vessel: match[2], plan: match[1] === 'maintenance-plan', id, ...(create ? { mode: 'new' as const } : mode === 'edit' ? { mode } : {}), ...(list ? { list } : {}) } : null;
}
const page = (plan: boolean) => `/app/${plan ? 'maintenance-plan' : 'equipment-hierarchy'}`;
const path = (r: Route) => pathRecordHref(page(r.plan), { vessel: r.vessel, id: r.id, create: r.mode === 'new', ...(r.mode === 'edit' ? { mode: r.mode } : {}), list: r.list });
/** The list a record was opened from: of this vessel, or of every vessel. */
const back = (r: Route) => pathListHref(page(r.plan), { vessel: r.vessel, id: r.id, list: r.list });
const identity = (value: Session | null) => value?.authenticated && isGuid(value.actorId) && isGuid(value.tenantId)
    ? `${value.tenantId.toLowerCase()}/${value.actorId.toLowerCase()}` : null;
type JobDraft = { id: string; code: string; title: string };
type DraftContext = { owner: string; vessel: string; plan: boolean };
type TechnicalAttempt = DraftContext & ({ kind: 'record'; key: string; body: api.EquipmentCommand | api.PlanCommand } | { kind: 'job'; body: JobDraft });
export function TechnicalWorkspace() {
    const epoch = useWorkspaceRevalidation();
    const [route, setRoute] = useState<Route | null>(read);
    const [language, setLanguage] = useAppLanguage(), en = language === 'en';
    const [user, setUser] = useState<Session | null>(null);
    const [loadedScope, setLoadedScope] = useState<string | null>(null);
    const [loadedOwner, setLoadedOwner] = useState<string | null>(null);
    const [assets, setAssets] = useState<api.Snapshot | null>(null), [plans, setPlans] = useState<api.Plans | null>(null);
    const [refs, setRefs] = useState<api.References | null>(null), [error, setError] = useState(0), [attempt, setAttempt] = useState(0);
    const [editor, setEditor] = useState<api.EquipmentCommand | api.PlanCommand | null>(null);
    const [owners, setOwners] = useState<string[]>([]);
    const [jobDraft, setJobDraft] = useState<JobDraft | null>(null);
    const [draftContext, setDraftContext] = useState<DraftContext | null>(null);
    const [confirmed, setConfirmed] = useState<{ owner: string; vessel: string; plan: boolean; id: string } | null>(null);
    const [observationDirty, setObservationDirty] = useState(false);
    const [observationUncertain, setObservationUncertain] = useState(false);
    const [observationBusy, setObservationBusy] = useState(false);
    const [observationContext, setObservationContext] = useState<{ owner: string; vessel: string; asset: string } | null>(null);
    const [conflict, setConflict] = useState(false);
    const [history, setHistory] = useState<unknown[] | null>(null), [historyError, setHistoryError] = useState(false);
    const [dirty, setDirty] = useState(false), [busy, setBusy] = useState(false), [uncertain, setUncertain] = useState(false);
    const [notice, setNotice] = useState(''), [offline, setOffline] = useState(!navigator.onLine), [tree, setTree] = useState(false);
    const [pending, setPending] = useState<(() => void) | null>(null);
    // RAD-007-S3: the nameplate photo panel stays collapsed until asked for; it is secondary to the register.
    const [nameplateOpen, setNameplateOpen] = useState(false);
    // MD-03: the tenant equipment type catalog, read only while an equipment form is open.
    const equipmentTypes = useEquipmentTypeOptions(!!editor && !('inputs' in editor));
    const historyGeneration = useRef(0);
    const savedAttempt = useRef<TechnicalAttempt | null>(null);
    const mounted = useRef(false), running = useRef(false), writer = useRef<AbortController | null>(null);
    const committed = useRef({ scope: '', location: '', owner: null as string | null });
    const current = useRef({ url: location.href, index: Number(window.history.state?.technicalIndex ?? 0) });
    const guards = useRef({ dirty: dirty || observationDirty, busy, uncertain: uncertain || observationUncertain, protected: false });
    const clear = () => { historyGeneration.current++; setEditor(null); setJobDraft(null); setDraftContext(null); setConfirmed(null); setObservationContext(null); setObservationDirty(false); setObservationUncertain(false); setObservationBusy(false); setDirty(false); setUncertain(false); setHistory(null); setHistoryError(false); setNotice(''); setConflict(false); savedAttempt.current = null; };
    const recheckObservationAccess = useCallback(() => setAttempt(value => value + 1), []);
    const guard = (action: () => void) => {
        const state = guards.current;
        if (state.busy || state.uncertain || state.protected || running.current)
            return;
        if (state.dirty)
            setPending(() => action);
        else
            action();
    };
    const navigate = (r: Route) => guard(() => {
        clear();
        const index = current.current.index + 1;
        window.history.pushState({ technicalIndex: index }, '', path(r));
        current.current = { index, url: location.href };
        setRoute(r);
    });
    useEffect(() => {
        document.title = `POSEIDON · ${localizedText(en, "pairs.m_6c4fb9c1511200f9")}`;
    }, [language, en]);
    useEffect(() => {
        window.history.replaceState({ technicalIndex: current.current.index }, '', location.href);
        let restoring = false, committed = false, target: {
            delta: number;
        } | null = null;
        const pop = () => {
            if (restoring) {
                if (location.href !== current.current.url)
                    return;
                restoring = false;
                if (target && !guards.current.busy && !guards.current.uncertain && !guards.current.protected) {
                    const delta = target.delta;
                    const go = () => { committed = true; window.history.go(delta); };
                    if (guards.current.dirty)
                        setPending(() => go);
                    else
                        go();
                }
                target = null;
                return;
            }
            const index = Number(window.history.state?.technicalIndex ?? current.current.index - 1), delta = index - current.current.index;
            if (committed) {
                committed = false;
                current.current = { index, url: location.href };
                clear();
                setRoute(read());
                return;
            }
            if (!delta)
                return;
            target = { delta };
            restoring = true;
            window.history.go(-delta);
        };
        const unload = (e: BeforeUnloadEvent) => {
            if (guards.current.dirty || guards.current.busy || guards.current.uncertain)
                e.preventDefault();
        };
        const network = () => setOffline(!navigator.onLine);
        window.addEventListener('popstate', pop);
        window.addEventListener('beforeunload', unload);
        window.addEventListener('online', network);
        window.addEventListener('offline', network);
        return () => { window.removeEventListener('popstate', pop); window.removeEventListener('beforeunload', unload); window.removeEventListener('online', network); window.removeEventListener('offline', network); };
    }, []);
    const routeVessel = route?.vessel, routePlan = route?.plan;
    const scope = `${routeVessel}:${routePlan}:${epoch}:${attempt}`;
    const owner = identity(user), online = !offline && navigator.onLine, visible = document.visibilityState !== 'hidden';
    const ready = loadedScope === scope && loadedOwner === owner && !!owner && online && visible;
    const sameOwner = !draftContext || draftContext.owner === owner && draftContext.vessel === routeVessel && draftContext.plan === routePlan;
    const sameObservationOwner = !observationContext || !(observationDirty || observationUncertain || observationBusy) ||
        observationContext.owner === owner && observationContext.vessel === routeVessel && !routePlan && observationContext.asset === route?.id;
    const canShowPrivate = ready && sameOwner && sameObservationOwner;
    useLayoutEffect(() => {
        if (committed.current.scope !== scope || !online || !visible) writer.current?.abort();
        committed.current = { scope, location: route ? path(route) : '', owner };
        guards.current = { dirty: dirty || observationDirty, busy: busy || observationBusy, uncertain: uncertain || observationUncertain,
            protected: !!draftContext && !canShowPrivate || !!observationContext && (observationDirty || observationUncertain || observationBusy) && !canShowPrivate };
    }, [scope, route, owner, online, visible, ready, dirty, observationDirty, busy, uncertain, observationUncertain, observationBusy, draftContext, canShowPrivate, observationContext]);
    // An uncertain write outcome blocks a context switch exactly like an in-flight save.
    useUnsavedChangesSource(() => unsavedState(guards.current.dirty, guards.current.busy || guards.current.uncertain));
    useEffect(() => { mounted.current = true; return () => { mounted.current = false; writer.current?.abort(); }; }, []);
    const resetScope1 = [scope, online, visible] as const;
    const [previousScope1, setPreviousScope1] = useState(resetScope1);
    // Withdraw stale state in the same render that changes the request scope.
    if (!Object.is(previousScope1[0], scope) || !Object.is(previousScope1[1], online) || !Object.is(previousScope1[2], visible)) {
        setPreviousScope1(resetScope1);
        setLoadedScope(null);
        setLoadedOwner(null);
        setAssets(null);
        setPlans(null);
        setRefs(null);
        setOwners([]);
        setError(0);
        setHistory(null);
        setHistoryError(false);
        setPending(null);
    }
    useEffect(() => {
        if (!routeVessel || !online || !visible)
            return;
        const c = new AbortController();
        let active = true;
        const timeout = setTimeout(() => c.abort(), 15000);
        session(c.signal).then(async (u) => {
            if (!active) return;
            setUser(u);
            const original = identity(u);
            if (!original) throw new ApiError(401);
            const ensureOwner = async () => {
                const fresh = await session(c.signal);
                if (!active) throw new ApiError(0, 'obsolete_scope');
                setUser(fresh);
                if (identity(fresh) !== original) throw new ApiError(403, 'identity_changed');
            };
            // Equipment scope gates the complete forest; plan reads require an additional capability.
            const a = await api.snapshot(routeVessel, c.signal);
            await ensureOwner();
            const o = await api.owners(routeVessel, c.signal);
            await ensureOwner();
            let p: api.Plans | null = null, r: api.References | null = null;
            if (routePlan) {
                [p, r] = await Promise.all([api.plans(routeVessel, c.signal), api.references(routeVessel, c.signal)]);
                await ensureOwner();
            }
            if (active) {
                setAssets(a); setOwners(o); setPlans(p); setRefs(r);
                setLoadedOwner(original);
                setLoadedScope(scope);
            }
        }).catch(e => {
            if (active) {
                setAssets(null);
                setPlans(null);
                setRefs(null);
                setError(e instanceof ApiError ? e.status : 503);
                if (e instanceof ApiError && [401, 403].includes(e.status) && e.code !== 'identity_changed') setUser(null);
            }
        }).finally(() => clearTimeout(timeout));
        return () => { active = false; c.abort(); clearTimeout(timeout); };
    }, [routeVessel, routePlan, scope, online, visible]);
    const asset = assets?.items.find(a => a.id === route?.id), plan = plans?.items.find(p => p.id === route?.id);
    const canWrite = canShowPrivate && (route?.plan ? plans?.canWrite : assets?.canWrite);
    const canHistory = canShowPrivate && (route?.plan ? plans?.canReadHistory : assets?.canReadHistory);
    // Adjust clean derived scope before committing children, just like the
    // projection withdrawal above. A dirty/unknown/running owner is never rebound.
    if (canShowPrivate && user && owner && route && !route.plan && route.id && !editor &&
        assets?.items.some(item => item.id === route.id) && !(observationDirty || observationUncertain || observationBusy) &&
        (observationContext?.owner !== owner || observationContext.vessel !== route.vessel || observationContext.asset !== route.id)) {
        setObservationContext({ owner, vessel: route.vessel, asset: route.id });
    }
    const start = (create: boolean) => guard(() => {
        if (!route || !owner || !canWrite) return;
        clear();
        setDraftContext({ owner, vessel: route.vessel, plan: route.plan });
        if (route?.plan)
            setEditor(create ? { id: crypto.randomUUID(), baseVersion: null, assetId: assets?.items[0]?.id ?? '', jobId: null, ownerRoleId: null,
                inputs: {}, referenceAt: new Date().toISOString() } : plan ? { id: plan.id, baseVersion: plan.version, assetId: plan.assetId, jobId: plan.jobId, ownerRoleId: plan.ownerRoleId, inputs: plan.inputs, referenceAt: plan.referenceAt } : null);
        else
            setEditor(create ? { id: crypto.randomUUID(), baseVersion: null, parentId: null, code: null, name: null, level: 'Equipment', systemFamily: null,
                equipmentType: null, equipmentTypeId: null, criticality: null, maker: null, model: null, serialNumber: null, location: null, commissionDate: null, responsibleRoleId: null, notes: null, details: null }
                : asset ? { id: asset.id, baseVersion: asset.version, parentId: asset.parentId, code: asset.code, name: asset.name, level: asset.level, systemFamily: asset.systemFamily,
                    equipmentType: asset.equipmentType, equipmentTypeId: asset.equipmentTypeId ?? null, criticality: asset.criticality, maker: asset.maker, model: asset.model, serialNumber: asset.serialNumber, location: asset.location,
                    commissionDate: asset.commissionDate, responsibleRoleId: asset.responsibleRoleId, notes: asset.notes, details: asset.details ?? null } : null);
    });
    // ?new=1 and &mode=edit open the form once its record may be changed; a form already open, or one that waits for its owner, is left alone.
    const opening = !!route?.mode && !!canWrite && !editor && !draftContext && !jobDraft && (route.mode === 'new' || !!(route.plan ? plan : asset));
    const opens = useRef(start);
    useLayoutEffect(() => { opens.current = start; });
    useEffect(() => { if (opening) opens.current(route?.mode === 'new'); }, [opening, route?.mode, route?.id]);
    const back_ = (r: Route) => { const href = back(r); if (r.list?.all) guard(() => navigateTo(href)); else navigate({ vessel: r.vessel, plan: r.plan, id: null, list: r.list }); };
    // Leaving a form without saving: the address of the record (or of the list) again.
    const leaveForm = () => guard(() => { clear(); if (route?.mode === 'new' && route.list?.all) { navigateTo(back(route)); return; } if (route?.mode) { const next = { ...route }; delete next.mode; window.history.replaceState(window.history.state, '', path(next)); current.current.url = location.href; setRoute(next); } setAttempt(x => x + 1); });
    const change = (name: string, value: string, inputs = false) => {
        if (!editor || !canShowPrivate || busy || uncertain || conflict)
            return;
        setEditor(inputs && 'inputs' in editor ? { ...editor, inputs: { ...editor.inputs, [name]: value || null } } : { ...editor, [name]: value || null });
        setDirty(true);
        savedAttempt.current = null;
    };
    // MD-03: choosing a catalog type stores its id and name; clearing it records no type (the server decides, 409 equipment_type_inactive).
    const changeType = (type: EquipmentTypeRow | null) => {
        if (!editor || 'inputs' in editor || !canShowPrivate || busy || uncertain || conflict) return;
        // QA minor 1: clearing the choice on a record that was saved unlinked restores its own free text (still review required);
        // the UNKNOWN evidence is never dropped silently.
        const original = asset && asset.id === editor.id && !asset.equipmentTypeId ? asset.equipmentType ?? null : null;
        setEditor({ ...editor, equipmentTypeId: type?.id ?? null, equipmentType: type ? type.name : original });
        setDirty(true);
        savedAttempt.current = null;
    };
    const changeDetails = (details: AssetDetails) => {
        if (!editor || 'inputs' in editor || !canShowPrivate || busy || uncertain || conflict) return;
        setEditor({ ...editor, details });
        setDirty(true);
        savedAttempt.current = null;
    };
    // The envelope stays in this mounted page only. Refreshing access never
    // transfers it to a replacement session or silently resends it.
    const send = async (command: TechnicalAttempt) => {
        if (!route || !canWrite || !sameOwner || owner !== command.owner || running.current || busy ||
            command.vessel !== route.vessel || command.plan !== route.plan || conflict && !uncertain)
            return;
        const priorUnknown = uncertain, originalScope = scope, originalLocation = path(route);
        const active = () => mounted.current && committed.current.scope === originalScope && committed.current.location === originalLocation;
        const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000);
        running.current = true; writer.current = c; savedAttempt.current = command;
        setBusy(true); setNotice('');
        let sent = false, received = false, accepted = false;
        const ensureOwner = async () => {
            const fresh = await session(c.signal);
            if (!active()) throw new ApiError(0, 'obsolete_scope');
            setUser(fresh);
            if (identity(fresh) !== command.owner) throw new ApiError(403, 'identity_changed');
            return fresh;
        };
        try {
            await ensureOwner();
            // Reauthorize the actual vessel/module before both first submission
            // and receipt recovery. Cached menu capabilities are insufficient.
            const access = command.plan ? await api.plans(command.vessel, c.signal) : await api.snapshot(command.vessel, c.signal);
            const fresh = await ensureOwner();
            if (!access.canWrite) throw new ApiError(403, 'permission_denied');
            sent = true;
            const result = command.kind === 'job'
                ? await api.addJob(command.vessel, command.body, fresh.csrfToken, c.signal)
                : await api.save(command.vessel, command.plan, command.body, fresh.csrfToken, command.key, c.signal);
            received = true;
            if (result.id.toLowerCase() !== command.body.id.toLowerCase())
                throw new ApiError(502, 'invalid_contract');
            await ensureOwner();
            if (!active() || committed.current.owner !== command.owner) throw new ApiError(0, 'obsolete_scope');
            accepted = true;
            clear();
            if (command.kind === 'record') {
                // Canonical identity is durable navigation state BEFORE optional
                // readback. A failed refresh cannot recreate the command UUID.
                const next: Route = { vessel: command.vessel, plan: command.plan, id: result.id, ...(route.list ? { list: route.list } : {}) };
                const index = current.current.index + 1;
                window.history.pushState({ technicalIndex: index }, '', path(next));
                current.current = { index, url: location.href };
                setRoute(next);
                setConfirmed({ owner: command.owner, vessel: command.vessel, plan: command.plan, id: result.id });
            }
            setAttempt(x => x + 1);
            setNotice(command.kind === 'job' ? localizedText(en, 'pairs.m_79054af08f971230') : '');
        }
        catch (problem) {
            if (!mounted.current) return;
            const status = problem instanceof ApiError ? problem.status : 0;
            // UAT4 item 1: only a version conflict locks the editor behind "reload"; a business 409 reads its own sentence.
            const code = problem instanceof ApiError ? problem.code : '', versionConflict = status === 409 && isVersionConflict(status, code);
            // A denial of THIS request cannot establish that an EARLIER unknown
            // attempt had no effect. Keep its original key/body/base and owner.
            const unknown = !accepted && (priorUnknown || received || sent && (status === 0 || status >= 500));
            savedAttempt.current = unknown ? command : null;
            setUncertain(unknown);
            if (unknown) setNotice(localizedText(en, 'pairs.m_9ff9e5844dc2e66a'));
            if (active()) {
                setConflict(!unknown && versionConflict);
                setNotice(unknown ? localizedText(en, 'pairs.m_9ff9e5844dc2e66a') : problem instanceof ApiError && linkRefusal(problem, assetLinkLabel(language), language) ? linkRefusal(problem, assetLinkLabel(language), language)!
                    : status === 409 ? (versionConflict ? localizedText(en, 'pairs.m_a240687aa75a4858') : businessProblemMessage(code, language))
                        : status === 401 || status === 403 ? localizedText(en, 'pairs.m_09990dfbb814a254') : localizedText(en, 'pairs.m_fb43667d523613b2'));
                if ([401, 403, 404].includes(status)) {
                    setLoadedScope(null); setAssets(null); setPlans(null); setRefs(null); setHistory(null); setOwners([]); setError(status);
                    if ([401, 403].includes(status) && (!(problem instanceof ApiError) || problem.code !== 'identity_changed')) setUser(null);
                }
            }
        }
        finally {
            clearTimeout(timeout); running.current = false; writer.current = null;
            if (mounted.current) setBusy(false);
        }
    };
    const save = () => {
        if (!editor || !draftContext || !canShowPrivate || !canWrite) return;
        const retained = savedAttempt.current;
        if (retained && retained.kind !== 'record') return;
        void send(retained ?? { ...draftContext, kind: 'record', key: crypto.randomUUID(), body: structuredClone(editor) });
    };
    const saveJob = () => {
        if (!jobDraft || !draftContext || !canShowPrivate || !canWrite) return;
        const retained = savedAttempt.current;
        if (retained && retained.kind !== 'job') return;
        void send(retained ?? { ...draftContext, kind: 'job', body: structuredClone(jobDraft) });
    };
    const loadHistory = async () => {
        if (!route?.id || !owner || !canShowPrivate)
            return;
        setHistory(null);
        setHistoryError(false);
        const generation = ++historyGeneration.current;
        const originalScope = scope, originalOwner = owner, originalLocation = path(route);
        const active = () => mounted.current && generation === historyGeneration.current && committed.current.scope === originalScope && committed.current.location === originalLocation;
        const c = new AbortController(), timeout = setTimeout(() => c.abort(), 10000);
        try {
            const result = await api.history(route.vessel, route.id, route.plan, c.signal);
            const fresh = await session(c.signal);
            if (!active()) return;
            setUser(fresh);
            if (identity(fresh) !== originalOwner) { setLoadedScope(null); setError(403); return; }
            setHistory(result);
        }
        catch {
            if (active())
                setHistoryError(true);
        }
        finally {
            clearTimeout(timeout);
        }
    };
    if (!route)
        return <main><p role="alert">{localizedText(en, "pairs.m_6a8ef4f6b2013466")}</p><a href="/app/fleet">{localizedText(en, "pairs.m_624c9bbf6ccfa3dd")}</a></main>;
    const tabBlocked = busy || uncertain || observationBusy || observationUncertain || (!!draftContext || observationDirty) && !canShowPrivate;
    // DESIGN-06: one label, one control; notes take the full row, a day or a number a short field. The server keeps notes without line breaks, so none is entered here.
    const formLocked = busy || uncertain || conflict || offline || !canWrite;
    const formStatus = dirty || uncertain ? { text: patternText('unsaved', undefined, language), tone: uncertain ? 'unknown' as const : 'warning' as const } : undefined;
    const saveNotice = notice && canShowPrivate && (editor || jobDraft) ? <SaveNotice seen={notice}>{notice}</SaveNotice> : null;
    const assetLabel = (key: (typeof assetFields)[number][0]) => { const [, english, turkish] = assetFields.find(([field]) => field === key)!; return localizedLabel({ en: english, tr: turkish }, en); };
    const assetInput = (key: Exclude<(typeof assetFields)[number][0], 'equipmentType' | 'criticality'>, size: FieldSize = 'medium') => editor && !('inputs' in editor) && <FormField size={size} label={assetLabel(key)}>{c => key === 'notes'
        ? <textarea {...c} rows={3} maxLength={2000} value={editor[key] ?? ''} onChange={e => change(key, e.target.value.replace(/\r?\n/g, ' '))}/>
        : <input {...c} maxLength={2000} type={key === 'commissionDate' ? 'date' : 'text'} value={editor[key] ?? ''} onChange={e => change(key, e.target.value)}/>}</FormField>;
    const planInput = (key: (typeof planFields)[number][0], size: FieldSize = 'medium', rowStart = false) => { const [, english, turkish] = planFields.find(([field]) => field === key)!;
        return editor && 'inputs' in editor && <FormField size={size} rowStart={rowStart} label={localizedLabel({ en: english, tr: turkish }, en)}>{c => <input {...c} maxLength={2000} type={key === 'lastDoneDate' ? 'date' : 'text'} value={editor.inputs[key] ?? ''} onChange={e => change(key, e.target.value, true)}/>}</FormField>; };
    const technicalViews = [
        { key: 'equipment', label: localizedText(en, "pairs.m_77e9d3d4c2e4b44f"), href: path({ ...route, plan: false, id: null }), current: !route.plan, disabled: tabBlocked },
        { key: 'plans', label: localizedText(en, "pairs.m_aa23756ffbae97e7"), href: path({ ...route, plan: true, id: null }), current: route.plan, disabled: tabBlocked },
    ];
    return <div className="product-shell enterprise-shell technical-workspace" onClickCapture={e => {
            const a = (e.target as HTMLElement).closest('a');
            // Chrome closes its mobile drawer before invoking this workspace's guard.
            // Intercepting its anchors here would leave the dirty dialog inside inert main.
            if (a?.closest('.workspace-search, .enterprise-sidebar, .enterprise-topbar') || a?.getAttribute('href')?.startsWith('#'))
                return;
            if (a && (dirty || observationDirty || busy || observationBusy || uncertain || observationUncertain)) {
                e.preventDefault();
                e.stopPropagation();
                guard(() => { navigateTo(a.href); });
            }
        }}>

    {/* DESIGN-02 (no in-page tab rows): equipment and plans are sub-pages of this screen listed under it in the sidebar; they stay
        inert while a write is in flight or a result is uncertain, and a dirty draft still asks before leaving. */}
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} localViews={technicalViews} onNavigate={(href, committed) => {
        const local = technicalViews.find(view => view.href === href);
        if (local) { if (!local.disabled) navigate({ ...route, plan: local.key === 'plans', id: null }); return; }
        guard(() => { committed?.(); navigateTo(href); });
    }} title={route.plan ? (localizedText(en, "pairs.m_2546e6e66d60b12f")) : (localizedText(en, "pairs.m_d0517aed8e15637a"))} mainId="technical-main"/>
    <main id="technical-main" tabIndex={-1}><ListHeader language={language} onRefresh={!route.id && !editor ? () => setAttempt(x => x + 1) : undefined} refreshDisabled={busy || observationBusy || offline || !visible} title={route.plan ? (localizedText(en, "pairs.m_2546e6e66d60b12f")) : (localizedText(en, "pairs.m_d0517aed8e15637a"))} description={localizedText(en, "pairs.m_c75e40d5e0f8d2bc")} actions={route.id ? (canWrite && !editor && (asset || plan) || canHistory && route.id) && <>{canWrite && !editor && (asset || plan) && <Button variant="outline" disabled={busy || uncertain || observationBusy || observationUncertain || offline} onClick={() => navigate({ ...route, mode: 'edit' })}>{localizedText(en, "pairs.m_2a8233db25e97857")}</Button>}{canHistory && route.id && <Button variant="outline" disabled={observationBusy || observationUncertain} onClick={loadHistory}>{localizedText(en, "pairs.m_247303d64af5e1f0")}</Button>}{canWrite && !editor && !jobDraft && !error && <Button variant="outline" disabled={busy || uncertain || observationBusy || observationUncertain || offline} onClick={() => start(true)}><Plus aria-hidden="true"/>{localizedText(en, "pairs.m_9b0263faba2b6d6f")}</Button>}</> : canWrite && tree && !route.plan && !editor && !jobDraft && !error && <Button disabled={busy || uncertain || observationBusy || observationUncertain || offline} onClick={() => start(true)}><Plus aria-hidden="true"/>{localizedText(en, "pairs.m_9b0263faba2b6d6f")}</Button>}/>
      {offline && <p role="alert">{localizedText(en, "pairs.m_20305c523753febe")}</p>}
      {owner && (!sameOwner || !sameObservationOwner) && <p role="alert">{localizedText(en, 'pairs.m_1110a2b47b9eb7dd')}</p>}
      {(error || uncertain || draftContext && !canShowPrivate || (observationDirty || observationUncertain) && !canShowPrivate) && <EnterpriseActions align="start" aria-label={localizedText(en, 'pairs.m_79b34eda155292bd')}><Button variant="outline" disabled={busy || observationBusy || offline || !visible} onClick={() => setAttempt(x => x + 1)}>{localizedText(en, 'pairs.m_542619365a11df9d')}</Button></EnterpriseActions>}
      {confirmed && confirmed.owner === owner && confirmed.vessel === route.vessel && confirmed.plan === route.plan && route.id === confirmed.id && <div role="status"><p>{localizedText(en, 'pairs.m_79054af08f971230')}</p><SystemValue value={confirmed.id}/></div>}
      {error ? <div role="alert"><p>{error === 401 ? (localizedText(en, "pairs.m_a5811cfb5b422a85")) : error === 403 || error === 404 ? (localizedText(en, "pairs.m_37decc04e315e7ef")) : (localizedText(en, "pairs.m_45f069187f5778f4"))}</p></div> : !canShowPrivate || !assets || route.plan && !plans ? <p role="status">{localizedText(en, "pairs.m_c9914bd9caad7a7f")}</p> : <>
        {/* UX-OPS-GRID: the page opens on its records; a row opens the exact record. Equipment keeps its hierarchy as a second view and beside an open record. */}
        <div className="technical-context"><p className="technical-boundary">{localizedText(en, "pairs.m_4bef44fe990058ed")}</p>
          {!route.id && !editor && <Button variant="link" disabled={busy || uncertain || observationBusy || observationUncertain} onClick={() => guard(() => navigateTo(page(route.plan)))}>{operationCopy(language).backToAll}</Button>}
          {!route.id && !editor && !route.plan && <SegmentedControl label={viewCopy[language].view} value={tree ? 'tree' : 'list'} options={[{ value: 'list', label: viewCopy[language].list }, { value: 'tree', label: viewCopy[language].tree }]} onChange={value => setTree(value === 'tree')}/>}</div>
        {(route.id || editor) && <EntityBackLink href={back(route)} label={presentationText('address.backToList', undefined, language)} go={() => editor ? leaveForm() : back_(route)}/>}
        {!route.id && !editor && (route.plan || !tree) && <TechnicalRegister plan={route.plan} vessel={route.vessel} assets={assets} plans={plans} references={refs} language={language} canWrite={!!canWrite && !offline && !busy && !uncertain} onNew={() => start(true)}
          onUrl={() => { current.current.url = location.href; }} open={(id, edit) => navigate({ vessel: route.vessel, plan: route.plan, id, ...(edit ? { mode: 'edit' as const } : {}), list: listStateNow(route.vessel) })}/>}
        {(route.id || editor || tree && !route.plan) && <div className={route.plan ? 'technical-record-only' : 'technical-columns'}>{!route.plan && <section className="technical-record-panel" aria-label={localizedText(en, "pairs.m_37307219f1c6d3ae")}><h2>{localizedText(en, "pairs.m_61ce25c54dbc0a2f")}</h2>
          <EquipmentHierarchyTree scopeKey={`${user?.tenantId}:${user?.actorId}:${route.vessel}`} language={language} nodes={assets.items.map(a => ({ id: a.id, parentId: a.parentId, label: a.name || a.code, criticality: a.criticality, waiting: assets.waiting?.includes(a.id), status: a.status }))} selectedId={route.id} onSelect={id => navigate({ vessel: route.vessel, plan: false, id, list: route.list })}/>
        </section>}<section aria-label={localizedText(en, "pairs.m_bf14f1c0eb80dc29")}>
          {route.id && !(route.plan ? plan : asset) && <p role="alert">{localizedText(en, "pairs.m_d3956072850197af")}</p>}
          {!route.id && !editor && <TechnicalEmptyDetail plan={route.plan} en={en}/>}
          {!editor && asset && !route.plan && <EquipmentSummary asset={asset} vessel={route.vessel} roles={assets.roles} language={language} en={en}/>}
          {!editor && asset && !route.plan && canShowPrivate && <EquipmentLifecyclePanel key={`${owner}:${asset.id}:${asset.version}`} vessel={route.vessel} asset={asset} canWrite={!!canWrite} language={language}
              disabled={busy || observationBusy || uncertain || observationUncertain || offline} unsaved={dirty || observationDirty} onChanged={() => setAttempt(x => x + 1)}/>}
          {!editor && asset && !route.plan && <button onClick={() => guard(() => navigateTo(`/app/equipment-component-profile/${route.vessel}?id=${asset.id}`))}>{screensCopy[language].openCard}</button>}
          {!editor && asset && !route.plan && user && <DefectEquipmentLaunch session={user} vessel={route.vessel} assetId={asset.id} revision={asset.revision} language={language} disabled={busy || observationBusy || uncertain || observationUncertain || offline} unsaved={dirty || observationDirty} onNavigate={href => guard(() => navigateTo(href))}/>}
          {!editor && plan && route.plan && <MaintenancePlanSummary plan={plan} asset={assets.items.find(asset => asset.id === plan.assetId)} references={refs} roles={assets.roles} language={language} en={en}/>}
          {!editor && asset && !route.plan && canShowPrivate && <MeasurementPointsPanel key={`${owner}:${route.vessel}:${asset.id}`} vessel={route.vessel} asset={asset.id} language={language}/>}
          {!editor && canShowPrivate && (route.plan ? plan : asset) && <ReadinessChangePanel key={`${owner}:change:${route.id}`} vessel={route.vessel} kind={route.plan ? 'MAINTENANCE_PLAN' : 'EQUIPMENT'} id={(route.plan ? plan : asset)!.id} version={(route.plan ? plan : asset)!.version} language={language} onChanged={() => setAttempt(x => x + 1)}/>}
          {!editor && plan && route.plan && canShowPrivate && <PostponementPanel key={`${owner}:${route.vessel}:${plan.id}:${plan.revision}`} vessel={route.vessel} plan={plan.id} language={language}/>}
          {!editor && plan && route.plan && user && <WorkOrderPlanLaunch session={user} vessel={route.vessel} planId={plan.id} revision={plan.revision} language={language} disabled={busy || observationBusy || uncertain || observationUncertain || offline} unsaved={dirty || observationDirty} onNavigate={href => guard(() => navigateTo(href))}/>}
          {historyError && <p role="alert">{localizedText(en, "pairs.m_8918abcb6db89258")}</p>}
          {history && <ol>{history.map((r, i) => {
                    const record = r as {
                        revision?: number;
                        savedAt?: string;
                        referenceAt?: string;
                        inputs?: api.Inputs;
                        due?: api.Due;
                        asset?: api.Asset;
                    };
                    return <li key={i}><details><summary>{localizedText(en, "pairs.m_9063738166a73fc0")} {record.revision ?? '—'} · <DateTimeText value={record.savedAt}/></summary>{record.due && <p>{dueState(record.due.state, en)} · {dueReason(record.due.reason, en)} · <DateTimeText value={record.referenceAt}/></p>}<dl>{record.inputs && planFields.map(([key, english, turkish]) => <div key={key}><dt>{localizedLabel({ en: english, tr: turkish }, en)}</dt><dd>{technicalValue(key, record.inputs![key], language) ?? (localizedText(en, "pairs.m_a5a7675bd7000dbd"))}</dd></div>)}{record.asset && assetFields.map(([key, english, turkish]) => <div key={key}><dt>{localizedLabel({ en: english, tr: turkish }, en)}</dt><dd>{technicalValue(key, record.asset![key], language) ?? (localizedText(en, "pairs.m_a5a7675bd7000dbd"))}</dd></div>)}</dl>{record.asset?.details && <AssetDetailsList vessel={route.vessel} details={record.asset.details} language={language}/>}</details></li>;
                })}</ol>}
        </section></div>}
        {/* The counts of the current scope follow the list; nothing but the context line stands above it. */}
        {!route.id && !editor && <TechnicalOverview assets={assets} plans={route.plan ? plans : null} en={en}/>}
      </>}
      {/* RAD-007-S3: kept outside the scoped register so that a reload after a confirmation keeps the panel and its result; the panel reads
          its own drafts and rights from the server, and the vessel equipment list is offered only while the register is current. */}
      {!error && owner && !route.id && !editor && !route.plan && <div className="technical-nameplate">
        <EnterpriseActions align="start" aria-label={photoNameplateCopy[language].title}><Button type="button" variant="outline" aria-expanded={nameplateOpen} aria-controls="equipment-nameplate-panel" onClick={() => setNameplateOpen(open => !open)}>{photoNameplateCopy[language].title}</Button></EnterpriseActions>
        {nameplateOpen && <div id="equipment-nameplate-panel"><PhotoNameplatePanel key={`${owner}:${route.vessel}`} vessel={route.vessel} language={language} equipment={canShowPrivate ? assets?.items ?? null : null}
          onChanged={() => setAttempt(x => x + 1)} onOpenEquipment={id => navigate({ vessel: route.vessel, plan: false, id, list: route.list })} onClose={() => setNameplateOpen(false)}/></div>}
      </div>}
      {/* Suspension removes private DOM without discarding the separately owned
          observation component's in-memory attempt during access revalidation. */}
      {observationContext && !editor && <MaintenanceObservations key={`${observationContext.owner}:${observationContext.vessel}:${observationContext.asset}`} vessel={observationContext.vessel} asset={observationContext.asset} owner={observationContext.owner} en={en} onDirty={setObservationDirty} onUncertain={setObservationUncertain} onBusy={setObservationBusy} onAccessLost={recheckObservationAccess}
          suspended={!canShowPrivate || observationContext.owner !== owner || route.plan || observationContext.vessel !== route.vessel || observationContext.asset !== route.id}/>}
      {route.plan && canWrite && !editor && !jobDraft && <EnterpriseActions align="start" aria-label={localizedText(en, "pairs.m_b5993fcb908c17b7")}><Button variant="outline" disabled={busy || uncertain || observationBusy || observationUncertain || offline} onClick={() => guard(() => { if (!owner) return; setDraftContext({ owner, vessel: route.vessel, plan: true }); setJobDraft({ id: crypto.randomUUID(), code: '', title: '' }); })}>{localizedText(en, "pairs.m_dcc7486f86fd92d9")}</Button></EnterpriseActions>}
      {canShowPrivate && jobDraft && route.plan && <RecordForm columns label={localizedText(en, "pairs.m_519c4012eb685675")} title={localizedText(en, "pairs.m_519c4012eb685675")} language={language} status={formStatus}>{saveNotice}
        <form className="form-sheet" onSubmit={e => { e.preventDefault(); saveJob(); }}><EnterpriseFormGrid columns disabled={formLocked} aria-label={localizedText(en, "pairs.m_519c4012eb685675")}>
        <FormField size="short" required label={localizedText(en, "pairs.m_060d3419b817d68d")}>{c => <input {...c} required maxLength={2000} value={jobDraft.code} onChange={e => { setJobDraft({ ...jobDraft, code: e.target.value }); setDirty(true); }}/>}</FormField>
        <FormField required label={localizedText(en, "pairs.m_1581566562f17d98")}>{c => <input {...c} required maxLength={2000} value={jobDraft.title} onChange={e => { setJobDraft({ ...jobDraft, title: e.target.value }); setDirty(true); }}/>}</FormField>
        </EnterpriseFormGrid><RecordFormActions sticky label={localizedText(en, "pairs.m_a3d7221596f12c68")} start={<Button variant="outline" disabled={busy || uncertain} onClick={() => guard(clear)}>{localizedText(en, "pairs.m_dad8ecb8343080c2")}</Button>}
          submit={<Button type="submit" disabled={busy || offline || conflict || !canWrite}>{uncertain ? localizedText(en, 'pairs.m_9f97920d4c817430') : localizedText(en, "pairs.m_fa8a706b6220e82c")}</Button>}/></form></RecordForm>}
      {canShowPrivate && editor && <RecordForm columns label={localizedText(en, "pairs.m_9714969a2eddcfe7")} language={language} status={formStatus}>{saveNotice}
        <form className="form-sheet" onSubmit={e => { e.preventDefault(); save(); }}>
        {'inputs' in editor ? <>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_73a694a0f8096511")}</legend>
          <FormField required label={localizedText(en, "pairs.m_77e9d3d4c2e4b44f")}>{c => <select {...c} required value={editor.assetId} onChange={e => change('assetId', e.target.value)}><option value="">{localizedText(en, "pairs.m_01b23fcd15621f8f")}</option>{assets?.items.map(a => <option key={a.id} value={a.id}>{a.name || a.code || a.id}</option>)}</select>}</FormField>
          <FormField label={localizedText(en, "pairs.m_519c4012eb685675")}>{c => <select {...c} value={editor.jobId ?? ''} onChange={e => change('jobId', e.target.value)}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option>{refs?.jobs.map(j => <option key={j.id} value={j.id}>{j.code} · {presentTitle(j.title)}</option>)}</select>}</FormField>
          <FormField label={localizedText(en, "pairs.m_aad8c1474d4ec372")}>{c => <select {...c} value={editor.ownerRoleId ?? ''} onChange={e => change('ownerRoleId', e.target.value)}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option>{refs?.owners.map(o => <option key={o} value={o}>{ownerRoleName(o, assets?.roles, language)}</option>)}</select>}</FormField>
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_3a79b494843d5477")}</legend>
          <FormField label={localizedText(en, "pairs.m_3a79b494843d5477")}>{c => <select {...c} value={editor.inputs.triggerType ?? ''} onChange={e => change('triggerType', e.target.value, true)}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option><option value="Calendar">{localizedText(en, "pairs.m_74edb9597529c78a")}</option><option value="Meter">{localizedText(en, "pairs.m_896af24280cadb66")}</option><option value="Condition">{localizedText(en, "pairs.m_6867907ad1d51eb8")}</option></select>}</FormField>
          {planInput('planType')}{planInput('intervalValue', 'short', true)}{planInput('intervalUnit', 'short')}{planInput('lastDoneDate', 'short', true)}{planInput('lastDoneMeter', 'short')}{planInput('warningLead', 'medium', true)}{planInput('gracePeriod')}
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_b4261ffcaea607fb")}</legend>
          <FormField required label={localizedText(en, "pairs.m_6bdf5c708d6282c1")}>{c => <input {...c} required value={editor.referenceAt} onChange={e => change('referenceAt', e.target.value)}/>}</FormField>{planInput('timeZone')}
          <FormField label={localizedText(en, "pairs.m_9b7af1a254187cf1")}>{c => <select {...c} value={editor.inputs.condition ?? ''} onChange={e => change('condition', e.target.value, true)}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option><option value="True">{localizedText(en, "pairs.m_129a7406352aa95e")}</option><option value="False">{localizedText(en, "pairs.m_f2b1c53b82a3e806")}</option></select>}</FormField>
          {planInput('observedAt')}{planInput('currentMeter', 'short')}{planInput('meterSource')}{planInput('observationId')}{planInput('observationRevision')}{planInput('provenance')}
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{detailsCopy[language].requirement}</legend>
          {planInput('criticality')}{planInput('applicableRequirement')}{planInput('approvalRule')}{planInput('postponementAllowed')}
          </EnterpriseFormGrid>
        </> : <>
          {/* The same sections as the record: identity, manufacturer, responsibility, recorded facts. */}
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_522036cca84ed10a")}</legend>
          {assetInput('code', 'short')}{assetInput('name')}
          <FormField label={localizedText(en, "pairs.m_496c84d8d0354fa1")}>{c => <select {...c} value={editor.level} onChange={e => change('level', e.target.value)}><option value="System">{localizedText(en, "pairs.m_0e986037a7ebffd5")}</option><option value="Equipment">{localizedText(en, "pairs.m_77e9d3d4c2e4b44f")}</option><option value="Component">{localizedText(en, "pairs.m_1015c6735bd0c910")}</option></select>}</FormField>
          <FormField label={localizedText(en, "pairs.m_95b612a214a9ed88")}>{c => <select {...c} value={editor.parentId ?? ''} onChange={e => change('parentId', e.target.value)}><option value="">{localizedText(en, "pairs.m_fff1cf175aa1a66a")}</option>{assets?.items.filter(a => a.id !== editor.id).map(a => <option key={a.id} value={a.id}>{a.name || a.code || a.id}</option>)}</select>}</FormField>
          {assetInput('systemFamily')}
          <EquipmentTypeSelect id="technical-equipment-type" value={editor.equipmentTypeId ?? null} currentId={asset?.id === editor.id ? asset.equipmentTypeId ?? null : null}
            recordedText={editor.equipmentType} options={equipmentTypes} disabled={formLocked} onChange={changeType}/>
          {/* DEV-052: closed criticality vocabulary; an empty choice stays UNKNOWN, never "not critical". */}
          <FormField label={assetLabel('criticality')}>{c => <select {...c} value={editor.criticality ?? ''} onChange={e => change('criticality', e.target.value)}><option value="">{pmsCopy[language].crit_UNKNOWN}</option>
                {(['CRITICAL', 'IMPORTANT', 'STANDARD'] as const).map(v => <option key={v} value={v}>{pmsCopy[language][`crit_${v}`]}</option>)}</select>}</FormField>
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_11363e2c839c0d1e")}</legend>
          {assetInput('maker')}{assetInput('model')}{assetInput('serialNumber')}{assetInput('location')}{assetInput('commissionDate', 'short')}
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{localizedText(en, "pairs.m_9672c29ab351df60")}</legend>
          <FormField label={localizedText(en, "pairs.m_4932250e7b636bb1")}>{c => <select {...c} value={editor.responsibleRoleId ?? ''} onChange={e => change('responsibleRoleId', e.target.value)}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option>{owners.map(o => <option key={o} value={o}>{ownerRoleName(o, assets?.roles, language)}</option>)}</select>}</FormField>
          {assetInput('notes', 'full')}
          </EnterpriseFormGrid>
          <EnterpriseFormGrid columns disabled={formLocked}><legend>{detailsCopy[language].assetFacts}</legend>
          <AssetDetailsFields vessel={route.vessel} value={editor.details ?? null} language={language} disabled={formLocked} onChange={changeDetails}/>
          </EnterpriseFormGrid>
        </>}
      <RecordFormActions sticky label={localizedText(en, "pairs.m_ae1f2ff34e96c6a8")} start={<Button variant="outline" disabled={busy || uncertain} onClick={leaveForm}>{localizedText(en, "pairs.m_dad8ecb8343080c2")}</Button>}
        submit={<Button type="submit" disabled={busy || offline || conflict || !canWrite}>{uncertain ? (localizedText(en, "pairs.m_9f97920d4c817430")) : (localizedText(en, "pairs.m_7e0cdba2e467dbec"))}</Button>}/></form></RecordForm>}
      {notice && !saveNotice && <p role="status">{notice}</p>}
      {pending && canShowPrivate && <TechnicalDiscard en={en} onStay={() => setPending(null)} onDiscard={() => { const action = pending; setPending(null); clear(); action(); }}/>}
    </main>
  </div>;
}
// The list of a vessel's equipment or plans. `onUrl` tells the page that the address changed with the query of the list.
function TechnicalRegister({ plan, vessel, assets, plans, references, language, canWrite, onNew, open, onUrl }: {
    plan: boolean; vessel: string; assets: api.Snapshot; plans: api.Plans | null; references: api.References | null; language: Locale; canWrite: boolean;
    onNew: () => void; open: (id: string, edit: boolean) => void; onUrl: () => void;
}) {
    const x = copyOf(language), scope = { id: vessel, code: '', name: '' }, create = canWrite ? { run: onNew } : null;
    if (plan) return <Grid rows={(plans?.items ?? []).map(p => planRow(p, scope, assets.items, references, canWrite))} id={r => r.id} columns={planColumns(x)} caption={localizedText(language, 'pairs.m_fc89847cf2eb3c14')} x={x} exportName="maintenance-plans" url onUrl={onUrl}
        search={r => [r.jobCode, r.jobTitle, r.assetCode, r.assetName, r.planType].filter(Boolean).join(' ')} rowLabel={r => name(r.jobCode, r.jobTitle) || name(r.assetCode, r.assetName) || r.id.slice(0, 8)} onOpen={r => open(r.id, false)} create={create} commands={planSteps((r, edit) => open(r.id, edit))}/>;
    return <Grid rows={assets.items.map(a => equipmentRow(a, scope, canWrite, assets.waiting?.includes(a.id) ?? false))} id={r => r.id} columns={equipmentColumns(x)} caption={localizedText(language, 'pairs.m_61ce25c54dbc0a2f')} x={x} exportName="equipment" url onUrl={onUrl}
        search={r => [r.code, r.name, r.systemFamily, r.maker, r.model, r.serialNumber].filter(Boolean).join(' ')} rowLabel={r => name(r.code, r.name) || r.id.slice(0, 8)} onOpen={r => open(r.id, false)} create={create} commands={equipmentSteps(x, (r, edit) => open(r.id, edit))}/>;
}
function TechnicalDiscard({ en, onStay, onDiscard }: {
    en: boolean;
    onStay: () => void;
    onDiscard: () => void;
}) {
    const dialog = useRef<HTMLDialogElement>(null);
    useEffect(() => {
        const previous = document.activeElement as HTMLElement | null, node = dialog.current;
        node?.showModal();
        return () => { node?.close(); previous?.focus(); };
    }, []);
    return <dialog ref={dialog} aria-label={localizedText(en, "pairs.m_810226301c8f51c2")} onCancel={e => { e.preventDefault(); onStay(); }}>
    <p>{localizedText(en, "pairs.m_879689123cd412fb")}</p>
    <EnterpriseActions aria-label={localizedText(en, "pairs.m_0b547af70a64c52f")}><Button variant="outline" autoFocus onClick={onStay}>{localizedText(en, "pairs.m_b027049e6f119010")}</Button><Button variant="destructive" onClick={onDiscard}>{localizedText(en, "pairs.m_651c688640fa5059")}</Button></EnterpriseActions>
  </dialog>;
}
