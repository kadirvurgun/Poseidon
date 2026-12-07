import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { ChartColumn, Compass, FileCheck2, FlaskConical, House, LayoutDashboard, PanelLeftClose, PanelLeftOpen, Search, Settings, ShieldCheck, Ship, Users, Wrench, X, type LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import { enterpriseSections, footerSectionKeys, sectionOf } from './enterprise-sections';
import { menuSynonyms } from './route-aliases';
export type SidebarDestination = {
    key: string;
    href: string;
    label: string;
    icon: LucideIcon;
};
const menuCopy = localizedCopy('DesignMenu_tsx_copy');
// DESIGN-D4: one icon per work area of the rail (Claude Design 05.12.2026, Main).
const areaIcons: Record<string, LucideIcon> = { today: House, fleet: Ship, operations: Compass, safety: ShieldCheck, technical: Wrench, people: Users, compliance: FileCheck2, dashboards: LayoutDashboard, reports: ChartColumn, settings: Settings, project: FlaskConical };
/** Device-only presentation preference (no personal data): whether the area panel next to the rail is folded away. */
export const railCollapsedStorageKey = 'poseidon.nav.rail-collapsed';
function readCollapsed(): boolean {
    try { return window.localStorage.getItem(railCollapsedStorageKey) === '1'; }
    catch { return false; }
}
/** The narrow-screen drawer (<= 900 px) always shows the area panel; folding applies to the desktop rail only. */
function useNarrowScreen(): boolean {
    const [narrow, setNarrow] = useState(() => typeof window.matchMedia === 'function' && window.matchMedia('(max-width: 900px)').matches);
    useEffect(() => {
        if (typeof window.matchMedia !== 'function') return;
        const query = window.matchMedia('(max-width: 900px)'), change = () => setNarrow(query.matches);
        query.addEventListener('change', change);
        return () => query.removeEventListener('change', change);
    }, []);
    return narrow;
}
function writeCollapsed(value: boolean) {
    try { if (value) window.localStorage.setItem(railCollapsedStorageKey, '1'); else window.localStorage.removeItem(railCollapsedStorageKey); }
    catch { /* storage blocked: the choice lasts for this page only */ }
}
// DEV-022 / 65.03 paragraph 51: the menu filter only ever sees the authorized items the
// server already projected; it never requests, counts or hints at hidden entries.
// Locale-aware folding (65.03 paragraph 226): Turkish I/İ/ı/i and diacritics match
// for display search only; keys and routes are never case-folded.
export function foldMenuText(value: string, language: AppLocale) {
    let lowered: string;
    try { lowered = value.toLocaleLowerCase(language); }
    catch { lowered = value.toLowerCase(); }
    return lowered.normalize('NFD').replace(/\p{M}/gu, '').replace(/ı/g, 'i').trim();
}
// Presentation only. Items come from the existing current server/lens intersection; choosing an area
// creates neither a link nor a permission. DESIGN-D4: a rail of work areas (nav + lists, not a menubar or tree)
// and the panel of the chosen area with its tab groups. An area or group is shown only with a visible authorized child.
export function EnterpriseSidebarNav({ items, currentKey, language, onNavigate, panelStart, panelEnd }: {
    items: SidebarDestination[];
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
    /** Rendered at the top / foot of the area panel (role lens settings, help link, loading states). */
    panelStart?: ReactNode;
    panelEnd?: ReactNode;
}) {
    const id = useId(), copy = menuCopy[language];
    const [filter, setFilter] = useState('');
    const root = useRef<HTMLDivElement>(null);
    const results = useRef<HTMLDivElement>(null);
    const input = useRef<HTMLInputElement>(null);
    const [folded, setCollapsedState] = useState(readCollapsed);
    const narrow = useNarrowScreen(), collapsed = folded && !narrow;
    // Collapsed rail: the panel opens as a flyout only after an explicit choice and closes on navigation, Escape or outside click.
    const [flyout, setFlyout] = useState(false);
    const needle = foldMenuText(filter, language);
    // PO-UAT U-01: the analysis name of a screen delivered by another page also finds that page (search terms only).
    const visible = needle ? items.filter(item => [item.label, ...(menuSynonyms[item.key] ?? [])].some(term => foldMenuText(term, language).includes(needle))) : items;
    // A heading is shown only when it has a visible authorized child (54.02 effectiveMenu).
    const areas = enterpriseSections.map(section => ({
        key: section.key, label: localizedText(language, section.label), icon: areaIcons[section.key] ?? LayoutDashboard,
        groups: section.groups.map(group => ({ key: group.key, label: localizedText(language, group.label), items: group.keys.flatMap(key => visible.filter(item => item.key === key)) })).filter(group => group.items.length),
    })).map(area => ({ ...area, count: area.groups.reduce((sum, group) => sum + group.items.length, 0) })).filter(area => area.count);
    const activeArea = areas.find(area => area.groups.some(group => group.items.some(item => item.key === currentKey)))?.key ?? areas[0]?.key;
    const [selection, setSelection] = useState<{
        route?: string;
        area: string;
    } | null>(null);
    const expanded = selection && selection.route === currentKey && areas.some(area => area.key === selection.area) ? selection.area : activeArea;
    const panelOpen = !collapsed || flyout || !!needle;
    const setCollapsed = (value: boolean) => { setCollapsedState(value); setFlyout(false); writeCollapsed(value); };
    const clear = () => { setFilter(''); input.current?.focus(); };
    useEffect(() => {
        if (!flyout) return;
        const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setFlyout(false); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [flyout]);
    const choose = (area: string) => {
        if (collapsed && flyout && expanded === area) { setFlyout(false); return; }
        setSelection({ route: currentKey, area });
        if (collapsed) setFlyout(true);
    };
    const rail = areas.filter(area => !footerSectionKeys.includes(area.key)), foot = areas.filter(area => footerSectionKeys.includes(area.key));
    const railButton = (area: typeof areas[number]) => {
        const Icon = area.icon, current = area.key === activeArea && area.groups.some(group => group.items.some(item => item.key === currentKey));
        return <li key={area.key}>
      <Button variant="ghost" className="enterprise-nav-group-trigger enterprise-rail-item" aria-label={copy.areaName.replace('{{area}}', area.label)} aria-expanded={panelOpen && (needle ? true : expanded === area.key)} aria-controls={`${id}-${area.key}`}
        data-current={current || undefined} disabled={!!needle} onClick={() => choose(area.key)}>
        <Icon aria-hidden="true"/><span className="enterprise-rail-label">{area.label}</span>
        {/* Collapsed rail: the full area name as a visual tooltip; the accessible name already comes from the label. */}
        <span className="enterprise-rail-tooltip" aria-hidden="true">{area.label}</span>
      </Button>
    </li>;
    };
    return <div ref={root} className="enterprise-sidebar-nav enterprise-rail-nav" data-collapsed={collapsed || undefined} data-flyout={collapsed && flyout && !needle ? true : undefined} onKeyDown={event => {
            if (event.key === 'Escape' && collapsed && flyout && !event.defaultPrevented) {
                event.preventDefault(); event.stopPropagation(); setFlyout(false);
                root.current?.querySelector<HTMLButtonElement>(`[aria-controls="${id}-${expanded}"]`)?.focus();
            }
        }}>
    {areas.length > 0 && <div className="enterprise-rail" onKeyDown={event => {
            // Up/Down/Home/End move between area buttons; Tab order is unchanged.
            if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
            const list = [...(event.currentTarget.querySelectorAll<HTMLButtonElement>('.enterprise-rail-item:not(:disabled), .enterprise-rail-toggle'))];
            const index = list.indexOf(event.target as HTMLButtonElement);
            if (index < 0) return;
            const next = event.key === 'Home' ? list[0] : event.key === 'End' ? list.at(-1) : list[index + (event.key === 'ArrowDown' ? 1 : -1)];
            if (next) { event.preventDefault(); next.focus(); }
        }}>
      <ul className="enterprise-rail-list" aria-label={copy.workAreas}>{rail.map(railButton)}</ul>
      <ul className="enterprise-rail-list enterprise-rail-foot">{foot.map(railButton)}
        <li><Button variant="ghost" className="enterprise-rail-toggle" title={collapsed ? copy.expand : copy.collapse} onClick={() => setCollapsed(!collapsed)}>
          {collapsed ? <PanelLeftOpen aria-hidden="true"/> : <PanelLeftClose aria-hidden="true"/>}<span className="sr-only">{collapsed ? copy.expand : copy.collapse}</span>
          <span className="enterprise-rail-tooltip" aria-hidden="true">{collapsed ? copy.expand : copy.collapse}</span>
        </Button></li>
      </ul>
    </div>}
    <div className="enterprise-area-panel" hidden={!panelOpen && areas.length > 0}>
    {panelStart}
    {items.length > 0 && <div className="enterprise-nav-filter" role="search">
      <label htmlFor={`${id}-filter`}>{localizedText(language, "pairs.m_7c2c3c0f372d028d")}</label>
      <div className="enterprise-nav-filter-field">
        <Search aria-hidden="true"/>
        <input ref={input} id={`${id}-filter`} type="search" autoComplete="off" spellCheck={false} maxLength={60} value={filter} aria-describedby={`${id}-filter-hint`}
          aria-controls={`${id}-results`} onChange={event => setFilter(event.target.value)} onKeyDown={event => {
                if (event.key === 'Escape' && filter) {
                    // Clear first; a second Escape still closes the drawer.
                    event.preventDefault();
                    event.stopPropagation();
                    setFilter('');
                }
                else if (event.key === 'ArrowDown' && needle) {
                    const first = results.current?.querySelector<HTMLButtonElement>('.enterprise-nav-item');
                    if (first) { event.preventDefault(); first.focus(); }
                }
            }}/>
        {filter && <Button type="button" variant="ghost" size="icon-sm" aria-label={localizedText(language, "pairs.m_5af49f5d0c78416e")} onClick={clear}><X aria-hidden="true"/></Button>}
      </div>
      <p id={`${id}-filter-hint`} className="enterprise-nav-filter-hint">{localizedText(language, "pairs.m_4895cdb4b14ff26c")}</p>
    </div>}
    <div id={`${id}-results`} ref={results} className="enterprise-sidebar-nav-results" onKeyDown={event => {
            // Arrow keys move between visible results; ArrowUp on the first returns to the filter.
            // Tab order is unchanged (every item stays a regular tab stop).
            if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
            const target = event.target as HTMLElement;
            if (!target.classList.contains('enterprise-nav-item')) return;
            const list = [...(results.current?.querySelectorAll<HTMLButtonElement>('.enterprise-nav-item') ?? [])].filter(item => !item.closest('[hidden]'));
            const index = list.indexOf(target as HTMLButtonElement);
            if (index < 0) return;
            const next = event.key === 'ArrowDown' ? list[index + 1] : index === 0 ? input.current : list[index - 1];
            if (next) { event.preventDefault(); next.focus(); }
        }}>
    {needle && areas.length === 0 && <p className="enterprise-nav-loading" role="status">{localizedText(language, "pairs.m_9e601b252c4fb4b3")}</p>}
    {areas.map(area => {
            // While filtering every matching area is open so each match is reachable by keyboard.
            const open = needle ? true : panelOpen && expanded === area.key;
            return <div className="enterprise-nav-group" id={`${id}-${area.key}`} key={area.key} hidden={!open}>
        <p className="enterprise-area-title" id={`${id}-${area.key}-title`}>{area.label}</p>
        {area.groups.map(group => <div className="enterprise-nav-subgroup" key={group.key}>
          {group.label !== area.label && <p className="enterprise-nav-subgroup-title" id={`${id}-${group.key}`}>{group.label}</p>}
          <ul className="enterprise-nav-group-content" aria-labelledby={group.label !== area.label ? `${id}-${group.key}` : `${id}-${area.key}-title`}>
            {group.items.map(item => {
                    const ItemIcon = item.icon;
                    return <li key={item.key}><Button variant="ghost" className="enterprise-nav-item" title={item.label} data-navigation-key={item.key} aria-current={item.key === currentKey ? 'page' : undefined} onClick={() => { setFilter(''); setFlyout(false); onNavigate(item.href); }}>
              <ItemIcon aria-hidden="true"/><span>{item.label}</span>{item.key === currentKey && <span className="enterprise-nav-indicator" aria-hidden="true"/>}
            </Button></li>;
                })}
          </ul>
        </div>)}
      </div>;
        })}
    </div>
    {panelEnd}
    </div>
  </div>;
}
/**
 * DESIGN-D4 "alan sekmeleri": the sibling screens of the current page's tab group as page links under the top bar
 * (nav + list with aria-current, not an ARIA tablist: each tab is its own address). Only authorized items appear,
 * and nothing is drawn for a page outside the menu or a group with a single visible screen.
 */
export function EnterpriseAreaTabs({ items, currentKey, language, onNavigate }: {
    items: ReadonlyArray<{ key: string; href: string; label: string }>;
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
}) {
    const place = currentKey ? sectionOf(currentKey) : null;
    if (!place || !items.some(item => item.key === currentKey)) return null;
    const tabs = place.group.keys.flatMap(key => items.filter(item => item.key === key));
    if (tabs.length < 2) return null;
    const area = localizedText(language, place.section.label), group = localizedText(language, place.group.label);
    return <nav className="enterprise-area-tabs" aria-label={`${menuCopy[language].areaTabs}: ${area === group ? area : `${area} · ${group}`}`}>
    <ul>{tabs.map(tab => <li key={tab.key}><a href={tab.href} data-navigation-key={tab.key} aria-current={tab.key === currentKey ? 'page' : undefined} onClick={event => {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
            event.preventDefault(); onNavigate(tab.href);
        }}>{tab.label}</a></li>)}</ul>
  </nav>;
}
