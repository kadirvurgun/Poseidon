import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { Fragment, useEffect, useId, useRef, useState, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { Anchor, ChartColumn, ChevronDown, ChevronRight, Compass, Ellipsis, FileCheck2, House, LayoutDashboard, Pin, PinOff, Search, Settings, ShieldCheck, Ship, Star, Users, Wrench, X, type LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import { footerSectionKeys, menuGroup, menuPage, menuPlace, visibleMenu, type MenuPlacement, type VesselKind, type VisiblePage, type VisibleSection } from './menu-v2';
import { readPanelPinned, readRecentPages, writePanelPinned } from './menu-prefs';
import { badgeText, hideWhenEmpty, pageBadge, sectionBadge, type BadgeMap, type BadgeState } from './workspace-badges';
export type SidebarDestination = {
    key: string;
    href: string;
    label: string;
    icon: LucideIcon;
};
const menuCopy = localizedCopy('DesignMenu_tsx_copy');
const v2Copy = localizedCopy('MenuV2_tsx_copy');
// UAT2 menu v2 (PO 07.12.2026, "Menü v2 · açılır panel"): one icon per section of the rail.
const sectionIcons: Record<string, LucideIcon> = { today: House, fleet: Ship, operations: Compass, tug: Anchor, safety: ShieldCheck, technical: Wrench, people: Users, compliance: FileCheck2, analysis: ChartColumn, settings: Settings };
// DEV-022 / 65.03 paragraph 51: menu and palette filters only ever see the authorized items the server already projected.
// Locale-aware folding (65.03 paragraph 226): Turkish I/İ/ı/i and diacritics match for display search only.
export function foldMenuText(value: string, language: AppLocale) {
    let lowered: string;
    try { lowered = value.toLocaleLowerCase(language); }
    catch { lowered = value.toLowerCase(); }
    return lowered.normalize('NFD').replace(/\p{M}/gu, '').replace(/ı/g, 'i').trim();
}
/** The narrow-screen drawer (<= 900 px) always shows the panel of the open section. */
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
/** Plain left click on an in-app link: handled by the guarded navigation; modified clicks keep the browser behaviour. */
function inApp(event: ReactMouseEvent<HTMLAnchorElement>, go: () => void) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault(); go();
}
/** Pages of a section in menu order, split into runs of the same group (a group caption only where the sheet has one). */
function runs(pages: readonly VisiblePage[]) {
    const result: { group: string | null; pages: VisiblePage[] }[] = [];
    for (const page of pages) {
        const last = result.at(-1);
        if (last && last.group === page.page.group) last.pages.push(page);
        else result.push({ group: page.page.group, pages: [page] });
    }
    return result;
}
type RailProps = {
    /** Server-projected destinations of the caller (current role view), never widened here. */
    items: ReadonlyArray<{ key: string; href: string }>;
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
    /** Kind of the selected vehicle; pages for the other kind are hidden (presentation only). */
    vesselKind?: VesselKind;
    /** Favorite page IDs of the signed-in user (menu-prefs.ts) and the owner digest for recents. */
    favorites?: readonly string[];
    owner?: string | null;
    onSearch?: () => void;
    panelStart?: ReactNode;
    panelEnd?: ReactNode;
    /** Rendered as the last entry at the foot of the rail (the help center link). */
    railEnd?: ReactNode;
    /** UAT4: pending-work counts of the caller (workspace-badges.ts); null = not read, nothing is badged or hidden. */
    badges?: BadgeMap | null;
};
// Presentation only. Choosing a section creates neither a link nor a permission. The panel of a section opens over the
// content and closes after a page is chosen (Escape and an outside click close it too); pinned, it stays beside the rail
// and the content gives it the room. Sections and pages appear only with an authorized view.
export function EnterpriseSidebarNav({ items, currentKey, language, onNavigate, vesselKind = null, favorites = [], owner = null, onSearch, panelStart, panelEnd, railEnd, badges = null }: RailProps) {
    const id = useId(), copy = menuCopy[language], v2 = v2Copy[language];
    const root = useRef<HTMLDivElement>(null);
    const narrow = useNarrowScreen();
    const [pinned, setPinned] = useState(readPanelPinned);
    const [panel, setPanel] = useState<string | null>(null);
    const place = menuPlace(currentKey);
    const sections = hideWhenEmpty(visibleMenu(items, vesselKind), badges, place?.page.id ?? null);
    const currentSection = place && sections.some(entry => entry.section.key === place.section.key) ? place.section.key : null;
    const persistent = pinned || narrow;
    const shown = panel ?? (persistent ? currentSection ?? sections[0]?.section.key ?? null : null);
    const openSection = sections.find(entry => entry.section.key === shown) ?? null;
    const panelOpen = shown === 'favorites' || !!openSection;
    const visiblePages = new Map(sections.flatMap(entry => entry.pages.map(page => [page.page.id, page] as const)));
    useEffect(() => {
        if (persistent || panel === null) return;
        const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setPanel(null); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [persistent, panel]);
    const choose = (key: string) => setPanel(shown === key && panelOpen && !persistent ? null : key);
    const pin = (value: boolean) => { setPinned(value); writePanelPinned(value); };
    const go = (href: string) => { if (!persistent) setPanel(null); onNavigate(href); };
    // A count badge: the number (or "?" when a source could not be read) with its words for assistive technology.
    const badgeWords = (badge: BadgeState | null) => !badge || !badgeText(badge) ? '' : badge.state === 'UNKNOWN' ? v2.badgeUnknown : v2.badgeCount.replace('{{count}}', badgeText(badge)!);
    const badgeMark = (badge: BadgeState | null) => { const text = badgeText(badge); return text ? <span className="enterprise-count-badge" data-state={badge!.state} aria-hidden="true">{text}</span> : null; };
    const railButton = (entry: VisibleSection) => {
        const Icon = sectionIcons[entry.section.key] ?? LayoutDashboard, label = localizedText(language, entry.section.label), badge = sectionBadge(entry, badges), words = badgeWords(badge);
        return <li key={entry.section.key}>
      <Button variant="ghost" className="enterprise-nav-group-trigger enterprise-rail-item" aria-label={copy.areaName.replace('{{area}}', label) + (words ? `, ${words}` : '')} aria-expanded={panelOpen && shown === entry.section.key} aria-controls={`${id}-panel`}
        data-current={entry.section.key === currentSection || undefined} onClick={() => choose(entry.section.key)}>
        <Icon aria-hidden="true"/><span className="enterprise-rail-label">{label}</span>{badgeMark(badge)}
      </Button>
    </li>;
    };
    const pageButton = (page: VisiblePage) => { const badge = pageBadge(page, badges), words = badgeWords(badge); return <li key={page.page.id}><Button variant="ghost" className="enterprise-nav-item" title={localizedText(language, page.page.label)} data-navigation-key={page.landing.view.key} data-page={page.page.id}
      aria-current={place?.page.id === page.page.id ? 'page' : undefined} aria-description={words || undefined} onClick={() => go(page.href)}>
      <span>{localizedText(language, page.page.label)}</span>{badgeMark(badge)}{place?.page.id === page.page.id && <span className="enterprise-nav-indicator" aria-hidden="true"/>}
    </Button></li>; };
    const pageList = (pages: VisiblePage[], labelledBy: string) => <ul className="enterprise-nav-group-content" aria-labelledby={labelledBy}>{pages.map(pageButton)}</ul>;
    const rail = sections.filter(entry => !footerSectionKeys.includes(entry.section.key)), foot = sections.filter(entry => footerSectionKeys.includes(entry.section.key));
    const favoritePages = favorites.flatMap(page => visiblePages.get(page) ?? []);
    const recentPages = readRecentPages(owner).flatMap(page => visiblePages.get(page) ?? []);
    const title = shown === 'favorites' ? v2.favorites : openSection ? localizedText(language, openSection.section.label) : '';
    return <div ref={root} className="enterprise-sidebar-nav enterprise-rail-nav" data-pinned={persistent || undefined} data-flyout={panelOpen && !persistent ? true : undefined} onKeyDown={event => {
            if (event.key === 'Escape' && panelOpen && !persistent && !event.defaultPrevented) {
                event.preventDefault(); event.stopPropagation();
                const trigger = root.current?.querySelector<HTMLButtonElement>(`[data-rail="${shown}"], [aria-controls="${id}-panel"][aria-expanded="true"]`);
                setPanel(null); trigger?.focus();
            }
        }}>
    {(sections.length > 0 || railEnd) && <div className="enterprise-rail" onKeyDown={event => {
            // Up/Down/Home/End move between rail buttons; Tab order is unchanged.
            if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
            const list = [...(event.currentTarget.querySelectorAll<HTMLButtonElement>('.enterprise-rail-item:not(:disabled)'))];
            const index = list.indexOf(event.target as HTMLButtonElement);
            if (index < 0) return;
            const next = event.key === 'Home' ? list[0] : event.key === 'End' ? list.at(-1) : list[index + (event.key === 'ArrowDown' ? 1 : -1)];
            if (next) { event.preventDefault(); next.focus(); }
        }}>
      <ul className="enterprise-rail-list" aria-label={copy.workAreas}>
        {onSearch && <li><Button variant="ghost" className="enterprise-rail-item enterprise-rail-search" aria-label={v2.search} aria-keyshortcuts="Control+K Meta+K" onClick={onSearch}><Search aria-hidden="true"/><span className="enterprise-rail-label">{v2.searchRail}</span></Button></li>}
        <li><Button variant="ghost" className="enterprise-rail-item" data-rail="favorites" aria-expanded={panelOpen && shown === 'favorites'} aria-controls={`${id}-panel`} onClick={() => choose('favorites')}><Star aria-hidden="true"/><span className="enterprise-rail-label">{v2.favorites}</span></Button></li>
        {rail.map(railButton)}
      </ul>
      {(foot.length > 0 || railEnd) && <ul className="enterprise-rail-list enterprise-rail-foot" aria-label={v2.mainMenu}>{foot.map(railButton)}{railEnd && <li>{railEnd}</li>}</ul>}
    </div>}
    <div className="enterprise-area-panel" id={`${id}-panel`} hidden={!panelOpen && sections.length > 0}>
      {panelOpen && <div className="enterprise-panel-head">
        <p className="enterprise-area-title" id={`${id}-title`}>{title}</p>
        {!narrow && <Button variant="ghost" size="icon-sm" className="enterprise-panel-pin" aria-pressed={pinned} aria-label={pinned ? v2.unpin : v2.pin} title={pinned ? v2.unpin : v2.pin} onClick={() => pin(!pinned)}>{pinned ? <PinOff aria-hidden="true"/> : <Pin aria-hidden="true"/>}</Button>}
        {!persistent && <Button variant="ghost" size="icon-sm" aria-label={v2.closePanel} title={v2.closePanel} onClick={() => setPanel(null)}><X aria-hidden="true"/></Button>}
      </div>}
      {panelStart}
      <div className="enterprise-sidebar-nav-results">
      {shown === 'favorites' && <div className="enterprise-nav-group">
        <div className="enterprise-nav-subgroup"><p className="enterprise-nav-subgroup-title" id={`${id}-fav`}>{v2.favorites}</p>
          {favoritePages.length ? pageList(favoritePages, `${id}-fav`) : <p className="enterprise-nav-loading">{v2.noFavorites}</p>}</div>
        {recentPages.length > 0 && <div className="enterprise-nav-subgroup"><p className="enterprise-nav-subgroup-title" id={`${id}-recent`}>{v2.recents}</p>{pageList(recentPages, `${id}-recent`)}</div>}
        <p className="enterprise-nav-filter-hint">{v2.storedLocally}</p>
      </div>}
      {openSection && <div className="enterprise-nav-group" aria-labelledby={`${id}-title`} role="group">
        {runs(openSection.pages).map((run, index) => {
                const group = menuGroup(run.group), caption = `${id}-${openSection.section.key}-${index}`;
                return <div className="enterprise-nav-subgroup" key={caption}>
            {group && <p className="enterprise-nav-subgroup-title" id={caption}>{localizedText(language, group.label)}</p>}
            {pageList(run.pages, group ? caption : `${id}-title`)}
          </div>;
            })}
      </div>}
      </div>
      {panelEnd}
    </div>
  </div>;
}
const tabPlacements: readonly MenuPlacement[] = ['page', 'tab'];
const maxTabs = 5;
type PageBarProps = {
    items: ReadonlyArray<{ key: string; href: string }>;
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
    /** Localized label of a route key (the former menu name), used for tabs, filters, role views and actions. */
    labelOf: (key: string) => string | null;
    title: string;
    favorite: boolean;
    onToggleFavorite?: (page: string) => void;
    /** Rendered at the end of the location row (page help trigger). */
    trailing?: ReactNode;
};
/**
 * UAT2 menu v2: location (section › group › page), the favorite star, and the views of the open page: at most five tabs with
 * the rest under "Daha fazla" (no horizontal scrolling), list filters, role views and actions. Every view is its own address
 * and renders its existing workspace (nav + links with aria-current, not an ARIA tablist). Only authorized views appear.
 */
export function MenuPageBar({ items, currentKey, language, onNavigate, labelOf, title, favorite, onToggleFavorite, trailing }: PageBarProps) {
    const v2 = v2Copy[language], id = useId();
    const [more, setMore] = useState(false);
    const moreRoot = useRef<HTMLLIElement>(null);
    useEffect(() => {
        if (!more) return;
        const outside = (event: MouseEvent) => { if (moreRoot.current && !moreRoot.current.contains(event.target as Node)) setMore(false); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [more]);
    const place = menuPlace(currentKey);
    const visible = place ? visibleMenu(items, null).flatMap(section => section.pages).find(page => page.page.id === place.page.id) : undefined;
    if (!place || !visible || !visible.views.some(view => view.view.key === currentKey)) {
        return <div className="enterprise-breadcrumb"><span>POSEIDON</span><ChevronRight aria-hidden="true"/><strong>{title}</strong>{trailing}</div>;
    }
    const pageLabel = localizedText(language, place.page.label);
    const views = (placements: readonly MenuPlacement[]) => visible.views.filter(view => placements.includes(view.view.placement)).flatMap(view => { const label = labelOf(view.view.key); return label ? [{ ...view, label }] : []; });
    const tabs = views(tabPlacements), filters = views(['filter']), roles = views(['role']), actions = views(['action']);
    // Five tabs stay in the bar; an open tab from the overflow takes the fifth place so the current view is always visible.
    let inline = tabs.slice(0, maxTabs);
    const currentTab = tabs.find(tab => tab.view.key === currentKey);
    if (tabs.length > maxTabs && currentTab && !inline.includes(currentTab)) inline = [...tabs.slice(0, maxTabs - 1), currentTab];
    const overflow = tabs.length > maxTabs ? tabs.filter(tab => !inline.includes(tab)) : [];
    const link = (view: { href: string; label: string; view: { key: string } }, className?: string) => <a className={className} href={view.href} data-navigation-key={view.view.key} aria-current={view.view.key === currentKey ? 'page' : undefined}
      onClick={event => inApp(event, () => { setMore(false); onNavigate(view.href); })}>{view.label}</a>;
    const group = menuGroup(place.page.group);
    return <>
    <div className="enterprise-breadcrumb menu-v2-location">
      <nav aria-label={v2.breadcrumb}><ol>
        <li>{localizedText(language, place.section.label)}</li>
        {group && <li>{localizedText(language, group.label)}</li>}
        <li><a href={visible.href} aria-current={visible.landing.view.key === currentKey ? 'page' : undefined} onClick={event => inApp(event, () => onNavigate(visible.href))}><strong>{pageLabel}</strong></a></li>
      </ol></nav>
      {onToggleFavorite && <Button variant="ghost" size="icon-sm" className="menu-v2-favorite" aria-pressed={favorite} aria-label={`${favorite ? v2.removeFavorite : v2.addFavorite}: ${pageLabel}`} title={favorite ? v2.removeFavorite : v2.addFavorite}
        data-favorite={favorite || undefined} onClick={() => onToggleFavorite(place.page.id)}><Star aria-hidden="true"/></Button>}
      {trailing}
    </div>
    {(tabs.length > 1 || filters.length + roles.length + actions.length > 0) && <div className="menu-v2-views">
      {tabs.length > 1 && <nav className="enterprise-area-tabs" aria-label={`${v2.tabs}: ${pageLabel}`}>
        <ul>{inline.map(tab => <li key={tab.view.key}>{link(tab)}</li>)}
          {overflow.length > 0 && <li ref={moreRoot} className="menu-v2-more" onKeyDown={event => { if (event.key === 'Escape' && more) { event.preventDefault(); event.stopPropagation(); setMore(false); moreRoot.current?.querySelector('button')?.focus(); } }}>
            <button type="button" aria-expanded={more} aria-controls={`${id}-more`} onClick={() => setMore(value => !value)}><Ellipsis aria-hidden="true"/>{v2.more}<ChevronDown aria-hidden="true"/></button>
            <ul id={`${id}-more`} hidden={!more}>{overflow.map(tab => <li key={tab.view.key}>{link(tab)}</li>)}</ul>
          </li>}
        </ul>
      </nav>}
      {[[filters, v2.filters, 'filters'], [roles, v2.roleViews, 'roles'], [actions, v2.actions, 'actions']].map(([list, label, kind]) => {
                const entries = list as typeof tabs;
                return entries.length > 0 && <Fragment key={kind as string}><div className={`menu-v2-chips menu-v2-${kind as string}`} role="group" aria-label={label as string}>
              <span aria-hidden="true">{label as string}</span>{entries.map(entry => <Fragment key={entry.view.key}>{link(entry, kind === 'actions' ? 'menu-v2-action' : 'menu-v2-chip')}</Fragment>)}
            </div></Fragment>;
            })}
    </div>}
  </>;
}
/** Page label of a page ID (favorites in other places). */
export function menuPageLabel(page: string, language: AppLocale): string | null {
    const value = menuPage(page);
    return value ? localizedText(language, value.label) : null;
}
