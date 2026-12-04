import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { InputKind, Person, Review, ReviewState } from './management-review-api'
import { safetyCopyOf } from './safety-screens-view'
import { name, word } from './technical-screens-view'

// Words of the owning modules are reused so that one thing has one name on every screen; only new words live in ManagementReview_tsx_copy.
const reviewCopy = localizedCopy('ManagementReview_tsx_copy'), roleCopy = localizedCopy('UserAdmin_tsx_copy')
export const reviewCopyOf = (language: Locale) => {
  const x = safetyCopyOf(language), m = reviewCopy[language]
  const input: Readonly<Record<InputKind, string>> = { DOCUMENT: m.ik_DOCUMENT, INSPECTION: m.ik_INSPECTION, FINDING: m.ik_FINDING, RISK: x.risks, CHANGE: x.changes }
  return { ...x, m, input, roles: roleCopy[language] }
}
export type ReviewCopy = ReturnType<typeof reviewCopyOf>

export const stateName = (state: ReviewState, x: ReviewCopy) => state === 'CANCELLED' ? x.o.cancelled : state === 'IN_PROGRESS' ? x.m.st_IN_PROGRESS : x.r.st_DRAFT
// Accounts hold no name (52.02): the role and the start of the account number identify a person. A former member keeps the number only.
export const personName = (id: string, people: readonly Person[], x: ReviewCopy) => name(people.find(p => p.id === id)?.roles.map(role => word(x.roles, 'bundle_', role)).join(', '), id.slice(0, 8))
export const agendaName = (key: string, record: Review) => name(key, record.plan?.content.agenda.find(a => a.key === key)?.title)
export const missingName = (code: string, x: ReviewCopy) => {
  const { m } = x, names: Readonly<Record<string, string>> = { meeting_window: `${m.meetingFrom}, ${m.meetingTo}`, chair: m.chair, participants: m.participants, agenda: m.agenda, decision_kind: x.e.actionKind, agenda_key: m.agendaItem,
    statement: m.statement, commitments: m.commitments, conclusion: m.conclusion, summary: m.summary, no_decision_reason: m.noDecisionReason }
  return Object.hasOwn(names, code) ? names[code] : word(m, 'mi_', code)
}
