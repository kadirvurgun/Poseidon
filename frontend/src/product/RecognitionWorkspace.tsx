import { DateTimeText } from '../components/DateTimeText'
import { useEffect, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { DefinitionPanel, patternText } from '../components/patterns'
import { ListGrid } from './ListGrid'
import { formHref } from './form-target'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { definitionCode } from './integration-definition-api'
import { contributionTypes, decodeNomination, decodeProgram, emptyNomination, emptyProgram, impactCategories, readRecognition, type Entry, type Nomination, type NominationContent, type Program, type ProgramContent, type Recognition } from './follow-up-api'
import { eventText, stateText, followUpCopyOf, useCommand, useOffline, usePageRoute, type FollowUpCopy } from './follow-up-view'
import { Choice, CommandStatus, DateField, day, Facts, Failed, StateBadge, tidy } from './FollowUpPageParts'
import { personName } from './management-review-view'
import { splitList } from './risk-api'
import { RiskField, RiskReason, reasonValid } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import './risk-workspace.css'
import { AboutNote } from '../components/patterns/AboutNote'

// recognition-review; 57.01 with RECOGNITION_ONLY. People nominate, another person decides. No points, money, ranking or machine assessment, and no
// number of nominations: in a small crew a number alone can point to a person. The server decides who may see a nomination.
// ?idea=IDEA-XXXXXXXX (IDEAS-RISK, idea-recognition): an accepted employee idea opens a nomination draft with the idea as its evidence reference.
type Route = { id: string | null; idea: string | null; invalid: boolean }
export function readRecognitionRoute(location: { pathname: string; search: string }): Route {
  const params = new URLSearchParams(location.search), id = params.get('id')?.toLowerCase() ?? null, idea = params.get('idea')
  const invalid = !/^\/app\/recognition-review\/?$/.test(location.pathname) || [...params.keys()].some(k => k !== 'id' && k !== 'idea') || params.getAll('id').length > 1 || params.getAll('idea').length > 1 ||
    id !== null && !isGuid(id) || idea !== null && !/^IDEA-[0-9A-F]{8}$/.test(idea)
  return { id: invalid ? null : id, idea: invalid ? null : idea, invalid }
}
const inside = /^\/app\/recognition-review(?:\/|$|\?)/, href = (id: string) => '/app/recognition-review?id=' + id
type Send = (method: 'POST' | 'PUT', path: string, body: unknown) => void
type Form = { kind: 'program'; record: Program | null } | { kind: 'nomination'; record: Nomination | null }

export function RecognitionWorkspace() {
  const [language, setLanguage] = useAppLanguage(), [{ id, idea, invalid }, go] = usePageRoute(inside, readRecognitionRoute), x = followUpCopyOf(language), { f, r: t } = x, title = x.titles.recognition, offline = useOffline()
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ data: Recognition } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [form, setForm] = useState<Form | null>(null)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  // UAT4 (B-13 follow-up): the session is read on its own, so the top context bar (fleet, company, role, sign out) stays when the data read fails.
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    readRecognition(signal).then(data => { if (!signal.aborted) { setFailed(null); setLoaded({ data }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [invalid, attempt])
  const command = useCommand(user?.csrfToken, answer => {
    const saved = answer && typeof answer === 'object' && 'nomineeId' in answer ? decodeNomination(answer) : decodeProgram(answer)
    setForm(null); setAttempt(n => n + 1); if (saved.id !== id) go(href(saved.id))
  })
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  // An accepted idea proposed for recognition: the nominator still chooses the program, the person and every answer.
  const [ideaClosed, setIdeaClosed] = useState(false)
  const send: Send = (method, path, body) => command.send(method, 'recognition/' + path, body, '')
  const data = loaded?.data, program = data?.programs.find(p => p.id === id), nomination = data?.nominations.find(n => n.id === id), busy = command.busy || offline || command.pending !== null, open = data?.programs.filter(p => p.state === 'PUBLISHED') ?? []
  const ideaForm = idea !== null && !ideaClosed && form === null && !!data?.canNominate && open.length > 0

  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="recognition-main"/>
    <main id="recognition-main" tabIndex={-1} className="risk-workspace" data-testid="recognition-review">
      <EnterprisePageHeader eyebrow={x.assurance} title={title} description={<span className="risk-gate-notice">{f.noticeRecog}</span>}/>
      <AboutNote><p data-state="CONFIDENTIAL">{f.confidential}</p></AboutNote>
      <CommandStatus command={command} offline={offline} x={x} reload={reload}/>
      {invalid ? <p role="alert">{x.t.invalidRoute}</p> : failed ? <Failed status={failed.status} x={x} reload={reload}/> : !data ? <p role="status">{t.loading}</p>
        : form?.kind === 'program' ? <ProgramForm record={form.record} data={data} x={x} busy={busy} onCancel={() => setForm(null)} send={send}/>
        : form?.kind === 'nomination' || ideaForm ? <NominationForm record={form?.kind === 'nomination' ? form.record : null} data={data} me={user?.actorId ?? null} x={x} busy={busy} onCancel={() => { setIdeaClosed(true); setForm(null) }} send={send} idea={form?.record ? null : idea}/>
        : <>
            {id && !program && !nomination && <p role="alert">{x.e.notFound}</p>}
            <section aria-label={f.nominations}><h2>{f.nominations}</h2>
              <ListGrid id="recognition-nominations" label={f.nominations} language={language} rows={data.nominations} rowKey={n => n.id} rowLabel={n => name(n.programCode, n.content.title)} activeKey={nomination?.id ?? null} emptyText={f.noNomination}
                onOpen={n => go(href(n.id))} openOnClick create={data.canNominate && open.length > 0 && { label: f.newNomination, blocked: offline ? t.offline : null, run: () => setForm({ kind: 'nomination', record: null }) }}
                columns={[{ key: 'title', header: t.fieldTitle, value: n => n.content.title }, { key: 'program', header: f.program, value: n => n.programCode, sortable: true },
                  { key: 'state', header: patternText('status', undefined, language), value: n => n.state, text: n => stateText(n.state, x), cell: n => <StateBadge state={n.state} x={x}/>, sortable: true }]}
                commands={[{ key: 'edit', kind: 'edit', hidden: n => !n.canEdit, disabledReason: () => offline ? t.offline : null, run: ([n]) => setForm({ kind: 'nomination', record: n }) },
                  { key: 'withdraw', kind: 'retire', selection: 'one', label: f.withdraw, hidden: n => !n.canWithdraw, run: ([n]) => go(formHref(href(n.id), 'recognition-decision')) }]}
                panel={nomination ? <DefinitionPanel key={`${nomination.id}:${nomination.version}`} title={name(nomination.programCode, nomination.content.title)} eyebrow={f.nominations} language={language} onClose={() => go('/app/recognition-review')}>
                  <NominationDetail record={nomination} data={data} x={x} busy={busy} send={send} onEdit={() => setForm({ kind: 'nomination', record: nomination })}/></DefinitionPanel> : null}/>
              {data.moreNominations && <p className="risk-note">{f.newestOnly}</p>}</section>
            <section aria-label={f.programs}><h2>{f.programs}</h2>
              <ListGrid id="recognition-programs" label={f.programs} language={language} rows={data.programs} rowKey={p => p.id} rowLabel={p => name(p.code, p.content.name)} activeKey={program?.id ?? null} emptyText={t.empty}
                onOpen={p => go(href(p.id))} openOnClick create={data.canManage && { label: f.newProgram, blocked: offline ? t.offline : null, run: () => setForm({ kind: 'program', record: null }) }}
                columns={[{ key: 'code', header: x.m.shortCode, value: p => p.code, sortable: true }, { key: 'name', header: x.i.name, value: p => p.content.name, sortable: true }, { key: 'company', header: x.m.company, value: p => p.company.name, sortable: true },
                  { key: 'period', header: x.s.period, value: p => p.content.periodStart, cell: p => p.content.periodStart && p.content.periodEnd ? <><DateTimeText value={p.content.periodStart} language={language}/> – <DateTimeText value={p.content.periodEnd} language={language}/></> : '—', sortable: true },
                  { key: 'state', header: patternText('status', undefined, language), value: p => p.state, text: p => stateText(p.state, x), cell: p => <StateBadge state={p.state} x={x}/>, sortable: true }]}
                commands={[{ key: 'edit', kind: 'edit', hidden: p => !p.canEdit, disabledReason: () => offline ? t.offline : null, run: ([p]) => setForm({ kind: 'program', record: p }) },
                  { key: 'close', kind: 'retire', selection: 'one', label: f.closeProgram, hidden: p => !p.canClose, run: ([p]) => go(formHref(href(p.id), 'recognition-decision')) }]}
                panel={program ? <DefinitionPanel key={`${program.id}:${program.version}`} title={name(program.code, program.content.name)} eyebrow={f.programs} language={language} onClose={() => go('/app/recognition-review')}>
                  <ProgramDetail record={program} data={data} x={x} busy={busy} send={send} onEdit={() => setForm({ kind: 'program', record: program })}/></DefinitionPanel> : null}/></section>
          </>}
    </main>
  </div>
}

const missingText = (code: string, x: FollowUpCopy) => {
  const names: Readonly<Record<string, string>> = { name: x.i.name, period: x.s.period, criteria: x.g.criteria, contribution_type: x.f.contribution, impact_category: x.f.impact, title: x.r.fieldTitle, description: x.e.actionDescription, occurred_on: x.f.occurredOn, evidence_reference: x.f.evidence, program_open: x.f.programClosed }
  return names[code] ?? code
}
const Missing = ({ codes, x }: { codes: string[]; x: FollowUpCopy }) => codes.length === 0 ? null : <><h3>{x.r.blockers}</h3><ul>{codes.map(c => <li key={c} data-missing={c}>{missingText(c, x)}</li>)}</ul></>
const History = ({ rows, data, x }: { rows: Entry[]; data: Recognition; x: FollowUpCopy }) => <details><summary>{x.r.revisions}</summary><ul>{rows.map(e => <li key={e.revision}>{e.revision} · {eventText(e.reasonCode, x)} · <StateBadge state={e.state} x={x}/> · {personName(e.actorId, data.people, x)} · {utc(e.savedAt)}
  {e.reason && <> · {e.reason}</>}</li>)}</ul></details>
type DetailProps<T> = { record: T; data: Recognition; x: FollowUpCopy; busy: boolean; send: Send; onEdit: () => void }

function ProgramDetail({ record: p, data, x, busy, send, onEdit }: DetailProps<Program>) {
  const [reason, setReason] = useState(''), ready = !busy && reasonValid(reason), expectedVersion = p.version, path = `programs/${p.id}`
  const decide = (decision: string) => send('POST', path + '/decision', { expectedVersion, decision, reason: reason.trim(), assessment: null, noConflict: false })
  return <><p><StateBadge state={p.state} x={x}/></p>
    <Facts x={x} rows={[[x.m.company, name(p.company.code, p.company.name)], [x.s.period, p.content.periodStart && p.content.periodEnd ? <><DateTimeText value={p.content.periodStart} language={x.language}/> – <DateTimeText value={p.content.periodEnd} language={x.language}/></> : null]]}/>
    <h3>{x.g.criteria}</h3>{!p.content.criteria.length ? <p>{x.t.notSet}</p> : <ul>{p.content.criteria.map(c => <li key={c}>{c}</li>)}</ul>}<Missing codes={p.missing} x={x}/>
    <EnterpriseActions>{p.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{x.r.edit}</Button>}{p.canSubmit && <Button disabled={busy} onClick={() => send('POST', path + '/submit', { expectedVersion })}>{x.r.submit}</Button>}</EnterpriseActions>
    {p.state === 'IN_REVIEW' && !p.canDecide && <p className="risk-note">{x.f.otherPerson}</p>}
    {(p.canDecide || p.canClose) && <div className="risk-decision" id="recognition-decision"><RiskReason value={reason} onChange={setReason} t={x.r}/><EnterpriseActions>
      {p.canDecide && <><Button disabled={!ready} onClick={() => decide('APPROVE')}>{x.f.publish}</Button><Button variant="outline" disabled={!ready} onClick={() => decide('RETURN')}>{x.r.returnAction}</Button></>}
      {p.canClose && <Button variant="outline" disabled={!ready} onClick={() => send('POST', path + '/close', { expectedVersion, reason: reason.trim() })}>{x.f.closeProgram}</Button>}</EnterpriseActions></div>}
    <History rows={p.history} data={data} x={x}/></>
}

function NominationDetail({ record: n, data, x, busy, send, onEdit }: DetailProps<Nomination>) {
  const { f } = x, [reason, setReason] = useState(''), [answers, setAnswers] = useState<(string | null)[]>(() => n.criteria.map(() => null)), [noConflict, setNoConflict] = useState(false)
  const c = n.content, ready = !busy && reasonValid(reason), expectedVersion = n.version, path = `nominations/${n.id}`, answered = noConflict && answers.every(a => a !== null)
  const decide = (decision: string) => send('POST', path + '/decision', { expectedVersion, decision, reason: reason.trim(), assessment: decision === 'RETURN' ? null : answers, noConflict })
  const met = (a: string) => a === 'MET' ? x.g.truth_TRUE : x.g.truth_FALSE
  return <><p><StateBadge state={n.state} x={x}/></p>
    <Facts x={x} rows={[[f.nominee, personName(n.nomineeId, data.people, x)], [f.nominator, personName(n.nominatorId, data.people, x)], [f.contribution, c.contributionType && word(f, 'ct_', c.contributionType)], [f.impact, c.impactCategory && word(f, 'im_', c.impactCategory)],
      [f.occurredOn, <DateTimeText value={c.occurredOn} language={x.language} empty={x.t.notSet}/>], [x.e.actionDescription, c.description], [f.evidence, c.evidenceReference && `${c.evidenceReference} (${f.notChecked})`], [f.machine, <span key="ai" data-state={n.aiImpact}>{f.notAvailable}</span>]]}/>
    <p className="risk-note">{x.m.personNote}</p><Missing codes={n.missing} x={x}/>
    <h3>{x.g.criteria}</h3><ul>{n.criteria.map((text, at) => <li key={text}>{text}{n.assessment[at] && <> · <strong data-assessment={n.assessment[at]}>{met(n.assessment[at])}</strong></>}</li>)}</ul>
    <EnterpriseActions>{n.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{x.r.edit}</Button>}{n.canSubmit && <Button disabled={busy} onClick={() => send('POST', path + '/submit', { expectedVersion })}>{x.r.submit}</Button>}</EnterpriseActions>
    {n.canDecide && n.criteria.map((text, at) => <Choice key={text} label={text} value={answers[at]} options={[['MET', x.g.truth_TRUE], ['NOT_MET', x.g.truth_FALSE]]} onChange={v => setAnswers(a => a.map((old, i) => i === at ? v : old))} x={x}/>)}
    {n.canDecide && <label className="risk-check"><input type="checkbox" checked={noConflict} onChange={e => setNoConflict(e.target.checked)}/> {f.noConflict}</label>}
    {(n.canDecide || n.canWithdraw) && <div className="risk-decision" id="recognition-decision"><RiskReason value={reason} onChange={setReason} t={x.r}/><EnterpriseActions>
      {n.canDecide && <><Button disabled={!ready || !answered} onClick={() => decide('APPROVE')}>{x.e.rd_APPROVE}</Button><Button variant="outline" disabled={!ready || !answered} onClick={() => decide('REJECT')}>{x.r.reject}</Button>
        <Button variant="outline" disabled={!ready || !noConflict} onClick={() => decide('RETURN')}>{x.r.returnAction}</Button></>}
      {n.canWithdraw && <Button variant="outline" disabled={!ready} onClick={() => send('POST', path + '/withdraw', { expectedVersion, reason: reason.trim() })}>{f.withdraw}</Button>}</EnterpriseActions></div>}
    <History rows={n.history} data={data} x={x}/></>
}

type FormProps<T> = { record: T | null; data: Recognition; x: FollowUpCopy; busy: boolean; onCancel: () => void; send: Send }
const Buttons = ({ x, busy, ready, onCancel, onSave }: { x: FollowUpCopy; busy: boolean; ready: boolean; onCancel: () => void; onSave: () => void }) =>
  <EnterpriseActions><Button variant="outline" disabled={busy} onClick={onCancel}>{x.r.cancel}</Button><Button disabled={busy || !ready} onClick={onSave}>{x.r.save}</Button></EnterpriseActions>

function ProgramForm({ record, data, x, busy, onCancel, send }: FormProps<Program>) {
  const [id] = useState(() => record?.id ?? crypto.randomUUID()), [company, setCompany] = useState(record?.company.id ?? (data.companies.length === 1 ? data.companies[0].id : null)), [code, setCode] = useState(record?.code ?? ''), [content, setContent] = useState<ProgramContent>(record?.content ?? emptyProgram())
  const [lines, setLines] = useState(content.criteria.join('\n')), set = (part: Partial<ProgramContent>) => setContent(c => ({ ...c, ...part })), criteria = [...new Set(splitList(lines))]
  const wrong = !!content.periodStart && !!content.periodEnd && content.periodEnd < content.periodStart
  return <section className="risk-panel risk-editor" aria-label={x.f.program}><h2>{record ? record.code : x.f.newProgram}</h2><p className="risk-note">{x.f.programHint}</p>
    {!record && <><Choice label={x.m.company} value={company} options={data.companies.map(c => [c.id, name(c.code, c.name)])} onChange={setCompany} x={x}/><RiskField label={x.m.shortCode} hint={x.m.shortCodeHint}><input value={code} maxLength={50} onChange={e => setCode(e.target.value)}/></RiskField></>}
    <RiskField label={x.i.name}><input value={content.name ?? ''} maxLength={200} onChange={e => set({ name: e.target.value })}/></RiskField>
    <DateField label={x.s.periodFrom} value={content.periodStart} onChange={periodStart => set({ periodStart })}/><DateField label={x.s.periodTo} value={content.periodEnd} min={content.periodStart ?? undefined} onChange={periodEnd => set({ periodEnd })}/>
    <RiskField label={x.g.criteria} hint={x.o.perLine}><textarea rows={5} value={lines} onChange={e => setLines(e.target.value)}/></RiskField>
    <Buttons x={x} busy={busy} ready={company !== null && definitionCode.test(code) && !wrong && criteria.length <= 10 && criteria.every(c => c.length <= 500)} onCancel={onCancel}
      onSave={() => send('PUT', `programs/${id}`, { expectedVersion: record?.version ?? 0, companyId: company, code, content: { ...content, name: tidy(content.name), criteria } })}/></section>
}

function NominationForm({ record, data, me, x, busy, onCancel, send, idea = null }: FormProps<Nomination> & { me: string | null; idea?: string | null }) {
  const { f } = x, [id] = useState(() => record?.id ?? crypto.randomUUID()), programs = data.programs.filter(p => p.state === 'PUBLISHED' || p.id === record?.programId), [program, setProgram] = useState(record?.programId ?? (programs.length === 1 ? programs[0].id : null))
  const [nominee, setNominee] = useState(record?.nomineeId ?? null), [content, setContent] = useState<NominationContent>(record?.content ?? (idea ? { ...emptyNomination(), contributionType: 'IMPROVEMENT', impactCategory: 'IMPROVE', evidenceReference: idea } : emptyNomination())), set = (part: Partial<NominationContent>) => setContent(c => ({ ...c, ...part })), chosen = programs.find(p => p.id === program)?.content
  return <section className="risk-panel risk-editor" aria-label={f.newNomination}><h2>{record ? name(record.programCode, record.content.title) : f.newNomination}</h2><p className="risk-note">{f.evidenceHint}</p>
    {!record && <><Choice label={f.program} value={program} options={programs.map(p => [p.id, name(p.code, p.content.name)])} onChange={setProgram} x={x}/>
      <Choice label={f.nominee} value={nominee} options={data.people.filter(p => p.id !== me).map(p => [p.id, personName(p.id, data.people, x)])} onChange={setNominee} x={x} hint={x.m.personNote}/></>}
    <Choice label={f.contribution} value={content.contributionType} options={contributionTypes.map(c => [c, word(f, 'ct_', c)])} onChange={contributionType => set({ contributionType })} x={x}/>
    <Choice label={f.impact} value={content.impactCategory} options={impactCategories.map(c => [c, word(f, 'im_', c)])} onChange={impactCategory => set({ impactCategory })} x={x}/>
    <RiskField label={x.r.fieldTitle}><input value={content.title ?? ''} maxLength={200} onChange={e => set({ title: e.target.value })}/></RiskField>
    <RiskField label={x.e.actionDescription}><textarea rows={5} maxLength={4000} value={content.description ?? ''} onChange={e => set({ description: e.target.value })}/></RiskField>
    <DateField label={f.occurredOn} value={content.occurredOn} min={chosen?.periodStart ?? undefined} max={day()} onChange={occurredOn => set({ occurredOn })}/>
    <RiskField label={f.evidence}><input value={content.evidenceReference ?? ''} maxLength={500} onChange={e => set({ evidenceReference: e.target.value })}/></RiskField>
    <Buttons x={x} busy={busy} ready={program !== null && nominee !== null} onCancel={onCancel}
      onSave={() => send('PUT', `nominations/${id}`, { expectedVersion: record?.version ?? 0, programId: program, nomineeId: nominee, content: { ...content, title: tidy(content.title), description: tidy(content.description), evidenceReference: tidy(content.evidenceReference) } })}/></section>
}
