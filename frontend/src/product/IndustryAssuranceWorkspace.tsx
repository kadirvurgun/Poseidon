import { useEffect, useId, useState } from 'react';
import { localizedCopy } from '../i18n/messages';
import { useAppLanguage, type Locale as AppLocale } from '../i18n';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { DefinitionPanel, patternText, RecordForm, RecordFormActions, RecordFormSection } from '../components/patterns';
import { leaveThen } from './leave-guard';
import { useLeaveGuard } from './use-leave-guard';
import { ListGrid } from './ListGrid';
import { ContextLine, PageActions } from './ContextLine';
import { formWanted } from './form-target';
import { InspectionFleet } from './PeopleFleetGrids';
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns';
import { openField, useFormRules } from './form-rules'
import { EnterpriseChrome } from './EnterpriseChrome';
import { ApiError, session, type Session } from './api';
import { isGuid } from './identifiers';
import type { Command } from './tug-readiness-api';
import {
  assuranceApi, base64, decodeInspection, discardLegacyQueues, legacyQueueCount, readQueue, sendCommand, writeQueue, type AssurancePage, type Binding, type Import, type Inspection,
} from './assurance-api';
import './tug.css';
import { DateTimeText } from '../components/DateTimeText';
import { SystemValue } from '../components/CodeLabel';
import { navigateTo } from './app-navigation';
import { businessProblemMessage, isVersionConflict } from './request-problem';
import { AboutNote } from '../components/patterns/AboutNote'

// S10 WP-A DEV-113 / T-ASS2-001 (route industry-assurance). SIRE 2.0 intake on a SYNTHETIC column schema (the licensed
// OCIMF format is not present). Import is staged with a diff; a different human decides every changed item (no blind
// overwrite). Findings stay OPEN / UNVERIFIED here: neither the import nor an action link closes or verifies them.
// Field photo captures are queued on the device when offline and replayed with the same Idempotency-Key.
const copy = localizedCopy('IndustryAssurance_tsx_copy');
type Copy = (typeof copy)[AppLocale];
const label = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key;
type Failure = { status: number; code: string; missing: string[] };

// /app/industry-assurance?vessel=<id>[&inspection=<id>]
export function assuranceRoute(href: string) {
  const url = new URL(href, 'http://local'), p = url.searchParams, value = (k: string) => p.get(k) ?? '';
  const invalid = !/^\/app\/industry-assurance\/?$/.test(url.pathname) || [...p.keys()].some(k => !['vessel', 'inspection'].includes(k) || p.getAll(k).length !== 1) ||
    ['vessel', 'inspection'].some(k => value(k) !== '' && !isGuid(value(k))) || value('inspection') !== '' && value('vessel') === '';
  return { vessel: value('vessel'), inspection: value('inspection'), invalid };
}
const ownerTag = (user: Session | null) => user ? `${user.tenantId ?? ''}:${user.actorId ?? ''}`.toLowerCase() : '';
const routeHref = (vessel: string, inspection?: string) => `/app/industry-assurance?vessel=${vessel}${inspection ? `&inspection=${inspection}` : ''}`;

// "header=field" per line; parsing is presentation only, the server validates the mapping.
export function parseBindings(text: string): Binding[] {
  return text.split(/\r?\n/).map(l => l.trim()).filter(Boolean).map(l => { const i = l.lastIndexOf('='); return { header: l.slice(0, i).trim(), field: l.slice(i + 1).trim() }; });
}

export function IndustryAssuranceWorkspace() {
  const [lang, language] = useAppLanguage(), t = copy[lang];
  const [route, setRoute] = useState(() => assuranceRoute(window.location.href));
  const [user, setUser] = useState<Session | null>(null);
  const [page, setPage] = useState<AssurancePage | null>(null), [inspection, setInspection] = useState<Inspection | null>(null);
  const [loading, setLoading] = useState(true), [error, setError] = useState(0), [offline, setOffline] = useState(!navigator.onLine), [reload, setReload] = useState(0);
  const [busy, setBusy] = useState(false), [failure, setFailure] = useState<Failure | null>(null), [pending, setPending] = useState<Command | null>(null);
  // Offline capture queue (device storage); re-read whenever the vessel or the stored queue changes.
  const [stored, setStored] = useState<{ vessel: string; owner: string; items: Command[] } | null>(null);
  // FE-02: only the signed-in person's own queue for this tenant and vessel is read (and so ever replayed).
  const queue = stored?.vessel === route.vessel && stored.owner === ownerTag(user) ? stored.items : route.vessel ? readQueue(user, route.vessel) : [];
  // QA minor 6: captures of an earlier build have no owner; they are shown, never sent, and only the person discards them.
  const [legacy, setLegacy] = useState(() => legacyQueueCount());
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => setRoute(assuranceRoute(window.location.href));
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop);
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); };
  }, []);
  useEffect(() => { document.title = `POSEIDON · ${t.title}`; }, [t.title]);
  useEffect(() => {
    const c = new AbortController();
    (async () => {
      await Promise.resolve(); if (c.signal.aborted) return;
      setLoading(true); setError(0);
      if (route.invalid) throw new ApiError(400, 'invalid_route');
      setUser(await session(c.signal));
      if (!route.vessel) { setPage(null); setInspection(null); return; }
      setPage(await assuranceApi.page(route.vessel, c.signal));
      setInspection(route.inspection ? await assuranceApi.inspection(route.vessel, route.inspection, c.signal) : null);
    })().then(() => { if (!c.signal.aborted) setLoading(false); }).catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e.status : 500); setLoading(false); });
    return () => c.abort();
  }, [route, reload]);
  const go = (vessel: string, id?: string) => { history.pushState(null, '', routeHref(vessel, id)); setRoute(assuranceRoute(window.location.href)); setFailure(null); };

  const open = (href: string) => leaveThen(() => { history.pushState(null, '', href); setRoute(assuranceRoute(window.location.href)); setFailure(null); });
  // One command; a definite server answer releases it, a network failure keeps it for an exact retry.
  const run = async (command: Command, after?: (value: unknown) => void) => {
    if (!user?.csrfToken || !route.vessel) return;
    setBusy(true); setFailure(null); setPending(command);
    try {
      const value = await sendCommand(command, user.csrfToken, new AbortController().signal);
      setPending(null);
      if (after) after(value);
      else { const saved = decodeInspection(value, route.vessel); setInspection(saved); if (route.inspection !== saved.id) go(route.vessel, saved.id); }
      setReload(n => n + (after ? 1 : 0));
    } catch (e) {
      if (e instanceof ApiError) { setPending(null); setFailure({ status: e.status, code: e.code ?? 'request_failed', missing: (e as ApiError & { missing?: string[] }).missing ?? [] }); }
      else setFailure({ status: 0, code: 'network', missing: [] });
    } finally { setBusy(false); }
  };
  const enqueue = (command: Command) => {
    const next = [...queue, command];
    if (writeQueue(user, route.vessel, next)) setStored({ vessel: route.vessel, owner: ownerTag(user), items: next }); else setFailure({ status: 0, code: 'offline_queue_unavailable', missing: [] });
  };
  const flush = async () => {
    if (!user?.csrfToken) return;
    let remaining = [...queue];
    for (const command of queue) {
      try { await sendCommand(command, user.csrfToken, new AbortController().signal); remaining = remaining.filter(c => c.key !== command.key); }
      catch (e) {
        // A definite refusal is surfaced and dropped from the queue; a network failure keeps the exact command.
        if (e instanceof ApiError) { remaining = remaining.filter(c => c.key !== command.key); setFailure({ status: e.status, code: e.code ?? 'request_failed', missing: [] }); }
        else break;
      }
    }
    writeQueue(user, route.vessel, remaining); setStored({ vessel: route.vessel, owner: ownerTag(user), items: remaining }); setReload(n => n + 1);
  };

  return <div className="product-shell enterprise-shell tug-workspace industry-assurance">
    <EnterpriseChrome session={user} vessel={route.vessel || null} language={lang} onLanguageChange={language} onNavigate={h => navigateTo(h)} title={t.title} mainId="assurance-main"/>
    <main id="assurance-main" tabIndex={-1} aria-busy={loading || busy} data-testid="industry-assurance">
      <EnterprisePageHeader title={t.title} description={t.boundary} actions={<PageActions language={lang} onAll={route.vessel ? () => open('/app/industry-assurance') : undefined} disabled={offline || loading || busy} onRefresh={() => setReload(n => n + 1)}/>}/>
      <ContextLine language={lang} details={<><p>{t.boundary}</p><p role="note">{t.syntheticSchema}</p></>}>
        {page && <span data-applicability={page.applicability}>{t.applicability}: <Badge tone={page.applicability === 'APPLICABLE' ? 'neutral' : 'warning'}>{label(t, 'app_' + page.applicability)}</Badge>{' '}
          {page.applicability === 'NOT_APPLICABLE' ? t.notApplicableHelp : page.applicability === 'REVIEW_REQUIRED' ? t.reviewRequiredHelp : null}</span>}</ContextLine>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error > 0 && <div role="alert"><p>{[401, 403].includes(error) ? t.denied : error === 404 ? t.notFound : error === 400 ? t.invalidRoute : t.unavailable}</p>
        <Button type="button" variant="outline" disabled={offline} onClick={() => setReload(n => n + 1)}>{t.retry}</Button></div>}
      {failure && <div role="alert" data-code={failure.code}>
        <p>{failure.code === 'not_applicable_vessel_type' ? t.notApplicableHelp : failure.status === 409 ? (isVersionConflict(failure.status, failure.code) ? t.conflict : businessProblemMessage(failure.code, lang)) : [401, 403].includes(failure.status) ? t.forbidden
          : failure.status === 422 ? t.blocked : failure.status === 0 ? t.uncertain : t.failed}{failure.status !== 409 && <> <SystemValue value={failure.code}/></>}</p>
        {failure.missing.length > 0 && <ul aria-label={t.blocked}>{failure.missing.map(m => <li key={m}><SystemValue value={m}/></li>)}</ul>}
        {failure.status === 409 && isVersionConflict(failure.status, failure.code) && <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.reload}</Button>}
        {failure.status === 0 && pending && <Button type="button" variant="outline" disabled={busy || offline} onClick={() => void run(pending)}>{t.retryExact}</Button>}
      </div>}
      {legacy > 0 && <div role="status" data-state="legacy-queue"><p>{t.legacyQueued.replace('{{count}}', String(legacy))}</p>
        <Button type="button" variant="outline" disabled={busy} onClick={() => { if (window.confirm(t.discardLegacyConfirm)) { if (!discardLegacyQueues()) setFailure({ status: 0, code: 'offline_queue_unavailable', missing: [] }); setLegacy(legacyQueueCount()); } }}>{t.discardLegacy}</Button></div>}
      {queue.length > 0 && <p role="status" data-state="queued">{t.queued.replace('{{count}}', String(queue.length))}
        {' '}<Button type="button" variant="outline" disabled={offline || busy} onClick={() => void flush()}>{t.sendQueued}</Button></p>}
      {!loading && !error && !route.vessel && <InspectionFleet language={lang} go={open}/>}
      {!loading && !error && page && <Overview page={page} t={t} language={lang} active={route.inspection || null} busy={busy} offline={offline} onOpen={id => go(route.vessel, id)} run={run}/>}
      {!loading && !error && page && inspection && <InspectionView inspection={inspection} page={page} t={t} busy={busy} offline={offline} vessel={route.vessel} run={run} enqueue={enqueue}/>}
    </main></div>;
}

type Run = (command: Command, after?: (value: unknown) => void) => Promise<void>;

function Overview({ page, t, language, active, busy, offline, onOpen, run }: { page: AssurancePage; t: Copy; language: AppLocale; active: string | null; busy: boolean; offline: boolean; onOpen: (id: string) => void; run: Run }) {
  const can = page.capabilities, ids = { key: useId(), bindings: useId(), mapping: useId(), ref: useId(), date: useId(), file: useId() };
  const [key, setKey] = useState('sire2-synthetic'), [bindings, setBindings] = useState(''), [mapping, setMapping] = useState(page.mappings[0]?.id ?? '');
  const [adding, setAdding] = useState<'import' | 'mapping' | null>(() => formWanted('import-new') && can.canImport && page.applicability !== 'NOT_APPLICABLE' ? 'import' : null), [shown, setShown] = useState<string | null>(null), picked = page.mappings.find(m => m.id === shown);
  const [reference, setReference] = useState(''), [date, setDate] = useState(''), [file, setFile] = useState<File | null>(null);
  // The address asks once for the import form (list of every vessel › New).
  useEffect(() => { if (window.location.hash) history.replaceState(history.state, '', window.location.pathname + window.location.search); }, []);
  const leaving = useLeaveGuard(adding === 'import' && (reference !== '' || date !== '' || file !== null) || adding === 'mapping' && (bindings !== '' || key !== 'sire2-synthetic'));
  const imports = useFormRules([!mapping && openField(ids.mapping, t.mapping, 'required', language), !file && openField(ids.file, t.workbook, 'required', language)], language);
  const maps = useFormRules([!key.trim() && openField(ids.key, t.mappingKey, 'required', language), parseBindings(bindings).length === 0 && openField(ids.bindings, t.mappingBindings, 'required', language)], language);
  const close = () => leaveThen(() => { setAdding(null); setReference(''); setDate(''); setFile(null); setBindings(''); setKey('sire2-synthetic'); });
  const stage = async () => {
    if (!file || !mapping) return;
    const workbook = base64(await file.arrayBuffer());
    await run(assuranceApi.stage(page.vesselId, { inspectionId: crypto.randomUUID(), mappingId: mapping, referenceNo: reference || null, inspectionDate: date || null, workbook }));
  };
  return <>{leaving}
    <section aria-label={t.inspections}>
      {/* An imported inspection is a result of another party: it is viewed here; its import is accepted or rejected in the record, never edited or removed. */}
      <ListGrid id="assurance-inspection-list" label={t.inspections} language={language} rows={page.inspections} rowKey={i => i.id} rowLabel={i => i.referenceNo} activeKey={active} emptyText={<span data-state="empty">{t.noInspections}</span>}
        onOpen={i => leaveThen(() => { setAdding(null); onOpen(i.id); })} openOnClick create={can.canImport && page.applicability !== 'NOT_APPLICABLE' && { label: t.newImport, run: () => leaveThen(() => setAdding('import')) }}
        columns={[{ key: 'reference', header: t.reference, value: i => i.referenceNo, sortable: true }, { key: 'date', header: t.date, value: i => i.inspectionDate, cell: i => <DateTimeText value={i.inspectionDate}/>, sortable: true },
          { key: 'items', header: t.items, value: i => i.items, sortable: true, align: 'end' }, { key: 'openFindings', header: t.openFindings, value: i => i.openFindings, sortable: true, align: 'end' },
          { key: 'pending', header: t.pendingImport, value: i => i.pendingImport ? t.import_PENDING_REVIEW : null, cell: i => i.pendingImport ? <Badge tone="warning">{t.import_PENDING_REVIEW}</Badge> : '—' }]}
        panel={adding === 'import' ? <DefinitionPanel title={t.newImport} eyebrow={t.inspections} language={language} onClose={close}>
          <RecordForm columns newRecord label={t.newImport} language={language} errors={imports.shown} errorAttempt={imports.attempt}><form className="form-sheet" noValidate aria-label={t.newImport} onSubmit={e => { e.preventDefault(); if (imports.pass()) void stage(); }}><RecordFormSection columns>
            <EnterpriseField required htmlFor={ids.mapping} label={t.mapping}>
            <select id={ids.mapping} {...imports.field(ids.mapping)} value={mapping} onChange={e => setMapping(e.target.value)}><option value="">{t.notSelected}</option>
              {page.mappings.map(m => <option key={m.id} value={m.id}>{m.key} v{m.version}</option>)}</select>{imports.error(ids.mapping)}</EnterpriseField>
            <EnterpriseField htmlFor={ids.ref} label={t.reference}><input id={ids.ref} value={reference} maxLength={64} onChange={e => setReference(e.target.value)}/></EnterpriseField>
            <EnterpriseField size="short" htmlFor={ids.date} label={t.date}><input id={ids.date} type="date" value={date} onChange={e => setDate(e.target.value)}/></EnterpriseField>
            <EnterpriseField required htmlFor={ids.file} label={t.workbook}>
            <input id={ids.file} {...imports.field(ids.file)} type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={e => setFile(e.target.files?.[0] ?? null)}/>{imports.error(ids.file)}</EnterpriseField></RecordFormSection>
            <RecordFormActions sticky label={t.newImport} language={language} problems={imports.shown} start={<Button type="button" variant="outline" onClick={close}>{patternText('entity.cancel', undefined, language)}</Button>} submit={<Button type="submit" disabled={busy || offline}>{t.stage}</Button>}/></form></RecordForm></DefinitionPanel> : null}/>
    </section>
    <section aria-labelledby="assurance-mappings"><h2 id="assurance-mappings">{t.mappings}</h2>
      {/* A saved mapping version is fixed; a change is a new version with the same key. */}
      <ListGrid id="assurance-mapping-list" label={t.mappings} language={language} rows={page.mappings} rowKey={m => m.id} rowLabel={m => `${m.key} v${m.version}`} activeKey={picked?.id ?? null} emptyText={<span data-state="empty">{t.noMappings}</span>}
        onOpen={m => leaveThen(() => { setAdding(null); setShown(m.id); })} openOnClick create={can.canWriteMapping && { label: t.saveMapping, run: () => leaveThen(() => { setShown(null); setAdding('mapping'); }) }}
        columns={[{ key: 'key', header: t.mappingKey, value: m => `${m.key} v${m.version}`, cell: m => <><SystemValue value={m.key}/> v{m.version}</>, sortable: true }, { key: 'bindings', header: t.fields, value: m => m.bindings.map(b => b.field).join(', ') }]}
        panel={picked ? <DefinitionPanel key={picked.id} title={`${picked.key} v${picked.version}`} eyebrow={t.mappings} language={language} onClose={() => setShown(null)}><ul>{picked.bindings.map(b => <li key={b.field}>{b.header} = <SystemValue value={b.field}/></li>)}</ul></DefinitionPanel>
          : adding === 'mapping' ? <DefinitionPanel title={t.saveMapping} eyebrow={t.mappings} language={language} onClose={close}>
            <RecordForm columns newRecord={false} label={t.saveMapping} language={language} errors={maps.shown} errorAttempt={maps.attempt}><form className="form-sheet" noValidate aria-label={t.saveMapping} onSubmit={e => { e.preventDefault(); if (maps.pass()) void run(assuranceApi.mapping(key, parseBindings(bindings)), () => undefined); }}><RecordFormSection columns>
              <EnterpriseField required htmlFor={ids.key} label={t.mappingKey}><input id={ids.key} {...maps.field(ids.key)} value={key} onChange={e => setKey(e.target.value)}/>{maps.error(ids.key)}</EnterpriseField>
              <EnterpriseField required size="full" htmlFor={ids.bindings} label={t.mappingBindings}>
              <textarea id={ids.bindings} {...maps.field(ids.bindings)} rows={4} value={bindings} placeholder={can.fields.map(f => `<header>=${f}`).join('\n')} onChange={e => setBindings(e.target.value)}/>{maps.error(ids.bindings)}</EnterpriseField></RecordFormSection>
              <RecordFormActions sticky label={t.saveMapping} language={language} problems={maps.shown} start={<Button type="button" variant="outline" onClick={close}>{patternText('entity.cancel', undefined, language)}</Button>} submit={<Button type="submit" disabled={busy || offline}>{t.saveMapping}</Button>}/></form></RecordForm></DefinitionPanel> : null}/>
    </section>
  </>;
}

function LinkAction({ id, t, disabled, onLink }: { id: string; t: Copy; disabled: boolean; onLink: (action: string) => void }) {
  const [action, setAction] = useState(''), check = useFormRules([!isGuid(action) && openField(id, t.actionId, action ? 'invalid' : 'required')]);
  return <div className="form-sheet">{check.summary}<div className="form-grid"><EnterpriseField required htmlFor={id} label={t.actionId}><input id={id} {...check.field(id)} value={action} onChange={e => setAction(e.target.value.trim())}/>{check.error(id)}</EnterpriseField>
    <div className="form-row__tail"><Button type="button" variant="outline" disabled={disabled} onClick={() => { if (check.pass()) onLink(action); }}>{t.linkAction}</Button></div></div></div>;
}
function ImportReview({ imp, vessel, canAccept, t, busy, offline, run }: { imp: Import; vessel: string; canAccept: boolean; t: Copy; busy: boolean; offline: boolean; run: Run }) {
  const [accepted, setAccepted] = useState<Record<string, boolean | undefined>>({}), [reason, setReason] = useState(''), reasonId = useId();
  const changed = imp.diff.filter(d => d.change === 'CHANGED');
  const why = reason.trim().length < 10 && openField(reasonId, t.reason, reason.trim() ? 10 : 'required'), [accepting, setAccepting] = useState(false);
  const refuse = useFormRules([why]), accept = useFormRules([...changed.filter(d => accepted[d.questionRef] === undefined).map(d => openField(`${reasonId}-${d.questionRef}`, `${t.decision} ${d.questionRef}`)), why]), check = accepting ? accept : refuse;
  const decide = (decision: 'ACCEPT' | 'REJECT') => run(assuranceApi.decide(vessel, imp, decision,
    decision === 'ACCEPT' ? changed.filter(d => accepted[d.questionRef]).map(d => d.questionRef) : [],
    decision === 'ACCEPT' ? changed.filter(d => accepted[d.questionRef] === false).map(d => d.questionRef) : [], reason));
  return <article aria-label={t.diff} data-state={imp.state}>
    <h3>{t.diff} · <Badge tone={imp.state === 'PENDING_REVIEW' ? 'warning' : 'neutral'}>{label(t, 'import_' + imp.state)}</Badge></h3>
    <p>{label(t, 'change_NEW')}: {imp.new} · {label(t, 'change_CHANGED')}: {imp.changed} · {label(t, 'change_UNCHANGED')}: {imp.unchanged} · {label(t, 'change_ABSENT')}: {imp.absent}</p>
    <table><thead><tr><th scope="col">{t.question}</th><th scope="col">{t.change}</th><th scope="col">{t.fields}</th><th scope="col">{t.decision}</th></tr></thead>
      <tbody>{imp.diff.map(d => <tr key={d.questionRef} data-change={d.change}><td><SystemValue value={d.questionRef}/></td>
        <td><Badge tone={d.change === 'CHANGED' ? 'warning' : 'neutral'}>{label(t, 'change_' + d.change)}</Badge></td><td>{d.fields.join(', ')}</td>
        <td>{d.change === 'CHANGED' && imp.state === 'PENDING_REVIEW' && canAccept && !imp.importedByMe ? <span>
          <label><input id={`${reasonId}-${d.questionRef}`} {...check.field(`${reasonId}-${d.questionRef}`)} type="radio" name={`d-${d.questionRef}`} checked={accepted[d.questionRef] === true} onChange={() => setAccepted(a => ({ ...a, [d.questionRef]: true }))}/>{t.acceptChange}</label>
          <label><input type="radio" name={`d-${d.questionRef}`} checked={accepted[d.questionRef] === false} onChange={() => setAccepted(a => ({ ...a, [d.questionRef]: false }))}/>{t.rejectChange}</label>{check.error(`${reasonId}-${d.questionRef}`)}
        </span> : d.change === 'ABSENT' ? t.retained : null}</td></tr>)}</tbody></table>
    {imp.state === 'PENDING_REVIEW' && (imp.importedByMe ? <p role="note">{t.decisionSoD}</p> : canAccept && <form className="form-sheet" noValidate aria-label={t.decision} onSubmit={e => e.preventDefault()}>{check.summary}
      <div className="form-grid"><EnterpriseField required size="full" htmlFor={reasonId} label={t.reason}><textarea id={reasonId} {...check.field(reasonId)} rows={2} value={reason} onChange={e => setReason(e.target.value)}/>{check.error(reasonId)}</EnterpriseField></div>
      <EnterpriseActions layout="form" aria-label={t.decision}><Button type="button" disabled={busy || offline} onClick={() => { setAccepting(true); if (accept.pass()) void decide('ACCEPT'); }}>{t.accept}</Button>
      <Button type="button" variant="outline" disabled={busy || offline} onClick={() => { setAccepting(false); if (refuse.pass()) void decide('REJECT'); }}>{t.reject}</Button></EnterpriseActions></form>)}
  </article>;
}

function InspectionView({ inspection, page, t, busy, offline, vessel, run, enqueue }: { inspection: Inspection; page: AssurancePage; t: Copy; busy: boolean; offline: boolean
  vessel: string; run: Run; enqueue: (c: Command) => void }) {
  const can = page.capabilities;
  const ids = { q: useId(), file: useId(), rev: useId(), sum: useId(), media: useId(), action: useId() };
  const [question, setQuestion] = useState(inspection.items[0]?.questionRef ?? ''), [fileId, setFileId] = useState(''), [fileRev, setFileRev] = useState('1');
  const [checksum, setChecksum] = useState(''), [media, setMedia] = useState('PHOTO');
  const captures = useFormRules([!isGuid(fileId) && openField(ids.file, t.fileId, fileId ? 'invalid' : 'required'), !/^[1-9]\d*$/.test(fileRev) && openField(ids.rev, t.fileRevision, fileRev ? 'invalid' : 'required'), !/^[A-Fa-f0-9]{64}$/.test(checksum) && openField(ids.sum, t.checksum, checksum ? 'invalid' : 'required')]);
  const capture = () => {
    const command = assuranceApi.evidence(vessel, inspection.id, { questionRef: question, file: { id: fileId, revision: Number(fileRev), checksum }, mediaKind: media,
      capturedAt: new Date().toISOString(), origin: offline ? 'OFFLINE' : 'ONLINE' });
    if (offline) enqueue(command); else void run(command);
  };
  return <section aria-labelledby="assurance-inspection" data-testid="assurance-inspection">
    <h2 id="assurance-inspection">{inspection.referenceNo} · <DateTimeText value={inspection.inspectionDate}/></h2>
    <p><Badge tone="warning">{label(t, 'app_' + inspection.applicability)}</Badge> · {t.provenance}: <SystemValue value={inspection.provenance}/> · r{inspection.revision}</p>
    <AboutNote><p>{inspection.notice}</p></AboutNote>
    {inspection.imports.map(i => <ImportReview key={i.id} imp={i} vessel={vessel} canAccept={can.canAccept} t={t} busy={busy} offline={offline} run={run}/>)}
    <h3>{t.items}</h3>
    {inspection.items.length === 0 ? <p role="status" data-state="empty">{t.noItems}</p> :
      <table><thead><tr><th scope="col">{t.question}</th><th scope="col">{t.observation}</th><th scope="col">{t.evidence}</th></tr></thead>
        <tbody>{inspection.items.map(i => <tr key={i.questionRef}><td><SystemValue value={i.questionRef}/> r{i.revision}</td>
          <td><Badge tone={i.content.observationType === 'NEGATIVE' || i.content.observationType === 'UNKNOWN' ? 'warning' : 'neutral'}>{label(t, 'obs_' + i.content.observationType)}</Badge>
            {i.content.observationCategory && <> <SystemValue value={i.content.observationCategory}/></>} {i.content.observationText}</td><td>{i.evidence}</td></tr>)}</tbody></table>}
    <h3>{t.findings}</h3>
    {inspection.findings.length === 0 ? <p role="status" data-state="empty">{t.noFindings}</p> :
      <ul>{inspection.findings.map(f => <li key={f.id} data-state={f.state}>
        <SystemValue value={f.questionRef}/> · <Badge tone="warning">{label(t, 'finding_' + f.state)}</Badge> <Badge tone="warning">{t.unverified}</Badge>
        {!f.observationPresent && <> <Badge tone="warning">{t.observationRemoved}</Badge></>} · {label(t, 'link_' + f.actionLinkState)}
        {f.actionId && <> <bdi dir="ltr">{f.actionId}</bdi></>}
        {f.actionLinkState === 'UNLINKED' && can.canLinkAction && <LinkAction id={`${ids.action}-${f.id}`} t={t} disabled={busy || offline} onLink={action => void run(assuranceApi.link(vessel, f, action))}/>}</li>)}</ul>}
    <h3>{t.evidence}</h3>
    {inspection.evidence.length === 0 ? <p role="status" data-state="empty">{t.noEvidence}</p> :
      <ul>{inspection.evidence.map(e => <li key={e.id}><SystemValue value={e.questionRef}/> · {label(t, 'media_' + e.mediaKind)} · {label(t, 'origin_' + e.origin)} ·
        <time dateTime={e.capturedAt}> <DateTimeText value={e.capturedAt}/></time> · <Badge tone="warning">{t.unverified}</Badge> <a href={e.fileHref}>{t.file}</a></li>)}</ul>}
    {can.canCaptureEvidence && inspection.items.length > 0 && <form className="form-sheet" noValidate aria-label={t.captureEvidence} onSubmit={e => { e.preventDefault(); if (captures.pass()) capture(); }}>{captures.summary}<RecordFormSection columns title={t.captureEvidence}>
      <EnterpriseField htmlFor={ids.q} label={t.question}><select id={ids.q} value={question} onChange={e => setQuestion(e.target.value)}>
        {inspection.items.map(i => <option key={i.questionRef} value={i.questionRef}>{i.questionRef}</option>)}</select></EnterpriseField>
      <EnterpriseField htmlFor={ids.media} label={t.media}><select id={ids.media} value={media} onChange={e => setMedia(e.target.value)}>
        {can.mediaKinds.map(m => <option key={m} value={m} disabled={!can.availableMediaKinds.includes(m)}>{label(t, 'media_' + m)}</option>)}</select>
      {!can.availableMediaKinds.includes('VIDEO') && <small role="note">{t.videoUnavailable}</small>}</EnterpriseField>
      <EnterpriseField required htmlFor={ids.file} label={t.fileId}><input id={ids.file} {...captures.field(ids.file)} value={fileId} onChange={e => setFileId(e.target.value.trim())}/>{captures.error(ids.file)}</EnterpriseField>
      <EnterpriseField required size="short" htmlFor={ids.rev} label={t.fileRevision}><input id={ids.rev} {...captures.field(ids.rev)} inputMode="numeric" value={fileRev} onChange={e => setFileRev(e.target.value)}/>{captures.error(ids.rev)}</EnterpriseField>
      <EnterpriseField required size="full" htmlFor={ids.sum} label={t.checksum}><input id={ids.sum} {...captures.field(ids.sum)} value={checksum} onChange={e => setChecksum(e.target.value.trim())}/>{captures.error(ids.sum)}</EnterpriseField></RecordFormSection>
      <EnterpriseActions layout="form" aria-label={t.captureEvidence}><Button type="submit" disabled={busy}>{offline ? t.queueOffline : t.captureEvidence}</Button></EnterpriseActions>
    </form>}
  </section>;
}
