import { useEffect, useState } from 'react';
import { localizedCopy } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { ListHeader } from './ListHeader';
import { EnterpriseChrome } from './EnterpriseChrome';
import { ApiError, session, type Session } from './api';
import { isGuid } from './identifiers';
import { highRiskTypes, towageApi, type HighRiskPage, type HighRiskRow } from './towage-api';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { SystemValue } from '../components/CodeLabel';
import { codeLabel } from '../lib/code-label';
import { RecordTypeTile, type GridColumn } from '../components/patterns';
import { ListGrid, occurring } from './ListGrid';
import { isGridKey, withGridQuery } from './operation-record-route';
import { navigateTo } from './app-navigation';

const copy = localizedCopy('HighRiskWork_tsx_copy');
type Copy = (typeof copy)[AppLocale];
const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;

export function highRiskRoute(href: string) {
  const url = new URL(href, 'http://local'), p = url.searchParams;
  const value = (k: string) => p.get(k) ?? '';
  const offset = Number(value('offset') || '0');
  const invalid = !/^\/app\/high-risk-work\/?$/.test(url.pathname) || [...p.keys()].some(k => !['companyId', 'vesselId', 'workType', 'offset'].includes(k) && !isGridKey(k) || p.getAll(k).length !== 1) ||
    ['companyId', 'vesselId'].some(k => value(k) !== '' && !isGuid(value(k))) || value('workType') !== '' && !(highRiskTypes as readonly string[]).includes(value('workType')) ||
    !Number.isSafeInteger(offset) || offset < 0;
  return { companyId: value('companyId'), vesselId: value('vesselId'), workType: value('workType'), offset: invalid ? 0 : offset, invalid };
}
type Route = ReturnType<typeof highRiskRoute>;
const href = (r: Omit<Route, 'invalid'>) => {
  const q = new URLSearchParams();
  if (r.companyId) q.set('companyId', r.companyId); if (r.vesselId) q.set('vesselId', r.vesselId); if (r.workType) q.set('workType', r.workType);
  if (r.offset > 0) q.set('offset', String(r.offset));
  const s = q.toString(); return `/app/high-risk-work${s ? `?${s}` : ''}`;
};

// UNKNOWN / REVIEW_REQUIRED are grey-amber with their reason; nothing here is shown as a green "go".
function StateCell({ state, t }: { state: string; t: Copy }) {
  const tone = ['BLOCKED', 'FAILED', 'NOT_READY', 'SUSPENDED', 'EXPIRED'].includes(state) ? 'danger' : ['READY', 'HEALTHY', 'VALID'].includes(state) ? 'info' : ['UNKNOWN', 'UNCONFIRMED', 'CLOSED'].includes(state) ? 'neutral' : 'warning';
  return <Badge tone={tone} data-state={state}>{label(t, 'st_' + state)}</Badge>;
}

export function HighRiskWorkWorkspace() {
  const [lang, language] = useAppLanguage(), t = copy[lang];
  const [route, setRoute] = useState(() => highRiskRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null), [page, setPage] = useState<HighRiskPage | null>(null), [reload, setReload] = useState(0);
  const [loading, setLoading] = useState(true), [error, setError] = useState(0), [offline, setOffline] = useState(!navigator.onLine), [open, setOpen] = useState<string>('');
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => setRoute(highRiskRoute(window.location.href));
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); };
  }, []);
  useEffect(() => {
    const c = new AbortController();
    (async () => {
      await Promise.resolve();
      if (c.signal.aborted) return;
      setLoading(true); setError(0);
      if (route.invalid) throw new ApiError(400, 'invalid_route');
      setUser(await session(c.signal));
      setPage(await towageApi.highRisk({ companyId: route.companyId || undefined, vesselId: route.vesselId || undefined, workType: route.workType || undefined, offset: route.offset }, c.signal));
    })().then(() => { if (!c.signal.aborted) setLoading(false); }).catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e.status : 500); setLoading(false); });
    return () => c.abort();
  }, [route, reload]);
  const go = (next: Partial<Omit<Route, 'invalid'>>) => {
    const target = withGridQuery(href({ ...route, offset: 0, ...next })); history.pushState(null, '', target); setRoute(highRiskRoute(window.location.href)); setOpen('');
  };
  const vessels = page?.vessels.filter(v => !route.companyId || v.companyId === route.companyId) ?? [];
  const why = page?.items.find(r => r.workId === open), states = (read: (r: HighRiskRow) => string) => occurring(page?.items ?? [], read, v => label(t, 'st_' + v));
  const state = (key: string, header: string, read: (r: HighRiskRow) => string): GridColumn<HighRiskRow> => ({ key, header, value: read, cell: r => <StateCell state={read(r)} t={t}/>, sortable: true, filter: states(read) });
  const columns: GridColumn<HighRiskRow>[] = [
    { key: 'work', header: t.colWork, value: r => r.workRef, sortable: true, cell: r => <span className="record-cell" data-critical={r.criticalBlockers > 0} data-work-kind={r.workKind}><RecordTypeTile kind="highRisk"/><span>{r.workRef}</span></span> },
    { key: 'critical', keep: true, header: t.critical, value: r => r.criticalBlockers, sortable: true, cell: r => r.criticalBlockers > 0 ? <Badge tone="danger">{r.criticalBlockers}</Badge> : r.criticalBlockers },
    { key: 'review', header: t.review, value: r => r.reviewItems, sortable: true, cell: r => r.reviewItems > 0 ? <Badge tone="warning">{r.reviewItems}</Badge> : r.reviewItems },
    { key: 'vessel', header: t.colVessel, value: r => r.vesselCode, sortable: true },
    { key: 'type', header: t.colType, value: r => r.workType, cell: r => label(t, 'type_' + r.workType), sortable: true },
    { key: 'start', header: t.colStart, value: r => r.plannedStart ?? '', cell: r => r.plannedStart ? <DateTimeText value={r.plannedStart}/> : t.notPlanned, sortable: true },
    state('risk', t.colRisk, r => r.riskState), state('permit', t.colPermit, r => r.permitState), state('barrier', t.colBarrier, r => r.criticalBarrierState), state('crew', t.colCrew, r => r.crewReadiness), state('equipment', t.colEquipment, r => r.equipmentReadiness),
    { key: 'next', header: t.colNext, defaultHidden: false, value: r => [label(t, 'next_' + r.nextAction.kind), r.nextAction.reason && codeLabel(r.nextAction.reason, lang)].filter(Boolean).join(' · '), cell: r => <span data-next={r.nextAction.kind}>{label(t, 'next_' + r.nextAction.kind)}{r.nextAction.reason && <> · <SystemValue value={r.nextAction.reason}/></>}</span> },
    { key: 'owner', header: t.colOwner, value: r => r.ownerDue.dueAt ?? '', cell: r => <>{r.ownerDue.ownerRole ? label(t, 'owner_' + r.ownerDue.ownerRole) : '—'} · {r.ownerDue.dueAt ? <DateTimeText value={r.ownerDue.dueAt}/> : t.dueUnresolved}</> },
  ];
  const filters = <div role="group" className="grid-filters" aria-label={t.title}>
    <label>{t.fleet}<select aria-label={t.fleet} value={route.companyId} disabled={loading} onChange={e => go({ companyId: e.target.value, vesselId: '' })}>
      <option value="">{t.all}</option>{page?.fleets.map(f => <option key={f.id} value={f.id}>{f.name}</option>)}</select></label>
    <label>{t.workType}<select aria-label={t.workType} value={route.workType} disabled={loading} onChange={e => go({ workType: e.target.value })}>
      <option value="">{t.all}</option>{highRiskTypes.map(x => <option key={x} value={x}>{label(t, 'type_' + x)}</option>)}</select></label>
  </div>;
  // The vessel stays visible on phones; the other filters sit behind the Filter button.
  const vesselChoice = <div className="grid-filters">
    <label>{t.vessel}<select aria-label={t.vessel} value={route.vesselId} disabled={loading} onChange={e => go({ vesselId: e.target.value })}>
      <option value="">{t.all}</option>{vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></label>
  </div>;
  return <div className="product-shell enterprise-shell tug-workspace">
    <EnterpriseChrome session={user} vessel={route.vesselId || null} language={lang} onLanguageChange={language} onNavigate={h => navigateTo(h)} title={t.title} mainId="high-risk-main"/>
    <main id="high-risk-main" tabIndex={-1} aria-busy={loading}>
      <ListHeader language={lang} title={t.title} description={t.boundary} note="highRisk" onRefresh={() => setReload(n => n + 1)} refreshDisabled={loading || offline}/>
      {offline && <p role="alert">{t.offline} <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.reload}</Button></p>}
      {!loading && error > 0 && <div role="alert"><p>{[401, 403].includes(error) ? t.denied : t.unavailable}</p><Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>}
      {!error && <>
        <ListGrid id="high-risk-work" label={t.title} language={lang} rows={page?.items ?? []} loading={loading} toolbar={filters} scope={vesselChoice} columns={columns} rowKey={r => `${r.workKind}:${r.workId}`} rowLabel={r => r.workRef} url activeKey={why ? `${why.workKind}:${why.workId}` : null}
          onOpen={r => navigateTo(r.link)} emptyText={t.empty} commands={[{ key: 'why', kind: 'custom', selection: 'one', label: t.why, run: ([r]) => setOpen(r.workId) }]}/>
        {why && <section aria-label={`${t.why} ${why.workRef}`} className="high-risk-why"><h2>{t.why} · {why.workRef}</h2>
          <table aria-label={`${t.why} ${why.workRef}`}><thead><tr><th scope="col">{t.dimension}</th><th scope="col">{t.stateLabel}</th><th scope="col">{t.reasonLabel}</th></tr></thead>
            <tbody>{why.why.map((d, i) => <tr key={`${d.dimension}-${d.reason}-${i}`}><td>{label(t, 'dim_' + d.dimension)}</td><td><StateCell state={d.state} t={t}/></td><td><SystemValue value={d.reason}/></td></tr>)}</tbody></table>
          <p><Button type="button" variant="outline" onClick={() => setOpen('')}>{t.hideWhy}</Button> <Button type="button" onClick={() => navigateTo(why.link)}>{t.open}</Button></p></section>}
        {page && (route.offset > 0 || page.hasMore) && <nav aria-label={t.title}>
          <Button type="button" variant="outline" disabled={route.offset === 0} onClick={() => go({ offset: Math.max(0, route.offset - page.limit) })}>{t.previous}</Button>
          <Button type="button" variant="outline" disabled={!page.hasMore} onClick={() => go({ offset: route.offset + page.limit })}>{t.next}</Button>
        </nav>}
        {page && <p><small>{t.evaluatedAt}: <DateTimeText value={page.evaluatedAt}/> · {t.coverage}: {page.coverage.map((c, i) => <span key={c}>{i > 0 && ' · '}<SystemValue value={c}/></span>)}</small></p>}</>}
    </main></div>;
}
