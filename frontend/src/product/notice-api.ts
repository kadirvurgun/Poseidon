import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'

// UAT4-NOTIFY (58.01 Rev3 PL-S08, PL-045): the signed-in person's own in-app notices. Closed wire decoding: an unknown topic or
// record kind, or a link outside the application, is a contract failure and is never shown as a clickable notice.
type S = components['schemas']
export type InboxNotice = S['InboxNoticeDto']
export type InboxNoticePage = S['InboxNoticePageDto']

export const noticeTopics = ['RECORD_RETURNED', 'RECORD_APPROVED', 'RECORD_REJECTED', 'TASK_ASSIGNED', 'DUE_SOON', 'DUE_OVERDUE', 'DUE_REVIEW', 'DUE_ESCALATED',
  // RAD-008-S2: an intervention of the remote operation queue that is overdue or passed on to the person.
  'INTERVENTION_OVERDUE', 'INTERVENTION_ESCALATED'] as const
export const noticeKinds = ['TENANT_DEFINITION', 'WORKFLOW_DEFINITION', 'WORKFLOW_SETTING', 'RISK_METHOD', 'RISK_TEMPLATE', 'RISK_ASSESSMENT', 'REWARD_DEFINITION',
  'REWARD_REVIEW', 'REWARD_APPEAL', 'WORK_PERMIT', 'SAFETY_EVENT', 'SAFETY_INVESTIGATION', 'MOC', 'INTEGRATION_DEFINITION', 'HR_LEAVE_REQUEST', 'HR_CONTRACT',
  'HR_PLACEMENT', 'HR_EXIT_PLAN', 'HR_TRANSFER', 'HR_SHIFT_ROSTER', 'WORKFLOW_TASK', 'VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL', 'TRAINING_PLAN_ITEM', 'REMOTE_INTERVENTION'] as const
export type NoticeTopic = typeof noticeTopics[number]
export type NoticeKind = typeof noticeKinds[number]

const object = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v)
const one = (v: unknown, values: readonly string[]) => typeof v === 'string' && values.includes(v)
const fail = (): never => { throw new ApiError(502, 'invalid_notice_contract') }
const time = (v: unknown) => typeof v === 'string' && !Number.isNaN(Date.parse(v))
// Same rule as the server: one in-app path, never another origin.
export const safeHref = (v: unknown): v is string => typeof v === 'string' && v.length <= 300 && v.startsWith('/app/') && !v.startsWith('//') &&
  !v.includes('\\') && !v.includes('://') && /^[\x21-\x7e]+$/.test(v)

export function decodeNotice(v: unknown): InboxNotice {
  if (!object(v) || !isGuid(v.id) || !one(v.topic, noticeTopics) || !one(v.recordKind, noticeKinds) || typeof v.masked !== 'boolean' || !time(v.createdAt) ||
    v.readAt !== null && !time(v.readAt) || typeof v.version !== 'number' || typeof v.mandatory !== 'boolean' ||
    v.dueDate !== null && (typeof v.dueDate !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(v.dueDate))) fail()
  const n = v as unknown as InboxNotice
  // A masked notice names no record and offers no link; an unmasked one always has both.
  if (n.masked ? n.recordId !== null || n.recordState !== null || n.href !== null : !isGuid(n.recordId) || typeof n.recordState !== 'string' || !safeHref(n.href)) fail()
  return n
}

export function decodeNoticePage(v: unknown): InboxNoticePage {
  if (!object(v) || !Array.isArray(v.items) || typeof v.hasMore !== 'boolean' || typeof v.unreadCount !== 'number' || !Number.isSafeInteger(v.unreadCount) ||
    v.unreadCount < 0 || typeof v.offset !== 'number' || v.delivery !== 'InAppOnly') fail()
  const page = v as unknown as InboxNoticePage
  return { ...page, items: page.items.map(decodeNotice) }
}

export const noticeApi = {
  list: async (signal: AbortSignal, unread = false) => decodeNoticePage(await request<unknown>(`me/notices${unread ? '?unread=true' : ''}`, signal)),
  markRead: async (id: string, csrf: string, signal: AbortSignal, key: string = crypto.randomUUID()) => {
    if (!isGuid(id)) throw new ApiError(400, 'invalid_context')
    return decodeNotice(await request<unknown>(`me/notices/${encodeURIComponent(id)}/read`, signal,
      { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: '{}' }))
  },
}
