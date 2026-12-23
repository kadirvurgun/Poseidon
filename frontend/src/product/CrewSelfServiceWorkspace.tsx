import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { MyPayroll } from './PayrollSelfSection'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader, EnterpriseSectionHeader } from './EnterprisePatterns'
import { crewSelfServiceApi as api, sha256Hex, type ReviewDraft, type ReviewPage, type ReviewRequest, type SelfDraft, type SelfProfile } from './crew-self-service-api'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import './record-form.css'

// NP-06: "Profilim" shows the signed-in seafarer only the own records; "Personel self-servis incelemeleri" is where another person
// verifies an uploaded certificate draft and HR answers a correction request. A draft never counts as a certificate until it was
// verified, and a correction request never edits the record by itself. The server decides every right; this page only offers it.
const copy = localizedCopy('CrewSelfServiceWorkspace_tsx_copy')
export type SelfCopy = typeof copy['tr']
const say = (c: SelfCopy, key: string) => (c as Record<string, string>)[key] ?? key
// A refusal with its own code reads its own sentence (problem.codes); anything else the general text of its kind.
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [403, 409, 422].includes(e.status) && !isVersionConflict(e.status, e.code) ? businessProblemMessage(e.code) : problemText(e, fallback)
const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)
const expiryTone: Record<string, BadgeTone> = { NOT_VERIFIED: 'unknown', UNKNOWN: 'unknown', EXPIRED: 'danger', CURRENT: 'success' }
const draftTone: Record<string, BadgeTone> = { DRAFT: 'warning', VERIFIED: 'success', REJECTED: 'danger', WITHDRAWN: 'neutral' }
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
const Value = ({ c, value }: { c: SelfCopy; value: string | null }) => value === null ? <span className="technical-note">{c.notRecorded}</span> : <>{value}</>

export function MyProfileWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base="/app/my-profile" title={c.profileTitle} testId="my-profile" notFound={c.notFound}>
    {({ route, session }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.profileTitle} description={<span>{c.profileIntro}</span>}/>
      {session && <Profile c={c} csrf={session.csrfToken ?? ''}/>}
      {/* NP-14: the own monthly pay accounts, allotments and expense claims (MLC Std A2.2.2). */}
      {session && <MyPayroll session={session}/>}
    </>}
  </EntityWorkspace>
}

function Profile({ c, csrf }: { c: SelfCopy; csrf: string }) {
  const [state, attempt, reload] = useLoad(api.profile)
  return <Loading c={c} state={state} attempt={attempt} retry={reload}>{p => p.linkState !== 'LINKED'
    ? <StateMessage kind="empty" title={p.linkState === 'AMBIGUOUS' ? c.ambiguous : c.notLinked}/>
    : <ProfileBody c={c} p={p} csrf={csrf} reload={reload}/>}</Loading>
}

function ProfileBody({ c, p, csrf, reload }: { c: SelfCopy; p: SelfProfile; csrf: string; reload: () => void }) {
  const me = p.personal!
  const rows: [string, string | null][] = [[c.employeeNo, me.employeeNo], [c.nationality, me.nationality], [c.dateOfBirth, me.dateOfBirth], [c.passportExpiry, me.passportExpiry],
    [c.seamanBookExpiry, me.seamanBookExpiry], [c.medicalExpiry, me.medicalExpiry], [c.preferredLanguage, me.preferredLanguage], [c.phone, me.contactPhone], [c.email, me.email], [c.emergencyContact, me.emergencyContact]]
  return <div className="self-service" data-testid="my-profile-body">
    <section className="technical-panel" aria-labelledby="self-personal">
      <EnterpriseSectionHeader headingId="self-personal" title={c.personal}/>
      <p data-testid="self-name"><strong>{me.nameState === 'Visible' ? me.fullName : me.nameState === 'NotRecorded' ? c.notRecorded : c.restricted}</strong></p>
      {me.detailState !== 'Visible' ? <p className="technical-note">{me.detailState === 'NotRecorded' ? c.notRecorded : c.restricted}</p>
        : <dl className="self-service__facts">{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd><Value c={c} value={value}/></dd></div>)}</dl>}
    </section>

    <section className="technical-panel" aria-labelledby="self-certificates">
      <EnterpriseSectionHeader headingId="self-certificates" title={c.certificates}/>
      {p.credentials.length === 0 ? <p>{c.noCertificates}</p> : <div className="record-scroll" role="region" aria-label={c.certificates} tabIndex={0}><table className="ir-table">
        <thead><tr><th>{c.certificate}</th><th>{c.issueDate}</th><th>{c.expiryDate}</th><th>{c.state}</th></tr></thead>
        <tbody>{p.credentials.map(x => <tr key={x.id}><td><Value c={c} value={x.certificateType}/></td><td><Value c={c} value={x.issueDate}/></td><td><Value c={c} value={x.expiryDate}/></td>
          <td><Badge tone={expiryTone[x.expiry]}>{say(c, 'expiry_' + x.expiry)}</Badge>{x.expiry === 'CURRENT' && x.daysLeft !== null && <> {fill(c.daysLeft, { days: x.daysLeft })}</>}</td></tr>)}</tbody>
      </table></div>}
    </section>

    <Drafts c={c} p={p} csrf={csrf} reload={reload}/>
    <Corrections c={c} p={p} csrf={csrf} reload={reload}/>

    <section className="technical-panel" aria-labelledby="self-assignments">
      <EnterpriseSectionHeader headingId="self-assignments" title={c.assignments}/>
      {p.assignments.length === 0 ? <p>{c.noAssignments}</p> : <ul>{p.assignments.map(a => <li key={a.id}>{a.vesselCode} · {a.vesselName} · {a.rank ?? a.positionCode ?? c.notRecorded} · {a.from ?? '?'} – {a.to ?? '…'} · {a.status}</li>)}</ul>}
      <h3>{c.rotation}</h3>
      {p.rotation.length === 0 ? <p>{c.noRotation}</p> : <ul>{p.rotation.map(r => <li key={r.id}>{r.vesselCode} · {c.plannedRelief}: {r.plannedReliefOn ?? c.notRecorded} · {c.proposed}: {r.proposedFrom ?? '?'} – {r.proposedTo ?? '?'} · {r.state}</li>)}</ul>}
    </section>

    <section className="technical-panel" aria-labelledby="self-rest">
      <EnterpriseSectionHeader headingId="self-rest" title={c.rest}/>
      {p.rest.length === 0 ? <p>{c.noRest}</p> : <div className="record-scroll" role="region" aria-label={c.rest} tabIndex={0}><table className="ir-table">
        <thead><tr><th>{c.vessel}</th><th>{c.period}</th><th>{c.work}</th><th>{c.restHours}</th><th>{c.unknownHours}</th><th>{c.state}</th></tr></thead>
        <tbody>{p.rest.map(r => <tr key={r.id}><td>{r.vesselCode}</td><td><DateTimeText value={r.coverageStart}/> – <DateTimeText value={r.coverageEnd}/></td><td>{hours(c, r.workSeconds)}</td><td>{hours(c, r.restSeconds)}</td>
          <td>{r.unknownSeconds > 0 ? <Badge tone="unknown">{hours(c, r.unknownSeconds)}</Badge> : hours(c, 0)}</td><td>{r.state}</td></tr>)}</tbody>
      </table></div>}
    </section>

    <section className="technical-panel" aria-labelledby="self-appraisals">
      <EnterpriseSectionHeader headingId="self-appraisals" title={c.appraisals}/>
      {p.appraisals.length === 0 ? <p>{c.noAppraisals}</p> : <>
        <ul>{p.appraisals.map(a => <li key={a.id}>{a.periodFrom} – {a.periodTo} · {a.state}</li>)}</ul>
        <p><a href="/app/crew-appraisals">{c.openAppraisals}</a></p>
      </>}
    </section>
  </div>
}

function Drafts({ c, p, csrf, reload }: { c: SelfCopy; p: SelfProfile; csrf: string; reload: () => void }) {
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [pending, setPending] = useState<File | null>(null)
  const failed = (e: unknown) => setError(refusal(e, c.saveError))
  const withdraw = async (d: SelfDraft) => {
    setBusy(d.id); setError(null)
    try { await api.sendDraft(api.withdraw(d), csrf, new AbortController().signal); reload() } catch (e) { failed(e) } finally { setBusy(null) }
  }
  const resend = async (d: SelfDraft, file: File | null) => {
    if (!file) return
    setBusy(d.id); setError(null)
    try { await api.upload(d, file, csrf, new AbortController().signal); reload() } catch (e) { failed(e) } finally { setBusy(null) }
  }
  return <section className="technical-panel" aria-labelledby="self-drafts">
    <EnterpriseSectionHeader headingId="self-drafts" title={c.drafts} description={c.draftHint}
      actions={p.canUploadFiles && !open ? <Button onClick={() => { setOpen(true); setError(null) }}>{c.newDraft}</Button> : undefined}/>
    {!p.canUploadFiles && <p className="technical-note">{c.uploadsClosed}</p>}
    {error && <p role="alert">{error}</p>}
    {open && <DraftForm c={c} p={p} csrf={csrf} onCancel={() => setOpen(false)} onSaved={() => { setOpen(false); reload() }}/>}
    {p.drafts.length === 0 ? <p>{c.noDrafts}</p> : <div className="record-scroll" role="region" aria-label={c.drafts} tabIndex={0}><table className="ir-table">
      <thead><tr><th>{c.certificateType}</th><th>{c.expiryDate}</th><th>{c.state}</th><th>{c.file}</th><th>{c.reviewReason}</th><th><span className="sr-only">{c.actions}</span></th></tr></thead>
      <tbody>{p.drafts.map(d => <tr key={d.id} data-draft={d.id}>
        <td>{d.certificateType}{d.certificateNumber && <> · {d.certificateNumber}</>}</td><td><Value c={c} value={d.expiryDate}/></td>
        <td><Badge tone={draftTone[d.state]}>{say(c, 'draftState_' + d.state)}</Badge></td><td>{say(c, 'file_' + d.fileState)}</td><td>{d.reviewReason ?? ''}</td>
        <td><EnterpriseActions>
          {d.canUpload && <label className="entry-form__check">{c.sendFile}<input type="file" accept={p.allowedTypes.join(',')} onChange={e => setPending(e.target.files?.[0] ?? null)}/></label>}
          {d.canUpload && <Button size="sm" disabled={busy !== null || !pending} onClick={() => void resend(d, pending)}>{c.save}</Button>}
          {d.canWithdraw && <Button size="sm" variant="outline" disabled={busy !== null} onClick={() => void withdraw(d)}>{c.withdraw}</Button>}
        </EnterpriseActions></td>
      </tr>)}</tbody>
    </table></div>}
  </section>
}

function DraftForm({ c, p, csrf, onCancel, onSaved }: { c: SelfCopy; p: SelfProfile; csrf: string; onCancel: () => void; onSaved: () => void }) {
  const [v, setV] = useState({ certificateType: '', certificateNumber: '', issuer: '', issueDate: '', expiryDate: '' })
  const [file, setFile] = useState<File | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const set = (k: keyof typeof v) => (e: { target: { value: string } }) => setV(x => ({ ...x, [k]: e.target.value }))
  const orNull = (s: string) => s.trim() === '' ? null : s.trim()
  const tooBig = file !== null && file.size > p.maxBytes
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!file || tooBig || v.certificateType.trim() === '') { setError(c.formIncomplete); return }
    setBusy(true); setError(null)
    try {
      const signal = new AbortController().signal
      const draft = await api.sendDraft(api.createDraft({ certificateType: v.certificateType.trim(), certificateNumber: orNull(v.certificateNumber), issuer: orNull(v.issuer), issueDate: orNull(v.issueDate), expiryDate: orNull(v.expiryDate) },
        { mime: file.type, length: file.size, checksum: await sha256Hex(file) }), csrf, signal)
      await api.upload(draft, file, csrf, signal)
      onSaved()
    } catch (err) { setError(refusal(err, c.saveError)) } finally { setBusy(false) }
  }
  return <form className="entry-form" aria-label={c.newDraft} onSubmit={e => void submit(e)} noValidate>
    <EnterpriseField label={c.certificateType} htmlFor="draft-type"><input id="draft-type" required maxLength={120} value={v.certificateType} onChange={set('certificateType')}/></EnterpriseField>
    <EnterpriseField label={c.certificateNumber} htmlFor="draft-number"><input id="draft-number" maxLength={64} value={v.certificateNumber} onChange={set('certificateNumber')}/></EnterpriseField>
    <EnterpriseField label={c.issuer} htmlFor="draft-issuer"><input id="draft-issuer" maxLength={200} value={v.issuer} onChange={set('issuer')}/></EnterpriseField>
    <EnterpriseField label={c.issueDate} htmlFor="draft-issued"><input id="draft-issued" type="date" value={v.issueDate} onChange={set('issueDate')}/></EnterpriseField>
    <EnterpriseField label={c.expiryDate} htmlFor="draft-expires"><input id="draft-expires" type="date" value={v.expiryDate} onChange={set('expiryDate')}/></EnterpriseField>
    <EnterpriseField label={c.file} htmlFor="draft-file"><input id="draft-file" type="file" required accept={p.allowedTypes.join(',')} onChange={e => setFile(e.target.files?.[0] ?? null)}/>
      <p className="technical-note">{fill(c.fileHint, { size: Math.floor(p.maxBytes / (1024 * 1024)) })}</p></EnterpriseField>
    {tooBig && <p role="alert">{c.fileTooBig}</p>}
    {error && <p role="alert">{error}</p>}
    <EnterpriseActions layout="form"><Button type="button" variant="outline" onClick={onCancel}>{c.cancel}</Button><Button type="submit" disabled={busy}>{busy ? c.uploading : c.save}</Button></EnterpriseActions>
  </form>
}

function Corrections({ c, p, csrf, reload }: { c: SelfCopy; p: SelfProfile; csrf: string; reload: () => void }) {
  const [open, setOpen] = useState(false)
  const [field, setField] = useState(p.correctionFields[0] ?? '')
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (text.trim().length < 3) { setError(c.formIncomplete); return }
    setBusy(true); setError(null)
    try { await api.sendRequest(api.correction(field, text.trim()), csrf, new AbortController().signal); setOpen(false); setText(''); reload() }
    catch (err) { setError(refusal(err, c.saveError)) } finally { setBusy(false) }
  }
  return <section className="technical-panel" aria-labelledby="self-requests">
    <EnterpriseSectionHeader headingId="self-requests" title={c.requests} description={c.requestHint} actions={!open ? <Button variant="outline" onClick={() => setOpen(true)}>{c.newRequest}</Button> : undefined}/>
    {open && <form className="entry-form" aria-label={c.newRequest} onSubmit={e => void submit(e)} noValidate>
      <EnterpriseField label={c.field} htmlFor="request-field"><select id="request-field" value={field} onChange={e => setField(e.target.value)}>
        {p.correctionFields.map(f => <option key={f} value={f}>{say(c, 'field_' + f)}</option>)}</select></EnterpriseField>
      <EnterpriseField label={c.requested} htmlFor="request-text"><textarea id="request-text" rows={3} maxLength={1000} value={text} onChange={e => setText(e.target.value)}/></EnterpriseField>
      {error && <p role="alert">{error}</p>}
      <EnterpriseActions layout="form"><Button type="button" variant="outline" onClick={() => setOpen(false)}>{c.cancel}</Button><Button type="submit" disabled={busy}>{c.save}</Button></EnterpriseActions>
    </form>}
    {p.requests.length === 0 ? <p>{c.noRequests}</p> : <ul>{p.requests.map(r => <li key={r.id} data-request={r.id}>
      {say(c, 'field_' + r.field)}: {r.requested} · <Badge tone={r.state === 'DONE' ? 'success' : r.state === 'OPEN' ? 'info' : 'neutral'}>{say(c, 'requestState_' + r.state)}</Badge>
      {r.decisionNote && <> · {c.decisionNote}: {r.decisionNote}</>}</li>)}</ul>}
  </section>
}

export function SelfServiceReviewsWorkspace() {
  const [language] = useAppLanguage()
  const c = copy[language]
  return <EntityWorkspace base="/app/self-service-reviews" title={c.reviewsTitle} testId="self-service-reviews" notFound={c.notFound}>
    {({ route, session }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.reviewsTitle} description={<span>{c.reviewsIntro}</span>}/>
      {session && <Reviews c={c} csrf={session.csrfToken ?? ''}/>}
    </>}
  </EntityWorkspace>
}

function Reviews({ c, csrf }: { c: SelfCopy; csrf: string }) {
  const [state, attempt, reload] = useLoad(api.reviews)
  return <Loading c={c} state={state} attempt={attempt} retry={reload}>{page => <ReviewBody c={c} page={page} csrf={csrf} reload={reload}/>}</Loading>
}

function ReviewBody({ c, page, csrf, reload }: { c: SelfCopy; page: ReviewPage; csrf: string; reload: () => void }) {
  return <div className="self-service" data-testid="self-service-review-body">
    <section className="technical-panel" aria-labelledby="review-drafts">
      <EnterpriseSectionHeader headingId="review-drafts" title={c.draftQueue}/>
      {!page.readsDrafts ? <p className="technical-note">{c.noDraftRight}</p> : page.drafts.length === 0 ? <p>{c.noDraftQueue}</p>
        : <ul className="self-service__queue">{page.drafts.map(d => <DraftReview key={d.id} c={c} d={d} csrf={csrf} reload={reload}/>)}</ul>}
    </section>
    <section className="technical-panel" aria-labelledby="review-requests">
      <EnterpriseSectionHeader headingId="review-requests" title={c.requestQueue}/>
      {!page.readsRequests ? <p className="technical-note">{c.noRequestRight}</p> : page.requests.length === 0 ? <p>{c.noRequestQueue}</p>
        : <ul className="self-service__queue">{page.requests.map(r => <RequestDecision key={r.id} c={c} r={r} csrf={csrf} reload={reload}/>)}</ul>}
    </section>
  </div>
}
const personName = (c: SelfCopy, d: { person: { displayName: string | null; nameState: string } }) => d.person.nameState === 'Visible' && d.person.displayName ? d.person.displayName : c.restricted

function DraftReview({ c, d, csrf, reload }: { c: SelfCopy; d: ReviewDraft; csrf: string; reload: () => void }) {
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const decide = async (decision: 'VERIFY' | 'REJECT') => {
    if (reason.trim().length < 10) { setError(c.reasonShort); return }
    setBusy(true); setError(null)
    try { await api.sendReview(api.review(d, decision, reason.trim()), csrf, new AbortController().signal); reload() } catch (e) { setError(refusal(e, c.saveError)) } finally { setBusy(false) }
  }
  const open = async () => {
    setError(null)
    try { const blob = await api.openFile(d, csrf, new AbortController().signal); const url = URL.createObjectURL(blob); window.open(url, '_blank', 'noopener'); setTimeout(() => URL.revokeObjectURL(url), 60_000) }
    catch (e) { setError(refusal(e, c.saveError)) }
  }
  return <li data-draft={d.id}>
    <p><strong>{personName(c, d)}</strong> · {d.certificateType}{d.certificateNumber && <> · {d.certificateNumber}</>} · {c.expiryDate}: {d.expiryDate ?? c.notRecorded} · {say(c, 'file_' + d.fileState)}</p>
    <p><Badge tone={draftTone[d.state]}>{say(c, 'draftState_' + d.state)}</Badge> <DateTimeText value={d.createdAt}/></p>
    {d.canOpenFile && <Button size="sm" variant="outline" onClick={() => void open()}>{c.openFile}</Button>}
    {d.canReview ? <div className="entry-form">
      <EnterpriseField label={c.reason} htmlFor={`reason-${d.id}`}><textarea id={`reason-${d.id}`} rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField>
      <EnterpriseActions><Button size="sm" disabled={busy} onClick={() => void decide('VERIFY')}>{c.verify}</Button><Button size="sm" variant="outline" disabled={busy} onClick={() => void decide('REJECT')}>{c.reject}</Button></EnterpriseActions>
    </div> : d.state === 'DRAFT' && <p className="technical-note">{c.notYours}</p>}
    {error && <p role="alert">{error}</p>}
  </li>
}

function RequestDecision({ c, r, csrf, reload }: { c: SelfCopy; r: ReviewRequest; csrf: string; reload: () => void }) {
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const decide = async (decision: 'DONE' | 'DECLINED') => {
    if (note.trim().length < 10) { setError(c.reasonShort); return }
    setBusy(true); setError(null)
    try { await api.sendDecision(api.decide(r, decision, note.trim()), csrf, new AbortController().signal); reload() } catch (e) { setError(refusal(e, c.saveError)) } finally { setBusy(false) }
  }
  return <li data-request={r.id}>
    <p><strong>{personName(c, r)}</strong> · {say(c, 'field_' + r.field)}: {r.requested}</p>
    <p><Badge tone={r.state === 'OPEN' ? 'info' : 'neutral'}>{say(c, 'requestState_' + r.state)}</Badge> <DateTimeText value={r.createdAt}/></p>
    {r.canDecide ? <div className="entry-form">
      <EnterpriseField label={c.note} htmlFor={`note-${r.id}`}><textarea id={`note-${r.id}`} rows={2} maxLength={1000} value={note} onChange={e => setNote(e.target.value)}/></EnterpriseField>
      <EnterpriseActions><Button size="sm" disabled={busy} onClick={() => void decide('DONE')}>{c.markDone}</Button><Button size="sm" variant="outline" disabled={busy} onClick={() => void decide('DECLINED')}>{c.decline}</Button></EnterpriseActions>
      <p className="technical-note">{c.doneHint}</p>
    </div> : r.state === 'OPEN' && <p className="technical-note">{c.notYours}</p>}
    {error && <p role="alert">{error}</p>}
  </li>
}
