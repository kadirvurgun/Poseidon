import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { calendar, timestamp } from './date-validation'
import { crewPath } from './crew-api'

// RAD-004: the six assignment factors of one assignment. ELIGIBLE is advisory and never the assignment decision.
export const suitabilityFactors = ['STCW_COMPETENCY', 'MEDICAL_FITNESS', 'VESSEL_TYPE', 'MANDATORY_TRAINING', 'REST_HOURS', 'POSITION_COMPETENCE'] as const
export type SuitabilityFactorCode = typeof suitabilityFactors[number]
export const suitabilityStates = ['PASS', 'FAIL', 'MISSING', 'UNKNOWN'] as const
export type SuitabilityState = typeof suitabilityStates[number]
export const suitabilityResults = ['ELIGIBLE', 'NOT_ELIGIBLE', 'REVIEW_REQUIRED'] as const
export type SuitabilityResult = typeof suitabilityResults[number]
export type SuitabilitySource = { requirementId: string; requirementType: string; state: SuitabilityState; reason: string; recordId: string | null; recordKind: 'CREDENTIAL' | 'COMPETENCE_RECORD' | null }
export type SuitabilityFactor = { code: SuitabilityFactorCode; state: SuitabilityState; reasons: string[]; sources: SuitabilitySource[]; asOf: string }
export type CrewSuitability = {
  vesselId: string; assignmentId: string; positionId: string | null; vesselTypeCode: string | null; window: { from: string; to: string } | null
  result: SuitabilityResult; factors: SuitabilityFactor[]; reasons: string[]; evaluatedAt: string; decisionRequired: true; authority: typeof suitabilityAuthority
  qualifications: string[]
  // How this deployment's completion gate acts on a result that is not ELIGIBLE: ADVISORY saves and audits, ENFORCED refuses.
  enforcement: SuitabilityEnforcement
}
export const suitabilityAuthority = 'ELIGIBILITY_IS_NOT_THE_ASSIGNMENT_DECISION'
export const suitabilityEnforcements = ['ENFORCED', 'ADVISORY'] as const
export type SuitabilityEnforcement = typeof suitabilityEnforcements[number]
// The server's qualifications always include these; a view without them is not the advisory contract.
const requiredQualifications = ['ADVISORY_ONLY', 'UNKNOWN_NEVER_POSITIVE']

const obj = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const code = (v: unknown) => typeof v === 'string' && /^[A-Z][A-Z0-9_]{0,95}$/.test(v)
const codes = (v: unknown) => Array.isArray(v) && v.every(code)
const has = <T extends string>(list: readonly T[], v: unknown): v is T => typeof v === 'string' && (list as readonly string[]).includes(v)
const invalid = () => new ApiError(502, 'invalid_contract')

function source(v: unknown): v is SuitabilitySource {
  return obj(v) && isGuid(v.requirementId) && code(v.requirementType) && has(suitabilityStates, v.state) && code(v.reason) &&
    (v.recordId === null || isGuid(v.recordId)) && (v.recordKind === null || v.recordKind === 'CREDENTIAL' || v.recordKind === 'COMPETENCE_RECORD') &&
    (v.recordId === null) === (v.recordKind === null)
}

export function decodeSuitability(v: unknown, vessel: string, assignment: string): CrewSuitability {
  if (!obj(v) || v.vesselId !== vessel || v.assignmentId !== assignment || !(v.positionId === null || isGuid(v.positionId)) ||
    // Catalog type codes are at most 40 characters (MD-02).
    !(v.vesselTypeCode === null || typeof v.vesselTypeCode === 'string' && v.vesselTypeCode.trim().length > 0 && v.vesselTypeCode.length <= 40) ||
    !has(suitabilityResults, v.result) || !codes(v.reasons) || !timestamp(v.evaluatedAt) || v.decisionRequired !== true ||
    v.authority !== suitabilityAuthority || !codes(v.qualifications) || (v.qualifications as unknown[]).length > 16 ||
    !requiredQualifications.every(q => (v.qualifications as string[]).includes(q)) || !has(suitabilityEnforcements, v.enforcement) ||
    !(v.window === null || obj(v.window) && calendar(v.window.from) && calendar(v.window.to)) || !Array.isArray(v.factors) ||
    v.factors.length !== suitabilityFactors.length) throw invalid()
  const factors = v.factors as unknown[]
  if (factors.some((f, i) => !obj(f) || f.code !== suitabilityFactors[i] || !has(suitabilityStates, f.state) || !codes(f.reasons) ||
    !timestamp(f.asOf) || !Array.isArray(f.sources) || !f.sources.every(source))) throw invalid()
  const states = (factors as SuitabilityFactor[]).map(f => f.state)
  // UNKNOWN is never shown as a positive result: an ELIGIBLE answer with any factor that is not PASS is not accepted.
  if (v.result === 'ELIGIBLE' && states.some(s => s !== 'PASS')) throw invalid()
  if (v.result === 'NOT_ELIGIBLE' && !states.includes('FAIL') || v.result === 'REVIEW_REQUIRED' && (states.includes('FAIL') || states.every(s => s === 'PASS') && (v.reasons as string[]).length === 0)) throw invalid()
  return v as unknown as CrewSuitability
}

export const suitability = async (vessel: string, assignment: string, signal: AbortSignal): Promise<CrewSuitability> =>
  decodeSuitability(await request<unknown>(`${crewPath(vessel)}/${encodeURIComponent(assignment)}/suitability`, signal), vessel, assignment)
