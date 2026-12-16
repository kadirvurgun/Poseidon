import { useEffect, useId, useLayoutEffect, useRef, useState, type MouseEvent as ReactMouseEvent } from 'react';
import { ChevronDown } from 'lucide-react';
import { localizedCopy } from '../i18n/messages';
import type { Locale as AppLocale } from '../i18n';
import { menuPlace, visibleMenu, visibleViewGroup, type VisibleView } from './menu-v2';
import { writeHomeChoice } from './menu-prefs';
import { badgeText, type BadgeMap, type BadgeState } from './workspace-badges';
import './page-views.css';

const v2Copy = localizedCopy('MenuV2_tsx_copy');
/** At most this many dashboards stand next to each other; the rest open from "Diğer panolar". */
const inlineTabs = 5, tabGap = 4, chipGap = 6;

/** How many tabs fit on one line of `available` px (at most `most`), keeping room for the overflow button while tabs remain. */
export function fittingTabs(widths: readonly number[], more: number, available: number, most: number, gap = tabGap): number {
    const line = (count: number) => widths.slice(0, count).reduce((sum, width) => sum + width, 0) + gap * Math.max(0, count - 1);
    for (let count = Math.min(most, widths.length); count > 1; count--)
        if (line(count) + (count < widths.length ? more : 0) <= available) return count;
    return 1;
}

type Props = {
    /** Server-projected destinations of the caller (current role view), never widened here. */
    items: ReadonlyArray<{ key: string; href: string }>;
    currentKey?: string;
    language: AppLocale;
    onNavigate: (href: string) => void;
    labelOf: (key: string) => string | null;
    /** Address of the server's role default page: that dashboard stands directly after Bugün. */
    roleHome?: string | null;
    /** Owner digest (menu-prefs.ts) under which the last chosen dashboard is remembered on this device. */
    owner?: string | null;
    badges?: BadgeMap | null;
};

/**
 * DESIGN-04 (PO 15.12.2026): the views of the open page that are not sidebar rows (menu-v2.ts viewGroups). Bugün shows the
 * person's authorized dashboards as one compact tab row; other pages show toggle chips, also on one line. Every entry is a link with its own
 * address (aria-current, not an ARIA tablist). Presentation only: an unauthorized view never appears.
 */
export function PageViews({ items, currentKey, language, onNavigate, labelOf, roleHome = null, owner = null, badges = null }: Props) {
    const place = menuPlace(currentKey);
    const page = place ? visibleMenu(items, null).flatMap(section => section.pages).find(entry => entry.page.id === place.page.id) : undefined;
    const group = page ? visibleViewGroup(page, currentKey) : null;
    if (!group || group.kind === 'local' || group.views.length < 2) return null;
    if (group.kind === 'tabs')
        return <DashboardTabs key={currentKey} views={group.views} currentKey={currentKey} language={language} labelOf={labelOf} roleHome={roleHome}
            onChoose={view => { writeHomeChoice(owner, view.view.key); onNavigate(view.href); }}/>;
    return <ViewLine key={currentKey} look="chips" ordered={group.views} currentKey={currentKey} language={language} labelOf={labelOf} badges={badges} onChoose={view => onNavigate(view.href)}/>;
}

/** Plain left click: guarded in-app navigation; modified clicks keep the browser behaviour. */
function follow(event: ReactMouseEvent<HTMLAnchorElement>, go: () => void) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
    event.preventDefault(); go();
}

function DashboardTabs({ views, roleHome, ...rest }: { views: readonly VisibleView[]; currentKey?: string; language: AppLocale; labelOf: (key: string) => string | null; roleHome: string | null; onChoose: (view: VisibleView) => void }) {
    // Bugün first, then the person's own role dashboard, then the menu order.
    const rank = (view: VisibleView) => view.view.key === 'today' ? 0 : view.href === roleHome ? 1 : 2;
    return <ViewLine {...rest} look="tabs" ordered={[...views].sort((a, b) => rank(a) - rank(b))}/>;
}

/**
 * The views of the open page on exactly one line, as tabs (the dashboards of Bugün) or as chips (grouped views). The line never wraps or
 * scrolls: the labels are measured (hidden copy), as many entries are shown as the width allows, and the rest open from one button.
 * The open view is always on the line.
 */
function ViewLine({ look, ordered, currentKey, language, labelOf, badges = null, onChoose }: { look: 'tabs' | 'chips'; ordered: readonly VisibleView[]; currentKey?: string; language: AppLocale; labelOf: (key: string) => string | null; badges?: BadgeMap | null; onChoose: (view: VisibleView) => void }) {
    const v2 = v2Copy[language], id = useId(), tabs = look === 'tabs', css = tabs ? 'today-tabs' : 'page-chips';
    const name = tabs ? v2.dashboards : v2.pageViews, moreName = tabs ? v2.otherDashboards : v2.otherViews, gap = tabs ? tabGap : chipGap;
    const [open, setOpen] = useState(false);
    const more = useRef<HTMLDivElement>(null), trigger = useRef<HTMLButtonElement>(null);
    useEffect(() => {
        if (!open) return;
        const outside = (event: MouseEvent) => { if (!more.current?.contains(event.target as Node)) setOpen(false); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [open]);
    const most = !tabs || ordered.length === inlineTabs + 1 ? ordered.length : inlineTabs;
    // The open view is always in the row: it takes the last place when it would be in the overflow list.
    const current = ordered.find(view => view.view.key === currentKey);
    const rowOf = (count: number) => {
        const first = ordered.slice(0, count);
        // Bugün keeps its place even when only one tab fits beside the overflow button: then the open tab shortens its name.
        return current && !first.includes(current) ? [...first.slice(0, Math.max(tabs ? 1 : 0, count - 1)), current] : first;
    };
    const nav = useRef<HTMLElement>(null), ruler = useRef<HTMLDivElement>(null);
    const [limit, setLimit] = useState(tabs ? inlineTabs : ordered.length);
    const badgeOf = (view: VisibleView) => badges?.get(view.view.key) ?? null;
    const labels = ordered.map(view => `${view.view.key} ${labelOf(view.view.key)} ${badgeText(badgeOf(view)) ?? ''}`).join('\0') + moreName;
    useLayoutEffect(() => {
        const measure = () => {
            const available = nav.current?.clientWidth ?? 0, widths = [...ruler.current?.children ?? []].map(node => Math.ceil(node.getBoundingClientRect().width));
            if (!available || widths.length < 2) return; // no layout yet
            const button = widths.pop()! + (tabs ? 0 : gap), at = ordered.findIndex(view => view.view.key === currentKey);
            let count = fittingTabs(widths, button, available, most, gap);
            // With the open view moved into the row, its own width counts instead of the entry it replaces.
            while (count > 1 && at >= count && fittingTabs([...widths.slice(0, count - 1), widths[at], 0], button, available, count, gap) < count) count--;
            setLimit(count);
        };
        measure();
        if (typeof ResizeObserver !== 'function') return;
        const observer = new ResizeObserver(measure);
        for (const node of [nav.current, ruler.current]) if (node) observer.observe(node);
        return () => observer.disconnect();
        // eslint-disable-next-line react-hooks/exhaustive-deps -- the order is part of the labels
    }, [labels, currentKey, most, tabs, gap]);
    const inline = rowOf(Math.min(limit, most));
    const rest = ordered.filter(view => !inline.includes(view));
    const words = (badge: BadgeState | null) => { const count = badgeText(badge); return !count ? undefined : badge!.state === 'UNKNOWN' ? v2.badgeUnknown : v2.badgeCount.replace('{{count}}', count); };
    const mark = (badge: BadgeState | null) => { const count = badgeText(badge); return count ? <span className="enterprise-count-badge" data-state={badge!.state} aria-hidden="true">{count}</span> : null; };
    // Pending work behind the button is not hidden: the button carries the counts of its entries together.
    const together = (views: readonly VisibleView[]): BadgeState | null => {
        const all = views.flatMap(view => badgeOf(view) ?? []);
        return all.some(badge => badge.state === 'UNKNOWN') ? { state: 'UNKNOWN' } : all.length ? { state: 'KNOWN', count: all.reduce((sum, badge) => sum + (badge.state === 'KNOWN' ? badge.count : 0), 0) } : null;
    };
    const text = (view: VisibleView) => tabs ? labelOf(view.view.key) : <><span className="page-chips__label">{labelOf(view.view.key)}</span>{mark(badgeOf(view))}</>;
    const link = (view: VisibleView) => <li key={view.view.key}><a href={view.href} title={labelOf(view.view.key) ?? undefined} data-navigation-key={view.view.key} aria-current={view.view.key === currentKey ? 'page' : undefined}
        aria-description={words(badgeOf(view))} onClick={event => follow(event, () => { setOpen(false); onChoose(view); })}>{text(view)}</a></li>;
    return <nav ref={nav} className={css} aria-label={name}>
      <div ref={ruler} className={`${css}__ruler`} aria-hidden="true">{ordered.map(view => <span key={view.view.key}>{text(view)}</span>)}<span data-more="">{moreName}{mark(together(ordered))}</span></div>
      <ul className={`${css}__row`}>{inline.map(link)}</ul>
      {rest.length > 0 && <div className={`${css}__more`} ref={more} onKeyDown={event => { if (event.key === 'Escape' && open) { event.preventDefault(); setOpen(false); trigger.current?.focus(); } }}
        onBlur={event => { if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) setOpen(false); }}>
        <button ref={trigger} type="button" className={`${css}__trigger`} aria-expanded={open} aria-controls={id} aria-description={words(together(rest))} onClick={() => setOpen(!open)}>{moreName}{mark(together(rest))}<ChevronDown aria-hidden="true"/></button>
        <ul id={id} className={`${css}__list`} aria-label={moreName} hidden={!open}>{rest.map(link)}</ul>
      </div>}
    </nav>;
}
