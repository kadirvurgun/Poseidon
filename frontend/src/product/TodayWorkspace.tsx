import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useId, useRef, useState } from 'react';
import * as api from './api';
import * as service from './today-api';
import { loginHref } from './workspace-location';
import { dueReason, dueState } from './maintenance-copy';
import { todayTugCopy } from './today-tug-copy';
import { TodayTugExplanation } from './TodayTugExplanation';
import { Anchor, ArrowLeft, ArrowUpRight, CircleHelp, Info, Ship, TriangleAlert } from 'lucide-react';
import { Button } from '../components/ui/button';
import { Badge } from '../components/ui/badge';
import { TodayOverview } from './TodayOverview';
import { EnterpriseActions, EnterprisePagination, RefreshButton } from './EnterprisePatterns';
import { DateTimeText } from '../components/DateTimeText';
import { presentTitle } from '../lib/synthetic-text';
import { cardsCopy } from '../components/cards/cards-copy';
import type { GridColumn } from '../components/patterns';
import { ListGrid, occurring } from './ListGrid';
const copy = localizedCopy("TodayWorkspace_tsx_copy");
const analyticsCopy = localizedCopy("Analytics_tsx_copy"), commandCopy = localizedCopy("CommandDashboard_tsx_copy");
type Load<T> = {
    state: 'loading';
} | {
    state: 'ok';
    data: T;
} | {
    state: 'error';
    status: number;
    contract?: boolean;
};
const status = (e: unknown) => e instanceof api.ApiError ? e.status : 0;
// A client decoder failure is a contract-validation failure, never an HTTP 502 response.
const failure = (e: unknown) => ({ state: 'error' as const, status: status(e), contract: e instanceof service.TodayContractError });
const focusError = (node: HTMLDivElement | null) => { node?.focus(); };
type Props = {
    id: string | null;
    language: AppLocale;
    offline: boolean;
    onNavigate: (href: string) => void;
};
// A changed vessel must never render or reuse the previous vessel's snapshot/disclosure.
// Stripe (enterprise.css) and badge share one meaning: Attention and Review (REVIEW_REQUIRED) are warning,
// anything else is neutral. Never info/primary/green for a card that still needs a human decision.
export function todayPriorityTone(priority: string): 'warning' | 'neutral' {
  return priority === 'Attention' || priority === 'Review' ? 'warning' : 'neutral'
}

export function TodayWorkspace(props: Props) {
    const id = props.id?.toLowerCase() ?? null;
    return <TodayContext key={id ?? 'select'} {...props} id={id}/>;
}
function TodayContext({ id, language, offline, onNavigate }: Props) {
    const t = { ...copy[language], ...todayTugCopy[language] };
    const [data, setData] = useState<Load<service.Today>>({ state: 'loading' });
    const [vessels, setVessels] = useState<Load<api.Page<api.Vessel>>>({ state: 'loading' });
    const [offset, setOffset] = useState(0);
    const [attempt, setAttempt] = useState(0);
    const [whyAttempt, setWhyAttempt] = useState(0);
    const [expanded, setExpanded] = useState<string | null>(null);
    const [cardOffset, setCardOffset] = useState(0);
    const [why, setWhy] = useState<Load<service.Why>>({ state: 'loading' });
    const disclosureButton = useRef<HTMLButtonElement>(null);
    const [previousOffline, setPreviousOffline] = useState(offline);
    // Invalidate the disclosure before rendering a changed connection state. Reconnecting
    // starts a new read; an offline snapshot is never promoted to a current observation.
    if (previousOffline !== offline) {
        setPreviousOffline(offline);
        setExpanded(null);
        setWhy({ state: 'loading' });
        if (!offline) {
            setData({ state: 'loading' });
            setVessels({ state: 'loading' });
        }
    }
    useEffect(() => {
        if (offline)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        const promise = id ? service.today(id, c.signal, cardOffset).then(data => { if (active)
            setData({ state: 'ok', data }); })
            : service.todayVessels(offset, c.signal).then(data => { if (active)
                setVessels({ state: 'ok', data }); });
        promise.catch(e => { if (active) {
            if (id)
                setData(failure(e));
            else
                setVessels(failure(e));
        } });
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [id, attempt, offset, cardOffset, offline]);
    useEffect(() => {
        if (!id || !expanded || offline)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        service.why(id, c.signal, expanded).then(data => { if (active)
            setWhy({ state: 'ok', data }); }).catch(e => {
            if (!active)
                return;
            const code = status(e);
            setWhy(failure(e));
            // A new denial invalidates the whole previously authorized snapshot.
            if ([401, 403, 404].includes(code)) {
                setData({ state: 'error', status: code });
                setExpanded(null);
            }
        });
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [id, expanded, whyAttempt, offline]);
    const refresh = () => { setCardOffset(0); setExpanded(null); setWhy({ state: 'loading' }); setData({ state: 'loading' }); setVessels({ state: 'loading' }); setAttempt(v => v + 1); };
    if (!id)
        return <section aria-label={t.select}><h2>{t.select}</h2>{vessels.state === 'loading' ? <p role="status">{offline ? t.offlineEmpty : t.loading}</p> : vessels.state === 'error' ? <TodayError code={vessels.status} contract={vessels.contract} retry={refresh} offline={offline} t={t}/> : <>{offline && <p role="status">{t.offline}</p>}
    {/* PO 23.12.2026: the vessel choice is the standard grid (search, sort, type filter); the page of the server stays the paging below. */}
    <TodayVesselGrid vessels={vessels.data.items} language={language} empty={t.empty} label={t.select} onOpen={v => onNavigate(`/app/today/${v.id}`)}/>
    <EnterpriseActions align="between" className="enterprise-vessel-pagination">
      <RefreshButton variant="ghost" disabled={offline} onClick={refresh} label={t.refresh}/>
      <EnterprisePagination label={t.select} previous={t.previous} next={t.next} previousDisabled={!offset || offline} nextDisabled={!vessels.data.hasMore || offline || offset >= 100000} onPrevious={() => { setVessels({ state: 'loading' }); setOffset(v => Math.max(0, v - 25)); }} onNext={() => { setVessels({ state: 'loading' }); setOffset(v => v + 25); }}/>
    </EnterpriseActions></>}</section>;
    // DESIGN-02 (Main.dc.html): one muted context line under the title (vehicle · code · name · server read time, the compact
    // composition notice) with the page actions (Refresh, Switch vehicle) as small buttons at its end. The staleness hint stays
    // for assistive technology and on the Refresh button; offline speaks visibly.
    const toolbar = <EnterpriseActions align="end" className="today-card-toolbar" aria-label={localizedText(language, "pairs.m_76ee6d9d280d1972")}><RefreshButton size="sm" title={t.stale} disabled={offline || data.state === 'loading'} onClick={refresh} label={t.refresh}/><Button variant="ghost" size="sm" onClick={() => onNavigate('/app/today')}><ArrowLeft data-inline-navigation-icon aria-hidden="true"/>{t.switch}</Button></EnterpriseActions>;
    return <section aria-label={localizedText(language, "pairs.m_14d5741b2e6e2585")} aria-busy={!offline && data.state === 'loading'} data-today-state={offline ? 'offline' : data.state}>
    {data.state === 'loading' ? <><div className="today-context-line">{toolbar}</div><p role="status">{offline ? t.offlineEmpty : t.loading}</p></> : data.state === 'error' ? <><div className="today-context-line">{toolbar}</div><TodayError code={data.status} contract={data.contract} retry={refresh} offline={offline} t={t}/></> : <>
      <div className="today-context-line">
        <h2 className="today-context-line__vessel"><span className="sr-only">{t.context}: </span>{data.data.vessel.kind === 'Tug' ? (localizedText(language, "pairs.m_306aaabcb4e04a9f")) : (localizedText(language, "pairs.m_bb1dbfbac5d5c650"))} · {data.data.vessel.code} · {presentTitle(data.data.vessel.name)}</h2>
        <span className="today-context-line__read">{t.read}: <DateTimeText value={data.data.readAt}/></span>
        <TodayViewStateNotice state={data.data.viewState} t={t}/>
        {toolbar}
      </div>
      <p role="status" className={offline ? 'today-offline-note' : 'sr-only'}>{offline ? t.offline : t.stale}</p>
      <TodayOverview data={data.data} language={language}/>
      <div className="today-layout">
        <TodayBoard data={data.data} language={language} t={t} onNavigate={onNavigate}/>
        <aside className="today-panel today-coverage-panel"><div className="today-panel__head"><h3>{t.coverage}</h3></div><ul className="today-source-coverage">{data.data.coverage.map(c => <li key={c.source} data-status={c.status}>{t[c.source as keyof typeof t]}: {t[c.status as keyof typeof t]}</li>)}</ul></aside>
      </div>
      {data.data.cards.items.length === 0 ? <p>{t.empty}</p> : <h3 className="today-all-items">{cardsCopy[language].allItems}</h3>}
      {data.data.cards.items.map(card => {
                const open = expanded === card.key;
                const disclosureId = card.key === 'regulatory-draft' ? 'today-why' : `today-why-${card.key.replace(/[^a-z0-9-]/g, '-')}`;
                const PriorityIcon = card.priority === 'Attention' ? TriangleAlert : card.priority === 'Review' ? CircleHelp : Info;
                return <article key={card.key} className="product-detail today-feed-card" data-priority={card.priority} aria-label={card.source === 'TugJob' ? `${t.TugJob} ${card.key.slice('tug-job:'.length)}` : `${t[card.priority as keyof typeof t]} · ${t[card.source as keyof typeof t]}`}><div className="today-feed-card-header"><h3>{t[card.priority as keyof typeof t]} · {t[card.source as keyof typeof t]}</h3><Badge tone={todayPriorityTone(card.priority)}><PriorityIcon aria-hidden="true"/>{t[card.priority as keyof typeof t]}</Badge></div>
          {card.source === 'TugJob' && <p>{t.jobReference}: {card.key.slice('tug-job:'.length)}</p>}
          <p>{t[card.reason as keyof typeof t]}</p>
          <TodayCardSource source={card.sourceRef} language={language} t={t}/>
          <p>{card.owner ? `${t.ownerRole}: ${card.owner}` : t.owner}</p>
          <div className="today-feed-card-actions"><Button variant="outline" onClick={() => onNavigate(card.href)}>{t[card.nextAction as keyof typeof t]}<ArrowUpRight aria-hidden="true"/></Button>
          <Button variant="ghost" aria-expanded={open} aria-controls={disclosureId} disabled={offline} onClick={event => {
                        disclosureButton.current = event.currentTarget;
                        setWhy({ state: 'loading' });
                        setExpanded(open ? null : card.key);
                    }}>{open ? t.close : t.why}</Button></div>
          {open && !offline && <section id={disclosureId} aria-label={t.why} aria-live="polite">{why.state === 'loading' ? <p role="status">{t.loading}</p> : why.state === 'error' ? <TodayError code={why.status} contract={why.contract} retry={() => { disclosureButton.current?.focus(); setWhy({ state: 'loading' }); setWhyAttempt(v => v + 1); }} offline={offline} t={t}/> : <TodayExplanation why={why.data} language={language} t={t}/>}</section>}
        </article>;
            })}
      <EnterprisePagination label={localizedText(language, "pairs.m_790248ce9984ffa4")} previous={t.previousCards} next={t.nextCards} previousDisabled={offline || cardOffset === 0} nextDisabled={offline || !data.data.cards.hasMore || cardOffset >= 100000} onPrevious={() => { setExpanded(null); setWhy({ state: 'loading' }); setData({ state: 'loading' }); setCardOffset(v => Math.max(0, v - 25)); }} onNext={() => { setExpanded(null); setWhy({ state: 'loading' }); setData({ state: 'loading' }); setCardOffset(v => v + 25); }}/>
    </>}
  </section>;
}
// DESIGN-02 (Main.dc.html "Bugün", PO 14.12.2026): "My work" is one dense table of the items the server returned, in the
// server's order (Attention, Review, Advisory). Nothing is added, ranked or coloured green by the browser; the next-step link
// is the item's own link, and the detailed cards with their "Why?" disclosure stay below. No in-page tabs.
function TodayBoard({ data, language, t, onNavigate }: {
    data: service.Today;
    language: AppLocale;
    t: Record<keyof typeof copy.en, string>;
    onNavigate: (href: string) => void;
}) {
    const c = cardsCopy[language], items = data.cards.items, headingId = useId();
    if (items.length === 0)
        return null;
    const word = (key: string) => t[key as keyof typeof t] ?? key;
    const tugRef = (key: string) => key.startsWith('tug-job:') ? ` · ${key.slice('tug-job:'.length, 'tug-job:'.length + 8)}` : '';
    const open = (href: string) => (event: { preventDefault: () => void }) => { event.preventDefault(); onNavigate(href); };
    return <section className="today-board today-panel" data-testid="today-board" aria-labelledby={headingId}>
      <div className="today-panel__head"><h3 id={headingId}>{c.myWork}</h3></div>
      <div className="today-panel__scroll"><table className="today-table">
        <thead><tr><th scope="col">{c.colRecord}</th><th scope="col">{c.reason}</th><th scope="col">{c.colNextStep}</th><th scope="col">{c.colPriority}</th></tr></thead>
        <tbody>{items.map(card => <tr key={card.key} data-priority={card.priority}>
          <td>{word(card.source)}{tugRef(card.key)}</td>
          <td>{word(card.reason)}</td>
          <td><a href={card.href} onClick={open(card.href)}>{word(card.nextAction)}</a></td>
          <td><Badge tone={todayPriorityTone(card.priority)}>{word(card.priority)}</Badge></td>
        </tr>)}</tbody>
      </table></div>
    </section>;
}
function TodayError({ code, contract, retry, offline, t }: {
    code: number;
    contract?: boolean;
    retry: () => void;
    offline: boolean;
    t: Record<keyof typeof copy.en, string>;
}) {
    // Deterministic status → message mapping (61.03 §33). 0 = network/timeout abort. Only a client
    // decoder failure is a validation failure; an HTTP 502/503/504 response is "source unavailable".
    const message = contract ? t.contract : code === 401 ? t.login : code === 403 ? t.denied : code === 404 ? t.missing : code === 429 ? t.rateLimited : t.error;
    return <div role="alert" tabIndex={-1} ref={focusError} data-error-status={code} data-error-kind={contract ? 'contract' : code === 0 ? 'network' : 'http'}><p>{message}</p>{code === 401 ? <a href={loginHref()}>{t.login}</a> : <button disabled={offline} onClick={retry}>{t.retry}</button>}</div>;
}
// DEV-023: the composition state is shown as text + icon; only Ready omits the "not all clear" caveat
// and even Ready never states readiness or verification.
function TodayViewStateNotice({ state, t }: {
    state: service.TodayViewState;
    t: Record<keyof typeof copy.en, string>;
}) {
    const Icon = state === 'Ready' ? Info : TriangleAlert;
    const text = state === 'Ready' ? t.viewReady : state === 'Empty' ? t.viewEmpty : state === 'Partial' ? t.viewPartial : t.viewUnavailable;
    // DESIGN-02: one compact line (icon + text, truncated); focusing or tapping it shows the whole explanation, and the full
    // text is always in the DOM (title + accessible text), so the honesty caveat is never hidden.
    return <p className="today-view-state" data-view-state={state} tabIndex={0} title={text}><Icon aria-hidden="true"/>{text}</p>;
}
function TodayCardSource({ source, language, t }: {
    source: service.TodaySourceRef;
    language: AppLocale;
    t: Record<keyof typeof copy.en, string>;
}) {
    return <dl className="today-card-source" aria-label={localizedText(language, "pairs.m_10c331bd1a515ec2")}>
      <div><dt>{t.sourceOwner}</dt><dd>{t[source.owner]}</dd></div>
      <div><dt>{localizedText(language, "pairs.m_2e37798ea762793a")}</dt><dd>{t[source.kind as keyof typeof t]} · {source.id}</dd></div>
      <div><dt>{localizedText(language, "pairs.m_291f25245b3342d1")}</dt><dd>{source.revision ?? t.noRevision}</dd></div>
      <div><dt>{t.sourceSaved}</dt><dd>{source.savedAt ? <DateTimeText value={source.savedAt}/> : t.noRevision}</dd></div>
    </dl>;
}
function TodayExplanation({ why, language, t }: {
    why: service.Why;
    language: AppLocale;
    t: Record<keyof typeof copy.en, string>;
}) {
    return <><p>{t[why.reason as keyof typeof t]}</p><p>{t.rule}: {why.rule}</p>
    {why.source && <dl className="today-why-lineage" aria-label={localizedText(language, "pairs.m_b8ae2d08ef1646de")}><div><dt>{localizedText(language, "pairs.m_10c331bd1a515ec2")}</dt><dd>{t[why.source.kind as keyof typeof t]}</dd></div><div><dt>{localizedText(language, "pairs.m_2e37798ea762793a")}</dt><dd>{why.source.id}</dd></div><div><dt>{localizedText(language, "pairs.m_291f25245b3342d1")}</dt><dd>{why.source.revision ?? t.unknown}</dd></div></dl>}
    <p>{t.read}: <DateTimeText value={why.readAt}/></p><p>{t.currentOwner}: {why.owner ?? t.unknown}</p>
    {why.inputs && <p>{t.counts}: {why.inputs.known} / {why.inputs.missing} / {why.inputs.unknown}</p>}
    {why.tug && <TodayTugExplanation detail={why.tug} language={language}/>}
    {why.maintenance && <><p>{dueState(why.maintenance.calculation.state, language === 'en')} · {dueReason(why.maintenance.calculation.reason, language === 'en')}</p>
      <p>{t.lineage}: {why.maintenance.planRevision} / {why.maintenance.assetRevision}</p><p>{t.currentAsset}: {why.maintenance.currentAssetRevision ?? t.unknown}</p>
      <p>{t.planReference}: {why.maintenance.planId}</p><p>{t.assetReference}: {why.maintenance.assetId}</p>
      <p>{t.algorithm}: {why.maintenance.calculation.algorithm}</p><p>{t.observationAssessment}: {why.maintenance.observationState === 'NotRequested' ? t.noObservation : dueReason(why.maintenance.observationState, language === 'en')}</p>
      <p>{t.boundary}: <DateTimeText value={why.maintenance.calculation.nextDueDate} language={language} empty={t.unknown}/> / {why.maintenance.calculation.nextDueMeter ?? t.unknown}</p></>}
    <p>{t.provenance}: {why.provenance}</p><p>{t.saved}: {why.savedAt ?? t.unknown}</p><p>{t.observed}: {why.sourceObservedAt ?? t.unknown}</p><p>{t.freshness}</p>
    <p>{t.blockers}</p><ul>{why.blockers.map(b => <li key={b}>{t[b as keyof typeof t]}</li>)}</ul></>;
}

// The vessels of one server page as the standard grid. The open action keeps its visible label with the vessel identity as hidden text
// (WCAG 2.5.3), and a double-click or Enter on the row opens the same Today context.
function TodayVesselGrid({ vessels, language, empty, label, onOpen }: { vessels: readonly api.Vessel[]; language: AppLocale; empty: string; label: string; onOpen: (vessel: api.Vessel) => void }) {
    const a = analyticsCopy[language], identity = (v: api.Vessel) => `${v.code} · ${v.name}`, kind = (k: string) => k === 'Tug' ? a.val_TUG : a.val_SHIP;
    const columns: GridColumn<api.Vessel>[] = [
        { key: 'vessel', header: a.vessel, value: identity, sortable: true, filter: { kind: 'text' }, keep: true, cell: v => { const Icon = v.kind === 'Tug' ? Anchor : Ship;
            return <span className="enterprise-vessel-card-identity" title={identity(v)}><Icon aria-hidden="true"/> <strong dir="auto">{v.code}</strong> · <span dir="auto">{v.name}</span></span>; } },
        { key: 'kind', header: commandCopy[language].vesselKind, value: v => v.kind, text: v => kind(v.kind), cell: v => kind(v.kind), sortable: true, filter: occurring(vessels, v => v.kind, kind) },
        { key: 'open', header: localizedText(language, "pairs.m_dc42cf81fa770206"), searchable: false, exported: false,
            cell: v => <Button variant="outline" size="sm" onClick={() => onOpen(v)}><span>{localizedText(language, "pairs.m_dc42cf81fa770206")}{' '}<span className="sr-only">{identity(v)}</span></span><ArrowUpRight aria-hidden="true"/></Button> },
    ];
    return <ListGrid id="today-vessels" label={label} language={language} rows={vessels} columns={columns} rowKey={v => v.id} rowLabel={identity} onOpen={onOpen} emptyText={empty}/>;
}
