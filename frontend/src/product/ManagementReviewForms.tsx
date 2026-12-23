import { useState } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { attendanceDispositions, commitmentCategories, conclusions, decisionKinds, emptyCommitment, finishDispositions, inputKinds, nextKey, reviewKinds, type ReviewAction, type AgendaItem, type Commitment, type DecisionContent, type InputRef,
  type MinutesContent, type Person, type PlanContent, type Review, type ReviewFact, type ReviewOptions } from './management-review-api'
import { actionName, agendaName, outcomeName, personName, type ReviewCopy } from './management-review-view'
import { textOrNull } from './risk-api'
import { RiskField, RiskReason, reasonValid } from './RiskWorkspaceParts'
import { name, word } from './technical-screens-view'
import { seedText } from '../lib/seed-text'

// Every field of a draft may stay empty; the server lists what an approval would still need. No answer is preset.
type FormProps = { x: ReviewCopy; busy: boolean; onCancel: () => void }
const tidy = (value: string | null) => value === null ? null : textOrNull(value.trim())
const local = (instant: string | null) => instant === null ? '' : new Date(instant).toISOString().slice(0, 16)
const instant = (value: string) => value ? `${value.slice(0, 16)}:00Z` : null

function Choice({ label, value, options, onChange, x, disabled }: { label: string; value: string | null; options: readonly (readonly [string, string])[]; onChange: (value: string | null) => void; x: ReviewCopy; disabled?: boolean }) {
  return <RiskField label={label}><select value={value ?? ''} disabled={disabled} onChange={e => onChange(textOrNull(e.target.value))}><option value="">{x.t.notSet}</option>{options.map(([id, text]) => <option key={id} value={id}>{text}</option>)}</select></RiskField>
}
// A stored person who is no longer a member stays selectable so that saving another field does not remove the name.
const peopleOf = (options: ReviewOptions | undefined, record: Review, x: ReviewCopy, ...stored: (string | null)[]) => {
  const known: Person[] = [...(options?.people ?? [])]; for (const id of stored) if (id && !known.some(p => p.id === id)) known.push(record.people.find(p => p.id === id) ?? { id, roles: [] })
  return known.map(p => [p.id, personName(p.id, known, x)] as const)
}
const Save = ({ x, busy, ready = true, onCancel, onSave }: FormProps & { ready?: boolean; onSave: () => void }) =>
  <EnterpriseActions><Button variant="outline" disabled={busy} onClick={onCancel}>{x.r.cancel}</Button><Button disabled={busy || !ready} onClick={onSave}>{x.r.save}</Button></EnterpriseActions>

export function ReviewCreate({ options, x, busy, onCancel, onSave }: FormProps & { options: ReviewOptions; onSave: (body: Record<string, unknown>) => void }) {
  const { m } = x, [id] = useState(() => crypto.randomUUID()), [c, set] = useState({ companyId: options.companies.length === 1 ? options.companies[0].id : '', reviewNo: '', kind: '', title: '', periodFrom: '', periodTo: '' }), [reason, setReason] = useState('')
  const patch = (part: Partial<typeof c>) => set(current => ({ ...current, ...part })), ordered = !c.periodFrom || !c.periodTo || c.periodFrom <= c.periodTo
  const ready = Object.values(c).every(v => v.trim()) && ordered && (reason.trim() ? reasonValid(reason) : c.kind !== 'EXTRAORDINARY')
  return <section className="risk-panel risk-editor" aria-label={m.newReview}><h2>{m.newReview}</h2>
    <Choice label={m.company} value={c.companyId} x={x} options={options.companies.map(v => [v.id, name(v.code, v.name)])} onChange={v => patch({ companyId: v ?? '' })}/>
    <RiskField label={m.reviewNo}><input value={c.reviewNo} maxLength={50} required onChange={e => patch({ reviewNo: e.target.value })}/></RiskField>
    <Choice label={x.e.actionKind} value={c.kind} x={x} options={reviewKinds.map(k => [k, word(m, 'k_', k)])} onChange={v => patch({ kind: v ?? '' })}/>
    <RiskField label={x.r.fieldTitle}><input value={c.title} maxLength={200} required onChange={e => patch({ title: e.target.value })}/></RiskField>
    <RiskField label={x.s.periodFrom}><input type="date" value={c.periodFrom} required onChange={e => patch({ periodFrom: e.target.value })}/></RiskField>
    <RiskField label={x.s.periodTo}><input type="date" value={c.periodTo} required onChange={e => patch({ periodTo: e.target.value })}/></RiskField>
    <RiskReason value={reason} onChange={setReason} t={x.r}/>
    {!ordered && <p role="alert">{x.o.windowInvalid}</p>}
    <Save x={x} busy={busy} ready={ready} onCancel={onCancel} onSave={() => onSave({ id, ...c, reviewNo: c.reviewNo.trim(), title: c.title.trim(), reason: textOrNull(reason.trim()) })}/>
  </section>
}

export function PlanEditor({ content, record, options, x, busy, onCancel, onSave }: FormProps & { content: PlanContent; record: Review; options?: ReviewOptions; onSave: (content: PlanContent) => void }) {
  const { m } = x, [c, setContent] = useState(() => structuredClone(content)), set = (patch: Partial<PlanContent>) => setContent(current => ({ ...current, ...patch }))
  const people = peopleOf(options, record, x, content.chairId, ...content.participantIds, ...content.agenda.map(a => a.ownerId)), ordered = !c.meetingFrom || !c.meetingTo || Date.parse(c.meetingFrom) < Date.parse(c.meetingTo)
  const item = (key: string, patch: Partial<AgendaItem>) => set({ agenda: c.agenda.map(a => a.key === key ? { ...a, ...patch } : a) })
  const offered = [...(options?.inputs ?? []), ...record.inputs.filter(i => !options?.inputs.some(o => o.kind === i.kind && o.id === i.id))]
  // The agenda items the company rule asks for are added with their own code, so that the plan can be submitted.
  const wanted = (record.rules.find(v => v.kind === 'GOVERNANCE_REVIEW_POLICY')?.items ?? []).filter(i => c.agenda.every(a => a.key !== i.key))
  const same = (a: InputRef, b: InputRef) => a.kind === b.kind && a.id === b.id
  return <><h3>{m.plan}</h3><p className="risk-note">{m.personNote}</p>
    <RiskField label={`${m.meetingFrom} (UTC)`}><input type="datetime-local" value={local(c.meetingFrom)} onChange={e => set({ meetingFrom: instant(e.target.value) })}/></RiskField>
    <RiskField label={`${m.meetingTo} (UTC)`}><input type="datetime-local" value={local(c.meetingTo)} onChange={e => set({ meetingTo: instant(e.target.value) })}/></RiskField>
    <Choice label={m.chair} value={c.chairId} x={x} options={people} onChange={chairId => set({ chairId })}/>
    <fieldset className="risk-rating"><legend>{m.participants}</legend>{people.map(([id, text]) => <label key={id} className="risk-check"><input type="checkbox" checked={c.participantIds.includes(id)}
      onChange={e => set({ participantIds: e.target.checked ? [...c.participantIds, id] : c.participantIds.filter(p => p !== id) })}/>{text}</label>)}</fieldset>
    <h4>{m.agenda}</h4><p className="risk-note">{m.noSafety}</p>{options?.inputsTruncated && <p className="risk-note">{m.inputsTruncated}</p>}
    {c.agenda.map(a => <fieldset key={a.key} className="risk-rating"><legend>{m.agendaItem} {a.key}</legend>
      <RiskField label={x.r.fieldTitle}><input value={a.title ?? ''} maxLength={200} onChange={e => item(a.key, { title: textOrNull(e.target.value) })}/></RiskField>
      <Choice label={x.e.owner} value={a.ownerId} x={x} options={people} onChange={ownerId => item(a.key, { ownerId })}/>
      <RiskField label={m.expectedOutput}><textarea rows={2} value={a.expectedOutput ?? ''} maxLength={4000} onChange={e => item(a.key, { expectedOutput: textOrNull(e.target.value) })}/></RiskField>
      {a.inputs.length > 0 && <ul aria-label={m.inputs}>{a.inputs.map(link => { const found = offered.find(i => same(i, link)), text = `${x.input[link.kind]} · ${name(found?.label, found?.title)}`
        return <li key={link.kind + link.id}>{text} <Button variant="outline" size="sm" aria-label={`${x.r.remove}: ${text}`} onClick={() => item(a.key, { inputs: a.inputs.filter(i => !same(i, link)) })}>{x.r.remove}</Button></li> })}</ul>}
      <RiskField label={`${m.inputs} · ${x.r.addLink}`}><select value="" disabled={a.inputs.length >= 50} onChange={e => { const found = offered.find(i => i.kind + ':' + i.id === e.target.value); if (found) item(a.key, { inputs: [...a.inputs, { kind: found.kind, id: found.id }] }) }}>
        <option value="">{x.t.notSet}</option>{inputKinds.map(kind => { const rows = offered.filter(i => i.kind === kind && !a.inputs.some(l => same(l, i)))
          return rows.length > 0 && <optgroup key={kind} label={x.input[kind]}>{rows.map(i => <option key={i.id} value={kind + ':' + i.id}>{name(i.label, i.title)}</option>)}</optgroup> })}</select></RiskField>
      <Button variant="outline" size="sm" onClick={() => set({ agenda: c.agenda.filter(v => v.key !== a.key) })}>{x.r.remove}: {a.key}</Button></fieldset>)}
    {c.agenda.length < 100 && wanted.length > 0 && <EnterpriseActions aria-label={x.m.requiredAgenda}>{wanted.map(i => <Button key={i.key} variant="outline" onClick={() => set({ agenda: [...c.agenda, { key: i.key, title: i.text, ownerId: null, expectedOutput: null, inputs: [] }] })}>{x.m.requiredAgenda}: {seedText(i.text) ?? i.key}</Button>)}</EnterpriseActions>}
    {c.agenda.length < 100 && <EnterpriseActions><Button variant="outline" onClick={() => set({ agenda: [...c.agenda, { key: nextKey('A', [...content.agenda, ...c.agenda].map(a => a.key)), title: null, ownerId: null, expectedOutput: null, inputs: [] }] })}>{m.addAgenda}</Button></EnterpriseActions>}
    {!ordered && <p role="alert">{x.o.windowInvalid}</p>}
    <Save x={x} busy={busy} ready={ordered} onCancel={onCancel} onSave={() => onSave({ ...c, agenda: c.agenda.map(a => ({ ...a, title: tidy(a.title), expectedOutput: tidy(a.expectedOutput) })) })}/></>
}

export function MinutesEditor({ content, x, busy, onCancel, onSave }: FormProps & { content: MinutesContent; onSave: (content: MinutesContent) => void }) {
  const { m } = x, [c, setContent] = useState(content), set = (patch: Partial<MinutesContent>) => setContent(current => ({ ...current, ...patch }))
  const long = (label: string, key: 'summary' | 'limitations' | 'noDecisionReason') => <RiskField label={label}><textarea rows={4} value={c[key] ?? ''} maxLength={4000} onChange={e => set({ [key]: textOrNull(e.target.value) })}/></RiskField>
  return <><h3>{m.minutes}</h3><Choice label={m.conclusion} value={c.conclusion} x={x} options={conclusions.map(v => [v, word(m, 'cl_', v)])} onChange={conclusion => set({ conclusion })}/>
    {long(m.summary, 'summary')}{long(m.limitations, 'limitations')}{long(m.noDecisionReason, 'noDecisionReason')}
    <Save x={x} busy={busy} onCancel={onCancel} onSave={() => onSave({ conclusion: c.conclusion, summary: tidy(c.summary), limitations: tidy(c.limitations), noDecisionReason: tidy(c.noDecisionReason) })}/></>
}

export function DecisionEditor({ decisionKey, content, record, options, x, busy, onCancel, onSave }: FormProps & { decisionKey: string; content: DecisionContent; record: Review; options?: ReviewOptions; onSave: (content: DecisionContent) => void }) {
  const { m } = x, [c, setContent] = useState(() => structuredClone(content)), set = (patch: Partial<DecisionContent>) => setContent(current => ({ ...current, ...patch })), commits = c.kind === 'GOVERNANCE_DIRECTIVE' || c.kind === 'RESOURCE_ALLOCATION'
  const people = peopleOf(options, record, x, ...content.commitments.flatMap(s => [s.ownerId, s.evaluatorId])), spec = (key: string, patch: Partial<Commitment>) => set({ commitments: c.commitments.map(s => s.key === key ? { ...s, ...patch } : s) })
  const ordered = c.commitments.every(s => !s.effectiveFrom || !s.effectiveTo || s.effectiveFrom <= s.effectiveTo), keys = [...new Set([...(record.plan?.content.agenda.map(a => a.key) ?? []), ...(content.agendaKey ? [content.agendaKey] : [])])]
  const date = (s: Commitment, label: string, key: 'dueDate' | 'effectiveFrom' | 'effectiveTo') => <RiskField label={label}><input type="date" value={s[key] ?? ''} onChange={e => spec(s.key, { [key]: textOrNull(e.target.value) })}/></RiskField>
  const long = (s: Commitment, label: string, key: 'deliverable' | 'criterion') => <RiskField label={label}><textarea rows={2} value={s[key] ?? ''} maxLength={4000} onChange={e => spec(s.key, { [key]: textOrNull(e.target.value) })}/></RiskField>
  return <><h3>{m.decisions} {decisionKey}</h3><p className="risk-note">{m.proposal}. {m.personNote}</p>
    {/* Types without a commitment are closed while commitments are listed: changing the type never drops them silently. */}
    <Choice label={x.e.actionKind} value={c.kind} x={x} options={decisionKinds.filter(k => !c.commitments.length || k === 'GOVERNANCE_DIRECTIVE' || k === 'RESOURCE_ALLOCATION').map(k => [k, word(m, 'dk_', k)])} onChange={kind => { if (kind !== null || !c.commitments.length) set({ kind }) }}/>
    <Choice label={m.agendaItem} value={c.agendaKey} x={x} options={keys.map(k => [k, agendaName(k, record)])} onChange={agendaKey => set({ agendaKey })}/>
    <RiskField label={m.statement}><textarea rows={4} value={c.statement ?? ''} maxLength={4000} onChange={e => set({ statement: textOrNull(e.target.value) })}/></RiskField>
    {commits && <><h4>{m.commitments}</h4>{c.commitments.map(s => <fieldset key={s.key} className="risk-rating"><legend>{s.key}</legend>
      <Choice label={x.e.actionKind} value={s.category} x={x} options={commitmentCategories.map(v => [v, word(m, 'cat_', v)])} onChange={category => spec(s.key, { category })}/>{long(s, m.deliverable, 'deliverable')}
      <Choice label={x.e.owner} value={s.ownerId} x={x} options={people} onChange={ownerId => spec(s.key, { ownerId })}/>{date(s, x.e.due, 'dueDate')}{long(s, m.criterion, 'criterion')}
      {/* 63.04 §20: the owner of the work does not evaluate its effect. */}
      <Choice label={m.evaluator} value={s.evaluatorId} x={x} options={people.filter(([id]) => id !== s.ownerId || id === s.evaluatorId)} onChange={evaluatorId => spec(s.key, { evaluatorId })}/>
      {date(s, m.effectFrom, 'effectiveFrom')}{date(s, m.effectTo, 'effectiveTo')}
      <Button variant="outline" size="sm" onClick={() => set({ commitments: c.commitments.filter(v => v.key !== s.key) })}>{x.r.remove}: {s.key}</Button></fieldset>)}
      {c.commitments.length < 100 && <EnterpriseActions><Button variant="outline" onClick={() => set({ commitments: [...c.commitments, emptyCommitment(nextKey('C', [...content.commitments, ...c.commitments].map(s => s.key)))] })}>{m.addCommitment}</Button></EnterpriseActions>}</>}
    {!ordered && <p role="alert">{x.o.windowInvalid}</p>}
    <Save x={x} busy={busy} ready={ordered} onCancel={onCancel} onSave={() => onSave({ ...c, statement: tidy(c.statement), commitments: c.commitments.map(s => ({ ...s, deliverable: tidy(s.deliverable), criterion: tidy(s.criterion) })) })}/></>
}

// One step of a person on one text, one commitment or the review itself. Only steps the server would accept are listed; nothing is preselected.
export function StepForm({ label, actions, x, busy, onSend }: { label: string; actions: ReviewAction[]; x: ReviewCopy; busy: boolean; onSend: (body: { action: string; outcome: string | null; evidence: string | null; reason: string }) => void }) {
  const [choice, setChoice] = useState<string | null>(null), [evidence, setEvidence] = useState(''), [reason, setReason] = useState(''), [action, outcome = null] = choice?.split(':') ?? ['']
  if (!actions.length) return null
  const options = actions.flatMap<readonly [string, string]>(a => a.outcomes.length ? a.outcomes.map(o => [`${a.action}:${o}`, `${actionName(a.action, x)}: ${outcomeName(o, x)}`] as const) : [[a.action, actionName(a.action, x)]]), complete = action === 'COMPLETE'
  return <fieldset className="risk-decision"><legend>{label}</legend><Choice label={x.o.nextStep} value={choice} x={x} options={options} onChange={setChoice}/>
    {complete && <RiskField label={x.o.evidence}><textarea rows={2} maxLength={4000} value={evidence} onChange={e => setEvidence(e.target.value)}/></RiskField>}<RiskReason value={reason} onChange={setReason} t={x.r}/>
    <EnterpriseActions><Button disabled={busy || !choice || !reasonValid(reason) || complete && !evidence.trim()} onClick={() => onSend({ action, outcome, evidence: complete ? evidence.trim() : null, reason: reason.trim() })}>{x.d.record}</Button></EnterpriseActions></fieldset>
}

export type FactDraft = { kind: ReviewFact['kind']; sessionId: string; corrects: ReviewFact | null }
const notes = ['DISCUSSION', 'DECISION_REPORTED', 'GENERAL'] as const
export function FactForm({ draft, record, options, x, busy, onCancel, onSave }: FormProps & { draft: FactDraft; record: Review; options?: ReviewOptions; onSave: (body: Record<string, unknown>) => void }) {
  const { m } = x, old = draft.corrects, [factId] = useState(() => crypto.randomUUID()), [kind, setKind] = useState(draft.kind), [at, setAt] = useState(old?.occurredAt ?? null), [unknown, setUnknown] = useState(old !== null && old.occurredAt === null)
  const [disposition, setDisposition] = useState(old?.disposition ?? null), [agendaKey, setAgendaKey] = useState(old?.agendaKey ?? null), [personId, setPersonId] = useState(old?.personId ?? null), [guest, setGuest] = useState(old?.personName ?? '')
  const [text, setText] = useState(old?.text ?? ''), [reason, setReason] = useState('')
  const attendance = kind === 'ATTENDANCE', results = attendance ? attendanceDispositions : kind === 'SESSION_FINISH' ? finishDispositions : null, needsText = !attendance || unknown
  const ready = (unknown || at !== null) && (!results || disposition !== null) && (!attendance || (personId !== null) !== (guest.trim() !== '')) && (!needsText || text.trim() !== '') && (!old || reasonValid(reason))
  return <><h3>{old ? `${m.correct}: ` : ''}{word(m, 'fk_', kind)}</h3>
    {!old && notes.some(n => n === draft.kind) && <RiskField label={x.e.actionKind}><select value={kind} onChange={e => setKind(notes.find(n => n === e.target.value) ?? 'GENERAL')}>{notes.map(n => <option key={n} value={n}>{word(m, 'fk_', n)}</option>)}</select></RiskField>}
    <RiskField label={`${m.occurredAt} (UTC)`}><input type="datetime-local" value={local(at)} disabled={unknown} onChange={e => setAt(instant(e.target.value))}/></RiskField>
    <label className="risk-check"><input type="checkbox" checked={unknown} onChange={e => { setUnknown(e.target.checked); if (e.target.checked) setAt(null) }}/>{m.timeUnknown}</label>
    {results && <Choice label={m.result} value={disposition} x={x} options={results.map(v => [v, word(m, 'fd_', v)])} onChange={setDisposition}/>}
    {attendance && <><p className="risk-note">{m.personNote}</p><Choice label={m.person} value={personId} x={x} disabled={guest.trim() !== ''} options={peopleOf(options, record, x, old?.personId ?? null)} onChange={setPersonId}/>
      <RiskField label={m.guest}><input value={guest} maxLength={200} disabled={personId !== null} onChange={e => setGuest(e.target.value)}/></RiskField></>}
    {notes.some(n => n === kind) && <Choice label={m.agendaItem} value={agendaKey} x={x} options={(record.plan?.content.agenda ?? []).map(a => [a.key, name(a.key, a.title)])} onChange={setAgendaKey}/>}
    <RiskField label={m.explanation} hint={kind === 'SESSION_START' || unknown ? m.startHint : undefined}><textarea rows={3} value={text} maxLength={4000} onChange={e => setText(e.target.value)}/></RiskField>
    {old && <RiskReason value={reason} onChange={setReason} t={x.r}/>}
    <Save x={x} busy={busy} ready={ready} onCancel={onCancel} onSave={() => onSave({ factId, sessionId: draft.sessionId, kind, occurredAt: unknown ? null : at, disposition, agendaKey, personId, personName: textOrNull(guest.trim()), text: textOrNull(text.trim()),
      supersedesId: old?.id ?? null, correctionReason: old ? reason.trim() : null })}/></>
}
