import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import { ApiError } from './api'
import { failureKind } from './EntityWorkspace'
import { anyReader } from './due-notice-api'

// Words the reminder pages share; what another screen already says keeps that screen's one translation.
const own = localizedCopy('DueNotices_tsx_copy'), list = localizedCopy('TrainingTypeWorkspace_tsx_copy'), states = localizedCopy('SafetyRecords_tsx_copy'), roles = localizedCopy('UserAdmin_tsx_copy'),
  rules = localizedCopy('CompanyRules_tsx_copy'), parameter = localizedCopy('Parameter_tsx_copy'), analytics = localizedCopy('Analytics_tsx_copy'), config = localizedCopy('ConfigReports_tsx_copy')
export const dueNoticeCopy = (language: Locale) => {
  const l = list[language], s = states[language], p = parameter[language], r = rules[language]
  return { ...own[language], eyebrow: l.eyebrow, editTitle: l.editTitle, backToList: l.backToList, save: l.save, reason: l.reason, status: l.colStatus, empty: l.empty, forbidden: l.forbidden, notFound: l.notFound,
    loadError: l.loadError, versionConflict: l.versionConflict, validation: l.validation, st_DRAFT: s.st_DRAFT, st_APPROVED: s.st_APPROVED, st_SUPERSEDED: s.st_SUPERSEDED, st_WITHDRAWN: s.st_WITHDRAWN,
    yes: p.yes, no: p.no, revision: p.revision, loading: p.loading, ownDraft: r.ownDraft, fictional: r.fictional, history: config[language].history, vessel: analytics[language].vessel, roles: roles[language], rules: r }
}
export type DueNoticeCopy = ReturnType<typeof dueNoticeCopy>
const pick = (from: object, key: string) => { const v = (from as Readonly<Record<string, unknown>>)[key]; return typeof v === 'string' ? v : null }
export const word = (c: DueNoticeCopy, key: string) => pick(c, key) ?? key.replace(/^[a-z]+_/, '')
export const fill = (value: string, parts: Readonly<Record<string, string | number>>) => value.replace(/\{\{(\w+)\}\}/g, (all, key: string) => String(parts[key] ?? all))
export const roleName = (c: DueNoticeCopy, role: string | null) => role === null ? '—' : role === anyReader ? c.anyone : pick(c.roles, 'bundle_' + role) ?? role
export const detailName = (c: DueNoticeCopy, detail: string | null) => detail === null ? null : detail === 'ENDORSEMENT' ? c.endorsement : detail === 'INTERVAL_NOT_SET' ? c.intervalNotSet : detail === 'UNREADABLE' ? c.unreadableRecord : pick(c.rules, 'ar_' + detail) ?? detail
// What the server can claim: an in-app notice is in the inbox, an e-mail was accepted by the mail server. Neither says that somebody read it.
export const deliveryName = (c: DueNoticeCopy, channel: string, state: string) => state === 'SENT' && channel === 'IN_APP' ? c.ds_IN_APP_SENT : word(c, 'ds_' + state)
export const stepName = (c: DueNoticeCopy, step: string) => step === 'REVIEW' ? c.needsReview : step === 'OVERDUE' ? c.overdue : fill(c.daysBefore, { days: step.slice(1) })
export const when = (iso: string) => formatInstant(iso)
// A due date is a calendar day, not an instant: it never moves with the reader's time zone.
export const day = (iso: string, language: Locale) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', dateStyle: 'medium' })
export const asApiError = (error: unknown) => error instanceof ApiError ? error : null
export function dueNoticeFailure(c: DueNoticeCopy, error: ApiError | null) {
  if (error?.code === 'separation_of_duties') return c.ownDraft
  if (error?.code === 'rule_identity_immutable') return c.sourceFixed
  if (error?.code === 'mandatory_notice') return c.mandatoryRefused
  if (error?.status === 400 || error?.status === 422) return c.validation
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
