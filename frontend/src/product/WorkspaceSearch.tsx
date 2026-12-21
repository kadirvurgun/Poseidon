import { localizedCopy, localizedText, localizedTuple } from "../i18n/messages";
import { Search, X, CornerDownLeft, LayoutGrid, History } from 'lucide-react';
import { clearRecentScreens, readRecentScreens } from './recent-screens';
import { foldMenuText } from './EnterpriseSidebarNav';
import { lensLabels } from './workspace-lens-api';
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useId, useRef, useState } from 'react';
import type { KeyboardEvent as ReactKeyboardEvent } from 'react';
import { ApiError } from './api';
import { searchWorkspace, searchMaxOffset } from './workspace-search-api';
import type { SearchPage } from './workspace-search-api';
import { useWorkspaceRevalidation } from './use-workspace-revalidation';
const paletteCopy = localizedCopy('DesignShell_tsx_copy');
const menuCopy = localizedCopy('DesignMenu_tsx_copy');
/** DESIGN-D4 (Arama): scope chips limited to the kinds the workspace search API returns (screens; ships and tugs). */
export type SearchScope = 'all' | 'screens' | 'vessels';
const scopes: readonly SearchScope[] = ['all', 'screens', 'vessels'];
/** An authorized menu destination the palette may offer (already projected by the server; never widened here). */
/** UAT2 menu v2: `terms` also find the screen (former menu names, analysis names); `hint` says where it lives now. */
export type PaletteScreen = { key: string; label: string; href: string; hint?: string; terms?: readonly string[] };
const maxScreenMatches = 8;
type Props = {
    language: AppLocale;
    /** DESIGN-SHELL-20261205 (Arama): authorized menu screens filtered locally as the user types. */
    screens?: ReadonlyArray<PaletteScreen>;
    onNavigate: (href: string) => void;
    onClose: () => void;
    authorization: 'allowed' | 'pending' | 'denied' | 'unavailable';
    grant: object | null;
    onRetryAuthorization: () => void;
};
export function WorkspaceSearch({ language, onNavigate, onClose, authorization, grant, onRetryAuthorization, screens = [] }: Props) {
    const en = language === 'en';
    const p = paletteCopy[language], m = menuCopy[language];
    const [scope, setScope] = useState<SearchScope>('all');
    // Recently used screens of this device, shown only while they are still among the caller's authorized screens.
    const [recentKeys, setRecentKeys] = useState(readRecentScreens);
    const listId = useId();
    const [active, setActive] = useState(-1);
    const epoch = useWorkspaceRevalidation();
    const [loadedEpoch, setLoadedEpoch] = useState(-1);
    const [loadedGrant, setLoadedGrant] = useState<object | null>(null);
    const allowed = authorization === 'allowed' && typeof grant === 'object' && grant !== null && !Array.isArray(grant);
    // DEV-022: every authorized destination gets its localized menu label (never the raw route key).
    const destinationLabels: Record<string, string> = { ...Object.fromEntries(Object.entries(lensLabels).map(([key, label]) => [key, localizedTuple(label, en, 1)])), today: localizedText(en, "pairs.m_14d5741b2e6e2585"), fleet: localizedText(en, "pairs.m_624c9bbf6ccfa3dd"), companies: localizedText(en, "pairs.m_3ff4996c5348b429"), sources: localizedText(en, "pairs.m_d52797a6e362de20"), requirements: localizedText(en, "pairs.m_d6ad4bb19c60b2b2"), audit: localizedText(en, "pairs.m_9f8662ba28b5b4fc"), 'tug-command': localizedText(en, "pairs.m_8d10fb1a220cd756"), 'tug-job-board': localizedText(en, "pairs.m_326009e7c4fb72c6"), 'tug-job-intake': localizedText(en, "pairs.m_ba8de4826f405e02"), 'tug-assignment': localizedText(en, "pairs.m_e933a2eb7a19d5c1"), 'tug-readiness': localizedText(en, "pairs.m_ea1a685b360fc1b6"), 'tug-equipment-readiness': localizedText(en, "pairs.m_5151864934be8fa1"), 'tug-crew-readiness': localizedText(en, "pairs.m_13bb4091a158976a"), 'tug-weather': localizedText(en, "pairs.m_a7e2000000000001"), 'system-health': localizedText(en, "pairs.m_4e40e458d82d0a06"), 'notification-escalation': localizedText(en, "pairs.m_11fcfe7e5ea66ca5"), 'offline-conflict-center': localizedText(en, "pairs.m_494839deca172186"), 'offline-policy-settings': localizedText(en, "pairs.m_0ff0900000000001") };
    const dialog = useRef<HTMLDialogElement>(null);
    const [query, setQuery] = useState('');
    const [search, setSearch] = useState('');
    const [offset, setOffset] = useState(0);
    const [attempt, setAttempt] = useState(0);
    const [state, setState] = useState<SearchPage | null>(null);
    const [failure, setFailure] = useState<number | null>(null);
    const [offline, setOffline] = useState(!navigator.onLine);
    const errorNode = useRef<HTMLDivElement>(null);
    useEffect(() => {
        const connection = () => {
            setState(null);
            setFailure(null);
            setOffline(!navigator.onLine);
            setAttempt(v => v + 1);
        };
        window.addEventListener('online', connection);
        window.addEventListener('offline', connection);
        return () => { window.removeEventListener('online', connection); window.removeEventListener('offline', connection); };
    }, []);
    useEffect(() => { if (failure !== null)
        errorNode.current?.focus(); }, [failure]);
    useEffect(() => {
        const previous = document.activeElement as HTMLElement | null;
        const node = dialog.current;
        node?.showModal();
        return () => { node?.close(); if (previous?.isConnected)
            previous.focus(); };
    }, []);
    useEffect(() => {
        if (!allowed || offline || document.visibilityState === 'hidden')
            return;
        const controller = new AbortController();
        let active = true;
        const timeout = setTimeout(() => controller.abort(), 10000);
        searchWorkspace(search, offset, controller.signal)
            .then(value => {
            if (active) {
                setFailure(null);
                setState(value);
                setLoadedEpoch(epoch);
                setLoadedGrant(grant);
            }
        }).catch(error => { if (active) {
            setState(null);
            setFailure(error instanceof ApiError ? error.status : 0);
            setLoadedGrant(grant);
        } });
        return () => { active = false; clearTimeout(timeout); controller.abort(); };
    }, [search, offset, attempt, offline, epoch, allowed, grant]);
    const reload = (next: number) => { setState(null); setFailure(null); setOffset(next); setAttempt(v => v + 1); };
    // Local, presentation-only screen filter over the authorized menu (same folding as the sidebar filter).
    const needle = allowed ? foldMenuText(query, language) : '';
    const recent = allowed && !needle && scope !== 'vessels' ? recentKeys.flatMap(key => screens.filter(screen => screen.key === key)) : [];
    const matches = needle && scope !== 'vessels' ? screens.filter(screen => [screen.label, ...(screen.terms ?? [])].some(term => foldMenuText(term, language).includes(needle))).slice(0, maxScreenMatches)
        : recent;
    const listedRecords = state ? state.items.filter(item => scope === 'all' || (scope === 'screens' ? item.kind === 'Destination' : item.kind !== 'Destination')) : [];
    const current = active < matches.length ? active : -1;
    const optionId = (index: number) => `${listId}-option-${index}`;
    const onQueryKey = (event: ReactKeyboardEvent<HTMLInputElement>) => {
        if (!matches.length) return;
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            // ArrowDown walks the screens and returns to the field after the last; ArrowUp walks back.
            setActive(event.key === 'ArrowDown' ? (current < matches.length - 1 ? current + 1 : -1) : (current === -1 ? matches.length - 1 : current - 1));
        }
        else if (event.key === 'Enter' && current >= 0) {
            // Enter opens the highlighted screen; without a highlighted screen Enter keeps searching records.
            event.preventDefault();
            onNavigate(matches[current].href);
        }
    };
    return <dialog className="workspace-search command-palette" ref={dialog} aria-labelledby="workspace-search-title" onCancel={e => { e.preventDefault(); onClose(); }}>
    <div className="command-palette-head">
      <h2 id="workspace-search-title">{localizedText(en, "pairs.m_a959c1a640f4b9b6")}</h2>
      <button type="button" className="command-palette-close" aria-label={localizedText(en, "pairs.m_99627faa6a096fa8")} title={localizedText(en, "pairs.m_99627faa6a096fa8")} onClick={onClose}><X aria-hidden="true"/></button>
    </div>
    <form className="command-palette-form" onSubmit={e => { e.preventDefault(); if (!offline && allowed) {
        setSearch(query.trim());
        reload(0);
    } }}>
      <Search aria-hidden="true"/>
      <label htmlFor="workspace-query" className="sr-only">{localizedText(en, "pairs.m_cb7d56f4882153fc")}</label>
      <input autoFocus id="workspace-query" type="search" maxLength={100} value={query} placeholder={p.placeholder} autoComplete="off" spellCheck={false}
        aria-controls={matches.length ? listId : undefined} aria-activedescendant={current >= 0 ? optionId(current) : undefined} aria-autocomplete={screens.length ? 'list' : undefined}
        onChange={e => { setQuery(e.target.value); setActive(-1); }} onKeyDown={onQueryKey}/>
      <button disabled={offline || !allowed}>{localizedText(en, "pairs.m_f9903f43e53b0bd3")}</button>
    </form>
    {allowed && <div className="command-palette-scopes" role="group" aria-label={m.scopeLabel}>{scopes.map(value => <button key={value} type="button" aria-pressed={scope === value} onClick={() => { setScope(value); setActive(-1); }}>
      {value === 'all' ? m.scopeAll : value === 'screens' ? m.scopeScreens : m.scopeVessels}</button>)}</div>}
    <div className="command-palette-body">
    {!needle && recent.length > 0 && <>
      <div className="command-palette-group-row"><p className="command-palette-group" id={`${listId}-label`}>{m.recent}</p>
        <button type="button" className="command-palette-clear" onClick={() => { clearRecentScreens(); setRecentKeys([]); setActive(-1); }}>{m.clearRecent}</button></div>
      <ul id={listId} role="listbox" aria-labelledby={`${listId}-label`} aria-describedby={`${listId}-recent-note`} className="command-palette-options">{recent.map((screen, index) => <li key={screen.key} id={optionId(index)} role="option" aria-selected={index === current} className="command-palette-option" data-navigation-key={screen.key}
        onMouseDown={event => event.preventDefault()} onMouseEnter={() => setActive(index)} onClick={() => onNavigate(screen.href)}>
        <span className="command-palette-tile" aria-hidden="true"><History/></span><span>{screen.label}</span>{index === current && <kbd aria-hidden="true"><CornerDownLeft size={12}/></kbd>}
      </li>)}</ul>
      <p className="command-palette-note" id={`${listId}-recent-note`}>{m.recentNote}</p>
    </>}
    {needle && scope !== 'vessels' && <>
      <p className="command-palette-group" id={`${listId}-label`}>{p.screensGroup}</p>
      {matches.length ? <ul id={listId} role="listbox" aria-labelledby={`${listId}-label`} className="command-palette-options">{matches.map((screen, index) => <li key={screen.key} id={optionId(index)} role="option" aria-selected={index === current} className="command-palette-option" data-navigation-key={screen.key}
        onMouseDown={event => event.preventDefault()} onMouseEnter={() => setActive(index)} onClick={() => onNavigate(screen.href)}>
        <span className="command-palette-tile" aria-hidden="true"><LayoutGrid/></span><span className="command-palette-label"><span>{screen.label}</span>{screen.hint && <small className="command-palette-hint">{screen.hint}</small>}</span>{index === current && <kbd aria-hidden="true"><CornerDownLeft size={12}/></kbd>}
      </li>)}</ul> : <p className="command-palette-empty">{p.noScreens}</p>}
      <p className="command-palette-group">{p.recordsGroup}</p>
    </>}
    {offline ? <p role="status">{localizedText(en, "pairs.m_9c4236e357f97005")}</p> : !allowed ? authorization === 'pending' ? <p role="status">{localizedText(en, "pairs.m_58fafca251ddf05f")}</p> : <div role="alert"><p>{authorization === 'denied' ? (localizedText(en, "pairs.m_2fb4156a283ad6a0")) : (localizedText(en, "pairs.m_98e89734d7334824"))}</p><button onClick={onRetryAuthorization}>{localizedText(en, "pairs.m_6f48ae08910cd3c3")}</button></div> : failure !== null && loadedGrant === grant ? <div role="alert" tabIndex={-1} ref={errorNode}><p>{failure === 401 ? (localizedText(en, "pairs.m_a5811cfb5b422a85")) : failure === 403 ? (localizedText(en, "pairs.m_2fb4156a283ad6a0")) : (localizedText(en, "pairs.m_a8810a379bbd1ff4"))}</p><button onClick={() => reload(offset)}>{localizedText(en, "pairs.m_044bf27da41fda96")}</button></div> : !state || loadedEpoch !== epoch || loadedGrant !== grant ? <p role="status">{localizedText(en, "pairs.m_c9914bd9caad7a7f")}</p> : <div aria-live="polite">
      {!listedRecords.length && <p>{localizedText(en, "pairs.m_e42e02602849cfa4")}</p>}
      <ul>{listedRecords.map(item => <li key={item.key}><a href={item.href} onClick={e => { e.preventDefault(); onNavigate(item.href); }}>{item.kind === 'Destination' ? destinationLabels[item.key] ?? item.label : item.label} {item.kind === 'Ship' ? (localizedText(en, "pairs.m_649d7be11586d454")) : item.kind === 'Tug' ? (localizedText(en, "pairs.m_1f474f50f330d506")) : ''}</a></li>)}</ul>
      <div className="form-actions"><button disabled={!offset} onClick={() => reload(Math.max(0, offset - 25))}>{localizedText(en, "pairs.m_2f7d24c724255a10")}</button><button disabled={!state.hasMore || offset >= searchMaxOffset} onClick={() => reload(offset + 25)}>{localizedText(en, "pairs.m_93a493ffda9a1959")}</button></div>
    </div>}
    </div>
    <div className="command-palette-foot"><span aria-hidden="true"><kbd>↑ ↓</kbd> {p.move}</span><span aria-hidden="true"><kbd>↵</kbd> {p.open}</span><span aria-hidden="true"><kbd>esc</kbd> {p.close}</span><span>{p.scope}</span></div>
  </dialog>;
}
