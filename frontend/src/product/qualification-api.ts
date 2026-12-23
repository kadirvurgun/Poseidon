import { validCompliancePolicies, type CompliancePolicies } from './compliance-input-contract'
import { validBindings, type LiteralBinding } from './operation-equipment-contract'
import { validCalculation, completeCalculation, type CalculationPolicy } from './tug-capability-contract'
import { ApiError, request, session } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

export const profileInputs = ['vessel.flag', 'vessel.type', 'vessel.gt', 'vessel.buildDate', 'vessel.classSociety', 'vessel.tradingArea', 'cargo.type', 'vessel.mainPropulsionKw', 'vessel.contractForConstructionDate']
export const verifiedProfileInputs = ['vessel.gt', 'vessel.buildDate', 'vessel.mainPropulsionKw', 'vessel.contractForConstructionDate']
export type InputPolicy = { field: string; basis: 'Declared' | 'HumanAttested' | 'ProviderVerified'; maxAgeHours: number | null }
export type ControlPolicy = { ownerRole: string | null; frequency: string | null; evidencePolicy: string | null; verificationPolicy: string | null; maxAgeHours: number | null; requireFile: boolean | null; requireAcknowledgment: boolean | null; acknowledgmentRole: string | null; requiredVerificationMechanism: string | null; verificationMechanismSourceLocator: string | null; sourceLocator: string | null }
// RAD-015 (po-rad-20261210.md): the issuing body's own text vs. secondary, unverified reporting.
export const primaryKinds = ['PRIMARY', 'SECONDARY_UNVERIFIED'] as const
export type PrimarySource = { issuer: string | null; instrument: string | null; sourceLocator: string | null; kind: typeof primaryKinds[number] | null }
export type TransitionEvidence = { sourceLocator: string; note: string }
// Exactly one step forward; a correction always returns to DRAFT. AWAITING is optional after ADOPTED.
export const lifecycleOrder = ['DRAFT', 'IN_REVIEW', 'IN_PRINCIPLE', 'ADOPTED', 'AWAITING', 'FUTURE_EFFECTIVE', 'IN_FORCE', 'SUPERSEDED'] as const
export const nextStates: Record<string, readonly string[]> = { DRAFT: ['IN_REVIEW'], IN_REVIEW: ['IN_PRINCIPLE'], IN_PRINCIPLE: ['ADOPTED'], ADOPTED: ['AWAITING', 'FUTURE_EFFECTIVE'],
  AWAITING: ['FUTURE_EFFECTIVE'], FUTURE_EFFECTIVE: ['IN_FORCE'], IN_FORCE: ['SUPERSEDED'], SUPERSEDED: [] }
// ADOPTED and later operative states need a PRIMARY source with a locator (checked again by the server).
/** QA 13.12.2026: returning an admitted rule (ADOPTED or later) to DRAFT needs transition evidence and a second person. */
export const withdrawsAdmission = (state: string | null | undefined) => !!state && ['ADOPTED', 'AWAITING', 'FUTURE_EFFECTIVE', 'IN_FORCE'].includes(state)
export const needsPrimarySource = (state: string) => ['ADOPTED', 'AWAITING', 'FUTURE_EFFECTIVE', 'IN_FORCE'].includes(state)
export const hasPrimarySource = (content: Pick<Content, 'primarySource'>) => content.primarySource?.kind === 'PRIMARY' && !!content.primarySource.sourceLocator
export type Content = CompliancePolicies & { primarySource?: PrimarySource | null; owningDocuments?: { documentKind: string; authorRole: string | null; verifierRole: string | null; sourceLocator: string | null }[] | null; literalBindings?: LiteralBinding[] | null; tugCalculation?: CalculationPolicy | null; sourceBytesBase64: string | null; publisher: string | null; edition: string | null; ownerId: string | null; ownerRole: string | null; validationReview: string | null; inputs: InputPolicy[] | null; control: ControlPolicy | null; trigger: string | null; impactReview: string | null; supersedingRuleId: string | null; supersedingRuleRevision: number | null }
export type Qualification = { ruleId: string; revision: number; version: number; ruleRevision: number; state: string; content: Content; sourceHash: string; hash: string; priorHash: string | null; policyVersion: string; actorId: string; roleId: string; authorityId: string; authorityHash: string; contract: { sourceLocator: string; type: string; requiredMechanism: string | null } | null; savedAt: string; blockers: string[]; evidence?: TransitionEvidence | null; nextStates?: string[] | null }
export type Page = { hasMore: boolean; items: Qualification[]; actions: string[]; authorities: { action: string; authorityId: string }[]; owners: { actorId: string; roleId: string }[] }
type Obj = Record<string, unknown>
const exact = (v: unknown, keys: string[]): v is Obj => !!v && typeof v === 'object' && !Array.isArray(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const text = (v: unknown) => typeof v === 'string' && v.length > 0 && v.length <= 2000 && v === v.trim() && !Array.from(v).some(c => c.charCodeAt(0) < 32 || c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159)
const positive = (v: unknown): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v > 0
const age = (v: unknown) => v === null || positive(v) && v <= 87600
const hash = (v: unknown) => typeof v === 'string' && /^[A-F0-9]{64}$/.test(v)
const fail = (): never => { throw new ApiError(502, 'invalid_qualification_contract') }
const note = (v: unknown) => typeof v === 'string' && v.length > 0 && v.length <= 2000 && v === v.trim() && !Array.from(v).some(c => c !== '\n' && (c.charCodeAt(0) < 32 || c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159))
/** The evidence body for a transition, or null when either required part is missing or malformed. */
export function transitionEvidence(sourceLocator: string, noteText: string): TransitionEvidence | null {
  const locator = sourceLocator.trim(), body = noteText.trim()
  return text(locator) && note(body) ? { sourceLocator: locator, note: body } : null
}
const validPrimary = (v: unknown) => v === null || exact(v, ['issuer', 'instrument', 'sourceLocator', 'kind']) && [v.issuer, v.instrument, v.sourceLocator].every(x => x === null || text(x)) && (v.kind === null || (primaryKinds as readonly unknown[]).includes(v.kind))
const validEvidence = (v: unknown) => v === null || exact(v, ['sourceLocator', 'note']) && text(v.sourceLocator) && note(v.note)
export const blank = (): Content => ({ sourceBytesBase64: null, publisher: null, edition: null, ownerId: null, ownerRole: null, validationReview: null, inputs: [], control: null, trigger: null, impactReview: null, supersedingRuleId: null, supersedingRuleRevision: null })
export function validContent(v: unknown): v is Content {
  if (!exact(v, [...Object.keys(blank()), ...['tugCalculation', 'literalBindings', 'owningDocuments', 'classPack', 'ismDependency', 'eligibility', 'primarySource'].filter(k => v && typeof v === 'object' && Object.hasOwn(v, k))]) || v.sourceBytesBase64 !== null) return false // bytes are never in a generic read projection
  if (v.owningDocuments != null && (!Array.isArray(v.owningDocuments) || v.owningDocuments.length > 7 || v.owningDocuments.some(p => !exact(p, ['documentKind', 'authorRole', 'verifierRole', 'sourceLocator']) || !['Operation', 'ServiceAuthorization', 'CargoPlan', 'WinchFitment', 'ClassPack', 'Msmd', 'CrewRoleAssessment'].includes(p.documentKind as string) || (p.authorRole !== null && !isGuid(p.authorRole)) || (p.verifierRole !== null && !isGuid(p.verifierRole)) || (p.sourceLocator !== null && !text(p.sourceLocator))) || new Set(v.owningDocuments.map(p => p.documentKind)).size !== v.owningDocuments.length)) return false
  if (v.primarySource !== undefined && !validPrimary(v.primarySource)) return false
  if (!validCompliancePolicies(v)) return false
  if (v.literalBindings != null && !validBindings(v.literalBindings)) return false
  if (v.tugCalculation != null && !validCalculation(v.tugCalculation)) return false
  if (['publisher', 'edition', 'validationReview', 'trigger', 'impactReview'].some(k => v[k] !== null && !text(v[k]))) return false
  if (!(v.ownerId === null && v.ownerRole === null || isGuid(v.ownerId) && isGuid(v.ownerRole)) || !(v.supersedingRuleId === null && v.supersedingRuleRevision === null || isGuid(v.supersedingRuleId) && positive(v.supersedingRuleRevision))) return false
  if (v.inputs !== null && (!Array.isArray(v.inputs) || v.inputs.length > 23 || v.inputs.some(p => !exact(p, ['field', 'basis', 'maxAgeHours']) || !text(p.field) || !['Declared', 'HumanAttested', 'ProviderVerified'].includes(p.basis as string) || !age(p.maxAgeHours)) || new Set(v.inputs.map(p => (p as Obj).field)).size !== v.inputs.length)) return false
  const p = v.control
  return p === null || exact(p, ['ownerRole', 'frequency', 'evidencePolicy', 'verificationPolicy', 'maxAgeHours', 'requireFile', 'requireAcknowledgment', 'sourceLocator', 'acknowledgmentRole', 'requiredVerificationMechanism', 'verificationMechanismSourceLocator']) && (p.ownerRole === null || isGuid(p.ownerRole)) && [p.frequency, p.evidencePolicy, p.verificationPolicy, p.sourceLocator].every(x => x === null || text(x)) && age(p.maxAgeHours) && (p.requireFile === null || typeof p.requireFile === 'boolean') && (p.requireAcknowledgment === null || typeof p.requireAcknowledgment === 'boolean') && (p.acknowledgmentRole === null || isGuid(p.acknowledgmentRole)) && (p.requiredVerificationMechanism === null || text(p.requiredVerificationMechanism)) && (p.verificationMechanismSourceLocator === null || text(p.verificationMechanismSourceLocator))
}
export function decodeQualification(v: unknown, rule: string): Qualification {
  // evidence/nextStates are absent from receipts recorded before RAD-015; both or neither.
  const keys = ['ruleId', 'revision', 'version', 'ruleRevision', 'state', 'content', 'sourceHash', 'hash', 'priorHash', 'policyVersion', 'actorId', 'roleId', 'authorityId', 'authorityHash', 'contract', 'savedAt', 'blockers']
  if (!exact(v, v && typeof v === 'object' && Object.hasOwn(v, 'nextStates') ? [...keys, 'evidence', 'nextStates'] : keys) || v.ruleId !== rule || !positive(v.revision) || !positive(v.ruleRevision) || !positive(v.version) || v.version > 4294967295 || !(lifecycleOrder as readonly unknown[]).includes(v.state) || !validContent(v.content) || !hash(v.hash) || v.priorHash !== null && !hash(v.priorHash) || v.policyVersion !== 'recorded-qualification-v1' || !timestamp(v.savedAt)) return fail()
  if (v.nextStates !== undefined && (!Array.isArray(v.nextStates) || JSON.stringify(v.nextStates) !== JSON.stringify(nextStates[v.state as string])) || v.evidence !== undefined && !validEvidence(v.evidence)) return fail()
  // RAD-015: a record tracked from secondary reporting may sit in IN_REVIEW/IN_PRINCIPLE without the exact source text.
  const tracked = v.state === 'IN_REVIEW' || v.state === 'IN_PRINCIPLE'
  const synthetic = v.state === 'DRAFT' && v.contract === null && v.authorityHash === ''
  if ([v.actorId, v.roleId, v.authorityId].some(id => !isGuid(id) && !(synthetic && id === '00000000-0000-0000-0000-000000000000')) || !(hash(v.sourceHash) || (v.state === 'DRAFT' || tracked) && v.sourceHash === '') || !(hash(v.authorityHash) || synthetic)) return fail()
  if (v.contract !== null && (!exact(v.contract, ['sourceLocator', 'type', 'requiredMechanism']) || !text(v.contract.sourceLocator) || !text(v.contract.type) || v.contract.requiredMechanism !== null && !text(v.contract.requiredMechanism))) return fail()
  const codes = ['CLASS_PACK_POLICY_MISSING', 'ISM_DEPENDENCY_MISSING', 'ELIGIBILITY_POLICY_MISSING', 'OWNING_DOCUMENT_POLICY_MISSING', 'OWNING_LITERAL_BINDING_MISSING','TUG_CALCULATION_POLICY_MISSING', 'EXACT_SOURCE_BYTES_MISSING', 'PUBLISHER_MISSING', 'EDITION_MISSING', 'SOURCE_OWNER_MISSING', 'VALIDATION_REVIEW_MISSING', 'INPUT_POLICY_MISSING', 'CONTROL_POLICY_MISSING']
  if (v.state !== 'DRAFT' && (v.contract === null || v.content.publisher === null || v.content.edition === null || v.content.ownerId === null || v.content.validationReview === null || v.content.inputs === null)) return fail()
  if (v.state !== 'DRAFT' && v.content.control && (!v.content.control.ownerRole || !v.content.control.frequency || !v.content.control.evidencePolicy || !v.content.control.verificationPolicy || !v.content.control.sourceLocator || v.content.control.requireFile === null || v.content.control.requireAcknowledgment === null || v.content.control.requireAcknowledgment && !v.content.control.acknowledgmentRole || v.content.control.requiredVerificationMechanism !== null && v.content.control.verificationMechanismSourceLocator === null)) return fail()
  if (v.state !== 'DRAFT' && (v.content.literalBindings?.some(b => b.ownerValue === null || b.ruleValue === null || b.sourceLocator === null) || v.content.owningDocuments?.some(p => p.authorRole === null || p.verifierRole === null || p.sourceLocator === null))) return fail()
  if (v.state !== 'DRAFT' && v.content.tugCalculation && !completeCalculation(v.content.tugCalculation)) return fail()
  if (!Array.isArray(v.blockers) || v.blockers.some(x => !codes.includes(x)) || v.state !== 'DRAFT' && v.blockers.some(x => !(tracked && x === 'EXACT_SOURCE_BYTES_MISSING'))) return fail()
  return v as Qualification
}
export async function load(rule: string, vessel: string, signal: AbortSignal, before?: number): Promise<Page> {
  const v = await request<unknown>(`regulatory-source-governance/${rule}${vessel ? `?vesselId=${vessel}` : ''}${before ? `${vessel ? '&' : '?'}before=${before}` : ''}`, signal)
  if (!exact(v, ['items', 'hasMore', 'actions', 'authorities', 'owners']) || typeof v.hasMore !== 'boolean' || !Array.isArray(v.items) || v.items.length > 100 || !Array.isArray(v.actions) || v.actions.some(a => !['draft', 'review', 'qualify', 'attest'].includes(a)) || !Array.isArray(v.authorities) || v.authorities.length > 4 || v.authorities.some(g => !exact(g, ['action', 'authorityId']) || !(v.actions as unknown[]).includes(g.action) || !isGuid(g.authorityId)) || !Array.isArray(v.owners) || v.owners.length > 100 || v.owners.some(o => !exact(o, ['actorId', 'roleId']) || !isGuid(o.actorId) || !isGuid(o.roleId))) return fail()
  return { ...v, items: v.items.map(x => decodeQualification(x, rule)) } as Page
}
// Compare actual instants at the API's seven-fraction precision. A legitimate
// server offset/zero spelling change is not a different captured attestation.
function sameInstant(left: unknown, right: unknown): boolean {
  const ticks = (value: unknown): bigint | null => {
    if (typeof value !== 'string' || !timestamp(value)) return null
    const parts = /^(.*T\d{2}:\d{2}:\d{2})(?:\.(\d{1,7}))?(Z|[+-]\d{2}:\d{2})$/.exec(value)
    if (!parts) return null
    const milliseconds = Date.parse(parts[1] + parts[3])
    return Number.isSafeInteger(milliseconds) ? BigInt(milliseconds) * 10000n + BigInt((parts[2] ?? '').padEnd(7, '0')) : null
  }
  const first = ticks(left), second = ticks(right)
  return first !== null && second !== null && first === second
}
// Recovery identity is read from the actual current session, never a retained
// CSRF prop, source owner declaration or reviewer label. No persistent cache.
export type QualificationSession = Readonly<{ owner: string; csrf: string }>
export async function loadSession(signal: AbortSignal): Promise<QualificationSession> {
  const value: unknown = await session(signal)
  if (!value || typeof value !== 'object' || Array.isArray(value)) return fail()
  const user = value as Obj
  if (user.authenticated !== true) throw new ApiError(401, 'authentication_required')
  if (user.canRead !== true || user.setupRequired !== false) throw new ApiError(403, 'permission_denied')
  if (!isGuid(user.actorId) || !isGuid(user.tenantId) || typeof user.csrfToken !== 'string' ||
      user.csrfToken.length < 16 || user.csrfToken.length > 2048 ||
      Array.from(user.csrfToken).some(character => character.charCodeAt(0) < 32 || character.charCodeAt(0) === 127)) return fail()
  return Object.freeze({ owner: `${user.tenantId.toLowerCase()}/${user.actorId.toLowerCase()}`, csrf: user.csrfToken })
}
export async function send(rule: string, attempt: { body: string; key: string; action: 'events' | 'fact-attestations' }, csrf: string, signal: AbortSignal) {
  const v = await request<unknown>(`regulatory-source-governance/${rule}/${attempt.action}`, signal, { method: 'POST', body: attempt.body, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': attempt.key } })
  let sent: Obj
  try { sent = JSON.parse(attempt.body) as Obj } catch { return fail() }
  if (!sent || typeof sent !== 'object' || Array.isArray(sent)) return fail()
  if (attempt.action === 'events') {
    const result = decodeQualification(v, rule)
    if (result.ruleRevision !== sent.ruleRevision || result.authorityId !== sent.authorityId || result.state !== sent.state) return fail()
    return result
  }
  if (!exact(v, ['id', 'ruleId', 'qualificationRevision', 'vesselId', 'profileRevision', 'fields', 'hash', 'savedAt', 'validUntil']) || v.ruleId !== rule || !isGuid(v.id) || !isGuid(v.vesselId) || !positive(v.qualificationRevision) || !positive(v.profileRevision) || !Array.isArray(v.fields) || v.fields.some(f => !profileInputs.includes(f)) || !hash(v.hash) || !timestamp(v.savedAt) || !timestamp(v.validUntil)) return fail()
  if (v.vesselId !== sent.vesselId || v.profileRevision !== sent.profileRevision || v.qualificationRevision !== sent.qualificationRevision ||
      JSON.stringify(v.fields) !== JSON.stringify(sent.fields) || !sameInstant(v.validUntil, sent.validUntil)) return fail()
  return v
}
export async function current(id: string, signal: AbortSignal): Promise<{ current: boolean; causes: string[] }> {
  const v = await request<unknown>(`applicability/evaluations/${id}/current`, signal)
  const causes = ['OWNING_INPUT_CHANGED', 'CIRCULAR_INPUT_LINEAGE','EVALUATION_UNAVAILABLE', 'QUALIFICATION_LINEAGE_UNAVAILABLE', 'PROFILE_CHANGED', 'VESSEL_CHANGED', 'RULE_CHANGED', 'QUALIFICATION_CHANGED', 'SOURCE_REVIEW_REQUIRED', 'SOURCE_NOT_CURRENT', 'ATTESTATION_EXPIRED', 'ATTESTATION_AUTHORITY_CHANGED', 'INPUT_STALE', 'CONSTRUCTION_RECORD_CHANGED', 'ATTESTATION_WAITS_FOR_SECOND_PERSON']
  if (!exact(v, ['id', 'current', 'causes']) || v.id !== id || typeof v.current !== 'boolean' || !Array.isArray(v.causes) || v.causes.some(c => !causes.includes(c)) || v.current !== (v.causes.length === 0)) return fail()
  return v as { current: boolean; causes: string[] }
}
