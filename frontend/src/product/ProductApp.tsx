import { localizedCopy, localizedText } from "../i18n/messages";
import { useAppLanguage } from "../i18n";
import { EnterpriseChrome } from './EnterpriseChrome';
import { Button } from '../components/ui/button';
import { Plus } from 'lucide-react';
import { VesselAttachments } from './VesselAttachments';
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import * as api from './api';
import './product.css';
import { DirectoryEditor } from './DirectoryEditor';
import type { EditorTarget } from './DirectoryEditor';
import { DraftConfirmation } from './DraftConfirmation';
import { CompliancePassport } from './CompliancePassport';
import { RegulatoryProfile, type ProfileDiscardHandle } from './RegulatoryProfile';
import { editorCopy } from './editor-copy';
import { loginHref, readLocation, useWorkspaceLocation } from './workspace-location';
import { splitFormHref } from './form-target';
import { TodayWorkspace } from './TodayWorkspace';
import { isSeparateWorkspaceDestination } from './workspace-search-api';
import { AuditWorkspace } from './AuditWorkspace';
import { RegulatoryRegister } from './RegulatoryRegister';
import { enterpriseFocusTargets } from './enterprise-focus';
import { EnterprisePageHeader, EnterprisePagination } from './EnterprisePatterns';
import { ListHeader } from './ListHeader';
import { unsavedState, useUnsavedChangesSource } from './unsaved-changes';
import { purgeQualificationRecovery } from './use-qualification-recovery';
import { presentTitle } from '../lib/synthetic-text';
import { cardsCopy } from '../components/cards/cards-copy';
import { Badge } from '../components/ui/badge';
import { navigateTo } from './app-navigation';
import { CompanyGrid } from './CompanyGrid';
import { retireVesselHref, VesselDirectoryGrid } from './VesselDirectoryGrid';
const copy = localizedCopy("ProductApp_tsx_copy");
const routeCopy = localizedCopy("RouteStates_copy");
type State<T> = {
    state: 'loading';
} | {
    state: 'ok';
    data: T;
} | {
    state: 'error';
    status: number;
};
const errorStatus = (error: unknown) => error instanceof api.ApiError ? error.status : 0;
export function ProductApp() {
    const [language, setLanguage] = useAppLanguage();
    const [identity, setIdentity] = useState<State<api.Session>>({ state: 'loading' });
    const [attempt, setAttempt] = useState(0);
    const [identityAttempt, setIdentityAttempt] = useState(0);
    // PO-UAT U-24: null while the workspace grant is being read, so the audit page shows loading, not a missing permission.
    const [auditAllowed, setAuditAllowed] = useState<boolean | null>(null);
    const [regulatory, setRegulatory] = useState(false);
    const [regulatoryWrite, setRegulatoryWrite] = useState(false);
    const [offset, setOffset] = useState(0);
    const [kind, setKind] = useState('');
    const [searchInput, setSearchInput] = useState('');
    const [search, setSearch] = useState('');
    const [records, setRecords] = useState<State<api.Page<api.Company | api.Vessel>>>({ state: 'loading' });
    const [detail, setDetail] = useState<State<api.Company | api.Vessel>>({ state: 'loading' });
    const [editor, setEditor] = useState<EditorTarget | null>(null);
    const [drawer, setDrawer] = useState(false);
    const [offline, setOffline] = useState(!navigator.onLine);
    const [dirty, setDirty] = useState(false);
    const [saving, setSaving] = useState(false);
    const [pendingNavigation, setPendingNavigation] = useState<(() => void) | null>(null);
    const profileDiscard = useRef<ProfileDiscardHandle | null>(null);
    const discardRunning = useRef(false);
    const navigationLive = useRef<{ saving: boolean; pending: (() => void) | null; url: string }>({ saving: false, pending: null, url: '' });
    const registerProfileDiscard = useCallback((handle: ProfileDiscardHandle) => {
        profileDiscard.current = handle;
        return () => { if (profileDiscard.current === handle) profileDiscard.current = null; };
    }, []);
    const profileSaving = useCallback((value: boolean) => { navigationLive.current.saving = value; setSaving(value); }, []);
    const [notice, setNotice] = useState('');
    const [profileInstance, setProfileInstance] = useState(0);
    const t = copy[language];
    const et = editorCopy[language];
    const guard = (action: () => void) => {
        if (saving || navigationLive.current.saving)
            return;
        if (dirty) {
            setDrawer(false);
            navigationLive.current.pending = action;
            setPendingNavigation(() => action);
        }
        else
            action();
    };
    useUnsavedChangesSource(() => unsavedState(dirty, saving || navigationLive.current.saving));
    const closeEditor = () => { setEditor(null); setDirty(false); setProfileInstance(v => v + 1); };
    const { route, move } = useWorkspaceLocation(guard, () => { closeEditor(); setDrawer(false); setDetail({ state: 'loading' }); setRecords({ state: 'loading' }); setOffset(0); setSearch(''); setSearchInput(''); setAttempt(v => v + 1); document.getElementById('product-main')?.focus(); });
    const tab = route.tab;
    const selected = route.selected;
    const onboardingOpen = route.onboarding === true;
    const passportOpen = route.passport === true;
    const profileOpen = route.profile || onboardingOpen;
    useLayoutEffect(() => { navigationLive.current = { saving, pending: pendingNavigation, url: window.location.pathname+window.location.search }; });
    async function discardPendingNavigation() {
        if (navigationLive.current.saving || discardRunning.current) return;
        const action = navigationLive.current.pending, original = profileDiscard.current;
        if (!action) return;
        const url = navigationLive.current.url, context = original?.context;
        discardRunning.current = true;
        try {
            if (profileOpen) {
                const canRelease = () => profileDiscard.current === original && original?.context === context &&
                    navigationLive.current.pending === action && navigationLive.current.url === url && window.location.pathname+window.location.search === url;
                if (!original || !await original.discard(canRelease)) return;
                const current = navigationLive.current;
                if (profileDiscard.current !== original || original.context !== context || current.pending !== action || current.saving ||
                    current.url !== url || window.location.pathname+window.location.search !== url || !original.canLeave()) return;
            } else if (navigationLive.current.saving || navigationLive.current.pending !== action) return;
            setPendingNavigation(null); closeEditor(); action();
        } finally { discardRunning.current = false; }
    }
    // UAT5-SCREENS-20261207: companies use the grid with a side panel; their editor opens in the panel beside the list.
    const companyGrid = tab === 'companies';
    const formMode = editor !== null && !companyGrid || (profileOpen || passportOpen) && selected !== null && tab === 'fleet';
    const fleetGrid = tab === 'fleet' && !selected && !formMode;
    const registerTab = tab === 'sources' || tab === 'requirements';
    const setSelected = (id: string | null) => move({ tab, selected: id, profile: false });
    const setTab = (value: typeof tab) => move({ tab: value, selected: null, profile: false });
    const user = identity.state === 'ok' ? identity.data : null;
    const canRead = user?.authenticated === true && user.canRead;
    const heading = registerTab ? localizedText(language, tab === 'sources' ? 'pairs.m_d52797a6e362de20' : 'pairs.m_d6ad4bb19c60b2b2') : canRead && !route.invalid && (tab !== 'companies' || user?.canReadCompanies) && (tab !== 'audit' || auditAllowed !== false) ? (onboardingOpen ? (localizedText(language, "pairs.m_372d69a18a20b71d")) : passportOpen ? (localizedText(language, "pairs.m_79a9c76a3213e157")) : t[tab]) : t.tenant;
    const canCreateRecord = !formMode && canRead && !route.invalid && !registerTab && tab !== 'today' && tab !== 'audit' && user?.canCreate && (tab !== 'companies' || user.canReadCompanies);
    useEffect(() => {
        if (!canRead || route.invalid)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        api.request<{
            destinations: {
                key: string;
                href: string;
            }[];
            canWriteRegulatory: boolean;
        }>('workspace', c.signal).then(value => {
            if (active) {
                setRegulatory(Array.isArray(value?.destinations) && value.destinations.some(d => d.key === 'sources' && d.href === '/app/sources'));
                setRegulatoryWrite(value.canWriteRegulatory === true);
                setAuditAllowed(Array.isArray(value?.destinations) && value.destinations.some(d => d.key === 'audit' && d.href === '/app/audit'));
                // DESIGN-02: /app opens Bugün; only a caller without the Bugün destination falls back to the fleet list.
                if (window.location.pathname === '/app' && Array.isArray(value?.destinations) && !value.destinations.some(d => d.key === 'today'))
                    move({ tab: 'fleet', selected: null, profile: false }, true);
            }
        }).catch(() => { if (active) {
            setRegulatory(false);
            setRegulatoryWrite(false);
            setAuditAllowed(false);
        } });
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [canRead, route.invalid, identityAttempt, move]);
    useEffect(() => {
        const update = () => setOffline(!navigator.onLine);
        window.addEventListener('online', update);
        window.addEventListener('offline', update);
        const unload = (event: BeforeUnloadEvent) => { if (dirty || saving)
            event.preventDefault(); };
        window.addEventListener('beforeunload', unload);
        return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update); window.removeEventListener('beforeunload', unload); };
    }, [dirty, saving]);
    useEffect(() => {
        const key = (event: KeyboardEvent) => {
            if (event.key === 'Escape')
                setDrawer(false);
        };
        window.addEventListener('keydown', key);
        return () => window.removeEventListener('keydown', key);
    }, [user?.canSearch]);
    useEffect(() => {
        if (!drawer)
            return;
        // Native inert can withdraw focus from the header before this effect runs.
        const previous = document.querySelector<HTMLElement>('button[aria-controls="workspace-navigation"]') ?? document.activeElement as HTMLElement | null;
        const nav = document.getElementById('workspace-navigation')!;
        const elements = () => enterpriseFocusTargets(nav);
        elements()[0]?.focus();
        const trap = (event: KeyboardEvent) => {
            if (event.key !== 'Tab')
                return;
            const items = elements();
            const first = items[0];
            const last = items.at(-1);
            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last?.focus();
            }
            if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first?.focus();
            }
        };
        nav.addEventListener('keydown', trap);
        return () => { nav.removeEventListener('keydown', trap); if (previous?.isConnected)
            previous.focus(); };
    }, [drawer]);
    useEffect(() => { document.title = `POSEIDON · ${heading}`; }, [language, heading]);
    useEffect(() => {
        const controller = new AbortController();
        let active = true;
        const timeout = setTimeout(() => { controller.abort(); }, 10000);
        api.session(controller.signal).then(data => { if (active) {
            // S3 gate B1: a tab's UNKNOWN qualification envelopes never outlive their owner.
            // Any other (or no) authenticated tenant/actor removes every other owner's record.
            purgeQualificationRecovery(data.authenticated && data.tenantId && data.actorId ? `${data.tenantId.toLowerCase()}/${data.actorId.toLowerCase()}` : null);
            setIdentity({ state: 'ok', data });
        } }).catch(error => { if (active)
            setIdentity({ state: 'error', status: errorStatus(error) }); });
        return () => { active = false; clearTimeout(timeout); controller.abort(); };
    }, [identityAttempt, move]);
    useEffect(() => {
        if (tab === 'audit' || tab === 'today' || registerTab || !canRead || route.invalid || (tab === 'companies' && !user?.canReadCompanies))
            return;
        const controller = new AbortController();
        let active = true;
        const timeout = setTimeout(() => { controller.abort(); }, 10000);
        const request = tab === 'companies' ? api.companies(offset, controller.signal, search) : api.vessels(offset, kind, controller.signal, search);
        request.then(data => { if (active)
            setRecords({ state: 'ok', data }); }).catch(error => { if (active)
            setRecords({ state: 'error', status: errorStatus(error) }); });
        return () => { active = false; clearTimeout(timeout); controller.abort(); };
    }, [canRead, user?.canReadCompanies, route.invalid, tab, registerTab, offset, kind, search, attempt]);
    useEffect(() => {
        if (tab === 'audit' || tab === 'today' || registerTab || !selected || !canRead || (tab === 'companies' && !user?.canReadCompanies))
            return;
        const controller = new AbortController();
        let active = true;
        const timeout = setTimeout(() => controller.abort(), 10000);
        const request = tab === 'companies' ? api.company(selected, controller.signal) : api.vessel(selected, controller.signal);
        request.then(data => { if (active)
            setDetail({ state: 'ok', data }); }).catch(error => { if (active)
            setDetail({ state: 'error', status: errorStatus(error) }); });
        return () => { active = false; clearTimeout(timeout); controller.abort(); };
    }, [selected, tab, registerTab, canRead, user?.canReadCompanies, attempt]);
    useEffect(() => {
        if (!companyGrid && !fleetGrid)
            return;
        // The grid searches on the server (code or name) a moment after typing stops.
        const timer = setTimeout(() => { const next = searchInput.trim(); if (next !== search) { setSearch(next); setOffset(0); } }, 350);
        return () => clearTimeout(timer);
    }, [companyGrid, fleetGrid, searchInput, search]);
    const message = (status: number) => status === 401 ? t.expired : status === 403 ? t.forbidden : status === 404 ? t.empty : t.unavailable;
    const retry = () => { setIdentity({ state: 'loading' }); setIdentityAttempt(v => v + 1); setRecords({ state: 'loading' }); setDetail({ state: 'loading' }); setAttempt(v => v + 1); };
    const navigate = (value: typeof tab) => { if (value === tab && !selected) {
        setDrawer(false);
        return;
    } ; guard(() => { closeEditor(); setDrawer(false); setNotice(''); setTab(value); setSearch(''); setSearchInput(''); setOffset(0); setRecords({ state: 'loading' }); setAttempt(v => v + 1); document.getElementById('product-main')?.focus(); }); };
    const openCreate = () => guard(() => { closeEditor(); move({ tab, selected: null, profile: false }); setNotice(''); setEditor({ instanceKey: crypto.randomUUID(), resource: tab === 'companies' ? 'companies' : 'vessels' }); });
    const follow = (href: string, committed?: () => void) => {
        if (/^\/app\/tug-job-detail\/[0-9a-f-]{36}\?vessel=[0-9a-f-]{36}$/.test(href) || /^\/app\/maintenance-plan\/[0-9a-f-]{36}\?id=[0-9a-f-]{36}$/.test(href) || isSeparateWorkspaceDestination(href.split('?')[0]) || /^\/app\/(crew-roster|crew-certificates|training-position-matrix|safe-manning|equipment-hierarchy|maintenance-plan|excel-migration)\/[0-9a-f-]{36}$/.test(href)) {
            guard(() => { committed?.(); closeEditor(); navigateTo(href); });
            return;
        }
        // PO6-A: a row menu asks for a form with `#edit` (formHref). The address itself is read without it, and the form part is put back
        // after the move, so the register opens the record with its fields instead of refusing the address and doing nothing.
        const { address, form } = splitFormHref(href), next = readLocation(address);
        if (next.invalid || (next.tab === 'companies' && !user?.canReadCompanies))
            return;
        guard(() => { committed?.(); closeEditor(); move(next); if (form) window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search + form); setDrawer(false); setDetail({ state: 'loading' }); setRecords({ state: 'loading' }); setOffset(0); setSearch(''); setSearchInput(''); setAttempt(v => v + 1); document.getElementById('product-main')?.focus(); });
    };
    // DESIGN-02 (Detail.dc.html): an open vessel is a record page: its title, its record actions in the title row (no "new
    // record" on a record page), the key facts once, then stacked section cards.
    const vesselRecord = !formMode && tab === 'fleet' && selected && detail.state === 'ok' && 'kind' in detail.data ? detail.data : null;
    const vesselActions = vesselRecord ? <>
      <Button variant="outline" size="sm" disabled={saving} onClick={() => guard(() => { closeEditor(); move({ tab, selected, profile: true }); })}>{localizedText(language, "pairs.m_e2ecd6fd41f42570")}</Button>
      <Button variant="outline" size="sm" disabled={saving} onClick={() => guard(() => { closeEditor(); move({ tab, selected, profile: false, onboarding: true }); })}>{localizedText(language, "pairs.m_372d69a18a20b71d")}</Button>
      <Button variant="outline" size="sm" disabled={saving} onClick={() => guard(() => { closeEditor(); move({ tab, selected, profile: false, passport: true }); })}>{localizedText(language, "pairs.m_79a9c76a3213e157")}</Button>
      {vesselRecord.canEdit && <Button variant="outline" size="sm" disabled={saving} onClick={() => guard(() => { closeEditor(); move({ tab, selected, profile: false }); setEditor({ instanceKey: crypto.randomUUID(), resource: 'vessels', record: vesselRecord }); })}>{et.edit}</Button>}
    </> : null;
    return <div className="product-shell enterprise-shell" onClickCapture={event => {
            const anchor = (event.target as HTMLElement).closest('a');
            if (anchor?.closest('.workspace-search') || anchor?.closest('.enterprise-brand'))
                return;
            if (anchor && !anchor.getAttribute('href')?.startsWith('#') && (dirty || saving)) {
                event.preventDefault();
                event.stopPropagation();
                const url = new URL(anchor.href);
                if (url.origin === window.location.origin && !readLocation(url.pathname).invalid)
                    follow(url.pathname + url.search);
                else
                    guard(() => { navigateTo(anchor.href); });
            }
        }}>
    <EnterpriseChrome session={route.invalid ? null : user} vessel={tab === 'fleet' || tab === 'today' ? selected : null} language={language} onLanguageChange={setLanguage} onNavigate={follow} title={heading} record={vesselRecord ? presentTitle(vesselRecord.name) : null} mainId="product-main" drawer={drawer} onDrawerChange={setDrawer} parentManagesFocus guardSignOut={action => guard(action)}/>
    <main id="product-main" tabIndex={-1} inert={drawer}>

      {fleetGrid ? <ListHeader language={language} title={heading} description={t.intro} onRefresh={canRead ? () => { setRecords({ state: 'loading' }); setAttempt(v => v + 1); } : undefined} refreshDisabled={saving || offline}/>
        : <EnterprisePageHeader title={vesselRecord ? presentTitle(vesselRecord.name) : heading} description={passportOpen ? (localizedText(language, "pairs.m_28f9d1d3c71cf16c")) : formMode ? (localizedText(language, "pairs.m_39eb1567220082da")) : t.intro} actionsLabel={localizedText(language, "pairs.m_18eedcbac7ec94d9")} actions={vesselRecord ? vesselActions : canCreateRecord && tab !== 'fleet' ? <Button disabled={saving} onClick={openCreate}><Plus aria-hidden="true"/>{et.create}</Button> : (profileOpen || passportOpen) && selected && canRead ? <Button variant="outline" disabled={saving} onClick={() => guard(() => { closeEditor(); move({ tab, selected, profile: false }); })}>{localizedText(language, "pairs.m_09d51047be4de855")}</Button> : undefined}/>}
      {offline && <p role="alert">{localizedText(language, "pairs.m_e1c3d24f45c01d66")}</p>}

      {/* PO-UAT U-09: an address without a screen is "not found"; only a real missing grant says "no access". */}
      {canRead && route.invalid && <div role="alert" data-testid="route-not-found"><p>{routeCopy[language].notFoundTitle}</p><p>{routeCopy[language].notFoundBody}</p></div>}
      {canRead && !route.invalid && tab === 'companies' && !user?.canReadCompanies && <p role="alert">{t.forbidden}</p>}
      {canRead && formMode && tab === 'fleet' && selected && detail.state === 'ok' && 'kind' in detail.data && <div className="enterprise-form-context"><span>{localizedText(language, "pairs.m_cef97d4feef8c441")}: <strong>{detail.data.kind === 'Ship' ? t.ship : t.tug} · {presentTitle(detail.data.name)}</strong></span><Button variant="ghost" disabled={saving} onClick={() => navigate('fleet')}>{localizedText(language, "pairs.m_152af425824e88bf")}</Button></div>}
      {identity.state === 'loading' && <p role="status">{t.loading}</p>}
      {identity.state === 'error' && <div role="alert"><p>{message(identity.status)}</p><Button variant="outline" onClick={() => guard(() => { closeEditor(); retry(); })}>{t.retry}</Button></div>}
      {/* DESIGN-01: the signed-in workspace and sign out live in the top bar's user menu; this section only speaks when there is
          something to say (setup, signed out, no access, a failed sign-out or sign-in). */}
      {user && (user.setupRequired || !user.authenticated || !user.canRead || new URLSearchParams(window.location.search).has('auth')) && <section className={formMode ? 'enterprise-session-compact' : 'product-session'} aria-label={t.identity}>
        {user.setupRequired ? <p role="status">{t.setup}</p> : !user.authenticated ? <><p>{t.expired}</p><a className="primary-button" href={loginHref()}>{t.signin}</a></> : null}
        {user.authenticated && !user.canRead && <p role="alert">{t.forbidden}</p>}
        {new URLSearchParams(window.location.search).has('auth') && <p role="alert" data-auth={new URLSearchParams(window.location.search).get('auth') === 'request_limit' ? 'request_limit' : 'failed'}>{new URLSearchParams(window.location.search).get('auth') === 'request_limit' ? t.signinLimited : t.failed}</p>}
      </section>}
      {pendingNavigation && <DraftConfirmation language={language} onStay={() => { navigationLive.current.pending = null; setPendingNavigation(null); }} onDiscard={() => void discardPendingNavigation()}/>}
      {canRead && !route.invalid && tab === 'audit' && <AuditWorkspace key={`${user?.tenantId}:${user?.actorId}:${selected}:${route.query ?? ''}`} language={language} selected={selected} query={route.query} allowed={auditAllowed} onNavigate={follow}/>}
      {canRead && !route.invalid && tab === 'today' && <TodayWorkspace key={selected ?? 'select'} id={selected} language={language} offline={offline} onNavigate={follow}/>}
      {canRead && regulatory && tab === 'today' && <p><a href="/app/sources" onClick={e => { e.preventDefault(); follow('/app/sources'); }}>{localizedText(language, "pairs.m_feecca63cf4fe395")}</a></p>}
      {canRead && !route.invalid && registerTab && <RegulatoryRegister owner={user?.tenantId && user.actorId ? `${user.tenantId.toLowerCase()}/${user.actorId.toLowerCase()}` : null} key={`${tab}-${selected}-${profileInstance}`} kind={tab === 'sources' ? 'sources' : 'requirements'} id={selected} language={language} csrf={user!.csrfToken} canWrite={regulatoryWrite} offline={offline} onDirty={setDirty} onSaving={setSaving} onNavigate={follow}/>}
      {canRead && !registerTab && tab !== 'audit' && tab !== 'today' && !route.invalid && (tab !== 'companies' || user?.canReadCompanies) && <>
        {notice && <p role="status" className="directory-notice">{notice}</p>}
        {companyGrid && user && <CompanyGrid language={language} csrf={user.csrfToken} records={records as State<api.Page<api.Company>>} detail={selected ? detail as State<api.Company> : null}
          selected={selected} searchInput={searchInput} onSearchInput={setSearchInput} offset={offset} saving={saving} creating={!!editor && !editor.record}
          onPage={value => guard(() => { closeEditor(); setOffset(value); setRecords({ state: 'loading' }); setSelected(null); })}
          onSelect={id => { if (selected !== id || editor) guard(() => { closeEditor(); setSelected(id); setDetail({ state: 'loading' }); }); }}
          onClose={() => guard(() => { closeEditor(); setSelected(null); })} onRetry={() => guard(() => { closeEditor(); retry(); })}
          onEdit={record => guard(() => { closeEditor(); setNotice(''); setEditor({ instanceKey: crypto.randomUUID(), resource: 'companies', record }); })}
          onChanged={() => { setDetail({ state: 'loading' }); setAttempt(v => v + 1); }} emptyText={t.empty}
          failure={status => <div role="alert"><p>{message(status)}</p>{status === 401 ? <a href={loginHref()}>{t.signin}</a> : <Button variant="outline" onClick={() => guard(() => { closeEditor(); retry(); })}>{t.retry}</Button>}</div>}
          editor={editor ? <DirectoryEditor key={editor.instanceKey} target={editor} language={language} csrf={user.csrfToken} onDirty={setDirty} onSaving={setSaving} onCancel={() => guard(closeEditor)} onReload={() => guard(() => { closeEditor(); setDetail({ state: 'loading' }); setAttempt(v => v + 1); })} onSaved={record => { closeEditor(); setSelected(record.id); setDetail({ state: 'loading' }); setRecords({ state: 'loading' }); setOffset(0); setNotice(et.saved); setAttempt(v => v + 1); }}/> : null}/>}
        {editor && user && !companyGrid && <DirectoryEditor key={editor.instanceKey} target={editor} language={language} csrf={user.csrfToken} onDirty={setDirty} onSaving={setSaving} onCancel={() => guard(closeEditor)} onReload={() => guard(() => { closeEditor(); setDetail({ state: 'loading' }); setAttempt(v => v + 1); })} onSaved={record => { closeEditor(); setSelected(record.id); setDetail({ state: 'loading' }); setRecords({ state: 'loading' }); setOffset(0); setNotice(et.saved); setAttempt(v => v + 1); }}/>}

        {/* UX-OPS-GRID: the fleet opens on the standard grid; a failed read speaks in its place. */}
        {fleetGrid && (records.state === 'error' ? <div role="alert"><p>{message(records.status)}</p>{records.status === 401 ? <a href={loginHref()}>{t.signin}</a> : <Button variant="outline" onClick={() => guard(() => { closeEditor(); retry(); })}>{t.retry}</Button>}</div>
          : <section aria-label={t.fleet}><VesselDirectoryGrid language={language} t={{ ...t, create: et.create }} rows={records.state === 'ok' ? records.data.items as api.Vessel[] : []} loading={records.state === 'loading'} search={searchInput} kind={kind} page={offset / 25 + 1}
            hasMore={records.state === 'ok' && records.data.hasMore} disabled={saving} canCreate={user?.canCreate === true} onSearch={setSearchInput}
            onKind={value => { setKind(value); setOffset(0); setRecords({ state: 'loading' }); }} onPage={page => { setOffset((page - 1) * 25); setRecords({ state: 'loading' }); }}
            onCreate={openCreate} onView={row => guard(() => { closeEditor(); setSelected(row.id); setDetail({ state: 'loading' }); })}
            onEdit={row => guard(() => { closeEditor(); setNotice(''); setEditor({ instanceKey: crypto.randomUUID(), resource: 'vessels', record: row }); })}
            onRetire={row => guard(() => { closeEditor(); navigateTo(retireVesselHref(row.id)); })}
            footer={<EnterprisePagination label={localizedText(language, "pairs.m_93e6768be40ac541")} previous={t.previous} next={t.next} previousDisabled={offset === 0 || records.state !== 'ok'} nextDisabled={records.state !== 'ok' || !records.data.hasMore} onPrevious={() => { setOffset(v => Math.max(0, v - 25)); setRecords({ state: 'loading' }); }} onNext={() => { setOffset(v => v + 25); setRecords({ state: 'loading' }); }}>{t.page} {offset / 25 + 1}</EnterprisePagination>}/></section>)}
        {/* DESIGN-02 (Detail.dc.html): the open vessel's key facts as one strip (no repeated details card); the profile stays
            declared and unverified. Loading and failures of the record speak in the same region. */}
        {selected && !companyGrid && (!formMode || (profileOpen || passportOpen) && detail.state !== 'ok') && <section className={vesselRecord ? 'product-detail erp-detail-facts' : 'product-detail'} aria-label={t.details}>{detail.state === 'loading' ? <p role="status">{t.loading}</p> : detail.state === 'error' ? <div role="alert"><p>{message(detail.status)}</p><Button variant="outline" onClick={() => guard(() => { closeEditor(); retry(); })}>{t.retry}</Button></div> : <dl className="erp-facts" data-testid="fleet-vessel-card">
          <div><dt>{t.code}</dt><dd>{detail.data.code}</dd></div><div><dt>{t.name}</dt><dd>{presentTitle(detail.data.name)}</dd></div>
          {'kind' in detail.data && <div><dt>{t.kind}</dt><dd>{detail.data.kind === 'Tug' ? t.tug : t.ship}</dd></div>}
          {'kind' in detail.data && <div><dt>{cardsCopy[language].vesselInfo}</dt><dd><Badge tone="unknown">{cardsCopy[language].profileUnverified}</Badge></dd></div>}
        </dl>}</section>}
        {/* The vessel's other workspaces are grouped in one related card, not a row of buttons. */}
        {vesselRecord && user && <nav className="erp-section-card erp-related" aria-labelledby="vessel-related-heading"><h2 id="vessel-related-heading">{localizedText(language, "pairs.m_bd26c39cdffd99c5")}</h2><ul>
          <li><a href={`/app/excel-migration/${selected}`}>{localizedText(language, "pairs.m_f1779f35acec39d7")}</a></li>
          <li><a href={`/app/equipment-hierarchy/${selected}`}>{localizedText(language, "pairs.m_6c4fb9c1511200f9")}</a></li>
          <li><a href={`/app/crew-roster/${selected}`}>{localizedText(language, "pairs.m_055ca5840cae3a74")}</a></li>
        </ul></nav>}
        {selected && tab === 'fleet' && user && detail.state === 'ok' && !profileOpen && !passportOpen && !editor && <VesselAttachments key={`${user.tenantId}:${user.actorId}:${selected}`} vessel={selected} language={language} csrf={user.csrfToken} onDirty={setDirty} onSaving={setSaving}/>}
        {profileOpen && selected && tab === 'fleet' && user && detail.state === 'ok' && <RegulatoryProfile onRegisterDiscard={registerProfileDiscard} owner={user.tenantId && user.actorId ? `${user.tenantId.toLowerCase()}/${user.actorId.toLowerCase()}` : null} offline={offline} key={`${selected}-${profileInstance}`} id={selected} language={language} journey={onboardingOpen ? 'onboarding' : 'profile'} fieldProvenance criticalStates csrf={user.csrfToken} onDirty={setDirty} onSaving={profileSaving}/>}
        {passportOpen && selected && tab === 'fleet' && user && detail.state === 'ok' && <CompliancePassport key={`${user.tenantId}:${user.actorId}:${selected}`} vessel={selected} language={language} onNavigate={follow} csrf={user.csrfToken}/>}
      </>}
    </main>
  </div>;
}
