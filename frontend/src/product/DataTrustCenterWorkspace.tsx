import { useEffect, useState, type ReactNode } from 'react';
import { FleetSummary } from './FleetSummary'
import { localizedCopy } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { EnterpriseChrome } from './EnterpriseChrome';
import { ApiError, session, vessels as listVessels, type Session, type Vessel } from './api';
import { isGuid } from './identifiers';
import { assuranceApi, signalKinds, type TrustItem, type TrustPage } from './assurance-api';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { SystemValue } from '../components/CodeLabel';
import { EntityGrid, defaultGridQuery, type GridColumn, type GridQuery } from '../components/patterns';
import { navigateTo } from './app-navigation';
import { AboutNote } from '../components/patterns/AboutNote';

// S10 WP-A DEV-065 / T-S10-002 (route data-trust-center). Shows missing / stale / conflicting / unverified / orphan
// signals with source, provenance and freshness. Presentation only: there is no green or "ready" state on this screen;
// the best state is "no material signal", and any material signal holds readiness at review required.
const copy = localizedCopy('DataTrust_tsx_copy');
type Copy = (typeof copy)[AppLocale];
const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;

// /app/data-trust-center?vessel=<id>[&offset=<n>]
export function dataTrustRoute(href: string) {
  const url = new URL(href, 'http://local'), p = url.searchParams, value = (k: string) => p.get(k) ?? '';
  const offset = value('offset') === '' ? 0 : Number(value('offset'));
  const invalid = !/^\/app\/data-trust-center\/?$/.test(url.pathname) || [...p.keys()].some(k => !['vessel', 'offset'].includes(k) || p.getAll(k).length !== 1) ||
    value('vessel') !== '' && !isGuid(value('vessel')) || !Number.isSafeInteger(offset) || offset < 0 || offset > 100000 || value('offset') !== '' && !/^\d+$/.test(value('offset'));
  return { vessel: value('vessel'), offset: invalid ? 0 : offset, invalid };
}
const routeHref = (vessel: string, offset = 0) => `/app/data-trust-center?vessel=${vessel}${offset ? `&offset=${offset}` : ''}`;

export function DataTrustCenterWorkspace() {
  const [lang, language] = useAppLanguage(), t = copy[lang];
  const [route, setRoute] = useState(() => dataTrustRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null), [vesselOptions, setVesselOptions] = useState<Vessel[]>([]);
  const [page, setPage] = useState<TrustPage | null>(null), [loading, setLoading] = useState(true), [error, setError] = useState(0);
  const [offline, setOffline] = useState(!navigator.onLine), [reload, setReload] = useState(0), [loadedAt, setLoadedAt] = useState(() => Date.now()), [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => setRoute(dataTrustRoute(window.location.href));
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop);
    const timer = setInterval(() => setNow(Date.now()), 60000);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); clearInterval(timer); };
  }, []);
  useEffect(() => { document.title = `POSEIDON · ${t.title}`; }, [t.title]);
  useEffect(() => {
    const c = new AbortController();
    (async () => {
      await Promise.resolve(); if (c.signal.aborted) return;
      setLoading(true); setError(0);
      if (route.invalid) throw new ApiError(400, 'invalid_route');
      setUser(await session(c.signal));
      if (!route.vessel) { setVesselOptions((await listVessels(0, '', c.signal)).items); setPage(null); return; }
      setPage(await assuranceApi.trust(route.vessel, route.offset, c.signal)); setLoadedAt(Date.now());
    })().then(() => { if (!c.signal.aborted) setLoading(false); }).catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e.status : 500); setLoading(false); });
    return () => c.abort();
  }, [route, reload]);
  const go = (vessel: string, offset = 0) => { history.pushState(null, '', routeHref(vessel, offset)); setRoute(dataTrustRoute(window.location.href)); };
  const stale = now - loadedAt > 15 * 60000;
  return <div className="product-shell enterprise-shell tug-workspace data-trust">
    <EnterpriseChrome session={user} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={h => navigateTo(h)} title={t.title} mainId="data-trust-main"/>
    <main id="data-trust-main" tabIndex={-1} aria-busy={loading} data-testid="data-trust">
      <div className="enterprise-page-heading"><div><h1>{t.title}</h1></div></div>
      <AboutNote language={lang}><p>{t.boundary}</p></AboutNote>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {stale && !loading && page && <p role="status" data-state="stale">{t.stale} <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.reload}</Button></p>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error > 0 && <div role="alert"><p>{[401, 403].includes(error) ? t.denied : error === 404 ? t.notFound : error === 400 ? t.invalidRoute : t.unavailable}</p>
        <Button type="button" variant="outline" disabled={offline} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>}
      {/* QA-009: no vessel in the top bar: the fleet summary, one row per readable vessel; a row opens the page for that vessel. */}
      {!loading && !error && !route.vessel && <FleetSummary id="data-trust-center" language={lang} vessels={vesselOptions} open={v => go(v)}/>}
      {!loading && !error && page && <TrustView page={page} t={t} onPage={offset => go(route.vessel, offset)}/>}
    </main></div>;
}

function Signals({ item, t }: { item: TrustItem; t: Copy }) {
  if (item.signals.length === 0) return <Badge tone="neutral">{t.noSignal}</Badge>;
  return <ul className="data-trust-signals">{item.signals.map(s => <li key={s.kind + s.reason}><Badge tone="warning" data-kind={s.kind}>{label(t, 'kind_' + s.kind)}</Badge> <SystemValue value={s.reason}/></li>)}</ul>;
}

const signalText = (t: Copy, item: TrustItem) => item.signals.length === 0 ? t.noSignal : item.signals.map(s => `${label(t, 'kind_' + s.kind)} ${s.reason}`).join(', ');

// UXF-09: the subjects in the standard grid. `footer`: the server pages the list (search, filters, sort and CSV act on the page read).
function Rows({ id, title, items, t, footer, empty }: { id: string; title: string; items: TrustItem[]; t: Copy; footer?: ReactNode; empty: ReactNode }) {
  const [query, setQuery] = useState<GridQuery>(() => footer === undefined ? defaultGridQuery : { ...defaultGridQuery, pageSize: 100 });
  const columns: GridColumn<TrustItem>[] = [
    { key: 'subject', header: t.subject, keep: true, sortable: true, value: i => `${label(t, 'subject_' + i.subjectKind)} · ${i.title ?? i.fieldPath ?? i.subjectId ?? ''} · r${i.revision}`,
      cell: i => <>{label(t, 'subject_' + i.subjectKind)} · {i.title ?? (i.fieldPath ? <SystemValue value={i.fieldPath}/> : <bdi dir="ltr">{i.subjectId}</bdi>)} · r{i.revision}</> },
    { key: 'provenance', header: t.provenance, value: i => `${i.provenance ?? t.notRecorded}${i.sourceKind ? ' · ' + i.sourceKind : ''}`,
      cell: i => <>{i.provenance ?? t.notRecorded}{i.sourceKind && <> · <SystemValue value={i.sourceKind}/></>}</> },
    { key: 'freshness', header: t.freshness, value: i => i.freshness, text: i => label(t, 'fresh_' + i.freshness), sortable: true,
      filter: { kind: 'select', options: [...new Set(items.map(i => i.freshness))].map(f => ({ value: f, label: label(t, 'fresh_' + f) })) },
      cell: i => <><Badge tone={i.freshness === 'CURRENT' ? 'neutral' : 'warning'}>{label(t, 'fresh_' + i.freshness)}</Badge>
        {i.observedAt ? <> <DateTimeText value={i.observedAt}/></> : <> {t.notRecorded}</>}</> },
    { key: 'verification', header: t.verification, value: i => i.verification, text: i => label(t, 'ver_' + i.verification), sortable: true, keep: true,
      filter: { kind: 'select', options: [...new Set(items.map(i => i.verification))].map(v => ({ value: v, label: label(t, 'ver_' + v) })) },
      cell: i => <Badge tone={i.verification === 'VERIFIED' ? 'neutral' : 'warning'}>{label(t, 'ver_' + i.verification)}</Badge> },
    { key: 'signals', header: t.signals, value: i => signalText(t, i), cell: i => <Signals item={i} t={t}/> },
  ];
  return <EntityGrid id={id} label={title} columns={columns} rows={items} rowKey={i => i.subjectKind + (i.subjectId ?? i.fieldPath)} rowLabel={i => i.title ?? i.fieldPath ?? i.subjectId ?? i.subjectKind}
    selection="none" exportName={id} query={query} onQueryChange={setQuery} footer={footer} emptyText={empty}/>;
}

export function TrustView({ page, t, onPage }: { page: TrustPage; t: Copy; onPage: (offset: number) => void }) {
  const review = page.disposition === 'REVIEW_REQUIRED';
  return <>
    <section aria-labelledby="data-trust-summary" data-disposition={page.disposition}><h2 id="data-trust-summary">{t.summary}</h2>
      <p><Badge tone={review ? 'warning' : 'neutral'}>{label(t, 'disposition_' + page.disposition)}</Badge> {review ? t.readinessFloor : t.noReadinessEffect}</p>
      {page.state === 'UNAVAILABLE' && <p role="alert">{t.unavailable}</p>}
      <ul aria-label={t.counts}>{signalKinds.map(k => <li key={k}>{label(t, 'kind_' + k)}: <strong>{page.counts[k.toLowerCase() as keyof typeof page.counts]}</strong></li>)}</ul>
      {page.withheld > 0 && <p role="note">{t.withheld.replace('{{count}}', String(page.withheld))}</p>}
      {page.truncated && <p role="note">{t.truncated}</p>}
    </section>
    <section aria-labelledby="data-trust-subjects"><h2 id="data-trust-subjects">{t.subjects}</h2>
      <Rows id="data-trust-subject-grid" title={t.subjects} items={page.items} t={t} empty={<span data-state="empty">{t.empty}</span>}
        footer={<p>{page.offset > 0 && <Button type="button" variant="outline" onClick={() => onPage(Math.max(0, page.offset - page.limit))}>{t.previous}</Button>}
          {page.hasMore && <Button type="button" variant="outline" onClick={() => onPage(page.offset + page.limit)}>{t.next}</Button>}</p>}/>
    </section>
    <section aria-labelledby="data-trust-profile"><h2 id="data-trust-profile">{t.profileFields}</h2>
      <Rows id="data-trust-profile-grid" title={t.profileFields} items={page.profileFields} t={t} empty={<span data-state="empty">{t.empty}</span>}/>
    </section>
  </>;
}
