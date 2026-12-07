import type { ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import type { ApiError } from './api'
import type { Commander } from './follow-up-view'
import { StepProgress } from '../components/patterns'
import './ideas-risk.css'

// IDEAS-RISK (05.12.2026): shared wording, formatting and states of the idea, risk review and action register screens.
export const ideasRiskCopy = localizedCopy('IdeasRisk_tsx_copy')
export type IdeasRiskCopy = (typeof ideasRiskCopy)[Locale]
export const word = (t: IdeasRiskCopy, prefix: string, code: string | null | undefined) => code == null ? t.notRecorded : (t as Record<string, string>)[prefix + code] ?? t.unknownValue

// Dates as the reader's calendar day; instants with the reader's time zone named. No raw ISO text is shown.
export const showDay = (language: string, day: string | null) => day === null ? null : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(day + 'T00:00:00Z'))
export const showInstant = (language: string, instant: string) => instant === '' ? '—'
  : new Intl.DateTimeFormat(language, { year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', timeZoneName: 'short' }).format(new Date(instant))
export const showNumber = (language: string, value: number | null) => value === null ? null : new Intl.NumberFormat(language, { maximumFractionDigits: 2 }).format(value)

const tones: Readonly<Record<string, BadgeTone>> = {
  DRAFT: 'neutral', SUBMITTED: 'info', DEFERRED: 'warning', ACCEPTED: 'success', IMPLEMENTED: 'success', REJECTED: 'danger', WITHDRAWN: 'neutral',
  NOT_APPROVED: 'neutral', INTERVAL_UNSET: 'unknown', CURRENT: 'success', DUE_SOON: 'warning', OVERDUE: 'danger', REVISION_REQUIRED: 'danger',
  OPEN: 'info', COMPLETED: 'warning', VERIFIED: 'success', APPROVED: 'success', IN_REVIEW: 'info', RETURNED: 'warning',
  NOT_ASSESSED: 'unknown', METHOD_UNCONFIGURED: 'unknown', PENDING: 'unknown', EFFECTIVE: 'success', NOT_EFFECTIVE: 'danger', INCONCLUSIVE: 'unknown',
}
export function StatusBadge({ t, prefix, code }: { t: IdeasRiskCopy; prefix: string; code: string }) {
  return <Badge tone={tones[code] ?? 'unknown'} data-state={code}>{word(t, prefix, code)}</Badge>
}

// Loading, refused and failed reads in the shared state language; the data on screen is never claimed saved by these.
export function ReadState({ t, failed, onRetry }: { t: IdeasRiskCopy; failed: ApiError | null; onRetry: () => void }) {
  if (!failed) return <StateMessage kind="loading" title={t.loading}/>
  if (failed.status === 403) return <StateMessage kind="denied" title={t.denied}>{t.deniedText}</StateMessage>
  if (failed.status === 404) return <StateMessage kind="not-found" title={t.notFound}/>
  if (failed.status === 0) return <StateMessage kind="offline" title={t.offline} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.offlineText}</StateMessage>
  return <StateMessage kind="error" title={t.readFailed} supportCode={failed.code} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.readFailedText}</StateMessage>
}

const refusals: readonly string[] = ['separation_of_duties', 'idea_incomplete', 'idea_method_unconfigured', 'idea_unit_changed', 'review_interval_unset', 'version_conflict', 'permission_denied',
  'invalid_state', 'invalid_request', 'company_unavailable', 'linked_resource_unavailable']
// Outcome of a sent command: what happened, whether the entry is kept, what to do next.
export function CommandState({ t, command, offline, onReload }: { t: IdeasRiskCopy; command: Commander; offline: boolean; onReload: () => void }) {
  if (offline) return <StateMessage kind="offline" title={t.offline}>{t.offlineText}</StateMessage>
  if (command.busy) return <StateMessage kind="loading" title={t.saving}/>
  const { kind, code } = command.issue
  if (kind === null) return null
  if (kind === 'offline') return <StateMessage kind="warning" title={t.sendUnknown} actions={<Button onClick={command.retry}>{t.retry}</Button>}>{t.sendUnknownText}</StateMessage>
  const text = code !== null && refusals.includes(code) ? (t as Record<string, string>)['refused_' + code] : t.refusedText
  return <StateMessage kind={kind === 'conflict' ? 'warning' : 'error'} title={t.refused} supportCode={code ?? undefined}
    actions={kind === 'conflict' ? <Button variant="outline" onClick={onReload}>{t.reload}</Button> : undefined}>{text}</StateMessage>
}

// Lifecycle indicator of the design (adım göstergesi): done, current and coming steps; a closed end state is named, never shown as done.
// DESIGN-D2-20261206: the shared StepProgress (bar + list, state in text); same props as before.
export function Steps({ t, steps, current, label }: { t: IdeasRiskCopy; steps: readonly string[]; current: number; label: string }) {
  return <StepProgress label={label} steps={steps.map((s, at) => ({ key: s, label: word(t, 'step_', s), state: at < current ? 'done' : at === current ? 'current' : 'todo' }))}/>
}

export function Facts({ rows }: { rows: [ReactNode, ReactNode | null | undefined][] }) {
  return <dl className="ir-facts">{rows.map(([k, v], at) => <div key={at}><dt>{k}</dt><dd>{v ?? '—'}</dd></div>)}</dl>
}
