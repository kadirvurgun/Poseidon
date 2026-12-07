import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { integrationCopyOf, refusalText as definitionRefusal } from './integration-definition-view'
import { word } from './technical-screens-view'
import type { Condition, Field, ModuleStep, Node, Test } from './workflow-api'

// Words of the owning modules are reused; only new words live in Workflow_tsx_copy.
const copy = localizedCopy('Workflow_tsx_copy'), command = localizedCopy('CommandDashboard_tsx_copy'), cyber = localizedCopy('CyberRecords_tsx_copy'), leave = localizedCopy('HrLeave_tsx_copy'), contract = localizedCopy('HrContract_tsx_copy'),
  shift = localizedCopy('HrShift_tsx_copy'), people = localizedCopy('Hr_tsx_copy'), work = localizedCopy('HighRiskWork_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), parameter = localizedCopy('Parameter_tsx_copy'), admin = localizedCopy('UserAdmin_tsx_copy'), regulatory = localizedCopy('RegulatoryReview_tsx_copy'), planning = localizedCopy('CrewPlanning_tsx_copy')
type Words = Readonly<Record<string, string>>

export function workflowCopyOf(language: Locale) {
  const x = integrationCopyOf(language), w = copy[language], g = command[language], c = cyber[language], l = leave[language], h = contract[language], k = work[language], v = technical[language], p = parameter[language], pair = (key: string) => localizedText(language, 'pairs.' + key)
  const decision = pair('m_6063b3b138f44054')
  const subjects: Words = { RISK_ASSESSMENT: x.risks, RISK_TEMPLATE: pair('m_c086860d120fa851'), MANAGEMENT_OF_CHANGE: x.changes, TOWAGE_PLAN: pair('m_378130a9c426194c'), TUG_DAILY_LOG: pair('m_073dee70df0d133e'), DECK_LOG: pair('m_75d4c27ced71efda'),
    ENGINE_LOG: pair('m_21eb6ede9f2b37f9'), MAINTENANCE_POSTPONEMENT: x.p.titlePost, SERVICE_REPORT: pair('m_8c3e1f0a5d2b7c42'), DEFECT_CLOSURE: pair('m_5a545c0743bf17ab'), CERTIFICATE_RENEWAL: pair('m_0e4b1a01b223bd75'), CYBER_CONTROL: pair('m_5c0a1d3e7b9f260a'),
    LEAVE_REQUEST: l.request, LEAVE_CANCELLATION: w.leaveCancellation, EMPLOYMENT_CONTRACT: h.contract, EMPLOYMENT_TRANSFER: h.transfer, EMPLOYMENT_EXIT: h.exitPlan, SHIFT_ROSTER: shift[language].rosters, PARAMETER_CHANGE: p.parameter,
    CONNECTOR_DEFINITION: x.titles['connector-catalog'], MAPPING_DEFINITION: x.titles['integration-mapping'], WORKFLOW_DEFINITION: w.definitions }
  const groups: Words = { SAFETY: p.risk_SAFETY, OPERATIONS: g.group_OPERATIONS, TECHNICAL: g.group_TECHNICAL, COMPLIANCE: w.compliance, PEOPLE: people[language].people, ADMINISTRATION: g.group_ADMINISTRATION }
  const steps: Words = { DECISION: decision, TECHNICAL: x.o.rt_TECHNICAL, SAFETY: x.o.rt_SAFETY, OPERATIONS: x.o.rt_OPERATIONS, VERIFY: v.st_VERIFY, EFFECTIVENESS: v.k_EFFECTIVENESS, CLOSE: w.close, COMPLETE: w.complete, EVIDENCE: w.evidenceCheck,
    SOURCE_SIDE: h.r_SourceSide, TARGET_SIDE: h.r_TargetSide }
  const fields: Words = { work_type: x.r.workType, stop_work_required: x.r.stopWork, change_type: w.changeType, temporary: x.o.temporary, criticality: x.i.criticality, extension_days: x.p.extension, likelihood: x.r.likelihood, exposure: c.f_exposure,
    safety_impact: c.f_safetyImpact, declared_minutes: l.f_declaredMinutes, direction: x.i.direction, target_schema: x.i.target, residual_risk_rank: w.residualRank }
  const values: Readonly<Record<string, Words>> = {
    work_type: { MAINTENANCE: x.e.ctx_MAINTENANCE, HOT_WORK: k.type_HOT_WORK, ENCLOSED_SPACE: k.type_ENCLOSED_SPACE, BUNKERING: k.type_BUNKERING, CARGO: x.e.ctx_CARGO, NAVIGATION: w.navigation, TOWAGE: k.type_TOWAGE, OTHER: k.type_OTHER },
    change_type: { EQUIPMENT: x.e.fc_EQUIPMENT, PROCEDURE: x.e.fc_PROCEDURE, REGULATION: x.o.ty_REGULATION, SOFTWARE: x.o.ty_SOFTWARE, CREW_ORGANIZATION: x.o.ty_CREW_ORGANIZATION },
    criticality: { CRITICAL: x.p.crit_CRITICAL, IMPORTANT: x.p.crit_IMPORTANT, STANDARD: x.p.crit_STANDARD }, likelihood: { LOW: x.e.sev_LOW, MEDIUM: x.e.sev_MEDIUM, HIGH: x.e.sev_HIGH },
    exposure: { SUSPECTED: c.val_SUSPECTED, CONFIRMED: regulatory[language].verdict_CONFIRMED }, safety_impact: { NONE_IDENTIFIED: c.val_NONE_IDENTIFIED, POTENTIAL: c.val_POTENTIAL, ACTUAL: c.val_ACTUAL },
    direction: { INBOUND: x.i.dir_INBOUND, OUTBOUND: x.i.dir_OUTBOUND, BIDIRECTIONAL: x.i.dir_BIDIRECTIONAL }, target_schema: { vessel: x.i.ts_vessel, crew: x.i.ts_crew, certificate: x.i.ts_certificate, equipment: x.i.ts_equipment } }
  const riskLevels: Words = { STANDARD: x.i.cr_STANDARD, HIGH: x.e.sev_HIGH, CRITICAL: x.e.sev_CRITICAL }
  const ways: Words = { NEXT: w.way_NEXT, PASS: w.way_PASS, FAIL: w.way_FAIL, APPROVE: x.e.rd_APPROVE, REJECT: x.r.reject, RETURN: x.r.returnAction, IF: w.way_IF, ELSE: w.way_ELSE, BRANCH: w.way_BRANCH }
  const open = g.row_PENDING, ends: Words = { APPROVED: x.p.st_APPROVED, REJECTED: x.p.st_REJECTED, RETURNED: x.r.st_RETURNED, WAITING: open, BLOCKED: k.st_BLOCKED, CONDITION_UNRESOLVED: w.rc_CONDITION_UNRESOLVED, SEPARATION_OF_DUTIES: w.rc_SEPARATION_OF_DUTIES }
  const waits: Words = { IN_REVIEW: open, REQUESTED: open, SUBMITTED: open, Submitted: open, InReview: open, CancelRequested: open, PENDING: open, REVIEW_NOT_RECORDED: g.row_REVIEW_NOT_RECORDED, PartlyApproved: h.v_PartlyApproved,
    ISSUED_UNVERIFIED: w.ws_ISSUED_UNVERIFIED, VERIFIED: w.ws_VERIFIED }
  const settings: Words = { delegation: admin[language].delegations, deadline: pair('m_733947d770c88830'), reminder: w.reminder, escalation: w.escalation }
  const settingStates: Words = { OTHER_SCREEN: p.status_OWNER_SCREEN, THIS_SCREEN: w.settingsTab }
  return { ...x, w, decision, atLeast: planning[language].minimum, person: pair('m_f04dc1ac65b41999'), title: pair('m_1305000000000171'), condition: pair('m_6867907ad1d51eb8'), priority: pair('m_9077f204711545d1'), unavailable: g.state_UNAVAILABLE, subjects, groups, steps, fields, values, riskLevels, ways, ends, waits, settings, settingStates }
}
export type WorkflowCopy = ReturnType<typeof workflowCopyOf>

const of = (words: Words, code: string) => Object.hasOwn(words, code) ? words[code] : code
export const subjectName = (code: string, x: WorkflowCopy) => of(x.subjects, code)
export const stepName = (code: string, x: WorkflowCopy) => of(x.steps, code)
export const fieldName = (key: string, x: WorkflowCopy) => of(x.fields, key)
export const valueName = (field: string, value: string, x: WorkflowCopy) => Object.hasOwn(x.values, field) ? of(x.values[field], value) : value
export const wayName = (code: string, x: WorkflowCopy) => of(x.ways, code)
export const waitingState = (state: string, x: WorkflowCopy) => of(x.waits, state)
// A trace entry holds the way that was taken, or the end, or the reason of a stop.
export const resultName = (code: string, x: WorkflowCopy) => of({ ...x.ways, ...x.ends }, code)
export const nodeName = (n: Node, x: WorkflowCopy) => `${n.label ?? (n.step !== null ? stepName(n.step, x) : word(x.w, 'k_', n.kind))} (${n.id})`
export const nodeById = (id: string, nodes: readonly Node[], x: WorkflowCopy) => { const n = nodes.find(v => v.id === id); return n ? nodeName(n, x) : id }
export const ruleText = (s: ModuleStep, x: WorkflowCopy) => { const { w } = x, lines = [s.humanOnly ? w.humanOnly : w.notHumanOnly, `${w.excluded}: ${s.excluded.map(e => word(w, 'ex_', e)).join(', ')}`, `${w.results}: ${s.outcomes.map(o => wayName(o, x)).join(', ')}`]
  if (s.after.length) lines.push(`${w.after}: ${s.after.map(a => stepName(a, x)).join(', ')}`)
  if (s.appointment) lines.unshift(w.appointment)
  if (s.permission !== null) lines.unshift(`${w.permission}: ${s.permission}`)
  return lines }
export const testText = (t: Test, x: WorkflowCopy) => [fieldName(t.field, x), word(x.w, 'op_', t.op), t.values.map(v => valueName(t.field, v, x)).join(', ')].filter(Boolean).join(' ')
export const conditionText = (c: Condition, x: WorkflowCopy) => (c.tests.length > 1 ? `${word(x.w, 'm_', c.match)}: ` : '') + c.tests.map(t => testText(t, x)).join('; ')
export const fieldValues = (f: Field, x: WorkflowCopy): [string, string][] => f.type === 'BOOLEAN' ? [['true', x.r.yes], ['false', x.r.no]] : f.values.map(v => [v, valueName(f.key, v, x)])
export const missingText = (code: string, nodes: readonly Node[], x: WorkflowCopy) => {
  const [kind, at] = code.split(':'), names: Words = { name: x.i.name, risk: x.w.risk, owner: x.e.owner, owner_account: x.m.personUnavailable, named_account: x.m.personUnavailable,
    time_zone: x.w.timeZone, working_days: x.w.workingHours, additional_duration: x.w.additional, escalation_account: x.m.personUnavailable }, text = Object.hasOwn(names, kind) ? names[kind] : word(x.w, 'mi_', kind)
  return at === undefined ? text : `${text}: ${kind.startsWith('step_') && kind !== 'step_late' ? stepName(at, x) : nodeById(at, nodes, x)}`
}
// What keeps an approved text from being published: a setting of the company, or a step of the text that nobody could take today.
export const blockerText = (code: string, nodes: readonly Node[], x: WorkflowCopy) => Object.hasOwn(x.w, 'ab_' + code) ? word(x.w, 'ab_', code) : missingText(code, nodes, x)
// What a person can correct is said in words; every other refusal keeps the general text.
export const refusalText = (code: string | null, x: WorkflowCopy) => {
  const names: Words = { workflow_incomplete: x.i.re_incomplete, workflow_node_unsupported: x.w.re_node, workflow_condition_invalid: x.w.re_condition, company_unavailable: x.r.linkUnavailable, separation_of_duties: x.i.independent, workflow_setting_exists: x.w.re_exists, workflow_source_not_waiting: x.w.src_MOVED_ON,
    source_changed: x.w.bc_SOURCE_CHANGED, workflow_running: x.w.re_running, workflow_already_finished: x.w.re_finished, workflow_cancelled_after_vote: x.w.re_cancelledVote, workflow_person_not_missing: x.w.re_notMissing, workflow_not_published: x.w.re_notPublished, workflow_module_decision: x.w.decideInModule, workflow_task_closed: x.w.re_taskClosed,
    workflow_already_assigned: x.w.re_assigned, deputy_not_effective: x.w.re_deputy, deputy_self: x.w.re_deputy, workflow_due_unresolved: x.w.bc_DUE_UNRESOLVED }
  return code !== null && Object.hasOwn(names, code) ? names[code] : definitionRefusal(code, x)
}
