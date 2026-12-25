import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { fleet, long, named, type Named } from './operation-records-api'
import { recordCommand, recordSender } from './record-command'

// NP-05 /api/v1/emissions. Every figure arrives with its state: UNKNOWN carries no number and NOT_APPLICABLE carries no rating, and a shape that
// breaks this is refused instead of being shown.
const num: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v)
export const factorKinds = ['FUEL_FACTORS', 'CII_REFERENCE', 'CII_REDUCTION', 'EU_ETS', 'FUELEU'] as const
export const factorStates = ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
const factorSteps = ['APPROVE', 'WITHDRAW'] as const
export type FactorStep = typeof factorSteps[number]
export const reportStates = ['DRAFT', 'SUBMITTED', 'VERIFIED', 'RETURNED', 'WITHDRAWN'] as const
const reportSteps = ['SUBMIT', 'RECALL', 'VERIFY', 'RETURN', 'REOPEN', 'WITHDRAW'] as const
export type ReportStep = typeof reportSteps[number]
/** Steps that the server refuses without a reason. */
export const reportReasoned: readonly ReportStep[] = ['RETURN', 'REOPEN', 'WITHDRAW']
export const scopes = ['INTRA_EU_VOYAGE', 'EXTRA_EU_VOYAGE', 'EU_BERTH', 'NON_EU', 'UNKNOWN'] as const
export const fuels = ['HFO', 'LFO', 'MDO_MGO', 'LNG', 'LPG_PROPANE', 'LPG_BUTANE', 'ETHANE', 'METHANOL', 'ETHANOL'] as const
const knowledge = ['Known', 'Unknown'] as const
const figureStates = ['KNOWN', 'PROVISIONAL', 'UNKNOWN', 'NOT_APPLICABLE'] as const
const quantityStates = ['KNOWN', 'UNKNOWN', 'NOT_APPLICABLE'] as const
export const finalities = ['FINAL', 'PROVISIONAL', 'UNKNOWN'] as const
const applicability = ['APPLICABLE', 'NOT_APPLICABLE', 'UNKNOWN'] as const
const ratings = ['A', 'B', 'C', 'D', 'E'] as const

export type Figure = { state: typeof figureStates[number]; value: number | null; reasons: string[] }
const figure0 = rec<Figure>({ state: one(figureStates), value: nul(num), reasons: arr(text, 50) })
// A provisional figure carries its number (year to date or on unverified reports) and the reasons it is not final.
export const figure: Check<Figure> = (v): v is Figure => figure0(v) && (v.value !== null) === (v.state === 'KNOWN' || v.state === 'PROVISIONAL')

type Source = { key: string; document: string | null; locator: string | null; url: string | null; retrievedOn: string | null }
type FuelFactor = { fuel: string; cfCo2: number | null; cfCh4: number | null; cfN2o: number | null; lcv: number | null; wtt: number | null; slip: number | null; source: string | null }
type Band = { shipType: string; metric: string | null; from: number | null; to: number | null; floor: number | null; cap: number | null; a: number | null; c: number | null; d1: number | null; d2: number | null; d3: number | null; d4: number | null; source: string | null }
type YearValue = { year: number; value: number | null; source: string | null }
type Parameter = { key: string; value: number | null; source: string | null }
export type FactorContent = { title: string | null; note: string | null; sources: Source[]; fuels: FuelFactor[]; bands: Band[]; years: YearValue[]; parameters: Parameter[] }
const n = nul(num), s = nul(text)
export const factorContent = rec<FactorContent>({ title: s, note: nul(long), sources: arr(rec<Source>({ key: text, document: s, locator: s, url: s, retrievedOn: s }), 50),
  fuels: arr(rec<FuelFactor>({ fuel: text, cfCo2: n, cfCh4: n, cfN2o: n, lcv: n, wtt: n, slip: n, source: s }), 50),
  bands: arr(rec<Band>({ shipType: text, metric: s, from: n, to: n, floor: n, cap: n, a: n, c: n, d1: n, d2: n, d3: n, d4: n, source: s }), 100),
  years: arr(rec<YearValue>({ year: int, value: n, source: s }), 100), parameters: arr(rec<Parameter>({ key: text, value: n, source: s }), 50) })

export type FactorSetRow = { id: string; kind: typeof factorKinds[number]; number: number; state: typeof factorStates[number]; version: number; title: string | null; missingCount: number; approvedAt: string | null; savedAt: string; canEdit: boolean }
export type FactorSets = { items: FactorSetRow[]; canDraft: boolean; canApprove: boolean }
const sets = rec<FactorSets>({ items: arr(rec<FactorSetRow>({ id: guid, kind: one(factorKinds), number: int, state: one(factorStates), version: int, title: s, missingCount: int, approvedAt: nul(time), savedAt: time, canEdit: bool }), 500), canDraft: bool, canApprove: bool })
export type Proposal = { kind: typeof factorKinds[number]; content: FactorContent }
const proposals = arr(rec<Proposal>({ kind: one(factorKinds), content: factorContent }), 5)
export type History = { revision: number; action: string; state: string; actorId: string; reason: string | null; savedAt: string }
const history = arr(rec<History>({ revision: int, action: text, state: text, actorId: guid, reason: nul(long), savedAt: time }), 200)
export type FactorSet = { id: string; kind: typeof factorKinds[number]; number: number; state: typeof factorStates[number]; version: number; revision: number; content: FactorContent; invalid: string[]; missing: string[]
  steps: FactorStep[]; canSave: boolean; createdBy: string; createdAt: string; savedAt: string; approvedBy: string | null; approvedAt: string | null; history: History[] }
const set0 = rec<FactorSet>({ id: guid, kind: one(factorKinds), number: int, state: one(factorStates), version: int, revision: int, content: factorContent, invalid: arr(text, 20), missing: arr(text, 20),
  steps: arr(one(factorSteps), 2), canSave: bool, createdBy: guid, createdAt: time, savedAt: time, approvedBy: nul(guid), approvedAt: nul(time), history })
// An approved set names who approved it; an approval with missing values is never shown as approved.
const set: Check<FactorSet> = (v): v is FactorSet => set0(v) && (v.approvedBy !== null) === (v.approvedAt !== null) && (v.state !== 'APPROVED' || v.approvedBy !== null && v.missing.length === 0)

type Value = { state: typeof knowledge[number]; value: number | null; reason: string | null }
type FuelUse = { fuel: string; state: typeof knowledge[number]; mass: number | null; reason: string | null }
export type ReportContent = { startAt: string | null; endAt: string | null; scope: string | null; scopeReason: string | null; fromPort: string | null; toPort: string | null; distance: Value | null; cargo: Value | null
  fuels: FuelUse[]; records: string[]; note: string | null }
const value = rec<Value>({ state: one(knowledge), value: n, reason: nul(long) })
const reportContent = rec<ReportContent>({ startAt: nul(time), endAt: nul(time), scope: s, scopeReason: nul(long), fromPort: s, toPort: s, distance: nul(value), cargo: nul(value),
  fuels: arr(rec<FuelUse>({ fuel: text, state: one(knowledge), mass: n, reason: nul(long) }), 20), records: arr(guid, 100), note: nul(long) })
export const emptyReport: ReportContent = { startAt: null, endAt: null, scope: null, scopeReason: null, fromPort: null, toPort: null, distance: null, cargo: null, fuels: [], records: [], note: null }
export type ReportRow = Named & { state: typeof reportStates[number]; version: number; startAt: string | null; endAt: string | null; scope: string | null; fromPort: string | null; toPort: string | null; missingCount: number; canEdit: boolean; savedAt: string }
const row = rec<ReportRow>({ ...named, state: one(reportStates), version: int, startAt: nul(time), endAt: nul(time), scope: s, fromPort: s, toPort: s, missingCount: int, canEdit: bool, savedAt: time })
export type RecordLink = { id: string; kind: string | null; category: string | null; state: string; occurredAt: string | null }
const link = rec<RecordLink>({ id: guid, kind: s, category: s, state: text, occurredAt: nul(time) })
export type Report = Named & { state: typeof reportStates[number]; version: number; revision: number; content: ReportContent; missing: string[]; steps: ReportStep[]; canSave: boolean; createdBy: string; createdAt: string; savedAt: string
  verifiedBy: string | null; verifiedAt: string | null; records: RecordLink[]; history: History[] }
const report0 = rec<Report>({ ...named, state: one(reportStates), version: int, revision: int, content: reportContent, missing: arr(text, 30), steps: arr(one(reportSteps), 6), canSave: bool, createdBy: guid, createdAt: time, savedAt: time,
  verifiedBy: nul(guid), verifiedAt: nul(time), records: arr(link, 100), history })
const report: Check<Report> = (v): v is Report => report0(v) && (v.verifiedBy !== null) === (v.state === 'VERIFIED')

type Gap = { from: string; to: string }
export type Coverage = { from: string; coveredUntil: string | null; fullYear: boolean; gaps: Gap[]; reports: number; unverified: number; open: number; finished: boolean; tail: Gap | null }
export type SetRef = { kind: typeof factorKinds[number]; id: string | null; number: number | null; approvedAt: string | null }
export type Facts = { kind: string; shipType: string | null; shipTypeKnowledge: string; grossTonnage: number | null; grossTonnageKnowledge: string; deadweight: number | null }
export type Cii = { applicability: typeof applicability[number]; applicabilityReasons: string[]; attained: Figure; reference: Figure; reductionFactor: Figure; required: Figure; rating: typeof ratings[number] | null; boundaries: number[] | null; capacity: number | null; metric: string | null; reasons: string[] }
export type Ets = { applicability: typeof applicability[number]; applicabilityReasons: string[]; emissions: Figure; surrenderShare: Figure; surrender: Figure; nonCo2Included: boolean }
export type FuelEu = { applicability: typeof applicability[number]; applicabilityReasons: string[]; energy: Figure; intensity: Figure; target: Figure; balance: Figure; penalty: Figure }
export type Totals = { fuels: { fuel: string; mass: Figure }[]; co2: Figure; distance: Figure; transportWork: Figure }
export type Summary = { vesselId: string; vesselCode: string; vesselName: string; year: number; asOf: string; facts: Facts; coverage: Coverage; sets: SetRef[]; totals: Totals; cii: Cii; eeoi: Figure; ets: Ets; fuelEu: FuelEu; limits: string[]; finality: typeof finalities[number]; finalityReasons: string[] }
const cii0 = rec<Cii>({ applicability: one(applicability), applicabilityReasons: arr(text, 10), attained: figure, reference: figure, reductionFactor: figure, required: figure, rating: nul(one(ratings)), boundaries: nul(arr(num, 4)), capacity: n, metric: s, reasons: arr(text, 50) })
// A ship that is not rated never carries a rating; a provisional attained value never carries one either.
const cii: Check<Cii> = (v): v is Cii => cii0(v) && (v.rating === null || v.applicability === 'APPLICABLE' && v.attained.state === 'KNOWN')
const summary = rec<Summary>({ vesselId: guid, vesselCode: text, vesselName: text, year: int, asOf: time,
  facts: rec<Facts>({ kind: text, shipType: s, shipTypeKnowledge: text, grossTonnage: n, grossTonnageKnowledge: text, deadweight: n }),
  coverage: rec<Coverage>({ from: time, coveredUntil: nul(time), fullYear: bool, gaps: arr(rec<Gap>({ from: time, to: time }), 400), reports: int, unverified: int, open: int, finished: bool, tail: nul(rec<Gap>({ from: time, to: time })) }),
  sets: arr(rec<SetRef>({ kind: one(factorKinds), id: nul(guid), number: nul(int), approvedAt: nul(time) }), 5),
  totals: rec<Totals>({ fuels: arr(rec<{ fuel: string; mass: Figure }>({ fuel: text, mass: figure }), 20), co2: figure, distance: figure, transportWork: figure }), cii, eeoi: figure,
  ets: rec<Ets>({ applicability: one(applicability), applicabilityReasons: arr(text, 10), emissions: figure, surrenderShare: figure, surrender: figure, nonCo2Included: bool }),
  fuelEu: rec<FuelEu>({ applicability: one(applicability), applicabilityReasons: arr(text, 10), energy: figure, intensity: figure, target: figure, balance: figure, penalty: figure }), limits: arr(text, 10), finality: one(finalities), finalityReasons: arr(text, 10) })

// RAD-013 / RAD-014 cost scenario. The price and the shares are the reader's assumptions; the server stores nothing.
export type FuelSwitch = { from: string; to: string; percent: number }
export type ScenarioInput = { switches: FuelSwitch[]; euaPriceEur: number | null; chartererEtsPct: number | null; chartererFuelEuPct: number | null }
export type CostFigures = { etsSurrender: Figure; etsCost: Figure; fuelEuIntensity: Figure; fuelEuBalance: Figure; fuelEuPenalty: Figure; total: Figure; co2: Figure; ciiAttained: Figure; ciiRating: typeof ratings[number] | null }
export type CostDelta = { etsCost: Figure; fuelEuPenalty: Figure; total: Figure; co2: Figure; fuelEuBalance: Figure }
export type Allocation = { ownerEts: Figure; chartererEts: Figure; ownerFuelEu: Figure; chartererFuelEu: Figure; ownerTotal: Figure; chartererTotal: Figure }
export type Scenario = { vesselId: string; vesselCode: string; vesselName: string; year: number; asOf: string; input: ScenarioInput; baseline: CostFigures; scenario: CostFigures; delta: CostDelta
  baselineAllocation: Allocation; scenarioAllocation: Allocation; hints: string[]; assumptions: string[]; limits: string[]; finality: typeof finalities[number]; finalityReasons: string[] }
const costFigures = rec<CostFigures>({ etsSurrender: figure, etsCost: figure, fuelEuIntensity: figure, fuelEuBalance: figure, fuelEuPenalty: figure, total: figure, co2: figure, ciiAttained: figure, ciiRating: nul(one(ratings)) })
const allocation = rec<Allocation>({ ownerEts: figure, chartererEts: figure, ownerFuelEu: figure, chartererFuelEu: figure, ownerTotal: figure, chartererTotal: figure })
const scenario = rec<Scenario>({ vesselId: guid, vesselCode: text, vesselName: text, year: int, asOf: time,
  input: rec<ScenarioInput>({ switches: arr(rec<FuelSwitch>({ from: one(fuels), to: one(fuels), percent: num }), 5), euaPriceEur: n, chartererEtsPct: n, chartererFuelEuPct: n }),
  baseline: costFigures, scenario: costFigures, delta: rec<CostDelta>({ etsCost: figure, fuelEuPenalty: figure, total: figure, co2: figure, fuelEuBalance: figure }),
  baselineAllocation: allocation, scenarioAllocation: allocation, hints: arr(text, 20), assumptions: arr(text, 10), limits: arr(text, 20), finality: one(finalities), finalityReasons: arr(text, 10) })
/** The query of a scenario; an empty value is left out so the server reads it as not given. */
export const scenarioQuery = (year: number, input: ScenarioInput) => {
  const q = new URLSearchParams({ year: String(year) })
  if (input.switches.length > 0) q.set('switches', input.switches.map(s => `${s.from}>${s.to}:${s.percent}`).join(','))
  if (input.euaPriceEur !== null) q.set('euaPrice', String(input.euaPriceEur))
  if (input.chartererEtsPct !== null) q.set('chartererEts', String(input.chartererEtsPct))
  if (input.chartererFuelEuPct !== null) q.set('chartererFuelEu', String(input.chartererFuelEuPct))
  return q.toString()
}

export type Quantity = { state: string; quantity: string | null; unit: string | null; reasons: string[] }
const quantity0 = rec<Quantity>({ state: one(quantityStates), quantity: s, unit: s, reasons: arr(text, 50) })
const quantity: Check<Quantity> = (v): v is Quantity => quantity0(v) && (v.quantity !== null) === (v.state === 'KNOWN')
export type WasteTank = { tankId: string; label: string; opening: Quantity; closing: Quantity; landed: Quantity; incinerated: Quantity; transferred: Quantity; discharged: Quantity; other: Quantity; generated: Quantity; verified: boolean; records: string[] }
export type EpiRow = { stream: string; measure: string; quantity: Quantity; verified: boolean; records: string[] }
export type SoundingGap = { tankId: string; label: string; missing: ('OPENING' | 'CLOSING')[] }
export type Waste = { vesselId: string; vesselCode: string; vesselName: string; from: string; to: string; tanks: WasteTank[]; epi: EpiRow[]; records: RecordLink[]; pending: number; soundingGaps: SoundingGap[] }
const waste = rec<Waste>({ vesselId: guid, vesselCode: text, vesselName: text, from: time, to: time,
  tanks: arr(rec<WasteTank>({ tankId: text, label: text, opening: quantity, closing: quantity, landed: quantity, incinerated: quantity, transferred: quantity, discharged: quantity, other: quantity, generated: quantity, verified: bool, records: arr(guid) }), 200),
  epi: arr(rec<EpiRow>({ stream: text, measure: text, quantity, verified: bool, records: arr(guid) }), 200), records: arr(link), pending: int,
  soundingGaps: arr(rec<SoundingGap>({ tankId: text, label: text, missing: arr(one(['OPENING', 'CLOSING'] as const), 2) }), 200) })

const reports = (vessel: string, suffix = '') => `emissions/reports${suffix}?vesselId=${encodeURIComponent(vessel)}`
export const emissionApi = {
  sets: async (signal: AbortSignal) => decodeHr(sets, await request<unknown>('emissions/factor-sets', signal)),
  proposals: async (signal: AbortSignal) => decodeHr(proposals, await request<unknown>('emissions/factor-sets/proposals', signal)),
  set: async (id: string, signal: AbortSignal) => decodeHr(set, await request<unknown>(`emissions/factor-sets/${encodeURIComponent(id)}`, signal), x => x.id === id),
  createSet: (kind: string, content: FactorContent) => recordCommand('POST', 'emissions/factor-sets', { id: crypto.randomUUID(), kind, content }),
  saveSet: (x: FactorSet, content: FactorContent) => recordCommand('PUT', `emissions/factor-sets/${x.id}`, { expectedVersion: x.version, content }),
  stepSet: (x: FactorSet, action: FactorStep, reason: string | null) => recordCommand('POST', `emissions/factor-sets/${x.id}/steps`, { action, expectedVersion: x.version, reason }),
  reports: (only: string | null, signal: AbortSignal) => fleet(row)('emissions/reports', only, signal),
  report: async (vessel: string, id: string, signal: AbortSignal) => decodeHr(report, await request<unknown>(reports(vessel, '/' + id), signal), r => r.id === id && r.vesselId === vessel),
  createReport: (vessel: string, content: ReportContent) => recordCommand('POST', reports(vessel), { id: crypto.randomUUID(), content }),
  saveReport: (r: Report, content: ReportContent) => recordCommand('PUT', reports(r.vesselId, '/' + r.id), { expectedVersion: r.version, content }),
  stepReport: (r: Report, action: ReportStep, reason: string | null) => recordCommand('POST', reports(r.vesselId, `/${r.id}/steps`), { action, expectedVersion: r.version, reason }),
  summary: async (vessel: string, year: number, signal: AbortSignal) => decodeHr(summary, await request<unknown>(`emissions/vessels/${encodeURIComponent(vessel)}/summary?year=${year}`, signal), x => x.vesselId === vessel && x.year === year),
  scenario: async (vessel: string, year: number, input: ScenarioInput, signal: AbortSignal) =>
    decodeHr(scenario, await request<unknown>(`emissions/vessels/${encodeURIComponent(vessel)}/cost-scenario?${scenarioQuery(year, input)}`, signal), x => x.vesselId === vessel && x.year === year),
  waste: async (vessel: string, from: string, to: string, signal: AbortSignal) =>
    decodeHr(waste, await request<unknown>(`emissions/vessels/${encodeURIComponent(vessel)}/waste-balance?from=${from}&to=${to}`, signal), x => x.vesselId === vessel),
  sendSet: recordSender(set),
  sendReport: recordSender(report),
}
