import { DateTimeText } from '../components/DateTimeText'
import { localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { AboutNote, afterFirstSentence, EntityGrid, firstSentence, useGridQueryState, type GridColumn } from '../components/patterns';
import { Badge } from '../components/ui/badge';
import { EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns';
import { temporalStates, type CertificateCapabilities, type CertificateDto, type CertificatePage, type CertificateScope } from './certificates-api';
import { certificateTemporal } from './certificate-copy';
import { certificateLocationPath, type CertificateLocation } from './certificate-location';
type Props = { caps: CertificateCapabilities; route: CertificateLocation; language: AppLocale; onNavigate: (href: string) => void };
const scopeWord = (scope: CertificateScope, language: AppLocale) => localizedText(language, scope === 'Vessel' ? "pairs.m_72b2d1a720a09207" : scope === 'Crew' ? "pairs.m_8a2309fc2ff8d602" : "pairs.m_ed2dd54be72d9571");
/** Vessel certificates, the protected crew declarations, or both; only the scopes the server offers to this reader. */
export function CertificateScopeField({ caps, route, language, onNavigate }: Props) {
    return <form aria-label={localizedText(language, "pairs.m_638f3dc0ddd842ea")} onSubmit={event => event.preventDefault()}><EnterpriseToolbar>
      <label>{localizedText(language, "pairs.m_7ce3d2dee6f18608")}<select value={route.scope ?? 'Vessel'} onChange={event => onNavigate(certificateLocationPath({ page: 'center', vessel: route.vessel, id: null, offset: 0, ...(event.target.value === 'Vessel' ? {} : { scope: event.target.value as CertificateScope }) }))}>
        {caps.scopes.map(scope => <option key={scope} value={scope}>{scopeWord(scope, language)}</option>)}
      </select></label></EnterpriseToolbar></form>;
}
/** The protected crew declarations of one vessel: the authorized page of the server, read only. The record opens at its owner. */
export function CertificateCenterView({ page, ...at }: Props & { page: CertificatePage }) {
    const { route, language, onNavigate } = at, en = language === 'en', [query, setQuery] = useGridQueryState();
    const unknown = localizedText(language, "pairs.m_ee32b29512abd890"), name = (row: CertificateDto) => row.content.documentName ?? row.content.metadata.declaration.certificateNumber ?? localizedText(language, "pairs.m_508a3af9057ca93b");
    const columns: GridColumn<CertificateDto>[] = [
        { key: 'name', header: localizedText(language, "pairs.m_fd67fb611a66fe30"), value: name, cell: r => <bdi>{name(r)}</bdi>, sortable: true },
        { key: 'scope', header: localizedText(language, "pairs.m_7ce3d2dee6f18608"), value: r => r.scope, cell: r => <Badge tone="neutral">{localizedText(language, r.scope === 'Vessel' ? "pairs.m_e50c79dfa3d76f1e" : "pairs.m_b52bb1d7f1ee92e9")}</Badge>, sortable: true },
        { key: 'issuer', header: localizedText(language, "pairs.m_381062193b369f22"), value: r => r.content.metadata.declaration.issuer ?? '', cell: r => r.content.metadata.declaration.issuer ?? unknown, sortable: true },
        { key: 'expiry', header: localizedText(language, "pairs.m_ccb4b1b86cd4a34b"), value: r => r.content.metadata.declaration.expiryDate ?? '', cell: r => <DateTimeText value={r.content.metadata.declaration.expiryDate} empty={unknown}/>, sortable: true },
        { key: 'calendar', header: localizedText(language, "pairs.m_74edb9597529c78a"), value: r => r.calendar.state, sortable: true, filter: { kind: 'select', options: temporalStates.map(value => ({ value, label: certificateTemporal(value, en) })) },
            cell: r => <Badge tone={r.calendar.state === 'EXPIRED' ? 'danger' : r.calendar.state === 'VALID' ? 'neutral' : 'warning'}>{certificateTemporal(r.calendar.state, en)}</Badge> }];
    const label = scopeWord(page.scope, language), move = (offset: number) => onNavigate(certificateLocationPath({ ...route, offset }));
    return <section aria-label={localizedText(language, "pairs.m_2d72a8a7f46ccfae")}><CertificateScopeField {...at}/>
    {page.crewCoverage === 'UNAVAILABLE_POLICY_OR_AUTHORITY' && <p role="alert">{localizedText(language, "pairs.m_01fe990a8e66d5bc")}</p>}
    {/* UAT-QA-031: the scope ("this page only") stays; what the calendar states are not is in the About note. */}
    <p>{firstSentence(localizedText(language, "pairs.m_07b0fdf3c163b443"))}</p><AboutNote language={language}>{afterFirstSentence(localizedText(language, "pairs.m_07b0fdf3c163b443"))}</AboutNote>
    <EntityGrid id="certificate-declarations" label={label} language={language} columns={columns} rows={page.items} rowKey={r => `${r.scope}/${r.id}`} rowLabel={name} query={query} onQueryChange={setQuery} selection="single"
      commands={[{ key: 'view', kind: 'view', run: ([r]) => onNavigate(r.href) }]} onOpen={r => onNavigate(r.href)} emptyText={localizedText(language, "pairs.m_b30989df215b19d3")}/>
    {(route.offset > 0 || page.hasMore) && <EnterprisePagination label={localizedText(language, "pairs.m_d948323cc7886ce8")} previous={localizedText(language, "pairs.m_d8668d7a51561389")} next={localizedText(language, "pairs.m_c6184d532434e325")} previousDisabled={!route.offset} nextDisabled={!page.hasMore || route.offset >= 100000} onPrevious={() => move(Math.max(0, route.offset - 25))} onNext={() => move(route.offset + 25)}/>}
  </section>;
}
