import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useLayoutEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { Anchor, ChartColumn, ChevronRight, CircleDot, Compass, FileCheck2, House, LayoutDashboard, PanelLeftClose, PanelLeftOpen, Search, Settings, ShieldCheck, Ship, Star, Users, Wrench, type LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import { footerSectionKeys, menuGroup, menuPage, menuPlace, sidebarChildren, visibleMenu, type VesselKind, type VisiblePage, type VisibleSection } from './menu-v2';
import { readNavCollapsed, readRecentPages, writeNavCollapsed } from './menu-prefs';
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
/** True up to this width: the narrow-screen drawer (<= 900 px, never collapsed to icons) or the phone top bar (<= 640 px). */
export function useNarrowScreen(width: 900 | 640 = 900): boolean {
    const [narrow, setNarrow] = useState(() => typeof window.matchMedia === 'function' && window.matchMedia(`(max-width: ${width}px)`).matches);
    useEffect(() => {
        if (typeof window.matchMedia !== 'function') return;
        const query = window.matchMedia(`(max-width: ${width}px)`), change = () => setNarrow(query.matches);
        query.addEventListener('change', change);
        return () => query.removeEventListener('change', change);
    }, [width]);
    return narrow;
}
/** Plain left click on an in-app link: handled by the guarded navigation; modified clicks keep the browser behaviour. */
function inApp(event: ReactMouseEvent<HTMLAnchorElement>, go: () => void) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault(); go();
}
/**
 * Pages of a section in menu order by group. A caption needs at least two visible pages: pages without a group and pages alone in
 * theirs (the role or vehicle hides the others) come first, without a caption.
 */
function groupsOf(pages: readonly VisiblePage[]) {
    const size = (group: string) => pages.filter(page => page.page.group === group).length;
    const plain = pages.filter(page => !page.page.group || size(page.page.group) < 2);
    const captioned = [...new Set(pages.flatMap(page => plain.includes(page) ? [] : [page.page.group!]))];
    return [...(plain.length ? [{ group: null, pages: plain }] : []), ...captioned.map(group => ({ group, pages: pages.filter(page => page.page.group === group) }))];
}
/** A section with more visible pages than this opens as its groups; a group then opens its pages (Ayarlar). */
const longSection = 10;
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
    panelEnd?: ReactNode;
    /** Rendered as the last entry at the foot of the rail (the help center link). */
    railEnd?: ReactNode;
    /** UAT4: pending-work counts of the caller (workspace-badges.ts); null = not read, nothing is badged or hidden. */
    badges?: BadgeMap | null;
    /** DESIGN-02: localized label of a route key; the views of the open page (former tabs) are listed under it. */
    labelOf?: (key: string) => string | null;
    /** DESIGN-02: sub-pages of the open screen (its former in-page tabs, each with its own address), listed under it. */
    localViews?: readonly LocalView[];
    /** Name of the open screen; labels its sub-pages when the screen is not itself a sidebar entry. */
    localTitle?: string;
    /** DESIGN-03: icon of a route key (EnterpriseChrome's label map); every page row shows one (presentation only). */
    iconOf?: (key: string) => LucideIcon | null;
    /** DESIGN-03: label of the search entry; folded to icons the search is an icon button at the top of the rail. */
    searchLabel?: string;
};
/** One sub-page of the open screen: its own address, label and whether it is shown now. */
export type LocalView = { key: string; label: string; href: string; current: boolean; badge?: number;
    /** The screen cannot leave this sub-page now (a write in flight or an uncertain result); the entry stays visible, inert. */
    disabled?: boolean };
// DESIGN-01 (14.12.2026): ONE sidebar. DESIGN-02: it is the ONLY navigation between pages. DESIGN-04 (PO 15.12.2026, "sol menü hâlâ
// çok karışık"): Bugün and Gelen kutum lead without a caption; every other work area is ONE row (icon and name). Only the area of
// the open page is unfolded, and unfolding another one folds it (accordion); nothing of this is stored. A long area (Ayarlar)
// unfolds to its groups, and a group to its pages, in the same way. Under the open page stand its views, one row per view group
// (menu-v2.ts): the dashboards of Bugün and the other grouped views are chosen inside the page (PageViews.tsx). Collapsed to
// icons, an area opens its pages in a flyout beside the icon (Escape and an outside click close it). Presentation only: choosing
// an area creates neither a link nor a permission, and areas and pages appear only with an authorized, server-projected view.
export function EnterpriseSidebarNav({ items, currentKey, language, onNavigate, vesselKind = null, favorites = [], owner = null, onSearch, panelEnd, railEnd, badges = null, labelOf, localViews = [], localTitle = '', iconOf, searchLabel }: RailProps) {
    const id = useId(), copy = menuCopy[language], v2 = v2Copy[language];
    const root = useRef<HTMLDivElement>(null);
    const narrow = useNarrowScreen();
    const [collapsedChoice, setCollapsedChoice] = useState(readNavCollapsed);
    const collapsed = collapsedChoice && !narrow;
    // The unfolded area and group; undefined: not chosen here, so the area (and group) of the open page is unfolded.
    const [opened, setOpened] = useState<string | null | undefined>(undefined);
    const [openedGroup, setOpenedGroup] = useState<string | null | undefined>(undefined);
    const [flyout, setFlyout] = useState<string | null>(null);
    const place = menuPlace(currentKey);
    const sections = hideWhenEmpty(visibleMenu(items, vesselKind), badges, place?.page.id ?? null);
    const currentSection = place && sections.some(entry => entry.section.key === place.section.key) ? place.section.key : null;
    const visiblePages = new Map(sections.flatMap(entry => entry.pages.map(page => [page.page.id, page] as const)));
    const isOpen = (key: string) => key === (collapsed ? flyout : opened === undefined ? currentSection : opened);
    // Opening a page of another area or group unfolds that one.
    const here = `${currentSection}/${place?.page.id}`;
    const [wasHere, setWasHere] = useState(here);
    if (wasHere !== here) { setWasHere(here); setOpened(undefined); setOpenedGroup(undefined); }
    useEffect(() => {
        if (!collapsed || flyout === null) return;
        const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setFlyout(null); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [collapsed, flyout]);
    const toggle = (key: string) => {
        if (collapsed) setFlyout(flyout === key ? null : key);
        else setOpened(isOpen(key) ? null : key);
        setOpenedGroup(undefined);
    };
    // An area unfolded near the foot (Ayarlar) scrolls into view inside the sidebar.
    useEffect(() => {
        if (opened) root.current?.querySelector(openedGroup ? `[data-group="${openedGroup}"]` : `[data-area="${opened}"]`)?.parentElement?.scrollIntoView?.({ block: 'nearest' });
    }, [opened, openedGroup]);
    // Collapsed rail: the fly-out starts beside its button and moves up as far as needed to end inside the window.
    useLayoutEffect(() => {
        const panel = collapsed && flyout ? root.current?.querySelector<HTMLElement>(`[data-area="${flyout}"] ~ .app-nav__pages`) : null;
        if (!panel) return;
        panel.style.top = '';
        const over = panel.getBoundingClientRect().bottom + 8 - window.innerHeight;
        if (over > 0) panel.style.top = `-${Math.ceil(over)}px`;
        return () => { panel.style.top = ''; };
    }, [collapsed, flyout, openedGroup]);
    const setCollapsed = (value: boolean) => { setCollapsedChoice(value); writeNavCollapsed(value); setFlyout(null); };
    const go = (href: string) => { setFlyout(null); onNavigate(href); };
    // A count badge: the number (or "?" when a source could not be read) with its words for assistive technology.
    const badgeWords = (badge: BadgeState | null) => !badge || !badgeText(badge) ? '' : badge.state === 'UNKNOWN' ? v2.badgeUnknown : v2.badgeCount.replace('{{count}}', badgeText(badge)!);
    const badgeMark = (badge: BadgeState | null) => { const text = badgeText(badge); return text ? <span className="enterprise-count-badge" data-state={badge!.state} aria-hidden="true">{text}</span> : null; };
    // The views of the open page: every authorized view with a label, as links (each is its own address; not an ARIA tablist).
    // Sub-pages of the open screen (its former in-page tabs): links with their own addresses, nested under the open view.
    const localList = (label: string) => localViews.length < 2 ? null : <ul className="app-nav__views app-nav__views--local" aria-label={`${v2.tabs}: ${label}`}>{localViews.map(view => <li key={view.key}>
          <a className="app-nav__view" href={view.disabled ? undefined : view.href} role="link" aria-disabled={view.disabled || undefined} data-local-view={view.key} aria-current={view.current ? 'page' : undefined}
            onClick={event => { if (view.disabled) { event.preventDefault(); return; } inApp(event, () => go(view.href)); }}>{view.label}{view.badge ? <span className="config-tab-badge">{view.badge}</span> : null}</a></li>)}</ul>;
    const pageViews = (page: VisiblePage, label: string) => {
        if (place?.page.id !== page.page.id || collapsed) return null;
        // The view the page row itself opens is not repeated under it (also when only this language names both alike).
        const views = labelOf ? sidebarChildren(page).flatMap(({ view, keys }) => { const text = labelOf(view.view.key); return text && !(view === page.landing && text === label) ? [{ ...view, keys, text }] : []; }) : [];
        const own = currentKey !== undefined && views.some(view => view.keys.includes(currentKey)) ? null : localList(label);
        if (!views.length) return own;
        return <>{own}<ul className="app-nav__views" aria-label={`${v2.tabs}: ${label}`}>{views.map(view => <li key={view.view.key}>
          <a className="app-nav__view" href={view.href} data-navigation-key={view.view.key} data-placement={view.view.placement} aria-current={!!currentKey && view.keys.includes(currentKey) && !localViews.some(local => local.current) ? 'page' : undefined}
            onClick={event => inApp(event, () => go(view.href))}>{view.text}</a>{!!currentKey && view.keys.includes(currentKey) && localList(view.text)}</li>)}</ul></>;
    };
    // DESIGN-03 (PO 15.12.2026, "menü düz yazı oldu"): every page row carries its icon (the page's own, else its area's).
    const itemIcon = (key: string, section?: string) => { const Icon = iconOf?.(key) ?? (section ? sectionIcons[section] : undefined) ?? CircleDot; return <Icon aria-hidden="true" className="app-nav__item-icon"/>; };
    const pageButton = (page: VisiblePage) => { const badge = pageBadge(page, badges), words = badgeWords(badge), label = localizedText(language, page.page.label);
        return <li key={page.page.id}><Button variant="ghost" className="enterprise-nav-item" title={label} data-navigation-key={page.landing.view.key} data-page={page.page.id}
      aria-current={place?.page.id === page.page.id ? 'page' : undefined} aria-description={words || undefined} onClick={() => go(page.href)}>
      {itemIcon(page.landing.view.key, menuPlace(page.landing.view.key)?.section.key)}<span>{label}</span>{badgeMark(badge)}
    </Button>{pageViews(page, label)}</li>; };
    const pageList = (pages: VisiblePage[], labelledBy: string) => <ul className="enterprise-nav-group-content" aria-labelledby={labelledBy}>{pages.map(pageButton)}</ul>;
    const group = (key: string, label: string, Icon: LucideIcon, body: ReactNode, options: { ariaLabel?: string; current?: boolean; badge?: ReactNode } = {}) => {
        const open = isOpen(key), panelId = `${id}-${key}`, titleId = `${panelId}-title`;
        return <li key={key} className="app-nav__area" data-open={open || undefined}>
      <Button variant="ghost" className="enterprise-nav-group-trigger app-nav__trigger" data-area={key} aria-label={options.ariaLabel} aria-expanded={open} aria-controls={panelId}
        data-current={options.current || undefined} title={collapsed ? label : undefined} onClick={() => toggle(key)}>
        <Icon aria-hidden="true"/><span className="app-nav__label">{label}</span>{options.badge}<ChevronRight aria-hidden="true" className="app-nav__chevron"/>
      </Button>
      <div className="app-nav__pages" id={panelId} role="group" aria-labelledby={titleId} hidden={!open} data-flyout={collapsed || undefined}>
        <p className="app-nav__pages-title" id={titleId}>{label}</p>
        {open && body}
      </div>
    </li>;
    };
    const areaGroup = (entry: VisibleSection) => {
        const Icon = sectionIcons[entry.section.key] ?? LayoutDashboard, label = localizedText(language, entry.section.label), badge = sectionBadge(entry, badges), words = badgeWords(badge);
        const groups = groupsOf(entry.pages), folding = entry.pages.length > longSection;
        const currentGroup = groups.find(item => item.pages.some(page => page.page.id === place?.page.id))?.group ?? null;
        const unfolded = openedGroup === undefined ? currentGroup : openedGroup;
        return group(entry.section.key, label, Icon, groups.map(item => {
            const caption = menuGroup(item.group), captionId = `${id}-${entry.section.key}-${item.group ?? 'pages'}`, open = !folding || !caption || unfolded === item.group;
            const text = caption ? localizedText(language, caption.label) : null;
            return <div className="enterprise-nav-subgroup" key={captionId} data-folding={folding || undefined}>
          {caption && (folding ? <Button variant="ghost" className="app-nav__group" id={captionId} data-group={item.group} aria-expanded={open} aria-controls={`${captionId}-list`} data-current={item.group === currentGroup || undefined}
            onClick={() => setOpenedGroup(open ? null : item.group)}><span>{text}</span><ChevronRight aria-hidden="true" className="app-nav__chevron"/></Button>
            : <p className="enterprise-nav-subgroup-title" id={captionId}>{text}</p>)}
          <div id={`${captionId}-list`} hidden={!open}>{open && pageList(item.pages, caption ? captionId : `${id}-${entry.section.key}-title`)}</div>
        </div>;
        }), { ariaLabel: copy.areaName.replace('{{area}}', label) + (words ? `, ${words}` : ''), current: entry.section.key === currentSection, badge: badgeMark(badge) });
    };
    const main = sections.filter(entry => !footerSectionKeys.includes(entry.section.key)), foot = sections.filter(entry => footerSectionKeys.includes(entry.section.key));
    const leading = main.find(entry => entry.section.key === 'today');
    const favoritePages = favorites.flatMap(page => visiblePages.get(page) ?? []);
    const recentPages = readRecentPages(owner).flatMap(page => visiblePages.get(page) ?? []);
    const favoritesBody = <>
      <div className="enterprise-nav-subgroup"><p className="enterprise-nav-subgroup-title" id={`${id}-fav`}>{v2.favorites}</p>
        {favoritePages.length ? pageList(favoritePages, `${id}-fav`) : <p className="enterprise-nav-filter-hint">{v2.noFavorites}</p>}</div>
      {recentPages.length > 0 && <div className="enterprise-nav-subgroup"><p className="enterprise-nav-subgroup-title" id={`${id}-recent`}>{v2.recents}</p>{pageList(recentPages, `${id}-recent`)}</div>}
      <p className="enterprise-nav-filter-hint">{v2.storedLocally}</p>
    </>;
    // Up/Down/Home/End move between the area buttons; Tab order is unchanged.
    const arrows = (event: ReactKeyboardEvent<HTMLElement>) => {
        if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
        const list = [...(root.current?.querySelectorAll<HTMLButtonElement>('.app-nav__trigger:not(:disabled)') ?? [])];
        const index = list.indexOf(event.target as HTMLButtonElement);
        if (index < 0) return;
        const next = event.key === 'Home' ? list[0] : event.key === 'End' ? list.at(-1) : list[index + (event.key === 'ArrowDown' ? 1 : -1)];
        if (next) { event.preventDefault(); next.focus(); }
    };
    return <div ref={root} className="enterprise-sidebar-nav app-nav" data-collapsed={collapsed || undefined} onKeyDown={event => {
            if (event.key === 'Escape' && collapsed && flyout !== null && !event.defaultPrevented) {
                event.preventDefault(); event.stopPropagation();
                const trigger = root.current?.querySelector<HTMLButtonElement>(`[data-area="${flyout}"]`);
                setFlyout(null); trigger?.focus();
            }
            else arrows(event);
        }}>
    {/* DESIGN-03: folded to icons, the search is an icon button at the top of the rail (the top-bar field is hidden then). */}
    {collapsed && onSearch && <Button variant="ghost" className="app-nav__search" aria-label={searchLabel ?? v2.search} title={searchLabel ?? v2.search} aria-keyshortcuts="Control+K Meta+K"
      onClick={onSearch}><Search aria-hidden="true"/></Button>}
    {/* The open screen is not a listed sidebar entry (e.g. no granted menu page): its sub-pages still lead the sidebar. */}
    {!collapsed && localViews.length > 1 && !(place && visiblePages.has(place.page.id)) && <div className="app-nav__leading app-nav__local">{localList(localTitle)}</div>}
    {/* Bugün, Gelen kutum and (while it has items) Senkron çakışmaları lead without a caption; folded to icons they keep their area button. */}
    {!collapsed && leading && <div className="app-nav__leading"><ul className="enterprise-nav-group-content" aria-labelledby={`${id}-leading`}>{leading.pages.map(pageButton)}</ul><p className="app-nav__pages-title" id={`${id}-leading`}>{localizedText(language, leading.section.label)}</p></div>}
    <ul className="app-nav__list" aria-label={copy.workAreas}>
      {main.filter(entry => collapsed || entry !== leading).map(areaGroup)}
      {group('favorites', v2.favorites, Star, favoritesBody)}
    </ul>
    {panelEnd}
    <div className="app-nav__foot">
      {foot.length > 0 && <ul className="app-nav__list" aria-label={v2.mainMenu}>{foot.map(areaGroup)}</ul>}
      {railEnd}
      {!narrow && <Button variant="ghost" className="app-nav__collapse" aria-pressed={collapsed} aria-label={collapsed ? copy.expand : copy.collapse} title={collapsed ? copy.expand : copy.collapse}
        onClick={() => setCollapsed(!collapsed)}>{collapsed ? <PanelLeftOpen aria-hidden="true"/> : <PanelLeftClose aria-hidden="true"/>}<span className="app-nav__label">{copy.collapse}</span></Button>}
    </div>
  </div>;
}
type PageBarProps = {
    items: ReadonlyArray<{ key: string; href: string }>;
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
    /** Kept for callers; the views of a page are listed in the sidebar (DESIGN-02). */
    labelOf?: (key: string) => string | null;
    title: string;
    favorite: boolean;
    onToggleFavorite?: (page: string) => void;
    /** Rendered at the end of the location row (page help trigger). */
    trailing?: ReactNode;
    /** DESIGN-02 (Detail.dc.html): an open record of the page; the page label becomes the way back to its list. */
    record?: string | null;
};
/**
 * DESIGN-02 (PO 14.12.2026, "iç içe tabpageler olmasın"): the one-line location of the open page (section › group › page and,
 * on another view of the page, that view) with the favorite star. The views of a page are entries of the sidebar under the open
 * page or, for a view group, the row beneath this line (PageViews.tsx). Only authorized views appear.
 */
export function MenuPageBar({ items, currentKey, language, onNavigate, labelOf, title, favorite, onToggleFavorite, trailing, record }: PageBarProps) {
    const v2 = v2Copy[language];
    const place = menuPlace(currentKey);
    const visible = place ? visibleMenu(items, null).flatMap(section => section.pages).find(page => page.page.id === place.page.id) : undefined;
    if (!place || !visible || !visible.views.some(view => view.view.key === currentKey))
        return <div className="enterprise-breadcrumb"><span>POSEIDON</span><ChevronRight aria-hidden="true"/>{record ? <><span>{title}</span><ChevronRight aria-hidden="true"/><strong>{record}</strong></> : <strong>{title}</strong>}{trailing}</div>;
    const pageLabel = localizedText(language, place.page.label);
    const group = menuGroup(place.page.group);
    const onView = visible.landing.view.key === currentKey, sectionLabel = localizedText(language, place.section.label);
    const onLanding = !record && onView;
    const openLabel = !onView && currentKey ? labelOf?.(currentKey) ?? null : null;
    // A view named like its page ("Sefer merkezi") is not repeated.
    const viewLabel = openLabel === pageLabel ? null : openLabel;
    return <div className="enterprise-breadcrumb menu-v2-location">
      <nav aria-label={v2.breadcrumb}><ol>
        {/* Bugün is both the area and its page: named once. */}
        {sectionLabel !== pageLabel && <li>{sectionLabel}</li>}
        {group && <li>{localizedText(language, group.label)}</li>}
        <li><a href={visible.href} aria-current={onLanding || !record && !viewLabel ? 'page' : undefined} onClick={event => inApp(event, () => onNavigate(visible.href))}>{viewLabel ? pageLabel : <strong>{pageLabel}</strong>}</a></li>
        {viewLabel && <li aria-current={record ? undefined : 'page'}>{record ? viewLabel : <strong>{viewLabel}</strong>}</li>}
        {record && <li aria-current="page"><strong>{record}</strong></li>}
      </ol></nav>
      {onToggleFavorite && <Button variant="ghost" size="icon-sm" className="menu-v2-favorite" aria-pressed={favorite} aria-label={`${favorite ? v2.removeFavorite : v2.addFavorite}: ${pageLabel}`} title={favorite ? v2.removeFavorite : v2.addFavorite}
        data-favorite={favorite || undefined} onClick={() => onToggleFavorite(place.page.id)}><Star aria-hidden="true"/></Button>}
      {trailing}
    </div>;
}
/** Page label of a page ID (favorites in other places). */
export function menuPageLabel(page: string, language: AppLocale): string | null {
    const value = menuPage(page);
    return value ? localizedText(language, value.label) : null;
}
