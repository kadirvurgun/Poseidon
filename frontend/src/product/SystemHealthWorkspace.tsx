import { localizedCopy, localizedText } from "../i18n/messages";
import { presentationLabel } from "../i18n/labels";
import { useAppLanguage, type Locale as AppLocale } from "../i18n";
import { useEffect, useState } from 'react';
import { Button } from '../components/ui/button';
import { Card } from '../components/ui/card';
import { EnterpriseChrome } from './EnterpriseChrome';
import { SettingsLayout } from './SettingsNav';
import { EnterprisePageHeader, EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns';
import * as api from './api';
import { isGuid } from './identifiers';
import { loadSystemHealth, loadSystemServices, type NotificationDispatch, type ServiceCheck, type SystemHealth, type SystemServices } from './system-health-api';
import { useWorkspaceRevalidation } from './use-workspace-revalidation';
import { decodeTodayVessels } from './today-api';
import { PilotMetricsPanel } from './PilotMetricsPanel';
import './offline-enterprise.css';
import './product.css';
import { DateTimeText } from '../components/DateTimeText';
import { presentTitle } from '../lib/synthetic-text';
import { navigateTo } from './app-navigation';
// U-25: services, queues and integrations come first and need no vessel; the per-vessel observations and the pilot metrics are views of their own.
export const healthViews = ['services', 'vessel', 'pilot'] as const;
export type HealthView = typeof healthViews[number];
export function selection(search = window.location.search) {
    const query = new URLSearchParams(search), values = query.getAll('vessel'), views = query.getAll('view');
    if ([...query.keys()].some(key => key !== 'vessel' && key !== 'view') || values.length > 1 || values.length === 1 && !isGuid(values[0]) ||
        views.length > 1 || views.length === 1 && !(healthViews as readonly string[]).includes(views[0]!))
        return { invalid: true, vessel: '', view: 'services' as HealthView };
    const vessel = values[0]?.toLowerCase() ?? '';
    // An address with a vessel and no view is an older link to the vessel observations.
    return { invalid: false, vessel, view: (views[0] as HealthView | undefined) ?? (vessel ? 'vessel' : 'services') };
}
const healthCopy = localizedCopy('SystemHealth_tsx_copy');
export function SystemHealthWorkspace() {
    const [language, setLanguage] = useAppLanguage(), en = language === 'en';
    const [route] = useState(() => selection()), [vessel, setVessel] = useState(route.vessel), [view, setView] = useState<HealthView>(route.view), [offset, setOffset] = useState(0), [attempt, retry] = useState(0);
    const epoch = useWorkspaceRevalidation();
    const [identity, setIdentity] = useState<{
        epoch: number;
        attempt: number;
        user?: api.Session;
        error?: boolean;
    } | null>(null);
    const [page, setPage] = useState<{
        epoch: number;
        attempt: number;
        offset: number;
        rows?: api.Page<api.Vessel>;
        error?: boolean;
    } | null>(null);
    const online = navigator.onLine, visible = document.visibilityState !== 'hidden';
    const currentIdentity = identity?.epoch === epoch && identity.attempt === attempt ? identity : null;
    const user = currentIdentity?.user ?? null;
    const currentPage = page?.epoch === epoch && page.attempt === attempt && page.offset === offset ? page : null;
    useEffect(() => {
        if (route.invalid || !online || !visible)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        api.session(c.signal).then(user => { if (active)
            setIdentity({ epoch, attempt, user }); }).catch(() => { if (active)
            setIdentity({ epoch, attempt, error: true }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [route.invalid, epoch, attempt, online, visible]);
    useEffect(() => {
        if (!user?.authenticated || !user.canRead || !online || !visible)
            return;
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        api.vessels(offset, '', c.signal).then(rows => decodeTodayVessels(rows, offset)).then(rows => { if (active)
            setPage({ epoch, attempt, offset, rows }); }).catch(() => { if (active)
            setPage({ epoch, attempt, offset, error: true }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [user, epoch, attempt, offset, online, visible]);
    const title = localizedText(en, "pairs.m_4e40e458d82d0a06");
    useEffect(() => { document.title = `POSEIDON · ${title}`; }, [title, language]);
    return <div className="product-shell enterprise-shell"><EnterpriseChrome session={user} vessel={vessel || null} language={language} onLanguageChange={setLanguage} onNavigate={(href, committed) => { committed?.(); navigateTo(href); }} title={title} mainId="health-main"/>
    <main id="health-main" tabIndex={-1}><SettingsLayout session={user} current="system-health" language={language} onNavigate={href => navigateTo(href)}><EnterprisePageHeader title={title} eyebrow={localizedText(en, "pairs.m_65573df431fdbeba")} description={localizedText(en, "pairs.m_1870cb83b9ffd55f")} actions={<Button variant="outline" disabled={!online} onClick={() => retry(n => n + 1)}>{localizedText(en, "pairs.m_707ce97fea8c0150")}</Button>}/>
      {route.invalid ? <p role="alert">{localizedText(en, "pairs.m_1fc8daca0d6aa881")}</p> : !online ? <p role="status">{localizedText(en, "pairs.m_9c0377f404da833f")}</p> : !visible ? <p role="status">{localizedText(en, "pairs.m_7d13b28eba99609f")}</p> : !user ? <p role={currentIdentity?.error ? 'alert' : 'status'}>{currentIdentity?.error ? (localizedText(en, "pairs.m_d193a7c3b108e061")) : (localizedText(en, "pairs.m_fd79802c7b54938a"))}</p> : !user.authenticated || !user.canRead ? <p role="alert">{localizedText(en, "pairs.m_8af78b9d88834709")}</p> : <>
        <HealthViews language={language} view={view} onChange={next => { setView(next); history.replaceState(null, '', `/app/system-health?view=${next}${next === 'vessel' && vessel ? '&vessel=' + vessel : ''}`); }}/>
        {view === 'services' && <ServicesPanel key={`${user.tenantId}:${user.actorId}:${epoch}:${attempt}`} language={language}/>}
        {view === 'pilot' && <PilotMetricsPanel key={`${user.tenantId}:${user.actorId}:${epoch}:${attempt}`} language={language}/>}
        {view === 'vessel' && <>
        <EnterpriseToolbar><label>{localizedText(en, "pairs.m_558f2674cb9f682e")}<select value={vessel} onChange={event => { const id = event.target.value; setVessel(id); history.replaceState(null, '', `/app/system-health?view=vessel${id ? '&vessel=' + id : ''}`); }}><option value="">{localizedText(en, "pairs.m_6bf1a4e450734ac1")}</option>{vessel && !currentPage?.rows?.items.some(row => row.id === vessel) && <option value={vessel}>{vessel}</option>}{currentPage?.rows?.items.map(row => <option key={row.id} value={row.id}>{row.code} · {presentTitle(row.name)}</option>)}</select></label></EnterpriseToolbar>
        {currentPage?.error && <p role="alert">{localizedText(en, "pairs.m_e0b902838820e1d9")}</p>}
        {currentPage?.rows && <EnterprisePagination label={localizedText(en, "pairs.m_86c9cba3060ef9f4")} previous={localizedText(en, "pairs.m_3ebc6aea5e3f139e")} next={localizedText(en, "pairs.m_1062ab19d3959cdd")} previousDisabled={!offset} nextDisabled={!currentPage.rows.hasMore || offset >= 100000} onPrevious={() => setOffset(n => Math.max(0, n - 25))} onNext={() => setOffset(n => n + 25)}/>}
        {vessel ? <HealthSnapshot key={`${user.tenantId}:${user.actorId}:${vessel}:${epoch}:${attempt}`} vessel={vessel} language={language}/> : <p role="status">{localizedText(en, "pairs.m_a558c33c8fd047aa")}</p>}
        </>}
      </>}
    </SettingsLayout></main></div>;
}
const staleAfterMs = 120000;
function HealthSnapshot({ vessel, language }: {
    vessel: string;
    language: AppLocale;
}) {
    const en = language === 'en', [result, setResult] = useState<{
        data?: SystemHealth;
        error?: number;
        stale?: boolean;
    } | null>(null), [aged, setAged] = useState(false);
    // The server read time is authoritative. A replayed/cached or aging snapshot is marked stale
    // instead of being presented as current; ordinary revalidation replaces it every minute.
    useEffect(() => {
        const readAt = result?.data?.readAt;
        if (!readAt)
            return;
        const interval = setInterval(() => setAged(Date.now() - Date.parse(readAt) >= staleAfterMs), 15000);
        return () => clearInterval(interval);
    }, [result]);
    const stale = !!result?.stale || aged;
    useEffect(() => {
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        loadSystemHealth(vessel, c.signal).then(data => { if (active)
            setResult({ data, stale: Date.now() - Date.parse(data.readAt) >= staleAfterMs }); }).catch(error => { if (active)
            setResult({ error: error instanceof api.ApiError ? error.status : 0 }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, [vessel]);
    if (!result)
        return <p role="status">{localizedText(en, "pairs.m_b0bf6990a15178cd")}</p>;
    if (!result.data)
        return <p role="alert">{[401, 403, 404].includes(result.error ?? 0) ? (localizedText(en, "pairs.m_e17715a04d098321")) : (localizedText(en, "pairs.m_4f4cbc436901d390"))}</p>;
    const data = result.data, unknown = localizedText(en, "pairs.m_49138f2831bf4262"), number = (value: number | null) => value === null ? unknown : new Intl.NumberFormat(language, { maximumFractionDigits: 3 }).format(value);
    const notObserved = localizedText(language, "pairs.m_234ab3e1777a1660"), instant = (value: string | null) => value === null ? notObserved : <DateTimeText value={value}/>;
    const dispatch: Record<NotificationDispatch, string> = { NotObserved: notObserved, Running: localizedText(language, "pairs.m_9dc2800cc1229aab"), LeaseExpired: localizedText(language, "pairs.m_9b4eb6aa1cab71ff"), SchedulerDisabled: localizedText(language, "pairs.m_a6ebd564a399d994"), Overdue: localizedText(language, "pairs.m_18cef36cdc4c6890"), Current: localizedText(language, "pairs.m_6c8d6165db887e5a") };
    return <section aria-label={localizedText(en, "pairs.m_7f4f2ed6d01ca685")}><p>{localizedText(en, "pairs.m_49b1431c59b5cdfd")}: <DateTimeText value={data.readAt}/></p>{stale && <p role="status" className="health-stale">{localizedText(language, "pairs.m_6c8e6bbe52fa209e")}</p>}<div className="health-observation-grid">
    <Card><h2>{localizedText(language, "pairs.m_7d3f888dda76b443")}</h2><p>{localizedText(language, "pairs.m_dbff653c44312069")}</p><dl><dt>{localizedText(language, "pairs.m_282329953d593348")}</dt><dd>{data.service.startedAt === null ? unknown : <DateTimeText value={data.service.startedAt}/>}</dd><dt>{localizedText(language, "pairs.m_b0eda60934a1b07c")}</dt><dd>{number(data.service.uptimeSeconds)}</dd></dl></Card>
    <Card><h2>{localizedText(en, "pairs.m_4e835cca4a574454")}</h2><p>{localizedText(en, "pairs.m_4b0406792f2ebb98")}</p><dl><dt>{localizedText(en, "pairs.m_6333a772dad696bb")}</dt><dd>{number(data.api.requests)}</dd><dt>{localizedText(en, "pairs.m_802b2eb1d78ce6c8")}</dt><dd>{number(data.api.errors)}</dd><dt>{localizedText(en, "pairs.m_b9bb7b900e01b2b5")}</dt><dd>{number(data.api.averageLatencyMs)}</dd></dl></Card>
    <Card><h2>{localizedText(en, "pairs.m_703e106740210efa")}</h2><p>{localizedText(en, "pairs.m_4b0406792f2ebb98")}</p><dl><dt>{localizedText(en, "pairs.m_ac7c66b5f6d69401")}</dt><dd>{number(data.audit.persisted)}</dd><dt>{localizedText(en, "pairs.m_6c48bc2696e63fab")}</dt><dd>{number(data.audit.unavailable)}</dd><dt>{localizedText(en, "pairs.m_b9bb7b900e01b2b5")}</dt><dd>{number(data.audit.averageLatencyMs)}</dd></dl></Card>
    <Card><h2>{localizedText(en, "pairs.m_d5b1251f1235a186")}</h2><p>{localizedText(en, "pairs.m_bf7595a5d9ae3c10")}</p><dl><dt>{localizedText(en, "pairs.m_e0a1492c7fc3092b")}</dt><dd>{number(data.sync.committed)}</dd><dt>{localizedText(en, "pairs.m_36764ce358d73457")}</dt><dd>{number(data.sync.unresolvedConflicts)}</dd><dt>{localizedText(en, "pairs.m_b7692b58ee122093")}</dt><dd>{unknown}</dd><dt>{localizedText(language, "pairs.m_a792130bea8acccc")}</dt><dd>{instant(data.sync.lastCommittedAt)}</dd></dl></Card>
    <Card><h2>{localizedText(language, "pairs.m_ca641aee308ee152")}</h2><p>{localizedText(language, "pairs.m_4955b0053e062e8c")}</p><dl><dt>{localizedText(language, "pairs.m_6d89f54b45f8ff04")}</dt><dd>{number(data.notifications.openUnacknowledged)}</dd><dt>{localizedText(language, "pairs.m_86de4abf7b2e277a")}</dt><dd>{number(data.notifications.overdueEscalations)}</dd><dt>{localizedText(language, "pairs.m_9f119ea055a25762")}</dt><dd>{dispatch[data.notifications.dispatch]}</dd><dt>{localizedText(language, "pairs.m_b105ad00ee469d8b")}</dt><dd>{instant(data.notifications.lastCompletedAt)}</dd><dt>{localizedText(language, "pairs.m_fce6bb8f1f7c0347")}</dt><dd>{instant(data.notifications.nextRunAt)}</dd></dl></Card>
    <Card><h2>{localizedText(en, "pairs.m_82bf2623c669ec68")}</h2><p>{localizedText(en, "pairs.m_0a9a9fc0151ccf83")}</p><dl><dt>{localizedText(en, "pairs.m_74f30816b309c257")}</dt><dd>{data.files.adapter === 'Unavailable' ? unknown : data.files.adapter}</dd><dt>{localizedText(en, "pairs.m_60f28cada3892ea3")}</dt><dd>{data.files.state === 'ConfiguredUnprobed' ? (localizedText(en, "pairs.m_4fa0648c24a4530a")) : unknown}</dd><dt>{localizedText(en, "pairs.m_07d03a88278a463d")}</dt><dd>{data.files.scanState === 'ConfiguredUnprobed' ? (localizedText(en, "pairs.m_4fa0648c24a4530a")) : unknown}</dd></dl></Card>
    <Card><h2>{localizedText(en, "pairs.m_b80dfb7247613250")}</h2><p>{localizedText(en, "pairs.m_66a73f8e5625ca28")}</p><dl>{(['current', 'stale', 'future', 'unknown', 'unavailable'] as const).map((key, index) => <div key={key}><dt>{[localizedText(language, 'pairs.m_3d20d517375ac03d'), localizedText(language, 'pairs.m_ebe8426d02ff1c56'), presentationLabel(language, 'futureDated'), localizedText(language, 'pairs.m_a5a7675bd7000dbd'), localizedText(language, 'pairs.m_49138f2831bf4262')][index]}</dt><dd>{number(data.freshness[key])}</dd></div>)}</dl></Card>
  </div></section>;
}

function HealthViews({ language, view, onChange }: { language: AppLocale; view: HealthView; onChange: (view: HealthView) => void }) {
    const t = healthCopy[language];
    return <nav aria-label={t.views} className="enterprise-toolbar">{healthViews.map(v => <Button key={v} type="button" variant={v === view ? 'default' : 'outline'} aria-pressed={v === view} onClick={() => onChange(v)}>{t[`view_${v}`]}</Button>)}</nav>;
}
// The state of a check is shown in words; nothing that was not probed is called working.
const serviceTone = (state: ServiceCheck['state']) => state === 'UP' ? 'ok' : state === 'DEGRADED' || state === 'DOWN' ? 'problem' : 'unknown';
export function ServicesPanel({ language }: { language: AppLocale }) {
    const t = healthCopy[language], [result, setResult] = useState<{ data?: SystemServices; error?: number } | null>(null);
    useEffect(() => {
        const c = new AbortController();
        let active = true;
        const timer = setTimeout(() => c.abort(), 10000);
        loadSystemServices(c.signal).then(data => { if (active) setResult({ data }); }).catch(error => { if (active) setResult({ error: error instanceof api.ApiError ? error.status : 0 }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
    }, []);
    if (!result) return <p role="status">{t.loading}</p>;
    if (!result.data) return <p role="alert" data-error={result.error}>{result.error === 403 ? t.forbidden : result.error === 502 ? t.contractError : t.error}</p>;
    const word = (key: string) => (t as Record<string, string>)[key] ?? key;
    const instant = (value: string | null) => value === null ? t.notObserved : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
    return <section aria-labelledby="health-services" data-testid="health-services"><h2 id="health-services">{t.servicesTitle}</h2><p className="technical-note">{t.servicesNote}</p>
        <div className="health-observation-grid">{result.data.services.map(s => <Card key={s.key} data-service={s.key} data-state={s.state} data-tone={serviceTone(s.state)} id={s.key === 'NOTIFICATION_SCHEDULER' ? 'notification-scheduler' : undefined}>
            <h3>{word('svc_' + s.key)}</h3>
            <p><strong>{word('state_' + s.state)}</strong></p>
            <dl>{s.count !== null && <><dt>{word('count_' + s.key)}</dt><dd>{new Intl.NumberFormat(language).format(s.count)}</dd></>}
                {(s.lastAt !== null || s.key !== 'DATABASE') && s.key !== 'FILE_STORAGE' && s.key !== 'MALWARE_SCAN' && <><dt>{word('last_' + s.key)}</dt><dd>{instant(s.lastAt)}</dd></>}</dl>
            {s.reasons.length > 0 && <ul className="technical-note">{s.reasons.map(r => <li key={r}>{word('reason_' + r)}</li>)}</ul>}
        </Card>)}</div>
        <p className="technical-note">{t.readAt}: {instant(result.data.readAt)}</p></section>;
}
