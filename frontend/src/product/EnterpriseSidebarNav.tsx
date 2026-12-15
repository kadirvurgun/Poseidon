import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { Anchor, ChartColumn, ChevronRight, CircleDot, Compass, FileCheck2, House, LayoutDashboard, PanelLeftClose, PanelLeftOpen, Search, Settings, ShieldCheck, Ship, Star, Users, Wrench, type LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import { cardsCopy } from '../components/cards/cards-copy';
import { footerSectionKeys, menuGroup, menuPage, menuPlace, visibleMenu, type VesselKind, type VisiblePage, type VisibleSection } from './menu-v2';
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
/** The narrow-screen drawer (<= 900 px) is never collapsed to icons. */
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
// DESIGN-01 (14.12.2026): ONE sidebar. DESIGN-02 (PO 14.12.2026): it is the ONLY navigation. The work areas are collapsible
// groups under small captions, expanded by default (Tanımlamalar and Altyapı at the foot open only for their own pages); the
// Today pages lead without a caption, and the views of the open page (its former tabs, filters, role views and actions) are
// listed under that page instead of a tab bar above the content; collapsed to icons, an area opens its pages in a flyout beside the icon (Escape and an
// outside click close it). Presentation only: choosing an area creates neither a link nor a permission, and areas and pages
// appear only with an authorized, server-projected view.
export function EnterpriseSidebarNav({ items, currentKey, language, onNavigate, vesselKind = null, favorites = [], owner = null, onSearch, panelStart, panelEnd, railEnd, badges = null, labelOf, localViews = [], localTitle = '', iconOf, searchLabel }: RailProps) {
    const id = useId(), copy = menuCopy[language], v2 = v2Copy[language];
    const root = useRef<HTMLDivElement>(null);
    const narrow = useNarrowScreen();
    const [collapsedChoice, setCollapsedChoice] = useState(readNavCollapsed);
    const collapsed = collapsedChoice && !narrow;
    const [toggled, setToggled] = useState<Record<string, boolean>>({});
    const [flyout, setFlyout] = useState<string | null>(null);
    const place = menuPlace(currentKey);
    const sections = hideWhenEmpty(visibleMenu(items, vesselKind), badges, place?.page.id ?? null);
    const currentSection = place && sections.some(entry => entry.section.key === place.section.key) ? place.section.key : null;
    const visiblePages = new Map(sections.flatMap(entry => entry.pages.map(page => [page.page.id, page] as const)));
    const isOpen = (key: string) => collapsed ? flyout === key : toggled[key] ?? (key === currentSection || key !== 'favorites' && !footerSectionKeys.includes(key as never));
    useEffect(() => {
        if (!collapsed || flyout === null) return;
        const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setFlyout(null); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [collapsed, flyout]);
    const toggle = (key: string) => {
        if (collapsed) setFlyout(flyout === key ? null : key);
        else setToggled(state => ({ ...state, [key]: !isOpen(key) }));
    };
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
        const views = labelOf ? page.views.flatMap(view => { const text = labelOf(view.view.key); return text ? [{ ...view, text: view.view.key === page.landing.view.key && text === label ? null : text }] : []; }) : [];
        if (views.length < 2) return localList(label);
        return <ul className="app-nav__views" aria-label={`${v2.tabs}: ${label}`}>{views.map(view => <li key={view.view.key}>
          <a className="app-nav__view" href={view.href} data-navigation-key={view.view.key} data-placement={view.view.placement} aria-current={view.view.key === currentKey && !localViews.some(local => local.current) ? 'page' : undefined}
            onClick={event => inApp(event, () => go(view.href))}>{view.text ?? cardsCopy[language].overview}</a>{view.view.key === currentKey && localList(view.text ?? label)}</li>)}</ul>;
    };
    // DESIGN-03 (PO 15.12.2026, "menü düz yazı oldu"): every page row carries its icon (the page's own, else its area's).
    const itemIcon = (key: string, section?: string) => { const Icon = iconOf?.(key) ?? (section ? sectionIcons[section] : undefined) ?? CircleDot; return <Icon aria-hidden="true" className="app-nav__item-icon"/>; };
    const pageButton = (page: VisiblePage) => { const badge = pageBadge(page, badges), words = badgeWords(badge), label = localizedText(language, page.page.label);
        return <li key={page.page.id}><Button variant="ghost" className="enterprise-nav-item" title={label} data-navigation-key={page.landing.view.key} data-page={page.page.id}
      aria-current={place?.page.id === page.page.id ? 'page' : undefined} aria-description={words || undefined} onClick={() => go(page.href)}>
      {itemIcon(page.landing.view.key, menuPlace(page.landing.view.key)?.section.key)}<span>{label}</span>{badgeMark(badge)}
    </Button>{pageViews(page, label)}</li>; };
    const pageList = (pages: VisiblePage[], labelledBy: string) => <ul className="enterprise-nav-group-content" aria-labelledby={labelledBy}>{pages.map(pageButton)}</ul>;
    // DESIGN-02: the other views of a Today page (the role home pages) are real pages of their own, so they are listed as
    // normal sidebar items next to it, not as an indented sub-tree under the active item.
    const flatPage = (page: VisiblePage) => {
        const label = localizedText(language, page.page.label);
        const others = labelOf ? page.views.flatMap(view => { const text = view.view.key === page.landing.view.key ? null : labelOf(view.view.key); return text ? [{ ...view, text }] : []; }) : [];
        const badge = pageBadge(page, badges), words = badgeWords(badge);
        return [<li key={page.page.id}><Button variant="ghost" className="enterprise-nav-item" title={label} data-navigation-key={page.landing.view.key} data-page={page.page.id}
          aria-current={place?.page.id === page.page.id && (currentKey === page.landing.view.key || !others.some(view => view.view.key === currentKey)) ? 'page' : undefined} aria-description={words || undefined} onClick={() => go(page.href)}>
          {itemIcon(page.landing.view.key, 'today')}<span>{label}</span>{badgeMark(badge)}</Button></li>,
          ...others.map(view => <li key={view.view.key}><Button variant="ghost" className="enterprise-nav-item" title={view.text} data-navigation-key={view.view.key} data-page={page.page.id}
            aria-current={view.view.key === currentKey ? 'page' : undefined} onClick={() => go(view.href)}>{itemIcon(view.view.key, 'today')}<span>{view.text}</span></Button></li>)];
    };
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
        return group(entry.section.key, label, Icon, runs(entry.pages).map((run, index) => {
            const caption = menuGroup(run.group), captionId = `${id}-${entry.section.key}-${index}`;
            return <div className="enterprise-nav-subgroup" key={captionId}>
          {caption && <p className="enterprise-nav-subgroup-title" id={captionId}>{localizedText(language, caption.label)}</p>}
          {pageList(run.pages, caption ? captionId : `${id}-${entry.section.key}-title`)}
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
    {panelStart}
    {/* The open screen is not a listed sidebar entry (e.g. no granted menu page): its sub-pages still lead the sidebar. */}
    {!collapsed && localViews.length > 1 && !(place && visiblePages.has(place.page.id)) && <div className="app-nav__leading app-nav__local">{localList(localTitle)}</div>}
    {/* The Today pages lead the sidebar without a caption (DESIGN-02 Main artboard); folded to icons they keep their area button. */}
    {!collapsed && leading && <div className="app-nav__leading"><ul className="enterprise-nav-group-content" aria-labelledby={`${id}-leading`}>{(leading.pages as VisiblePage[]).flatMap(flatPage)}</ul><p className="app-nav__pages-title" id={`${id}-leading`}>{localizedText(language, leading.section.label)}</p></div>}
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
 * on another view of the page, that view) with the favorite star. The views of a page (its former tabs, filters, role views and
 * actions) are no longer a tab bar: they are entries of the sidebar under the open page. Only authorized views appear.
 */
export function MenuPageBar({ items, currentKey, language, onNavigate, labelOf, title, favorite, onToggleFavorite, trailing, record }: PageBarProps) {
    const v2 = v2Copy[language];
    const place = menuPlace(currentKey);
    const visible = place ? visibleMenu(items, null).flatMap(section => section.pages).find(page => page.page.id === place.page.id) : undefined;
    if (!place || !visible || !visible.views.some(view => view.view.key === currentKey))
        return <div className="enterprise-breadcrumb"><span>POSEIDON</span><ChevronRight aria-hidden="true"/>{record ? <><span>{title}</span><ChevronRight aria-hidden="true"/><strong>{record}</strong></> : <strong>{title}</strong>}{trailing}</div>;
    const pageLabel = localizedText(language, place.page.label);
    const group = menuGroup(place.page.group);
    const onView = visible.landing.view.key === currentKey;
    const onLanding = !record && onView;
    const viewLabel = !onView && currentKey ? labelOf?.(currentKey) ?? null : null;
    return <div className="enterprise-breadcrumb menu-v2-location">
      <nav aria-label={v2.breadcrumb}><ol>
        <li>{localizedText(language, place.section.label)}</li>
        {group && <li>{localizedText(language, group.label)}</li>}
        <li><a href={visible.href} aria-current={onLanding ? 'page' : undefined} onClick={event => inApp(event, () => onNavigate(visible.href))}>{viewLabel ? pageLabel : <strong>{pageLabel}</strong>}</a></li>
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
