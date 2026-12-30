import { useCallback, useEffect, useMemo, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { DateTimeText } from '../components/DateTimeText'
import type { GridColumn } from '../components/patterns'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { FormActionBar } from '../components/patterns'
import { StateMessage } from '../components/ui/state-message'
import type { Session } from './api'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { useOffline, usePageRoute } from './follow-up-view'
import { Facts, hrCopy, HrNotice, HrState, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import { opener, RecordGrid, savedColumn } from './OperationRecordGrids'
import { RecordHead } from './OperationRecordView'
import { recordHref, recordListHref, recordPageRoute, type RecordMode } from './operation-record-route'
import { PersonRef, usePersonLabels } from './person-directory'
import { Choice, DateInput, StepForm, TextInput } from './record-form'
import { useSession } from './record-session'
import {
  emptyContent, reviewReasoned, reviewStates, smsResults, smsReviewApi, smsSections,
  type AnswerStep, type SmsAnswer, type SmsContent, type SmsDueRow, type SmsEvidence, type SmsOptions, type SmsReview, type SmsReviewRow,
} from './sms-review-api'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-11, ISM Code 5.1.5: the Master's review of the safety management system. The list of every vessel with its due state comes first; a row opens
// the review. The Master writes and submits; the office acknowledges and answers each recommendation, and has no field that changes the Master's text.
const copy = localizedCopy('SmsReview_tsx_copy'), safety = localizedCopy('SafetyRecords_tsx_copy')
const base = '/app/master-sms-review', screen = 'master-sms-review', inside = /^\/app\/master-sms-review\/?(?:\?|$)/
const readRoute = (location: { pathname: string; search: string }) => recordPageRoute(screen, location)
type Words = (key: string) => string
// The words of this page first, then the shared words of the safety records. An unknown code stays visible as a code.
const wordsOf = (language: Locale): Words => key => (copy[language] as Record<string, string>)[key] ?? (safety[language] as Record<string, string>)[key] ?? key
// The reason and the missing part of a refusal in the words of this page.
const refusals = (language: Locale): HrCopy => ({ ...hrCopy[language], ...Object.fromEntries(Object.entries(copy[language]).filter(([k]) => k.startsWith('code_') || k.startsWith('mi_')).map(([k, v]) => [k.replace(/^mi_/, 'f_'), v])) })
const tones: Readonly<Record<string, BadgeTone>> = { SUBMITTED: 'info', ACKNOWLEDGED: 'info', ACCEPTED: 'info', CLOSED: 'info', RETURNED: 'warning', AWAITING: 'warning', COMPLETION_REPORTED: 'warning', CHANGED: 'warning', NEVER_REVIEWED: 'warning',
  OVERDUE: 'danger', DEFICIENT: 'danger', NO_INTERVAL: 'unknown', NOT_REVIEWED: 'unknown' }
const Mark = ({ w, state, prefix = 'st_' }: { w: Words; state: string; prefix?: string }) => <Badge tone={tones[state] ?? 'neutral'} data-status={state}>{w(prefix + state)}</Badge>

export function MasterSmsReviewWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = copy[language], w = wordsOf(language), t = hrCopy[language], offline = useOffline(), user = useSession()
  const [route, go] = usePageRoute(inside, readRoute)
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="sms-review-main"/>
    <main id="sms-review-main" tabIndex={-1} className="record-page" data-testid="master-sms-review">
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={c.intro}/>
      <AboutNote><p>{c.boundary}</p></AboutNote>{offline && <p role="status" data-state="OFFLINE">{t.offline}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={t.notFound}/>
        : route.record && route.vessel ? <ReviewPage key={route.record} language={language} w={w} user={user} offline={offline} vessel={route.vessel} record={route.record} mode={route.mode} go={go}/>
        : <ReviewList language={language} w={w} vessel={route.vessel} go={go}/>}
    </main>
  </div>
}

function ReviewList({ language, w, vessel, go }: { language: Locale; w: Words; vessel: string | null; go: (href: string) => void }) {
  const t = hrCopy[language], open = opener(base, go)
  const columns = useMemo<GridColumn<SmsReviewRow>[]>(() => {
    const x = wordsOf(language), none = hrCopy[language].notRecorded, count = (key: string, read: (r: SmsReviewRow) => number | null): GridColumn<SmsReviewRow> => ({ key, header: x(key), value: r => read(r) ?? '', cell: r => read(r) ?? none, sortable: true, align: 'end' })
    return [
      { key: 'period', header: x('period'), value: r => r.periodFrom ?? '', cell: r => r.contentHidden ? x('draftHidden') : r.periodFrom && r.periodTo ? <bdi>{r.periodFrom} – {r.periodTo}</bdi> : none, sortable: true },
      { key: 'state', header: x('status'), value: r => r.state, cell: r => <Mark w={x} state={r.state}/>, sortable: true, filter: { kind: 'select', options: reviewStates.map(value => ({ value, label: x('st_' + value) })) } },
      { key: 'reviewedOn', header: x('reviewedOn'), value: r => r.reviewedOn ?? '', cell: r => r.reviewedOn ?? none, sortable: true },
      count('deficiencies', r => r.deficiencies), count('recommendations', r => r.recommendations),
      { ...count('openActions', r => r.openActions + r.awaitingAnswer), defaultHidden: false /* overdue actions stay in sight */, cell: r => <>{r.openActions + r.awaitingAnswer}{r.overdueActions > 0 && <> <Badge tone="danger" data-status="OVERDUE">{x('st_OVERDUE')}: {r.overdueActions}</Badge></>}</> }, savedColumn(language)]
  }, [language])
  return <>
    <RecordGrid id={screen} label={w('title')} language={language} vessel={vessel} load={smsReviewApi.list} columns={columns} open={open} rowLabel={r => `${r.periodTo ?? t.notRecorded} · ${r.vesselCode}`} emptyText={t.empty} onVessel={v => go(`${base}?vessel=${v}`)}
      commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
        { key: 'withdraw', kind: 'delete', selection: 'one', label: w('a_WITHDRAW'), hidden: r => !r.canWithdraw, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
    <DueState language={language} w={w} vessel={vessel}/>
  </>
}
// Without an approved interval the company cannot say that a review is in time, so this page does not say it either.
function DueState({ language, w, vessel }: { language: Locale; w: Words; vessel: string | null }) {
  const t = hrCopy[language], list = useHrData<{ items: SmsDueRow[] }>(`due:${vessel ?? ''}`, signal => smsReviewApi.due(vessel, signal)), rows = list.data?.items ?? []
  if (list.error || rows.length === 0) return null
  return <section aria-label={w('dueLabel')} data-testid="sms-review-due"><h2>{w('dueLabel')}</h2>
    {rows.some(r => r.dueState === 'NO_INTERVAL') && <p role="note" data-state="NO_INTERVAL">{w('noIntervalHint')}</p>}
    <div className="record-scroll" role="region" aria-label={w('dueLabel')} tabIndex={0}><table className="ir-table">
      <thead><tr><th scope="col">{t.f_vesselId}</th>{['status', 'reviewedOn', 'dueOn', 'intervalDays'].map(k => <th key={k} scope="col">{w(k)}</th>)}</tr></thead>
      <tbody>{rows.map(r => <tr key={r.id} data-vessel={r.vesselId}><td><bdi>{r.vesselCode} · {r.vesselName}</bdi></td><td><Mark w={w} state={r.dueState}/></td><td>{r.lastReviewedOn ?? t.notRecorded}</td><td>{r.dueOn ?? t.notRecorded}</td><td>{r.intervalDays ?? t.notRecorded}</td></tr>)}</tbody>
    </table></div>
  </section>
}

type PageProps = { language: Locale; w: Words; user: Session | null; offline: boolean; vessel: string; record: string; mode: RecordMode; go: (href: string) => void }
function ReviewPage({ language, w, user, offline, vessel, record, mode, go }: PageProps) {
  const t = useMemo(() => refusals(language), [language]), fresh = record === 'new', [reload, setReload] = useState(0), again = () => setReload(n => n + 1)
  const data = useHrData<SmsReview | null>(`${record}:${reload}`, signal => fresh ? Promise.resolve(null) : smsReviewApi.read(vessel, record, signal)), review = data.data
  const options = useHrData<SmsOptions>(`options:${vessel}`, signal => smsReviewApi.options(vessel, signal)).data
  const href = (id: string, next: RecordMode = 'view') => recordHref(base, window.location.search, vessel, id, next), back = recordListHref(base, window.location.search)
  // A saved form opens the record; a step reads the record again.
  const done = useCallback((id: string, to?: (id: string) => string) => { setReload(n => n + 1); if (to) go(to(id)) }, [go, setReload])
  const cmd = useHrCommand(user, offline, done, smsReviewApi.send), disabled = offline || cmd.busy
  if (!fresh && (data.loading || data.error)) return <><RecordHead language={language} nav={{ back, go }} title={w('title')}/><HrState t={t} loading={data.loading} error={data.error} retry={again}/></>
  const editing = fresh || mode === 'edit' && review?.canSave === true
  return <article aria-label={w('title')}>
    <RecordHead language={language} nav={{ back, go }} title={<>{w('title')}{review && <> · <bdi>{review.vesselCode}</bdi></>}</>} badges={review && <><Mark w={w} state={review.state}/><Badge tone="neutral">{w('edition')} {review.edition}</Badge></>}
      edit={!editing && review?.canSave ? () => go(href(review.id, 'edit')) : null}/>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={again}/>
    {editing ? <ReviewForm key={review?.version ?? 'new'} language={language} onCancel={() => go(review ? href(review.id) : back)} w={w} t={t} review={review} options={options} disabled={disabled} onSave={content => void cmd.run(review ? smsReviewApi.save(review, content) : smsReviewApi.create(vessel, content), id => href(id))}/>
      : review && <ReviewView language={language} w={w} t={t} review={review} options={options} disabled={disabled} removing={mode === 'remove'} self={user?.actorId ?? null} run={c => void cmd.run(c)}/>}
  </article>
}

type ViewProps = { language: Locale; w: Words; t: HrCopy; options: SmsOptions | null; disabled: boolean; self: string | null }
function ReviewView({ language, w, t, review, options, disabled, removing, self, run }: ViewProps & { review: SmsReview; removing: boolean; run: (command: ReturnType<typeof smsReviewApi.step>) => void }) {
  const person = (id: string) => <PersonRef id={id} self={self} locale={language}/>, steps = removing ? review.steps.filter(s => s === 'WITHDRAW') : review.steps
  const documentText = (id: string) => { const d = review.documents.find(x => x.id === id), text = d?.label ? [d.label, d.title].filter(Boolean).join(' · ') : w('es_UNAVAILABLE'); return d?.href ? <a href={d.href}>{text}</a> : text }
  return <>
    {review.contentHidden && <p role="note" data-state="DRAFT_HIDDEN">{w('draftHiddenHint')}</p>}
    <Facts items={[[t.f_vesselId, <bdi key="v">{review.vesselCode} · {review.vesselName}</bdi>], [w('period'), review.content.periodFrom && review.content.periodTo ? `${review.content.periodFrom} – ${review.content.periodTo}` : t.notRecorded],
      [w('reviewedOn'), review.reviewedOn ?? t.notRecorded], [w('a_CREATE'), <span key="c">{person(review.createdBy)} · <DateTimeText value={review.createdAt}/></span>]]}/>
    {review.missing.length > 0 && <section aria-label={w('missing')} data-testid="sms-review-missing"><h3>{w('missing')}</h3><ul>{review.missing.map(m => <li key={m} data-missing={m}>{w('mi_' + m)}</li>)}</ul></section>}
    {steps.map(s => <StepForm key={s + review.version} name={s} label={w('a_' + s)} note={s === 'SUBMIT' ? w('submitHint') : undefined} reason={reviewReasoned.includes(s) ? t.f_reason : null} reasonHint={t.reasonHint}
      disabled={disabled} blocked={s === 'SUBMIT' && review.missing.length > 0} onRun={reason => run(smsReviewApi.step(review, s, reason))}/>)}
    {(!review.contentHidden || review.editions.length > 0) && <Written w={w} t={t} content={review.content}/>}
    <section aria-label={w('recommendations')}><h3>{w('recommendations')}</h3>{review.content.recommendations.length === 0 ? <p>{t.none}</p> : <ul className="record-list">{review.content.recommendations.map(r => {
      const answer = review.actions.find(a => a.id === r.id), finding = review.content.findings.find(f => f.id === r.findingId)
      return <li key={r.id} data-recommendation={r.id}><strong>{w('s_' + r.section)}</strong> {answer && <Mark w={w} state={answer.state}/>} {answer?.overdue && <Mark w={w} state="OVERDUE"/>}
        <p className="record-text">{r.text ?? t.notRecorded}</p>{finding && <p>{w('linkedFinding')}: {finding.text ?? t.notRecorded}</p>}{r.documentId && <p>{w('document')}: {documentText(r.documentId)}</p>}
        {answer?.ownerId && <p>{w('owner')}: {person(answer.ownerId)} · {w('dueOn')}: {answer.dueOn}</p>}
        {answer?.steps.map(s => <AnswerForm key={s + answer.version} w={w} t={t} step={s} answer={answer} options={options} disabled={disabled} language={language} self={self} onRun={(reason, owner, due, doc, proof) => run(smsReviewApi.answer(review, answer, s, reason, owner, due, doc, proof))}/>)}
        {answer && answer.history.length > 0 && <details><summary>{w('history')}</summary><ul className="record-list">{answer.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · {person(h.actorId)} · <DateTimeText value={h.savedAt}/>
          {h.reason && <p className="record-text">{h.reason}</p>}{h.ownerId && <p>{w('owner')}: {person(h.ownerId)} · {w('dueOn')}: {h.dueOn}</p>}{h.documentId && <p>{w('document')}: {documentText(h.documentId)}</p>}{h.evidence && <p data-proof={h.evidence.state}>{w('proofRecord')}: <Linked w={w} e={h.evidence}/></p>}</li>)}</ul></details>}
      </li> })}</ul>}</section>
    <section aria-label={w('evidence')}><h3>{w('evidence')}</h3>{review.evidence.length === 0 ? <p>{t.none}</p> : <ul className="record-list">{review.evidence.map(e => <li key={e.kind + e.id} data-evidence={e.state}>
      <Linked w={w} e={e}/></li>)}</ul>}</section>
    {review.editions.length > 0 && <section aria-label={w('editions')}><h3>{w('editions')}</h3>{review.editions.map(e => <details key={e.edition + e.submittedAt} data-edition={e.edition}><summary>{w('edition')} {e.edition} · <DateTimeText value={e.submittedAt}/></summary>
      <p>{person(e.submittedBy)}</p><Written w={w} t={t} content={e.content}/><ul className="record-list">{e.content.recommendations.map(r => <li key={r.id}><strong>{w('s_' + r.section)}</strong><p className="record-text">{r.text}</p></li>)}</ul></details>)}</section>}
    <details><summary>{w('history')}</summary><ul className="record-list">{review.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · {w('edition')} {h.edition} · {person(h.actorId)} · <DateTimeText value={h.savedAt}/>{h.reason && <p className="record-text">{h.reason}</p>}</li>)}</ul></details>
  </>
}
const Linked = ({ w, e }: { w: Words; e: SmsEvidence }) => <>{w('ev_' + e.kind)}: {e.label === null ? w('es_UNAVAILABLE') : e.href ? <a href={e.href}>{e.label}</a> : <bdi>{e.label}</bdi>} {e.state === 'CHANGED' && <Mark w={w} state="CHANGED" prefix="es_"/>}</>
// What the Master wrote: every section, also the ones without an answer.
function Written({ w, t, content }: { w: Words; t: HrCopy; content: SmsContent }) {
  return <section aria-label={w('section')}><ul className="record-list">{smsSections.map(code => {
    const s = content.sections.find(x => x.code === code)
    return <li key={code} data-section={code}><strong>{w('s_' + code)}</strong> {s?.result ? <Mark w={w} state={s.result} prefix="r_"/> : <Badge tone="unknown" data-status="UNANSWERED">{w('notAnswered')}</Badge>}
      {s?.companyReference && <p>{w('companyReference')}: {s.companyReference}</p>}{s?.remarks && <p className="record-text">{s.remarks}</p>}{content.findings.filter(f => f.section === code).map(f => <p key={f.id} className="record-text" data-finding={f.id}>{w('finding')}: {f.text ?? t.notRecorded}</p>)}</li> })}</ul>
    <h3>{w('conclusion')}</h3><p className="record-text">{content.conclusion ?? t.notRecorded}</p></section>
}

function AnswerForm({ w, t, step, answer, options, disabled, language, self, onRun }: ViewProps & { step: AnswerStep; answer: SmsAnswer; onRun: (reason: string, owner: string | null, due: string | null, document: string | null, proof: SmsEvidence | null) => void }) {
  const assigns = step === 'ACCEPT' || step === 'REASSIGN', people = assigns ? options?.people.filter(p => p.canOwn) ?? [] : [], label = usePersonLabels(people.map(p => p.id), { self, locale: language })
  const [owner, setOwner] = useState<string | null>(step === 'REASSIGN' ? answer.ownerId : null), [due, setDue] = useState<string | null>(step === 'REASSIGN' ? answer.dueOn : null), [document, setDocument] = useState<string | null>(null), [proof, setProof] = useState<string | null>(null), records = options?.evidence ?? []
  return <StepForm name={step} label={w('a_' + step)} reason={step === 'REPORT' ? w('proof') : t.f_reason} reasonHint={t.reasonHint} disabled={disabled} note={step === 'REPORT' ? w('proofHint') : undefined} blocked={assigns && (!owner || !due) || step === 'REPORT' && !document && !proof}
    onRun={reason => onRun(reason ?? '', assigns ? owner : null, assigns ? due : null, document, records.find(e => e.kind + e.id === proof) ?? null)}>
    {assigns && <><Choice label={w('owner')} value={owner} onChange={setOwner} required empty={t.choose} options={people.map(p => [p.id, label(p.id)])}/><DateInput label={w('dueOn')} value={due} onChange={setDue} required/></>}
    {step === 'REPORT' && <><Choice label={w('document')} value={document} onChange={setDocument} empty={t.none} options={(options?.documents ?? []).map(d => [d.id, [d.label, d.title].filter(Boolean).join(' · ')])}/>
      <Choice label={w('proofRecord')} value={proof} onChange={setProof} empty={t.none} options={records.map(e => [e.kind + e.id, `${w('ev_' + e.kind)}: ${e.label ?? e.id.slice(0, 8)}`])}/></>}
  </StepForm>
}

function ReviewForm({ language, w, t, review, options, disabled, onCancel, onSave }: { language: Locale; w: Words; t: HrCopy; review: SmsReview | null; options: SmsOptions | null; disabled: boolean; onCancel: () => void; onSave: (content: SmsContent) => void }) {
  const [v, setV] = useState<SmsContent>(review?.content ?? emptyContent), set = (next: Partial<SmsContent>) => setV(old => ({ ...old, ...next }))
  // The company decided about these: they stay as they were written, with the finding they refer to.
  const decided = new Set((review?.actions ?? []).filter(a => ['DECLINED', 'ACCEPTED', 'COMPLETION_REPORTED', 'CLOSED'].includes(a.state)).map(a => a.id)), kept = new Set(v.recommendations.filter(r => decided.has(r.id)).map(r => r.findingId))
  const answer = (code: typeof smsSections[number], next: object) => { const old = v.sections.find(s => s.code === code) ?? { code, result: null, companyReference: null, remarks: null }
    set({ sections: smsSections.flatMap(k => k === code ? [{ ...old, ...next }] : v.sections.filter(s => s.code === k)) }) }
  // Linked records that the writer may not open any more stay linked; they are offered as "not visible".
  const offered = [...(options?.evidence ?? []), ...(review?.evidence ?? []).filter(e => !options?.evidence.some(o => o.kind === e.kind && o.id === e.id))]
  return <form className="entry-form" aria-label={w('title')} onSubmit={e => { e.preventDefault(); onSave(v) }}>
    <div className="entry-form__columns"><DateInput label={w('periodFrom')} value={v.periodFrom} onChange={periodFrom => set({ periodFrom })} max={v.periodTo ?? undefined} disabled={disabled}/><DateInput label={w('periodTo')} value={v.periodTo} onChange={periodTo => set({ periodTo })} min={v.periodFrom ?? undefined} disabled={disabled}/></div>
    {smsSections.map(code => {
      const s = v.sections.find(x => x.code === code), findings = v.findings.filter(f => f.section === code)
      return <fieldset key={code} data-section={code} disabled={disabled}><legend>{w('s_' + code)}</legend>
        <div className="entry-form__columns"><Choice label={w('result')} value={s?.result ?? null} onChange={result => answer(code, { result })} empty={w('notAnswered')} options={smsResults.map(r => [r, w('r_' + r)])}/>
          <TextInput label={w('companyReference')} value={s?.companyReference ?? null} onChange={companyReference => answer(code, { companyReference })} max={200}/></div>
        <TextInput label={w('remarks')} value={s?.remarks ?? null} onChange={remarks => answer(code, { remarks })} area/>
        {findings.map(f => <div key={f.id} data-finding={f.id}><TextInput label={w('finding')} value={f.text} onChange={text => set({ findings: v.findings.map(x => x.id === f.id ? { ...x, text } : x) })} area disabled={kept.has(f.id)} hint={kept.has(f.id) ? w('decidedHint') : undefined}/>
          <Button type="button" size="sm" variant="outline" disabled={kept.has(f.id)} onClick={() => set({ findings: v.findings.filter(x => x.id !== f.id), recommendations: v.recommendations.map(r => r.findingId === f.id ? { ...r, findingId: null } : r) })}>{w('remove')}</Button></div>)}
        {v.recommendations.filter(r => r.section === code).map(r => {
          const locked = decided.has(r.id), patch = (next: object) => set({ recommendations: v.recommendations.map(x => x.id === r.id ? { ...x, ...next } : x) })
          const documents = [...(options?.documents ?? []), ...(review?.documents ?? []).filter(d => d.id === r.documentId && !options?.documents.some(o => o.id === d.id))]
          return <div key={r.id} data-recommendation={r.id}><TextInput label={w('recommendation')} value={r.text} onChange={text => patch({ text })} area disabled={locked} hint={locked ? w('decidedHint') : undefined}/>
            <div className="entry-form__columns"><Choice label={w('linkedFinding')} value={r.findingId} onChange={findingId => patch({ findingId })} empty={t.none} disabled={locked} options={findings.map((f, i) => [f.id, `${i + 1}. ${(f.text ?? t.notRecorded).slice(0, 60)}`])}/>
              <Choice label={w('document')} value={r.documentId} onChange={documentId => patch({ documentId })} empty={t.none} disabled={locked} options={documents.map(d => [d.id, d.label ? [d.label, d.title].filter(Boolean).join(' · ') : w('es_UNAVAILABLE')])}/></div>
            <Button type="button" size="sm" variant="outline" disabled={locked} onClick={() => set({ recommendations: v.recommendations.filter(x => x.id !== r.id) })}>{w('remove')}</Button></div> })}
        <EnterpriseActions aria-label={w('s_' + code)}><Button type="button" size="sm" variant="outline" disabled={v.findings.length >= 100} onClick={() => set({ findings: [...v.findings, { id: crypto.randomUUID(), section: code, text: null }] })}>{w('addFinding')}</Button>
          <Button type="button" size="sm" variant="outline" disabled={v.recommendations.length >= 100} onClick={() => set({ recommendations: [...v.recommendations, { id: crypto.randomUUID(), section: code, text: null, findingId: null, documentId: null }] })}>{w('addRecommendation')}</Button></EnterpriseActions>
      </fieldset> })}
    <fieldset disabled={disabled} data-testid="sms-review-evidence"><legend>{w('evidence')}</legend><p>{w('evidenceHint')}</p>{options?.truncated && <p role="note" data-state="truncated">{t.truncated}</p>}{offered.length === 0 && <p>{w('evidenceEmpty')}</p>}
      {offered.map(e => <label key={e.kind + e.id} className="entry-form__check"><input type="checkbox" checked={v.evidence.some(x => x.kind === e.kind && x.id === e.id)}
        onChange={x => set({ evidence: x.target.checked ? [...v.evidence, { kind: e.kind, id: e.id, section: null, revision: null }] : v.evidence.filter(o => o.kind !== e.kind || o.id !== e.id) })}/><span>{w('ev_' + e.kind)}: {e.label ?? w('es_UNAVAILABLE')}</span></label>)}</fieldset>
    <TextInput label={w('conclusion')} value={v.conclusion} onChange={conclusion => set({ conclusion })} area disabled={disabled}/>
    {/* PO6-D form action standard: Cancel · Save at the bottom right; Cancel drops the unsaved text and goes back to the review or the list. */}
    <FormActionBar language={language} label={w('title')} onCancel={onCancel} saveDisabled={disabled}/>
  </form>
}
