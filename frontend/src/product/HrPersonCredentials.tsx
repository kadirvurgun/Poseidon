import { useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import { localizedCopy } from '../i18n/messages'
import { ApiError, session } from './api'
import { businessProblemMessage } from './request-problem'
import { hrCommand } from './hr-api'
import { HrForm, HrState, showTime, useHrData, type Field } from './hr-shared'
import { credentialTypeApi, typeOptions, type CredentialType } from './credential-type-api'
import { credentialApi, expiryKinds, openCredentialFile, sendCredentialFile, showDay, type CredentialDetail, type CredentialFile, type PersonCredential } from './person-credential-api'
import type { Ctx } from './PeopleWorkspace'
import { AboutNote } from '../components/patterns/AboutNote'

// STCW-01 (53.01 §11-12, §17 "Personel sertifikaları"; PO-20261219-02 "Kişi kartı › Belgeler"): every personnel document is entered once on the
// person and read by all assignments. Time state comes first on the badge ("Kritik · doğrulanmadı"); colour is never the only signal.
export const credentialCopy = localizedCopy('PersonCredentials_tsx_copy')
type Copy = (typeof credentialCopy)['en']
// Only the refusal texts join the HR notice copy; the section's own labels would shadow HR words.
export const credentialCodes = (language: keyof typeof credentialCopy) =>
  Object.fromEntries(Object.entries(credentialCopy[language]).filter(([k]) => k.startsWith('code_'))) as Record<string, string>
const say = (c: Copy, key: string) => (c as Record<string, string>)[key] ?? key
const fill = (template: string, values: Record<string, string | number>) => template.replace(/\{\{\s*(\w+)\s*\}\}/g, (_, k: string) => String(values[k] ?? ''))
const megabytes = (bytes: number) => Math.round(bytes / 104857.6) / 10
// The record a receipt names stays in the URL (ui rule): reload and back show the same document.
const recordHref = (person: string) => (id: string) => `/app/people-workspace/${person}?credential=${id}#person-credentials`
const wantedRecord = () => { const v = new URLSearchParams(window.location.search).get('credential'); return v && /^[0-9a-fA-F-]{36}$/.test(v) ? v : null }

// STCW-02: the type is chosen from the published catalog (Settings › Document type catalog); a free text type is no longer offered.
function fields(c: Copy, types: readonly CredentialType[], x?: PersonCredential): Field[] {
  const options = typeOptions(types, x?.typeCode)
  return [
    options.length > 0
      ? { name: 'typeCode', label: c.typeCode, kind: 'select', options, hint: c.typeHint, initial: x?.typeCode ?? options[0][0] }
      : { name: 'typeCode', label: c.typeCode, max: 64, hint: c.typeCatalogEmpty, initial: x?.typeCode ?? '' },
    { name: 'number', label: c.number, max: 128, initial: x?.number ?? '' },
    { name: 'numberAbsentReason', label: c.numberAbsentReason, max: 500, initial: x?.numberAbsentReason ?? '' },
    { name: 'issuer', label: c.issuer, max: 200, initial: x?.issuer ?? '' },
    { name: 'issuingCountryCode', label: c.issuingCountryCode, max: 3, hint: c.countryHint, initial: x?.issuingCountryCode ?? '' },
    { name: 'issueDate', label: c.issueDate, kind: 'date', initial: x?.issueDate ?? '' },
    { name: 'expiryKind', label: c.expiryKind, kind: 'select', options: expiryKinds.map(k => [k, say(c, 'kind_' + k)] as const), initial: x?.expiryKind ?? 'Dated' },
    { name: 'expiryDate', label: c.expiryDate, kind: 'date', initial: x?.expiryDate ?? '' },
    { name: 'noExpiryReason', label: c.noExpiryReason, max: 500, initial: x?.noExpiryReason ?? '' },
    { name: 'endorsementNumber', label: c.endorsementNumber, max: 128, initial: x?.endorsementNumber ?? '' },
    { name: 'endorsementExpiry', label: c.endorsementExpiry, kind: 'date', initial: x?.endorsementExpiry ?? '' },
    { name: 'stcwReference', label: c.stcwReference, max: 200, initial: x?.stcwReference ?? '' },
    { name: 'vesselTypeScope', label: c.vesselTypeScope, max: 200, initial: x?.vesselTypeScope ?? '' },
    { name: 'limitations', label: c.limitations, kind: 'area', max: 4000, initial: x?.limitations ?? '' },
    { name: 'notes', label: c.notes, kind: 'area', max: 4000, initial: x?.notes ?? '' },
  ]
}
const body = (v: Record<string, string | null>) => ({ typeCode: v.typeCode, number: v.number, numberAbsentReason: v.numberAbsentReason, issuer: v.issuer,
  issuingCountryCode: v.issuingCountryCode?.toUpperCase() ?? null, issueDate: v.issueDate, expiryKind: v.expiryKind, expiryDate: v.expiryDate, noExpiryReason: v.noExpiryReason,
  limitations: v.limitations, vesselTypeScope: v.vesselTypeScope, stcwReference: v.stcwReference, endorsementNumber: v.endorsementNumber, endorsementExpiry: v.endorsementExpiry, notes: v.notes })

export function Badge({ c, x }: { c: Copy; x: PersonCredential }) {
  const time = say(c, 'badge_' + x.badge), verified = x.state === 'Verified'
  return <span className="state-badge" data-badge={x.badge} data-state={x.state}>{time}{x.daysLeft !== null && x.alertState !== 'NONE' ? ` (${fill(c.daysLeft, { days: x.daysLeft })})` : ''}
    {' · '}{verified ? say(c, 'state_Verified') : say(c, 'state_' + x.state)}</span>
}

export function PersonCredentials({ ctx, person }: { ctx: Ctx; person: string }) {
  const { language, reload, refresh, disabled, run } = ctx, c = credentialCopy[language]
  const [open, setOpen] = useState<string | null>(wantedRecord)
  const { data, error, loading } = useHrData(`person-credentials:${person}:${reload}`, signal => credentialApi.list(person, signal))
  const types = useCatalog(data?.canCreate ?? false)
  if (!data) return <section id="person-credentials" className="entity-card-section" aria-label={c.title}><h3>{c.title}</h3><HrState t={ctx.t} loading={loading} error={error} retry={refresh}/></section>
  const current = data.items.filter(x => x.state !== 'Cancelled' && x.state !== 'Superseded'), history = data.items.filter(x => !current.includes(x))
  return <section id="person-credentials" className="entity-card-section" aria-label={c.title}><h3>{c.title}</h3>
    <p>{c.hint}</p>
    <p role="status" data-state="credential-summary">{fill(c.summary, { total: data.summary.total, critical: data.summary.critical, due: data.summary.renewalDue })}
      {data.summary.expired > 0 && ` · ${fill(c.summaryExpired, { count: data.summary.expired })}`}{data.summary.unverified > 0 && ` · ${fill(c.summaryUnverified, { count: data.summary.unverified })}`}</p>
    {current.length === 0 ? <p data-state="empty">{c.empty}</p> : <table className="hr-table"><thead><tr><th scope="col">{c.typeCode}</th><th scope="col">{c.number}</th>
      <th scope="col">{c.expiryDate}</th><th scope="col">{c.status}</th><th scope="col"><span className="sr-only">{c.open}</span></th></tr></thead>
      <tbody>{current.map(x => <tr key={x.id} data-record={x.id} data-alert={x.alertState}>
        <td>{x.typeCode ?? '—'}</td><td><bdi>{x.number ?? x.numberAbsentReason ?? '—'}</bdi></td>
        <td>{x.expiryKind === 'NoStatedExpiry' ? say(c, 'kind_NoStatedExpiry') : showDay(language, x.expiryDate)}</td><td><Badge c={c} x={x}/></td>
        <td><Button type="button" variant="link" aria-expanded={open === x.id} onClick={() => setOpen(open === x.id ? null : x.id)}>{open === x.id ? c.close : c.open}</Button></td></tr>)}</tbody></table>}
    {open && <CredentialCard key={`${open}:${reload}`} ctx={ctx} person={person} id={open}/>}
    {data.canCreate && <HrForm t={ctx.t} id="person-credential-new" label={c.add} submit={c.saveDraft} disabled={disabled} fields={fields(c, types)}
      onSubmit={v => void run(hrCommand('POST', `people/${person}/credentials`, { expectedVersion: null, ...body(v) }), recordHref(person))}><p>{c.draftHint}</p></HrForm>}
    {history.length > 0 && <details><summary>{fill(c.historyTitle, { count: history.length })}</summary><ul className="hr-list">{history.map(x =>
      <li key={x.id}>{x.typeCode ?? '—'} · <bdi>{x.number ?? '—'}</bdi> · {say(c, 'state_' + x.state)} · {showDay(language, x.expiryDate)}</li>)}</ul></details>}
    <AboutNote><p>{c.boundary}</p></AboutNote>
  </section>
}

// Published types for the form; a reader without the catalog right still sees the list and the free code it holds.
function useCatalog(wanted: boolean): readonly CredentialType[] {
  const { data } = useHrData(wanted ? 'credential-types:Active' : null, signal => credentialTypeApi.list(signal, 'Active'))
  return data?.items ?? []
}

function CredentialCard({ ctx, person, id }: { ctx: Ctx; person: string; id: string }) {
  const { language, reload, refresh, disabled, run } = ctx, c = credentialCopy[language]
  const { data, error, loading } = useHrData(`person-credential:${id}:${reload}`, signal => credentialApi.detail(id, signal))
  const types = useCatalog(data?.credential.canEdit ?? false)
  if (!data) return <HrState t={ctx.t} loading={loading} error={error} retry={refresh}/>
  const x = data.credential
  const step = (path: string, extra: Record<string, unknown> = {}, move = false) =>
    void run(hrCommand('POST', `person-credentials/${id}/${path}`, { expectedVersion: x.version, ...extra }), move ? recordHref(person) : undefined)
  return <article className="hr-card" aria-label={`${c.title}: ${x.typeCode ?? '—'}`} data-record={x.id}>
    <h4>{x.typeCode ?? '—'} <Badge c={c} x={x}/></h4>
    <dl className="hr-facts">
      {[[c.number, x.number ?? x.numberAbsentReason], [c.issuer, x.issuer], [c.issuingCountryCode, x.issuingCountryCode], [c.issueDate, showDay(language, x.issueDate)],
        [c.expiryDate, x.expiryKind === 'NoStatedExpiry' ? say(c, 'kind_NoStatedExpiry') : showDay(language, x.expiryDate)],
        [c.endorsementNumber, x.endorsementNumber], [c.endorsementExpiry, x.endorsementExpiry && showDay(language, x.endorsementExpiry)], [c.stcwReference, x.stcwReference],
        [c.vesselTypeScope, x.vesselTypeScope], [c.limitations, x.limitations], [c.notes, x.notes]]
        .filter(([, v]) => v).map(([k, v]) => <div key={k as string}><dt>{k}</dt><dd>{v}</dd></div>)}
    </dl>
    {x.reasons.length > 0 && <ul aria-label={c.reasons}>{x.reasons.map(r => <li key={r}>{say(c, 'reason_' + r)}</li>)}</ul>}
    {x.legacyCredentialId && <p data-state="moved">{c.movedFromCard}</p>}
    {x.supersedesCredentialId && <p>{c.renewalOf}</p>}
    {x.canEdit && <HrForm t={ctx.t} id={`person-credential-edit-${x.id}`} label={c.edit} submit={c.saveDraft} disabled={disabled} fields={fields(c, types, x)}
      onSubmit={v => void run(hrCommand('PUT', `person-credentials/${id}`, { expectedVersion: x.version, ...body(v) }))}/>}
    {x.state === 'Draft' && (x.canSubmit
      ? <Button type="button" disabled={disabled} onClick={() => step('submit', { reason: null })}>{c.submit}</Button>
      : x.submitBlockers.length > 0 && <div data-state="blocked"><p>{c.submitBlocked}</p><ul>{x.submitBlockers.map(b => <li key={b}>{say(c, 'field_' + b.split(':')[0])}: {say(c, 'blocker_' + (b.split(':')[1] ?? b))}</li>)}</ul></div>)}
    {x.canRenew && <Button type="button" variant="outline" disabled={disabled} onClick={() => step('renew', { reason: null }, true)}>{c.renew}</Button>}
    {x.canEdit && <HrForm t={ctx.t} id={`person-credential-cancel-${x.id}`} label={c.cancel} submit={c.cancel} disabled={disabled}
      fields={[{ name: 'reason', label: c.reason, required: true, max: 500 }]} onSubmit={v => step('cancel', { reason: v.reason })}/>}
    <CredentialFiles ctx={ctx} detail={data}/>
    {x.state === 'Submitted' && <section aria-label={c.verifyTitle}><h5>{c.verifyTitle}</h5><p>{c.verifyHint}</p>
      {data.verifyBlockers.length > 0 && <ul data-state="blocked">{data.verifyBlockers.map(b => <li key={b}>{say(c, 'verify_' + b)}</li>)}</ul>}
      {x.canVerify && x.evidenceFileId && <HrForm t={ctx.t} id={`person-credential-verify-${x.id}`} label={c.verify} submit={c.recordDecision} disabled={disabled} fields={[
        { name: 'decision', label: c.decision, kind: 'select', required: true, options: [['Verified', c.decision_Verified], ['Rejected', c.decision_Rejected], ['Inconclusive', c.decision_Inconclusive]] },
        { name: 'reasonCode', label: c.reasonCode, kind: 'select', options: data.rejectReasons.map(r => [r, say(c, 'reject_' + r)] as const) },
        { name: 'rationale', label: c.rationale, required: true, max: 500 }]}
        onSubmit={v => void run(hrCommand('POST', `person-credentials/${id}/verifications`, { expectedVersion: x.version, credentialRevision: x.revision, decision: v.decision,
          reasonCode: v.decision === 'Rejected' ? v.reasonCode : null, rationale: v.rationale, evidenceFileId: x.evidenceFileId }))}/>}
    </section>}
    {data.verifications.length > 0 && <details><summary>{c.decisions}</summary><ul className="hr-list">{data.verifications.map(d =>
      <li key={d.id}>{say(c, 'decision_' + d.decision)}{d.reasonCode ? ` · ${say(c, 'reject_' + d.reasonCode)}` : ''} · {showTime(language, d.recordedAt, null, ctx.t)}</li>)}</ul></details>}
  </article>
}

function CredentialFiles({ ctx, detail }: { ctx: Ctx; detail: CredentialDetail }) {
  const { language, refresh, disabled } = ctx, c = credentialCopy[language], id = detail.credential.id
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState(''), input = useRef<HTMLInputElement>(null)
  const work = async (job: (csrf: string, signal: AbortSignal) => Promise<void>) => {
    if (busy || disabled) return
    setBusy(true); setNotice(c.fileBusy)
    const limit = new AbortController(), timer = setTimeout(() => limit.abort(), 120000)
    try {
      const s = await session(limit.signal)
      if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'identity_boundary_changed')
      await job(s.csrfToken, limit.signal)
    } catch (e) { setNotice(e instanceof ApiError && e.code === 'pdf_encrypted' ? businessProblemMessage(e.code) : e instanceof ApiError && e.code === 'file_upload_not_accepted' ? c.fileRefused : c.fileFailed) }
    finally { clearTimeout(timer); setBusy(false) }
  }
  const upload = (file: File | undefined) => {
    if (!file) return
    if (!detail.allowedTypes.includes(file.type) || file.size === 0 || file.size > detail.maxBytes) { setNotice(c.fileWrong); return }
    void work(async (csrf, signal) => { await sendCredentialFile(id, file, csrf, signal); setNotice(c.fileDone); refresh() })
  }
  const open = (row: CredentialFile) => void work(async (csrf, signal) => {
    const url = URL.createObjectURL(await openCredentialFile(id, row, csrf, signal)), link = document.createElement('a')
    link.href = url; link.download = row.name; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000); setNotice('')
  })
  return <section aria-label={c.fileTitle}><h5>{c.fileTitle}</h5>
    {!detail.filesAvailable && <p data-state="unavailable">{c.fileUnavailable}</p>}
    {detail.files.length === 0 ? <p data-state="empty">{c.fileNone}</p> : <ul className="hr-list">{detail.files.map(f => <li key={f.id} data-status={f.state}>
      {showTime(language, f.createdAt, null, ctx.t)} · {megabytes(f.length)} MB{f.current ? ` · ${c.fileCurrent}` : ''}
      {f.state === 'CleanTransport' && detail.canOpenFiles && <> <Button type="button" variant="outline" disabled={disabled || busy} onClick={() => open(f)}>{c.fileOpen}</Button></>}</li>)}</ul>}
    {detail.canUpload && <form className="form-sheet" aria-label={c.fileUpload} onSubmit={e => { e.preventDefault(); upload(input.current?.files?.[0]) }}>
      <div className="form-grid"><div className="form-field"><label htmlFor={`credential-file-${id}`}>{c.fileChoose}</label> <input ref={input} id={`credential-file-${id}`} type="file" accept={detail.allowedTypes.join(',')} disabled={disabled || busy}/></div></div>
      <p>{fill(c.fileLimit, { size: megabytes(detail.maxBytes) })}</p><Button type="submit" disabled={disabled || busy}>{c.fileUpload}</Button></form>}
    <p role="status">{notice}</p></section>
}

// PO-20261219-01 #1: the vessel crew card no longer declares documents in free text. It reads the person's documents and links to the
// person card, where they are entered and verified once for every assignment (ship or tug, also when the tug changes weekly).
export function CrewPersonCredentialSummary({ person, language }: { person: string; language: keyof typeof credentialCopy }) {
  const c = credentialCopy[language]
  const { data, error } = useHrData(`crew-person-credentials:${person}`, signal => credentialApi.list(person, signal))
  const href = `/app/people-workspace/${person}#person-credentials`
  const current = data?.items.filter(x => x.state !== 'Cancelled' && x.state !== 'Superseded') ?? []
  return <section aria-label={c.crewTitle} data-panel="person-credentials"><h3>{c.crewTitle}</h3><p>{c.crewHint}</p>
    {!data ? <p role="status" data-state={error ? 'error' : 'loading'}>{error ? c.fileFailed : c.fileBusy}</p>
      : current.length === 0 ? <p data-state="empty">{c.empty}</p>
      : <><p role="status">{fill(c.summary, { total: data.summary.total, critical: data.summary.critical, due: data.summary.renewalDue })}</p>
        <table className="hr-table"><thead><tr><th scope="col">{c.typeCode}</th><th scope="col">{c.number}</th><th scope="col">{c.expiryDate}</th><th scope="col">{c.status}</th></tr></thead>
        <tbody>{current.map(x => <tr key={x.id} data-alert={x.alertState}><td>{x.typeCode ?? '—'}</td><td><bdi>{x.number ?? '—'}</bdi></td>
          <td>{x.expiryKind === 'NoStatedExpiry' ? say(c, 'kind_NoStatedExpiry') : showDay(language, x.expiryDate)}</td><td><Badge c={c} x={x}/></td></tr>)}</tbody></table></>}
    <p><a href={href}>{c.openPerson}</a></p></section>
}
