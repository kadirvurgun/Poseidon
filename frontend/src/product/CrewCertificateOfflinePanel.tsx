import { DateTimeText } from '../components/DateTimeText';
import { formatInstant } from '../lib/datetime'
import { useEffect, useState, type ReactNode } from 'react';
import { localizedCopy } from '../i18n/messages';
import type { Locale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { SystemValue } from '../components/CodeLabel';
import { ApiError, session as readSession } from './api';
import { OfflineSyncStrip } from './OfflineSyncStrip';
import { forgetOfflineReader } from './offline-reader-binding';
import { crewCertificateSnapshotFreshness, fetchCrewCertificateOfflineSnapshot, loadCrewCertificateSnapshot, offlineCertificatePresentation,
    rememberCrewCertificateReader, saveCrewCertificateSnapshot, type CrewCertificateOfflineItem, type CrewCertificateOfflineSnapshot,
    type StoredCrewCertificateSnapshot } from './crew-certificate-offline';
import './offline-enterprise.css';

const copy = localizedCopy('CrewCertificateOfflinePanel_tsx_copy');
const fill = (template: string, values: Record<string, string>) => template.replace(/\{\{(\w+)\}\}/g, (match, key: string) => values[key] ?? match);
const when = (language: Locale, iso: string) => formatInstant(new Date(iso), { locale: language });

// Labels shared with the online register so both lists read the same.
export type OfflineCertificateLabels = Readonly<{
    crewMember: string; position: string; type: string; issueDate: string; expiry: string; endorsement: string; status: string
    unknown: string; notRequired: string; statusLabel: (code: string) => string; name: (item: CrewCertificateOfflineItem) => ReactNode
}>;
type Load = { state: 'loading' } | StoredCrewCertificateSnapshot | { state: 'unreadable' };

async function readLocal(vessel: string): Promise<Load> {
    try { return await loadCrewCertificateSnapshot(vessel); } catch { return { state: 'unreadable' }; }
}

// OFF-03 (RAD-001-AC4). Online: an explicit "update offline copy" action (an audited server read) and the time of the copy
// on this device. Offline, or when the online list fails with a network error: the last synchronized copy, read-only,
// labelled "Last sync: <server time>". Expired copy = "expired, unverified"; nothing here is ever a green/valid decision,
// and no assignment or eligibility action exists offline (RAD-004 stays online).
export function CrewCertificateOfflinePanel({ vessel, language, mode, labels, onRetry }: { vessel: string; language: Locale; mode: 'manage' | 'read'; labels: OfflineCertificateLabels; onRetry?: () => void }) {
    const t = copy[language];
    const [local, setLocal] = useState<Load>({ state: 'loading' });
    const [busy, setBusy] = useState(false), [result, setResult] = useState<'saved' | 'denied' | 'failed' | 'storage' | null>(null);
    useEffect(() => {
        let active = true;
        const c = new AbortController();
        // Online: refresh the reader binding of this tab so an offline reload can open the copy of THIS user only.
        const bind = mode === 'manage' ? readSession(c.signal).then(u => { if (u.authenticated && u.tenantId && u.actorId) return rememberCrewCertificateReader(u.tenantId, u.actorId); forgetOfflineReader(); return null; }).catch(() => null) : Promise.resolve(null);
        void bind.then(() => readLocal(vessel)).then(value => { if (active) setLocal(value); });
        return () => { active = false; c.abort(); };
    }, [vessel, mode]);

    async function prepare() {
        if (busy) return;
        setBusy(true); setResult(null);
        const c = new AbortController(), timer = setTimeout(() => c.abort(), 20000);
        try {
            const user = await readSession(c.signal);
            if (!user.authenticated || !user.tenantId || !user.actorId) { setResult('denied'); return; }
            const owner = await rememberCrewCertificateReader(user.tenantId, user.actorId);
            let snapshot: CrewCertificateOfflineSnapshot;
            try { snapshot = await fetchCrewCertificateOfflineSnapshot(vessel, c.signal); }
            catch (error) { setResult(error instanceof ApiError && (error.status === 403 || error.status === 404) ? 'denied' : 'failed'); return; }
            try { await saveCrewCertificateSnapshot(snapshot, owner); } catch { setResult('storage'); return; }
            setLocal({ state: 'available', snapshot }); setResult('saved');
        } catch { setResult('failed'); }
        finally { clearTimeout(timer); setBusy(false); }
    }

    if (mode === 'manage') return <section className="crew-certificate-offline" aria-label={t.title} data-mode="manage">
        <h2>{t.title}</h2>
        <p>{t.prepareNote}</p>
        <p role="status">{local.state === 'available' ? fill(t.localCopy, { at: when(language, local.snapshot.snapshotAt) }) : local.state === 'loading' ? t.loading : t.noLocalCopy}</p>
        <Button variant="outline" disabled={busy} onClick={() => void prepare()}>{busy ? t.preparing : t.prepare}</Button>
        {result === 'saved' && local.state === 'available' && <p role="status">{fill(t.saved, { at: when(language, local.snapshot.snapshotAt) })}</p>}
        {result && result !== 'saved' && <p role="alert">{result === 'denied' ? t.denied : result === 'storage' ? t.storageFailed : t.failed}</p>}
    </section>;

    const online = typeof navigator === 'undefined' ? false : navigator.onLine;
    const snapshot = local.state === 'available' ? local.snapshot : null;
    return <section className="crew-certificate-offline" aria-label={t.title} data-mode="read">
        {online && <div role="status"><p>{t.networkFallback}</p>{onRetry && <Button variant="outline" onClick={onRetry}>{t.retry}</Button>}</div>}
        <OfflineSyncStrip view={{ online, serverReachable: false, pending: 0, conflicts: 0, refused: 0, lastSyncAt: snapshot?.snapshotAt ?? null }} language={language}/>
        {local.state === 'loading' && <p role="status">{t.loading}</p>}
        {local.state === 'none' && <p role="status">{t.none}</p>}
        {local.state === 'locked' && <p role="status">{t.locked}</p>}
        {local.state === 'unreadable' && <p role="alert">{t.unreadable}</p>}
        {snapshot && <SnapshotTable t={t} language={language} snapshot={snapshot} labels={labels}/>}
    </section>;
}

function SnapshotTable({ t, language, snapshot, labels }: { t: (typeof copy)[Locale]; language: Locale; snapshot: CrewCertificateOfflineSnapshot; labels: OfflineCertificateLabels }) {
    const freshness = crewCertificateSnapshotFreshness(snapshot);
    const today = new Date().toISOString().slice(0, 10);
    const at = when(language, snapshot.snapshotAt), until = when(language, snapshot.notAfter);
    return <>
        <p className="crew-certificate-offline-band" data-freshness={freshness} role={freshness === 'current' ? 'status' : 'alert'}>
            {fill(t.band, { at })} {freshness === 'current' ? fill(t.validUntil, { until }) : freshness === 'clock' ? t.clock : fill(t.expired, { until })}
        </p>
        {snapshot.truncated && <p role="status">{t.truncated}</p>}
        {snapshot.excludedHealthCount > 0 && <p role="note">{fill(t.healthExcluded, { count: String(snapshot.excludedHealthCount) })}</p>}
        {snapshot.items.length === 0 ? <p>{t.empty}</p> :
            <table className="crew-compliance-table" data-offline-snapshot="true"><caption>{fill(t.caption, { at })}</caption>
                <thead><tr><th>{labels.crewMember}</th><th>{labels.position}</th><th>{labels.type}</th><th>{labels.issueDate}</th><th>{labels.expiry}</th>
                    <th>{labels.endorsement}</th><th>{labels.status}</th><th>{t.colVerification}</th></tr></thead>
                <tbody>{snapshot.items.map(item => { const shown = offlineCertificatePresentation(item, freshness, today);
                    return <tr key={item.credentialId} data-status={shown.status}>
                        <td>{labels.name(item)}</td><td>{[item.positionCode, item.rank].filter(Boolean).join(' · ') || labels.unknown}</td>
                        <td>{item.certificateTypeReference === null ? labels.unknown : <bdi>{item.certificateTypeReference}</bdi>}</td>
                        <td><DateTimeText value={item.issueDate} language={language} empty={labels.unknown}/></td><td><DateTimeText value={item.expiryDate} language={language} empty={labels.unknown}/></td>
                        <td>{item.endorsementRequired === false ? labels.notRequired : <DateTimeText value={item.endorsementExpiry} language={language} empty={labels.unknown}/>}</td>
                        <td><Badge tone={shown.tone}>{shown.status === 'SNAPSHOT_EXPIRED_UNVERIFIED' ? t.status_SNAPSHOT_EXPIRED_UNVERIFIED : labels.statusLabel(shown.status)}</Badge></td>
                        <td><SystemValue value={item.verificationState}/>{item.assertionState !== null && <> · <SystemValue value={item.assertionState}/></>}</td>
                    </tr>; })}</tbody></table>}
    </>;
}
