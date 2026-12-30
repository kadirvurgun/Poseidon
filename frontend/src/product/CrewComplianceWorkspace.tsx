import { DateTimeText } from '../components/DateTimeText';
import { formatDay } from '../lib/datetime';
import { localizedCopy } from "../i18n/messages";
import { useAppLanguage, type Locale as AppLocale } from "../i18n";
import { useEffect, useRef, useState } from 'react';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { EnterpriseChrome } from './EnterpriseChrome';
import { EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns';
import { ApiError, session as readSession } from './api';
import type { Session } from './directory-contract';
import { positions as crewPositions } from './crew-api';
import { crewComplianceApi as api, credentialTone, trainingRequirementTypes, eligibilityTone, recordTexts, requirementTexts, type CommandOutcome, type CompetenceRecord, type CompetenceView, type EligibilityResult, type EvidenceLink, type RecordTexts, type RegisterRow, type Requirement, type RequirementTexts } from './crew-compliance-api';
import { evidenceTypes } from './crew-planning-api';
import { memberText, planningCopy, ReasonText, showInstant } from './crew-planning-shared';
import { Facts, PersonName } from './hr-shared';
import { label as importLabel } from './import-api';
import './crew-enterprise.css';
import { SystemValue } from '../components/CodeLabel';
import { FieldError, RecordForm, RecordFormActions, fieldErrorText, invalidProps, patternText, useFormAttempt } from '../components/patterns';
import { DecisionForm, RequiredMark, openField, useDecisionForm } from './decision-form';
import { useLeaveGuard } from './use-leave-guard';
import { MatrixGrid, insightsCopy, type MatrixAxis, type MatrixCell } from '../components/insights';
import { navigateTo } from './app-navigation';
import { ListGrid, occurring } from './ListGrid';
import { ContextLine, PageActions, shortNotice } from './ContextLine';
import { recordWanted } from './form-target';
import { CrewCertificateOfflinePanel, type OfflineCertificateLabels } from './CrewCertificateOfflinePanel';
import { TrainingTypeLink, TrainingTypeSelect, trainingTypeSelectCopy, useTrainingTypeOptions } from './TrainingTypeSelect';
import type { TrainingTypeRef } from './training-types-api';
import { ReadinessChangePanel, WaitingBadge } from './ReadinessChangePanel';
import { AboutNote } from '../components/patterns/AboutNote'

const own = localizedCopy('CrewCompliance_tsx_copy');
// The words of this screen win; everything else comes from the shared crew words.
const copyOf = (language: AppLocale) => ({ ...planningCopy(language), ...own[language] });
type Copy = ReturnType<typeof copyOf>;
export type CrewComplianceView = 'certificates' | 'matrix' | 'safe-manning';
const today = () => new Date().toISOString().slice(0, 10);
const label = (t: Copy, prefix: string, code: string) => (t as Record<string, string>)[prefix + code] ?? code;

// One frozen attempt per human act (exact key and body); an unknown outcome keeps it so a retry replays once.
function useCommand(onDone: () => void) {
    const [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null), [done, setDone] = useState(false), [fields, setFields] = useState<string[]>([]);
    const frozen = useRef<{ key: string; body: string } | null>(null);
    async function run<T>(body: T, call: (body: T, csrf: string, key: string, signal: AbortSignal) => Promise<CommandOutcome>) {
        if (busy) return false;
        const serialized = JSON.stringify(body);
        if (frozen.current?.body !== serialized) frozen.current = { key: crypto.randomUUID(), body: serialized };
        setBusy(true); setFailure(null); setFields([]); setDone(false);
        const c = new AbortController(), timer = setTimeout(() => c.abort(), 20000);
        try {
            const user = await readSession(c.signal);
            await call(body, user.csrfToken, frozen.current.key, c.signal);
            frozen.current = null; setDone(true); onDone(); return true;
        } catch (error) {
            const problem = error instanceof ApiError ? error : new ApiError(0);
            const unknown = problem.status === 0 || problem.status >= 500;
            if (!unknown) frozen.current = null;
            if (!unknown) setFields(Object.keys(problem.errors ?? {}));
            setFailure(unknown ? 'outcome_unknown' : problem.code ?? String(problem.status)); return false;
        } finally { clearTimeout(timer); setBusy(false); }
    }
    return { busy, failure, fields, done, run };
}
function CommandStatus({ t, command }: { t: Copy; command: ReturnType<typeof useCommand> }) {
    const [language] = useAppLanguage(), types = trainingTypeSelectCopy[language];
    return <>{command.done && <p role="status">{t.done}</p>}{command.failure && <p role="alert">{command.failure === 'outcome_unknown' ? t.unknownOutcome
        : command.failure === 'version_conflict' || command.failure === 'evaluation_stale' ? t.conflict : command.failure === 'training_type_inactive' ? types.inactiveRefused : t.failed.replace('{{code}}', command.failure)}</p>}
        {command.fields.length > 0 && <div role="alert"><p>{t.checkFields}</p><ul>{command.fields.map(f => <li key={f} data-field={f}>{f === 'trainingTypeId' ? types.label : label(t, 'f_', f)}</li>)}</ul></div>}</>;
}
function useLoad<T>(load: (signal: AbortSignal) => Promise<T>, scope: string) {
    const [state, setState] = useState<{ scope: string; value?: T; status?: number } | null>(null), [attempt, retry] = useState(0);
    const key = `${scope}/${attempt}`, online = navigator.onLine;
    useEffect(() => {
        if (!online) return;
        const c = new AbortController(); let active = true; const timer = setTimeout(() => c.abort(), 15000);
        load(c.signal).then(value => { if (active) setState({ scope: key, value }); },
            e => { if (active) setState({ scope: key, status: e instanceof ApiError ? e.status : 0 }); }).finally(() => clearTimeout(timer));
        return () => { active = false; c.abort(); clearTimeout(timer); };
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [key, online]);
    return { current: online && state?.scope === key ? state : null, online, reload: () => retry(n => n + 1) };
}
function Loading<T>({ t, view, children }: { t: Copy; view: ReturnType<typeof useLoad<T>>; children: (value: T) => React.ReactNode }) {
    if (!view.online) return <p role="status">{t.offline}</p>;
    if (!view.current) return <p role="status">{t.loading}</p>;
    if (view.current.status || view.current.value === undefined) return <div role="alert"><p>{view.current.status === 403 || view.current.status === 404 ? t.denied : t.unavailable}</p>
        <Button variant="outline" onClick={view.reload}>{t.retry}</Button></div>;
    return <>{children(view.current.value)}</>;
}
function Reasons({ t, result }: { t: Copy; result: Pick<EligibilityResult, 'reasons'> }) {
    if (result.reasons.length === 0) return null;
    return <ul className="crew-compliance-reasons" aria-label={t.colReasons}>{result.reasons.map((r, i) =>
        <li key={i}><Badge tone={eligibilityTone(r.severity)}>{label(t, 'state_', r.severity)}</Badge> <SystemValue value={r.code}/> <span>{label(t, 'dim_', r.dimension)}</span></li>)}</ul>;
}

// ---- DEV-048 crew certificates register + verification assertion ----
function Verification({ t, vessel, assignment, id, onChanged }: { t: Copy; vessel: string; assignment: string; id: string; onChanged: () => void }) {
    const view = useLoad(signal => api.verification(vessel, assignment, id, signal), `${vessel}/${assignment}/${id}`);
    const command = useCommand(() => { view.reload(); onChanged(); });
    const [authority, setAuthority] = useState(''), [state, setState] = useState(''), [rationale, setRationale] = useState('');
    // DESIGN-07: the assertion is chosen by the appointed person (no default state); a press with open points names them and sends nothing.
    const form = useDecisionForm({ authority, state, rationale }, [!authority && openField('cc-verify-authority', t.authority), !state && openField('cc-verify-state', t.assertionState),
        !rationale.trim() && openField('cc-verify-rationale', t.rationale)]);
    return <Loading t={t} view={view}>{v => <div className="crew-compliance-detail">
        <AboutNote><p>{t.assertionNote}</p></AboutNote>
        {v.blockers.length > 0 && <ul aria-label={t.blockers}>{v.blockers.map(b => <li key={b}><SystemValue value={b}/></li>)}</ul>}
        {v.history.length > 0 && <table><caption>{t.history}</caption><tbody>{v.history.map(a => <tr key={a.id}><td>#{a.sequence}</td><td>{a.state}</td><td>{a.duty}</td>
            <td><DateTimeText value={a.savedAt} day/></td><td>{a.current ? t.current : t.notCurrent}</td></tr>)}</tbody></table>}
        {v.canRecord ? <DecisionForm label={t.verify} form={form} onSubmit={() => void command.run({ credentialRevision: v.credentialRevision, expectedSequence: v.sequence, authorityId: authority, state, rationale },
            (body, csrf, key, signal) => api.recordAssertion(vessel, assignment, id, body, csrf, key, signal)).then(ok => { if (ok) form.settle(); })}
            submit={<Button type="submit" disabled={command.busy}>{t.verify}</Button>}>
            <EnterpriseField required label={t.authority} htmlFor="cc-verify-authority"><select {...form.input('cc-verify-authority')} value={authority} onChange={e => setAuthority(e.target.value)}><option value="">—</option>{v.authorities.map(a => <option key={a.id} value={a.id}>{a.duty}</option>)}</select>{form.error('cc-verify-authority')}</EnterpriseField>
            <EnterpriseField size="short" required label={t.assertionState} htmlFor="cc-verify-state"><select {...form.input('cc-verify-state')} value={state} onChange={e => setState(e.target.value)}><option value="">—</option>{v.states.map(s => <option key={s}>{s}</option>)}</select>{form.error('cc-verify-state')}</EnterpriseField>
            <EnterpriseField size="full" required label={t.rationale} htmlFor="cc-verify-rationale"><textarea {...form.input('cc-verify-rationale')} maxLength={2000} value={rationale} onChange={e => setRationale(e.target.value)}/>{form.error('cc-verify-rationale')}</EnterpriseField>
        </DecisionForm> : <p role="status">{t.noAuthority}</p>}
        <CommandStatus t={t} command={command}/>
    </div>}</Loading>;
}
// Number, issuer and limitations are read only when a person opens one certificate; that read is audited on the server.
function CredentialFacts({ t, vessel, row, language }: { t: Copy; vessel: string; row: RegisterRow; language: AppLocale }) {
    const view = useLoad(signal => api.details(vessel, row.assignmentId, row.credentialId, signal), `details/${vessel}/${row.credentialId}`);
    const said = (x: string | null) => x === null ? t.unknown : <bdi>{x}</bdi>;
    return <><h3><PersonName t={t} person={{ id: row.assignmentId, displayName: row.displayName, nameState: row.nameState }}/> · <bdi>{row.certificateTypeReference ?? t.unknown}</bdi></h3>
        <Loading t={t} view={view}>{d => <Facts items={[[t.certificateNumber, said(d.number)], [t.issuer, said(d.issuer)], [importLabel('issuing_country', language), said(d.country)], [importLabel('stcw_reference', language), said(d.stcw)], [importLabel('restriction', language), said(d.limitations)],
            [t.vesselScope, said(row.vesselTypeScope)], [t.verifiedBy, row.assertionDuty === null ? t.notVerified : <><bdi>{row.assertionDuty}</bdi> · {showInstant(language, row.assertionAt, t)}</>]]}/>}</Loading></>;
}
// OFF-03 (RAD-001-AC4): offline, or when the online list fails at the network, the last synchronized device copy is read
// instead; online, the same panel offers the explicit copy update. Offline is read-only: no verification, assignment or eligibility.
function Certificates({ t, vessel, language }: { t: Copy; vessel: string; language: AppLocale }) {
    const view = useLoad(signal => api.register(vessel, signal), vessel);
    const [open, setOpen] = useState<string | null>(recordWanted);
    const offlineLabels: OfflineCertificateLabels = { crewMember: t.crewMember, position: t.colPosition, type: t.colType, issueDate: t.issueDate, expiry: t.colExpiry,
        endorsement: t.colEndorsement, status: t.colStatus, unknown: t.unknown, notRequired: t.notRequired, statusLabel: code => label(t, 'cert_', code),
        name: item => <PersonName t={t} person={{ id: item.assignmentId, displayName: item.holderDisplayName, nameState: item.holderNameState as RegisterRow['nameState'] }}/> };
    if (!view.online || view.current?.status === 0)
        return <CrewCertificateOfflinePanel vessel={vessel} language={language} mode="read" labels={offlineLabels} onRetry={view.reload}/>;
    return <><Loading t={t} view={view}>{v => <>
        {v.truncated && <p role="status">{t.truncated}</p>}
        <ListGrid id="crew-certificates" label={t.titleCertificates} language={language} rows={v.items} rowKey={r => r.credentialId} rowLabel={r => `${r.displayName ?? t.crewMember} · ${r.certificateTypeReference ?? t.unknown}`} activeKey={open} emptyText={t.empty}
            onOpen={r => setOpen(o => o === r.credentialId ? null : r.credentialId)}
            columns={[{ key: 'person', header: t.crewMember, value: r => r.displayName, sortable: true, cell: r => <a href={`/app/crew-roster/${vessel}/crew-profile/${r.assignmentId}`}><PersonName t={t} person={{ id: r.assignmentId, displayName: r.displayName, nameState: r.nameState }}/></a> },
                { key: 'position', header: t.colPosition, value: r => [r.positionCode, r.rank].filter(Boolean).join(' · '), cell: r => [r.positionCode, r.rank].filter(Boolean).join(' · ') || t.unknown, sortable: true },
                { key: 'type', header: t.colType, value: r => r.certificateTypeReference, cell: r => r.certificateTypeReference ?? t.unknown, sortable: true }, { key: 'issued', header: t.issueDate, value: r => r.issueDate, cell: r => <DateTimeText value={r.issueDate} language={language} empty={t.unknown}/>, sortable: true, defaultHidden: true },
                { key: 'expiry', header: t.colExpiry, value: r => r.expiryDate, cell: r => <DateTimeText value={r.expiryDate} language={language} empty={t.unknown}/>, sortable: true },
                { key: 'endorsement', header: t.colEndorsement, value: r => r.endorsementRequired === false ? t.notRequired : r.endorsementExpiry, cell: r => r.endorsementRequired === false ? t.notRequired : <DateTimeText value={r.endorsementExpiry} language={language} empty={t.unknown}/> },
                { key: 'status', header: t.colStatus, value: r => r.status, cell: r => <Badge tone={credentialTone(r.status)}>{label(t, 'cert_', r.status)}</Badge>, sortable: true, filter: occurring(v.items, r => r.status, x => label(t, 'cert_', x)) },
                { key: 'verifiedBy', header: t.verifiedBy, defaultHidden: false, value: r => r.assertionAt, cell: r => r.assertionDuty === null ? t.notVerified : <><bdi>{r.assertionDuty}</bdi> · {showInstant(language, r.assertionAt, t)}</> },
                { key: 'sync', header: t.syncState, value: r => r.syncState, cell: r => r.syncState === 'Unknown' ? t.unknown : r.syncState }]}/>
        {open && (() => { const row = v.items.find(r => r.credentialId === open); return row && <section key={open} aria-label={t.verify}><CredentialFacts t={t} vessel={vessel} row={row} language={language}/>
            <Verification t={t} vessel={vessel} assignment={row.assignmentId} id={open} onChanged={view.reload}/></section>; })()}
    </>}</Loading>
    {view.current?.value !== undefined && <CrewCertificateOfflinePanel vessel={vessel} language={language} mode="manage" labels={offlineLabels}/>}</>;
}

// ---- DEV-049 training-position / competence matrix ----
const requirementTypes = ['CERTIFICATE', 'ENDORSEMENT', 'MEDICAL', 'TRAINING', 'COMPETENCE', 'FAMILIARIZATION'];
type RequirementDraft = { id: string; expectedVersion: number | null; positionId: string; requirementType: string; reference: string; mandatory: boolean; validityMonths: string; vesselTypeScope: string; cargoScope: string;
    status: string; competenceLinkId: string; familiarizationLinkId: string; trainingType: TrainingTypeRef | null } & Record<keyof RequirementTexts, string>;
// Empty optional fields are left out of the command, as in earlier versions of this form.
const filled = <K extends string>(keys: readonly K[], from: Record<K, string>): Partial<Record<K, string>> => Object.fromEntries(keys.filter(k => from[k].trim()).map(k => [k, from[k].trim()])) as Partial<Record<K, string>>;
function Matrix({ t, vessel }: { t: Copy; vessel: string }) {
    const [language] = useAppLanguage();
    const view = useLoad(signal => api.matrix(vessel, signal), vessel);
    const positions = useLoad(signal => crewPositions(vessel, signal), `positions/${vessel}`);
    const options = positions.current?.value ?? [];
    const [draft, setDraft] = useState<RequirementDraft | null>(null);
    const command = useCommand(() => { view.reload(); setDraft(null); });
    // MD-03: a training or familiarization requirement names its training by a type of the tenant catalog, not by typed text.
    const trainingTypes = useTrainingTypeOptions();
    const typed = !!draft && trainingRequirementTypes.includes(draft.requirementType);
    // A saved row that still names its training by free text (review required) may keep it on edit; a new row must choose a type.
    const original = draft ? view.current?.value?.items.find(r => r.id === draft.id) ?? null : null, current = original?.trainingType ?? null;
    const typeMissing = typed && !draft.trainingType && (draft.expectedVersion === null || original?.trainingTypeState !== 'ReviewRequired');
    const start = (r: Requirement | null): RequirementDraft => ({ id: r?.id ?? crypto.randomUUID(), expectedVersion: r ? Number(r.version) : null, positionId: r?.positionId ?? options[0].id, requirementType: r?.requirementType ?? 'CERTIFICATE',
        reference: r?.reference ?? '', mandatory: r?.mandatory ?? true, validityMonths: r?.validityMonths?.toString() ?? '', vesselTypeScope: r?.vesselTypeScope ?? '', cargoScope: r?.cargoScope ?? '', status: r?.status ?? 'ACTIVE',
        competenceLinkId: r?.competenceLinkId ?? '', familiarizationLinkId: r?.familiarizationLinkId ?? '', trainingType: r?.trainingType ?? null, ...Object.fromEntries(requirementTexts.map(k => [k, r?.[k] ?? ''])) as Record<keyof RequirementTexts, string> });
    const set = (patch: Partial<RequirementDraft>) => setDraft(d => d && { ...d, ...patch });
    const order = !draft?.effectiveFrom || !draft.effectiveTo || draft.effectiveFrom <= draft.effectiveTo;
    const required = fieldErrorText({ x: ['required'] }, 'x') ?? '', wrongOrder = fieldErrorText({ x: ['end_before_start'] }, 'x') ?? '';
    const check = useFormAttempt(!draft ? [] : [...typeMissing ? [{ fieldId: 'matrix-training-type', label: trainingTypeSelectCopy[language].label, message: required }] : !draft.reference.trim() ? [{ fieldId: 'matrix-reference', label: t.reference, message: required }] : [],
        ...!order ? [{ fieldId: 'matrix-effectiveTo', label: t.f_effectiveTo, message: wrongOrder }] : []]);
    // DESIGN-07: the shared frame; an open draft with changes asks before it is left.
    const [firstDraft, setFirstDraft] = useState<{ id: string; text: string } | null>(null), draftText = draft ? JSON.stringify(draft) : null;
    if (draft && firstDraft?.id !== draft.id) setFirstDraft({ id: draft.id, text: draftText! });
    else if (!draft && firstDraft) setFirstDraft(null);
    const guard = useLeaveGuard(!!draft && firstDraft?.id === draft.id && firstDraft.text !== draftText);
    const draftLabel = draft?.expectedVersion === null ? t.add : t.edit;
    const save = () => draft && check.pass() && void command.run({ id: draft.id, expectedVersion: draft.expectedVersion, positionId: draft.positionId, requirementType: draft.requirementType, reference: draft.reference.trim(), mandatory: draft.mandatory, status: draft.status,
        validityMonths: draft.validityMonths ? Number(draft.validityMonths) : null, vesselTypeScope: draft.vesselTypeScope || null, cargoScope: draft.cargoScope || null, competenceLinkId: draft.competenceLinkId || null,
        familiarizationLinkId: draft.familiarizationLinkId || null, ...filled(requirementTexts, draft), ...typed && draft.trainingType ? { trainingTypeId: draft.trainingType.id } : {} }, (body, csrf, key, signal) => api.saveRequirement(vessel, body, csrf, key, signal));
    return <Loading t={t} view={view}>{v => { const named = (id: string | null | undefined) => { if (!id) return '—'; const r = v.items.find(x => x.id === id); return r ? `${label(t, 'type_', r.requirementType)}: ${r.reference}` : t.unknown; };
        // A saved link stays selectable, also when the linked requirement is retired.
        const linkSelect = (field: 'competenceLinkId' | 'familiarizationLinkId', type: string) => draft && <label>{label(t, 'f_', field)}<select value={draft[field]} onChange={e => set({ [field]: e.target.value })}><option value="">—</option>
            {v.items.filter(r => r.requirementType === type && r.id !== draft.id && (r.status === 'ACTIVE' && r.positionId === draft.positionId || r.id === draft[field])).map(r => <option key={r.id} value={r.id}>{r.reference}</option>)}</select></label>;
        return <>
        <AboutNote><p>{t.trainingNote}</p></AboutNote>
        {v.items.length > 0 && <PositionMatrix t={t} items={v.items}/>}
        {v.items.length === 0 ? <p>{t.empty}</p> : <div className="matrix-sticky" tabIndex={0} role="region" aria-label={t.titleMatrix}><div className="form-table"><table className="crew-compliance-table"><thead><tr><th>{t.colPosition}</th><th>{t.colRequirement}</th><th>{t.reference}</th>
            <th>{t.colMandatory}</th><th>{t.f_requiredLevel}</th><th>{t.colValidity}</th><th>{t.f_renewalRule}</th><th>{t.colScope}</th><th>{t.f_owner}</th><th>{t.f_effectiveFrom} – {t.f_effectiveTo}</th><th>{t.status}</th><th/></tr></thead>
        <tbody>{v.items.map(r => <tr key={r.id} data-requirement={r.id}><td>{r.positionCode ?? t.unknown}</td><td>{label(t, 'type_', r.requirementType)}</td><td>
                {r.trainingTypeState === 'None' ? <bdi>{r.reference}</bdi> : <TrainingTypeLink type={r.trainingType} state={r.trainingTypeState} text={r.reference}/>}
                {[r.competenceLinkId, r.familiarizationLinkId].some(Boolean) && <p>{t.f_competenceLinkId}: <bdi>{named(r.competenceLinkId)}</bdi> · {t.f_familiarizationLinkId}: <bdi>{named(r.familiarizationLinkId)}</bdi></p>}
                {(r.regulatoryReference || r.companyStandardReference) && <p>{t.f_regulatoryReference}: <bdi>{r.regulatoryReference ?? '—'}</bdi> · {t.f_companyStandardReference}: <bdi>{r.companyStandardReference ?? '—'}</bdi></p>}
                {r.notes && <p>{t.f_notes}: <bdi>{r.notes}</bdi></p>}
                {r.effectiveTo && r.effectiveTo < new Date().toISOString().slice(0, 10) && <p role="note" data-state="expired">{t.expiredRequirement.replace('{date}', formatDay(r.effectiveTo))}</p>}</td>
            <td>{r.mandatory ? t.yes : t.no}</td><td>{r.requiredLevel ?? '—'}</td><td>{r.validityMonths ?? '—'}</td><td>{r.renewalRule ?? '—'}</td><td>{[r.vesselTypeScope, r.cargoScope].filter(Boolean).join(' / ') || '—'}</td><td>{r.owner ?? '—'}</td><td><DateTimeText value={r.effectiveFrom}/> – <DateTimeText value={r.effectiveTo}/></td><td>{label(t, 'st_', r.status)}{r.waiting && <> <WaitingBadge/></>}</td>
            <td>{v.canWrite && <Button variant="outline" disabled={!!draft} onClick={() => setDraft(start(r))}>{t.edit}</Button>}</td></tr>)}</tbody></table></div></div>}
        {v.items.filter(r => r.waiting).map(r => <ReadinessChangePanel key={r.id} vessel={vessel} kind="CREW_REQUIREMENT" id={r.id} version={r.version} name={`${r.positionCode ?? t.unknown} · ${r.reference}`} onChanged={view.reload}/>)}
        {v.canWrite && !draft && options.length > 0 && <Button onClick={() => setDraft(start(null))}>{t.add}</Button>}
        {draft && <RecordForm columns label={draftLabel} title={draftLabel} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" aria-label={draftLabel} noValidate onSubmit={e => { e.preventDefault(); save(); }}>{guard}
            <div className="form-grid"><label>{t.colPosition}<select value={draft.positionId} disabled={draft.expectedVersion !== null} onChange={e => set({ positionId: e.target.value, competenceLinkId: '', familiarizationLinkId: '' })}>
                {[...new Map([...options.map(p => [p.id, p.code] as const), ...v.items.map(r => [r.positionId, r.positionCode ?? r.positionId] as const)]).entries()].map(([id, code]) => <option key={id} value={id}>{code}</option>)}</select></label>
            <label>{t.colRequirement}<select value={draft.requirementType} disabled={draft.expectedVersion !== null} onChange={e => setDraft({ ...draft, requirementType: e.target.value, trainingType: null, reference: '' })}>
                {requirementTypes.map(x => <option key={x} value={x}>{label(t, 'type_', x)}</option>)}</select></label>
            {typed ? <>
                <TrainingTypeSelect id="matrix-training-type" error={check.of('matrix-training-type')} required={draft.expectedVersion === null} value={draft.trainingType?.id ?? ''} current={current} options={trainingTypes}
                    onChange={type => set({ trainingType: type, reference: type?.code ?? (original?.trainingTypeState === 'ReviewRequired' ? original.reference : '') })}/>
                {!draft.trainingType && draft.reference && <p role="note"><TrainingTypeLink type={null} state="ReviewRequired" text={draft.reference}/></p>}</>
                : <label>{t.reference}<RequiredMark/><input id="matrix-reference" required maxLength={200} value={draft.reference} {...invalidProps(check.of('matrix-reference'), 'matrix-reference-error')} onChange={e => setDraft({ ...draft, reference: e.target.value })}/><FieldError id="matrix-reference-error" message={check.of('matrix-reference')}/></label>}
            <label><input type="checkbox" checked={draft.mandatory} onChange={e => setDraft({ ...draft, mandatory: e.target.checked })}/>{t.colMandatory}</label>
            <label>{t.colValidity}<input type="number" min={1} max={240} value={draft.validityMonths} onChange={e => setDraft({ ...draft, validityMonths: e.target.value })}/></label>
            <label>{t.vesselScope}<input maxLength={100} value={draft.vesselTypeScope} onChange={e => setDraft({ ...draft, vesselTypeScope: e.target.value })}/></label>
            <label>{t.cargoScope}<input maxLength={100} value={draft.cargoScope} onChange={e => setDraft({ ...draft, cargoScope: e.target.value })}/></label>
            {(['requiredLevel', 'renewalRule', 'regulatoryReference', 'companyStandardReference', 'owner'] as const).map(k => <label key={k}>{label(t, 'f_', k)}<input maxLength={['requiredLevel', 'owner'].includes(k) ? 100 : 200} value={draft[k]} onChange={e => set({ [k]: e.target.value })}/></label>)}
            {linkSelect('competenceLinkId', 'COMPETENCE')}{linkSelect('familiarizationLinkId', 'FAMILIARIZATION')}
            <label data-row-start>{t.f_effectiveFrom}<input type="date" value={draft.effectiveFrom} onChange={e => set({ effectiveFrom: e.target.value })}/></label>
            <label>{t.f_effectiveTo}<input id="matrix-effectiveTo" type="date" min={draft.effectiveFrom || undefined} {...invalidProps(order ? null : wrongOrder, 'matrix-effectiveTo-error')} value={draft.effectiveTo} onChange={e => set({ effectiveTo: e.target.value })}/><FieldError id="matrix-effectiveTo-error" message={order ? null : wrongOrder}/></label>
            <label>{t.f_notes}<textarea maxLength={2000} value={draft.notes} onChange={e => set({ notes: e.target.value })}/></label>
            <label>{t.status}<select value={draft.status} onChange={e => setDraft({ ...draft, status: e.target.value })}>{['ACTIVE', 'RETIRED'].map(x => <option key={x} value={x}>{label(t, 'st_', x)}</option>)}</select></label></div>
            <RecordFormActions sticky label={`${draftLabel}: ${patternText('panel.actions')}`} problems={check.shown} start={<Button variant="outline" type="button" onClick={() => setDraft(null)}>{patternText('confirm.cancel')}</Button>}
                submit={<Button type="submit" disabled={command.busy}>{t.save}</Button>}/>
        </form></RecordForm>}
        <CommandStatus t={t} command={command}/>
    </>; }}</Loading>;
}

// ---- DEV-050 advisory Safe Manning evaluation + human decision ----
type DispensationDraft = { evidence: string; post: string; validFrom: string; validTo: string; below: boolean; forceMajeure: boolean };
const emptyDispensation = (w: { from: string; to: string }): DispensationDraft => ({ evidence: '', post: '', validFrom: w.from, validTo: w.to, below: false, forceMajeure: false });
// The server re-checks every field; the form only carries the human-supplied record and link.
function toDispensation(assignmentId: string, positionId: string, d: DispensationDraft) {
    const [evidenceKind = '', evidenceId = '', revision = '0'] = d.evidence.split('|');
    return { evidenceKind, evidenceId, evidenceRevision: Number(revision), assignmentId, positionId, post: d.post, validFrom: d.validFrom, validTo: d.validTo,
        holdsCertificateForPostImmediatelyBelow: d.below, forceMajeureDeclared: d.forceMajeure };
}
type SafeManningValues = { authority: string; decision: string; rationale: string; acks: Record<string, string>; dispensations: Record<string, DispensationDraft> };
type SafeManningSetters = { setAuthority: (v: string) => void; setDecision: (v: string) => void; setRationale: (v: string) => void; setAcks: (v: Record<string, string>) => void; setDispensations: (v: Record<string, DispensationDraft>) => void };
type SafeManningView = Awaited<ReturnType<typeof api.evaluate>>;
// DESIGN-07: the human Safe Manning decision on the shared form layout. No decision is preselected; accepting a review-required or not-eligible
// evaluation needs one acknowledgement per reason and one Administration dispensation per member (the server re-checks all of it).
function SafeManningDecisionForm({ t, v, applied, busy, who, post, values, set, onSubmit, baseline }: { baseline: { value: string | null; set: (value: string) => void }; t: Copy; v: SafeManningView; applied: { from: string; to: string }; busy: boolean
    who: (id: string) => string; post: (id: string | null | undefined) => string; values: SafeManningValues; set: SafeManningSetters; onSubmit: () => Promise<boolean> }) {
    const { authority, decision, rationale, acks, dispensations } = values, { setAuthority, setDecision, setRationale, setAcks, setDispensations } = set;
    const accepting = decision === 'MANNING_ACCEPTED' && v.evaluation.state !== 'ELIGIBLE' && v.evaluation.state !== 'ATTENTION';
    const reasons = accepting ? v.reviewReasonCodes ?? [] : [], members = accepting && v.evaluation.state === 'NOT_ELIGIBLE' ? v.dispensationMembers ?? [] : [];
    const draftOf = (id: string) => dispensations[id] ?? emptyDispensation(applied);
    const form = useDecisionForm(values, [!authority && openField('sm-authority', t.authority), !decision && openField('sm-decision', t.decision), !rationale.trim() && openField('sm-rationale', t.rationale),
        ...reasons.map(code => !(acks[code] ?? '').trim() && openField(`sm-ack-${code}`, `${t.acknowledgeTitle}: ${code}`)),
        ...members.flatMap(m => { const d = draftOf(m.assignmentId), at = `sm-disp-${m.assignmentId}`, name = who(m.assignmentId);
            return [!d.evidence && openField(at + '-evidence', `${t.dispensationEvidence} · ${name}`), !d.post && openField(at + '-post', `${t.post} · ${name}`),
                !d.validFrom && openField(at + '-from', `${t.from} · ${name}`), !d.validTo && openField(at + '-to', `${t.to} · ${name}`)]; })], baseline);
    return <DecisionForm label={t.decision} title={t.decision} form={form} onSubmit={() => { if (!busy) void onSubmit().then(ok => { if (ok) form.settle(); }); }}
        intro={<ul className="crew-compliance-rules" aria-label={t.rulesTitle}><li>{t.ruleMsmd}</li><li>{t.ruleDispensation}</li><li>{t.ruleCommand}</li></ul>}
        submit={<Button type="submit" disabled={busy}>{t.decision}</Button>}>
        <EnterpriseField required label={t.authority} htmlFor="sm-authority"><select {...form.input('sm-authority')} value={authority} onChange={e => setAuthority(e.target.value)}><option value="">—</option>{v.authorities.map(a => <option key={a.id} value={a.id}>{a.duty}</option>)}</select>{form.error('sm-authority')}</EnterpriseField>
        <EnterpriseField required label={t.decision} htmlFor="sm-decision"><select {...form.input('sm-decision')} value={decision} onChange={e => setDecision(e.target.value)}><option value="">—</option>{v.decisions.map(d => <option key={d} value={d}>{label(t, 'dec_', d)}</option>)}</select>{form.error('sm-decision')}</EnterpriseField>
        <EnterpriseField size="full" required label={t.rationale} htmlFor="sm-rationale"><textarea {...form.input('sm-rationale')} maxLength={2000} value={rationale} onChange={e => setRationale(e.target.value)}/>{form.error('sm-rationale')}</EnterpriseField>
        {reasons.length > 0 && <fieldset><legend>{t.acknowledgeTitle}</legend><p>{t.acknowledgeNote}</p>{reasons.map(code => <label key={code}><SystemValue value={code}/>
            <textarea {...form.input(`sm-ack-${code}`)} required maxLength={500} aria-label={`${t.acknowledgeTitle}: ${code}`} value={acks[code] ?? ''} onChange={e => setAcks({ ...acks, [code]: e.target.value })}/>{form.error(`sm-ack-${code}`)}</label>)}</fieldset>}
        {decision === 'MANNING_ACCEPTED' && v.evaluation.state === 'NOT_ELIGIBLE' && <fieldset><legend>{t.dispensationTitle}</legend><p>{t.dispensationNote}</p>
            {(v.evidenceOptions ?? []).length === 0 && <p role="alert">{t.noDispensationEvidence}</p>}
            {members.map(m => { const d = draftOf(m.assignmentId), at = `sm-disp-${m.assignmentId}`; const change = (patch: Partial<DispensationDraft>) => setDispensations({ ...dispensations, [m.assignmentId]: { ...d, ...patch } });
                return <div key={m.assignmentId} className="crew-compliance-dispensation"><p><bdi>{who(m.assignmentId)}</bdi> · {post(m.positionId)}</p>
                    <label>{t.dispensationEvidence}<RequiredMark/><select {...form.input(at + '-evidence')} required value={d.evidence} onChange={e => change({ evidence: e.target.value })}><option value="">—</option>
                        {(v.evidenceOptions ?? []).map(o => <option key={`${o.kind}|${o.id}|${o.revision}`} value={`${o.kind}|${o.id}|${o.revision}`}>{o.label}</option>)}</select>{form.error(at + '-evidence')}</label>
                    <label>{t.post}<RequiredMark/><select {...form.input(at + '-post')} required value={d.post} onChange={e => change({ post: e.target.value })}><option value="">—</option>{(v.posts ?? []).map(x => <option key={x} value={x}>{label(t, 'post_', x)}</option>)}</select>{form.error(at + '-post')}</label>
                    <label>{t.from}<RequiredMark/><input {...form.input(at + '-from')} type="date" required value={d.validFrom} onChange={e => change({ validFrom: e.target.value })}/>{form.error(at + '-from')}</label>
                    <label>{t.to}<RequiredMark/><input {...form.input(at + '-to')} type="date" required value={d.validTo} onChange={e => change({ validTo: e.target.value })}/>{form.error(at + '-to')}</label>
                    <label><input type="checkbox" checked={d.below} onChange={e => change({ below: e.target.checked })}/>{t.holdsBelow}</label>
                    <label><input type="checkbox" checked={d.forceMajeure} onChange={e => change({ forceMajeure: e.target.checked })}/>{t.forceMajeure}</label></div>; })}</fieldset>}
    </DecisionForm>;
}
function SafeManning({ t, vessel }: { t: Copy; vessel: string }) {
    const [from, setFrom] = useState(today()), [to, setTo] = useState(today()), [applied, setApplied] = useState({ from: today(), to: today() });
    const view = useLoad(signal => api.evaluate(vessel, applied.from, applied.to, signal), `${vessel}/${applied.from}/${applied.to}`);
    const command = useCommand(() => view.reload());
    const [authority, setAuthority] = useState(''), [decision, setDecision] = useState(''), [rationale, setRationale] = useState('');
    // SOLAS V/14, A.1047(27), STCW Art. VIII: per-reason acknowledgements and Administration dispensations.
    const [acks, setAcks] = useState<Record<string, string>>({});
    const [dispensations, setDispensations] = useState<Record<string, DispensationDraft>>({});
    // The decision form remounts on Evaluate and reloads; the unsaved baseline lives here so leaving still asks (QA PR #80 L4).
    const [baselineValue, setBaseline] = useState<string | null>(null), baseline = { value: baselineValue, set: setBaseline };
    return <>
        <form className="crew-compliance-window" onSubmit={e => { e.preventDefault(); setApplied({ from, to }); }}>
            <label>{t.from}<input type="date" required value={from} onChange={e => setFrom(e.target.value)}/></label>
            <label>{t.to}<input type="date" required value={to} min={from} onChange={e => setTo(e.target.value)}/></label>
            <Button type="submit" variant="outline">{t.evaluate}</Button>
        </form>
        <p role="note">{t.decisionNote}</p>
        <Loading t={t} view={view}>{v => { const post = (id: string | null | undefined) => { const p = v.positions?.find(x => x.id === id); return p ? [p.code, p.rank].filter(Boolean).join(' · ') : id ? id.slice(0, 8) : t.unknown; };
            const who = (id: string) => { const m = v.members?.find(x => x.assignmentId === id); return m ? memberText(t, m) : id.slice(0, 8); };
            return <>
            <p><Badge tone={eligibilityTone(v.evaluation.state)}>{label(t, 'state_', v.evaluation.state)}</Badge> {t.msmd}: <SystemValue value={v.evaluation.msmdState}/></p>
            {v.msmd && <Facts items={[[t.msmdNo, v.msmd.documentReference ?? t.notRecorded], [t.issuer, v.msmd.issuerReference ?? t.notRecorded], [t.watchPattern, v.msmd.watchPattern ?? t.notRecorded],
                [t.f_effectiveFrom, <DateTimeText value={v.msmd.validFrom} day empty={t.notRecorded}/>], [t.f_effectiveTo, <DateTimeText value={v.msmd.validUntil} day empty={t.notRecorded}/>], [t.revisionNo, v.msmd.revision]]}/>}
            <Reasons t={t} result={v.evaluation}/>
            {v.evaluation.roles.length > 0 && <div className="form-table"><table className="crew-compliance-table"><caption>{t.roles}</caption><thead><tr><th>{t.colPosition}</th><th>{t.required}</th><th>{t.qualified}</th><th>{t.unknownCount}</th><th>{t.status}</th></tr></thead>
                <tbody>{v.evaluation.roles.map(r => <tr key={r.positionId}><td><bdi>{post(r.positionId)}</bdi></td><td>{r.required}</td><td>{r.qualified}</td><td>{r.unknown}</td><td>{r.state}</td></tr>)}</tbody></table></div>}
            {v.evaluation.members.length === 0 ? <p>{t.empty}</p> : <div className="form-table"><table className="crew-compliance-table"><caption>{t.members}</caption><thead><tr><th>{t.crewMember}</th><th>{t.colPosition}</th><th>{t.status}</th><th>{t.colReasons}</th></tr></thead>
                <tbody>{v.evaluation.members.map(m => <tr key={m.assignmentId}><td><a href={`/app/crew-roster/${vessel}/crew-profile/${m.assignmentId}`}><bdi>{who(m.assignmentId)}</bdi></a></td><td>{post(m.positionId)}</td>
                    <td><Badge tone={eligibilityTone(m.state)}>{label(t, 'state_', m.state)}</Badge></td><td><ul>{m.reasons.map((r, i) => <li key={i}>{label(t, 'dim_', r.dimension)}: <ReasonText t={t} code={r.code}/></li>)}</ul></td></tr>)}</tbody></table></div>}
            {v.latestDecision && <p role="status">{t.latestDecision}: {label(t, 'dec_', v.latestDecision.decision)} · {v.latestDecision.duty} · {v.latestDecision.savedAt.slice(0, 10)} · {label(t, 'state_', v.latestDecision.evaluationState)}</p>}
            {v.canDecide ? <SafeManningDecisionForm t={t} v={v} applied={applied} busy={command.busy} who={who} post={post} values={{ authority, decision, rationale, acks, dispensations }} baseline={baseline}
                set={{ setAuthority, setDecision, setRationale, setAcks, setDispensations }} onSubmit={() => { const accepting = decision === 'MANNING_ACCEPTED' && v.evaluation.state !== 'ELIGIBLE' && v.evaluation.state !== 'ATTENTION';
                return command.run({ from: applied.from, to: applied.to, evaluationHash: v.evaluation.hash, expectedSequence: v.sequence, authorityId: authority, decision, rationale,
                    acknowledgements: accepting ? (v.reviewReasonCodes ?? []).map(code => ({ reasonCode: code, statement: acks[code] ?? '' })) : null,
                    dispensations: accepting && v.evaluation.state === 'NOT_ELIGIBLE' ? (v.dispensationMembers ?? []).map(m => toDispensation(m.assignmentId, m.positionId ?? '', dispensations[m.assignmentId] ?? emptyDispensation(applied))) : null },
                    (body, csrf, key, signal) => api.recordDecision(vessel, body, csrf, key, signal)); }}/> : <p role="status">{t.noAuthority}</p>}
            <CommandStatus t={t} command={command}/>
        </>; }}</Loading>
    </>;
}

// ---- DEV-049 per-assignment competence gaps (crew profile panel) ----
type RecordDraft = { id: string; expectedVersion: number | null; requirementId: string; kind: string; completedOn: string; validUntil: string; reference: string; evidence: string } & Record<keyof RecordTexts, string>;
const recordDraft = (requirementId: string, kind: string, r: CompetenceRecord | null): RecordDraft => ({ id: r?.id ?? crypto.randomUUID(), expectedVersion: r ? Number(r.version) : null, requirementId, kind, completedOn: r?.completedOn ?? '', validUntil: r?.validUntil ?? '',
    reference: r?.reference ?? '', evidence: r?.evidence ? linkKey(r.evidence) : '', ...Object.fromEntries(recordTexts.map(k => [k, r?.[k] ?? ''])) as Record<keyof RecordTexts, string> });
const linkKey = (x: EvidenceLink) => `${x.kind}|${x.id}|${x.revision}`;
function readLink(value: string): EvidenceLink | undefined { const [kind, id, revision] = value.split('|'); return id ? { kind: kind as EvidenceLink['kind'], id, revision: Number(revision) } : undefined; }
function CompetenceRecordForm({ t, view, draft, busy, onChange, onSave, onCancel }: { t: Copy; view: CompetenceView; draft: RecordDraft; busy: boolean; onChange: (patch: Partial<RecordDraft>) => void; onSave: () => void; onCancel: () => void }) {
    const wrongOrder = fieldErrorText({ x: ['end_before_start'] }, 'x') ?? '', order = !draft.completedOn || !draft.validUntil || draft.completedOn <= draft.validUntil, stored = view.records.find(r => r.id === draft.id);
    const check = useFormAttempt(order ? [] : [{ fieldId: 'competence-validUntil', label: t.validUntil, message: wrongOrder }]);
    // DESIGN-07: the shared frame; changes of the open record ask before they are left.
    const [first] = useState(() => JSON.stringify(draft)), guard = useLeaveGuard(JSON.stringify(draft) !== first), title = draft.expectedVersion === null ? t.recordAdd : t.edit;
    return <RecordForm columns label={title} title={title} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" aria-label={title} noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) onSave(); }}>{guard}
        <p>{label(t, 'kind_', draft.kind)} · <bdi>{view.requirements.find(r => r.id === draft.requirementId)?.reference ?? t.unknown}</bdi></p>
        <div className="form-grid"><label>{t.completedOn}<input type="date" value={draft.completedOn} max={today()} onChange={e => onChange({ completedOn: e.target.value })}/></label>
        <label>{t.validUntil}<input id="competence-validUntil" type="date" value={draft.validUntil} {...invalidProps(order ? null : wrongOrder, 'competence-validUntil-error')} onChange={e => onChange({ validUntil: e.target.value })}/><FieldError id="competence-validUntil-error" message={order ? null : wrongOrder}/></label>
        <label>{t.reference}<input maxLength={200} value={draft.reference} onChange={e => onChange({ reference: e.target.value })}/></label>
        <label>{t.f_currentLevel}<input maxLength={100} value={draft.currentLevel} onChange={e => onChange({ currentLevel: e.target.value })}/></label>
        <label>{t.f_assessmentMethod}<select value={draft.assessmentMethod} onChange={e => onChange({ assessmentMethod: e.target.value })}><option value="">—</option>{evidenceTypes.map(x => <option key={x} value={x}>{label(t, 'e_', x)}</option>)}</select></label>
        <label>{t.f_evidence}<select value={draft.evidence} onChange={e => onChange({ evidence: e.target.value })}><option value="">—</option>
            {draft.evidence && !view.evidenceOptions.some(o => linkKey(o) === draft.evidence) && <option value={draft.evidence}>{stored?.evidenceLabel ?? t.hidden}</option>}
            {view.evidenceOptions.map(o => <option key={linkKey(o)} value={linkKey(o)}>{o.label}</option>)}</select></label>
        {view.evidenceOptions.length === 0 && <small>{t.noDispensationEvidence}</small>}
        {(['objectiveEvidence', 'developmentAction', 'notes'] as const).map(k => <label key={k}>{label(t, 'f_', k)}<textarea maxLength={k === 'objectiveEvidence' ? 4000 : 2000} value={draft[k]} onChange={e => onChange({ [k]: e.target.value })}/></label>)}</div>
        <RecordFormActions sticky label={`${title}: ${patternText('panel.actions')}`} problems={check.shown} start={<Button variant="outline" type="button" onClick={onCancel}>{patternText('confirm.cancel')}</Button>}
            submit={<Button type="submit" disabled={busy}>{t.save}</Button>}/></form></RecordForm>;
}
type Signing = { id: string; revision: number; sequence: number; authorityId: string; outcome: string; rationale: string };
// DESIGN-07: the assessor's sign-off on the shared form layout. The outcome is chosen by the assessor (no default).
function SignOffForm({ t, v, signing, busy, onChange, onCancel, onSave }: { t: Copy; v: CompetenceView; signing: Signing; busy: boolean; onChange: (s: Signing) => void; onCancel: () => void; onSave: () => void }) {
    const form = useDecisionForm(signing, [!signing.authorityId && openField('cc-sign-authority', t.authority), !signing.outcome && openField('cc-sign-outcome', t.outcome),
        !signing.rationale.trim() && openField('cc-sign-rationale', t.rationale)]);
    return <DecisionForm label={t.signOff} title={t.signOff} form={form} onSubmit={() => { if (!busy) onSave(); }}
        start={<Button variant="outline" type="button" onClick={onCancel}>{patternText('confirm.cancel')}</Button>} submit={<Button type="submit" disabled={busy}>{t.signOff}</Button>}>
        <EnterpriseField required label={t.authority} htmlFor="cc-sign-authority"><select {...form.input('cc-sign-authority')} value={signing.authorityId} onChange={e => onChange({ ...signing, authorityId: e.target.value })}>{v.authorities.map(a => <option key={a.id} value={a.id}>{a.duty}</option>)}</select>{form.error('cc-sign-authority')}</EnterpriseField>
        <EnterpriseField size="short" required label={t.outcome} htmlFor="cc-sign-outcome"><select {...form.input('cc-sign-outcome')} value={signing.outcome} onChange={e => onChange({ ...signing, outcome: e.target.value })}><option value="">—</option><option value="CONFIRMED">{t.r_signed}</option><option value="NOT_CONFIRMED">{t.r_signOffNo}</option></select>{form.error('cc-sign-outcome')}</EnterpriseField>
        <EnterpriseField size="full" required label={t.rationale} htmlFor="cc-sign-rationale"><textarea {...form.input('cc-sign-rationale')} maxLength={2000} value={signing.rationale} onChange={e => onChange({ ...signing, rationale: e.target.value })}/>{form.error('cc-sign-rationale')}</EnterpriseField>
    </DecisionForm>;
}
export function CrewCompetencePanel({ vessel, assignment, language }: { vessel: string; assignment: string; language: AppLocale }) {
    const t = copyOf(language);
    const view = useLoad(signal => api.competence(vessel, assignment, today(), today(), signal), `${vessel}/${assignment}`);
    const command = useCommand(() => view.reload());
    const [record, setRecord] = useState<RecordDraft | null>(null);
    const [signing, setSigning] = useState<Signing | null>(null);
    return <section className="crew-compliance-panel" aria-label={t.competenceTitle}><h2>{t.competenceTitle}</h2><AboutNote><p>{t.trainingNote}</p></AboutNote>
        <Loading t={t} view={view}>{v => <>
            <p><Badge tone={eligibilityTone(v.evaluation.state)}>{label(t, 'state_', v.evaluation.state)}</Badge></p>
            <Reasons t={t} result={v.evaluation}/>
            {v.evaluation.gaps.length > 0 && <div className="form-table"><table className="crew-compliance-table"><caption>{t.gaps}</caption><tbody>{v.evaluation.gaps.map(g => <tr key={g.requirementId}>
                <td>{label(t, 'type_', g.type)}</td><td><bdi>{v.requirements.find(r => r.id === g.requirementId)?.reference ?? t.unknown}</bdi></td><td>{g.mandatory ? t.mandatory : t.optional}</td><td>{label(t, 'g_', g.state)}</td><td><ReasonText t={t} code={g.reason}/></td>
                <td>{v.canWrite && !['CERTIFICATE', 'ENDORSEMENT', 'MEDICAL'].includes(g.type) && <Button variant="outline" disabled={!!record} onClick={() =>
                    setRecord(recordDraft(g.requirementId, g.type === 'TRAINING' ? 'TRAINING_COMPLETION' : g.type === 'FAMILIARIZATION' ? 'FAMILIARIZATION' : 'COMPETENCE_ASSESSMENT', null))}>{t.recordAdd}</Button>}</td></tr>)}</tbody></table></div>}
            {record && <CompetenceRecordForm key={record.id} t={t} view={v} draft={record} busy={command.busy} onChange={patch => setRecord({ ...record, ...patch })} onCancel={() => setRecord(null)} onSave={() => {
                const evidence = readLink(record.evidence);
                void command.run({ id: record.id, expectedVersion: record.expectedVersion, requirementId: record.requirementId, kind: record.kind, completedOn: record.completedOn || null, validUntil: record.validUntil || null,
                    reference: record.reference.trim() || null, ...filled(recordTexts, record), ...evidence ? { evidence } : {} }, (body, csrf, key, signal) => api.saveRecord(vessel, assignment, body, csrf, key, signal)).then(ok => { if (ok) setRecord(null); }); }}/>}
            {v.records.length > 0 && <div className="form-table"><table className="crew-compliance-table"><caption>{t.records}</caption><thead><tr><th>{t.colRequirement}</th><th>{t.completedOn}</th><th>{t.validUntil}</th><th>{t.f_currentLevel}</th><th>{t.f_assessmentMethod}</th><th>{t.f_evidence}</th><th>{t.signOff}</th><th/></tr></thead>
                <tbody>{v.records.map(r => <tr key={r.id} data-record={r.id}>
                <td>{label(t, 'kind_', r.kind)} · <bdi>{v.requirements.find(x => x.id === r.requirementId)?.reference ?? t.unknown}</bdi>{r.reference && <p>{t.reference}: <bdi>{r.reference}</bdi></p>}
                    {(['objectiveEvidence', 'developmentAction', 'notes'] as const).map(k => r[k] && <p key={k}>{label(t, 'f_', k)}: <bdi>{r[k]}</bdi></p>)}</td>
                <td><DateTimeText value={r.completedOn} language={language} empty={t.unknown}/></td><td><DateTimeText value={r.validUntil} language={language}/></td><td>{r.currentLevel ?? '—'}</td><td>{r.assessmentMethod ? label(t, 'e_', r.assessmentMethod) : '—'}</td>
                <td>{r.evidence ? r.evidenceLabel ?? t.hidden : '—'}</td>
                <td>{r.signOff ? <>{r.signOff.outcome === 'CONFIRMED' ? t.r_signed : t.r_signOffNo} · {t.assessor}: <bdi>{[r.assessorName, r.signOff.duty].filter(Boolean).join(' · ')}</bdi> · {showInstant(language, r.signOff.savedAt, t)}{!r.signOff.current && <> · {t.notCurrent}</>}</> : t.notSignedOff}</td>
                <td>{v.canWrite && <Button variant="outline" disabled={!!record} onClick={() => setRecord(recordDraft(r.requirementId, r.kind, r))}>{t.edit}</Button>}{v.canSignOff && !r.actorIsRecorder && <Button variant="outline" disabled={!!signing} onClick={() => setSigning({ id: r.id, revision: Number(r.revision), sequence: Number(r.signOff?.sequence ?? 0),
                    authorityId: v.authorities[0]?.id ?? '', outcome: '', rationale: '' })}>{t.signOff}</Button>}</td></tr>)}</tbody></table></div>}
            {signing && <SignOffForm key={signing.id} t={t} v={v} signing={signing} busy={command.busy} onChange={setSigning} onCancel={() => setSigning(null)}
                onSave={() => command.run({ recordRevision: signing.revision, expectedSequence: signing.sequence, authorityId: signing.authorityId,
                    outcome: signing.outcome, rationale: signing.rationale }, (body, csrf, key, signal) => api.signOff(vessel, assignment, signing.id, body, csrf, key, signal)).then(ok => { if (ok) setSigning(null); })}/>}
            <CommandStatus t={t} command={command}/>
        </>}</Loading>
    </section>;
}

export function CrewComplianceWorkspace({ view, vessel }: { view: CrewComplianceView; vessel: string }) {
    const [language, setLanguage] = useAppLanguage();
    const t = copyOf(language);
    const [user, setUser] = useState<Session | null>(null), [generation, setGeneration] = useState(0);
    useEffect(() => { const c = new AbortController(); readSession(c.signal).then(setUser, () => setUser(null)); return () => c.abort(); }, []);
    const title = view === 'certificates' ? t.titleCertificates : view === 'matrix' ? t.titleMatrix : t.titleManning;
    const intro = view === 'certificates' ? t.introCertificates : view === 'matrix' ? t.introMatrix : t.introManning;
    useEffect(() => { document.title = `POSEIDON · ${title}`; }, [title]);
    return <div className="product-shell enterprise-shell crew-shell">
        <EnterpriseChrome session={user} vessel={vessel} language={language} onLanguageChange={setLanguage} onNavigate={href => navigateTo(href)} title={title} mainId="crew-compliance-main"/>
        <main id="crew-compliance-main" tabIndex={-1}>
            {view !== 'certificates' && <nav className="crew-enterprise-breadcrumbs" aria-label={t.breadcrumbs}><a href={`/app/crew-roster/${vessel}`}>{t.roster}</a></nav>}
            <EnterprisePageHeader title={title} description={<>{intro}<span className="enterprise-heading-badge"><Badge tone="warning">{t.advisory}</Badge></span></>}
                actions={view === 'certificates' ? <PageActions language={language} onAll={() => navigateTo('/app/crew-certificates')} onRefresh={() => setGeneration(n => n + 1)}/> : undefined}/>
            {view === 'certificates' && <><ContextLine language={language} details={<><p>{shortNotice('declared', language)}</p><p>{intro} {t.advisory}</p></>}>{null}</ContextLine><Certificates key={generation} t={t} vessel={vessel} language={language}/></>}
            {view === 'matrix' && <Matrix t={t} vessel={vessel}/>}
            {view === 'safe-manning' && <SafeManning t={t} vessel={vessel}/>}
        </main>
    </div>;
}

// DESIGN-D5-20261206 (Matris.dc.html "Pozisyon × eğitim"): position × requirement type, with sticky headers. A cell counts the
// requirements in force that the company defined for the position; it is a definition count, never a compliance result.
function PositionMatrix({ t, items }: { t: Copy; items: readonly Requirement[] }) {
    const [language] = useAppLanguage(), k = insightsCopy[language];
    const active = items.filter(r => r.status === 'ACTIVE');
    const rows: MatrixAxis[] = [...new Map(items.map(r => [r.positionId, r.positionCode ?? t.unknown] as const)).entries()].map(([id, code]) => ({ id, label: <bdi>{code}</bdi>, name: code }));
    const columns: MatrixAxis[] = requirementTypes.map(x => ({ id: x, label: label(t, 'type_', x), name: label(t, 'type_', x) }));
    const cell = (row: MatrixAxis, column: MatrixAxis): MatrixCell => {
        const n = active.filter(r => r.positionId === row.id && r.requirementType === column.id).length;
        return n === 0 ? { state: 'none' } : { state: 'value', text: String(n) };
    };
    return <section aria-label={k.positionMatrix}><h3>{k.positionMatrix}</h3><AboutNote><p>{k.positionMatrixNote}</p></AboutNote>
        <MatrixGrid data-testid="position-matrix" caption={k.positionMatrix} corner={t.colPosition} rows={rows} columns={columns} cell={cell} legend={['none']}/></section>;
}
