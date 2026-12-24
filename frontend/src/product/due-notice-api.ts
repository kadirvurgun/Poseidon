import type { components } from '../generated/api'
import type { GridQuery } from '../components/patterns'
import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'

// NP-03: reminder rules for records that fall due, what became of every reminder, and the channels a person chose. Closed wire
// decoding: an unknown source, step or delivery state is a contract failure and is never shown as "sent" or "fine".
type S = components['schemas']
export const dueSources = ['VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL', 'TRAINING_PLAN_ITEM', 'TEMPORARY_MOC'] as const
export const noticeChannels = ['IN_APP', 'EMAIL', 'PUSH'] as const
export const anyReader = 'PERMISSION_HOLDER'
export const ruleStates = ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
export const deliveryStates = ['QUEUED', 'SENT', 'FAILED', 'NOT_CONFIGURED', 'CANCELLED'] as const
export const deliveryErrors = ['smtp_transient', 'smtp_rejected', 'smtp_retries_exhausted', 'not_configured', 'payload_unavailable', 'muted_by_person',
  'address_unavailable', 'recipient_no_access', 'source_changed', 'rule_ended', 'already_told'] as const
export const missingParts = ['name', 'source', 'notify_overdue', 'thresholds', 'recipient_role', 'escalation', 'escalation_late', 'channels', 'mandatory', 'in_app_channel', 'active'] as const
export type DueSource = typeof dueSources[number]
export type NoticeChannelCode = typeof noticeChannels[number]

// Nothing is preset: an unanswered question is null and stays unanswered until a person answers it.
export type DueRuleContent = { name: string | null; source: DueSource | null; thresholdDays: number[]; notifyOverdue: boolean | null; recipientRole: string | null
  escalationRole: string | null; escalateAfterDays: number | null; channels: NoticeChannelCode[]; mandatory: boolean | null; active: boolean | null }
export type DueRule = { id: string; ruleKey: string; revision: number; version: number; state: typeof ruleStates[number]; content: DueRuleContent; hash: string
  missing: typeof missingParts[number][]; actorId: string | null; savedAt: string; provenance: string; approvedBy: string | null; approvedAt: string | null; approvalReason: string | null
  endedAt: string | null; endReason: string | null; canEdit: boolean; canApprove: boolean; canWithdraw: boolean; unreadable: boolean }
// Which day counts as today: the approved company calendar, or UTC without one or with several zones.
export const calendarBases = ['COMPANY_CALENDAR', 'UTC_NO_CALENDAR', 'UTC_SEVERAL_ZONES'] as const
export type DueRules = { items: DueRule[]; sources: string[]; roles: string[]; channels: NoticeChannelCode[]; suggestedThresholds: number[]; canDraft: boolean; canApprove: boolean
  emailState: 'CONFIGURED' | 'NOT_CONFIGURED'; checkRunning: boolean; calendarZone: string; calendarBasis: typeof calendarBases[number]
  lastCheck: { at: string; failedSources: DueSource[]; failed: number } | null }
const emailState = one(['CONFIGURED', 'NOT_CONFIGURED'])
const reason: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const content = rec<DueRuleContent>({ name: nul(text), source: nul(one(dueSources)), thresholdDays: arr(int, 12), notifyOverdue: nul(bool), recipientRole: nul(text), escalationRole: nul(text),
  escalateAfterDays: nul(int), channels: arr(one(noticeChannels), 3), mandatory: nul(bool), active: nul(bool) })
const rule0 = rec<DueRule>({ id: guid, ruleKey: guid, revision: int, version: int, state: one(ruleStates), content, hash: text, missing: arr(one(missingParts), 20), actorId: nul(guid), savedAt: time, provenance: text,
  approvedBy: nul(guid), approvedAt: nul(time), approvalReason: nul(reason), endedAt: nul(time), endReason: nul(reason), canEdit: bool, canApprove: bool, canWithdraw: bool, unreadable: bool })
const rule: Check<DueRule> = (v): v is DueRule => rule0(v) && (v.state !== 'APPROVED' || v.approvedAt !== null && v.approvedBy !== null) && (v.state !== 'DRAFT' || v.approvedAt === null) &&
  (!v.canEdit || v.state === 'DRAFT') && (!v.canApprove || v.state === 'DRAFT' && v.missing.length === 0)
const rules = rec<DueRules>({ items: arr(rule, 500), sources: arr(one(dueSources)), roles: arr(text, 50), channels: arr(one(noticeChannels)), suggestedThresholds: arr(int, 12), canDraft: bool, canApprove: bool, emailState, checkRunning: bool,
  calendarZone: text, calendarBasis: one(calendarBases), lastCheck: nul(rec<NonNullable<DueRules['lastCheck']>>({ at: time, failedSources: arr(one(dueSources)), failed: int })) })
// A rule never has two approved versions.
const oneApproved = (v: DueRules) => { const keys = v.items.filter(r => r.state === 'APPROVED').map(r => r.ruleKey); return new Set(keys).size === keys.length }
export const decodeDueRules = (v: unknown) => decodeHr(rules, v, oneApproved)

export type NoticeDelivery = { id: string; recipientId: string; roles: string[]; channel: NoticeChannelCode; state: typeof deliveryStates[number]; attempts: number
  nextAttemptAt: string | null; completedAt: string | null; errorCode: typeof deliveryErrors[number] | null }
export type DueReminder = { id: string; ruleName: string | null; ruleRevision: number; source: DueSource; detail: string | null; vesselId: string | null; vesselName: string | null; dueDate: string | null
  step: string | null; level: 'PRIMARY' | 'ESCALATION' | 'RULE'; state: 'RAISED' | 'NO_RECIPIENT'; mandatory: boolean; raisedAt: string; deliveries: NoticeDelivery[]
  /** The viewer may not read the record: date, step and detail are left out. */ withheld: boolean }
export type DueReminderPage = { items: DueReminder[]; vessels: { id: string; name: string }[]; offset: number; limit: number; total: number; emailState: 'CONFIGURED' | 'NOT_CONFIGURED' }
const date: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const step: Check<string> = (v): v is string => typeof v === 'string' && /^(?:D\d{1,4}|OVERDUE|REVIEW)$/.test(v)
const delivery = rec<NoticeDelivery>({ id: guid, recipientId: guid, roles: arr(text, 50), channel: one(noticeChannels), state: one(deliveryStates), attempts: int, nextAttemptAt: nul(time), completedAt: nul(time), errorCode: nul(one(deliveryErrors)) })
const reminder0 = rec<DueReminder>({ id: guid, ruleName: nul(text), ruleRevision: int, source: one(dueSources), detail: nul(text), vesselId: nul(guid), vesselName: nul(text), dueDate: nul(date), step: nul(step), level: one(['PRIMARY', 'ESCALATION', 'RULE']),
  state: one(['RAISED', 'NO_RECIPIENT']), mandatory: bool, raisedAt: time, deliveries: arr(delivery, 2000), withheld: bool })
// A withheld reminder says nothing about its record. Otherwise only a reminder to review has no date; one that nobody may read has no delivery.
const reminder: Check<DueReminder> = (v): v is DueReminder => reminder0(v) && (v.withheld ? v.dueDate === null && v.step === null && v.detail === null : v.step !== null && (v.dueDate === null) === (v.step === 'REVIEW')) && (v.state !== 'NO_RECIPIENT' || v.deliveries.length === 0)
const page = rec<DueReminderPage>({ items: arr(reminder, 100), vessels: arr(rec<{ id: string; name: string }>({ id: guid, name: text })), offset: int, limit: int, total: int, emailState })
export const decodeReminderPage = (v: unknown) => decodeHr(page, v)
export function remindersPath(query: GridQuery) {
  const params = new URLSearchParams({ offset: String((query.page - 1) * query.pageSize), limit: String(Math.min(100, query.pageSize)) })
  const { vessel, source, state } = query.filters
  if (guid(vessel)) params.set('vesselId', vessel)
  if (one(dueSources)(source)) params.set('source', source)
  if (one([...deliveryStates, 'NO_RECIPIENT'] as const)(state)) params.set('state', state)
  return `due-notices/deliveries?${params}`
}

// NP-07: mutedPush also knows INBOX (tasks, returned and decided records); pushDevice says whether the person has a registered device at all.
export const pushMutes = [...dueSources, 'INBOX'] as const
export type PushMute = typeof pushMutes[number]
export type NoticePreference = { version: number | null; mutedInApp: DueSource[]; mutedEmail: DueSource[]; sources: DueSource[]; mandatorySources: DueSource[]; emailState: 'CONFIGURED' | 'NOT_CONFIGURED'; emailAddressConfirmed: boolean
  mutedPush: PushMute[]; pushState: 'CONFIGURED' | 'NOT_CONFIGURED'; pushDevice: boolean }
const preference = rec<NoticePreference>({ version: nul(int), mutedInApp: arr(one(dueSources)), mutedEmail: arr(one(dueSources)), sources: arr(one(dueSources)), mandatorySources: arr(one(dueSources)), emailState, emailAddressConfirmed: bool,
  mutedPush: arr(one(pushMutes)), pushState: emailState, pushDevice: bool })
export const decodePreference = (v: unknown) => decodeHr(preference, v)

const post = async (path: string, body: object, csrf: string, key: string, signal: AbortSignal) =>
  request<unknown>(path, signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) })
export type DueRuleCommand = S['DueNoticeRuleCommand']
export const dueNoticeApi = {
  rules: async (signal: AbortSignal) => decodeDueRules(await request<unknown>('due-notices/rules', signal)),
  save: async (body: DueRuleCommand, csrf: string, key: string, signal: AbortSignal) => decodeHr(rule, await post('due-notices/rules', body, csrf, key, signal)),
  decide: async (id: string, body: S['DueNoticeRuleDecisionCommand'], csrf: string, key: string, signal: AbortSignal) =>
    decodeHr(rule, await post(`due-notices/rules/${encodeURIComponent(id)}/decision`, body, csrf, key, signal)),
  reminders: async (query: GridQuery, signal: AbortSignal) => decodeReminderPage(await request<unknown>(remindersPath(query), signal)),
  preferences: async (signal: AbortSignal) => decodePreference(await request<unknown>('me/notice-preferences', signal)),
  savePreferences: async (body: S['NoticePreferenceCommand'], csrf: string, key: string, signal: AbortSignal) => decodePreference(await post('me/notice-preferences', body, csrf, key, signal)),
}

/** "90, 60,30" → [90, 60, 30]; null when a part is not a whole number from 0 to 1095, is repeated, or there are more than twelve. */
export function readThresholds(value: string): number[] | null {
  const parts = value.split(/[,;\s]+/).filter(Boolean)
  if (parts.length > 12 || parts.some(p => !/^\d{1,4}$/.test(p) || Number(p) > 1095)) return null
  const days = parts.map(Number)
  return new Set(days).size === days.length ? days.sort((a, b) => b - a) : null
}
// One row for every version a person can still work with: the draft, the approved version, or the last one of an ended rule.
export const currentRules = (items: readonly DueRule[]) => items.filter(r => r.state === 'DRAFT' || r.state === 'APPROVED' ||
  !items.some(o => o.ruleKey === r.ruleKey && (o.state === 'DRAFT' || o.state === 'APPROVED' || o.revision > r.revision)))
