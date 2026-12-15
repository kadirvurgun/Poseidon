import { useEffect, useId, useLayoutEffect, useRef, useState, type MouseEvent as ReactMouseEvent } from 'react';
import { ChevronDown } from 'lucide-react';
import { localizedCopy } from '../i18n/messages';
import type { Locale as AppLocale } from '../i18n';
import { menuPlace, visibleMenu, visibleViewGroup, type VisibleView } from './menu-v2';
import { writeHomeChoice } from './menu-prefs';
import { badgeText, type BadgeMap } from './workspace-badges';

const v2Copy = localizedCopy('MenuV2_tsx_copy');
/** At most this many dashboards stand next to each other; the rest open from "Diğer panolar". */
const inlineTabs = 5, tabGap = 4;

/** How many tabs fit on one line of `available` px (at most `most`), keeping room for the overflow button while tabs remain. */
export function fittingTabs(widths: readonly number[], more: number, available: number, most: number): number {
    const line = (count: number) => widths.slice(0, count).reduce((sum, width) => sum + width, 0) + tabGap * Math.max(0, count - 1);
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
 * person's authorized dashboards as one compact tab row; other pages show toggle chips. Every entry is a link with its own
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
    const v2 = v2Copy[language];
    return <nav className="page-chips" aria-label={v2.pageViews}><ul>{group.views.map(view => {
        const badge = badges?.get(view.view.key) ?? null, count = badgeText(badge);
        return <li key={view.view.key}><a href={view.href} data-navigation-key={view.view.key} aria-current={view.view.key === currentKey ? 'page' : undefined}
          aria-description={!count ? undefined : badge!.state === 'UNKNOWN' ? v2.badgeUnknown : v2.badgeCount.replace('{{count}}', count)}
          onClick={event => follow(event, () => onNavigate(view.href))}>{labelOf(view.view.key)}{count && <span className="enterprise-count-badge" data-state={badge!.state} aria-hidden="true">{count}</span>}</a></li>;
    })}</ul></nav>;
}

/** Plain left click: guarded in-app navigation; modified clicks keep the browser behaviour. */
function follow(event: ReactMouseEvent<HTMLAnchorElement>, go: () => void) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
    event.preventDefault(); go();
}

function DashboardTabs({ views, currentKey, language, labelOf, roleHome, onChoose }: { views: readonly VisibleView[]; currentKey?: string; language: AppLocale; labelOf: (key: string) => string | null; roleHome: string | null; onChoose: (view: VisibleView) => void }) {
    const v2 = v2Copy[language], id = useId();
    const [open, setOpen] = useState(false);
    const more = useRef<HTMLDivElement>(null), trigger = useRef<HTMLButtonElement>(null);
    useEffect(() => {
        if (!open) return;
        const outside = (event: MouseEvent) => { if (!more.current?.contains(event.target as Node)) setOpen(false); };
        document.addEventListener('mousedown', outside);
        return () => document.removeEventListener('mousedown', outside);
    }, [open]);
    // Bugün first, then the person's own role dashboard, then the menu order.
    const rank = (view: VisibleView) => view.view.key === 'today' ? 0 : view.href === roleHome ? 1 : 2;
    const ordered = [...views].sort((a, b) => rank(a) - rank(b));
    const most = ordered.length === inlineTabs + 1 ? ordered.length : inlineTabs;
    // The open dashboard is always in the row: it takes the last place when it would be in the overflow list.
    const current = ordered.find(view => view.view.key === currentKey);
    const rowOf = (count: number) => {
        const first = ordered.slice(0, count);
        // Bugün keeps its place even when only one tab fits beside the overflow button: then the open tab shortens its name.
        return current && !first.includes(current) ? [...first.slice(0, Math.max(1, count - 1)), current] : first;
    };
    // The row never wraps or scrolls: the labels are measured (hidden copy) and as many tabs are shown as the width allows.
    const nav = useRef<HTMLElement>(null), ruler = useRef<HTMLDivElement>(null);
    const [limit, setLimit] = useState(inlineTabs);
    const labels = ordered.map(view => labelOf(view.view.key)).join('\0') + v2.otherDashboards;
    useLayoutEffect(() => {
        const measure = () => {
            const available = nav.current?.clientWidth ?? 0, widths = [...ruler.current?.children ?? []].map(node => Math.ceil(node.getBoundingClientRect().width));
            if (!available || widths.length < 2) return; // no layout yet
            const more = widths.pop()!, at = ordered.findIndex(view => view.view.key === currentKey);
            let count = fittingTabs(widths, more, available, most);
            // With the open dashboard moved into the row, its own width counts instead of the tab it replaces.
            while (count > 1 && at >= count && fittingTabs([...widths.slice(0, count - 1), widths[at], 0], more, available, count) < count) count--;
            setLimit(count);
        };
        measure();
        if (typeof ResizeObserver !== 'function') return;
        const observer = new ResizeObserver(measure);
        for (const node of [nav.current, ruler.current]) if (node) observer.observe(node);
        return () => observer.disconnect();
        // eslint-disable-next-line react-hooks/exhaustive-deps -- the order follows from the labels, the current key and the role page
    }, [labels, currentKey, roleHome, most]);
    const inline = rowOf(Math.min(limit, most));
    const rest = ordered.filter(view => !inline.includes(view));
    const link = (view: VisibleView) => <li key={view.view.key}><a href={view.href} title={labelOf(view.view.key) ?? undefined} data-navigation-key={view.view.key} aria-current={view.view.key === currentKey ? 'page' : undefined}
        onClick={event => follow(event, () => { setOpen(false); onChoose(view); })}>{labelOf(view.view.key)}</a></li>;
    return <nav ref={nav} className="today-tabs" aria-label={v2.dashboards}>
      <div ref={ruler} className="today-tabs__ruler" aria-hidden="true">{ordered.map(view => <span key={view.view.key}>{labelOf(view.view.key)}</span>)}<span data-more="">{v2.otherDashboards}</span></div>
      <ul className="today-tabs__row">{inline.map(link)}</ul>
      {rest.length > 0 && <div className="today-tabs__more" ref={more} onKeyDown={event => { if (event.key === 'Escape' && open) { event.preventDefault(); setOpen(false); trigger.current?.focus(); } }}
        onBlur={event => { if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) setOpen(false); }}>
        <button ref={trigger} type="button" className="today-tabs__trigger" aria-expanded={open} aria-controls={id} onClick={() => setOpen(!open)}>{v2.otherDashboards}<ChevronDown aria-hidden="true"/></button>
        <ul id={id} className="today-tabs__list" aria-label={v2.otherDashboards} hidden={!open}>{rest.map(link)}</ul>
      </div>}
    </nav>;
}
