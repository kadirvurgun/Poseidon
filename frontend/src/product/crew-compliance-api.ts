import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { isTrainingTypeLinkState, isTrainingTypeRef, type TrainingTypeLinkState, type TrainingTypeRef } from './training-types-api'
import type { components } from '../generated/api'

// S7 WP-A (DEV-048/049/050) consumer contract. Generated shapes plus defensive decoders:
// an unknown state never becomes a positive presentation.
type S = components['schemas']
export type EligibilityState = 'ELIGIBLE' | 'ATTENTION' | 'NOT_ELIGIBLE' | 'REVIEW_REQUIRED'
export const eligibilityStates: readonly EligibilityState[] = ['ELIGIBLE', 'ATTENTION', 'NOT_ELIGIBLE', 'REVIEW_REQUIRED']
export const credentialStatuses = ['VERIFIED_CURRENT', 'UNVERIFIED', 'EXPIRED', 'EXPIRY_UNKNOWN', 'VERIFICATION_NEGATIVE', 'VERIFICATION_NOT_CURRENT'] as const
export type CredentialStatus = (typeof credentialStatuses)[number]
export type EligibilityResult = S['CrewEligibilityResult']
// Fields that the generated contract does not have yet. Each one is checked below before a screen uses it.
const nameStates = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable'] as const
type Person = { displayName: string | null; nameState: (typeof nameStates)[number]; positionCode: string | null; rank: string | null }
export type ManningMember = Person & { assignmentId: string; presence: string }
export type ManningDocument = { id: string; revision: number; documentReference: string | null; issuerReference: string | null; watchPattern: string | null; validFrom: string | null; validUntil: string | null }
export type SafeManningView = S['SafeManningView'] & { members?: ManningMember[] | null; positions?: { id: string; code: string; rank: string | null }[] | null; msmd?: ManningDocument | null }
export type RegisterRow = S['CrewCertificateRegister']['items'][number] & Person & { issueDate: string | null; vesselTypeScope: string | null; syncState: string; assertionDuty: string | null; assertionAt: string | null }
export type CertificateRegister = Omit<S['CrewCertificateRegister'], 'items'> & { items: RegisterRow[] }
export type VerificationView = S['CrewCredentialVerificationView']
export const requirementTexts = ['requiredLevel', 'renewalRule', 'regulatoryReference', 'companyStandardReference', 'owner', 'effectiveFrom', 'effectiveTo', 'notes'] as const
export type RequirementTexts = Record<(typeof requirementTexts)[number], string | null>
// MD-03: the catalog training type of a TRAINING/FAMILIARIZATION requirement (null when none is linked) and its link state.
export type Requirement = Omit<S['CrewCompetenceMatrix']['items'][number], 'trainingType' | 'trainingTypeState'> & RequirementTexts &
  { trainingType: TrainingTypeRef | null; trainingTypeState: TrainingTypeLinkState }
export type CompetenceMatrix = Omit<S['CrewCompetenceMatrix'], 'items'> & { items: Requirement[] }
export type EvidenceLink = { kind: 'EVIDENCE' | 'CONTROLLED_DOCUMENT'; id: string; revision: number }
export const recordTexts = ['currentLevel', 'assessmentMethod', 'objectiveEvidence', 'developmentAction', 'notes'] as const
export type RecordTexts = Record<(typeof recordTexts)[number], string | null>
export type CompetenceRecord = S['CrewCompetenceView']['records'][number] & RecordTexts & { evidence: EvidenceLink | null; evidenceLabel: string | null; assessorName: string | null }
export type CompetenceView = Omit<S['CrewCompetenceView'], 'records' | 'requirements' | 'evidenceOptions'> & { records: CompetenceRecord[]; requirements: { id: string; positionId: string; requirementType: string; reference: string }[]
  evidenceOptions: (EvidenceLink & { label: string })[] }
export type RequirementCommand = S['CrewCompetenceRequirementCommand'] & Partial<RequirementTexts> & { trainingTypeId?: string }
export type RecordCommand = S['CrewCompetenceRecordCommand'] & Partial<RecordTexts> & { evidence?: EvidenceLink }
// Read by the existing certificate endpoint of one crew member, which audits who opened the details.
export type CredentialDetail = { number: string | null; issuer: string | null; limitations: string | null; country: string | null; stcw: string | null }
export type SignOffCommand = S['CrewCompetenceSignOffCommand']
export type AssertionCommand = S['CrewCredentialAssertionCommand']
export type DecisionCommand = S['SafeManningDecisionCommand']
export type CommandOutcome = S['CrewCommandOutcome']

const invalid = () => new ApiError(502, 'invalid_contract')
const obj = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const maybe = (v: unknown): v is string | null => v === null || typeof v === 'string'
const texts = (v: Record<string, unknown>, keys: readonly string[]) => keys.every(k => maybe(v[k]))
// A name may appear only when the server says that it is visible.
const person = (v: Record<string, unknown>) => nameStates.includes(v.nameState as (typeof nameStates)[number]) && texts(v, ['displayName', 'positionCode', 'rank']) && (v.nameState === 'Visible') === (v.displayName !== null)
const link = (v: unknown): v is EvidenceLink => obj(v) && (v.kind === 'EVIDENCE' || v.kind === 'CONTROLLED_DOCUMENT') && isGuid(v.id) && Number.isSafeInteger(v.revision) && (v.revision as number) > 0
export const trainingRequirementTypes: readonly string[] = ['TRAINING', 'FAMILIARIZATION']
// A server without the MD-03 link answers no state: an unlinked training requirement is then review required, never "linked".
function withTrainingType(r: Record<string, unknown>) {
  const type = r.trainingType ?? null
  if (type !== null && !isTrainingTypeRef(type)) throw invalid()
  const state = r.trainingTypeState ?? (type ? 'Linked' : trainingRequirementTypes.includes(r.requirementType as string) ? 'ReviewRequired' : 'None')
  if (!isTrainingTypeLinkState(state) || (state === 'Linked') !== (type !== null)) throw invalid()
  return { ...r, trainingType: type, trainingTypeState: state }
}
export function decodeMatrix(v: unknown): CompetenceMatrix {
  if (!obj(v) || !Array.isArray(v.items) || typeof v.canWrite !== 'boolean' || !v.items.every(r => obj(r) && isGuid(r.id) && isGuid(r.positionId) && texts(r, requirementTexts))) throw invalid()
  return { ...v, items: (v.items as Record<string, unknown>[]).map(withTrainingType) } as unknown as CompetenceMatrix
}
export function decodeCompetence(v: unknown): CompetenceView {
  if (!obj(v) || !Array.isArray(v.records) || !Array.isArray(v.requirements) || !Array.isArray(v.evidenceOptions) ||
    !v.records.every(r => obj(r) && isGuid(r.id) && isGuid(r.requirementId) && texts(r, [...recordTexts, 'evidenceLabel', 'assessorName']) && (r.evidence === null || link(r.evidence))) ||
    !v.requirements.every(r => obj(r) && isGuid(r.id) && typeof r.reference === 'string' && typeof r.requirementType === 'string') || !v.evidenceOptions.every(o => link(o) && typeof (o as unknown as { label: unknown }).label === 'string')) throw invalid()
  decodeEligibility(v.evaluation)
  return v as unknown as CompetenceView
}
export function decodeCredentialDetail(v: unknown, id: string): CredentialDetail {
  const row = Array.isArray(v) ? v.find(r => obj(r) && r.id === id) as unknown : null, m = obj(row) ? row.metadata : null, d = obj(m) ? m.declaration : null
  if (!obj(m) || !obj(d) || !texts(d, ['certificateNumber', 'issuer', 'limitations']) || !texts(m, ['issuingCountryNumeric', 'stcwReference'])) throw invalid()
  return { number: d.certificateNumber as string | null, issuer: d.issuer as string | null, limitations: d.limitations as string | null, country: m.issuingCountryNumeric as string | null, stcw: m.stcwReference as string | null }
}
const crew = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/crew`
const window = (from: string, to: string) => `from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`

export function decodeEligibility(v: unknown): EligibilityResult {
  if (!obj(v) || !isGuid(v.assignmentId) || !eligibilityStates.includes(v.state as EligibilityState) || !Array.isArray(v.reasons) || !Array.isArray(v.gaps) ||
    v.authority !== 'ADVISORY_ONLY_NOT_A_DECISION') throw invalid()
  // ELIGIBLE with any blocking reason is contradictory; refuse instead of showing it.
  if (v.state === 'ELIGIBLE' && v.reasons.some(r => obj(r) && r.severity !== 'INFO')) throw invalid()
  return v as unknown as EligibilityResult
}
export function decodeSafeManning(v: unknown): SafeManningView {
  if (!obj(v) || !obj(v.evaluation) || typeof v.canDecide !== 'boolean' || !Array.isArray(v.authorities)) throw invalid()
  const e = v.evaluation
  if (!eligibilityStates.includes(e.state as EligibilityState) || typeof e.hash !== 'string' || !/^[0-9a-f]{64}$/i.test(e.hash) || !Array.isArray(e.members) ||
    !Array.isArray(e.roles) || e.authority !== 'ADVISORY_ONLY_NOT_A_DECISION') throw invalid()
  e.members.forEach(decodeEligibility)
  if (e.state === 'ELIGIBLE' && e.msmdState !== 'CURRENT') throw invalid()
  if (v.members != null && !(Array.isArray(v.members) && v.members.every(m => obj(m) && isGuid(m.assignmentId) && typeof m.presence === 'string' && !('personId' in m) && person(m)))) throw invalid()
  if (v.positions != null && !(Array.isArray(v.positions) && v.positions.every(p => obj(p) && isGuid(p.id) && typeof p.code === 'string' && maybe(p.rank)))) throw invalid()
  if (v.msmd != null && !(obj(v.msmd) && isGuid(v.msmd.id) && Number.isSafeInteger(v.msmd.revision) && texts(v.msmd, ['documentReference', 'issuerReference', 'watchPattern', 'validFrom', 'validUntil']))) throw invalid()
  return v as unknown as SafeManningView
}
export function decodeRegister(v: unknown): CertificateRegister {
  if (!obj(v) || !Array.isArray(v.items) || typeof v.truncated !== 'boolean') throw invalid()
  for (const r of v.items) if (!obj(r) || !isGuid(r.credentialId) || !credentialStatuses.includes(r.status as CredentialStatus) || !person(r) || typeof r.syncState !== 'string' ||
    !texts(r, ['issueDate', 'vesselTypeScope', 'assertionDuty', 'assertionAt']) ||
    r.status === 'VERIFIED_CURRENT' && (r.assertionState !== 'Verified' || r.assertionCurrent !== true)) throw invalid()
  return v as unknown as CertificateRegister
}

const send = <T>(path: string, body: unknown, csrf: string, key: string, signal: AbortSignal) => request<T>(path, signal, {
  method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body),
})

export const crewComplianceApi = {
  register: async (vessel: string, signal: AbortSignal) => decodeRegister(await request<unknown>(`${crew(vessel)}/certificates`, signal)),
  details: async (vessel: string, assignment: string, id: string, signal: AbortSignal) =>
    decodeCredentialDetail(await request<unknown>(`${crew(vessel)}/${encodeURIComponent(assignment)}/certificates`, signal), id),
  verification: (vessel: string, assignment: string, id: string, signal: AbortSignal) =>
    request<VerificationView>(`${crew(vessel)}/${encodeURIComponent(assignment)}/certificates/${encodeURIComponent(id)}/verification`, signal),
  recordAssertion: (vessel: string, assignment: string, id: string, body: AssertionCommand, csrf: string, key: string, signal: AbortSignal) =>
    send<CommandOutcome>(`${crew(vessel)}/${encodeURIComponent(assignment)}/certificates/${encodeURIComponent(id)}/verification`, body, csrf, key, signal),
  matrix: async (vessel: string, signal: AbortSignal) => decodeMatrix(await request<unknown>(`${crew(vessel)}/competence-matrix`, signal)),
  saveRequirement: (vessel: string, body: RequirementCommand, csrf: string, key: string, signal: AbortSignal) =>
    send<CommandOutcome>(`${crew(vessel)}/competence-matrix`, body, csrf, key, signal),
  competence: async (vessel: string, assignment: string, from: string, to: string, signal: AbortSignal) =>
    decodeCompetence(await request<unknown>(`${crew(vessel)}/${encodeURIComponent(assignment)}/competence?${window(from, to)}`, signal)),
  saveRecord: (vessel: string, assignment: string, body: RecordCommand, csrf: string, key: string, signal: AbortSignal) =>
    send<CommandOutcome>(`${crew(vessel)}/${encodeURIComponent(assignment)}/competence`, body, csrf, key, signal),
  signOff: (vessel: string, assignment: string, record: string, body: SignOffCommand, csrf: string, key: string, signal: AbortSignal) =>
    send<CommandOutcome>(`${crew(vessel)}/${encodeURIComponent(assignment)}/competence/${encodeURIComponent(record)}/sign-off`, body, csrf, key, signal),
  evaluate: async (vessel: string, from: string, to: string, signal: AbortSignal) =>
    decodeSafeManning(await request<unknown>(`vessels/${encodeURIComponent(vessel)}/safe-manning/evaluate?${window(from, to)}`, signal)),
  recordDecision: (vessel: string, body: DecisionCommand, csrf: string, key: string, signal: AbortSignal) =>
    send<CommandOutcome>(`vessels/${encodeURIComponent(vessel)}/safe-manning/decisions`, body, csrf, key, signal),
}

// Badge tone: nothing is ever presented as a green "ready"; ELIGIBLE is advisory info.
export const eligibilityTone = (state: string): 'info' | 'warning' | 'danger' =>
  state === 'ELIGIBLE' ? 'info' : state === 'NOT_ELIGIBLE' ? 'danger' : 'warning'
export const credentialTone = (status: string): 'info' | 'warning' | 'danger' =>
  status === 'VERIFIED_CURRENT' ? 'info' : status === 'EXPIRED' || status === 'VERIFICATION_NEGATIVE' ? 'danger' : 'warning'
