import { DateTimeText } from '../components/DateTimeText'
import { useState, type ReactNode } from 'react'
import { formatInstant } from '../lib/datetime'
import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { hrCopy, HrForm, PersonName, reasonField, type Run } from './hr-shared'
import { planningCommand, type HistoryRow, type Member } from './crew-planning-api'
import { SystemValue } from '../components/CodeLabel'

// SCREENS-CREW: parts shared by the eight crew and competence screens. Words that already exist on the crew and HR screens are reused.
const planning = localizedCopy('CrewPlanning_tsx_copy'), compliance = localizedCopy('CrewCompliance_tsx_copy')
export const planningCopy = (lang: AppLocale) => {
  const p = planning[lang], c = compliance[lang], h = hrCopy[lang]
  return { ...c, ...h, ...p,
    // One word per meaning: the same states and fields keep the label of the screen that owns them.
    f_sourceReference: h.f_sourceRef, f_validityMonths: c.colValidity, f_assignmentId: p.crewMember, f_primaryAssignmentId: p.primary, f_substituteAssignmentId: p.substitute,
    f_requirementId: p.requirement, f_personId: p.crewMember, st_DRAFT: h.v_Draft, st_VERIFIED: h.v_Verified, st_RETIRED: h.v_Retired, st_CANCELLED: h.v_Cancelled, st_ACTIVE: h.v_Active, st_APPROVED: h.v_Approved, a_APPROVE: h.approve,
    a_SAVE: h.save, a_RETIRE: h.retire, a_CANCEL: h.cancelRecord, code_invalid_request: h.code_validation_failed, code_evaluation_window_invalid: p.windowInvalid,
    g_REVIEW_REQUIRED: c.state_REVIEW_REQUIRED, g_ATTENTION: c.state_ATTENTION, presence_PlannedDeclaration: c.ps_PLANNED, presence_OnboardDeclaration: c.ps_ONBOARD, presence_Draft: c.ps_DRAFT,
    presence_Unknown: c.unknown, w_TRAINING: c.dim_TRAINING, w_DRILL: p.e_DRILL, w_OTHER: h.v_Other, k_UNKNOWN: c.unknown, check_UNKNOWN: c.unknown, check_PASS: p.g_SATISFIED, check_NOT_APPLICABLE: p.g_NOT_APPLICABLE,
    rs_UNKNOWN: c.unknown, ck_COMPETENCE: c.dim_COMPETENCE, cov_NO_RECORD: p.rs_NO_VERIFIED_RECORD, f_status: h.status, edit: c.edit }
}
export type PlanCopy = ReturnType<typeof planningCopy>
export const say = (t: PlanCopy, key: string, fallback = key) => (t as Record<string, string>)[key] ?? fallback
export const choices = (t: PlanCopy, prefix: string, list: readonly string[]) => list.map(x => [x, say(t, prefix + x, x)] as const)

// PRIMARY_IN_CREW reads as “Responsible person: in the crew on these dates”.
export const checkText = (t: PlanCopy, code: string) => code.startsWith('PRIMARY_') ? `${t.primary}: ${say(t, 'ck_' + code.slice(8))}`
  : code.startsWith('SUBSTITUTE_') ? `${t.substitute}: ${say(t, 'ck_' + code.slice(11))}` : say(t, 'ck_' + code)

export type Ctx = { t: PlanCopy; language: AppLocale; vessel: string; window: { from: string; to: string } | null; reload: number; refresh: () => void; disabled: boolean; run: Run; go: (href: string) => void }

// Every reason keeps its server code next to the sentence, so that a person can trace it.
const reasonText: Record<string, keyof PlanCopy> = {
  CREDENTIAL_EXPIRY_UNKNOWN: 'cert_EXPIRY_UNKNOWN', CREDENTIAL_EXPIRED: 'cert_EXPIRED', CREDENTIAL_UNVERIFIED: 'cert_UNVERIFIED', CREDENTIAL_VERIFIED_BY_HUMAN_ASSERTION: 'cert_VERIFIED_CURRENT',
  CREDENTIAL_VERIFICATION_NOT_CURRENT: 'cert_VERIFICATION_NOT_CURRENT', CREDENTIAL_VERIFICATION_NEGATIVE: 'cert_VERIFICATION_NEGATIVE', CREDENTIAL_EXPIRES_WITHIN_WINDOW: 'r_expires',
  ENDORSEMENT_EXPIRED_OR_EXPIRES_WITHIN_WINDOW: 'r_expires', VALIDITY_EXPIRED_OR_EXPIRES_WITHIN_WINDOW: 'r_expires', ENDORSEMENT_EXPIRY_UNKNOWN: 'cert_EXPIRY_UNKNOWN', ENDORSEMENT_REQUIREMENT_UNKNOWN: 'r_endorsement',
  CREDENTIAL_MISSING: 'r_missing', TRAINING_RECORD_MISSING: 'r_missing', COMPETENCE_RECORD_MISSING: 'r_missing', FAMILIARIZATION_RECORD_MISSING: 'r_missing', TRAINING_COMPLETION_IS_NOT_COMPETENCE: 'r_trainingOnly',
  COMPLETION_DATE_UNKNOWN: 'r_noDate', NOT_COMPLETED_BEFORE_WINDOW: 'r_late', HUMAN_SIGN_OFF_MISSING: 'notSignedOff', HUMAN_SIGN_OFF_RECORDED: 'r_signed', HUMAN_SIGN_OFF_NOT_CURRENT: 'r_signOffOld',
  HUMAN_SIGN_OFF_NEGATIVE: 'r_signOffNo', SCOPE_NOT_APPLICABLE: 'g_NOT_APPLICABLE', VESSEL_TYPE_SCOPE_CONTEXT_UNKNOWN: 'r_scope', CARGO_SCOPE_CONTEXT_UNKNOWN: 'r_scope', LINKED_REQUIREMENT_UNAVAILABLE: 'r_linked',
  POSITION_MISSING: 'r_position', ASSIGNMENT_OUTSIDE_PERIOD: 'r_period', ASSIGNMENT_PERIOD_PARTIAL_WINDOW: 'r_period', ASSIGNMENT_PERIOD_UNKNOWN: 'r_periodUnknown', REQUIREMENT_MATRIX_EMPTY_FOR_POSITION: 'noRequirements',
  WORK_REST_SOURCE_UNAVAILABLE: 'rs_NO_VERIFIED_RECORD', WORK_REST_RECORD_INCOMPLETE: 'rs_INCOMPLETE_RECORD', WORK_REST_BELOW_STATED_MINIMUM: 'rs_BELOW_STATED_MINIMUM', WORK_REST_RULE_NOT_APPROVED: 'rs_STATED_MINIMUM_MET_RULE_NOT_APPROVED' }
export function ReasonText({ t, code }: { t: PlanCopy; code: string }) {
  const key = reasonText[code] ?? (code.startsWith('ASSIGNMENT_PRESENCE_') ? 'r_presence' : null)
  return <>{key && <span>{t[key]} </span>}<bdi dir="ltr"><SystemValue value={code}/></bdi></>
}

export function MemberName({ t, m }: { t: PlanCopy; m: Pick<Member, 'personId' | 'displayName' | 'nameState'> }) {
  return <PersonName t={t} person={{ id: m.personId, displayName: m.displayName, nameState: m.nameState }}/>
}
// Plain text of the same label, for select options. A hidden name stays hidden; the short record id tells two hidden people apart.
export const memberText = (t: PlanCopy, m: { displayName: string | null; nameState: string; positionCode: string | null; assignmentId: string }) =>
  [m.displayName ?? `${say(t, 'v_Name' + m.nameState)} ${m.assignmentId.slice(0, 8)}`, m.positionCode].filter(Boolean).join(' · ')
export function MemberHead({ t, m, children }: { t: PlanCopy; m: Member; children?: ReactNode }) {
  return <><h3><MemberName t={t} m={m}/> {children}</h3>
    <p>{[m.positionCode, m.rank].filter(Boolean).join(' · ') || t.notRecorded} · <bdi><DateTimeText value={m.from} empty={t.notRecorded}/> – <DateTimeText value={m.to} empty={t.openEnded}/></bdi> · <span data-presence={m.presence}>{say(t, 'presence_' + m.presence)}</span></p></>
}

export function RecordState({ t, state }: { t: PlanCopy; state: string }) {
  return <Badge tone={['PUBLISHED', 'VERIFIED', 'ACTIVE', 'ACCEPTED', 'PLANNED', 'APPLIED'].includes(state) ? 'info' : ['REJECTED', 'CANCELLED', 'RETIRED', 'WITHDRAWN', 'CLOSED'].includes(state) ? 'neutral' : 'warning'} data-status={state}>{say(t, 'st_' + state)}</Badge>
}
export function GapBadge({ t, state }: { t: PlanCopy; state: string }) {
  return <Badge tone={state === 'SATISFIED' ? 'info' : state === 'GAP' ? 'danger' : state === 'NOT_APPLICABLE' ? 'neutral' : 'warning'} data-gap={state}>{say(t, 'g_' + state)}</Badge>
}

// The steps of one record. The server decides again; the reason is written by the person who takes the step.
const reasonSteps = ['RETURN', 'REVISE', 'RETIRE', 'REOPEN', 'WITHDRAW', 'REJECT', 'CANCEL']
export function Steps({ ctx, id, path, version, actions }: { ctx: Ctx; id: string; path: string; version: number; actions: string[] }) {
  const { t, run, disabled } = ctx
  return <>{actions.map(action => { const label = say(t, 'a_' + action), send = (reason: string | null) => void run(planningCommand(path, { expectedVersion: version, action, reason }))
    return reasonSteps.includes(action)
      ? <HrForm key={action} t={t} id={`step-${action}-${id}`} label={label} submit={label} disabled={disabled} fields={[{ ...reasonField(t), max: 1000 }]} onSubmit={v => send(v.reason)}/>
      : <Confirm key={action} t={t} label={label} disabled={disabled} onConfirm={() => send(null)} strong={action !== 'SUBMIT'}/> })}</>
}
// Publishing and verifying are a person's own decision, so the button stays closed until that person confirms the review.
export function Confirm({ t, label, disabled, strong, onConfirm }: { t: PlanCopy; label: string; disabled: boolean; strong: boolean; onConfirm: () => void }) {
  const [checked, setChecked] = useState(false)
  return <p className="confirm-step">{strong && <label><input type="checkbox" checked={checked} onChange={e => setChecked(e.target.checked)}/> {t.reviewed} </label>}
    <Button type="button" disabled={disabled || strong && !checked} onClick={onConfirm}>{label}</Button></p>
}

export const showInstant = (language: string, iso: string | null, t: PlanCopy) => iso === null ? t.notRecorded
  : formatInstant(iso, { locale: language })
// Whole hours and minutes; nothing is rounded up to a limit.
export const hours = (seconds: number | null, t: PlanCopy) => seconds === null ? t.unknown : t.duration.replace('{{h}}', String(Math.floor(seconds / 3600))).replace('{{m}}', String(Math.floor(seconds % 3600 / 60)))

export function History({ ctx, rows, extra }: { ctx: Ctx; rows: HistoryRow[]; extra?: (i: number) => ReactNode }) {
  const { t, language } = ctx
  return <section aria-label={t.stateHistory}><h3>{t.stateHistory}</h3><ol className="hr-list">{rows.map((r, i) => <li key={r.revision} data-revision={r.revision}>
    {r.revision} · {say(t, 'a_' + r.action)} <RecordState t={t} state={r.state}/> · {showInstant(language, r.savedAt, t)} · {r.actorIsYou ? t.you : t.otherPerson}
    {r.reason && <><br/><bdi>{r.reason}</bdi></>}{extra?.(i)}</li>)}</ol></section>
}
export function Missing({ t, fields, label }: { t: PlanCopy; fields: string[]; label: string }) {
  return fields.length === 0 ? null : <div data-state="missing"><p>{label}</p><ul>{fields.map(f => <li key={f} data-field={f}>{say(t, 'f_' + f)}</li>)}</ul></div>
}
