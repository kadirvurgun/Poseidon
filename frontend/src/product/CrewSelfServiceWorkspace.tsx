import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { MyPayroll } from './PayrollSelfSection'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import { DefinitionFacts, DefinitionPanel, EntityGrid, RecordForm, RecordFormActions, RecordFormSection, type GridColumn, type GridCommand } from '../components/patterns'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterpriseField, EnterprisePageHeader, EnterpriseSectionHeader } from './EnterprisePatterns'
import { ListGrid, occurring } from './ListGrid'
import { crewSelfServiceApi as api, sha256Hex, type ReviewDraft, type ReviewPage, type ReviewRequest, type SelfDraft, type SelfProfile, type SelfRequest } from './crew-self-service-api'
import { openField, useFormRules } from './form-rules'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { useLeaveGuard } from './use-leave-guard'
import './record-form.css'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-06: "Profilim" shows the signed-in seafarer only the own records; "Personel self-servis incelemeleri" is where another person
// verifies an uploaded certificate draft and HR answers a correction request. A draft never counts as a certificate until it was
// verified, and a correction request never edits the record by itself. The server decides every right; this page only offers it.
// UXF-10: every list is the standard grid (search, sort, filter, pages). None of them offers a CSV export: these are the own personal records
// of one seafarer, and the review queues name other people. The forms use the shared record form, ask for what is missing on Save and
// ask before unsaved values are left.
const copy = localizedCopy('CrewSelfServiceWorkspace_tsx_copy'), more = localizedCopy('Uxf10CSelfService')
// The page words win over the UXF-10 additions; "Kalan gün" is only the header of the days column.
export type SelfCopy = typeof more['tr'] & typeof copy['tr'] & { daysColumn: string }
const words = (language: Locale): SelfCopy => ({ ...more[language], ...copy[language], daysColumn: more[language].daysLeft })
const say = (c: SelfCopy, key: string) => (c as Record<string, string>)[key] ?? key
// QA-UXF-10: a record state reads its own word; a code this page does not know reads "Unknown", never the raw code.
const stateWord = (c: SelfCopy, prefix: 'assignStatus_' | 'rotationState_' | 'restState_' | 'appraisalState_', value: string) =>
  (Object.hasOwn(c, prefix + value) ? (c as Record<string, string>)[prefix + value] : undefined) ?? c.unknownState
// An assignment is a draft or carries one of the company's own declared status names (CrewAssignmentPolicy, configured per company): the
// name is the company's word, shown as an unverified declaration; an empty one reads "Unknown".
const assignmentWord = (c: SelfCopy, value: string) => value === 'Draft' ? c.assignStatus_Draft : value.trim() ? fill(c.assignDeclared, { status: value.trim() }) : c.unknownState
// A refusal with its own code reads its own sentence (problem.codes); anything else the general text of its kind.
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [403, 409, 422].includes(e.status) && !isVersionConflict(e.status, e.code) ? businessProblemMessage(e.code) : problemText(e, fallback)
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)
const expiryTone: Record<string, BadgeTone> = { NOT_VERIFIED: 'unknown', UNKNOWN: 'unknown', EXPIRED: 'danger', CURRENT: 'success' }
const draftTone: Record<string, BadgeTone> = { DRAFT: 'warning', VERIFIED: 'success', REJECTED: 'danger', WITHDRAWN: 'neutral' }
const requestTone = (state: string): BadgeTone => state === 'DONE' ? 'success' : state === 'OPEN' ? 'info' : 'neutral'
const hours = (c: SelfCopy, seconds: number) => fill(c.hours, { hours: (seconds / 3600).toFixed(1) })
type Loaded<T> = { attempt: number; data?: T; error?: ApiError }
const asApiError = (error: unknown) => error instanceof ApiError ? error : new ApiError(0, 'network')

function useLoad<T>(load: (signal: AbortSignal) => Promise<T>): [Loaded<T> | undefined, number, () => void] {
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<Loaded<T>>()
  useEffect(() => {
    const controller = new AbortController()
    load(controller.signal).then(data => setState({ attempt, data })).catch(error => { if (!controller.signal.aborted) setState({ attempt, error: asApiError(error) }) })
    return () => controller.abort()
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the loader is a stable module function
  }, [attempt])
  return [state, attempt, () => setAttempt(n => n + 1)]
}
function Loading<T>({ c, state, attempt, retry, children }: { c: SelfCopy; state: Loaded<T> | undefined; attempt: number; retry: () => void; children: (data: T) => ReactNode }) {
  if (!state || state.attempt !== attempt) return <StateMessage kind="loading" title={c.loading}/>
  if (state.error) return state.error.status === 403 ? <StateMessage kind="denied" title={c.forbidden}/>
    : <StateMessage kind="error" title={c.loadError} actions={<Button variant="outline" onClick={retry}>{c.retry}</Button>}/>
  return <>{children(state.data as T)}</>
}
const shown = (c: SelfCopy, value: string | null) => value ?? c.notRecorded
const Value = ({ c, value }: { c: SelfCopy; value: string | null }) => value === null ? <span className="technical-note">{c.notRecorded}</span> : <>{value}</>
/** A read-only list of the own records: the standard grid without selection, commands or export. */
function OwnGrid<T>({ id, label, language, rows, columns, rowKey, rowLabel, empty }: { id: string; label: string; language: Locale; rows: readonly T[]; columns: readonly GridColumn<T>[]
  rowKey: (row: T) => string; rowLabel: (row: T) => string; empty: string }) {
  return <EntityGrid id={id} label={label} language={language} rows={rows} columns={columns} rowKey={rowKey} rowLabel={rowLabel} selection="none" emptyText={empty}/>
}

export function MyProfileWorkspace() {
  const [language] = useAppLanguage()
  const c = words(language as Locale)
  return <EntityWorkspace base="/app/my-profile" title={c.profileTitle} testId="my-profile" notFound={c.notFound}>
    {({ route, session }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.profileTitle} description={<span>{c.profileIntro}</span>}/>
      {session && <Profile c={c} language={language as Locale} csrf={session.csrfToken ?? ''}/>}
      {/* NP-14: the own monthly pay accounts, allotments and expense claims (MLC Std A2.2.2). */}
      {session && <MyPayroll session={session}/>}
    </>}
  </EntityWorkspace>
}

function Profile({ c, language, csrf }: { c: SelfCopy; language: Locale; csrf: string }) {
  const [state, attempt, reload] = useLoad(api.profile)
  return <Loading c={c} state={state} attempt={attempt} retry={reload}>{p => p.linkState !== 'LINKED'
    ? <StateMessage kind="empty" title={p.linkState === 'AMBIGUOUS' ? c.ambiguous : c.notLinked}/>
    : <ProfileBody c={c} language={language} p={p} csrf={csrf} reload={reload}/>}</Loading>
}

function ProfileBody({ c, language, p, csrf, reload }: { c: SelfCopy; language: Locale; p: SelfProfile; csrf: string; reload: () => void }) {
  const me = p.personal!
  const rows: [string, string | null][] = [[c.employeeNo, me.employeeNo], [c.nationality, me.nationality], [c.dateOfBirth, me.dateOfBirth], [c.passportExpiry, me.passportExpiry],
    [c.seamanBookExpiry, me.seamanBookExpiry], [c.medicalExpiry, me.medicalExpiry], [c.preferredLanguage, me.preferredLanguage], [c.phone, me.contactPhone], [c.email, me.email], [c.emergencyContact, me.emergencyContact]]
  type Credential = SelfProfile['credentials'][number]; type Assignment = SelfProfile['assignments'][number]; type Rotation = SelfProfile['rotation'][number]
  type Rest = SelfProfile['rest'][number]; type Appraisal = SelfProfile['appraisals'][number]
  const certificateColumns: GridColumn<Credential>[] = [
    { key: 'certificate', header: c.certificate, value: x => shown(c, x.certificateType), sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'issued', header: c.issueDate, value: x => x.issueDate, cell: x => <Value c={c} value={x.issueDate}/>, sortable: true },
    { key: 'expires', header: c.expiryDate, value: x => x.expiryDate, cell: x => <Value c={c} value={x.expiryDate}/>, sortable: true },
    { key: 'state', header: c.state, value: x => x.expiry, text: x => say(c, 'expiry_' + x.expiry), filter: occurring(p.credentials, x => x.expiry, v => say(c, 'expiry_' + v)),
      cell: x => <><Badge tone={expiryTone[x.expiry]}>{say(c, 'expiry_' + x.expiry)}</Badge>{x.expiry === 'CURRENT' && x.daysLeft !== null && <> {fill(c.daysLeft, { days: x.daysLeft })}</>}</> },
    // Days are counted only for a current certificate; any other state has none (never shown as 0).
    { key: 'days', header: c.daysColumn, value: x => x.expiry === 'CURRENT' ? x.daysLeft : null, sortable: true, align: 'end', searchable: false },
  ]
  const assignmentColumns: GridColumn<Assignment>[] = [
    { key: 'vessel', header: c.vessel, value: a => `${a.vesselCode} · ${a.vesselName}`, sortable: true, keep: true },
    { key: 'rank', header: c.rank, value: a => a.rank ?? a.positionCode ?? c.notRecorded, sortable: true },
    { key: 'from', header: c.period, value: a => a.from, cell: a => `${a.from ?? '?'} – ${a.to ?? '…'}`, sortable: true },
    { key: 'status', header: c.state, value: a => a.status, text: a => assignmentWord(c, a.status), cell: a => assignmentWord(c, a.status),
      filter: occurring(p.assignments, a => a.status, v => assignmentWord(c, v)) },
  ]
  const rotationColumns: GridColumn<Rotation>[] = [
    { key: 'vessel', header: c.vessel, value: r => r.vesselCode, sortable: true, keep: true },
    { key: 'relief', header: c.plannedRelief, value: r => r.plannedReliefOn, cell: r => shown(c, r.plannedReliefOn), sortable: true },
    { key: 'proposed', header: c.proposed, value: r => r.proposedFrom, cell: r => `${r.proposedFrom ?? '?'} – ${r.proposedTo ?? '?'}`, sortable: true },
    { key: 'state', header: c.state, value: r => r.state, text: r => stateWord(c, 'rotationState_', r.state), cell: r => stateWord(c, 'rotationState_', r.state),
      filter: occurring(p.rotation, r => r.state, v => stateWord(c, 'rotationState_', v)) },
  ]
  const restColumns: GridColumn<Rest>[] = [
    { key: 'vessel', header: c.vessel, value: r => r.vesselCode, sortable: true, keep: true },
    { key: 'period', header: c.period, value: r => r.coverageStart, cell: r => <><DateTimeText value={r.coverageStart}/> – <DateTimeText value={r.coverageEnd}/></>, sortable: true, searchable: false },
    { key: 'work', header: c.work, value: r => r.workSeconds, cell: r => hours(c, r.workSeconds), text: r => hours(c, r.workSeconds), sortable: true, align: 'end' },
    { key: 'rest', header: c.restHours, value: r => r.restSeconds, cell: r => hours(c, r.restSeconds), text: r => hours(c, r.restSeconds), sortable: true, align: 'end' },
    { key: 'unknown', header: c.unknownHours, value: r => r.unknownSeconds, text: r => hours(c, r.unknownSeconds), sortable: true, align: 'end',
      cell: r => r.unknownSeconds > 0 ? <Badge tone="unknown">{hours(c, r.unknownSeconds)}</Badge> : hours(c, 0) },
    { key: 'state', header: c.state, value: r => r.state, text: r => stateWord(c, 'restState_', r.state), cell: r => stateWord(c, 'restState_', r.state),
      filter: occurring(p.rest, r => r.state, v => stateWord(c, 'restState_', v)) },
  ]
  const appraisalColumns: GridColumn<Appraisal>[] = [
    { key: 'period', header: c.period, value: a => a.periodFrom, cell: a => `${a.periodFrom} – ${a.periodTo}`, sortable: true, keep: true },
    { key: 'state', header: c.state, value: a => a.state, text: a => stateWord(c, 'appraisalState_', a.state), cell: a => stateWord(c, 'appraisalState_', a.state),
      filter: occurring(p.appraisals, a => a.state, v => stateWord(c, 'appraisalState_', v)) },
  ]
  return <div className="self-service" data-testid="my-profile-body">
    <section className="technical-panel" aria-labelledby="self-personal">
      <EnterpriseSectionHeader headingId="self-personal" title={c.personal}/>
      <p data-testid="self-name"><strong>{me.nameState === 'Visible' ? me.fullName : me.nameState === 'NotRecorded' ? c.notRecorded : c.restricted}</strong></p>
      {me.detailState !== 'Visible' ? <p className="technical-note">{me.detailState === 'NotRecorded' ? c.notRecorded : c.restricted}</p>
        : <dl className="self-service__facts">{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd><Value c={c} value={value}/></dd></div>)}</dl>}
    </section>

    <section className="technical-panel" aria-labelledby="self-certificates">
      <EnterpriseSectionHeader headingId="self-certificates" title={c.certificates}/>
      <OwnGrid id="self-certificates-grid" label={c.certificates} language={language} rows={p.credentials} columns={certificateColumns} rowKey={x => x.id} rowLabel={x => shown(c, x.certificateType)} empty={c.noCertificates}/>
    </section>

    <Drafts c={c} language={language} p={p} csrf={csrf} reload={reload}/>
    <Corrections c={c} language={language} p={p} csrf={csrf} reload={reload}/>

    <section className="technical-panel" aria-labelledby="self-assignments">
      <EnterpriseSectionHeader headingId="self-assignments" title={c.assignments}/>
      <OwnGrid id="self-assignments-grid" label={c.assignments} language={language} rows={p.assignments} columns={assignmentColumns} rowKey={a => a.id} rowLabel={a => a.vesselCode} empty={c.noAssignments}/>
      <h3>{c.rotation}</h3>
      <OwnGrid id="self-rotation-grid" label={c.rotation} language={language} rows={p.rotation} columns={rotationColumns} rowKey={r => r.id} rowLabel={r => r.vesselCode} empty={c.noRotation}/>
    </section>

    <section className="technical-panel" aria-labelledby="self-rest">
      <EnterpriseSectionHeader headingId="self-rest" title={c.rest}/>
      <OwnGrid id="self-rest-grid" label={c.rest} language={language} rows={p.rest} columns={restColumns} rowKey={r => r.id} rowLabel={r => r.vesselCode} empty={c.noRest}/>
    </section>

    <section className="technical-panel" aria-labelledby="self-appraisals">
      <EnterpriseSectionHeader headingId="self-appraisals" title={c.appraisals}/>
      <OwnGrid id="self-appraisals-grid" label={c.appraisals} language={language} rows={p.appraisals} columns={appraisalColumns} rowKey={a => a.id} rowLabel={a => a.periodFrom} empty={c.noAppraisals}/>
      {p.appraisals.length > 0 && <p><a href="/app/crew-appraisals">{c.openAppraisals}</a></p>}
    </section>
  </div>
}

type DraftPanel = { kind: 'new' } | { kind: 'view'; id: string } | { kind: 'upload'; id: string }
function Drafts({ c, language, p, csrf, reload }: { c: SelfCopy; language: Locale; p: SelfProfile; csrf: string; reload: () => void }) {
  const [panel, setPanel] = useState<DraftPanel | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const withdraw = async (d: SelfDraft) => {
    setBusy(true); setError(null)
    try { await api.sendDraft(api.withdraw(d), csrf, new AbortController().signal); setPanel(null); reload() } catch (e) { setError(refusal(e, c.saveError)) } finally { setBusy(false) }
  }
  const open = panel && panel.kind !== 'new' ? p.drafts.find(d => d.id === panel.id) ?? null : null
  const columns: GridColumn<SelfDraft>[] = [
    { key: 'type', header: c.certificateType, value: d => d.certificateType, cell: d => <>{d.certificateType}{d.certificateNumber && <> · {d.certificateNumber}</>}</>, text: d => [d.certificateType, d.certificateNumber].filter(Boolean).join(' · '), sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'expires', header: c.expiryDate, value: d => d.expiryDate, cell: d => <Value c={c} value={d.expiryDate}/>, sortable: true },
    { key: 'state', header: c.state, value: d => d.state, text: d => say(c, 'draftState_' + d.state), cell: d => <Badge tone={draftTone[d.state]}>{say(c, 'draftState_' + d.state)}</Badge>, filter: occurring(p.drafts, d => d.state, v => say(c, 'draftState_' + v)) },
    { key: 'file', header: c.file, value: d => d.fileState, text: d => say(c, 'file_' + d.fileState), cell: d => say(c, 'file_' + d.fileState) },
    { key: 'reason', header: c.reviewReason, value: d => d.reviewReason ?? '', cell: d => d.reviewReason ?? '' },
  ]
  const commands: GridCommand<SelfDraft>[] = [
    { key: 'upload', kind: 'custom', selection: 'one', label: c.uploadFile, hidden: d => !d.canUpload, disabledReason: () => busy ? c.uploading : null, run: ([d]) => { setError(null); setPanel({ kind: 'upload', id: d.id }) } },
    { key: 'withdraw', kind: 'custom', selection: 'one', label: c.withdraw, hidden: d => !d.canWithdraw, disabledReason: () => busy ? c.uploading : null, run: ([d]) => withdraw(d) },
  ]
  const close = () => setPanel(null)
  return <section className="technical-panel" aria-labelledby="self-drafts">
    <EnterpriseSectionHeader headingId="self-drafts" title={c.drafts}/><AboutNote><p>{c.draftHint}</p></AboutNote>
    {!p.canUploadFiles && <p className="technical-note">{c.uploadsClosed}</p>}
    {error && <p role="alert">{error}</p>}
    <ListGrid id="self-drafts-grid" label={c.drafts} language={language} rows={p.drafts} columns={columns} rowKey={d => d.id} rowLabel={d => d.certificateType} emptyText={c.noDrafts}
      activeKey={open?.id ?? null} onOpen={d => setPanel({ kind: 'view', id: d.id })} commands={commands}
      create={p.canUploadFiles && { label: c.newDraft, blocked: busy ? c.uploading : null, run: () => { setError(null); setPanel({ kind: 'new' }) } }}
      panel={panel?.kind === 'new' ? <DefinitionPanel title={c.newDraft} stage="draft" onClose={close} language={language} testId="self-draft-new">
          <DraftForm c={c} language={language} p={p} csrf={csrf} onCancel={close} onSaved={() => { close(); reload() }}/></DefinitionPanel>
        : open ? <DefinitionPanel title={open.certificateType} code={open.certificateNumber ?? undefined} onClose={close} language={language} testId="self-draft-view">
          <DefinitionFacts items={[{ key: 'state', label: c.state, value: <Badge tone={draftTone[open.state]}>{say(c, 'draftState_' + open.state)}</Badge> },
            { key: 'issuer', label: c.issuer, value: shown(c, open.issuer) }, { key: 'issued', label: c.issueDate, value: shown(c, open.issueDate) }, { key: 'expires', label: c.expiryDate, value: shown(c, open.expiryDate) },
            { key: 'file', label: c.file, value: say(c, 'file_' + open.fileState) }, { key: 'reason', label: c.reviewReason, value: open.reviewReason ?? c.notRecorded }]}/>
          {panel?.kind === 'upload' && open.canUpload && <UploadForm key={open.id} c={c} language={language} p={p} d={open} csrf={csrf} onCancel={() => setPanel({ kind: 'view', id: open.id })} onSaved={() => { close(); reload() }}/>}
          {panel?.kind === 'view' && open.canUpload && <Button variant="outline" onClick={() => setPanel({ kind: 'upload', id: open.id })}>{c.uploadFile}</Button>}
        </DefinitionPanel> : null}/>
  </section>
}

function DraftForm({ c, language, p, csrf, onCancel, onSaved }: { c: SelfCopy; language: Locale; p: SelfProfile; csrf: string; onCancel: () => void; onSaved: () => void }) {
  const blank = { certificateType: '', certificateNumber: '', issuer: '', issueDate: '', expiryDate: '' }
  const [v, setV] = useState(blank)
  const [file, setFile] = useState<File | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const set = (k: keyof typeof v) => (e: { target: { value: string } }) => setV(x => ({ ...x, [k]: e.target.value }))
  const orNull = (s: string) => s.trim() === '' ? null : s.trim()
  const tooBig = file !== null && file.size > p.maxBytes
  const dirty = !busy && (file !== null || JSON.stringify(v) !== JSON.stringify(blank)), guard = useLeaveGuard(dirty)
  const rules = useFormRules([v.certificateType.trim() === '' && openField('draft-type', c.certificateType, 'required', language),
    !file && openField('draft-file', c.file, 'required', language), tooBig && { fieldId: 'draft-file', label: c.file, message: c.fileTooBig }], language)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!rules.pass() || !file) return
    setBusy(true); setError(null)
    try {
      const signal = new AbortController().signal
      const draft = await api.sendDraft(api.createDraft({ certificateType: v.certificateType.trim(), certificateNumber: orNull(v.certificateNumber), issuer: orNull(v.issuer), issueDate: orNull(v.issueDate), expiryDate: orNull(v.expiryDate) },
        { mime: file.type, length: file.size, checksum: await sha256Hex(file) }), csrf, signal)
      await api.upload(draft, file, csrf, signal)
      onSaved()
    } catch (err) { setError(refusal(err, c.saveError)) } finally { setBusy(false) }
  }
  return <RecordForm label={c.newDraft} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
    <form className="form-sheet" aria-label={c.newDraft} onSubmit={e => void submit(e)} noValidate>{guard}
      <RecordFormSection title={c.certificateType} columns>
        <EnterpriseField label={c.certificateType} htmlFor="draft-type" required><input id="draft-type" maxLength={120} value={v.certificateType} onChange={set('certificateType')} {...rules.field('draft-type')}/>{rules.error('draft-type')}</EnterpriseField>
        <EnterpriseField label={c.certificateNumber} htmlFor="draft-number"><input id="draft-number" maxLength={64} value={v.certificateNumber} onChange={set('certificateNumber')}/></EnterpriseField>
        <EnterpriseField label={c.issuer} htmlFor="draft-issuer"><input id="draft-issuer" maxLength={200} value={v.issuer} onChange={set('issuer')}/></EnterpriseField>
        <EnterpriseField label={c.issueDate} htmlFor="draft-issued" size="short"><input id="draft-issued" type="date" value={v.issueDate} onChange={set('issueDate')}/></EnterpriseField>
        <EnterpriseField label={c.expiryDate} htmlFor="draft-expires" size="short"><input id="draft-expires" type="date" value={v.expiryDate} onChange={set('expiryDate')}/></EnterpriseField>
        <EnterpriseField label={c.file} htmlFor="draft-file" required><input id="draft-file" type="file" accept={p.allowedTypes.join(',')} onChange={e => setFile(e.target.files?.[0] ?? null)} {...rules.field('draft-file', 'draft-file-hint')}/>
          <p id="draft-file-hint" className="technical-note">{fill(c.fileHint, { size: Math.floor(p.maxBytes / (1024 * 1024)) })}</p>{rules.error('draft-file')}</EnterpriseField>
      </RecordFormSection>
      {error && <p role="alert">{error}</p>}
      <RecordFormActions label={c.newDraft} language={language} problems={rules.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{c.cancel}</Button>}
        submit={<Button type="submit" disabled={busy}>{busy ? c.uploading : c.save}</Button>}/>
    </form>
  </RecordForm>
}

/** A new file for an own draft that the server still takes one for (canUpload). */
function UploadForm({ c, language, p, d, csrf, onCancel, onSaved }: { c: SelfCopy; language: Locale; p: SelfProfile; d: SelfDraft; csrf: string; onCancel: () => void; onSaved: () => void }) {
  const [file, setFile] = useState<File | null>(null), [busy, setBusy] = useState(false), [error, setError] = useState<string | null>(null)
  const tooBig = file !== null && file.size > p.maxBytes, guard = useLeaveGuard(file !== null && !busy), id = `upload-${d.id}`
  const rules = useFormRules([!file && openField(id, c.file, 'required', language), tooBig && { fieldId: id, label: c.file, message: c.fileTooBig }], language)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!rules.pass() || !file) return
    setBusy(true); setError(null)
    try { await api.upload(d, file, csrf, new AbortController().signal); onSaved() } catch (err) { setError(refusal(err, c.saveError)) } finally { setBusy(false) }
  }
  return <RecordForm label={c.uploadFile} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
    <form className="form-sheet" aria-label={c.uploadFile} onSubmit={e => void submit(e)} noValidate>{guard}
      <RecordFormSection title={c.uploadFile} columns>
        <EnterpriseField label={c.file} htmlFor={id} required><input id={id} type="file" accept={p.allowedTypes.join(',')} onChange={e => setFile(e.target.files?.[0] ?? null)} {...rules.field(id)}/>{rules.error(id)}</EnterpriseField>
      </RecordFormSection>
      {error && <p role="alert">{error}</p>}
      <RecordFormActions label={c.uploadFile} language={language} problems={rules.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{c.cancel}</Button>}
        submit={<Button type="submit" disabled={busy}>{busy ? c.uploading : c.save}</Button>}/>
    </form>
  </RecordForm>
}

function Corrections({ c, language, p, csrf, reload }: { c: SelfCopy; language: Locale; p: SelfProfile; csrf: string; reload: () => void }) {
  const [panel, setPanel] = useState<'new' | string | null>(null)
  const open = panel && panel !== 'new' ? p.requests.find(r => r.id === panel) ?? null : null
  const close = () => setPanel(null)
  const columns: GridColumn<SelfRequest>[] = [
    { key: 'field', header: c.field, value: r => r.field, text: r => say(c, 'field_' + r.field), cell: r => say(c, 'field_' + r.field), filter: occurring(p.requests, r => r.field, v => say(c, 'field_' + v)), sortable: true, keep: true },
    { key: 'requested', header: c.requested, value: r => r.requested, filter: { kind: 'text' } },
    { key: 'state', header: c.state, value: r => r.state, text: r => say(c, 'requestState_' + r.state), cell: r => <Badge tone={requestTone(r.state)}>{say(c, 'requestState_' + r.state)}</Badge>, filter: occurring(p.requests, r => r.state, v => say(c, 'requestState_' + v)) },
    { key: 'created', header: c.createdAt, value: r => r.createdAt, cell: r => <DateTimeText value={r.createdAt}/>, sortable: true, searchable: false },
    { key: 'note', header: c.decisionNote, value: r => r.decisionNote ?? '', cell: r => r.decisionNote ?? '' },
  ]
  return <section className="technical-panel" aria-labelledby="self-requests">
    <EnterpriseSectionHeader headingId="self-requests" title={c.requests} description={c.requestHint}/>
    <ListGrid id="self-requests-grid" label={c.requests} language={language} rows={p.requests} columns={columns} rowKey={r => r.id} rowLabel={r => say(c, 'field_' + r.field)} emptyText={c.noRequests}
      activeKey={open?.id ?? null} onOpen={r => setPanel(r.id)} create={p.correctionFields.length > 0 && { label: c.newRequest, run: () => setPanel('new') }}
      panel={panel === 'new' ? <DefinitionPanel title={c.newRequest} stage="draft" onClose={close} language={language} testId="self-request-new">
          <CorrectionForm c={c} language={language} p={p} csrf={csrf} onCancel={close} onSaved={() => { close(); reload() }}/></DefinitionPanel>
        : open ? <DefinitionPanel title={c.requestTitle} onClose={close} language={language} testId="self-request-view">
          <DefinitionFacts items={[{ key: 'field', label: c.field, value: say(c, 'field_' + open.field) }, { key: 'requested', label: c.requested, value: open.requested },
            { key: 'state', label: c.state, value: <Badge tone={requestTone(open.state)}>{say(c, 'requestState_' + open.state)}</Badge> },
            { key: 'created', label: c.createdAt, value: <DateTimeText value={open.createdAt}/> }, { key: 'note', label: c.decisionNote, value: open.decisionNote ?? c.notRecorded }]}/>
        </DefinitionPanel> : null}/>
  </section>
}

function CorrectionForm({ c, language, p, csrf, onCancel, onSaved }: { c: SelfCopy; language: Locale; p: SelfProfile; csrf: string; onCancel: () => void; onSaved: () => void }) {
  const [field, setField] = useState(p.correctionFields[0] ?? '')
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const guard = useLeaveGuard(text.trim() !== '' && !busy)
  const rules = useFormRules([text.trim() === '' ? openField('request-text', c.requested, 'required', language) : text.trim().length < 3 && openField('request-text', c.requested, 3, language)], language)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!rules.pass()) return
    setBusy(true); setError(null)
    try { await api.sendRequest(api.correction(field, text.trim()), csrf, new AbortController().signal); onSaved() }
    catch (err) { setError(refusal(err, c.saveError)) } finally { setBusy(false) }
  }
  return <RecordForm label={c.newRequest} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
    <form className="form-sheet" aria-label={c.newRequest} onSubmit={e => void submit(e)} noValidate>{guard}
      <RecordFormSection title={c.newRequest} description={c.requestHint} columns>
        <EnterpriseField label={c.field} htmlFor="request-field" required><select id="request-field" value={field} onChange={e => setField(e.target.value)}>
          {p.correctionFields.map(f => <option key={f} value={f}>{say(c, 'field_' + f)}</option>)}</select></EnterpriseField>
        <EnterpriseField label={c.requested} htmlFor="request-text" required size="full"><textarea id="request-text" rows={3} maxLength={1000} value={text} onChange={e => setText(e.target.value)} {...rules.field('request-text')}/>{rules.error('request-text')}</EnterpriseField>
      </RecordFormSection>
      {error && <p role="alert">{error}</p>}
      <RecordFormActions label={c.newRequest} language={language} problems={rules.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{c.cancel}</Button>}
        submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
    </form>
  </RecordForm>
}

export function SelfServiceReviewsWorkspace() {
  const [language] = useAppLanguage()
  const c = words(language as Locale)
  return <EntityWorkspace base="/app/self-service-reviews" title={c.reviewsTitle} testId="self-service-reviews" notFound={c.notFound}>
    {({ route, session }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.reviewsTitle} description={<span>{c.reviewsIntro}</span>}/>
      {session && <Reviews c={c} language={language as Locale} csrf={session.csrfToken ?? ''}/>}
    </>}
  </EntityWorkspace>
}

function Reviews({ c, language, csrf }: { c: SelfCopy; language: Locale; csrf: string }) {
  const [state, attempt, reload] = useLoad(api.reviews)
  return <Loading c={c} state={state} attempt={attempt} retry={reload}>{page => <ReviewBody c={c} language={language} page={page} csrf={csrf} reload={reload}/>}</Loading>
}
// The name exactly as the server sends it; a hidden name stays hidden and nothing else about the person is derived here.
const personName = (c: SelfCopy, d: { person: { displayName: string | null; nameState: string } }) => d.person.nameState === 'Visible' && d.person.displayName ? d.person.displayName : c.restricted

function ReviewBody({ c, language, page, csrf, reload }: { c: SelfCopy; language: Locale; page: ReviewPage; csrf: string; reload: () => void }) {
  const [draft, setDraft] = useState<string | null>(null), [request, setRequest] = useState<string | null>(null), [error, setError] = useState<string | null>(null)
  const openDraft = draft ? page.drafts.find(d => d.id === draft) ?? null : null, openRequest = request ? page.requests.find(r => r.id === request) ?? null : null
  const openFile = async (d: ReviewDraft) => {
    setError(null)
    try { const blob = await api.openFile(d, csrf, new AbortController().signal); const url = URL.createObjectURL(blob); window.open(url, '_blank', 'noopener'); setTimeout(() => URL.revokeObjectURL(url), 60_000) }
    catch (e) { setError(refusal(e, c.saveError)) }
  }
  const draftColumns: GridColumn<ReviewDraft>[] = [
    { key: 'person', header: c.person, value: d => personName(c, d), sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'type', header: c.certificateType, value: d => d.certificateType, cell: d => <>{d.certificateType}{d.certificateNumber && <> · {d.certificateNumber}</>}</>, text: d => [d.certificateType, d.certificateNumber].filter(Boolean).join(' · '), sortable: true },
    { key: 'expires', header: c.expiryDate, value: d => d.expiryDate, cell: d => <Value c={c} value={d.expiryDate}/>, sortable: true },
    { key: 'file', header: c.file, value: d => d.fileState, text: d => say(c, 'file_' + d.fileState), cell: d => say(c, 'file_' + d.fileState) },
    { key: 'state', header: c.state, value: d => d.state, text: d => say(c, 'draftState_' + d.state), cell: d => <Badge tone={draftTone[d.state]}>{say(c, 'draftState_' + d.state)}</Badge> },
    { key: 'created', header: c.createdAt, value: d => d.createdAt, cell: d => <DateTimeText value={d.createdAt}/>, sortable: true, searchable: false },
  ]
  const requestColumns: GridColumn<ReviewRequest>[] = [
    { key: 'person', header: c.person, value: r => personName(c, r), sortable: true, filter: { kind: 'text' }, keep: true },
    { key: 'field', header: c.field, value: r => r.field, text: r => say(c, 'field_' + r.field), cell: r => say(c, 'field_' + r.field), filter: occurring(page.requests, r => r.field, v => say(c, 'field_' + v)) },
    { key: 'requested', header: c.requested, value: r => r.requested },
    { key: 'state', header: c.state, value: r => r.state, text: r => say(c, 'requestState_' + r.state), cell: r => <Badge tone={r.state === 'OPEN' ? 'info' : 'neutral'}>{say(c, 'requestState_' + r.state)}</Badge> },
    { key: 'created', header: c.createdAt, value: r => r.createdAt, cell: r => <DateTimeText value={r.createdAt}/>, sortable: true, searchable: false },
  ]
  return <div className="self-service" data-testid="self-service-review-body">
    {error && <p role="alert">{error}</p>}
    <section className="technical-panel" aria-labelledby="review-drafts">
      <EnterpriseSectionHeader headingId="review-drafts" title={c.draftQueue}/>
      {!page.readsDrafts ? <p className="technical-note">{c.noDraftRight}</p>
        : <ListGrid id="review-drafts-grid" label={c.draftQueue} language={language} rows={page.drafts} columns={draftColumns} rowKey={d => d.id} rowLabel={d => `${personName(c, d)} · ${d.certificateType}`}
          emptyText={c.noDraftQueue} activeKey={openDraft?.id ?? null} onOpen={d => setDraft(d.id)}
          commands={[{ key: 'file', kind: 'custom', selection: 'one', label: c.openFile, hidden: d => !d.canOpenFile, run: ([d]) => openFile(d) },
            { key: 'review', kind: 'custom', selection: 'one', label: c.review, hidden: d => !d.canReview, run: ([d]) => setDraft(d.id) }]}
          panel={openDraft ? <DefinitionPanel title={`${personName(c, openDraft)} · ${openDraft.certificateType}`} code={openDraft.certificateNumber ?? undefined} onClose={() => setDraft(null)} language={language} fourEyes testId="review-draft-panel">
            <DraftReview key={`${openDraft.id}:${openDraft.version}`} c={c} language={language} d={openDraft} csrf={csrf} reload={reload} onFile={() => void openFile(openDraft)} onDone={() => setDraft(null)}/></DefinitionPanel> : null}/>}
    </section>
    <section className="technical-panel" aria-labelledby="review-requests">
      <EnterpriseSectionHeader headingId="review-requests" title={c.requestQueue}/>
      {!page.readsRequests ? <p className="technical-note">{c.noRequestRight}</p>
        : <ListGrid id="review-requests-grid" label={c.requestQueue} language={language} rows={page.requests} columns={requestColumns} rowKey={r => r.id} rowLabel={r => `${personName(c, r)} · ${say(c, 'field_' + r.field)}`}
          emptyText={c.noRequestQueue} activeKey={openRequest?.id ?? null} onOpen={r => setRequest(r.id)}
          commands={[{ key: 'decide', kind: 'custom', selection: 'one', label: c.decide, hidden: r => !r.canDecide, run: ([r]) => setRequest(r.id) }]}
          panel={openRequest ? <DefinitionPanel title={`${personName(c, openRequest)} · ${say(c, 'field_' + openRequest.field)}`} onClose={() => setRequest(null)} language={language} testId="review-request-panel">
            <RequestDecision key={`${openRequest.id}:${openRequest.version}`} c={c} language={language} r={openRequest} csrf={csrf} reload={reload} onDone={() => setRequest(null)}/></DefinitionPanel> : null}/>}
    </section>
  </div>
}

function DraftReview({ c, language, d, csrf, reload, onFile, onDone }: { c: SelfCopy; language: Locale; d: ReviewDraft; csrf: string; reload: () => void; onFile: () => void; onDone: () => void }) {
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const id = `reason-${d.id}`, guard = useLeaveGuard(reason.trim() !== '' && !busy)
  const rules = useFormRules([reason.trim().length < 10 && openField(id, c.reason, 10, language)], language)
  const decide = async (decision: 'VERIFY' | 'REJECT') => {
    if (!rules.pass()) return
    setBusy(true); setError(null)
    try { await api.sendReview(api.review(d, decision, reason.trim()), csrf, new AbortController().signal); onDone(); reload() } catch (e) { setError(refusal(e, c.saveError)) } finally { setBusy(false) }
  }
  return <>
    <DefinitionFacts items={[{ key: 'state', label: c.state, value: <Badge tone={draftTone[d.state]}>{say(c, 'draftState_' + d.state)}</Badge> },
      { key: 'issuer', label: c.issuer, value: shown(c, d.issuer) }, { key: 'issued', label: c.issueDate, value: shown(c, d.issueDate) }, { key: 'expires', label: c.expiryDate, value: shown(c, d.expiryDate) },
      { key: 'file', label: c.file, value: say(c, 'file_' + d.fileState) }, { key: 'created', label: c.createdAt, value: <DateTimeText value={d.createdAt}/> }]}/>
    {d.canOpenFile && <p><Button size="sm" variant="outline" onClick={onFile}>{c.openFile}</Button></p>}
    {d.canReview ? <RecordForm label={c.review} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
      <form className="form-sheet" aria-label={c.review} onSubmit={e => { e.preventDefault(); void decide('VERIFY') }} noValidate>{guard}
        <RecordFormSection title={c.review} columns>
          <EnterpriseField label={c.reason} htmlFor={id} required size="full"><textarea id={id} rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)} {...rules.field(id)}/>{rules.error(id)}</EnterpriseField>
        </RecordFormSection>
        {error && <p role="alert">{error}</p>}
        <RecordFormActions label={c.review} language={language} problems={rules.shown}
          start={<Button type="button" variant="outline" disabled={busy} onClick={onDone}>{c.cancel}</Button>}
          draft={<Button type="button" variant="outline" disabled={busy} onClick={() => void decide('REJECT')}>{c.reject}</Button>}
          submit={<Button type="submit" disabled={busy}>{c.verify}</Button>}/>
      </form>
    </RecordForm> : <>{d.state === 'DRAFT' && <p className="technical-note">{c.notYours}</p>}{error && <p role="alert">{error}</p>}</>}
  </>
}

function RequestDecision({ c, language, r, csrf, reload, onDone }: { c: SelfCopy; language: Locale; r: ReviewRequest; csrf: string; reload: () => void; onDone: () => void }) {
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const id = `note-${r.id}`, guard = useLeaveGuard(note.trim() !== '' && !busy)
  const rules = useFormRules([note.trim().length < 10 && openField(id, c.note, 10, language)], language)
  const decide = async (decision: 'DONE' | 'DECLINED') => {
    if (!rules.pass()) return
    setBusy(true); setError(null)
    try { await api.sendDecision(api.decide(r, decision, note.trim()), csrf, new AbortController().signal); onDone(); reload() } catch (e) { setError(refusal(e, c.saveError)) } finally { setBusy(false) }
  }
  return <>
    <DefinitionFacts items={[{ key: 'field', label: c.field, value: say(c, 'field_' + r.field) }, { key: 'requested', label: c.requested, value: r.requested },
      { key: 'state', label: c.state, value: <Badge tone={r.state === 'OPEN' ? 'info' : 'neutral'}>{say(c, 'requestState_' + r.state)}</Badge> }, { key: 'created', label: c.createdAt, value: <DateTimeText value={r.createdAt}/> }]}/>
    {r.canDecide ? <RecordForm label={c.decide} errors={rules.shown} errorAttempt={rules.attempt} language={language}>
      <form className="form-sheet" aria-label={c.decide} onSubmit={e => { e.preventDefault(); void decide('DONE') }} noValidate>{guard}
        <RecordFormSection title={c.decide} description={c.doneHint} columns>
          <EnterpriseField label={c.note} htmlFor={id} required size="full"><textarea id={id} rows={2} maxLength={1000} value={note} onChange={e => setNote(e.target.value)} {...rules.field(id)}/>{rules.error(id)}</EnterpriseField>
        </RecordFormSection>
        {error && <p role="alert">{error}</p>}
        <RecordFormActions label={c.decide} language={language} problems={rules.shown}
          start={<Button type="button" variant="outline" disabled={busy} onClick={onDone}>{c.cancel}</Button>}
          draft={<Button type="button" variant="outline" disabled={busy} onClick={() => void decide('DECLINED')}>{c.decline}</Button>}
          submit={<Button type="submit" disabled={busy}>{c.markDone}</Button>}/>
      </form>
    </RecordForm> : <>{r.state === 'OPEN' && <p className="technical-note">{c.notYours}</p>}{error && <p role="alert">{error}</p>}</>}
  </>
}
