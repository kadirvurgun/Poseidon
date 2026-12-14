import { ApiError, request } from './api'

// RAD-012 emission regulation applicability (/api/v1/emission-applicability). Read-only. Regimes are DRAFT candidate rules on the shared
// applicability engine unless the tenant's own rule is IN_FORCE through RAD-015; an UNKNOWN outcome is never shown as "does not apply"
// and nothing here is ever a green "ready". No emission quantity or cost is part of this contract.
export const emissionRegimes = ['FUELEU_MARITIME', 'EU_ETS', 'EU_MRV', 'IMO_DCS', 'IMO_CII'] as const
export const emissionOutcomes = ['APPLIES', 'DOES_NOT_APPLY', 'UNKNOWN'] as const
export const emissionStatuses = ['CANDIDATE', 'IN_FORCE'] as const
export type EmissionRegime = typeof emissionRegimes[number]
export type EmissionOutcome = typeof emissionOutcomes[number]
export type EmissionStatus = typeof emissionStatuses[number]
export type EmissionCriterion = Readonly<{ field: string; operator: string; value: unknown; verification: string }>
export type EmissionRegimeInfo = Readonly<{ code: EmissionRegime; ruleId: string; ruleVersion: number; titleTr: string; titleEn: string; status: EmissionStatus; lifecycle: string
  sourceId: string; sourceLocator: string; sourceVerificationStatus: string; exampleOnly: boolean; criteria: readonly EmissionCriterion[] }>
export type EmissionVessel = Readonly<{ id: string; code: string; name: string; kind: 'SHIP' | 'TUG'; status: string }>
export type EmissionRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string; kind: 'SHIP' | 'TUG'; vesselStatus: string
  regime: EmissionRegime; outcome: EmissionOutcome; status: EmissionStatus; reviewRequired: boolean; mandatoryControl: boolean
  unknownInputs: readonly string[]; unverifiedInputs: readonly string[]; blockers: readonly string[] }>
export type EmissionFleet = Readonly<{ asOf: string; regimes: readonly EmissionRegimeInfo[]; vessels: readonly EmissionVessel[]; items: readonly EmissionRow[]; offset: number; limit: number; hasMore: boolean }>
export type ReasonNode = Readonly<{ path: string; truth: 'Unknown' | 'False' | 'True'; reason: string; field: string | null; operator: string | null; children: readonly ReasonNode[]; reviewRequired: boolean }>
export type EmissionResult = Readonly<{ regime: EmissionRegime; ruleId: string; ruleVersion: number; outcome: EmissionOutcome; status: EmissionStatus; lifecycle: string
  reviewRequired: boolean; mandatoryControl: boolean; unknownInputs: readonly string[]; unverifiedInputs: readonly string[]; blockers: readonly string[]; reason: ReasonNode
  criteria: readonly EmissionCriterion[]; sourceId: string; sourceLocator: string; sourceVerificationStatus: string; exampleOnly: boolean }>
export type EmissionInput = Readonly<{ field: string; knowledge: string; value: unknown; provenance: string }>
export type EmissionVesselDetail = Readonly<{ asOf: string; vessel: EmissionVessel; profileRevision: number | null; inputs: readonly EmissionInput[]; regimes: readonly EmissionRegimeInfo[]; results: readonly EmissionResult[] }>

const bad = () => new ApiError(502, 'invalid_contract')
const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const str = (v: unknown): string => { if (typeof v !== 'string') throw bad(); return v }
const bool = (v: unknown): boolean => { if (typeof v !== 'boolean') throw bad(); return v }
const strings = (v: unknown): string[] => { if (!Array.isArray(v)) throw bad(); return v.map(str) }
const oneOf = <T extends string>(v: unknown, set: readonly T[]): T => { if (typeof v !== 'string' || !(set as readonly string[]).includes(v)) throw bad(); return v as T }
const kindOf = (v: unknown) => oneOf(v, ['SHIP', 'TUG'] as const)
const list = <T>(v: unknown, decode: (x: unknown) => T): T[] => { if (!Array.isArray(v)) throw bad(); return v.map(decode) }

const criterion = (v: unknown): EmissionCriterion => { if (!isObject(v)) throw bad(); return { field: str(v.field), operator: str(v.operator), value: v.value ?? null, verification: str(v.verification) } }
function regimeInfo(v: unknown): EmissionRegimeInfo {
  if (!isObject(v) || typeof v.ruleVersion !== 'number') throw bad()
  return { code: oneOf(v.code, emissionRegimes), ruleId: str(v.ruleId), ruleVersion: v.ruleVersion, titleTr: str(v.titleTr), titleEn: str(v.titleEn), status: oneOf(v.status, emissionStatuses),
    lifecycle: str(v.lifecycle), sourceId: str(v.sourceId), sourceLocator: str(v.sourceLocator), sourceVerificationStatus: str(v.sourceVerificationStatus), exampleOnly: bool(v.exampleOnly),
    criteria: list(v.criteria, criterion) }
}
const vessel = (v: unknown): EmissionVessel => { if (!isObject(v)) throw bad(); return { id: str(v.id).toLowerCase(), code: str(v.code), name: str(v.name), kind: kindOf(v.kind), status: str(v.status) } }
// The status and the mandatory flag are decoded together: a candidate that claims a mandatory control is a broken contract.
function consistent<T extends { status: EmissionStatus; mandatoryControl: boolean; outcome: EmissionOutcome }>(row: T): T {
  if (row.mandatoryControl && (row.status !== 'IN_FORCE' || row.outcome !== 'APPLIES')) throw bad()
  return row
}
function row(v: unknown): EmissionRow {
  if (!isObject(v)) throw bad()
  const vesselId = str(v.vesselId).toLowerCase(), regime = oneOf(v.regime, emissionRegimes)
  return consistent({ id: `${vesselId}:${regime}`, vesselId, vesselCode: str(v.vesselCode), vesselName: str(v.vesselName), kind: kindOf(v.kind), vesselStatus: str(v.vesselStatus),
    regime, outcome: oneOf(v.outcome, emissionOutcomes), status: oneOf(v.status, emissionStatuses), reviewRequired: bool(v.reviewRequired), mandatoryControl: bool(v.mandatoryControl),
    unknownInputs: strings(v.unknownInputs), unverifiedInputs: strings(v.unverifiedInputs), blockers: strings(v.blockers) })
}
function reason(v: unknown, depth = 0): ReasonNode {
  if (!isObject(v) || depth > 12) throw bad()
  // RuleTruth is serialized as its number: 0 Unknown, 1 False, 2 True.
  if (v.truth !== 0 && v.truth !== 1 && v.truth !== 2) throw bad()
  return { path: str(v.path), truth: (['Unknown', 'False', 'True'] as const)[v.truth], reason: str(v.reason), field: v.field == null ? null : str(v.field),
    operator: v.operator == null ? null : str(v.operator), children: list(v.children, c => reason(c, depth + 1)), reviewRequired: bool(v.reviewRequired) }
}
function result(v: unknown): EmissionResult {
  if (!isObject(v) || typeof v.ruleVersion !== 'number') throw bad()
  return consistent({ regime: oneOf(v.regime, emissionRegimes), ruleId: str(v.ruleId), ruleVersion: v.ruleVersion, outcome: oneOf(v.outcome, emissionOutcomes), status: oneOf(v.status, emissionStatuses),
    lifecycle: str(v.lifecycle), reviewRequired: bool(v.reviewRequired), mandatoryControl: bool(v.mandatoryControl), unknownInputs: strings(v.unknownInputs),
    unverifiedInputs: strings(v.unverifiedInputs), blockers: strings(v.blockers), reason: reason(v.reason), criteria: list(v.criteria, criterion), sourceId: str(v.sourceId),
    sourceLocator: str(v.sourceLocator), sourceVerificationStatus: str(v.sourceVerificationStatus), exampleOnly: bool(v.exampleOnly) })
}
export function decodeEmissionFleet(v: unknown): EmissionFleet {
  if (!isObject(v) || typeof v.offset !== 'number' || typeof v.limit !== 'number' || v.computed !== false) throw bad()
  return { asOf: str(v.asOf), regimes: list(v.regimes, regimeInfo), vessels: list(v.vessels, vessel), items: list(v.items, row), offset: v.offset, limit: v.limit, hasMore: bool(v.hasMore) }
}
export function decodeEmissionVessel(v: unknown): EmissionVesselDetail {
  if (!isObject(v) || v.computed !== false || !(v.profileRevision === null || typeof v.profileRevision === 'number')) throw bad()
  const inputs = list(v.inputs, i => { if (!isObject(i)) throw bad(); return { field: str(i.field), knowledge: str(i.knowledge), value: i.value ?? null, provenance: str(i.provenance) } })
  return { asOf: str(v.asOf), vessel: vessel(v.vessel), profileRevision: v.profileRevision as number | null, inputs, regimes: list(v.regimes, regimeInfo), results: list(v.results, result) }
}

// At most eight server pages (200 vessels) are read for the fleet grid; past it the vessel kind filter narrows the read.
export async function readEmissionFleet(signal: AbortSignal, kind: 'SHIP' | 'TUG' | null = null): Promise<EmissionFleet & { truncated: boolean }> {
  const items: EmissionRow[] = [], vessels: EmissionVessel[] = []
  let page: EmissionFleet | null = null, pages = 0
  do {
    const params = new URLSearchParams(); if (kind) params.set('kind', kind); if (page) params.set('offset', String(page.offset + page.limit))
    page = decodeEmissionFleet(await request<unknown>(`emission-applicability${params.size ? '?' + params.toString() : ''}`, signal))
    items.push(...page.items); vessels.push(...page.vessels); pages++
  } while (page.hasMore && pages < 8)
  return { ...page, offset: 0, items, vessels, truncated: page.hasMore }
}
export const readEmissionVessel = async (id: string, signal: AbortSignal) => decodeEmissionVessel(await request<unknown>(`emission-applicability/vessels/${encodeURIComponent(id)}`, signal))
