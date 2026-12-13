import { ApiError, request } from './api'
import { decodeVessels, type AnalyticsVessel } from './analytics-api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import type { regulatoryScreenKeys } from './workspace-lens-api'

// SCREENS-COMPLIANCE-1: closed decoder for GET /api/v1/regulatory-screens/{screen}. The server owns every state and count;
// a shape that could look like a false "applicable", "verified" or empty list fails closed.
export type RegulatoryScreenId = typeof regulatoryScreenKeys[number]
type Section = 'SUMMARY' | 'PROFILE' | 'COVERAGE' | 'REQUIREMENTS' | 'SOURCES' | 'PLAN' | 'SCHEMA' | 'CHANGES' | 'IMPACT' | 'RADAR' | 'REASONS' | 'CONTROLS' | 'GATES' | 'RULES'
export const families = ['ISM', 'SOLAS', 'STCW', 'MLC', 'MARPOL'] as const
export const familyFilters = [...families, 'OTHER', 'UNDECLARED'] as const
// Same registry as RegulatoryScreens.Screens on the server.
export const regulatoryScreens: Record<RegulatoryScreenId, { sections: readonly Section[]; family?: typeof families[number] }> = {
  'regulatory-library': { sections: ['SUMMARY', 'REQUIREMENTS'] },
  'compliance-workspace': { sections: ['PROFILE', 'SUMMARY', 'REQUIREMENTS'] },
  'regulatory-control': { sections: ['SUMMARY', 'COVERAGE', 'REQUIREMENTS'] },
  'unified-regulatory': { sections: ['PROFILE', 'SUMMARY', 'COVERAGE', 'REQUIREMENTS'] },
  'regulatory-coverage-matrix': { sections: ['COVERAGE'] },
  'requirement-master': { sections: ['SUMMARY', 'REQUIREMENTS'] },
  'regulatory-trace': { sections: ['REQUIREMENTS'] },
  applicability: { sections: ['PROFILE', 'SUMMARY', 'REQUIREMENTS'] },
  'regulatory-source-governance': { sections: ['SOURCES'] },
  'ism-requirements': { sections: ['SUMMARY', 'REQUIREMENTS'], family: 'ISM' },
  'ism-atomic': { sections: ['COVERAGE', 'REQUIREMENTS'], family: 'ISM' },
  'ism-complete-map': { sections: ['SUMMARY', 'COVERAGE'], family: 'ISM' },
  'solas-control': { sections: ['SUMMARY', 'REQUIREMENTS'], family: 'SOLAS' },
  'solas-chapters': { sections: ['COVERAGE'], family: 'SOLAS' },
  'stcw-control': { sections: ['SUMMARY', 'COVERAGE', 'REQUIREMENTS'], family: 'STCW' },
  'mlc-control': { sections: ['SUMMARY', 'COVERAGE', 'REQUIREMENTS'], family: 'MLC' },
  'marpol-control': { sections: ['SUMMARY', 'COVERAGE', 'REQUIREMENTS'], family: 'MARPOL' },
  'regulatory-corpus': { sections: ['SOURCES', 'PLAN'] },
  'regulatory-schema': { sections: ['SCHEMA'] },
  'regulatory-change-register': { sections: ['CHANGES'] },
  'regulatory-versioning': { sections: ['SOURCES', 'CHANGES'] },
  'regulatory-impact': { sections: ['IMPACT'] },
  'regulatory-change-radar': { sections: ['RADAR'] },
  'why-engine': { sections: ['REASONS'] },
  'operational-control-library': { sections: ['CONTROLS'] },
  'verification-gates': { sections: ['GATES'] },
  'applicability-rule-builder': { sections: ['RULES'] },
}

export type Declared = { state: 'Missing' | 'Unknown' | 'Known'; value: string | null }
export type Count = { key: string; count: number }
export type Page<T> = { items: T[]; offset: number; limit: number; hasMore: boolean }
export type Assessment = { state: 'VESSEL_NOT_SELECTED' | 'WITHHELD' | 'NOT_ASSESSED' | 'REVIEW_REQUIRED' | 'CURRENT'; evaluatedAt: string | null; blockers: string[]; href: string | null }
export type Fact = { key: string; state: 'KNOWN' | 'UNKNOWN' | 'MISSING' | 'WITHHELD'; value: string | null }
export type Summary = { total: number; lifecycle: Count[]; gaps: Count[]; applicability: Count[] | null; binding: Count[] | null }
export type PlanItem = { id: string; sourceCode: string; family: string | null; clause: string | null; mode: string; topic: string; control: string; evidence: string; gate: string; locator: string }
export type PlanSource = { code: string; owner: string; instrument: string; mode: string; url: string; locator: string }
export type Coverage = { family: string; clause: string | null; planned: PlanItem[]; recorded: number; lifecycle: Count[]; applicability: Count[] | null; binding: Count[] | null }
export type Control = { id: string; revision: number; title: string | null; state: string; ownerRecorded: boolean; frequency: string | null; evidencePolicy: string | null; verificationPolicy: string | null
  evidence: number; verification: 'VERIFIED' | 'REVIEW_REQUIRED' | 'UNVERIFIED'; lastVerifiedAt: string | null; effectiveness: string }
export type SourcePin = { id: string; revision: number; currentRevision: number | null; title: Declared; authority: Declared; locator: Declared; href: string }
export const statuses = ['VESSEL_NOT_SELECTED', 'WITHHELD', 'NOT_ASSESSED', 'REVIEW_REQUIRED', 'NOT_APPLICABLE', 'UNBOUND', 'NOT_VERIFIED', 'VERIFIED'] as const
export type Requirement = { id: string; revision: number; href: string; family: string; clause: string | null; instrument: Declared; amendment: Declared; effectiveDate: Declared; declaration: Declared
  source: SourcePin | null; lifecycle: string; lifecycleBasis: string; provenance: string; savedAt: string; applicability: string; missingInputs: string[]; status: typeof statuses[number]
  controls: Control[]; controlCount: number; gaps: string[] }
export type SourceRow = { id: string; revision: number; href: string; family: string; title: Declared; authority: Declared; locator: Declared; amendment: Declared; effectiveDate: Declared; observedAt: Declared
  provenance: string; savedAt: string; requirements: number; outdatedRequirements: number; rules: number; lifecycle: string; lifecycleBasis: string }
export type FieldChange = { field: string; before: Declared; after: Declared }
export type Change = { kind: string; id: string; revision: number; savedAt: string; label: string | null; state: string | null; changes: FieldChange[]; href: string | null }
export type Impact = { kind: string; id: string; label: string | null; upstreamKind: string; upstreamId: string; pinnedRevision: number; currentRevision: number; href: string | null }
export type Radar = { kind: string; id: string; label: string | null; state: string | null; effectiveDate: string | null; savedAt: string; href: string | null }
export type Factor = { path: string; field: string; operator: string | null; truth: 'TRUE' | 'FALSE' | 'UNKNOWN'; reason: string }
export type Reason = { ruleId: string; revision: number; requirementId: string | null; label: string | null; result: 'REVIEW_REQUIRED' | 'APPLICABLE' | 'NOT_APPLICABLE'; factors: Factor[]; blockers: string[]; href: string | null }
export const openSteps = ['APPLICABILITY_NOT_DECIDED', 'CONTROL_NOT_LINKED', 'CONTROL_NOT_PUBLISHED', 'EVIDENCE_NOT_LINKED', 'VERIFICATION_NOT_RECORDED'] as const
export type Gate = { requirementId: string; revision: number; href: string; family: string; clause: string | null; label: string | null; applicability: string; control: Control | null; openSteps: typeof openSteps[number][] }
export type Criterion = { path: string; field: string; operator: string; value: string | null }
export type RuleRow = { id: string; revision: number; state: 'READABLE' | 'INCOMPLETE' | 'UNREADABLE'; titleTr: string | null; titleEn: string | null; label: string | null; reviewStatus: string; qualification: string | null
  effectiveFrom: string | null; effectiveTo: string | null; exampleOnly: boolean; scope: Criterion[]; criteria: Criterion[]; result: string | null; savedAt: string; href: string | null }
export type SchemaField = { key: string; owner: string; known: number | null; unknown: number | null; missing: number | null }
export type RegulatoryScreen = { screenId: RegulatoryScreenId; asOf: string; family: string | null; vesselId: string | null; sourceId: string | null; vessels: AnalyticsVessel[]; truncated: boolean; assessment: Assessment
  profile: Fact[] | null; summary: Summary | null; coverage: Coverage[] | null; plan: PlanSource[] | null; schema: SchemaField[] | null; requirements: Page<Requirement> | null; sources: Page<SourceRow> | null
  ruleRowsWithheld: boolean; changes: Page<Change> | null; impact: Page<Impact> | null; radar: Page<Radar> | null
  reasons: Page<Reason> | null; controls: Page<Control> | null; gates: Page<Gate> | null; rules: Page<RuleRow> | null }

type Raw = Record<string, unknown>
type Check = (x: unknown) => boolean
function fail(): never { throw new ApiError(502, 'invalid_regulatory_screen_contract') }
const object = (x: unknown): x is Raw => !!x && typeof x === 'object' && !Array.isArray(x)
const count: Check = x => typeof x === 'number' && Number.isSafeInteger(x) && x >= 0
const revision: Check = x => count(x) && x !== 0
const text: Check = x => typeof x === 'string' && x.length > 0 && x.length <= 4000
const code: Check = x => typeof x === 'string' && /^[A-Z][A-Z0-9_]{1,63}$/.test(x)
const word: Check = x => typeof x === 'string' && /^[A-Za-z][A-Za-z0-9_.-]{0,127}$/.test(x)
const guid: Check = x => typeof x === 'string' && isGuid(x)
const time: Check = x => typeof x === 'string' && timestamp(x)
const flag: Check = x => typeof x === 'boolean'
const nullable = (check: Check): Check => x => x === null || check(x)
const one = (...values: readonly string[]): Check => x => values.includes(x as string)
const list = (check: Check, max: number): Check => x => Array.isArray(x) && x.length <= max && x.every(check)
const shape = (fields: Record<string, Check>, rule: (x: Raw) => boolean = () => true): Check => x =>
  object(x) && Object.keys(x).length === Object.keys(fields).length && Object.entries(fields).every(([key, check]) => Object.hasOwn(x, key) && check(x[key])) && rule(x)
// Own application path only.
const internal: Check = x => typeof x === 'string' && /^\/app\/[a-z0-9-]+\/[0-9a-fA-F-]{36}(?:\/[a-z-]+)?$/.test(x)
const declared = shape({ state: one('Missing', 'Unknown', 'Known'), value: nullable(text) }, x => (x.state === 'Known') === (x.value !== null))
const counts: Check = x => list(shape({ key: code, count: revision }), 32)(x) && new Set((x as Count[]).map(c => c.key)).size === (x as Count[]).length
const family = one(...familyFilters), lifecycle = one('DRAFT', 'IN_PRINCIPLE', 'ADOPTED', 'FUTURE', 'IN_FORCE', 'SUPERSEDED', 'UNAVAILABLE'), verification = one('VERIFIED', 'REVIEW_REQUIRED', 'UNVERIFIED')
const page = (item: Check): Check => x => shape({ items: list(item, 25), offset: count, limit: y => y === 25, hasMore: flag })(x) && (!(x as Raw).hasMore || ((x as Raw).items as unknown[]).length === 25)

const fact = shape({ key: word, state: one('KNOWN', 'UNKNOWN', 'MISSING', 'WITHHELD'), value: nullable(text) }, x => (x.state === 'KNOWN') === (x.value !== null))
const planItem = shape({ id: text, sourceCode: text, family: nullable(one(...families)), clause: nullable(text), mode: one('COMMON', 'SHIP', 'TUG'), topic: text, control: text, evidence: text, gate: text, locator: text })
const planSource = shape({ code: text, owner: text, instrument: text, mode: one('COMMON', 'SHIP', 'TUG'), url: text, locator: text })
const coverage = shape({ family, clause: nullable(text), planned: list(planItem, 100), recorded: count, lifecycle: counts, applicability: nullable(counts), binding: nullable(counts) })
const summary = shape({ total: count, lifecycle: counts, gaps: counts, applicability: nullable(counts), binding: nullable(counts) })
const control = shape({ id: guid, revision, title: nullable(text), state: one('DRAFT', 'IN_REVIEW', 'APPROVED', 'PUBLISHED', 'RETIRED'), ownerRecorded: flag, frequency: nullable(text), evidencePolicy: nullable(text),
  verificationPolicy: nullable(text), evidence: count, verification, lastVerifiedAt: nullable(time), effectiveness: code }, x => x.lastVerifiedAt === null || x.verification === 'VERIFIED')
const source = shape({ id: guid, revision, currentRevision: nullable(revision), title: declared, authority: declared, locator: declared, href: internal })
const requirement = shape({ id: guid, revision, href: internal, family, clause: nullable(text), instrument: declared, amendment: declared, effectiveDate: declared, declaration: declared, source: nullable(source), lifecycle,
  lifecycleBasis: code, provenance: word, savedAt: time, applicability: one('VESSEL_NOT_SELECTED', 'WITHHELD', 'NOT_ASSESSED', 'REVIEW_REQUIRED', 'APPLICABLE', 'NOT_APPLICABLE'), missingInputs: list(text, 20),
  status: one(...statuses), controls: list(control, 5), controlCount: count, gaps: list(code, 16) }, x => {
  const controls = x.controls as Control[], applicable = x.applicability === 'APPLICABLE'
  // A status beyond applicability exists only for an applicable requirement; VERIFIED needs every linked control shown and verified.
  return controls.length <= (x.controlCount as number) && (applicable ? one('UNBOUND', 'NOT_VERIFIED', 'VERIFIED')(x.status) : x.status === x.applicability) &&
    (x.status !== 'VERIFIED' || controls.length > 0 && controls.length === x.controlCount && controls.every(c => c.verification === 'VERIFIED'))
})
const sourceRow = shape({ id: guid, revision, href: internal, family, title: declared, authority: declared, locator: declared, amendment: declared, effectiveDate: declared, observedAt: declared, provenance: word, savedAt: time,
  requirements: count, outdatedRequirements: count, rules: count, lifecycle, lifecycleBasis: code }, x => (x.outdatedRequirements as number) <= (x.requirements as number))
const change = shape({ kind: one('SOURCE_REVISION', 'REQUIREMENT_REVISION', 'RULE_REVISION', 'QUALIFICATION'), id: guid, revision, savedAt: time, label: nullable(text), state: nullable(code),
  changes: list(shape({ field: word, before: declared, after: declared }), 8), href: nullable(internal) }, x => (x.kind === 'QUALIFICATION') === (x.state !== null))
const impact = shape({ kind: one('REQUIREMENT', 'RULE', 'CONTROL'), id: guid, label: nullable(text), upstreamKind: one('SOURCE', 'REQUIREMENT'), upstreamId: guid, pinnedRevision: revision, currentRevision: revision, href: nullable(internal) },
  x => (x.currentRevision as number) > (x.pinnedRevision as number))
const radar = shape({ kind: one('FUTURE_SOURCE', 'FUTURE_REQUIREMENT', 'PENDING_QUALIFICATION', 'SOURCE_NOT_ADOPTED'), id: guid, label: nullable(text), state: nullable(code),
  effectiveDate: nullable(x => typeof x === 'string' && calendar(x)), savedAt: time, href: nullable(internal) }, x => (x.kind as string).startsWith('FUTURE_') === (x.effectiveDate !== null))
const schema = shape({ key: word, owner: one('REQUIREMENT', 'VESSEL_PROFILE', 'CONTROL', 'COMPUTED', 'EVIDENCE', 'VERIFICATION', 'APPLICABILITY', 'NOT_STORED'), known: nullable(count), unknown: nullable(count), missing: nullable(count) },
  x => (x.known === null) === (x.unknown === null) && (x.known === null) === (x.missing === null))
const factor = shape({ path: text, field: word, operator: nullable(code), truth: one('TRUE', 'FALSE', 'UNKNOWN'), reason: text })
// The server repeats the recorded result; the browser never derives one from the factors.
const reason = shape({ ruleId: guid, revision, requirementId: nullable(guid), label: nullable(text), result: one('REVIEW_REQUIRED', 'APPLICABLE', 'NOT_APPLICABLE'), factors: list(factor, 256), blockers: list(text, 64), href: nullable(internal) })
const gate = shape({ requirementId: guid, revision, href: internal, family, clause: nullable(text), label: nullable(text), applicability: one('NOT_ASSESSED', 'REVIEW_REQUIRED', 'APPLICABLE'), control: nullable(control),
  openSteps: list(one(...openSteps), 5) }, x => {
  const steps = x.openSteps as string[], linked = x.control as Control | null
  // An undecided requirement, a missing control, missing evidence and a missing verification always stay visible as open steps.
  return new Set(steps).size === steps.length && steps.includes('APPLICABILITY_NOT_DECIDED') === (x.applicability !== 'APPLICABLE') && steps.includes('CONTROL_NOT_LINKED') === (linked === null) &&
    (linked === null || steps.includes('VERIFICATION_NOT_RECORDED') === (linked.verification !== 'VERIFIED') && steps.includes('EVIDENCE_NOT_LINKED') === (linked.evidence === 0))
})
const day: Check = x => typeof x === 'string' && calendar(x)
const criterion = shape({ path: x => typeof x === 'string' && x.length <= 200, field: word, operator: code, value: nullable(x => typeof x === 'string' && x.length <= 32768) })
const rule = shape({ id: guid, revision, state: one('READABLE', 'INCOMPLETE', 'UNREADABLE'), titleTr: nullable(text), titleEn: nullable(text), label: nullable(text), reviewStatus: code, qualification: nullable(code),
  effectiveFrom: nullable(day), effectiveTo: nullable(day), exampleOnly: flag, scope: list(criterion, 8), criteria: list(criterion, 128), result: nullable(one('REVIEW_REQUIRED', 'APPLICABLE', 'NOT_APPLICABLE')), savedAt: time,
  href: nullable(internal) }, x => (x.state === 'READABLE') === (x.result !== null) && (x.state === 'READABLE') === ((x.criteria as unknown[]).length > 0))
const assessment = shape({ state: one('VESSEL_NOT_SELECTED', 'WITHHELD', 'NOT_ASSESSED', 'REVIEW_REQUIRED', 'CURRENT'), evaluatedAt: nullable(time), blockers: list(text, 64), href: nullable(internal) })
const anything: Check = () => true
const screenShape = shape({ contractVersion: x => x === 'regulatory-screen.v1', screenId: word, asOf: time, family: nullable(family), vesselId: nullable(guid), sourceId: nullable(guid), vessels: anything, truncated: flag, assessment,
  profile: nullable(list(fact, 8)), summary: nullable(summary), coverage: nullable(list(coverage, 100)), plan: nullable(list(planSource, 100)), schema: nullable(list(schema, 64)), requirements: nullable(page(requirement)),
  sources: nullable(page(sourceRow)), changes: nullable(page(change)), impact: nullable(page(impact)), radar: nullable(page(radar)),
  reasons: nullable(page(reason)), controls: nullable(page(control)), gates: nullable(page(gate)), rules: nullable(page(rule)), ruleRowsWithheld: flag })

export type RegulatoryRoute = { screen: RegulatoryScreenId | null; vessel: string | null; source: string | null; family: string | null; query: string; offset: number; invalid: boolean }
export function decodeRegulatoryScreen(x: unknown, route: RegulatoryRoute): RegulatoryScreen {
  if (!screenShape(x) || !route.screen) fail()
  const s = x as RegulatoryScreen, definition = regulatoryScreens[route.screen], uses = (name: Section) => definition.sections.includes(name)
  const timeline = uses('CHANGES') && (route.source !== null || !uses('SOURCES'))
  const unread = s.assessment.state === 'VESSEL_NOT_SELECTED' || s.assessment.state === 'WITHHELD'
  const expected: [unknown, boolean][] = [[s.profile, uses('PROFILE') && route.vessel !== null], [s.summary, uses('SUMMARY')], [s.coverage, uses('COVERAGE')], [s.plan, uses('PLAN')], [s.schema, uses('SCHEMA')],
    [s.requirements, uses('REQUIREMENTS')], [s.sources, uses('SOURCES') && !timeline], [s.changes, timeline], [s.impact, uses('IMPACT')], [s.radar, uses('RADAR')],
    [s.reasons, uses('REASONS') && !unread], [s.controls, uses('CONTROLS') && !unread], [s.gates, uses('GATES') && !unread]]
  const vessels = decodeVessels(s.vessels)
  if (s.screenId !== route.screen || s.vesselId !== route.vessel || s.sourceId !== route.source || s.family !== (definition.family ?? route.family) || expected.some(([value, used]) => (value !== null) !== used) ||
    // Rule bodies have their own read permission: null on the rule screen means withheld, never empty.
    s.rules !== null && !uses('RULES') ||
    // Withheld rule rows: the lists that would hold them carry none.
    s.ruleRowsWithheld && (!timeline && !uses('IMPACT') && !uses('RADAR') || [...s.changes?.items ?? [], ...s.impact?.items ?? [], ...s.radar?.items ?? []].some(x => ['RULE_REVISION', 'QUALIFICATION', 'RULE', 'PENDING_QUALIFICATION'].includes(x.kind))) ||
    (s.assessment.state === 'VESSEL_NOT_SELECTED') !== (route.vessel === null) || route.vessel !== null && !s.truncated && !vessels.some(v => v.id === route.vessel) ||
    // Without a readable vessel assessment there is no applicability or control count at all, not a zero.
    [s.summary, ...s.coverage ?? []].some(part => part !== null && ((part.applicability === null) !== unread || (part.binding === null) !== unread)) ||
    [s.requirements, s.sources, s.changes, s.impact, s.radar, s.reasons, s.controls, s.gates, s.rules].some(part => part !== null && part.offset !== route.offset) ||
    s.assessment.state !== 'CURRENT' && (s.reasons?.items.some(r => r.result !== 'REVIEW_REQUIRED') || s.gates?.items.some(g => g.applicability === 'APPLICABLE')) ||
    s.requirements?.items.some(r => s.assessment.state !== 'CURRENT' && (r.applicability === 'APPLICABLE' || r.applicability === 'NOT_APPLICABLE'))) fail()
  return { ...s, vessels }
}

// /app/<screen>[?vessel=&source=&family=&q=&offset=]. Anything else is refused, never silently widened.
export function readRegulatoryRoute(href: string): RegulatoryRoute {
  const url = new URL(href, window.location.origin), id = /^\/app\/([a-z-]+)\/?$/.exec(url.pathname)?.[1], p = url.searchParams
  const screen = id && Object.hasOwn(regulatoryScreens, id) ? id as RegulatoryScreenId : null
  const vessel = p.get('vessel'), origin = p.get('source'), group = p.get('family'), query = p.get('q') ?? '', offset = p.get('offset') ?? '0'
  const sections: readonly Section[] = screen ? regulatoryScreens[screen].sections : [], rows = sections.includes('REQUIREMENTS') || sections.includes('COVERAGE')
  const invalid = !screen || [...p.keys()].some(k => !['vessel', 'source', 'family', 'q', 'offset'].includes(k) || p.getAll(k).length > 1) || vessel !== null && !isGuid(vessel) ||
    origin !== null && (!isGuid(origin) || !sections.includes('CHANGES')) || group !== null && (!rows || !!regulatoryScreens[screen].family || !(familyFilters as readonly string[]).includes(group)) ||
    query.length > 100 || /\p{Cc}/u.test(query) || query !== '' && !rows && !sections.includes('SOURCES') || !/^(?:0|[1-9]\d{0,3})$/.test(offset) || Number(offset) > 2000
  return invalid ? { screen, vessel: null, source: null, family: null, query: '', offset: 0, invalid }
    : { screen, vessel: vessel?.toLowerCase() ?? null, source: origin?.toLowerCase() ?? null, family: group, query: query.trim(), offset: Number(offset), invalid }
}
export function regulatoryHref(route: RegulatoryRoute, change: Partial<Pick<RegulatoryRoute, 'vessel' | 'source' | 'family' | 'query' | 'offset'>> = {}) {
  // A changed filter starts at the first page again.
  const next = { ...route, offset: 0, ...change }, p = new URLSearchParams()
  if (next.vessel) p.set('vessel', next.vessel)
  if (next.source) p.set('source', next.source)
  if (next.family) p.set('family', next.family)
  if (next.query) p.set('q', next.query)
  if (next.offset) p.set('offset', String(next.offset))
  return `/app/${next.screen}${p.size ? `?${p}` : ''}`
}

export async function readRegulatoryScreen(route: RegulatoryRoute, signal: AbortSignal) {
  const p = new URLSearchParams()
  if (route.vessel) p.set('vesselId', route.vessel)
  if (route.source) p.set('sourceId', route.source)
  if (route.family) p.set('family', route.family)
  if (route.query) p.set('q', route.query)
  if (route.offset) p.set('offset', String(route.offset))
  return decodeRegulatoryScreen(await request<unknown>(`regulatory-screens/${route.screen}${p.size ? `?${p}` : ''}`, signal), route)
}
