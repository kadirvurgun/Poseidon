import { DateTimeText } from '../components/DateTimeText';
import { sourceText, localizedTuple } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import { presentationLabel } from "../i18n/labels";
import { type Locale as AppLocale } from "../i18n";
import { useState } from 'react';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { ListGrid } from './ListGrid';
import { ContextLine, shortNotice } from './ContextLine';
import { crewProfileStatuses, type CrewPage, type CrewRosterFilter, type CrewRow } from './crew-api';
import { localizedCopy } from '../i18n/messages';
const serverCopy = localizedCopy('CrewCompliance_tsx_copy');
type Language = AppLocale;
type Presence = CrewRow['presenceState'];
const states: Presence[] = ['Draft', 'Unknown', 'Stale', 'OutsidePeriod', 'PlannedDeclaration', 'OnboardDeclaration'];
const stateFilters: Record<Presence, [
    string,
    string
]> = {
    Draft: [sourceText("tr", "pairs.m_6f7b0af9992cd6bf"), sourceText("en", "pairs.m_6f7b0af9992cd6bf")], Unknown: [sourceText("tr", "pairs.m_a71381b94e75035f"), sourceText("en", "pairs.m_a71381b94e75035f")], Stale: [sourceText("tr", "pairs.m_e7f1bcca9edad96b"), sourceText("en", "pairs.m_e7f1bcca9edad96b")],
    OutsidePeriod: [sourceText("tr", "pairs.m_7f450dec4fcb9b86"), sourceText("en", "pairs.m_7f450dec4fcb9b86")], PlannedDeclaration: [sourceText("tr", "pairs.m_2c89421188f82b00"), sourceText("en", "pairs.m_2c89421188f82b00")], OnboardDeclaration: [sourceText("tr", "pairs.m_342dfad50607d19c"), sourceText("en", "pairs.m_342dfad50607d19c")],
};
export const crewPresences: readonly Presence[] = states;
/** Declarations are no decision about qualification or minimum manning. */
export const crewRosterNote = (language: Language) => localizedText(language, 'pairs.m_32b1d7038ddf9b02');
export function crewPresenceLabel(state: Presence, language: Language) {
    const labels = {
        Draft: [sourceText("tr", "pairs.m_1ebef739276de753"), sourceText("en", "pairs.m_1ebef739276de753")], Unknown: [sourceText("tr", "pairs.m_30e8d4e0d97ffc31"), sourceText("en", "pairs.m_30e8d4e0d97ffc31")],
        Stale: [sourceText("tr", "pairs.m_dd561645c38feea1"), sourceText("en", "pairs.m_dd561645c38feea1")],
        OutsidePeriod: [sourceText("tr", "pairs.m_e0929289f109a824"), sourceText("en", "pairs.m_e0929289f109a824")],
        PlannedDeclaration: [sourceText("tr", "pairs.m_ba800f3f3457ea46"), sourceText("en", "pairs.m_ba800f3f3457ea46")],
        OnboardDeclaration: [sourceText("tr", "pairs.m_44383f531ac169ca"), sourceText("en", "pairs.m_44383f531ac169ca")],
    };
    return localizedTuple(labels[state], language, 1);
}
export function CrewEnterpriseRoster({ page, language, locked, rosterHref, onNavigate, onPage, filter, onFilter, create, onEdit }: {
    page: CrewPage;
    language: Language;
    locked: boolean;
    rosterHref: string;
    onNavigate: (href: string) => void;
    onPage: (offset: number) => void;
    filter?: CrewRosterFilter;
    onFilter?: (filter: CrewRosterFilter) => void;
    /** New and Edit open the assignment form of this page; left out when the reader may not write. */
    create?: { label: string; run: () => void; blocked: string | null } | null;
    onEdit?: (row: CrewRow) => void;
}) {
    const s = serverCopy[language];
    const [query, setQuery] = useState(filter?.q ?? ''), [status, setStatus] = useState<string>(filter?.status ?? '');
    const [state, setState] = useState<Presence | ''>('');
    const [department, setDepartment] = useState('');
    const departments = [...new Set(page.items.map(item => item.department).filter((value): value is string => value !== null))].sort((a, b) => a.localeCompare(b, language));
    const rows = page.items.filter(item => (!state || item.presenceState === state) && (!department || item.department === department));
    const unknown = localizedText(language, "pairs.m_a5a7675bd7000dbd");
    const withheld = localizedText(language, "pairs.m_1b161b9f4d3717c7");
    const declared = page.items.filter(item => item.presenceState === 'OnboardDeclaration' || item.presenceState === 'PlannedDeclaration').length;
    const review = page.items.filter(item => item.presenceState === 'Stale' || item.presenceState === 'Unknown').length;
    const profile = (item: CrewRow) => `${rosterHref}/crew-profile/${item.id}`;
    const pages = <nav className="product-pagination crew-enterprise-pagination" aria-label={localizedText(language, "pairs.m_daf5378382795670")}><span>{localizedText(language, "pairs.m_787c0ab9ac46bc37")}</span><span>{localizedText(language, "pairs.m_184525c5f4abe995")} {Math.floor(page.offset / 25) + 1}</span><Button variant="outline" disabled={page.offset === 0 || locked} onClick={() => onPage(Math.max(0, page.offset - 25))}>{localizedText(language, "pairs.m_2f7d24c724255a10")}</Button><Button variant="outline" disabled={!page.hasMore || locked} onClick={() => onPage(page.offset + 25)}>{localizedText(language, "pairs.m_93a493ffda9a1959")}</Button></nav>;
    const said = (id: string) => localizedText(language, 'pairs.m_' + id);
    const figure = (id: string, value: number) => <span><span>{said(id)}</span> <strong>{new Intl.NumberFormat(language).format(value)}</strong></span>;
    // One toolbar: the search of the whole vessel on the server, then the two filters of the page that is shown.
    const toolbar = <>{onFilter && <form className="list-toolbar" role="search" aria-label={s.search} onSubmit={event => { event.preventDefault(); onFilter({ q: query.trim() || undefined, status: (status || undefined) as CrewRosterFilter['status'] }); }}>
        <input type="search" aria-label={s.search} placeholder={s.search} maxLength={100} value={query} disabled={locked} onChange={event => setQuery(event.target.value)}/>
        <select aria-label={s.profileStatus} value={status} disabled={locked} onChange={event => setStatus(event.target.value)}><option value="">{s.profileStatus}</option>{crewProfileStatuses.map(value => <option key={value} value={value}>{(s as Record<string, string>)['ps_' + value]}</option>)}</select>
        <Button type="submit" variant="outline" size="sm" disabled={locked}>{s.search}</Button>
        {(filter?.q || filter?.status) && <Button type="button" variant="ghost" size="sm" disabled={locked} onClick={() => { setQuery(''); setStatus(''); onFilter({}); }}>{s.clear}</Button>}</form>}
      <div className="list-toolbar" role="group" aria-label={said('39ea59efefa44acf')}>
        <select aria-label={said('ce23a5bf1cb267e3')} value={state} disabled={locked} onChange={event => setState(event.target.value as Presence | '')}><option value="">{said('7e1de9557e6b30fd')}</option>{states.map(value => <option value={value} key={value}>{localizedTuple(stateFilters[value], language, 1)}</option>)}</select>
        <select aria-label={said('3b1cbbb26d2a528c')} value={department} disabled={locked} onChange={event => setDepartment(event.target.value)}><option value="">{said('1d0caa31652eab45')}</option>{departments.map(value => <option key={value}>{value}</option>)}</select>
        {(state || department) && <Button variant="ghost" size="sm" disabled={locked} onClick={() => { setState(''); setDepartment(''); }}>{said('82b8bb60a3e95b62')}</Button>}</div></>;
    const footer = <><p className="crew-enterprise-result-count" role="status">{presentationLabel(language, 'crewRosterCount', { visible: new Intl.NumberFormat(language).format(rows.length), total: new Intl.NumberFormat(language).format(page.items.length) })}
        {page.matchCount != null && <> · {s.matches.replace('{{count}}', new Intl.NumberFormat(language).format(page.matchCount))}</>}{page.filterTruncated && <> · {s.truncated}</>}</p>{pages}</>;
    return <section className="crew-enterprise-roster" aria-label={said('4fef42ab5d172992')}>
        <ContextLine language={language} details={<><p>{crewRosterNote(language)}</p><p>{said('d866166a42c4849e')}: {said('bc2f44ad20dd253a')}. {said('2664e6b67c520ea6')}: {said('dc384e3af775ef58')}.</p></>}>
          <span>{shortNotice('declared', language)}</span>{figure('3ba2e2a37994fbb2', page.items.length)}{figure('d866166a42c4849e', declared)}{figure('2664e6b67c520ea6', review)}{figure('4201d757ecd5f136', page.items.filter(item => item.presenceState === 'Draft').length)}
        </ContextLine>
        <ListGrid id="crew-roster" label={localizedText(language, "pairs.m_5fee12d42e0d584a")} language={language} rows={rows} rowKey={item => item.id} rowLabel={item => item.fullName ?? withheld} searchable={!onFilter}
          onOpen={item => onNavigate(profile(item))} create={create} toolbar={toolbar}
          commands={onEdit && page.canWrite ? [{ key: 'edit', kind: 'edit', disabledReason: () => locked ? create?.blocked ?? '' : null, run: ([item]) => onEdit(item) }] : []}
          emptyText={page.items.length === 0 ? <><strong>{localizedText(language, "pairs.m_16af712d0e2ac44f")}</strong> <span>{localizedText(language, "pairs.m_24435511a9d92dca")}</span></> : <><strong>{localizedText(language, "pairs.m_f18d932d4e6ce405")}</strong> <span>{localizedText(language, "pairs.m_e7e4b65319267171")}</span></>}
          columns={[{ key: 'name', header: localizedText(language, "pairs.m_f04dc1ac65b41999"), value: item => item.fullName, sortable: true, cell: item => <a href={profile(item)} onClick={event => { event.preventDefault(); onNavigate(profile(item)); }}>{item.fullName ?? withheld}</a> },
            { key: 'rank', header: localizedText(language, "pairs.m_2a71ee9d575cc57d"), value: item => item.rank, cell: item => item.rank ?? unknown, sortable: true }, { key: 'capacity', header: localizedText(language, "pairs.m_be47e945be197f43"), value: item => item.capacity, cell: item => item.capacity ?? unknown, sortable: true },
            { key: 'department', header: localizedText(language, "pairs.m_3b1cbbb26d2a528c"), value: item => item.department, cell: item => item.department ?? unknown, sortable: true },
            { key: 'nationality', header: localizedText(language, "pairs.m_772cc086671705f3"), value: item => item.nationality, cell: item => item.nationality ?? (item.nationalityState === 'Withheld' ? withheld : unknown) },
            { key: 'period', header: localizedText(language, "pairs.m_20c8fd7c94a7ce75"), value: item => item.from, sortable: true, cell: item => <span><DateTimeText value={item.from} language={language} empty={unknown}/> – <DateTimeText value={item.to} language={language} empty={unknown}/></span> },
            { key: 'presence', keep: true, header: localizedText(language, "pairs.m_ce23a5bf1cb267e3"), value: item => item.presenceState, cell: item => <Badge tone={item.presenceState === 'Stale' || item.presenceState === 'Unknown' ? 'warning' : 'neutral'}>{crewPresenceLabel(item.presenceState, language)}</Badge> }]}
          footer={footer}/>
  </section>;
}
