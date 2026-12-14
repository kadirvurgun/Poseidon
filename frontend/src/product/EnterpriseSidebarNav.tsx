import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { Fragment, useEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { Anchor, ChartColumn, ChevronDown, ChevronRight, Compass, Ellipsis, FileCheck2, House, LayoutDashboard, PanelLeftClose, PanelLeftOpen, Settings, ShieldCheck, Ship, Star, Users, Wrench, type LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import { footerSectionKeys, menuGroup, menuPage, menuPlace, visibleMenu, type MenuPlacement, type VesselKind, type VisiblePage, type VisibleSection } from './menu-v2';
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
};
// DESIGN-01 (14.12.2026): ONE sidebar. The work areas are collapsible groups with their pages listed under them (the area of
// the open page starts expanded); collapsed to icons, an area opens its pages in a flyout beside the icon (Escape and an
// outside click close it). Presentation only: choosing an area creates neither a link nor a permission, and areas and pages
// appear only with an authorized, server-projected view.
export function EnterpriseSidebarNav({ items, currentKey, language, onNavigate, vesselKind = null, favorites = [], owner = null, panelStart, panelEnd, railEnd, badges = null }: RailProps) {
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
    const isOpen = (key: string) => collapsed ? flyout === key : toggled[key] ?? key === currentSection;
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
    const pageButton = (page: VisiblePage) => { const badge = pageBadge(page, badges), words = badgeWords(badge), label = localizedText(language, page.page.label);
        return <li key={page.page.id}><Button variant="ghost" className="enterprise-nav-item" title={label} data-navigation-key={page.landing.view.key} data-page={page.page.id}
      aria-current={place?.page.id === page.page.id ? 'page' : undefined} aria-description={words || undefined} onClick={() => go(page.href)}>
      <span>{label}</span>{badgeMark(badge)}
    </Button></li>; };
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
        return group(entry.section.key, label, Icon, runs(entry.pages).map((run, index) => {
            const caption = menuGroup(run.group), captionId = `${id}-${entry.section.key}-${index}`;
            return <div className="enterprise-nav-subgroup" key={captionId}>
          {caption && <p className="enterprise-nav-subgroup-title" id={captionId}>{localizedText(language, caption.label)}</p>}
          {pageList(run.pages, caption ? captionId : `${id}-${entry.section.key}-title`)}
        </div>;
        }), { ariaLabel: copy.areaName.replace('{{area}}', label) + (words ? `, ${words}` : ''), current: entry.section.key === currentSection, badge: badgeMark(badge) });
    };
    const main = sections.filter(entry => !footerSectionKeys.includes(entry.section.key)), foot = sections.filter(entry => footerSectionKeys.includes(entry.section.key));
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
    {panelStart}
    <ul className="app-nav__list" aria-label={copy.workAreas}>
      {group('favorites', v2.favorites, Star, favoritesBody)}
      {main.map(areaGroup)}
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
    /** DESIGN-01: the top bar renders the location row and the page views as two separate parts. */
    part?: 'all' | 'location' | 'views';
};
/**
 * UAT2 menu v2: location (section › group › page), the favorite star, and the views of the open page: at most five tabs with
 * the rest under "Daha fazla" (no horizontal scrolling), list filters, role views and actions. Every view is its own address
 * and renders its existing workspace (nav + links with aria-current, not an ARIA tablist). Only authorized views appear.
 */
export function MenuPageBar({ items, currentKey, language, onNavigate, labelOf, title, favorite, onToggleFavorite, trailing, part = 'all' }: PageBarProps) {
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
        if (part === 'views') return null;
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
    {part !== 'views' && <div className="enterprise-breadcrumb menu-v2-location">
      <nav aria-label={v2.breadcrumb}><ol>
        <li>{localizedText(language, place.section.label)}</li>
        {group && <li>{localizedText(language, group.label)}</li>}
        <li><a href={visible.href} aria-current={visible.landing.view.key === currentKey ? 'page' : undefined} onClick={event => inApp(event, () => onNavigate(visible.href))}><strong>{pageLabel}</strong></a></li>
      </ol></nav>
      {onToggleFavorite && <Button variant="ghost" size="icon-sm" className="menu-v2-favorite" aria-pressed={favorite} aria-label={`${favorite ? v2.removeFavorite : v2.addFavorite}: ${pageLabel}`} title={favorite ? v2.removeFavorite : v2.addFavorite}
        data-favorite={favorite || undefined} onClick={() => onToggleFavorite(place.page.id)}><Star aria-hidden="true"/></Button>}
      {trailing}
    </div>}
    {part !== 'location' && (tabs.length > 1 || filters.length + roles.length + actions.length > 0) && <div className="menu-v2-views">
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
