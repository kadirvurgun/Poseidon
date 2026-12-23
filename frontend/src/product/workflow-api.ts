import { ApiError, request } from './api'
import { timestamp } from './date-validation'
import { company, filled, flag, guid, history, list, maybe, one, person, shape, state, text, version, whole, type DefinitionEvent, type DefinitionState } from './integration-definition-api'
import type { Company, Person } from './management-review-api'

// 54.03 Rev4 and 13.02 paragraph:111. Closed wire decoding: an unknown use or a published text without its version is rejected instead of being
// rendered. Confidential safety reports are no record type here.
export const subjectTypes = ['RISK_ASSESSMENT', 'RISK_TEMPLATE', 'MANAGEMENT_OF_CHANGE', 'TOWAGE_PLAN', 'TUG_DAILY_LOG', 'DECK_LOG', 'ENGINE_LOG', 'MAINTENANCE_POSTPONEMENT', 'SERVICE_REPORT', 'DEFECT_CLOSURE', 'CERTIFICATE_RENEWAL', 'CYBER_CONTROL',
  'LEAVE_REQUEST', 'LEAVE_CANCELLATION', 'EMPLOYMENT_CONTRACT', 'EMPLOYMENT_TRANSFER', 'EMPLOYMENT_EXIT', 'SHIFT_ROSTER', 'PARAMETER_CHANGE', 'CONNECTOR_DEFINITION', 'MAPPING_DEFINITION', 'WORKFLOW_DEFINITION'] as const
export const subjectGroups = ['SAFETY', 'OPERATIONS', 'TECHNICAL', 'COMPLIANCE', 'PEOPLE', 'ADMINISTRATION'] as const
export const risks = ['STANDARD', 'HIGH', 'CRITICAL'] as const
export const nodeKinds = ['START', 'VALIDATE', 'ROUTE', 'APPROVAL', 'FORK', 'JOIN', 'RETURN', 'END'] as const
export const outcomes = ['NEXT', 'PASS', 'FAIL', 'APPROVE', 'REJECT', 'RETURN', 'IF', 'ELSE', 'BRANCH'] as const
export const operators = { ENUM: ['IN', 'NOT_IN'], BOOLEAN: ['IS_TRUE', 'IS_FALSE'], INTEGER: ['AT_LEAST', 'AT_MOST'] } as const
export const excluded = ['AUTHOR', 'SUBMITTER', 'EARLIER_DECIDER', 'ACTION_OWNER'] as const
export const runOutcomes = ['APPROVED', 'REJECTED', 'RETURNED', 'WAITING', 'BLOCKED'] as const
export const settingKeys = ['delegation', 'deadline', 'reminder', 'escalation'] as const
export const workflowCode = /^[A-Z][A-Z0-9_]{2,63}$/
export const limits = { nodes: 100, edges: 300, people: 16, tests: 10 } as const

export type NodeKind = typeof nodeKinds[number]
export type Outcome = typeof outcomes[number]
export type ModuleStep = { code: string; permission: string | null; appointment: boolean; humanOnly: boolean; excluded: string[]; after: string[]; outcomes: string[]; held: boolean }
// UXF-06: vesselId/vesselName name the vessel of the record when it has one in the reader's scope.
export type WaitingRow = { id: string; reference: string | null; title: string | null; state: string; at: string | null; href: string; vesselId: string | null; vesselName: string | null }
export type Waiting = { state: 'AVAILABLE' | 'NOT_COLLECTED' | 'OWNER_SCREEN' | 'UNAVAILABLE'; total: number | null; partial: boolean; rows: WaitingRow[] }
// AUD-11 (13.06 "Süreç Master"): the source processes a record type belongs to. Always a REVIEW_REQUIRED proposal, never an approved mapping.
export type ProcessLink = { processId: string; title: string; sourceStatus: 'SOURCE' | 'PROPOSED'; state: 'REVIEW_REQUIRED'; sourceRef: string }
export type Subject = { code: string; group: typeof subjectGroups[number]; href: string | null; waitingStates: string[]; steps: ModuleStep[]; waiting: Waiting; processes: ProcessLink[] }
export type StepView = { asOf: string; subjects: Subject[]; settings: { key: typeof settingKeys[number]; state: string; href: string | null }[]; canReadDefinitions: boolean; sourceVersion: string }
export type Test = { field: string; op: string; values: string[] }
export type Condition = { match: 'ALL' | 'ANY'; tests: Test[] }
export type Node = { id: string; kind: NodeKind; label: string | null; step: string | null; people: number | null; named: string[]; voteMode: string | null; quorum: number | null; result: string | null }
export type Edge = { from: string; to: string; outcome: Outcome; priority: number | null; condition: Condition | null }
export type Content = { name: string | null; risk: string | null; ownerId: string | null; notes: string | null; nodes: Node[]; edges: Edge[] }
export type Field = { key: string; type: keyof typeof operators; values: string[] }
export type Definition = { id: string; company: Company; subjectType: string; code: string; versionNo: number; revision: number; version: number; state: DefinitionState; contentHash: string; approvedVersionNo: number | null; publishedVersionNo: number | null; runtimeState: 'PUBLISHED' | 'NOT_PUBLISHED'; openRuns: number
  missing: string[]; activationBlockers: string[]; content: Content; moduleSteps: ModuleStep[]; fields: Field[]; processes: ProcessLink[]; history: DefinitionEvent[]; people: Person[]; otherVersions: { versionNo: number; state: DefinitionState; savedAt: string; content: Content }[]
  canEdit: boolean; canSubmit: boolean; canDecide: boolean; canApprove: boolean; canRevise: boolean; canRetire: boolean; canSimulate: boolean; canPublish: boolean; canUnpublish: boolean; provenance: string; savedAt: string; sourceVersion: string }
export type Row = { id: string; company: Company; subjectType: string; code: string; name: string | null; risk: string | null; versionNo: number; approvedVersionNo: number | null; publishedVersionNo: number | null; state: DefinitionState; runtimeState: string; savedAt: string }
export type Page = { items: Row[]; offset: number; limit: number; hasMore: boolean; canWrite: boolean }
export type Options = { companies: Company[]; people: Person[]; subjectTypes: string[] }
export type Sample = { values: { field: string; state: string; value: string | null }[]; checks: { nodeId: string; passed: boolean }[]; votes: { nodeId: string; person: number; vote: string }[] }
export type Run = { outcome: typeof runOutcomes[number]; code: string | null; trace: { nodeId: string; kind: NodeKind; result: string }[] }

export const href = (v: unknown) => text(v) && /^\/app\/[A-Za-z0-9/_?=&-]+$/.test(v), runtimeState = one(['PUBLISHED', 'NOT_PUBLISHED']), nothing = (v: unknown) => v === null
export const subject = one(subjectTypes)
export const processes = list(shape({ processId: v => text(v) && /^P-\d\d$/.test(v), title: filled, sourceStatus: one(['SOURCE', 'PROPOSED']), state: one(['REVIEW_REQUIRED']), sourceRef: filled }))
// A published text always names the version that new runs use.
const inUse = (v: unknown) => (v as Definition).runtimeState === 'PUBLISHED' === ((v as Definition).publishedVersionNo !== null)
export const moduleStep = shape({ code: filled, permission: maybe(filled), appointment: flag, humanOnly: flag, excluded: v => list(one(excluded))(v) && (v as unknown[]).length > 0, after: list(filled), outcomes: list(one(outcomes)), held: flag })
const rows = list(shape({ id: guid, reference: maybe(filled), title: maybe(filled), state: filled, at: maybe(timestamp), href, vesselId: maybe(guid), vesselName: maybe(filled) }))
// A list that was not read carries no number and no row, so it can never look like an empty and healthy one.
const waiting = (v: unknown) => shape({ state: one(['AVAILABLE']), total: whole(0), partial: flag, rows })(v) || shape({ state: one(['NOT_COLLECTED', 'OWNER_SCREEN', 'UNAVAILABLE']), total: nothing, partial: flag, rows: l => Array.isArray(l) && l.length === 0 })(v)
const stepView = shape({ asOf: timestamp, subjects: list(shape({ code: subject, group: one(subjectGroups), href: maybe(href), waitingStates: list(filled), steps: list(moduleStep), waiting, processes })),
  settings: list(shape({ key: one(settingKeys), state: one(['OTHER_SCREEN', 'THIS_SCREEN']), href: maybe(href) })), canReadDefinitions: flag, sourceVersion: filled })
const condition = shape({ match: one(['ALL', 'ANY']), tests: list(shape({ field: filled, op: one(Object.values(operators).flat()), values: list(filled) })) })
export const content = shape({ name: maybe(filled), risk: maybe(one(risks)), ownerId: maybe(guid), notes: maybe(filled),
  nodes: list(shape({ id: filled, kind: one(nodeKinds), label: maybe(filled), step: maybe(filled), people: maybe(version), named: list(guid), voteMode: maybe(one(['ALL', 'QUORUM'])), quorum: maybe(version), result: maybe(one(['APPROVED', 'REJECTED'])) })),
  edges: list(shape({ from: filled, to: filled, outcome: one(outcomes), priority: maybe(version), condition: maybe(condition) })) })
const definition = shape({ id: guid, company, subjectType: subject, code: filled, versionNo: version, revision: version, version: whole(0), state, contentHash: filled, approvedVersionNo: maybe(version), publishedVersionNo: maybe(version), runtimeState, openRuns: whole(0), missing: list(filled),
  activationBlockers: list(filled), content, moduleSteps: list(moduleStep), fields: list(shape({ key: filled, type: one(Object.keys(operators)), values: list(filled) })), processes, history, people: list(person),
  otherVersions: list(shape({ versionNo: version, state, savedAt: timestamp, content })), canEdit: flag, canSubmit: flag, canDecide: flag, canApprove: flag, canRevise: flag, canRetire: flag, canSimulate: flag, canPublish: flag, canUnpublish: flag, provenance: filled, savedAt: timestamp, sourceVersion: filled })
const page = shape({ items: list(shape({ id: guid, company, subjectType: subject, code: filled, name: maybe(filled), risk: maybe(one(risks)), versionNo: version, approvedVersionNo: maybe(version), publishedVersionNo: maybe(version), state, runtimeState, savedAt: timestamp })), offset: whole(0), limit: version, hasMore: flag, canWrite: flag })
const options = shape({ companies: list(company), people: list(person), subjectTypes: list(subject) })
const run = shape({ outcome: one(runOutcomes), code: maybe(one(['CONDITION_UNRESOLVED', 'SEPARATION_OF_DUTIES'])), trace: list(shape({ nodeId: filled, kind: one(nodeKinds), result: filled })) })

export function decoded<T>(valid: (v: unknown) => boolean, v: unknown): T { if (!valid(v)) throw new ApiError(502, 'invalid_workflow_contract'); return v as T }
export const decodeSteps = (v: unknown) => decoded<StepView>(stepView, v)
export const decodePage = (v: unknown) => decoded<Page>(p => page(p) && (p as Page).items.every(inUse), v)
export const decodeOptions = (v: unknown) => decoded<Options>(options, v)
export const decodeRun = (v: unknown) => decoded<Run>(r => run(r) && (r as Run).code !== null === ((r as Run).outcome === 'BLOCKED'), v)
export function decodeDefinition(v: unknown, id?: string): Definition {
  const value = decoded<Definition>(d => definition(d) && inUse(d) && !((d as Definition).canPublish && (d as Definition).activationBlockers.length), v)
  if (id !== undefined && value.id !== id) throw new ApiError(502, 'invalid_workflow_contract')
  return value
}
export const definitionPath = 'workflows/definitions'
export const workflowApi = {
  steps: async (signal: AbortSignal) => decodeSteps(await request<unknown>('workflows/steps', signal)),
  list: async (offset: number, signal: AbortSignal) => decodePage(await request<unknown>(`${definitionPath}?offset=${Math.max(0, Math.trunc(offset))}`, signal)),
  read: async (id: string, signal: AbortSignal) => decodeDefinition(await request<unknown>(`${definitionPath}/${id}`, signal), id),
  options: async (signal: AbortSignal) => decodeOptions(await request<unknown>('workflows/definition-options', signal)),
}

// The ways on that a step can have. The module's own decision offers the module's results and no other.
export const waysOf = (n: Node, steps: ModuleStep[]): readonly Outcome[] => ({ START: ['NEXT'], JOIN: ['NEXT'], VALIDATE: ['PASS', 'FAIL'], ROUTE: ['IF', 'ELSE'], FORK: ['BRANCH'], RETURN: [], END: [],
  APPROVAL: n.step === null ? ['APPROVE', 'REJECT', 'RETURN'] : (steps.find(s => s.code === n.step)?.outcomes ?? []) as Outcome[] } as Record<NodeKind, Outcome[]>)[n.kind]
export const emptyNode = (id: string, kind: NodeKind, step: string | null = null): Node => ({ id, kind, label: null, step, people: kind === 'APPROVAL' && step === null ? 1 : null, named: [], voteMode: kind === 'APPROVAL' && step === null ? 'ALL' : null, quorum: null, result: null })
export const nextId = (kind: string, nodes: Node[]) => { const base = kind.toLowerCase(); let n = 1; while (nodes.some(v => v.id === `${base}_${n}`)) n++; return `${base}_${n}` }
