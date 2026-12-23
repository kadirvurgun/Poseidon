import { personLabel } from '../lib/person-label'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { InputKind, Person, Review, ReviewAction, ReviewCommitment, ReviewState } from './management-review-api'
import { safetyCopyOf } from './safety-screens-view'
import { name, word } from './technical-screens-view'

// Words of the owning modules are reused so that one thing has one name on every screen; only new words live in ManagementReview_tsx_copy.
const reviewCopy = localizedCopy('ManagementReview_tsx_copy'), roleCopy = localizedCopy('UserAdmin_tsx_copy')
export const reviewCopyOf = (language: Locale) => {
  const x = safetyCopyOf(language), m = reviewCopy[language]
  const input: Readonly<Record<InputKind, string>> = { DOCUMENT: m.ik_DOCUMENT, INSPECTION: m.ik_INSPECTION, FINDING: m.ik_FINDING, RISK: x.risks, CHANGE: x.changes, SMS_RECOMMENDATION: m.ik_SMS_RECOMMENDATION }
  return { ...x, m, input, roles: roleCopy[language] }
}
export type ReviewCopy = ReturnType<typeof reviewCopyOf>

export const stateName = (state: ReviewState, x: ReviewCopy) => state === 'CANCELLED' ? x.o.cancelled : state === 'DRAFT' ? x.r.st_DRAFT : state === 'APPROVED' ? x.e.is_APPROVED : state === 'CLOSED' ? x.e.s_CLOSED : x.m[`st_${state}`]
// A text that a person approved is in force as a company record; everything else stays a proposal or a draft.
export const textState = (status: string, x: ReviewCopy) => status === 'DRAFT' ? x.r.st_DRAFT : status === 'DEFERRED' ? x.m.ou_DEFERRED : word(x.e, 'is_', status)
export const commitmentState = (state: ReviewCommitment['state'], x: ReviewCopy) => state === 'CLOSED' || state === 'CANCELLED' || state === 'IN_PROGRESS' ? stateName(state, x) : x.m[`cs_${state}`]
export const actionName = (action: ReviewAction['action'], x: ReviewCopy) => action === 'SUBMIT' ? x.r.submit : action === 'COMPLETE' ? x.e.sk_COMPLETE : action === 'VERIFY' ? x.e.sk_VERIFY : action === 'EVALUATE' ? x.e.sk_EFFECTIVENESS : x.m[`ac_${action}`]
export const outcomeName = (outcome: ReviewAction['outcomes'][number], x: ReviewCopy) => outcome === 'INCONCLUSIVE' ? x.e.e_INCONCLUSIVE : outcome === 'EFFECTIVE' ? x.e.e_EFFECTIVE : outcome === 'NOT_EFFECTIVE' || outcome === 'INEFFECTIVE' ? x.e.e_NOT_EFFECTIVE :
  outcome === 'APPROVED' || outcome === 'RETURNED' || outcome === 'REJECTED' ? word(x.e, 'is_', outcome) : x.m[`ou_${outcome}`]
// Accounts hold no name (52.02): the role and the start of the account number identify a person. A former member keeps the number only.
// UAT2-DEFS-20261207: roles when the server gives them, else "Adı tanımsız kişi"; the short id stays only as a support reference.
export const personName = (id: string, people: readonly Person[], x: ReviewCopy) => personLabel(id, { fallbackLabel: people.find(p => p.id === id)?.roles.map(role => word(x.roles, 'bundle_', role)).join(', ') })
export const agendaName = (key: string, record: Review) => name(key, record.plan?.content.agenda.find(a => a.key === key)?.title)
export const missingName = (code: string, x: ReviewCopy) => {
  const { m } = x, names: Readonly<Record<string, string>> = { meeting_window: `${m.meetingFrom}, ${m.meetingTo}`, chair: m.chair, participants: m.participants, agenda: m.agenda, decision_kind: x.e.actionKind, agenda_key: m.agendaItem,
    statement: m.statement, commitments: m.commitments, conclusion: m.conclusion, summary: m.summary, no_decision_reason: m.noDecisionReason }
  return Object.hasOwn(names, code) ? names[code] : word(m, 'mi_', code)
}
