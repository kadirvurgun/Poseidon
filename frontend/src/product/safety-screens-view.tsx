import { useState, type ReactNode } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { riskCopy } from './RiskWorkspaceParts'
import { copyOf, Panel, word, type Go } from './technical-screens-view'
import type { SourceState, WorkOwner, WorkSource, WorkStep } from './safety-screens-api'
import { formatInstant } from '../lib/datetime'

export const safetyCopy = localizedCopy('SafetyScreens_tsx_copy')
const fieldsCopy = localizedCopy('SafetyFields_tsx_copy'), eventCopy = localizedCopy('SafetyEvents_tsx_copy'), departureCopy = localizedCopy('DepartureReadiness_tsx_copy')
// Words of the owning modules are reused so that one state has one name on every screen; only new words live in SafetyScreens_tsx_copy.
export const safetyCopyOf = (language: Locale) => {
  const base = copyOf(language), o = safetyCopy[language], e = eventCopy[language], r = riskCopy[language], d = departureCopy[language]
  return { ...base, s: { ...base.s, ...o, f_EFFECTIVENESS: e.effectiveness, f_RESPONSIBLE_ROLE: base.s.responsible, f_COMMUNICATION: o.communication,
    f_REQUIREMENT_REF: localizedText(language, 'pairs.m_397eb5dca109db14') }, o, e, r, d, ev: fieldsCopy[language],
    events: localizedText(language, 'pairs.m_8a32195b2423b0ae'), risks: localizedText(language, 'pairs.m_2ba46e791f65fb5f'), changes: localizedText(language, 'pairs.m_1305000000000106'),
    defects: localizedText(language, 'pairs.m_e3d6ff22743649dc'), highRisk: localizedText(language, 'pairs.m_04076d4cdaa5ec7d'), departure: localizedText(language, 'pairs.m_9d2a4c6e8f0b1d35'),
    requirements: localizedText(language, 'pairs.m_397eb5dca109db14'), effectivenessTitle: localizedText(language, 'pairs.m_130500000000010f'), barriersTitle: localizedText(language, 'pairs.m_1305000000000108'),
    time: { UNKNOWN: localizedText(language, 'pairs.m_659bf073a81a53fb'), SUPERSEDED: localizedText(language, 'pairs.m_5f273650148d18d2'), DECLARED_EXPIRED: localizedText(language, 'pairs.m_49c1d92f2ba3c44a'),
      DECLARED_STALE: localizedText(language, 'pairs.m_008377b0056af9bf'), DECLARED_NOT_YET_VALID: localizedText(language, 'pairs.m_628d87f32567175f') } as Readonly<Record<string, string>> }
}
export type SafetyCopy = ReturnType<typeof safetyCopyOf>
export type SafetyScreenProps = { x: SafetyCopy; go: Go }

export const ownerName = (owner: WorkSource['owner'], x: SafetyCopy) => ({ SAFETY_EVENT: x.events, SAFETY_ACTION: x.e.actionsHeading, RISK_ASSESSMENT: x.risks, CHANGE: x.changes, DEFECT: x.defects, DEPARTURE_DECISION: x.d.decisions })[owner]
export const stepName = (step: WorkStep, x: SafetyCopy) => ({ COMPLETE_REPORT: x.r.edit, TRIAGE: x.e.triageHeading, CLOSE_EVENT: x.e.close, TRACK_ACTIONS: x.e.s_ACTION_TRACKING, REVIEW_INVESTIGATION: x.e.reviewHeading,
  INVESTIGATE: x.e.investigationHeading, COMPLETE_ACTION: x.e.sk_COMPLETE, VERIFY_ACTION: x.e.sk_VERIFY, ADD_FOLLOW_UP: x.e.f_NOT_EFFECTIVE_WITHOUT_FOLLOW_UP, REVIEW_EFFECTIVENESS: x.e.sk_EFFECTIVENESS,
  RESOLVE_DISPUTE: x.r.ack_DISPUTED, ACKNOWLEDGE_RISK: x.r.acknowledge, REVIEW_RISK: x.e.reviewHeading, PREPARE_RISK: x.r.edit, PREPARE_CHANGE: x.r.edit, REVIEW_CHANGE: x.e.reviewHeading,
  APPROVE_CHANGE: x.o.finalApproval, AWAIT_IMPACT: x.o.impactMissing, IMPLEMENT_CHANGE: x.o.carryOut, VERIFY_CHANGE: x.e.sk_VERIFY, CLOSE_CHANGE: x.o.a_CLOSE, DECIDE_ROLLBACK: x.o.a_ROLLBACK_APPROVE, CONTINUE_DEFECT: x.t.lcTitle })[step]
export const changeState = (state: string, x: SafetyCopy) => state === 'CANCELLED' ? x.o.cancelled : state === 'REJECTED' ? x.e.is_REJECTED : state === 'VERIFIED' ? x.e.as_VERIFIED : state === 'CLOSED' ? x.e.s_CLOSED : Object.hasOwn(x.o, 'st_' + state) ? word(x.o, 'st_', state) : word(x.r, 'st_', state)
export const workState = (owner: WorkOwner, state: string, x: SafetyCopy) => owner === 'SAFETY_EVENT' ? word(x.e, 's_', state) : owner === 'SAFETY_ACTION' ? word(x.e, 'as_', state) :
  owner === 'RISK_ASSESSMENT' ? word(x.r, 'st_', state) : owner === 'CHANGE' ? changeState(state, x) : word(x.t, 'st_', state)
export const effectName = (value: string, x: SafetyCopy) => value === 'UNKNOWN' ? x.t.unknown : word(x.e, 'e_', value)
export const ownerHref = (owner: WorkOwner, vessel: string, id: string) => owner === 'SAFETY_EVENT' || owner === 'SAFETY_ACTION' ? `/app/safety-events?vessel=${vessel}&event=${id}` :
  owner === 'RISK_ASSESSMENT' ? `/app/risk-assessment/${vessel}?id=${id}` : owner === 'CHANGE' ? `/app/management-of-change/${vessel}?id=${id}` : `/app/defects/${vessel}?id=${id}`

// U-04: the reader's date and time with the zone written out (e.g. "05.12.2026 14:30 TSİ"), never a raw ISO string.
export const utc = (instant: string | null) => instant === null ? null : formatInstant(instant)
// Neutral by design: a readable source is not a good result.
export const SourceBadge = ({ state, x }: { state: SourceState; x: SafetyCopy }) => state === 'AVAILABLE' ? <Badge tone="neutral" data-state={state}>{x.o.readable}</Badge> : <Badge tone="warning" data-state={state}>{word(x.t, 'sst_', state)}</Badge>
export const Open = ({ href, text, go }: { href: string; text: string; go: Go }) => <Button variant="link" onClick={() => go(href)}>{text}</Button>

const day = (offset: number) => new Date(Date.now() - offset * 86400000).toISOString().slice(0, 10)
// The reader chooses the period: no approved default window exists, so nothing is read before a choice. The end day is not included.
export function PeriodScreen({ x, children }: { x: SafetyCopy; children: (period: { from: string; to: string }) => ReactNode }) {
  const [draft, setDraft] = useState(() => ({ from: day(90), to: day(-1) })), [latest] = useState(() => day(-1)), [period, setPeriod] = useState<{ from: string; to: string } | null>(null)
  const days = (Date.parse(draft.to) - Date.parse(draft.from)) / 86400000
  return <><Panel title={x.s.period}><form className="technical-filters" onSubmit={e => { e.preventDefault(); setPeriod({ ...draft }) }}>
    <label className="pms-field"><span>{x.s.periodFrom}</span><input type="date" required max={draft.to} value={draft.from} onChange={e => setDraft({ ...draft, from: e.target.value })}/></label>
    <label className="pms-field"><span>{x.s.periodToExclusive}</span><input type="date" required min={draft.from} max={latest} value={draft.to} onChange={e => setDraft({ ...draft, to: e.target.value })}/></label>
    <Button type="submit" disabled={!(days > 0 && days <= 366)}>{x.o.show}</Button></form></Panel>
    {period && children(period)}</>
}
