import { request } from './api'
import { ruleAnswers, ruleRef, type RuleAnswer, type RuleRef } from './company-rule-api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// SCREENS-CARGO client contract (62.03; 61.02 §17). Closed server shapes only: an unknown state or an extra member is a contract failure (502).
// A positive decision without its rule version and answers, and a ready file that still has a reason or no end of validity, are contract failures.
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 2000
const code: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Z0-9_]{1,80}$/.test(v)
const field: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Za-z_]{1,80}$/.test(v)
const decimal: Check<string> = (v): v is string => typeof v === 'string' && /^-?(0|[1-9]\d{0,11})(\.\d{1,6})?$/.test(v)
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const codes = arr(code, 20)

export const forms = ['UNKNOWN', 'PACKAGED', 'SOLID_BULK', 'LIQUID_BULK', 'GAS_BULK', 'OTHER'] as const, packingGroups = ['UNKNOWN', 'I', 'II', 'III', 'NOT_ASSIGNED'] as const, choices = ['UNKNOWN', 'YES', 'NO'] as const
export const temperatureKinds = ['FLASH_POINT', 'CONTROL', 'EMERGENCY', 'OTHER_SOURCE'] as const, temperatureUnits = ['CELSIUS', 'KELVIN'] as const, qualities = ['DECLARED', 'MEASURED', 'MISSING', 'DISPUTED'] as const
export const bases = ['GROSS', 'NET', 'OTHER'] as const, identifierKinds = ['UNKNOWN', 'ISO6346', 'OTHER'] as const
export const responsePurposes = ['EMS', 'MFAG', 'SDS', 'RESPONSE_PLAN'] as const
export const bulkPurposes = ['SHIPPER_DECLARATION', 'SCHEDULE', 'SAMPLING', 'LAB_RESULT', 'MOISTURE_SOURCE', 'TML_SOURCE', 'GRAIN_AUTHORISATION', 'APPROVED_STABILITY_RESULT', 'LOADING_PLAN'] as const
export const purposes = ['DECLARATION', 'PACKING_CERTIFICATE', 'MANIFEST', 'STOWAGE_PLAN', 'CLASSIFICATION', 'COMPATIBILITY', ...responsePurposes, ...bulkPurposes, 'OTHER_SOURCE'] as const
export const causes = ['DUPLICATE', 'WRONG_VESSEL', 'NOT_OCCURRED', 'ERRONEOUS_SOURCE'] as const
export const controlKinds = ['SEGREGATION', 'MARKING', 'COMPATIBILITY', 'EVIDENCE_COMPLETENESS', 'CREW_COMPETENCE', 'EQUIPMENT', 'BULK_CONDITION', 'GRAIN_PLAN'] as const
// Every outcome a record can have; which ones a person may choose now comes with the list.
export const outcomes = (kind: string): readonly string[] => kind === 'MARKING' ? ['UNKNOWN', 'ATTENTION', 'INCORRECT', 'CORRECT', 'NOT_APPLICABLE'] : kind === 'COMPATIBILITY' ? ['UNKNOWN', 'REVIEW', 'FAIL', 'PASS', 'NOT_APPLICABLE']
  : ['UNKNOWN', 'ATTENTION', 'FAIL', 'PASS', 'NOT_APPLICABLE']

export type Temperature = { kind: typeof temperatureKinds[number]; value: string | null; unit: typeof temperatureUnits[number]; quality: typeof qualities[number] }
export type Amount = { basis: typeof bases[number]; value: string | null; unit: string }
export type Package = { type: string; count: number | null }
export type Unit = { identifierKind: typeof identifierKinds[number]; identifier: string; seal: string | null; position: string | null }
export type Paper = { purpose: typeof purposes[number]; reference: string; edition: string | null; issuer: string | null; issuedOn: string | null; validUntil: string | null; documentId: string | null; lot: string | null; method: string | null
  sampledAt: string | null; measure: string | null; measureUnit: string | null; noExpiry: boolean | null }
export type Details = { unNumber: string | null; properShippingName: string | null; classCode: string | null; subsidiaryRisks: string[]; packingGroup: typeof packingGroups[number]; marinePollutant: typeof choices[number]; hazardCategory: string | null
  pollutionCategory: string | null; bulkSchedule: string | null; grainProfile: string | null; responsibleRole: string | null; remarks: string | null; temperatures: Temperature[]; amounts: Amount[]; packages: Package[]; documents: Paper[] }
export type Logistics = { voyageId: string | null; reportedStowage: string | null; units: Unit[] }
export type CargoContent = { code: string; cargoName: string; form: typeof forms[number]; declaredBy: string; declaredAt: string | null; details: Details | null; logistics: Logistics | null }
const paper = rec<Paper>({ purpose: one(purposes), reference: text, edition: nul(text), issuer: nul(text), issuedOn: nul(day), validUntil: nul(day), documentId: nul(guid), lot: nul(text), method: nul(text), sampledAt: nul(time), measure: nul(decimal), measureUnit: nul(text), noExpiry: nul(bool) })
const details = rec<Details>({ unNumber: nul(text), properShippingName: nul(text), classCode: nul(text), subsidiaryRisks: arr(text, 10), packingGroup: one(packingGroups), marinePollutant: one(choices), hazardCategory: nul(text), pollutionCategory: nul(text),
  bulkSchedule: nul(text), grainProfile: nul(text), responsibleRole: nul(text), remarks: nul(long), temperatures: arr(rec<Temperature>({ kind: one(temperatureKinds), value: nul(decimal), unit: one(temperatureUnits), quality: one(qualities) }), 10),
  amounts: arr(rec<Amount>({ basis: one(bases), value: nul(decimal), unit: text }), 20), packages: arr(rec<Package>({ type: text, count: nul(int) }), 100), documents: arr(paper, 60) })
const logistics = rec<Logistics>({ voyageId: nul(guid), reportedStowage: nul(text), units: arr(rec<Unit>({ identifierKind: one(identifierKinds), identifier: text, seal: nul(text), position: nul(text) }), 200) })
const content = rec<CargoContent>({ code: text, cargoName: text, form: one(forms), declaredBy: text, declaredAt: nul(time), details: nul(details), logistics: nul(logistics) })

const states = one(['DRAFT', 'SUBMITTED', 'CLOSED', 'RETRACTION_REQUESTED', 'RETRACTED'])
export type CargoCase = { id: string; state: 'DRAFT' | 'SUBMITTED' | 'CLOSED' | 'RETRACTION_REQUESTED' | 'RETRACTED'; retractionCause: typeof causes[number] | null; versionNo: number; revision: number; version: number; content: CargoContent
  missingFields: string[]; result: 'NOT_READY' | 'UNKNOWN' | 'READY'; reasons: string[]; applicability: 'UNRESOLVED' | 'APPLICABLE'; validUntil: string | null; classification: 'VERIFIED' | 'REJECTED' | 'INCONCLUSIVE' | null; linksWithheld: boolean; authoredByYou: boolean; observedByYou: boolean; canEdit: boolean; savedAt: string }
const row0 = rec<CargoCase>({ id: guid, state: states, retractionCause: nul(one(causes)), versionNo: int, revision: int, version: int, content, missingFields: arr(field, 60), result: one(['NOT_READY', 'UNKNOWN', 'READY']), reasons: codes, applicability: one(['UNRESOLVED', 'APPLICABLE']), validUntil: nul(time),
  classification: nul(one(['VERIFIED', 'REJECTED', 'INCONCLUSIVE'])), linksWithheld: bool, authoredByYou: bool, observedByYou: bool, canEdit: bool, savedAt: time })
// A result without a reason would look like a finding nobody can trace.
const row: Check<CargoCase> = (v): v is CargoCase => row0(v) && (v.result === 'READY') === (v.reasons.length === 0) && (v.result === 'READY') === (v.validUntil !== null) &&
  (v.result !== 'READY' || v.state === 'SUBMITTED' && v.classification === 'VERIFIED' && v.applicability === 'APPLICABLE')
export type Rights = { details: boolean; logistics: boolean; write: boolean; submit: boolean; observe: boolean; verifyClassification: boolean; reviewObservation: boolean; verifyRetraction: boolean
  confirmClassification: boolean; acceptPass: boolean; acceptNotApplicable: boolean }
const rights = rec<Rights>({ details: bool, logistics: bool, write: bool, submit: bool, observe: bool, verifyClassification: bool, reviewObservation: bool, verifyRetraction: bool,
  confirmClassification: bool, acceptPass: bool, acceptNotApplicable: bool })
export type Option = { id: string; label: string }
const options = arr(rec<Option>({ id: guid, label: text }), 500)
export type CargoList = { vesselId: string; items: CargoCase[]; truncated: boolean; voyages: Option[]; documents: Option[]; rights: Rights; missingSources: string[]; rule: RuleRef | null; requiredPapers: string[]
  outcomes: { kind: typeof controlKinds[number]; outcomes: string[] }[] }
const list0 = rec<CargoList>({ vesselId: guid, items: arr(row, 100), truncated: bool, voyages: options, documents: options, rights, missingSources: codes, rule: nul(ruleRef), requiredPapers: arr(one(purposes), 20),
  outcomes: arr(rec<CargoList['outcomes'][number]>({ kind: one(controlKinds), outcomes: arr(code, 5) }), 8) })
const list: Check<CargoList> = (v): v is CargoList => list0(v) && v.missingSources.length > 0 && v.outcomes.length === controlKinds.length && v.outcomes.every(o => o.outcomes.every(x => outcomes(o.kind).includes(x))) &&
  (v.rule === null ? !v.rights.confirmClassification && !v.rights.acceptPass && !v.rights.acceptNotApplicable && v.items.every(i => i.result !== 'READY') : v.rule.kind === 'CARGO_RULE_SET' && v.rule.state === 'APPROVED')

const actions = ['SAVE', 'SUBMIT', 'CORRECT', 'CLOSE', 'REOPEN', 'REQUEST_RETRACTION', 'ACCEPT_RETRACTION', 'REJECT_RETRACTION', 'REVIEW_CLASSIFICATION', 'OBSERVE', 'REVIEW_OBSERVATION'] as const
export type CargoStep = { revision: number; versionNo: number; state: string; action: string; cause: typeof causes[number] | null; reason: string | null; actorId: string; actorIsYou: boolean; savedAt: string; content: CargoContent | null }
const step = rec<CargoStep>({ revision: int, versionNo: int, state: states, action: one(actions), cause: nul(one(causes)), reason: nul(long), actorId: guid, actorIsYou: bool, savedAt: time, content: nul(content) })
export type Review = { versionNo: number; result: string; reason: string; actorId: string; actorIsYou: boolean; savedAt: string; rule: RuleRef | null; answers: RuleAnswer[] | null }
const review = (results: readonly string[]): Check<Review> => { const shape = rec<Review>({ versionNo: int, result: one(results), reason: long, actorId: guid, actorIsYou: bool, savedAt: time, rule: nul(ruleRef), answers: nul(ruleAnswers) })
  return (v): v is Review => shape(v) && ['VERIFIED', 'PASS', 'NOT_APPLICABLE'].includes(v.result) === (v.rule !== null && v.answers !== null) && (v.rule === null) === (v.answers === null) }
export type Observation = { id: string; versionNo: number; kind: typeof controlKinds[number]; outcome: string; description: string; observedAt: string; supersedes: string | null; correctedBy: string | null; actorId: string; actorIsYou: boolean; savedAt: string; review: Review | null
  // Decisions of other people that a later review took back.
  earlierReviews: Review[] }
const checked = review(['UNKNOWN', 'FAIL', 'PASS', 'NOT_APPLICABLE'])
const observation0 = rec<Observation>({ id: guid, versionNo: int, kind: one(controlKinds), outcome: code, description: long, observedAt: time, supersedes: nul(guid), correctedBy: nul(guid), actorId: guid, actorIsYou: bool, savedAt: time, review: nul(checked),
  earlierReviews: arr(checked, 10) })
const observation: Check<Observation> = (v): v is Observation => observation0(v) && outcomes(v.kind).includes(v.outcome) &&
  (v.review?.result !== 'PASS' || v.outcome === 'PASS' || v.outcome === 'CORRECT') && (v.review?.result !== 'NOT_APPLICABLE' || v.outcome === 'NOT_APPLICABLE') && (v.review !== null || v.earlierReviews.length === 0)
export type CargoView = { case: CargoCase; history: CargoStep[]; historyTruncated: boolean; observations: Observation[] | null; classificationReviews: Review[] | null; rights: Rights }
const view = rec<CargoView>({ case: row, history: arr(step, 100), historyTruncated: bool, observations: nul(arr(observation, 2000)), classificationReviews: nul(arr(review(['VERIFIED', 'REJECTED', 'INCONCLUSIVE']), 2000)), rights })

export type ShipDocument = { id: string; code: string; title: string; currentRevision: number | null; href: string }
const href: Check<string> = (v): v is string => typeof v === 'string' && /^\/app\/document-compare\/[0-9a-f-]{36}\?document=[0-9a-f-]{36}$/.test(v)
export type ResponseView = { vesselId: string; items: CargoCase[]; truncated: boolean; documents: ShipDocument[]; detailAccess: boolean; logisticsAccess: boolean; documentAccess: boolean; missingSources: string[]; humanCoordinationRequired: true }
const response0 = rec<ResponseView>({ vesselId: guid, items: arr(row, 100), truncated: bool, documents: arr(rec<ShipDocument>({ id: guid, code: text, title: text, currentRevision: nul(int), href }), 6000), detailAccess: bool, logisticsAccess: bool, documentAccess: bool,
  missingSources: codes, humanCoordinationRequired: (v): v is true => v === true })
const response: Check<ResponseView> = (v): v is ResponseView => response0(v) && v.missingSources.length > 0

const base = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/`
const read = async <T,>(check: Check<T>, path: string, signal: AbortSignal, valid?: (x: T) => boolean) => decodeHr(check, await request<unknown>(path, signal), valid)
// An answer for another ship or file is a contract failure, never shown under the requested one.
const same = (vessel: string) => (v: { vesselId: string }) => v.vesselId.toLowerCase() === vessel.toLowerCase()
export const cargoApi = {
  list: (vessel: string, signal: AbortSignal) => read(list, base(vessel) + 'cargo-cases', signal, same(vessel)),
  case: (vessel: string, id: string, signal: AbortSignal) => read(view, `${base(vessel)}cargo-cases/${encodeURIComponent(id)}`, signal, v => v.case.id === id),
  response: (vessel: string, signal: AbortSignal) => read(response, base(vessel) + 'dangerous-goods-response', signal, same(vessel)),
}
export const cargoCommand = (vessel: string, rest: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: base(vessel) + 'cargo-cases' + rest, body })
