import { sourceText, localizedTuple } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { TugAuditRevision } from './TugAuditRevision';
import { Button } from '../components/ui/button';
import { AboutNote, afterFirstSentence, EntityGrid, defaultGridQuery, firstSentence, type GridQuery } from '../components/patterns';
import { EnterpriseActions, EnterpriseFormGrid, EnterpriseSectionHeader } from './EnterprisePatterns';
import { Check, Copy, ExternalLink, Filter, RotateCcw, X } from 'lucide-react';
import { presentationText } from '../i18n/presentation';
import './audit-enterprise.css';
import { useEffect, useState } from 'react';
import { ApiError, vessels as readVessels, type Vessel } from './api';
import { auditCursorPage, auditDetail, auditEntityCodes, auditPage, auditPageCursor, auditPeople, auditRecordHref, auditTypes, changes } from './audit-api';
import type { AuditPage, AuditPerson, AuditRecord, AuditSort } from './audit-api';
import { PersonRef } from './person-directory';
type Load<T> = {
    state: 'loading';
} | {
    state: 'ok';
    data: T;
} | {
    state: 'error';
    status: number;
    code?: string;
};
const reasons: Record<string, readonly [
    string,
    string
]> = {
    PREPARATION_COMMAND: [sourceText("tr", "pairs.m_e8382c108ebe19cf"), sourceText("en", "pairs.m_e8382c108ebe19cf")],
    FILE_TRANSPORT: [sourceText("tr", "pairs.m_3e6e66db2df245fd"), sourceText("en", "pairs.m_3e6e66db2df245fd")],
    OFFLINE_LIFECYCLE: [sourceText("tr", "pairs.m_09526a54f3e1d59a"), sourceText("en", "pairs.m_09526a54f3e1d59a")],
    REGULATORY_WORKFLOW: [sourceText("tr", "pairs.m_f17fadad45b6d9c3"), sourceText("en", "pairs.m_f17fadad45b6d9c3")],
    HUMAN_REVIEW_WORKFLOW: [sourceText("tr", "pairs.m_318ed74fe7335341"), sourceText("en", "pairs.m_318ed74fe7335341")],
    SOURCE_QUALIFICATION: [sourceText("tr", "pairs.m_69a95f5785d1fe05"), sourceText("en", "pairs.m_69a95f5785d1fe05")],
};
const actionKeys: Record<string, string> = { Added: "pairs.m_933d201dceb0376a", Modified: "pairs.m_1cb814c6f2835d9d", Deleted: "pairs.m_16978605d10ea04d" };
/** Server write-audit enum (Added/Modified/Deleted) shown with the same localized labels as the action filter. */
function auditActionText(action: string, language: AppLocale | boolean) {
    const key = actionKeys[action];
    return key ? localizedText(language, key) : action;
}
function reasonText(row: AuditRecord, en: boolean) {
    if (row.reasonStatus === 'SystemOperation')
        return localizedText(en, "pairs.m_b09e5aa499638cdd");
    if (row.reasonStatus === 'RecordedProtected')
        return localizedText(en, "pairs.m_4ad59cfbaa13bf64");
    if (row.reasonStatus === 'RecordedControlledCode') {
        const value = changes(row.changeSummary, row.entityType).find(x => x.field === 'TechnicalReasonCode')?.after;
        return value && reasons[value] ? localizedTuple(reasons[value], en, 1) : localizedText(en, "pairs.m_7c5301f9e1891eed");
    }
    return localizedText(en, "pairs.m_7c5301f9e1891eed");
}
// QA-062 remainder (UAT 30.12.2026): the server sorts and pages every matching record; the grid shows one server page of 25 and asks for another
// page or order through the address (sort, dir, cursor), so a sort is never limited to the rows on the screen.
const columnSorts: Record<string, AuditSort> = { at: 'time', actor: 'actor', action: 'action', record: 'entityType' };
const sortColumns: Record<AuditSort, string> = { time: 'at', actor: 'actor', action: 'action', entityType: 'record' };
/** The person filter: part of a name finds people the reader may see by name; the chosen account goes to the server as actorId. */
function PersonFilter({ initial, language }: { initial: string | null; language: AppLocale }) {
    const [chosen, setChosen] = useState<string>(initial ?? ''), [q, setQ] = useState(''), [found, setFound] = useState<{ q: string; items: AuditPerson[]; incomplete: boolean } | null>(null);
    useEffect(() => {
        if (q.trim().length < 2) return;
        const c = new AbortController(), timer = setTimeout(() => { auditPeople(q, c.signal).then(r => setFound({ q, ...r }), () => setFound({ q, items: [], incomplete: false })); }, 250);
        return () => { clearTimeout(timer); c.abort(); };
    }, [q]);
    const items = found && found.q === q && q.trim().length >= 2 ? found.items : [];
    return <label>{copy(language, 'personFilter')}
      <input type="hidden" name="actorId" value={chosen}/>
      <input type="search" maxLength={100} aria-label={copy(language, 'personSearch')} placeholder={copy(language, 'personSearch')} value={q} onChange={e => setQ(e.target.value)}/>
      <select aria-label={copy(language, 'personFilter')} value={chosen} onChange={e => setChosen(e.target.value)}>
        <option value="">{copy(language, 'personAll')}</option>
        {chosen && !items.some(p => p.accountId === chosen) && <option value={chosen}>{copy(language, 'personChosen')}</option>}
        {items.map(p => <option key={p.accountId} value={p.accountId}>{p.displayName}</option>)}
      </select>
      {chosen && <small data-person-chosen><PersonRef id={chosen} locale={language}/></small>}
      {found && found.q === q && q.trim().length >= 2 && (items.length === 0 ? <small role="status">{copy(language, 'personNone')}</small> : found.incomplete && <small>{copy(language, 'personMore')}</small>)}
    </label>;
}
/** The whole identifier is copied with one press; the button says whether it worked. The row does not open. */
function CopyId({ value, language }: { value: string; language: AppLocale }) {
    const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle');
    const label = presentationText(state === 'idle' ? 'copy.copy' : state === 'copied' ? 'copy.copied' : 'copy.failed', undefined, language);
    return <Button type="button" variant="ghost" size="icon-sm" className="audit-copy" aria-label={label} title={label} data-state={state}
        onClick={event => { event.stopPropagation(); Promise.resolve().then(() => navigator.clipboard.writeText(value)).then(() => setState('copied'), () => setState('failed')); }}>
        {state === 'copied' ? <Check aria-hidden="true"/> : <Copy aria-hidden="true"/>}</Button>;
}
// U-15 (PO UAT 05.12.2026): localized object/actor labels instead of class names and ids; local Turkish time.
const copy = (language: AppLocale, key: string, options?: Record<string, unknown>) => localizedText(language, `copies.AuditWorkspace_tsx_copy.${key}`, options);
export function auditEntityLabel(code: string, language: AppLocale) {
    return copy(language, `entity_${Object.values(auditEntityCodes).includes(code) ? code : 'unknown'}`);
}
export function auditActorLabel(display: string, language: AppLocale) {
    return copy(language, `actor_${['System', 'CurrentUser', 'TenantUser', 'Withheld'].includes(display) ? display : 'UnknownUser'}`);
}
/** dd.MM.yyyy HH:mm in Europe/Istanbul (TSİ), independent of the browser zone and locale ordering. */
export function auditLocalTime(iso: string, language: AppLocale) {
    const parts = Object.fromEntries(new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/Istanbul', day: '2-digit', month: '2-digit', year: 'numeric',
        hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).formatToParts(new Date(iso)).map(p => [p.type, p.value]));
    return `${parts.day}.${parts.month}.${parts.year} ${parts.hour}:${parts.minute} ${copy(language, 'zone')}`;
}
export function AuditWorkspace({ language, selected, query = '', allowed, onNavigate }: {
    language: AppLocale;
    selected: string | null;
    query?: string;
    allowed: boolean | null;
    onNavigate: (href: string) => void;
}) {
    const en = language === 'en';
    const [page, setPage] = useState<Load<AuditPage>>({ state: 'loading' });
    const [detail, setDetail] = useState<Load<AuditRecord>>({ state: 'loading' });
    const [attempt, setAttempt] = useState(0);
    // QA-062 (UAT 29.12.2026): the vessel filter is a choice of the vessels the reader may see (directory read); when that read is refused or
    // fails the field stays the plain id input, so the filter never disappears.
    const [vesselChoices, setVesselChoices] = useState<Vessel[] | null>(null);
    const historyRead = page.state === 'ok';
    useEffect(() => {
        if (!allowed || !historyRead || vesselChoices)
            return;
        const c = new AbortController();
        readVessels(0, '', c.signal).then(next => setVesselChoices(next.items)).catch(() => undefined);
        return () => c.abort();
    }, [allowed, historyRead, vesselChoices]);
    useEffect(() => {
        if (!allowed)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        const load = async () => {
            setPage({ state: 'loading' });
            setDetail({ state: 'loading' });
            try {
                const data = await auditPage(query, c.signal);
                if (!active)
                    return;
                if (selected) {
                    const record = await auditDetail(selected, c.signal);
                    if (!active)
                        return;
                    setDetail({ state: 'ok', data: record });
                }
                setPage({ state: 'ok', data });
            }
            catch (error) {
                if (active) {
                    const status = error instanceof ApiError ? error.status : 0;
                    setPage({ state: 'error', status, code: error instanceof ApiError ? error.code : undefined });
                    setDetail({ state: 'error', status });
                }
            }
        };
        void load();
        return () => { active = false; clearTimeout(timer); c.abort(); };
    }, [allowed, query, selected, attempt]);
    const href = (id: string | null, value = query) => `/app/audit${id ? `/${id}` : ''}${value ? `?${value}` : ''}`;
    const params = new URLSearchParams(query), pageSize = Number(params.get('limit') ?? 25), sortKey = (params.get('sort') ?? 'time') as AuditSort;
    const gridQuery: GridQuery = { ...defaultGridQuery, sort: sortColumns[sortKey] ?? 'at', dir: params.get('dir') === 'asc' ? 'asc' : 'desc', page: auditCursorPage(params.get('cursor'), pageSize), pageSize };
    // A new order or page size starts at the first page; another page keeps the cutoff of the first read, so the pages stay one consistent list.
    const changeGrid = (next: GridQuery) => {
        const q = new URLSearchParams(query), sort = next.sort ? columnSorts[next.sort] : 'time';
        if (!sort) return;
        const reordered = sort !== sortKey || next.dir !== gridQuery.dir || next.pageSize !== pageSize;
        if (sort === 'time') q.delete('sort'); else q.set('sort', sort);
        if (next.dir === 'desc') q.delete('dir'); else q.set('dir', next.dir);
        if (next.pageSize === 25) q.delete('limit'); else q.set('limit', String(next.pageSize));
        // The position is counted in the page size the list is shown with now (a new size has already started again at the first page above).
        const cursor = reordered ? null : auditPageCursor(params.get('cursor') ?? (page.state === 'ok' ? page.data.nextCursor : null), next.page, next.pageSize);
        if (cursor) q.set('cursor', cursor); else q.delete('cursor');
        onNavigate(href(null, q.toString()));
    };
    // PO-UAT U-24: the grant is still being read; access is judged only after the answer.
    if (allowed === null)
        return <p role="status">{localizedText(en, "pairs.m_9a0c1205a0000002")}</p>;
    if (!allowed)
        return <p role="alert">{localizedText(en, "pairs.m_15521da446dac71b")}</p>;
    return <section className="audit-workspace" aria-label={localizedText(en, "pairs.m_9f8662ba28b5b4fc")}>
    {/* UAT-QA-031: what the list holds stays in sight; what it leaves out (security events, missing history) is in the About note. */}
    <p>{firstSentence(localizedText(en, "pairs.m_eee03f844cd0f235"))}</p><AboutNote language={language}>{afterFirstSentence(localizedText(en, "pairs.m_eee03f844cd0f235"))}</AboutNote>
    <form key={query} className="audit-filters" onSubmit={e => {
            e.preventDefault();
            const data = new FormData(e.currentTarget);
            const next = new URLSearchParams(), current = new URLSearchParams(query);
            for (const key of ['sort', 'dir', 'limit']) { const kept = current.get(key); if (kept) next.set(key, kept); }
            for (const key of ['vesselId', 'actorId', 'resourceId', 'entityType', 'action', 'from', 'to']) {
                const value = String(data.get(key) ?? '').trim();
                if (value)
                    next.set(key, value);
            }
            onNavigate(href(null, next.toString()));
        }}>
      <EnterpriseFormGrid><legend>{localizedText(en, "pairs.m_9f8662ba28b5b4fc")}</legend>
      <label>{localizedText(en, "pairs.m_c1ad7a5b833649d6")}{vesselChoices?.length ? <select name="vesselId" defaultValue={new URLSearchParams(query).get('vesselId') ?? ''}>
        <option value="">{copy(language, 'vesselAll')}</option>{vesselChoices.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}</select>
        : <input name="vesselId" maxLength={36} defaultValue={new URLSearchParams(query).get('vesselId') ?? ''}/>}</label>
      <PersonFilter initial={new URLSearchParams(query).get('actorId')} language={language}/>
      <label>{copy(language, 'fromDay')}<input type="date" name="from" defaultValue={new URLSearchParams(query).get('from') ?? ''}/></label>
      <label>{copy(language, 'toDay')}<input type="date" name="to" defaultValue={new URLSearchParams(query).get('to') ?? ''}/></label>
      <label>{localizedText(en, "pairs.m_8612eac9020efdab")}<input name="resourceId" maxLength={36} defaultValue={new URLSearchParams(query).get('resourceId') ?? ''}/></label>
      <label>{localizedText(en, "pairs.m_f0bff6f4be8b363a")}<select name="entityType" defaultValue={new URLSearchParams(query).get('entityType') ?? ''}><option value="">{localizedText(en, "pairs.m_75bae93ce2976538")}</option>{auditTypes.map(x => <option key={x} value={x}>{auditEntityLabel(auditEntityCodes[x], language)}</option>)}</select></label>
      <label>{localizedText(en, "pairs.m_d3e6f26569c924d2")}<select name="action" defaultValue={new URLSearchParams(query).get('action') ?? ''}><option value="">{localizedText(en, "pairs.m_75bae93ce2976538")}</option><option value="Added">{localizedText(en, "pairs.m_933d201dceb0376a")}</option><option value="Modified">{localizedText(en, "pairs.m_1cb814c6f2835d9d")}</option><option value="Deleted">{localizedText(en, "pairs.m_16978605d10ea04d")}</option></select></label>
      </EnterpriseFormGrid>
      <EnterpriseActions aria-label={localizedText(en, "pairs.m_f093245ea4c21985")}><Button type="submit"><Filter aria-hidden="true"/>{copy(language, 'applyFilters')}</Button><Button variant="outline" type="button" onClick={() => onNavigate('/app/audit')}><RotateCcw aria-hidden="true"/>{localizedText(en, "pairs.m_82b8bb60a3e95b62")}</Button></EnterpriseActions>
    </form>
    {page.state === 'loading' && <p role="status">{localizedText(en, "pairs.m_9e04b8b6eafff876")}</p>}
    {page.state === 'error' && <div role="alert"><p>{page.code === 'audit_page_too_deep' ? copy(language, 'pageTooDeep') : page.status === 403 ? (localizedText(en, "pairs.m_15521da446dac71b")) : page.status === 401 ? (localizedText(en, "pairs.m_a5811cfb5b422a85")) : page.status === 404 ? (localizedText(en, "pairs.m_a7941e4ded9276d0")) : (localizedText(en, "pairs.m_2d0cefd2d465cddd"))}</p><Button variant="outline" onClick={() => setAttempt(x => x + 1)}><RotateCcw aria-hidden="true"/>{localizedText(en, "pairs.m_044bf27da41fda96")}</Button></div>}
    {page.state === 'ok' && <><p>{localizedText(en, "pairs.m_f84203f3d0dbb0a4")}: {page.data.total}</p>
      {page.data.withheld > 0 && <p role="status" data-state="withheld">{copy(language, 'withheld', { count: page.data.withheld })}</p>}
      {/* m3: the person order groups the rows of one account together (by account, not alphabetically by name); withheld rows form one group. */}
      {sortKey === 'actor' && <p role="status" data-state="actor-grouped">{copy(language, 'actorGrouped')}</p>}
      {!page.data.items.length ? <p>{localizedText(en, "pairs.m_b6bca76490f43354")}</p> :
        // DEF-GRID-20261215: the history is evidence, so the grid has no command but the open row. The server filters and pages it (form above, pager below).
        // PO6-D / QA-062 (UAT 30.12.2026): the server sorts and pages all records of the filter above (time, record, action, person; ties by id),
        // the grid shows that page; the correlation id is shown whole and can be copied.
        <EntityGrid id="audit-history" label={localizedText(en, "pairs.m_9f8662ba28b5b4fc")} language={language} rows={page.data.items} rowKey={row => row.id} rowLabel={row => `${auditEntityLabel(row.entityCode, language)} ${auditLocalTime(row.occurredAt, language)}`}
          selection="none" openOnClick onOpen={row => onNavigate(href(row.id))} activeKey={selected} mode="server" total={page.data.total} searchable={false} query={gridQuery} onQueryChange={changeGrid}
          columns={[{ key: 'at', header: localizedText(en, "pairs.m_c4caad84b0f6020d"), value: row => row.occurredAt, text: row => auditLocalTime(row.occurredAt, language), sortable: true, cell: row => <time dateTime={row.occurredAt}>{auditLocalTime(row.occurredAt, language)}</time> },
            { key: 'record', header: localizedText(en, "pairs.m_d0c23c0c7de86db7"), value: row => row.entityCode, text: row => auditEntityLabel(row.entityCode, language), sortable: true,
              cell: row => <Button variant="link" className="audit-record-link" onClick={event => { event.stopPropagation(); onNavigate(href(row.id)); }}>{auditEntityLabel(row.entityCode, language)}</Button> },
            { key: 'action', header: localizedText(en, "pairs.m_d3e6f26569c924d2"), value: row => row.action, text: row => auditActionText(row.action, language), sortable: true, cell: row => auditActionText(row.action, language) },
            { key: 'actor', header: copy(language, "actorColumn"), value: row => row.actorDisplay, text: row => auditActorLabel(row.actorDisplay, language), sortable: true, cell: row => auditActorLabel(row.actorDisplay, language) },
            { key: 'correlation', header: copy(language, "correlationColumn"), value: row => row.correlationId ?? '', defaultHidden: true,
              cell: row => row.correlationId ? <span className="audit-correlation-cell"><code className="audit-correlation" title={row.correlationId}>{row.correlationId}</code><CopyId value={row.correlationId} language={language}/></span> : <code className="audit-correlation">—</code> }]}/>}</>}
    {selected && detail.state === 'ok' && page.state === 'ok' && <section className="product-detail" aria-label={localizedText(en, "pairs.m_2c31f8cf42dde138")}><EnterpriseSectionHeader title={localizedText(en, "pairs.m_2c31f8cf42dde138")} actions={<Button variant="ghost" size="icon" aria-label={localizedText(en, "pairs.m_99627faa6a096fa8")} title={localizedText(en, "pairs.m_99627faa6a096fa8")} onClick={() => onNavigate(href(null))}><X aria-hidden="true"/></Button>}/><dl className="enterprise-record-summary">
      <div><dt>{localizedText(en, "pairs.m_ec4066bcd7e4ac55")}</dt><dd>{auditActorLabel(detail.data.actorDisplay, language)}</dd></div>
      <div><dt>{localizedText(en, "pairs.m_40fe6e6c772556b6")}</dt><dd>{detail.data.roleContext ?? (localizedText(en, "pairs.m_4692577f9f59af00"))}</dd></div>
      <div className="audit-capability-summary"><dt>{localizedText(en, "pairs.m_27e1da592872c935")}</dt><dd>{detail.data.capabilityContext === null ? localizedText(en, "pairs.m_ffe74bc6484c16db") : <details><summary>{copy(language, "capabilityCount", { count: detail.data.capabilityContext.split(",").length })}</summary>{detail.data.capabilityContext.split(",").join(", ")}</details>}</dd></div>
      <div><dt>{localizedText(en, "pairs.m_540d9fd15a75d9b6")}</dt><dd>{reasonText(detail.data, en)}</dd></div>
      <div><dt>{localizedText(en, "pairs.m_07af3649fbc3d286")}</dt><dd>{detail.data.metadataStatus === 'Recorded' ? (localizedText(en, "pairs.m_79bfb63c6d5d8a16")) : (localizedText(en, "pairs.m_cc15d45c5d8bffe2"))}</dd></div>
      <div><dt>{localizedText(en, "pairs.m_565c33d809d6fb66")}</dt><dd>{detail.data.beforeVersion ?? '—'} → {detail.data.afterVersion ?? (localizedText(en, "pairs.m_cd6839b0e3657d73"))}</dd></div>
      <div><dt>{localizedText(en, "pairs.m_ee30ffc3e05c06ea")}</dt><dd>{detail.data.correlationId ? <span className="audit-correlation-cell"><code className="audit-correlation">{detail.data.correlationId}</code><CopyId value={detail.data.correlationId} language={language}/></span> : '—'}</dd></div>
    </dl>{detail.data.changeSummary === null ? <p>{localizedText(en, "pairs.m_b9974a091846907a")}</p> : <ul>{changes(detail.data.changeSummary, detail.data.entityType).map(c => <li key={c.field}>{c.field}: {c.evidence === 'Allowlisted' ? `${c.before ?? '—'} → ${c.after ?? '—'}` : c.evidence === 'RevisionReference' ? `${detail.data.beforeRevision ?? '—'} → ${detail.data.afterRevision ?? '—'}` : (localizedText(en, "pairs.m_33bdc1f5e4a999af"))}</li>)}</ul>}
      {(() => { const record = auditRecordHref(detail.data); return record && <EnterpriseActions align="start"><Button variant="outline" asChild><a href={record} data-action="open-record"><ExternalLink aria-hidden="true"/>{copy(language, 'openRecord')}</a></Button></EnterpriseActions>; })()}
      {detail.data.revisionHref && ['TugJob', 'TugJobRevision'].includes(detail.data.entityType) && <TugAuditRevision key={detail.data.id} auditId={detail.data.id} language={language}/>}
      {detail.data.revisionHref ? <EnterpriseActions align="start"><Button variant="outline" asChild><a href={detail.data.revisionHref}><ExternalLink aria-hidden="true"/>{localizedText(en, "pairs.m_1a815f2af28b7c6f")}</a></Button></EnterpriseActions> : <p>{localizedText(en, "pairs.m_a3908938204d6f10")}</p>}
    </section>}
  </section>;
}
