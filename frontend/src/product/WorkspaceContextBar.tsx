import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { Button } from '../components/ui/button';
import { useEffect, useId, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { ArrowLeftRight, Building2, ChevronDown, Compass, Ship, TriangleAlert, Wifi, WifiOff } from 'lucide-react';
import { ApiError } from './api';
import type { Session } from './directory-contract';
import { loadWorkspaceContext } from './workspace-context-api';
import type { WorkspaceContext } from './workspace-context-api';
import './workspace-context-bar.css';
import { useWorkspaceRevalidation } from './use-workspace-revalidation';
import { WorkspaceVesselSwitcher } from './WorkspaceVesselSwitcher';
import { forgetVessel, rememberVessel } from './vessel-context-store';
// Same breakpoint as workspace-context-bar.css (47.9375rem): only there is the context collapsed.
const narrowQuery = '(max-width: 47.9375rem)';
function useNarrowContext(): boolean {
    const [narrow, setNarrow] = useState(() => typeof window.matchMedia === 'function' && window.matchMedia(narrowQuery).matches);
    useEffect(() => {
        if (typeof window.matchMedia !== 'function')
            return;
        const query = window.matchMedia(narrowQuery), update = () => setNarrow(query.matches);
        update();
        query.addEventListener?.('change', update);
        return () => query.removeEventListener?.('change', update);
    }, []);
    return narrow;
}
type Props = {
    session: Session | null;
    vessel?: string | null;
    language: AppLocale;
    onNavigate?: (href: string, committed?: () => void) => void;
    /** UAT2 menu v2: kind of the verified selected vehicle (null: none selected), for the menu's vehicle-type filter. */
    onVesselKind?: (kind: 'Ship' | 'Tug' | null) => void;
    /** QA-006: the vessel is the working vessel kept by this tab (vessel-context-store.ts), not one named by the address. */
    remembered?: boolean;
};
export function WorkspaceContextBar(props: Props) {
    const identity = props.session;
    if (!identity?.authenticated || !identity.canRead || !identity.tenantId || !identity.actorId)
        return null;
    // Logout destroys the old cache, even if a later login uses the same IDs.
    return <ScopedWorkspaceContextBar key={`${identity.tenantId}:${identity.actorId}:${props.vessel ?? ''}`} {...props}/>;
}
function ScopedWorkspaceContextBar({ session, vessel = null, language, onNavigate, onVesselKind, remembered = false }: Props) {
    const reportKind = useRef(onVesselKind);
    useEffect(() => { reportKind.current = onVesselKind; });
    const epoch = useWorkspaceRevalidation();
    const tenant = session?.tenantId, actor = session?.actorId;
    const allowed = session?.authenticated === true && session.canRead === true && !!tenant && !!actor;
    const scope = `${tenant}:${actor}:${vessel ?? ''}:${epoch}`;
    const [attempt, retry] = useState(0);
    const [result, setResult] = useState<{
        scope: string;
        owner: Session | null;
        data?: WorkspaceContext;
        error?: number;
    } | null>(null);
    const [online, setOnline] = useState(navigator.onLine);
    const [chooser, setChooser] = useState<{
        owner: Session;
        epoch: number;
    } | null>(null);
    const en = language === 'en';
    const detailsId = useId();
    const narrow = useNarrowContext();
    const [expanded, setExpanded] = useState(false);
    useEffect(() => {
        const update = () => setOnline(navigator.onLine);
        window.addEventListener('online', update);
        window.addEventListener('offline', update);
        return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update); };
    }, []);
    useEffect(() => {
        if (!allowed || !tenant || !actor)
            return;
        if (!navigator.onLine || document.visibilityState === 'hidden')
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        loadWorkspaceContext(tenant, actor, vessel, c.signal).then(data => { if (active) {
            setResult({ scope, owner: session, data });
            reportKind.current?.(data.vessel?.kind ?? null);
            // QA-006: only a vessel the server has just granted becomes the working vessel of this tab.
            if (vessel && data.vessel)
                rememberVessel(tenant, actor, data.vessel.id, data.vessel.kind);
        } })
            .catch(error => { if (active) {
            const status = error instanceof ApiError ? error.status : 0;
            // A kept vessel the reader may no longer see is forgotten; it is never shown or used again.
            if (vessel && (status === 403 || status === 404))
                forgetVessel(vessel);
            setResult({ scope, owner: session, error: status });
        } });
        return () => { active = false; clearTimeout(timer); c.abort(); };
    }, [allowed, tenant, actor, scope, vessel, attempt, session]);
    if (!allowed)
        return null;
    const current = result?.scope === scope && result.owner === session ? result : null;
    // 65.03 paragraph 65 step 6: a vessel the server no longer grants shows a reason and a
    // safe chooser; it never falls back to another vessel or shows the old record's name.
    // A kept (not addressed) vessel that is refused is dropped silently: the bar reloads without it.
    const deniedScope = !!vessel && !remembered && !current?.data && (current?.error === 403 || current?.error === 404);
    const roleText = current?.data ? (current.data.roleContext.state === 'Configured'
        ? current.data.roleContext.roles.map(role => localizedLabel(role, en)).join(' · ')
        : current.data.roleContext.state === 'Missing' ? localizedText(en, "pairs.m_2fd8f713bc6d358f") : localizedText(en, "pairs.m_49138f2831bf4262")) : '';
    const vesselText = current?.data ? (current.data.vessel ? `${current.data.vessel.code} · ${current.data.vessel.name}` : localizedText(en, "pairs.m_a46569aa0232494e")) : '';
    const showData = online && document.visibilityState !== 'hidden' && !!current?.data;
    // DEV-021: one dedicated polite live region holding only the verified context text
    // (vessel, mode, role), so a context arriving after a switch is perceivable without moving
    // focus. The section itself is not live, so the role=status/alert children below are never
    // nested inside another live region.
    const modeText = current?.data?.vessel ? `${localizedText(en, "pairs.m_ed4e66320421b039")}: ${current.data.vessel.kind === 'Ship' ? localizedText(en, "pairs.m_bb1dbfbac5d5c650") : localizedText(en, "pairs.m_306aaabcb4e04a9f")}` : '';
    const companyText = current?.data ? `${localizedText(en, "pairs.m_d9580bbb7b397961")}: ${current.data.company ? `${current.data.company.code} · ${current.data.company.name}` : localizedText(en, "pairs.m_49138f2831bf4262")}` : '';
    const connectionText = online ? localizedText(en, "pairs.m_0772a120920395b6") : localizedText(en, "pairs.m_a24f7431b69a1715");
    const contextLabel = localizedText(en, "pairs.m_8628de1435d643d5");
    // DEV-025 / 65.03 paragraph 48: on a narrow screen the context collapses into one summary
    // button whose accessible name carries the full context (workspace, company, vessel, mode,
    // role, connection). CSS shows it only at <=767px (65.03 paragraph 71); the verified values
    // stay in the polite live region, which is only visually clipped, never removed. While collapsed
    // on a narrow screen the workspace name (already in the summary name) is aria-hidden; the live
    // region stays exposed on purpose so a verified context switch is still announced (trade-off:
    // a virtual-cursor reader may hear company/vessel/mode/role twice; docs/tasks/s2-dev025-01.md).
    // Missing / Unavailable company and role context stay explicit (never hidden or turned into a default role).
    const summaryName = showData ? [`${contextLabel}: ${session?.tenantName ?? ''}`, companyText, vesselText, modeText, `${localizedText(en, "pairs.m_fdbbf279aa546fe7")}: ${roleText}`, connectionText].filter(Boolean).join(' · ') : '';
    const summaryText = current?.data?.vessel ? current.data.vessel.code : current?.data?.company ? current.data.company.name : session?.tenantName ?? '';
    const failure = !online || !current || current.data ? null : current.error === 401 ? localizedText(en, "pairs.m_221de6ea6fc51bb7") : deniedScope ? localizedText(en, "pairs.m_9b1a1deb14aac372")
        : current.error === 403 || current.error === 404 ? localizedText(en, "pairs.m_e738676f907d8b26") : localizedText(en, "pairs.m_e59c3d6f026fb1d7");
    // A context that failed or lost its connection is one warning button, so the bar stays one row at every width (its text shows where it fits).
    // The message itself stays in the page for assistive technology; the button opens it with its steps.
    const problem = online ? failure : localizedText(en, "pairs.m_cdfc48e331f96299"), closed = problem !== null && !expanded;
    return <section className="workspace-global-context" data-problem={problem === null ? undefined : online ? 'failed' : 'offline'} data-open={problem === null ? undefined : String(expanded)}
      onKeyDown={event => { if (problem !== null && expanded && event.key === 'Escape') { event.preventDefault(); setExpanded(false); event.currentTarget.querySelector<HTMLElement>('.context-problem-toggle')?.focus(); } }} aria-label={contextLabel} data-collapsible={showData || undefined} data-expanded={showData ? String(expanded) : undefined}>
    {showData && <button type="button" className="context-summary-toggle" aria-expanded={expanded} aria-controls={detailsId} aria-label={summaryName} onClick={() => setExpanded(value => !value)}>
      {current?.data?.vessel ? <Ship aria-hidden="true"/> : <Building2 aria-hidden="true"/>}<span className="context-summary-text" dir="auto" aria-hidden="true">{summaryText}</span><ChevronDown aria-hidden="true"/>
    </button>}
    {problem !== null && <button type="button" className="context-problem-toggle" aria-expanded={expanded} aria-controls={detailsId} aria-label={problem} title={problem} onClick={() => setExpanded(value => !value)}>
      {online ? <TriangleAlert aria-hidden="true"/> : <WifiOff aria-hidden="true"/>}<span className="context-problem-text" aria-hidden="true">{problem}</span></button>}
    <div id={detailsId} className="context-details">
    <span className="context-workspace" aria-hidden={showData && narrow && !expanded ? true : undefined}>{current?.data && session?.tenantName || (localizedText(en, "pairs.m_e9d69ba1c5c8afd8"))}</span>
    {/* QA-063: a hidden window and a context still loading show nothing; the context refreshes silently when it arrives. */}
    {!online ? <span role="status">{localizedText(en, "pairs.m_cdfc48e331f96299")}</span> : document.visibilityState === 'hidden' || !current ? null : !current.data ? <>
      <span role="alert">{failure}</span>
      {!closed && <Button variant="outline" size="sm" disabled={!online} onClick={() => { setExpanded(false); setResult(null); retry(n => n + 1); }}>{localizedText(en, "pairs.m_d6420ab086c48ebe")}</Button>}
    </> : null}
    <span className="context-live" aria-live="polite" aria-atomic="true">{showData && current?.data && <>
      <span className="context-company"><Building2 aria-hidden="true"/>{localizedText(en, "pairs.m_d9580bbb7b397961")}: <strong>{current.data.company ? `${current.data.company.code} · ${current.data.company.name}` : localizedText(en, "pairs.m_49138f2831bf4262")}</strong></span>
      <span className="context-vessel">{current.data.vessel && <Ship aria-hidden="true"/>}{vesselText}</span>
      {current.data.vessel && <span className="context-mode"><Compass aria-hidden="true"/>{modeText}</span>}
      <span className="context-role">{localizedText(en, "pairs.m_fdbbf279aa546fe7")}: {roleText}</span>
    </>}</span>
    {/* On a narrow screen the connection is a bare dot in the bar; the opened context says it in words. */}
    {showData && narrow && expanded && <span className="context-state"><Wifi aria-hidden="true"/>{connectionText}</span>}
    {onNavigate && (current?.data || deniedScope && !closed) && online && session && <Button variant="outline" size="sm" className="context-switch-trigger" onClick={() => setChooser({ owner: session, epoch })}><ArrowLeftRight aria-hidden="true"/>{deniedScope ? localizedText(en, "pairs.m_5db2b92c3bcc6931") : localizedText(en, "pairs.m_4f3d73f754a89edf")}</Button>}
    </div>
    <span className="context-connection" data-online={online || undefined} title={online ? localizedText(en, "pairs.m_0772a120920395b6") : undefined}>{online ? <Wifi aria-hidden="true"/> : <WifiOff aria-hidden="true"/>}<span className="context-connection-text">{online ? (localizedText(en, "pairs.m_0772a120920395b6")) : (localizedText(en, "pairs.m_a24f7431b69a1715"))}</span></span>
    {chooser?.owner === session && chooser.epoch === epoch && session && onNavigate && createPortal(<WorkspaceVesselSwitcher session={session} vessel={vessel} language={language} onClose={() => setChooser(null)} onNavigate={onNavigate}/>, document.querySelector('.product-shell') ?? document.body)}
  </section>;
}
