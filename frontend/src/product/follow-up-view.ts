import { useCallback, useEffect, useState } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { ApiError } from './api'
import { integrationCopyOf } from './integration-definition-view'
import { failureKind, freezeRiskCommand, sendRiskCommand, type RiskAttempt } from './risk-api'
import type { RiskIssue } from './RiskWorkspaceParts'
import { word } from './technical-screens-view'
import { navigateTo } from './app-navigation';

// Words of the owning modules are reused; only new words live in FollowUp_tsx_copy.
const copy = localizedCopy('FollowUp_tsx_copy'), ruleCopy = localizedCopy('RegulatoryScreens_tsx_copy'), fieldCopy = localizedCopy('FieldOps_tsx_copy'), dashboardCopy = localizedCopy('CommandDashboard_tsx_copy'),
  parameterCopy = localizedCopy('Parameter_tsx_copy'), appCopy = localizedCopy('ProductApp_tsx_copy')
export const followUpCopyOf = (language: Locale) => {
  const d = dashboardCopy[language]
  return { ...integrationCopyOf(language), f: copy[language], g: ruleCopy[language], assurance: d.group_ASSURANCE, changeVessel: d.changeVessel, today: appCopy[language].today, prio: fieldCopy[language], priority: fieldCopy[language].priority,
    domain: { OPERATIONS: d.group_OPERATIONS, TECHNICAL: d.group_TECHNICAL, CREW: d.group_CREW, SAFETY: parameterCopy[language].risk_SAFETY, COMPLIANCE: localizedText(language, 'pairs.m_7c1d2e9a4b6f3018') } as Readonly<Record<string, string>>,
    titles: { recommendation: localizedText(language, 'pairs.m_13b0000000000001'), trial: localizedText(language, 'pairs.m_13b0000000000003'), recognition: localizedText(language, 'pairs.m_13b0000000000005') } }
}
export type FollowUpCopy = ReturnType<typeof followUpCopyOf>
export const stateText = (state: string, x: FollowUpCopy) => state === 'CANCELLED' ? x.o.cancelled : state === 'REJECTED' ? x.e.is_REJECTED : Object.hasOwn(x.f, 'st_' + state) ? word(x.f, 'st_', state) : word(x.r, 'st_', state)
export const eventText = (code: string, x: FollowUpCopy) => {
  const names: Readonly<Record<string, string>> = { CREATE: x.i.created, EDIT: x.r.edit, SUBMIT: x.r.submit, APPROVE: x.e.rd_APPROVE, RETURN: x.r.returnAction, REJECT: x.r.reject, WITHDRAW: x.f.withdraw, PLAN: x.f.plan }
  return names[code] ?? word(x.f, 'sp_', code)
}
// What a person can correct, or somebody else has to do, is said in words; every other refusal keeps the general text.
export const refusal = (code: string | null, x: FollowUpCopy) => {
  const names: Readonly<Record<string, string>> = { separation_of_duties: x.f.otherPerson, recommendation_owner_only: x.f.ownerOnly, person_unavailable: x.m.personUnavailable, source_changed: x.f.sourceStale, invalid_due_date: x.f.dateInvalid, recommendation_exists: x.f.exists,
    linked_resource_unavailable: x.r.linkUnavailable, duplicate_code: x.i.duplicateCode, recognition_conflict_declared: x.f.conflictDeclared, invalid_as_of: x.f.dateInvalid }
  return code !== null && Object.hasOwn(names, code) ? names[code] : null
}

export function useOffline() {
  const [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  return offline
}
// One address reader for the pages of this package: navigation inside the page keeps the app loaded, everything else is a normal page change.
export function usePageRoute<T>(inside: RegExp, read: (location: { pathname: string; search: string }) => T) {
  const [route, setRoute] = useState(() => read(window.location))
  useEffect(() => { const pop = () => setRoute(read(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [read])
  const go = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (inside.test(target)) { window.history.pushState(null, '', target); setRoute(read(window.location)) } else navigateTo(target)
  }, [inside, read])
  return [route, go] as const
}
// A frozen command keeps its Idempotency-Key and body until its outcome is known.
export function useCommand(csrf: string | null | undefined, onSaved: (answer: unknown) => void) {
  const [busy, setBusy] = useState(false), [issue, setIssue] = useState<{ kind: RiskIssue; code: string | null }>({ kind: null, code: null }), [pending, setPending] = useState<RiskAttempt | null>(null)
  const execute = async (frozen: RiskAttempt) => {
    if (!csrf) return
    setBusy(true); setPending(frozen); setIssue({ kind: null, code: null })
    try { onSaved(await sendRiskCommand<unknown>(frozen, csrf, new AbortController().signal)); setPending(null) }
    catch (error) { const kind = failureKind(error); setIssue({ kind, code: error instanceof ApiError ? error.code : null }); if (kind !== 'offline') setPending(null) }
    finally { setBusy(false) }
  }
  return { busy, issue, pending: issue.kind === 'offline' ? pending : null, retry: () => { if (pending) void execute(pending) }, clear: () => { setPending(null); setIssue({ kind: null, code: null }) },
    send: (method: 'POST' | 'PUT', path: string, body: unknown, scope: string) => void execute(freezeRiskCommand(method, path, body, scope)) }
}
export type Commander = ReturnType<typeof useCommand>
