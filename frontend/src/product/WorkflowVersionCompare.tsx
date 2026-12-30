import { useState } from 'react'
import { definitionState } from './integration-definition-view'
import { personName } from './management-review-view'
import { RiskField } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { word } from './technical-screens-view'
import type { Content, Definition, Edge, Node, ProcessLink } from './workflow-api'
import { conditionText, nodeById, nodeName, stepName, wayName, type WorkflowCopy } from './workflow-view'
import { AboutNote } from '../components/patterns/AboutNote'

// UAT-WF-02 / design page 023 ("Sürümleri karşılaştır"; 54.03 Rev4 §11 paragraph 387 "Diff"): two versions of one definition side by side.
// Read-only; the comparison changes nothing and decides nothing.
export type Change = 'ADDED' | 'REMOVED' | 'CHANGED'
export type NodeDiff = { id: string; change: Change; before: Node | null; after: Node | null }
export type EdgeDiff = { key: string; change: Change; before: Edge | null; after: Edge | null }
export type GeneralDiff = { field: 'name' | 'risk' | 'ownerId' | 'notes'; before: string | null; after: string | null }
export type VersionDiff = { general: GeneralDiff[]; nodes: NodeDiff[]; edges: EdgeDiff[] }

const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b)
// A way is the same way when it leaves the same step with the same outcome to the same step; its priority and condition may change.
export const edgeKey = (e: Edge) => `${e.from} ${e.outcome} ${e.to}`
function pairs<T>(before: readonly T[], after: readonly T[], key: (v: T) => string) {
  const old = new Map(before.map(v => [key(v), v])), now = new Map(after.map(v => [key(v), v]))
  return [...new Set([...old.keys(), ...now.keys()])].flatMap(k => {
    const a = old.get(k) ?? null, b = now.get(k) ?? null
    const change: Change | null = a === null ? 'ADDED' : b === null ? 'REMOVED' : same(a, b) ? null : 'CHANGED'
    return change ? [{ key: k, change, before: a, after: b }] : []
  })
}
export function compareVersions(before: Content, after: Content): VersionDiff {
  const general = (['name', 'risk', 'ownerId', 'notes'] as const).filter(f => before[f] !== after[f]).map(field => ({ field, before: before[field], after: after[field] }))
  return { general, nodes: pairs(before.nodes, after.nodes, n => n.id).map(({ key, ...d }) => ({ id: key, ...d })), edges: pairs(before.edges, after.edges, edgeKey) }
}
export const diffEmpty = (d: VersionDiff) => d.general.length + d.nodes.length + d.edges.length === 0

type Version = { versionNo: number; label: string; content: Content }
const nodeText = (n: Node, record: Definition, x: WorkflowCopy) => [nodeName(n, x), n.kind === 'APPROVAL' ? (n.step !== null ? `${x.w.moduleStep}: ${stepName(n.step, x)}` : `${x.w.people}: ${n.people ?? x.t.notSet} · ${x.w.named}: ${n.named.map(p => personName(p, record.people, x)).join('; ') || x.t.notSet}`) : word(x.w, 'k_', n.kind),
  n.result ? x.ends[n.result] : null].filter(Boolean).join(' · ')
const edgeText = (e: Edge, nodes: readonly Node[], x: WorkflowCopy) => `${nodeById(e.from, nodes, x)} — ${wayName(e.outcome, x)}${e.outcome === 'IF' ? ` (${x.priority}: ${e.priority ?? x.t.notSet}; ${e.condition ? conditionText(e.condition, x) : x.t.notSet})` : ''} → ${nodeById(e.to, nodes, x)}`
const generalText = (g: GeneralDiff, v: string | null, record: Definition, x: WorkflowCopy) => v === null ? x.t.notSet : g.field === 'risk' ? x.riskLevels[v] ?? v : g.field === 'ownerId' ? personName(v, record.people, x) : v

export function VersionCompare({ record: d, x }: { record: Definition; x: WorkflowCopy }) {
  const { w, i } = x
  const versions: Version[] = [{ versionNo: d.versionNo, label: `${i.versionNo} ${d.versionNo} · ${definitionState(d.state, x)}`, content: d.content },
    ...d.otherVersions.map(v => ({ versionNo: v.versionNo, label: `${i.versionNo} ${v.versionNo} · ${definitionState(v.state, x)} · ${utc(v.savedAt)}`, content: v.content }))]
  const [left, setLeft] = useState(d.otherVersions[0]?.versionNo ?? d.versionNo), [right, setRight] = useState(d.versionNo)
  if (versions.length < 2) return <p className="risk-note" role="status">{w.compareNone}</p>
  const a = versions.find(v => v.versionNo === left) ?? versions[1], b = versions.find(v => v.versionNo === right) ?? versions[0], diff = compareVersions(a.content, b.content)
  const pick = (label: string, value: number, set: (v: number) => void) => <RiskField label={label}><select value={value} onChange={e => set(Number(e.target.value))}>{versions.map(v => <option key={v.versionNo} value={v.versionNo}>{v.label}</option>)}</select></RiskField>
  const mark = (c: Change) => <span className={`risk-badge ${c === 'REMOVED' ? 'risk-badge-open' : 'risk-badge-muted'}`} data-change={c}>{word(w, 'diff_', c)}</span>
  const row = (key: string, c: Change, before: string | null, after: string | null) => <tr key={key} data-change={c}><td>{mark(c)}</td><td>{before ?? '—'}</td><td>{after ?? '—'}</td></tr>
  return <section className="workflow-compare" aria-label={w.compare}>
    <div className="risk-link-edit">{pick(w.compareBefore, a.versionNo, setLeft)}{pick(w.compareAfter, b.versionNo, setRight)}</div>
    {a.versionNo === b.versionNo || diffEmpty(diff) ? <p role="status">{w.diffSame}</p> : <div className="risk-control-matrix"><table aria-label={`${w.compare}: ${a.versionNo} / ${b.versionNo}`}>
      <thead><tr><th scope="col">{w.diffChange}</th><th scope="col">{a.label}</th><th scope="col">{b.label}</th></tr></thead>
      <tbody>
        {diff.general.map(g => row('g ' + g.field, 'CHANGED', `${word(w, 'diffField_', g.field)}: ${generalText(g, g.before, d, x)}`, `${word(w, 'diffField_', g.field)}: ${generalText(g, g.after, d, x)}`))}
        {diff.nodes.map(n => row('n ' + n.id, n.change, n.before && nodeText(n.before, d, x), n.after && nodeText(n.after, d, x)))}
        {diff.edges.map(e => row('e ' + e.key, e.change, e.before && edgeText(e.before, a.content.nodes, x), e.after && edgeText(e.after, b.content.nodes, x)))}
      </tbody></table></div>}
  </section>
}

// AUD-11: the source processes of a record type. A proposal for review, never shown as an approved mapping.
export function ProcessLinks({ processes, x }: { processes: readonly ProcessLink[]; x: WorkflowCopy }) {
  const { w } = x
  if (!processes.length) return <p className="risk-note">{w.processesNone}</p>
  return <div data-testid="workflow-processes"><AboutNote><p>{w.processesNote}</p></AboutNote><ul>{processes.map(p => <li key={p.processId} data-process={p.processId} data-state={p.state}>
    <strong>{p.processId}</strong> · {p.title} · <span className="risk-badge risk-badge-unknown">{w.processReview}</span>{p.sourceStatus === 'PROPOSED' && <> · <span className="risk-badge risk-badge-muted">{w.processProposed}</span></>}<br/><small>{p.sourceRef}</small></li>)}</ul></div>
}
