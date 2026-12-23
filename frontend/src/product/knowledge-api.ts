import { ApiError, request, session as readSession } from './api'
import { modelName, ruleRef, type RuleRef } from './company-rule-api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// OPEN-KNOWLEDGE client contract (61.01 §14, §43-44; 63.05; 17.01 §32). Closed server shapes only. Values that the server must give together, a comparison
// without both sides and an answer without a source are contract failures (502).
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const num: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v)
const codes = arr(text, 20)
const all = <T,>(c: Check<T>, ok: (v: T) => boolean): Check<T> => (v): v is T => c(v) && ok(v)

export const cardStates = ['DRAFT', 'SUBMITTED', 'RETURNED', 'APPROVED', 'PUBLISHED', 'WITHDRAWN'] as const
export const cardSteps = ['SUBMIT', 'APPROVE_CONTENT', 'APPROVE_PRIVACY', 'RETURN', 'PUBLISH', 'WITHDRAW', 'PLAN_FOLLOW_UP', 'VERIFY_FOLLOW_UP'] as const
export const effects = ['EFFECTIVE', 'NOT_EFFECTIVE', 'INCONCLUSIVE'] as const
export type Snapshot = { id: string; periodStart: string; periodEnd: string; state: 'AVAILABLE' | 'UNAVAILABLE'; submissions: number | null; published: number | null; followUpPercent: number | null; ruleRevision: number; ruleTitle: string; savedAt: string }
export type Pulse = { method: { rule: RuleRef; minimumReporters: number; periodMonths: number } | null; nextStart: string | null; nextEnd: string | null; snapshots: Snapshot[]; canRefresh: boolean; blocker: string | null }
const snapshot = all(rec<Snapshot>({ id: guid, periodStart: day, periodEnd: day, state: one(['AVAILABLE', 'UNAVAILABLE']), submissions: nul(int), published: nul(int), followUpPercent: nul(num), ruleRevision: int, ruleTitle: text, savedAt: time }),
  s => [s.submissions, s.published, s.followUpPercent].every(v => (v === null) === (s.state === 'UNAVAILABLE')))
const pulse = rec<Pulse>({ method: nul(rec({ rule: ruleRef, minimumReporters: all(int, n => n >= 10), periodMonths: int })), nextStart: nul(day), nextEnd: nul(day), snapshots: arr(snapshot, 100), canRefresh: bool, blocker: nul(text) })

export type CardStep = { revision: number; action: string; state: string; reason: string | null; followUpDue: string | null; result: string | null; actorId: string; actorIsYou: boolean; savedAt: string }
export type Card = { id: string; version: number; revision: number; state: typeof cardStates[number]; content: { title: string; lesson: string; change: string | null }; publishedAt: string | null; followUpText: string | null; followUpDue: string | null
  followUpResult: typeof effects[number] | null; contentReviewed: boolean; privacyReviewed: boolean; steps: string[]; history: CardStep[] }
export type CardList = { items: Card[]; truncated: boolean; canWrite: boolean }
const cards = rec<CardList>({ truncated: bool, canWrite: bool, items: arr(rec<Card>({ id: guid, version: int, revision: int, state: one(cardStates), content: rec({ title: text, lesson: long, change: nul(long) }), publishedAt: nul(time), followUpText: nul(long), followUpDue: nul(day),
  followUpResult: nul(one(effects)), contentReviewed: bool, privacyReviewed: bool, steps: arr(one([...cardSteps, 'SAVE']), 10), history: arr(rec<CardStep>({ revision: int, action: text, state: one(cardStates), reason: nul(long), followUpDue: nul(day), result: nul(one(effects)), actorId: guid, actorIsYou: bool, savedAt: time }), 500) }), 200) })

export const measures = ['TASK_SUCCESS', 'EVIDENCE_SEARCH_TIME', 'DUPLICATE_ENTRY', 'EVIDENCE_COMPLETENESS', 'READINESS_ACCURACY', 'OFFLINE_SUCCESS', 'AI_CORRECTION', 'ADOPTION'] as const
export const unitOf = (measure: string) => measure === 'EVIDENCE_SEARCH_TIME' ? 'SECONDS' : measure === 'DUPLICATE_ENTRY' ? 'COUNT' : 'PERCENT'
export const phases = ['BASELINE', 'CURRENT'] as const
const units = ['PERCENT', 'SECONDS', 'COUNT'] as const, modes = ['SHIP', 'TUG'] as const
export type Raw = { part: number | null; total: number | null; samples: number[] | null }
export type Measurement = { id: string; version: number; measure: typeof measures[number]; mode: typeof modes[number]; phase: typeof phases[number]; periodStart: string; periodEnd: string; raw: Raw; unit: typeof units[number]; value: number | null; sample: number
  reference: string; note: string | null; ruleRevision: number; currentRule: boolean; state: 'RECORDED' | 'CONFIRMED' | 'REJECTED' | 'REPLACED'; actorId: string; actorIsYou: boolean; savedAt: string; reviewedBy: string | null; reviewedAt: string | null; reviewReason: string | null; canReview: boolean; replaces: string | null; replaceReason: string | null }
// The confirmed value that stood in this place before, with the reason of the person who replaced it.
export type Replacement = { id: string; value: number | null; sample: number; periodStart: string; periodEnd: string; reason: string; replacedAt: string }
export type ValueResult = { measure: typeof measures[number]; definition: string; mode: typeof modes[number]; unit: typeof units[number]; baselineId: string | null; baseline: number | null; baselineSample: number | null; currentId: string | null; current: number | null
  currentSample: number | null; state: 'COMPARABLE' | 'NOT_COMPARABLE' | 'NOT_MEASURED' | 'TOO_FEW'; delta: number | null; baselineReplaced: Replacement | null; currentReplaced: Replacement | null }
export type CustomerValue = { method: { rule: RuleRef; minimumSample: number; periodMonths: number } | null; results: ValueResult[]; measurements: Measurement[]; truncated: boolean; modes: (typeof modes[number])[]; canMeasure: boolean; canReview: boolean }
const replacement = rec<Replacement>({ id: guid, value: nul(num), sample: int, periodStart: day, periodEnd: day, reason: long, replacedAt: time })
const result = all(rec<ValueResult>({ measure: one(measures), definition: long, mode: one(modes), unit: one(units), baselineId: nul(guid), baseline: nul(num), baselineSample: nul(int), currentId: nul(guid), current: nul(num), currentSample: nul(int),
  state: one(['COMPARABLE', 'NOT_COMPARABLE', 'NOT_MEASURED', 'TOO_FEW']), delta: nul(num), baselineReplaced: nul(replacement), currentReplaced: nul(replacement) }),
  r => (r.delta !== null) === (r.state === 'COMPARABLE') && (r.state !== 'COMPARABLE' || r.baseline !== null && r.current !== null))
const measurement = all(rec<Measurement>({ id: guid, version: int, measure: one(measures), mode: one(modes), phase: one(phases), periodStart: day, periodEnd: day, raw: rec({ part: nul(int), total: nul(int), samples: nul(arr(int, 500)) }), unit: one(units), value: nul(num), sample: int,
  reference: text, note: nul(long), ruleRevision: int, currentRule: bool, state: one(['RECORDED', 'CONFIRMED', 'REJECTED', 'REPLACED']), actorId: guid, actorIsYou: bool, savedAt: time, reviewedBy: nul(guid), reviewedAt: nul(time), reviewReason: nul(long), canReview: bool,
  replaces: nul(guid), replaceReason: nul(long) }),
  m => (m.state === 'RECORDED') === (m.reviewedBy === null) && (m.state !== 'CONFIRMED' || m.value !== null) && (m.replaces === null) === (m.replaceReason === null))
const value = rec<CustomerValue>({ method: nul(rec({ rule: ruleRef, minimumSample: int, periodMonths: int })), results: arr(result, 32), measurements: arr(measurement, 200), truncated: bool, modes: arr(one(modes), 2), canMeasure: bool, canReview: bool })

const providers = ['ANTHROPIC', 'TEST_EXTRACT'] as const
export const modelSources = ['RULE', 'SERVER_DEFAULT', 'RULE_MODEL_UNAVAILABLE'] as const
export type CopilotStatus = { rule: RuleRef | null; groups: string[]; provider: typeof providers[number] | null; model: string | null; missingSetting: string | null; blocker: string | null; questionsPerHour: number; maxQuestion: number
  // UAT5-COPILOT-MODEL: model is the one in effect, modelSource says why; ruleModel is the choice of the approved rule; models the catalogue of the service.
  modelSource: typeof modelSources[number] | null; ruleModel: string | null; models: string[] }
export type CopilotSource = { group: string; kind: string; title: string; vesselId: string | null; recordedAt: string | null; href: string }
export type CopilotAnswer = { status: 'ANSWER' | 'ABSTAIN' | 'BLOCKED'; provider: typeof providers[number]; model: string | null; claims: { text: string; quotes: { source: number; text: string }[] }[]; sources: CopilotSource[]; recordsUsed: number; recordsLimited: boolean; omitted: boolean
  ruleRevision: number; answeredAt: string; modelSource: typeof modelSources[number] | null }
// A model is in effect exactly when its reason is given, and never for the built-in test service.
const status = all(rec<CopilotStatus>({ rule: nul(ruleRef), groups: codes, provider: nul(one(providers)), model: nul(modelName), missingSetting: nul(text), blocker: nul(text), questionsPerHour: int, maxQuestion: int,
  modelSource: nul(one(modelSources)), ruleModel: nul(modelName), models: arr(modelName, 20) }), s => (s.model === null) === (s.modelSource === null) && (s.model === null || s.provider === 'ANTHROPIC'))
const inside: Check<string> = (v): v is string => typeof v === 'string' && /^\/app\/[\w\-/?=&%.]{1,300}$/.test(v)
const answer = all(rec<CopilotAnswer>({ status: one(['ANSWER', 'ABSTAIN', 'BLOCKED']), provider: one(providers), model: nul(text), claims: arr(rec({ text: long, quotes: arr(rec({ source: int, text: long }), 200) }), 40), recordsUsed: int, recordsLimited: bool, omitted: bool, ruleRevision: int, answeredAt: time, modelSource: nul(one(modelSources)),
  sources: arr(rec<CopilotSource>({ group: text, kind: text, title: text, vesselId: nul(guid), recordedAt: nul(time), href: inside }), 40) }),
  a => (a.model === null) === (a.modelSource === null) && (a.claims.length > 0) === (a.status === 'ANSWER') && (!a.omitted || a.status === 'ABSTAIN') && a.claims.every(c => c.quotes.length > 0 && c.quotes.every(q => q.source < a.sources.length)))

export const knowledgeApi = {
  pulse: async (signal: AbortSignal) => decodeHr(pulse, await request<unknown>('safety-culture-pulse', signal)),
  cards: async (signal: AbortSignal) => decodeHr(cards, await request<unknown>('learning-cards', signal)),
  value: async (signal: AbortSignal) => decodeHr(value, await request<unknown>('customer-value', signal)),
  copilot: async (signal: AbortSignal) => decodeHr(status, await request<unknown>('copilot', signal)),
  // Not a command: nothing is stored, so there is no key that could repeat it.
  ask: async (question: string, ruleId: string, vesselId: string | null, signal: AbortSignal) => {
    const s = await readSession(signal); if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'permission_denied')
    return decodeHr(answer, await request<unknown>('copilot/answers', signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s.csrfToken }, body: JSON.stringify({ question, ruleId, vesselId }) }))
  },
}
export const knowledgeCommand = (path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path, body })
