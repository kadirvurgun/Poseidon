import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'

// PTW client contract (50.01 Rev3 paragraphs 468-668, N19-N39). Closed wire decoding: a state, stage, authorization or check state outside
// the closed lists is a contract failure and is never shown, and a VALID authorization on anything but an ACTIVE permit is refused.
type S = components['schemas']
export type Permit = S['PermitDto']
export type PermitContent = S['PermitContent']
export type PermitHazard = S['PermitHazard']
export type PermitControl = S['PermitControl']
export type PermitPage = S['PermitPageDto']
export type PermitListItem = S['PermitListItemDto']
export type PermitOptions = S['PermitOptionsDto']
export type PermitCheck = S['PermitCheck']
export type PermitHandback = S['PermitHandback']
export type PermitGasReading = S['PermitGasReadingDto']
export type PermitIsolation = S['PermitIsolationDto']
export type PermitSimops = S['PermitSimopsDto']
export type PermitSimopsConflict = S['PermitSimopsConflictDto']
export type SimopsReview = S['SimopsReviewDto']
export type SimopsReviewContent = S['SimopsReviewContent']
export type PermitEquipment = S['PermitEquipmentDto']

export const permitStates = ['DRAFT', 'SUBMITTED', 'RETURNED', 'REJECTED', 'ISSUED', 'ACTIVE', 'SUSPENDED', 'HANDBACK_PENDING', 'CLOSED', 'CANCELLED'] as const
export const permitStages = ['APPLICATION', 'HAZARDS', 'ISOLATION', 'GAS', 'APPROVAL', 'ISSUED', 'ACTIVE', 'SUSPENDED', 'HANDBACK', 'CLOSED', 'ENDED'] as const
export const permitAuthorizations = ['UNCONFIRMED', 'VALID', 'REVIEW_REQUIRED', 'SUSPENDED', 'EXPIRED', 'CLOSED'] as const
export const permitSteps = ['SUBMIT', 'RETURN', 'REJECT', 'APPROVE', 'ACTIVATE', 'SUSPEND', 'RESUME', 'HANDBACK', 'CLOSE', 'CANCEL'] as const
export const reasonSteps: readonly string[] = ['RETURN', 'REJECT', 'APPROVE', 'SUSPEND', 'RESUME', 'CLOSE', 'CANCEL']
export const checkStates = ['OK', 'MISSING', 'UNKNOWN', 'BLOCKED'] as const
export const answers = ['YES', 'NO', 'UNKNOWN'] as const
export const teamRoles = ['PERFORMER', 'SUPERVISOR', 'STANDBY'] as const
export const isolationStates = ['PLANNED', 'APPLIED', 'VERIFIED', 'REMOVED'] as const
// SIMOPS (B-03): why another permit of the vessel is listed with this one. A different place is no proof of separation.
// SAME_EQUIPMENT_REF / SAME_ISOLATION_ASSET are exact equipment register references (UAT4, N21): a stronger reason, still no verdict.
export const simopsMatches = ['SAME_EQUIPMENT_REF', 'SAME_ISOLATION_ASSET', 'SAME_LOCATION', 'SAME_EQUIPMENT', 'SAME_ISOLATION_POINT', 'LOCATION_UNKNOWN', 'SAME_VESSEL_WINDOW'] as const
export const exactSimopsMatches: readonly string[] = ['SAME_EQUIPMENT_REF', 'SAME_ISOLATION_ASSET']
// SIMOPS review record (UAT4, 50.01 Rev3 paragraphs 176-177, 831-838): lifecycle, current use and the commands a reader may send.
export const simopsReviewStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'APPROVED', 'REJECTED', 'WITHDRAWN'] as const
export const simopsReviewUses = ['NOT_APPROVED', 'CURRENT', 'REVIEW_REQUIRED', 'WITHDRAWN'] as const
export const simopsReviewActions = ['CREATE', 'EDIT', 'SUBMIT', 'APPROVE', 'RETURN', 'REJECT', 'REVISE', 'WITHDRAW'] as const
export const simopsDecisions = ['APPROVE', 'RETURN', 'REJECT'] as const
export const gasResults = ['WITHIN', 'OUTSIDE', 'INCOMPLETE', 'NO_LIMITS', 'CALIBRATION_EXPIRED', 'CALIBRATION_UNKNOWN'] as const
export type PermitStep = typeof permitSteps[number]

// The seven PTW screens and the part of the permit each one works on.
export const permitScreens = ['ptw-center', 'ptw-application', 'ptw-hazard-controls', 'ptw-isolation', 'ptw-gas-check', 'ptw-approval', 'ptw-closeout'] as const
export type PermitScreen = typeof permitScreens[number]

const object = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v)
const one = (v: unknown, values: readonly string[]) => typeof v === 'string' && values.includes(v)
const fail = (): never => { throw new ApiError(502, 'invalid_permit_contract') }
const matches = (v: unknown) => Array.isArray(v) && v.length > 0 && v.every(m => one(m, simopsMatches))
const review = (r: unknown) => object(r) && isGuid(r.id) && isGuid(r.permitId) && one(r.state, simopsReviewStates) && one(r.use, simopsReviewUses) && object(r.content) &&
  Array.isArray((r.content as Record<string, unknown>).measures) && typeof r.contentHash === 'string' && typeof r.membershipFrozen === 'boolean' && Array.isArray(r.participants) &&
  r.participants.every(p => object(p) && isGuid(p.permitId) && matches(p.matches)) && Array.isArray(r.actions) && r.actions.every(a => one(a, simopsReviewActions)) &&
  Array.isArray(r.events) && r.events.every(e => object(e) && one(e.action, simopsReviewActions) && one(e.state, simopsReviewStates)) && Array.isArray(r.missing) &&
  (r.decision === null || one(r.decision, simopsDecisions)) &&
  // A current use belongs to an approved review only; a decision action belongs to a review in review only.
  (r.use !== 'CURRENT' || r.state === 'APPROVED') && (!r.actions.some(a => one(a, simopsDecisions)) || r.state === 'IN_REVIEW')
const simops = (v: unknown) => object(v) && Array.isArray(v.conflicts) && typeof v.hash === 'string' && typeof v.reviewed === 'boolean' && typeof v.stale === 'boolean' &&
  typeof v.canCreate === 'boolean' && v.conflicts.every(c => object(c) && isGuid(c.permitId) && typeof c.permitNo === 'string' && one(c.state, permitStates) && matches(c.matches)) &&
  (v.review === null || review(v.review)) && Array.isArray(v.history) && v.history.every(review)
const checks = (v: unknown) => Array.isArray(v) && v.every(c => object(c) && typeof c.key === 'string' && one(c.state, checkStates) && Array.isArray(c.reasons) && c.reasons.every(r => typeof r === 'string'))

export function decodePermit(v: unknown, vessel: string, id?: string): Permit {
  if (!object(v) || !isGuid(v.id) || String(v.vesselId).toLowerCase() !== vessel.toLowerCase() || id && String(v.id).toLowerCase() !== id.toLowerCase() || !one(v.state, permitStates) ||
    !one(v.stage, permitStages) || !one(v.authorization, permitAuthorizations) || !checks(v.gate) || !Array.isArray(v.actions) || !v.actions.every(a => one(a, permitSteps)) ||
    !object(v.content) || !Array.isArray(v.isolations) || !Array.isArray(v.gasReadings) || !Array.isArray(v.events) || typeof v.hash !== 'string' || !simops(v.simops)) fail()
  const p = v as unknown as Permit
  // Historic ACTIVE is never current: VALID belongs to an ACTIVE permit only, and an open gate row never sits behind an approval button.
  if (p.authorization === 'VALID' && p.state !== 'ACTIVE') fail()
  if (p.isolations.some(i => !one(i.state, isolationStates)) || p.gasReadings.some(g => !one(g.result, gasResults) || !one(g.resultWhenRecorded, gasResults))) fail()
  if (p.actions.includes('APPROVE') && p.state !== 'SUBMITTED') fail()
  // A reviewed SIMOPS set is never reported for an empty overlap list or without an approved review of exactly that set; a live review is never WITHDRAWN.
  if (p.simops.reviewed && (p.simops.conflicts.length === 0 || p.simops.review?.use !== 'CURRENT')) fail()
  if (p.simops.review?.state === 'WITHDRAWN' || p.simops.review && p.simops.canCreate) fail()
  return p
}
export function decodePermitPage(v: unknown): PermitPage {
  if (!object(v) || !Array.isArray(v.items) || !Array.isArray(v.vessels) || !Array.isArray(v.workTypes) || typeof v.hasMore !== 'boolean') fail()
  const p = v as unknown as PermitPage
  if (p.items.some(i => !isGuid(i.id) || !one(i.state, permitStates) || !one(i.stage, permitStages) || !one(i.authorization, permitAuthorizations) || i.authorization === 'VALID' && i.state !== 'ACTIVE' ||
    typeof i.simopsConflicts !== 'number' || !one(i.simopsState, checkStates))) fail()
  return p
}

const base = (vessel: string, suffix = '') => {
  if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context')
  return `hse/permits${suffix}?vesselId=${vessel}`
}
export type PermitFilter = { vesselId?: string | null; workType?: string | null; stage?: string | null; offset?: number }
export const permitApi = {
  list: async (filter: PermitFilter, signal: AbortSignal) => {
    const q = new URLSearchParams()
    if (filter.vesselId && isGuid(filter.vesselId)) q.set('vesselId', filter.vesselId)
    if (filter.workType) q.set('workType', filter.workType)
    if (filter.stage && (permitStages as readonly string[]).includes(filter.stage)) q.set('stage', filter.stage)
    if (filter.offset && filter.offset > 0) q.set('offset', String(Math.trunc(filter.offset)))
    const s = q.toString()
    return decodePermitPage(await request<unknown>(`hse/permits${s ? `?${s}` : ''}`, signal))
  },
  options: (vessel: string, signal: AbortSignal) => request<PermitOptions>(base(vessel, '/options'), signal),
  read: async (vessel: string, id: string, signal: AbortSignal) => {
    if (!isGuid(id)) throw new ApiError(400, 'invalid_context')
    return decodePermit(await request<unknown>(base(vessel, '/' + id), signal), vessel, id)
  },
}
export const permitPath = base
// SIMOPS review commands live on their own resource (/api/v1/hse/simops-reviews) and answer with the subject permit.
export const simopsPath = (vessel: string, suffix = '') => {
  if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context')
  return `hse/simops-reviews${suffix}?vesselId=${vessel}`
}
export const emptySimopsReview = (): SimopsReviewContent => ({ coordinator: null, communication: null, controls: null, measures: [] })

export const emptyPermit = (): PermitContent => ({ workType: null, title: null, location: null, equipment: null, workScope: null, plannedFrom: null, plannedTo: null,
  riskAssessmentId: null, team: [], isolationRequired: null, gasTestRequired: null, hazards: [], equipmentIds: null })
export const emptyHazard = (): PermitHazard => ({ id: crypto.randomUUID(), description: '', sourceHazardId: null, controls: [] })
export const emptyControl = (): PermitControl => ({ id: crypto.randomUUID(), description: '', required: true, confirmation: null })

// Hazards and controls of a risk assessment, taken over with their source; every control starts unconfirmed (UNKNOWN is never "in place").
export function hazardsFromRisk(risk: PermitOptions['riskAssessments'][number]): PermitHazard[] {
  return risk.hazards.map(h => ({ id: crypto.randomUUID(), description: h.description, sourceHazardId: h.id,
    controls: h.controls.map(c => ({ id: crypto.randomUUID(), description: c.description, required: c.required, confirmation: null })) }))
}

// Client mirror of the server field rules, so a field names its own problem before anything is sent (the server decides).
export function permitFieldErrors(c: PermitContent): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  const add = (field: string, code: string) => { (errors[field] ??= []).push(code) }
  if (c.plannedFrom && c.plannedTo && Date.parse(c.plannedTo) <= Date.parse(c.plannedFrom)) add('planned_to', 'window_order')
  for (const [field, value] of [['title', c.title], ['location', c.location], ['equipment', c.equipment]] as const) if (value !== null && value.length > 200) add(field, 'too_long')
  c.hazards.forEach((h, i) => { if (h.description.trim() === '') add(`hazards.${i}`, 'required'); h.controls.forEach((x, j) => { if (x.description.trim() === '') add(`hazards.${i}.controls.${j}`, 'required') }) })
  return errors
}

// Decimal input: digits with an optional dot and at most two decimals; an empty field is "not measured", never zero.
export const parseReading = (value: string): number | null | 'invalid' => {
  const v = value.trim().replace(',', '.')
  if (v === '') return null
  return /^\d{1,6}(\.\d{1,2})?$/.test(v) ? Number(v) : 'invalid'
}
