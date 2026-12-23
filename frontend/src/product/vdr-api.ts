import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'

// PS-VDR-AN-01 Phase 1 (test-po/5): VDR device profile and annual test, the preservation task of a safety event, package integrity
// records, the derived timeline and the human review. Closed server shapes only (GET/POST /api/v1/vdr/*). POSEIDON never commands
// the device and never receives a raw package or audio: a package is a digest and a reference to where it is kept on board.
export const deviceStatuses = ['VDR', 'S_VDR', 'NONE', 'UNKNOWN'] as const
export const applicabilities = ['REQUIRED', 'OUT_OF_SCOPE', 'DOCUMENTED_EXEMPTION', 'REVIEW_REQUIRED'] as const
export const supports = ['PRESENT', 'ABSENT', 'UNVERIFIED'] as const
export const testResults = ['PASSED', 'FAILED', 'UNKNOWN'] as const
export const taskStates = ['ASSESSMENT', 'AWAITING_CONFIRMATION', 'CONFIRMATION_REPORTED', 'CONFIRMATION_VERIFIED', 'NOT_PRESERVED', 'NOT_APPLICABLE'] as const
export const statementKinds = ['CONFIRM_NEED', 'REPORT', 'VERIFY', 'RETURN', 'NOT_PRESERVED', 'NOT_APPLICABLE', 'EXCEPTION_REVIEW'] as const
export const packageStates = ['QUEUED', 'VERIFYING', 'QUARANTINED', 'READY_FOR_REVIEW', 'REFERENCE_ONLY'] as const
export const reviewStates = ['DRAFT', 'SUBMITTED', 'VERIFIED', 'RETURNED'] as const
export const entrySources = ['TUG_LOG', 'MASTER_STATEMENT', 'JOB_SUMMARY', 'WITNESS_STATEMENT', 'OTHER'] as const
export const timeQualities = ['EXACT', 'APPROXIMATE', 'UNKNOWN'] as const
export const dueStates = ['NOT_APPLICABLE', 'DEVICE_UNKNOWN', 'DUE_DATE_UNKNOWN', 'OVERDUE', 'DUE_SOON', 'PLANNED', 'NO_DEVICE'] as const

const any: Check<string> = (v): v is string => typeof v === 'string' && v.length <= 4096
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const num: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v)
const long: Check<number> = (v): v is number => typeof v === 'number' && Number.isSafeInteger(v)

export type Channel = { channel: string; support: typeof supports[number] }
const channel = rec<Channel>({ channel: text, support: one(supports) })
export type Device = { id: string; revision: number; version: number; deviceStatus: typeof deviceStatuses[number]; statusReason: string | null; statusSourceDate: string | null
  equipmentId: string | null; manufacturer: string | null; model: string | null; serialNo: string | null; installedOn: string | null; fileProfile: string | null; profileVersion: string | null
  channels: Channel[]; maintenancePlanRef: string | null; applicability: typeof applicabilities[number]; applicabilityBasis: string | null; exemptionRef: string | null
  applicabilityBy: string | null; applicabilityAt: string | null; missing: string[]; automaticReading: boolean; savedBy: string; savedAt: string; provenance: string }
const device = rec<Device>({ id: guid, revision: int, version: int, deviceStatus: one(deviceStatuses), statusReason: nul(any), statusSourceDate: nul(day), equipmentId: nul(guid),
  manufacturer: nul(text), model: nul(text), serialNo: nul(text), installedOn: nul(day), fileProfile: nul(text), profileVersion: nul(text), channels: arr(channel, 40),
  maintenancePlanRef: nul(text), applicability: one(applicabilities), applicabilityBasis: nul(any), exemptionRef: nul(text), applicabilityBy: nul(guid), applicabilityAt: nul(time),
  missing: arr(text, 20), automaticReading: bool, savedBy: guid, savedAt: time, provenance: text })
export type Test = { id: string; testedOn: string; result: typeof testResults[number]; organisation: string | null; certificateNo: string | null; evidenceRef: string | null
  validityBasis: string | null; certificateState: 'MISSING' | 'DECLARED'; technicalReviewRequired: boolean; actorId: string; savedAt: string }
const test = rec<Test>({ id: guid, testedOn: day, result: one(testResults), organisation: nul(text), certificateNo: nul(text), evidenceRef: nul(text), validityBasis: nul(any),
  certificateState: one(['MISSING', 'DECLARED']), technicalReviewRequired: bool, actorId: guid, savedAt: time })
export type TestTask = { id: string; period: string; dueOn: string | null; state: string; createdAt: string }
const testTask = rec<TestTask>({ id: guid, period: text, dueOn: nul(day), state: text, createdAt: time })
export type DeviceView = { vesselId: string; vesselName: string; device: Device | null; tests: Test[]; openTestTask: TestTask | null; testDueState: typeof dueStates[number]
  canEdit: boolean; canAssess: boolean; channels: string[]; audioChannels: string[]; methods: string[] }
const deviceView = rec<DeviceView>({ vesselId: guid, vesselName: text, device: nul(device), tests: arr(test, 200), openTestTask: nul(testTask), testDueState: one(dueStates),
  canEdit: bool, canAssess: bool, channels: arr(text, 40), audioChannels: arr(text, 10), methods: arr(text, 20) })
export type FleetRow = { vesselId: string; vesselName: string; kind: string; deviceStatus: string; applicability: string; lastTestedOn: string | null; lastResult: string | null
  nextTestDue: string | null; testDueState: typeof dueStates[number]; openTasks: number; missingCount: number }
const fleetRow = rec<FleetRow>({ vesselId: guid, vesselName: text, kind: text, deviceStatus: text, applicability: text, lastTestedOn: nul(day), lastResult: nul(text), nextTestDue: nul(day),
  testDueState: one(dueStates), openTasks: int, missingCount: int })
export type Fleet = { items: FleetRow[]; canEdit: boolean }
const fleet = rec<Fleet>({ items: arr(fleetRow, 2000), canEdit: bool })

export type Statement = { id: string; seq: number; kind: string; fromState: string; toState: string; occurredAtSource: string | null; occurredAtUtc: string | null; method: string | null
  evidenceRef: string | null; reason: string | null; alternativeSource: string | null; actorId: string; savedAt: string }
const statement = rec<Statement>({ id: guid, seq: int, kind: one(statementKinds), fromState: text, toState: one(taskStates), occurredAtSource: nul(text), occurredAtUtc: nul(time), method: nul(text),
  evidenceRef: nul(text), reason: nul(any), alternativeSource: nul(any), actorId: guid, savedAt: time })
export type Task = { id: string; deviceId: string | null; state: typeof taskStates[number]; attemptNo: number; previousTaskId: string | null; policyRef: string | null; openReason: string
  openedBy: string; openedAt: string; assigneeId: string | null; dueAt: string | null; revision: number; exceptionReviewed: boolean; statements: Statement[]; allowed: string[] }
const task = rec<Task>({ id: guid, deviceId: nul(guid), state: one(taskStates), attemptNo: int, previousTaskId: nul(guid), policyRef: nul(text), openReason: any, openedBy: guid, openedAt: time,
  assigneeId: nul(guid), dueAt: nul(time), revision: int, exceptionReviewed: bool, statements: arr(statement, 200), allowed: arr(one(statementKinds), 10) })
export type Copy = { id: string; packageId: string; mappingRevision: string; channels: string[]; state: 'OPEN' | 'SEALED'; chunkCount: number; chunks: number[]; sampleCount: number
  unmappedCount: number; contentHash: string | null; version: number; createdAt: string; sealedAt: string | null }
const copy = rec<Copy>({ id: guid, packageId: guid, mappingRevision: text, channels: arr(text, 40), state: one(['OPEN', 'SEALED']), chunkCount: int, chunks: arr(int, 10000), sampleCount: int,
  unmappedCount: int, contentHash: nul(text), version: int, createdAt: time, sealedAt: nul(time) })
export type Package = { id: string; deviceId: string; sha256: string; sourceSha256: string | null; hashBasis: string; byteCount: number; contentClass: string; format: string
  sourceVersion: string | null; rangeFrom: string | null; rangeTo: string | null; scanResult: string; state: typeof packageStates[number]; errorCode: string | null; onboardOnly: boolean
  receivedBy: string; receivedAt: string; copies: Copy[]; intake: string | null }
const pkg = rec<Package>({ id: guid, deviceId: guid, sha256: text, sourceSha256: nul(text), hashBasis: text, byteCount: int, contentClass: text, format: text, sourceVersion: nul(text),
  rangeFrom: nul(text), rangeTo: nul(text), scanResult: text, state: one(packageStates), errorCode: nul(text), onboardOnly: bool, receivedBy: guid, receivedAt: time, copies: arr(copy, 50), intake: nul(text) })
export type Entry = { id: string; source: string; tugJobId: string | null; sourceTime: string | null; utc: string | null; timeQuality: string; observation: string; value: number | null
  unit: string | null; evidenceRef: string | null; actorId: string; savedAt: string }
const entry = rec<Entry>({ id: guid, source: one(entrySources), tugJobId: nul(guid), sourceTime: nul(text), utc: nul(time), timeQuality: one(timeQualities), observation: any, value: nul(num),
  unit: nul(text), evidenceRef: nul(text), actorId: guid, savedAt: time })
export type TugLink = { id: string; tugJobId: string; jobNumber: string | null; tugVesselId: string | null; tugName: string | null; reason: string; linkedAt: string }
const tugLink = rec<TugLink>({ id: guid, tugJobId: guid, jobNumber: nul(text), tugVesselId: nul(guid), tugName: nul(text), reason: any, linkedAt: time })
export type TimeRule = { copyId: string; correctionSeconds: number; basis: string }
const timeRule = rec<TimeRule>({ copyId: guid, correctionSeconds: long, basis: any })
export type Review = { id: string; revision: number; previousId: string | null; state: typeof reviewStates[number]; copyIds: string[]; timeRules: TimeRule[]; gaps: string[]; observations: string
  limitations: string | null; hash: string; version: number; authorId: string; createdAt: string; submittedAt: string | null; reviewerId: string | null; decidedAt: string | null
  decisionReason: string | null; stale: boolean }
const review = rec<Review>({ id: guid, revision: int, previousId: nul(guid), state: one(reviewStates), copyIds: arr(guid, 50), timeRules: arr(timeRule, 50), gaps: arr(any, 100), observations: any,
  limitations: nul(any), hash: text, version: int, authorId: guid, createdAt: time, submittedAt: nul(time), reviewerId: nul(guid), decidedAt: nul(time), decisionReason: nul(any), stale: bool })
// Phases 2-3 (G22): an automatic intake of an onboard export and its human decision. Acceptance for review is not verification.
export const intakeStates = ['AUTO_RECEIVED_UNREVIEWED', 'HUMAN_REVIEWED', 'REJECTED', 'QUARANTINED'] as const
export type Intake = { id: string; caseId: string; vesselId: string; vesselName: string; eventNo: string; state: typeof intakeStates[number]; errorCode: string | null; packageId: string | null
  copyId: string | null; sampleCount: number; excludedCount: number; byteCount: number; sha256: string; receivedAt: string; receivedByMe: boolean; decidedAt: string | null
  decisionNote: string | null; version: number; canDecide: boolean }
const intake = rec<Intake>({ id: guid, caseId: guid, vesselId: guid, vesselName: text, eventNo: text, state: one(intakeStates), errorCode: nul(text), packageId: nul(guid), copyId: nul(guid),
  sampleCount: int, excludedCount: int, byteCount: int, sha256: text, receivedAt: time, receivedByMe: bool, decidedAt: nul(time), decisionNote: nul(any), version: int, canDecide: bool })
const intakeList = rec<{ items: Intake[]; automaticIntake: boolean }>({ items: arr(intake, 500), automaticIntake: bool })
export type Rights = { openTask: boolean; report: boolean; verify: boolean; reviewException: boolean; import: boolean; draft: boolean; reviewDecide: boolean; readTimeline: boolean }
const rights = rec<Rights>({ openTask: bool, report: bool, verify: bool, reviewException: bool, import: bool, draft: bool, reviewDecide: bool, readTimeline: bool })
export type Case = { caseId: string; vesselId: string; eventNo: string; state: string; category: string | null; restricted: boolean; device: Device | null; tasks: Task[]; packages: Package[]
  entries: Entry[]; tugLinks: TugLink[]; reviews: Review[]; rights: Rights; automaticIntake: boolean; aiSummary: boolean; intakes: Intake[] }
const case0 = rec<Case>({ caseId: guid, vesselId: guid, eventNo: text, state: text, category: nul(text), restricted: bool, device: nul(device), tasks: arr(task, 50), packages: arr(pkg, 100),
  entries: arr(entry, 2000), tugLinks: arr(tugLink, 50), reviews: arr(review, 50), rights, automaticIntake: bool, aiSummary: bool, intakes: arr(intake, 200) })
export type CaseRow = { caseId: string; vesselId: string; vesselName: string; eventNo: string; state: string; category: string | null; restricted: boolean; taskState: string | null
  packages: number; reviewState: string | null }
const caseRow = rec<CaseRow>({ caseId: guid, vesselId: guid, vesselName: text, eventNo: text, state: text, category: nul(text), restricted: bool, taskState: nul(text), packages: int, reviewState: nul(text) })
const caseList = rec<{ items: CaseRow[] }>({ items: arr(caseRow, 1000) })
export type TimelineRow = { kind: 'SAMPLE' | 'ENTRY'; sourceId: string; source: string; channel: string | null; utc: string | null; sourceTime: string | null; offsetMinutes: number | null
  timeQuality: string; value: number | null; text: string | null; unit: string | null; quality: string; tugJobId: string | null; evidenceRef: string | null; intake: typeof intakeStates[number] | null }
const timelineRow = rec<TimelineRow>({ kind: one(['SAMPLE', 'ENTRY']), sourceId: guid, source: text, channel: nul(text), utc: nul(time), sourceTime: nul(text), offsetMinutes: nul(long),
  timeQuality: text, value: nul(num), text: nul(any), unit: nul(text), quality: text, tugJobId: nul(guid), evidenceRef: nul(text), intake: nul(one(intakeStates)) })
export type Timeline = { caseId: string; fromUtc: string; toUtc: string; items: TimelineRow[]; nextCursor: string | null; unresolved: TimelineRow[]; summaries: TimelineRow[]; exactOrdering: boolean; gaps: string[] }
const timeline = rec<Timeline>({ caseId: guid, fromUtc: time, toUtc: time, items: arr(timelineRow, 100), nextCursor: nul(text), unresolved: arr(timelineRow, 500), summaries: arr(timelineRow, 500),
  exactOrdering: bool, gaps: arr(text, 50) })
export type DashboardTask = { taskId: string; caseId: string; vesselId: string; vesselName: string; eventNo: string; state: string; openedAt: string; assigneeId: string | null }
const dashboardTask = rec<DashboardTask>({ taskId: guid, caseId: guid, vesselId: guid, vesselName: text, eventNo: text, state: text, openedAt: time, assigneeId: nul(guid) })
export type Dashboard = { awaitingPreservation: number; notPreserved: number; verified: number; needingPreservation: number; verifiedRatio: number | null; testsDue: number; testsDateUnknown: number
  transferProblems: number; technicalReviews: number; asOf: string; waiting: DashboardTask[]; exceptions: DashboardTask[] }
const dashboard = rec<Dashboard>({ awaitingPreservation: int, notPreserved: int, verified: int, needingPreservation: int, verifiedRatio: nul(num), testsDue: int, testsDateUnknown: int,
  transferProblems: int, technicalReviews: int, asOf: time, waiting: arr(dashboardTask, 500), exceptions: arr(dashboardTask, 500) })

const q = (vesselId: string) => `vesselId=${encodeURIComponent(vesselId)}`
export const readFleet = async (signal: AbortSignal) => decodeHr(fleet, await request<unknown>('vdr/fleet', signal))
export const readDevice = async (vesselId: string, signal: AbortSignal) => decodeHr(deviceView, await request<unknown>(`vdr/device?${q(vesselId)}`, signal), v => v.vesselId === vesselId)
export const readCases = async (signal: AbortSignal) => decodeHr(caseList, await request<unknown>('vdr/cases', signal))
export const readCase = async (vesselId: string, caseId: string, signal: AbortSignal) =>
  decodeHr(case0, await request<unknown>(`vdr/cases/${encodeURIComponent(caseId)}?${q(vesselId)}`, signal), c => c.caseId === caseId && c.vesselId === vesselId)
export const readTimeline = async (vesselId: string, caseId: string, fromUtc: string, toUtc: string, cursor: string | null, signal: AbortSignal) =>
  decodeHr(timeline, await request<unknown>(`vdr/timeline?${q(vesselId)}&caseId=${encodeURIComponent(caseId)}&fromUtc=${encodeURIComponent(fromUtc)}&toUtc=${encodeURIComponent(toUtc)}` +
    (cursor ? `&cursor=${encodeURIComponent(cursor)}` : ''), signal), t => t.caseId === caseId)
export const readDashboard = async (signal: AbortSignal) => decodeHr(dashboard, await request<unknown>('vdr/dashboard', signal))

const post = async <T,>(check: Check<T>, path: string, vesselId: string, body: unknown, csrf: string, key: string) =>
  decodeHr(check, await request<unknown>(`vdr/${path}?${q(vesselId)}`, new AbortController().signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) }))

export type DeviceCommand = { expectedVersion: number | null; deviceStatus: string; statusReason: string | null; statusSourceDate: string | null; equipmentId: string | null
  manufacturer: string | null; model: string | null; serialNo: string | null; installedOn: string | null; fileProfile: string | null; profileVersion: string | null; channels: Channel[]
  maintenancePlanRef: string | null }
export const saveDevice = (vesselId: string, body: DeviceCommand, csrf: string, key: string) => post(deviceView, 'device', vesselId, body, csrf, key)
export const assessApplicability = (vesselId: string, body: { expectedVersion: number; state: string; basis: string | null; exemptionRef: string | null }, csrf: string, key: string) =>
  post(deviceView, 'device/applicability', vesselId, body, csrf, key)
export const planTest = (vesselId: string, body: { id: string; period: string; dueOn: string | null }, csrf: string, key: string) => post(deviceView, 'device/test-tasks', vesselId, body, csrf, key)
export const recordTest = (vesselId: string, body: { id: string; testedOn: string; result: string; organisation: string | null; certificateNo: string | null; evidenceRef: string | null; validityBasis: string | null },
  csrf: string, key: string) => post(deviceView, 'device/tests', vesselId, body, csrf, key)
export const openTask = (vesselId: string, caseId: string, body: { id: string; deviceId: string | null; policyRef: string | null; reason: string; assigneeId: null; dueAt: null }, csrf: string, key: string) =>
  post(case0, `cases/${encodeURIComponent(caseId)}/tasks`, vesselId, body, csrf, key)
export type StatementCommand = { id: string; expectedRevision: number; kind: string; occurredAt: string | null; method: string | null; evidenceRef: string | null; reason: string | null; alternativeSource: string | null }
export const addStatement = (vesselId: string, taskId: string, body: StatementCommand, csrf: string, key: string) => post(case0, `tasks/${encodeURIComponent(taskId)}/statements`, vesselId, body, csrf, key)
export type PackageCommand = { id: string; deviceId: string; sha256: string; sourceSha256: string | null; byteCount: number; contentClass: string; format: string; sourceVersion: string | null
  rangeFrom: string | null; rangeTo: string | null; scanResult: string; localRef: string; reason: string }
export const registerPackage = (vesselId: string, caseId: string, body: PackageCommand, csrf: string, key: string) => post(case0, `cases/${encodeURIComponent(caseId)}/packages`, vesselId, body, csrf, key)
export type EntryCommand = { id: string; source: string; tugJobId: string | null; sourceTime: string | null; timeQuality: string; observation: string; value: number | null; unit: string | null; evidenceRef: string | null }
export const addEntry = (vesselId: string, caseId: string, body: EntryCommand, csrf: string, key: string) => post(case0, `cases/${encodeURIComponent(caseId)}/entries`, vesselId, body, csrf, key)
/** G05 steps 2-3 after receipt: record the scan result of a package still being checked, or the class of an UNKNOWN content. */
export const checkPackage = (vesselId: string, caseId: string, body: { packageId: string; scanResult: string | null; contentClass: string | null }, csrf: string, key: string) =>
  post(case0, `cases/${encodeURIComponent(caseId)}/package-checks`, vesselId, body, csrf, key)
export const linkTugJob = (vesselId: string, caseId: string, body: { id: string; tugJobId: string; reason: string }, csrf: string, key: string) =>
  post(case0, `cases/${encodeURIComponent(caseId)}/tug-links`, vesselId, body, csrf, key)
export const saveReview = (vesselId: string, caseId: string, body: { id: string; expectedVersion: number | null; copyIds: string[]; timeRules: TimeRule[]; gaps: string[]; observations: string; limitations: string | null },
  csrf: string, key: string) => post(case0, `cases/${encodeURIComponent(caseId)}/reviews`, vesselId, body, csrf, key)
export const decideReview = (vesselId: string, reviewId: string, body: { expectedVersion: number; decision: string; reason: string | null }, csrf: string, key: string) =>
  post(case0, `reviews/${encodeURIComponent(reviewId)}/decision`, vesselId, body, csrf, key)

/** A digest is 64 hex characters (SHA-256), compared without case. */
export const isSha256 = (v: string) => /^[0-9a-fA-F]{64}$/.test(v.trim())
/** A source time names its zone (Z or ±hh:mm); a time without a zone is accepted but never placed on the UTC line. */
export const hasZone = (v: string) => /(Z|[+-]\d{2}:\d{2})$/.test(v.trim())

// ---- PS-VDR-AN-01 phases 2-3 (G22, opened by the product owner 23.12.2026; expert verification pending) ----
export type SettingContent = { automaticIntake: boolean; aiSummary: boolean; aiObservationText: boolean; intakeConsentRef: string | null }
const settingContent = rec<SettingContent>({ automaticIntake: bool, aiSummary: bool, aiObservationText: bool, intakeConsentRef: nul(text) })
export const settingStates = ['PROPOSED', 'APPROVED', 'SUPERSEDED', 'REJECTED', 'WITHDRAWN'] as const
export type SettingRevision = { id: string; revision: number; version: number; state: typeof settingStates[number]; content: SettingContent | null; hash: string; proposalReason: string
  proposedAt: string; proposedByMe: boolean; decidedAt: string | null; decisionReason: string | null; decidedByMe: boolean; canApprove: boolean; canReject: boolean; canWithdraw: boolean
  approveBlockedReason: string | null }
const settingRevision = rec<SettingRevision>({ id: guid, revision: int, version: int, state: one(settingStates), content: nul(settingContent), hash: text, proposalReason: any, proposedAt: time,
  proposedByMe: bool, decidedAt: nul(time), decisionReason: nul(any), decidedByMe: bool, canApprove: bool, canReject: bool, canWithdraw: bool, approveBlockedReason: nul(text) })
export type Settings = { effective: SettingContent; approved: SettingRevision | null; pending: SettingRevision | null; history: SettingRevision[]; canPropose: boolean; canApprove: boolean
  aiBlocker: string | null; maxIntakeBytes: number }
const settings0 = rec<Settings>({ effective: settingContent, approved: nul(settingRevision), pending: nul(settingRevision), history: arr(settingRevision, 20), canPropose: bool, canApprove: bool,
  aiBlocker: nul(text), maxIntakeBytes: int })
export const aiStatuses = ['ANSWER', 'INCOMPLETE', 'BLOCKED', 'EMPTY'] as const
export const aiLabel = 'AI_DRAFT_NOT_A_SAFETY_ASSESSMENT'
export type AiCitation = { sourceId: string; kind: 'SAMPLES' | 'ENTRY'; source: string; channel: string | null; fromUtc: string | null; toUtc: string | null; intake: string | null }
const aiCitation = rec<AiCitation>({ sourceId: guid, kind: one(['SAMPLES', 'ENTRY']), source: text, channel: nul(text), fromUtc: nul(time), toUtc: nul(time), intake: nul(text) })
export type AiSummary = { status: typeof aiStatuses[number]; label: typeof aiLabel; provider: string; model: string | null; text: string; citations: AiCitation[]; rowsSent: number
  rowsWithheld: number; observationTextSent: boolean; unreviewedIncluded: boolean; partial: boolean; incompleteReason: 'CUT' | 'UNCITED' | null; answeredAt: string }
const aiSummary0 = rec<AiSummary>({ status: one(aiStatuses), label: (v): v is typeof aiLabel => v === aiLabel, provider: text, model: nul(text), text: (v): v is string => typeof v === 'string' && v.length <= 40000,
  citations: arr(aiCitation, 40), rowsSent: int, rowsWithheld: int, observationTextSent: bool, unreviewedIncluded: bool, partial: bool, incompleteReason: nul(one(['CUT', 'UNCITED'])), answeredAt: time })

const postPlain = async <T,>(check: Check<T>, path: string, body: unknown, csrf: string, key: string | null) =>
  decodeHr(check, await request<unknown>(path, new AbortController().signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, ...(key ? { 'Idempotency-Key': key } : {}) }, body: JSON.stringify(body) }))
export const readSettings = async (signal: AbortSignal) => decodeHr(settings0, await request<unknown>('vdr/settings', signal))
export const proposeSetting = (body: { id: string; expectedApprovedVersion: number | null; content: SettingContent; reason: string }, csrf: string, key: string) =>
  postPlain(settingRevision, 'vdr/settings', body, csrf, key)
export const decideSetting = (id: string, body: { expectedVersion: number; contentHash: string; decision: 'APPROVE' | 'REJECT' | 'WITHDRAW'; reason: string }, csrf: string, key: string) =>
  postPlain(settingRevision, `vdr/settings/${encodeURIComponent(id)}/decision`, body, csrf, key)
export const readIntakes = async (signal: AbortSignal) => decodeHr(intakeList, await request<unknown>('vdr/intakes', signal))
export type IntakeCommand = { id: string; deviceId: string; sha256: string; sourceSha256: string | null; contentBase64: string; localRef: string }
export const sendIntake = (vesselId: string, caseId: string, body: IntakeCommand, csrf: string, key: string) =>
  post(intake, `cases/${encodeURIComponent(caseId)}/intakes`, vesselId, body, csrf, key)
export const decideIntake = (vesselId: string, intakeId: string, body: { expectedVersion: number; decision: 'ACCEPT_FOR_REVIEW' | 'REJECT'; note: string | null }, csrf: string, key: string) =>
  post(intake, `intakes/${encodeURIComponent(intakeId)}/decision`, vesselId, body, csrf, key)
/** Phase 3: a draft only. Nothing is stored and nothing changes state; the label is checked on arrival. */
export const askAiSummary = (vesselId: string, caseId: string, language: string, csrf: string) =>
  postPlain(aiSummary0, `vdr/cases/${encodeURIComponent(caseId)}/ai-summary?${q(vesselId)}`, { language }, csrf, null)

/** The onboard export as base64 with its SHA-256 computed here; the server computes it again and quarantines a difference. */
export async function readExport(file: Blob): Promise<{ base64: string; sha256: string; bytes: number }> {
  const buffer = new Uint8Array(await file.arrayBuffer())
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', buffer))
  let binary = ''
  for (let i = 0; i < buffer.length; i += 0x8000) binary += String.fromCharCode(...buffer.subarray(i, i + 0x8000))
  return { base64: btoa(binary), sha256: Array.from(digest, b => b.toString(16).padStart(2, '0')).join(''), bytes: buffer.length }
}
