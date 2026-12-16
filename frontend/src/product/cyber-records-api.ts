import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'
import { ruleAnswers, ruleRef, severityLevels, type RuleAnswer, type RuleKind, type RuleRef } from './company-rule-api'

// SCREENS-CYBER client contract (63.06). Closed server shapes only: an unknown state or an extra member is a contract failure (502).
// A severity, an authorization and a closure are accepted only together with the company rule they were decided with.
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const code: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Z0-9_]{1,80}$/.test(v)
const refOf = (kind: RuleKind): Check<RuleRef> => (v): v is RuleRef => ruleRef(v) && v.kind === kind
const answersFor = (rule: RuleRef | null, given: RuleAnswer[] | null) => given === null || rule !== null && given.every(a => rule.items.some(i => i.key === a.key))
// A step the state allows. A refusal says why this person cannot take it now.
export type CyberStep = { action: string; refusal: string | null }
const cyberSteps = arr(rec<CyberStep>({ action: code, refusal: nul(text) }), 20)

export const itOtClasses = ['IT', 'OT', 'INTEGRATED'] as const, criticalities = ['UNKNOWN', 'LOW', 'MEDIUM', 'HIGH', 'CRITICAL'] as const
export const threats = ['MALWARE', 'UNAUTHORIZED_ACCESS', 'SUPPLY_CHAIN', 'CONFIGURATION', 'AVAILABILITY', 'DATA_EXPOSURE', 'OTHER'] as const
export const likelihoods = ['UNKNOWN', 'LOW', 'MEDIUM', 'HIGH'] as const, exposures = ['UNKNOWN', 'SUSPECTED', 'CONFIRMED'] as const, impacts = ['UNKNOWN', 'NONE_IDENTIFIED', 'POTENTIAL', 'ACTUAL'] as const
export const privacyImpacts = ['UNKNOWN', 'POSSIBLE', 'CONFIRMED', 'NONE_IDENTIFIED'] as const
export const restrictions = ['NONE', 'MONITOR', 'HOLD'] as const, backups = ['UNKNOWN', 'YES', 'NO'] as const, implementations = ['UNKNOWN', 'IMPLEMENTED', 'NOT_IMPLEMENTED'] as const
export const severities = ['UNASSESSED', ...severityLevels] as const, causes = ['NEW_EVIDENCE', 'SOURCE_INVALIDATED', 'RESTORE_REGRESSION', 'WRONG_CLOSURE'] as const, observations = ['OBSERVED', 'NOT_OBSERVED', 'UNKNOWN'] as const
export const integrities = ['UNKNOWN', 'PASS', 'FAIL'] as const, coverages = ['UNKNOWN', 'COMPLETE', 'PARTIAL'] as const
export const targets = ['ACCOUNT_REQUEST', 'GRANT_REQUEST', 'AI_KILL_REQUEST', 'MANUAL_OT_TASK'] as const
export const effects = ['RESTRICT_ACCESS', 'REVOKE_ACCESS', 'DISABLE_AI_ROUTE', 'ISOLATE_MANUALLY', 'RESTORE_MANUALLY'] as const

export type Option = { id: string; label: string }
const options = arr(rec<Option>({ id: guid, label: text }), 2000)
type Step<C> = { revision: number; state: string; action: string; reason: string | null; actorId: string; actorIsYou: boolean; savedAt: string; content: C }
const step = <C extends object>(state: Check<string>, action: Check<string>, content: Check<C>) =>
  rec<Step<C>>({ revision: int, state, action, reason: nul(long), actorId: guid, actorIsYou: bool, savedAt: time, content } as { [K in keyof Step<C>]-?: Check<Step<C>[K]> })

// RAD-005 (docs/requirements/po-rad-20261210.md L43-L46): the digital infrastructure fields of the same system. null is "not declared" (UNKNOWN).
export const deviceClasses = ['NETWORK_DEVICE', 'SERVER', 'WORKSTATION', 'OT_CONTROLLER', 'NAVIGATION', 'COMMUNICATION', 'SATELLITE_TERMINAL', 'OTHER'] as const
export const connectionStates = ['CONNECTED', 'DISCONNECTED', 'STANDALONE'] as const
export const inventoryReviews = ['REVIEW_REQUIRED', 'DECLARED_COMPLETE'] as const
export const inventoryFields = ['deviceClass', 'itOt', 'criticality', 'manufacturer', 'model', 'softwareVersion', 'typeApproval', 'connectionState', 'lastVerifiedOn'] as const
// QA RAD-005 m2: the last check is older than the company's approved limit (CYBER_INVENTORY_RULE); without a limit the server never sends it.
export const inventoryGapCodes = [...inventoryFields, 'lastVerifiedStale'] as const
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
export type DigitalFields = { deviceClass: typeof deviceClasses[number] | null; manufacturer: string | null; model: string | null; softwareVersion: string | null; typeApproval: string | null
  connectionState: typeof connectionStates[number] | null; lastVerifiedOn: string | null }
export const digitalFields = (c: DigitalFields): DigitalFields => ({ deviceClass: c.deviceClass, manufacturer: c.manufacturer, model: c.model, softwareVersion: c.softwareVersion, typeApproval: c.typeApproval,
  connectionState: c.connectionState, lastVerifiedOn: c.lastVerifiedOn })
export type AssetContent = { code: string; name: string; function: string | null; itOt: typeof itOtClasses[number] | null; criticality: typeof criticalities[number]; zoneName: string | null; responsibleRole: string | null; equipmentId: string | null; notes: string | null } & DigitalFields
const assetContent = rec<AssetContent>({ code: text, name: text, function: nul(text), itOt: nul(one(itOtClasses)), criticality: one(criticalities), zoneName: nul(text), responsibleRole: nul(text), equipmentId: nul(guid), notes: nul(long),
  deviceClass: nul(one(deviceClasses)), manufacturer: nul(text), model: nul(text), softwareVersion: nul(text), typeApproval: nul(text), connectionState: nul(one(connectionStates)), lastVerifiedOn: nul(day) })
const assetStates = one(['DECLARED', 'RETIRED'])
export type CyberAsset = { id: string; companyId: string | null; state: 'DECLARED' | 'RETIRED'; revision: number; version: number; content: AssetContent; equipmentState: 'NOT_LINKED' | 'LINKED' | 'WITHHELD'; equipmentLabel: string | null; savedAt: string
  inventoryReview: typeof inventoryReviews[number]; inventoryGaps: typeof inventoryGapCodes[number][] }
const asset0 = rec<CyberAsset>({ id: guid, companyId: nul(guid), state: assetStates, revision: int, version: int, content: assetContent, equipmentState: one(['NOT_LINKED', 'LINKED', 'WITHHELD']), equipmentLabel: nul(text), savedAt: time,
  inventoryReview: one(inventoryReviews), inventoryGaps: arr(one(inventoryGapCodes), inventoryGapCodes.length) })
// An entry is DECLARED_COMPLETE only with no open field; an UNKNOWN never reads as complete.
const asset: Check<CyberAsset> = (v): v is CyberAsset => asset0(v) && (v.equipmentState === 'LINKED') === (v.content.equipmentId !== null) &&
  (v.inventoryReview === 'DECLARED_COMPLETE') === (v.inventoryGaps.length === 0)
const readState = one(['AVAILABLE', 'WITHHELD'])
type ReadState = 'AVAILABLE' | 'WITHHELD'
export { asset as cyberAssetShape, options as cyberOptions }
export type AssetList = { vesselId: string; items: CyberAsset[]; truncated: boolean; equipmentState: ReadState; equipment: Option[]; canWrite: boolean }
const assetList = rec<AssetList>({ vesselId: guid, items: arr(asset, 100), truncated: bool, equipmentState: readState, equipment: options, canWrite: bool })
export type CompanyAssetList = { companies: Option[]; items: CyberAsset[]; truncated: boolean; canWrite: boolean }
const companyList = rec<CompanyAssetList>({ companies: options, items: arr(asset, 100), truncated: bool, canWrite: bool })
export type AssetHistory = { id: string; history: Step<AssetContent>[]; historyTruncated: boolean }
const assetHistory = rec<AssetHistory>({ id: guid, history: arr(step(assetStates, one(['SAVE', 'RETIRE', 'RESTORE']), assetContent), 100), historyTruncated: bool })

export type Evidence = { id: string; revision: number; title: string | null; verification: string; current: boolean }
const evidence = arr(rec<Evidence>({ id: guid, revision: int, title: nul(text), verification: code, current: bool }), 100)
export type AssetOption = { id: string; code: string; name: string; itOt: typeof itOtClasses[number] | null; state: 'DECLARED' | 'RETIRED' }
const assetOptions = arr(rec<AssetOption>({ id: guid, code: text, name: text, itOt: nul(one(itOtClasses)), state: assetStates }), 500)
const ids = arr(guid, 100)

export type ControlContent = { code: string; title: string; scope: string | null; responsibleRole: string | null; procedureRef: string | null; backupRequired: typeof backups[number]; threatCategory: typeof threats[number] | null
  threatStatement: string | null; likelihood: typeof likelihoods[number]; exposure: typeof exposures[number]; safetyImpact: typeof impacts[number]; consequence: string | null; proposedRestriction: typeof restrictions[number]
  implementationState: typeof implementations[number]; observation: string | null; observedAt: string | null; notes: string | null; assetIds: string[]; evidenceIds: string[] }
const controlContent = rec<ControlContent>({ code: text, title: text, scope: nul(text), responsibleRole: nul(text), procedureRef: nul(text), backupRequired: one(backups), threatCategory: nul(one(threats)), threatStatement: nul(long),
  likelihood: one(likelihoods), exposure: one(exposures), safetyImpact: one(impacts), consequence: nul(long), proposedRestriction: one(restrictions), implementationState: one(implementations), observation: nul(long), observedAt: nul(time),
  notes: nul(long), assetIds: ids, evidenceIds: ids })
export const controlStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'APPROVED', 'REJECTED', 'RETIRED'] as const
export type CyberControl = { id: string; state: typeof controlStates[number]; revision: number; reviewedRevision: number | null; version: number; content: ControlContent; missingFields: string[]; preparedByYou: boolean; evidence: Evidence[]
  evidenceWithheld: boolean; savedAt: string }
const control0 = rec<CyberControl>({ id: guid, state: one(controlStates), revision: int, reviewedRevision: nul(int), version: int, content: controlContent, missingFields: arr(text, 20), preparedByYou: bool, evidence, evidenceWithheld: bool, savedAt: time })
// An approved state always names the version a person approved.
const control: Check<CyberControl> = (v): v is CyberControl => control0(v) && (v.state !== 'APPROVED' || v.reviewedRevision === v.revision)
// The approved company list with the targets of a restore test.
export type RequiredList = { rule: RuleRef; recoveryMinutes: number; dataLossMinutes: number; periodMonths: number }
export const requiredList = nul(rec<RequiredList>({ rule: refOf('CYBER_REQUIRED_CONTROLS'), recoveryMinutes: int, dataLossMinutes: int, periodMonths: int }))
export type ControlList = { vesselId: string; items: CyberControl[]; truncated: boolean; assets: AssetOption[]; evidenceState: ReadState; evidence: Option[]; canWrite: boolean; canReview: boolean; required: RequiredList | null }
const controlList = rec<ControlList>({ vesselId: guid, items: arr(control, 100), truncated: bool, assets: assetOptions, evidenceState: readState, evidence: options, canWrite: bool, canReview: bool, required: requiredList })
export type ControlView = { control: CyberControl; history: Step<ControlContent>[]; historyTruncated: boolean; canWrite: boolean; canReview: boolean }
const controlView = rec<ControlView>({ control, history: arr(step(one(controlStates), one(['SAVE', 'SUBMIT', 'REVISE', 'RETIRE', 'APPROVE', 'RETURN', 'REJECT']), controlContent), 100), historyTruncated: bool, canWrite: bool, canReview: bool })

export type RestoreContent = { summary: string; backupCapturedAt: string; failureAt: string; startedAt: string; completedAt: string; dataRestoredThrough: string | null; dataUnknownReason: string | null; integrity: typeof integrities[number]; coverage: typeof coverages[number] }
const restoreContent = rec<RestoreContent>({ summary: long, backupCapturedAt: time, failureAt: time, startedAt: time, completedAt: time, dataRestoredThrough: nul(time), dataUnknownReason: nul(text), integrity: one(integrities), coverage: one(coverages) })
export const minutes: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v) && v >= 0
export type RestoreTest = { id: string; assetId: string; state: 'RECORDED' | 'VERIFIED' | 'RETURNED'; outcome: 'PASS' | 'FAIL' | 'UNKNOWN'; content: RestoreContent; recoveryMinutes: number; dataLossMinutes: number | null; recordedByYou: boolean; recordedAt: string
  verifyReason: string | null; verifiedAt: string | null; version: number }
const restoreTest0 = rec<RestoreTest>({ id: guid, assetId: guid, state: one(['RECORDED', 'VERIFIED', 'RETURNED']), outcome: one(['PASS', 'FAIL', 'UNKNOWN']), content: restoreContent, recoveryMinutes: minutes, dataLossMinutes: nul(minutes), recordedByYou: bool,
  recordedAt: time, verifyReason: nul(long), verifiedAt: nul(time), version: int })
// Only a test that another person checked, with known data and a complete, correct restore, can meet the targets.
const restoreTest: Check<RestoreTest> = (v): v is RestoreTest => restoreTest0(v) && (v.state === 'RECORDED') === (v.verifiedAt === null) && (v.dataLossMinutes === null) === (v.content.dataRestoredThrough === null) &&
  (v.outcome !== 'PASS' || v.state === 'VERIFIED' && v.dataLossMinutes !== null && v.content.integrity === 'PASS' && v.content.coverage === 'COMPLETE')
export type RestoreList = { vesselId: string; items: RestoreTest[]; truncated: boolean; assets: AssetOption[]; required: RequiredList | null; canWrite: boolean; canReview: boolean }
const restoreList0 = rec<RestoreList>({ vesselId: guid, items: arr(restoreTest, 100), truncated: bool, assets: assetOptions, required: requiredList, canWrite: bool, canReview: bool })
const restoreList: Check<RestoreList> = (v): v is RestoreList => restoreList0(v) && (v.required !== null || v.items.every(t => t.outcome !== 'PASS'))

export type CaseContent = { summary: string; initialObservation: string; timePrecision: 'UNKNOWN' | 'EXACT'; observedAt: string | null; uncertaintyReason: string | null; threatCategory: typeof threats[number] | null; notes: string | null; assetIds: string[]; evidenceIds: string[] }
const caseContent = rec<CaseContent>({ summary: text, initialObservation: long, timePrecision: one(['UNKNOWN', 'EXACT']), observedAt: nul(time), uncertaintyReason: nul(text), threatCategory: nul(one(threats)), notes: nul(long), assetIds: ids, evidenceIds: ids })
export const caseStates = ['REPORTED', 'TRIAGED', 'CONTAINMENT_COORDINATION', 'RECOVERY_REVIEW', 'MONITORING', 'CLOSURE_REVIEW', 'CLOSED'] as const
export type EventLink = { state: 'NOT_LINKED' | 'LINKED' | 'WITHHELD'; id: string | null; eventNo: string | null; eventState: string | null }
const link0 = rec<EventLink>({ state: one(['NOT_LINKED', 'LINKED', 'WITHHELD']), id: nul(guid), eventNo: nul(text), eventState: nul(code) })
// A withheld link carries nothing, so that it looks the same with and without an event behind it.
const link: Check<EventLink> = (v): v is EventLink => link0(v) && [v.id, v.eventNo, v.eventState].every(x => (x !== null) === (v.state === 'LINKED'))
export type CyberCase = { id: string; caseNo: string; state: typeof caseStates[number]; severity: typeof severities[number]; safetyImpact: typeof impacts[number]; privacyImpact: typeof privacyImpacts[number]; revision: number; version: number; content: CaseContent
  preparedByYou: boolean; safetyEvent: EventLink; evidence: Evidence[]; evidenceWithheld: boolean; savedAt: string; severityRule: RuleRef | null }
const incident0 = rec<CyberCase>({ id: guid, caseNo: text, state: one(caseStates), severity: one(severities), safetyImpact: one(impacts), privacyImpact: one(privacyImpacts), revision: int, version: int, content: caseContent, preparedByYou: bool,
  safetyEvent: link, evidence, evidenceWithheld: bool, savedAt: time, severityRule: nul(refOf('CYBER_SEVERITY_SCALE')) })
// A level always names the scale it was taken from, and a case never closes while the question about personal data is open.
const decided = (privacy: string) => privacy === 'CONFIRMED' || privacy === 'NONE_IDENTIFIED'
const incident: Check<CyberCase> = (v): v is CyberCase => incident0(v) && (v.severity === 'UNASSESSED') === (v.severityRule === null) && (!['CLOSURE_REVIEW', 'CLOSED'].includes(v.state) || v.severityRule !== null && decided(v.privacyImpact))
export type CaseList = { vesselId: string; items: CyberCase[]; truncated: boolean; assets: AssetOption[]; evidenceState: ReadState; evidence: Option[]; safetyEventState: ReadState; safetyEvents: Option[]; canWrite: boolean; canDecide: boolean
  severityScale: RuleRef | null; responseMethod: RuleRef | null; closureRule: RuleRef | null }
const caseList0 = rec<CaseList>({ vesselId: guid, items: arr(incident, 100), truncated: bool, assets: assetOptions, evidenceState: readState, evidence: options, safetyEventState: readState, safetyEvents: options, canWrite: bool, canDecide: bool,
  severityScale: nul(refOf('CYBER_SEVERITY_SCALE')), responseMethod: nul(refOf('CYBER_RESPONSE_METHOD')), closureRule: nul(refOf('CYBER_CLOSURE_RULE')) })
const caseList: Check<CaseList> = (v): v is CaseList => caseList0(v) && (v.safetyEventState === 'AVAILABLE' || v.safetyEvents.length === 0)
const containmentStates = ['SUBMITTED', 'RETURNED', 'REJECTED', 'AUTHORIZED', 'CARRIED_OUT', 'VERIFIED', 'NOT_EFFECTIVE', 'CANCELLED'] as const
export type Containment = { id: string; assetId: string | null; targetKind: typeof targets[number]; effect: typeof effects[number]; rationale: string; state: typeof containmentStates[number]; delivery: 'NOT_SENT'; effectState: typeof observations[number]; needsOt: boolean
  proposedByYou: boolean; proposedAt: string; decisionReason: string | null; decidedAt: string | null; version: number; steps: CyberStep[]; caseCorrected: boolean; rule: RuleRef | null; answers: RuleAnswer[] | null; validUntil: string | null; expired: boolean
  otAuthorizedAt: string | null; otReason: string | null; otRule: RuleRef | null; otAnswers: RuleAnswer[] | null; performedAt: string | null; effectNote: string | null; endedAt: string | null; endReason: string | null }
const method = nul(refOf('CYBER_RESPONSE_METHOD'))
const containment0 = rec<Containment>({ id: guid, assetId: nul(guid), targetKind: one(targets), effect: one(effects), rationale: long, state: one(containmentStates), delivery: one(['NOT_SENT']), effectState: one(observations), needsOt: bool,
  proposedByYou: bool, proposedAt: time, decisionReason: nul(long), decidedAt: nul(time), version: int, steps: cyberSteps, caseCorrected: bool, rule: method, answers: nul(ruleAnswers), validUntil: nul(time), expired: bool,
  otAuthorizedAt: nul(time), otReason: nul(long), otRule: method, otAnswers: nul(ruleAnswers), performedAt: nul(time), effectNote: nul(long), endedAt: nul(time), endReason: nul(long) })
// Nothing is authorized without the method and its answers, and only an effect a person saw can be confirmed.
const containment: Check<Containment> = (v): v is Containment => containment0(v) && (!['AUTHORIZED', 'CARRIED_OUT', 'VERIFIED', 'NOT_EFFECTIVE', 'CANCELLED'].includes(v.state) || v.rule !== null && v.answers !== null && v.validUntil !== null) &&
  ['CARRIED_OUT', 'VERIFIED', 'NOT_EFFECTIVE'].includes(v.state) === (v.performedAt !== null) && (v.state !== 'VERIFIED' || v.effectState === 'OBSERVED') && (v.otAuthorizedAt === null) === (v.otRule === null) &&
  answersFor(v.rule, v.answers) && answersFor(v.otRule, v.otAnswers)
export type CaseDetail = { severity: typeof severities[number]; safetyImpact: typeof impacts[number]; privacyImpact: typeof privacyImpacts[number]; cause: typeof causes[number] | null }
export type CaseStep = Step<CaseContent> & { rule: RuleRef | null; answers: RuleAnswer[] | null; detail: CaseDetail | null }
const caseStep0 = rec<CaseStep>({ revision: int, state: one(caseStates), action: one(['SAVE', 'CORRECT', 'TRIAGE', 'PROPOSE_CONTAINMENT', 'NO_CONTAINMENT', 'RECORD_RESTORATION', 'ACCEPT_RESTORATION', 'REQUEST_CLOSURE', 'RETURN', 'CLOSE', 'REOPEN']), reason: nul(long),
  actorId: guid, actorIsYou: bool, savedAt: time, content: caseContent, rule: nul(ruleRef), answers: nul(ruleAnswers), detail: nul(rec<CaseDetail>({ severity: one(severities), safetyImpact: one(impacts), privacyImpact: one(privacyImpacts), cause: nul(one(causes)) })) })
const caseStep: Check<CaseStep> = (v): v is CaseStep => caseStep0(v) && answersFor(v.rule, v.answers)
export type CaseView = { incident: CyberCase; containments: Containment[]; history: CaseStep[]; historyTruncated: boolean; canWrite: boolean; canDecide: boolean; steps: CyberStep[] }
const caseView = rec<CaseView>({ incident, containments: arr(containment, 100), history: arr(caseStep, 100), historyTruncated: bool, canWrite: bool, canDecide: bool, steps: cyberSteps })

const base = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/`
// A null vessel is the company inventory.
const assetsPath = (vessel: string | null) => vessel === null ? 'cyber-company-assets' : base(vessel) + 'cyber-assets'
const read = async <T,>(check: Check<T>, path: string, signal: AbortSignal, valid?: (x: T) => boolean) => decodeHr(check, await request<unknown>(path, signal), valid)
// An answer for another vessel or record is a contract failure, never shown under the requested one.
const same = (vessel: string) => (v: { vesselId: string }) => v.vesselId.toLowerCase() === vessel.toLowerCase()
export const cyberApi = {
  assets: (vessel: string, signal: AbortSignal) => read(assetList, assetsPath(vessel), signal, v => same(vessel)(v) && v.items.every(a => a.companyId === null)),
  companyAssets: (signal: AbortSignal) => read(companyList, assetsPath(null), signal, v => v.items.every(a => a.companyId !== null)),
  assetHistory: (vessel: string | null, id: string, signal: AbortSignal) => read(assetHistory, `${assetsPath(vessel)}/${encodeURIComponent(id)}`, signal, v => v.id === id),
  controls: (vessel: string, signal: AbortSignal) => read(controlList, base(vessel) + 'cyber-controls', signal, same(vessel)),
  control: (vessel: string, id: string, signal: AbortSignal) => read(controlView, `${base(vessel)}cyber-controls/${encodeURIComponent(id)}`, signal, v => v.control.id === id),
  restoreTests: (vessel: string, signal: AbortSignal) => read(restoreList, base(vessel) + 'cyber-restore-tests', signal, same(vessel)),
  cases: (vessel: string, signal: AbortSignal) => read(caseList, base(vessel) + 'cyber-incidents', signal, same(vessel)),
  case: (vessel: string, id: string, signal: AbortSignal) => read(caseView, `${base(vessel)}cyber-incidents/${encodeURIComponent(id)}`, signal, v => v.incident.id === id),
}
// `rest` starts with the collection; the inventory of a company has its own address.
export const cyberCommand = (vessel: string | null, rest: string, body: Record<string, unknown>): HrCommand =>
  ({ key: crypto.randomUUID(), method: 'POST', path: rest.startsWith('cyber-assets') ? assetsPath(vessel) + rest.slice('cyber-assets'.length) : base(vessel ?? '') + rest, body })
