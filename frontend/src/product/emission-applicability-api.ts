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
  sourceId: string; sourceLocator: string; sourceVerificationStatus: string; exampleOnly: boolean; criteria: readonly EmissionCriterion[]; blockers: readonly string[] }>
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
// Closed contract: every object carries exactly its keys; an extra key (e.g. a computed co2Tonnes) is a broken contract.
function closed(v: unknown, keys: readonly string[]): Record<string, unknown> {
  if (!isObject(v)) throw bad()
  const own = Object.keys(v)
  if (own.length !== keys.length || own.some(k => !keys.includes(k))) throw bad()
  return v
}
const str = (v: unknown): string => { if (typeof v !== 'string') throw bad(); return v }
const bool = (v: unknown): boolean => { if (typeof v !== 'boolean') throw bad(); return v }
const integer = (v: unknown, min = 0): number => { if (typeof v !== 'number' || !Number.isSafeInteger(v) || v < min) throw bad(); return v }
const strings = (v: unknown): string[] => { if (!Array.isArray(v)) throw bad(); return v.map(str) }
const oneOf = <T extends string>(v: unknown, set: readonly T[]): T => { if (typeof v !== 'string' || !(set as readonly string[]).includes(v)) throw bad(); return v as T }
const kindOf = (v: unknown) => oneOf(v, ['SHIP', 'TUG'] as const)
const list = <T>(v: unknown, decode: (x: unknown) => T): T[] => { if (!Array.isArray(v)) throw bad(); return v.map(decode) }

const criterion = (value: unknown): EmissionCriterion => {
  const v = closed(value, ['field', 'operator', 'value', 'verification'])
  return { field: str(v.field), operator: str(v.operator), value: v.value ?? null, verification: str(v.verification) }
}
function regimeInfo(value: unknown): EmissionRegimeInfo {
  const v = closed(value, ['code', 'ruleId', 'ruleVersion', 'titleTr', 'titleEn', 'status', 'lifecycle', 'sourceId', 'sourceLocator', 'sourceVerificationStatus', 'exampleOnly', 'criteria', 'blockers'])
  const status = oneOf(v.status, emissionStatuses), blockers = strings(v.blockers)
  // A candidate always names why it is not in force; an in-force regime never carries the source conflict.
  if (status === 'CANDIDATE' ? !blockers.includes('CANDIDATE_NOT_IN_FORCE') : blockers.includes('CANDIDATE_NOT_IN_FORCE') || blockers.includes('SOURCE_CONFLICT')) throw bad()
  return { code: oneOf(v.code, emissionRegimes), ruleId: str(v.ruleId), ruleVersion: integer(v.ruleVersion, 1), titleTr: str(v.titleTr), titleEn: str(v.titleEn), status,
    lifecycle: str(v.lifecycle), sourceId: str(v.sourceId), sourceLocator: str(v.sourceLocator), sourceVerificationStatus: str(v.sourceVerificationStatus), exampleOnly: bool(v.exampleOnly),
    criteria: list(v.criteria, criterion), blockers }
}
const vessel = (value: unknown): EmissionVessel => {
  const v = closed(value, ['id', 'code', 'name', 'kind', 'status'])
  return { id: str(v.id).toLowerCase(), code: str(v.code), name: str(v.name), kind: kindOf(v.kind), status: str(v.status) }
}
// Status, review and the mandatory flag are decoded together: a candidate is always review-required, and only an in-force
// APPLIES on verified inputs may claim a mandatory control.
function consistent<T extends { status: EmissionStatus; mandatoryControl: boolean; outcome: EmissionOutcome; reviewRequired: boolean; unverifiedInputs: readonly string[] }>(row: T): T {
  if (row.mandatoryControl && (row.status !== 'IN_FORCE' || row.outcome !== 'APPLIES' || row.reviewRequired || row.unverifiedInputs.length > 0)) throw bad()
  if (row.status === 'CANDIDATE' && !row.reviewRequired) throw bad()
  if (row.outcome === 'UNKNOWN' && !row.reviewRequired) throw bad()
  return row
}
function row(value: unknown): EmissionRow {
  const v = closed(value, ['vesselId', 'vesselCode', 'vesselName', 'kind', 'vesselStatus', 'regime', 'outcome', 'status', 'reviewRequired', 'mandatoryControl', 'unknownInputs', 'unverifiedInputs', 'blockers'])
  const vesselId = str(v.vesselId).toLowerCase(), regime = oneOf(v.regime, emissionRegimes)
  return consistent({ id: `${vesselId}:${regime}`, vesselId, vesselCode: str(v.vesselCode), vesselName: str(v.vesselName), kind: kindOf(v.kind), vesselStatus: str(v.vesselStatus),
    regime, outcome: oneOf(v.outcome, emissionOutcomes), status: oneOf(v.status, emissionStatuses), reviewRequired: bool(v.reviewRequired), mandatoryControl: bool(v.mandatoryControl),
    unknownInputs: strings(v.unknownInputs), unverifiedInputs: strings(v.unverifiedInputs), blockers: strings(v.blockers) })
}
function reason(value: unknown, depth = 0): ReasonNode {
  if (depth > 12) throw bad()
  const v = closed(value, ['path', 'truth', 'reason', 'field', 'operator', 'children', 'reviewRequired'])
  // RuleTruth is serialized as its number: 0 Unknown, 1 False, 2 True.
  if (v.truth !== 0 && v.truth !== 1 && v.truth !== 2) throw bad()
  return { path: str(v.path), truth: (['Unknown', 'False', 'True'] as const)[v.truth], reason: str(v.reason), field: v.field === null ? null : str(v.field),
    operator: v.operator === null ? null : str(v.operator), children: list(v.children, c => reason(c, depth + 1)), reviewRequired: bool(v.reviewRequired) }
}
function result(value: unknown): EmissionResult {
  const v = closed(value, ['regime', 'ruleId', 'ruleVersion', 'outcome', 'status', 'lifecycle', 'reviewRequired', 'mandatoryControl', 'unknownInputs', 'unverifiedInputs', 'blockers',
    'reason', 'criteria', 'sourceId', 'sourceLocator', 'sourceVerificationStatus', 'exampleOnly'])
  return consistent({ regime: oneOf(v.regime, emissionRegimes), ruleId: str(v.ruleId), ruleVersion: integer(v.ruleVersion, 1), outcome: oneOf(v.outcome, emissionOutcomes), status: oneOf(v.status, emissionStatuses),
    lifecycle: str(v.lifecycle), reviewRequired: bool(v.reviewRequired), mandatoryControl: bool(v.mandatoryControl), unknownInputs: strings(v.unknownInputs),
    unverifiedInputs: strings(v.unverifiedInputs), blockers: strings(v.blockers), reason: reason(v.reason), criteria: list(v.criteria, criterion), sourceId: str(v.sourceId),
    sourceLocator: str(v.sourceLocator), sourceVerificationStatus: str(v.sourceVerificationStatus), exampleOnly: bool(v.exampleOnly) })
}
// The regime status of a row/result is the regime's own status in the same response.
function agree(regimes: readonly EmissionRegimeInfo[], rows: readonly { regime: EmissionRegime; status: EmissionStatus }[]) {
  if (new Set(regimes.map(r => r.code)).size !== regimes.length || rows.some(r => regimes.find(x => x.code === r.regime)?.status !== r.status)) throw bad()
}
export function decodeEmissionFleet(value: unknown): EmissionFleet {
  const v = closed(value, ['asOf', 'regimes', 'vessels', 'items', 'offset', 'limit', 'hasMore', 'computed'])
  if (v.computed !== false) throw bad()
  const regimes = list(v.regimes, regimeInfo), items = list(v.items, row)
  agree(regimes, items)
  return { asOf: str(v.asOf), regimes, vessels: list(v.vessels, vessel), items, offset: integer(v.offset), limit: integer(v.limit, 1), hasMore: bool(v.hasMore) }
}
export function decodeEmissionVessel(value: unknown): EmissionVesselDetail {
  const v = closed(value, ['asOf', 'vessel', 'profileRevision', 'inputs', 'regimes', 'results', 'computed'])
  if (v.computed !== false || !(v.profileRevision === null || typeof v.profileRevision === 'number' && Number.isSafeInteger(v.profileRevision) && v.profileRevision >= 1)) throw bad()
  const inputs = list(v.inputs, i => { const x = closed(i, ['field', 'knowledge', 'value', 'provenance']); return { field: str(x.field), knowledge: str(x.knowledge), value: x.value ?? null, provenance: str(x.provenance) } })
  const regimes = list(v.regimes, regimeInfo), results = list(v.results, result)
  agree(regimes, results)
  return { asOf: str(v.asOf), vessel: vessel(v.vessel), profileRevision: v.profileRevision as number | null, inputs, regimes, results }
}

// At most eight server pages (200 vessels) are read for the fleet grid; past it the result is marked truncated (the grid's own
// filters work on the rows read, they do not narrow the server read).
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
