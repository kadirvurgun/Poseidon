import { useState } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { Choice, Save, tidy, type FormProps } from './IntegrationDefinitionForms'
import { personName } from './management-review-view'
import { textOrNull } from './risk-api'
import { RiskField } from './RiskWorkspaceParts'
import { name, word } from './technical-screens-view'
import { emptyNode, limits, nextId, nodeKinds, operators, risks, waysOf, workflowCode, type Condition, type Content, type Definition, type Edge, type Field, type Node, type NodeKind, type Options, type Outcome, type Sample, type Test } from './workflow-api'
import { fieldName, fieldValues, nodeName, stepName, subjectName, wayName, type WorkflowCopy } from './workflow-view'

// A draft may be unfinished; the server lists what a review would still need. The steps of the module come from the server and are never typed.
type Props = Omit<FormProps, 'x'> & { x: WorkflowCopy }
const wholeText = /^(0|-?[1-9]\d{0,10})$/
const toNumber = (value: string) => value === '' ? null : Number(value)
const between = (n: number | null, max: number) => n === null || Number.isInteger(n) && n >= 1 && n <= max

export function WorkflowCreate({ options, x, busy, onCancel, onSave }: Props & { options: Options; onSave: (body: Record<string, unknown>) => void }) {
  const [id] = useState(() => crypto.randomUUID()), [companyId, setCompany] = useState(options.companies.length === 1 ? options.companies[0].id : null), [code, setCode] = useState(''), [subjectType, setSubject] = useState<string | null>(null), [title, setTitle] = useState('')
  return <section className="risk-panel risk-editor" aria-label={x.w.newDefinition}><h2>{x.w.newDefinition}</h2><p className="risk-note">{x.w.templateNote}</p>
    <Choice label={x.m.company} value={companyId} x={x} options={options.companies.map(c => [c.id, name(c.code, c.name)])} onChange={setCompany}/>
    <Choice label={x.w.recordType} value={subjectType} x={x} options={options.subjectTypes.map(s => [s, subjectName(s, x)])} onChange={setSubject}/>
    <RiskField label={x.m.shortCode} hint={x.w.codeHint}><input value={code} maxLength={64} required onChange={e => setCode(e.target.value)}/></RiskField>
    <RiskField label={x.i.name}><input value={title} maxLength={200} onChange={e => setTitle(e.target.value)}/></RiskField>
    <Save x={x} busy={busy} ready={companyId !== null && subjectType !== null && workflowCode.test(code)} onCancel={onCancel} onSave={() => onSave({ id, companyId, code, subjectType, name: tidy(title) })}/>
  </section>
}

const testReady = (t: Test, fields: Field[]) => { const field = fields.find(f => f.key === t.field); return !!field && (operators[field.type] as readonly string[]).includes(t.op) &&
  (field.type === 'BOOLEAN' ? t.values.length === 0 : field.type === 'ENUM' ? t.values.length > 0 : t.values.length === 1 && wholeText.test(t.values[0])) }
const ready = (c: Content, fields: Field[]) => c.nodes.every(n => between(n.people, limits.people) && between(n.quorum, limits.people)) &&
  c.edges.every(e => between(e.priority, 1000) && (e.condition === null || e.condition.tests.every(t => testReady(t, fields)))) && new Set(c.edges.map(e => `${e.from} ${e.to} ${e.outcome}`)).size === c.edges.length

export function WorkflowEditor({ record, options, x, busy, onCancel, onSave }: Props & { record: Definition; options?: Options; onSave: (content: Content) => void }) {
  const { w } = x, [c, setContent] = useState(() => structuredClone(record.content)), set = (patch: Partial<Content>) => setContent(current => ({ ...current, ...patch })), [adding, setAdding] = useState<string | null>(null)
  // A stored person who is no longer offered stays selectable, so that saving another field does not remove that person.
  const known = [...(options?.people ?? [])]
  for (const id of [record.content.ownerId, ...record.content.nodes.flatMap(n => n.named)]) if (id !== null && !known.some(p => p.id === id)) known.push(record.people.find(p => p.id === id) ?? { id, roles: [] })
  const steps = record.moduleSteps.filter(s => !c.nodes.some(n => n.step === s.code))
  const kinds: [string, string][] = [...steps.map((s): [string, string] => [`STEP:${s.code}`, `${w.moduleStep}: ${stepName(s.code, x)}`]), ...nodeKinds.map((k): [string, string] => [k, word(w, 'k_', k)])]
  const add = () => {
    if (adding === null) return
    const step = adding.startsWith('STEP:') ? adding.slice(5) : null, kind = step !== null ? 'APPROVAL' : adding as NodeKind
    set({ nodes: [...c.nodes, emptyNode(nextId(step !== null ? 'step' : kind, c.nodes), kind, step)] }); setAdding(null)
  }
  return <><p className="risk-note">{w.editNote}</p><p className="risk-note">{x.m.personNote}</p>
    <RiskField label={x.i.name}><input value={c.name ?? ''} maxLength={200} onChange={e => set({ name: textOrNull(e.target.value) })}/></RiskField>
    <Choice label={w.risk} value={c.risk} x={x} options={risks.map(v => [v, x.riskLevels[v]])} onChange={risk => set({ risk })}/>
    <Choice label={x.e.owner} value={c.ownerId} x={x} options={known.map(p => [p.id, personName(p.id, known, x)])} onChange={ownerId => set({ ownerId })}/>
    <RiskField label={x.notes}><textarea rows={3} value={c.notes ?? ''} maxLength={4000} onChange={e => set({ notes: textOrNull(e.target.value) })}/></RiskField>
    <h3>{w.steps}</h3>
    {c.nodes.map(n => <NodeForm key={n.id} node={n} content={c} record={record} known={known} x={x} onNode={patch => set({ nodes: c.nodes.map(v => v.id === n.id ? { ...v, ...patch } : v) })}
      onEdges={edges => set({ edges: [...c.edges.filter(e => e.from !== n.id), ...edges] })} onRemove={() => set({ nodes: c.nodes.filter(v => v.id !== n.id), edges: c.edges.filter(e => e.from !== n.id && e.to !== n.id) })}/>)}
    {c.nodes.length < limits.nodes && <><Choice label={w.stepType} value={adding} x={x} options={kinds} onChange={setAdding}/><EnterpriseActions><Button variant="outline" disabled={adding === null} onClick={add}>{w.addStep}</Button></EnterpriseActions></>}
    <Save x={x} busy={busy} ready={ready(c, record.fields)} onCancel={onCancel} onSave={() => onSave({ ...c, name: tidy(c.name), notes: tidy(c.notes), nodes: c.nodes.map(n => ({ ...n, label: tidy(n.label) })) })}/></>
}

function NodeForm({ node: n, content, record, known, x, onNode, onEdges, onRemove }: { node: Node; content: Content; record: Definition; known: Options['people']; x: WorkflowCopy; onNode: (patch: Partial<Node>) => void; onEdges: (edges: Edge[]) => void; onRemove: () => void }) {
  const { w, r: t } = x, title = nodeName(n, x), edges = content.edges.filter(e => e.from === n.id), ways = waysOf(n, record.moduleSteps), [way, setWay] = useState<string | null>(null), [to, setTo] = useState<string | null>(null)
  const edge = (at: number, patch: Partial<Edge>) => onEdges(edges.map((e, k) => k === at ? { ...e, ...patch } : e)), targets = content.nodes.filter(v => v.id !== n.id).map((v): [string, string] => [v.id, nodeName(v, x)])
  return <fieldset className="risk-rating"><legend>{title}</legend>
    <p className="risk-note">{n.kind !== 'APPROVAL' ? word(w, 'k_', n.kind) : n.step !== null ? `${w.moduleStep}: ${stepName(n.step, x)}. ${w.moduleStepNote}` : w.k_APPROVAL}</p>
    <RiskField label={w.label}><input value={n.label ?? ''} maxLength={200} onChange={e => onNode({ label: textOrNull(e.target.value) })}/></RiskField>
    {n.kind === 'END' && <Choice label={w.endResult} value={n.result} x={x} options={[['APPROVED', x.ends.APPROVED], ['REJECTED', x.ends.REJECTED]]} onChange={result => onNode({ result })}/>}
    {n.kind === 'APPROVAL' && n.step === null && <>
      <RiskField label={w.people} hint={`1–${limits.people}`}><input type="number" min={1} max={limits.people} step={1} value={n.people ?? ''} onChange={e => onNode({ people: toNumber(e.target.value) })}/></RiskField>
      <Choice label={w.voteMode} value={n.voteMode} x={x} options={[['ALL', w.v_ALL], ['QUORUM', w.v_QUORUM]]} onChange={voteMode => onNode({ voteMode, quorum: voteMode === 'QUORUM' ? n.quorum : null })}/>
      {n.voteMode === 'QUORUM' && <RiskField label={w.quorum} hint={`1–${limits.people}`}><input type="number" min={1} max={limits.people} step={1} value={n.quorum ?? ''} onChange={e => onNode({ quorum: toNumber(e.target.value) })}/></RiskField>}
      <fieldset className="risk-rating"><legend>{w.named}</legend>{known.map(p => <label key={p.id} className="risk-check"><input type="checkbox" checked={n.named.includes(p.id)} disabled={!n.named.includes(p.id) && n.named.length >= limits.people}
        onChange={e => onNode({ named: e.target.checked ? [...n.named, p.id] : n.named.filter(v => v !== p.id) })}/>{personName(p.id, known, x)}</label>)}</fieldset></>}
    {edges.map((e, at) => <div key={`${e.outcome} ${e.to}`} className="risk-rating" role="group" aria-label={`${wayName(e.outcome, x)}: ${targets.find(v => v[0] === e.to)?.[1] ?? e.to}`}>
      <RiskField label={`${wayName(e.outcome, x)} → ${w.leadsTo}`}><select value={e.to} onChange={v => edge(at, { to: v.target.value })}>{targets.map(([id, text]) => <option key={id} value={id} disabled={edges.some((o, k) => k !== at && o.outcome === e.outcome && o.to === id)}>{text}</option>)}</select></RiskField>
      {e.outcome === 'IF' && <><RiskField label={x.priority} hint={w.priorityHint}><input type="number" min={1} max={1000} step={1} value={e.priority ?? ''} onChange={v => edge(at, { priority: toNumber(v.target.value) })}/></RiskField>
        <ConditionForm condition={e.condition} fields={record.fields} x={x} onChange={condition => edge(at, { condition })}/></>}
      <Button variant="outline" size="sm" onClick={() => onEdges(edges.filter((_, k) => k !== at))}>{t.remove}: {wayName(e.outcome, x)}</Button></div>)}
    {ways.length > 0 && content.edges.length < limits.edges && <fieldset className="risk-rating"><legend>{w.addWay}</legend><Choice label={w.way} value={way} x={x} options={ways.map(o => [o, wayName(o, x)])} onChange={setWay}/><Choice label={w.leadsTo} value={to} x={x} options={targets} onChange={setTo}/>
      <Button variant="outline" size="sm" disabled={way === null || to === null || edges.some(e => e.outcome === way && e.to === to)}
        onClick={() => { if (way !== null && to !== null) { onEdges([...edges, { from: n.id, to, outcome: way as Outcome, priority: null, condition: null }]); setWay(null); setTo(null) } }}>{w.addWay}</Button></fieldset>}
    <Button variant="outline" size="sm" onClick={onRemove}>{t.remove}: {title}</Button></fieldset>
}

function ConditionForm({ condition, fields, x, onChange }: { condition: Condition | null; fields: Field[]; x: WorkflowCopy; onChange: (condition: Condition | null) => void }) {
  const { w, r: t } = x, tests = condition?.tests ?? [], save = (next: Test[]) => onChange(next.length ? { match: condition?.match ?? 'ALL', tests: next } : null), test = (at: number, patch: Partial<Test>) => save(tests.map((v, k) => k === at ? { ...v, ...patch } : v))
  if (!fields.length) return <p className="risk-note">{w.noFields}</p>
  return <fieldset className="risk-rating"><legend>{x.condition}</legend>
    {condition && tests.length > 1 && <RiskField label={w.match}><select value={condition.match} onChange={e => onChange({ ...condition, match: e.target.value as Condition['match'] })}><option value="ALL">{w.m_ALL}</option><option value="ANY">{w.m_ANY}</option></select></RiskField>}
    {tests.map((v, at) => { const field = fields.find(f => f.key === v.field); if (!field) return null
      return <div key={at} className="risk-rating" role="group" aria-label={`${fieldName(v.field, x)} ${at + 1}`}>
        <RiskField label={fieldName(v.field, x)}><select value={v.op} onChange={e => test(at, { op: e.target.value })}>{operators[field.type].map(o => <option key={o} value={o}>{word(w, 'op_', o)}</option>)}</select></RiskField>
        {field.type === 'ENUM' && fieldValues(field, x).map(([value, text]) => <label key={value} className="risk-check"><input type="checkbox" checked={v.values.includes(value)}
          onChange={e => test(at, { values: field.values.filter(o => o === value ? e.target.checked : v.values.includes(o)) })}/>{text}</label>)}
        {field.type === 'INTEGER' && <RiskField label={x.i.sv_VALUE}><input inputMode="numeric" maxLength={12} value={v.values[0] ?? ''} onChange={e => test(at, { values: e.target.value === '' ? [] : [e.target.value] })}/></RiskField>}
        <Button variant="outline" size="sm" onClick={() => save(tests.filter((_, k) => k !== at))}>{t.remove}: {fieldName(v.field, x)}</Button></div> })}
    {tests.length < limits.tests && <RiskField label={w.addTest}><select value="" onChange={e => { const field = fields.find(f => f.key === e.target.value); if (field) save([...tests, { field: field.key, op: operators[field.type][0], values: [] }]) }}><option value="">{x.t.notSet}</option>
      {fields.map(f => <option key={f.key} value={f.key}>{fieldName(f.key, x)}</option>)}</select></RiskField>}</fieldset>
}

// Invented people and typed values only. A value that nobody typed stays empty, and an empty value is never counted as "no".
type Vote = { person: number; vote: string | null }
export function SimulationForm({ record, x, busy, onRun }: { record: Definition; x: WorkflowCopy; busy: boolean; onRun: (sample: Sample) => void }) {
  const { w } = x, { nodes, edges } = record.content, used = record.fields.filter(f => edges.some(e => e.condition?.tests.some(v => v.field === f.key)))
  const [values, setValues] = useState<Sample['values']>(() => used.map(f => ({ field: f.key, state: 'NULL', value: null }))), [checks, setChecks] = useState<Sample['checks']>([]), [votes, setVotes] = useState<Readonly<Record<string, Vote>>>({})
  const slots = nodes.filter(n => n.kind === 'APPROVAL').flatMap(n => Array.from({ length: n.people ?? 1 }, (_, k) => ({ node: n, key: `${n.id} ${k}`, number: k + 1 }))), crowd = Array.from({ length: Math.min(slots.length, 40) + 1 }, (_, k) => k)
  const value = (field: string, patch: Partial<Sample['values'][number]>) => setValues(current => current.map(v => v.field === field ? { ...v, ...patch } : v))
  const complete = values.every(v => v.state !== 'VALUE' || (used.find(f => f.key === v.field)?.type === 'INTEGER' ? wholeText.test(v.value ?? '') : !!v.value))
  const run = () => onRun({ values, checks, votes: slots.flatMap(s => { const v = votes[s.key]; return v?.vote ? [{ nodeId: s.node.id, person: v.person, vote: v.vote }] : [] }) })
  return <>{used.map(f => { const v = values.find(o => o.field === f.key)!
      return <fieldset key={f.key} className="risk-rating"><legend>{fieldName(f.key, x)}</legend>
        <RiskField label={x.status}><select value={v.state} onChange={e => value(f.key, { state: e.target.value, value: null })}><option value="NULL">{w.sv_NULL}</option><option value="VALUE">{x.i.sv_VALUE}</option><option value="UNREADABLE">{w.sv_UNREADABLE}</option></select></RiskField>
        {v.state === 'VALUE' && (f.type === 'INTEGER' ? <RiskField label={x.i.sv_VALUE}><input inputMode="numeric" maxLength={12} value={v.value ?? ''} onChange={e => value(f.key, { value: textOrNull(e.target.value) })}/></RiskField>
          : <Choice label={x.i.sv_VALUE} value={v.value} x={x} options={fieldValues(f, x)} onChange={next => value(f.key, { value: next })}/>)}</fieldset> })}
    {nodes.filter(n => n.kind === 'VALIDATE').map(n => { const known = checks.find(v => v.nodeId === n.id)
      return <Choice key={n.id} label={nodeName(n, x)} value={known ? String(known.passed) : null} x={x} options={[['true', x.ways.PASS], ['false', x.ways.FAIL]]}
        onChange={v => setChecks(current => [...current.filter(o => o.nodeId !== n.id), ...(v === null ? [] : [{ nodeId: n.id, passed: v === 'true' }])])}/> })}
    {slots.map(({ node: n, key, number }, at) => { const v: Vote = votes[key] ?? { person: at % 40 + 1, vote: null }, title = `${nodeName(n, x)}${n.people !== null && n.people > 1 ? ` · ${number}` : ''}`, set = (patch: Partial<Vote>) => setVotes(current => ({ ...current, [key]: { ...v, ...patch } }))
      return <fieldset key={key} className="risk-rating"><legend>{title}</legend>
        <RiskField label={x.person}><select value={v.person} onChange={e => set({ person: Number(e.target.value) })}>{crowd.map(p => <option key={p} value={p}>{p === 0 ? w.submitter : `${w.invented} ${p}`}</option>)}</select></RiskField>
        <Choice label={x.decision} value={v.vote} x={x} options={[...new Set(edges.filter(e => e.from === n.id).map(e => e.outcome))].map(o => [o, wayName(o, x)])} onChange={vote => set({ vote })}/></fieldset> })}
    <EnterpriseActions><Button variant="outline" disabled={busy || !complete} onClick={run}>{x.i.checkNow}</Button></EnterpriseActions></>
}
