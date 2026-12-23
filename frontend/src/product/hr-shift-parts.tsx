import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { StateChange } from './hr-api'
import { reasonCodes } from './hr-leave-api'
import type { leaveCopy } from './HrLeaveScreens'
import { settingsPath } from './HrRuleScreens'
import { value, word, type Field, type HrCopy } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'

// Parts shared by the shift plans and the follow-up of published shifts.
export const shiftCopy = localizedCopy('HrShift_tsx_copy')
export const shiftBase = '/app/people-workspace/shifts'
// The reason codes and a few field names are the ones of the leave section.
export type ShiftCtx = Omit<Ctx, 't'> & { t: HrCopy & (typeof leaveCopy)['en'] & (typeof shiftCopy)['en'] }
// Anything that still waits for a person is a warning. No shift state uses a "ready" colour.
export function ShiftBadge({ t, state }: { t: HrCopy; state: string }) {
  return <Badge tone={['Draft', 'InReview', 'Recorded', 'Returned', 'Requested', 'Accepted', 'Reported', 'Proposed'].includes(state) ? 'warning' : ['Active', 'Published', 'Verified', 'Applied', 'Confirmed'].includes(state) ? 'info' : 'neutral'}
    data-status={state}>{(t as Record<string, string>)['s_' + state] ?? value(t, state)}</Badge>
}
export const coded = (t: HrCopy, changes: StateChange[] | null) => changes?.map(c => ({ ...c, reason: (t as Record<string, string>)['r_' + c.reason] ?? c.reason })) ?? null
export const reasonCodeField = (t: ShiftCtx['t']): Field => ({ name: 'reasonCode', kind: 'select', required: true, options: reasonCodes.map(x => [x, word(t, 'r_' + x)] as const), hint: t.reasonCodeHint })
// Days of a roster are calendar days and not instants: a time zone never moves them.
export const dayText = (language: string, day: string) => new Intl.DateTimeFormat(language, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(day + 'T00:00:00Z'))
// A rule that does not exist is named here; its absence is never shown as a passed check.
export function Missing({ ctx: { t, ws, go }, rules }: { ctx: ShiftCtx; rules: string[] }) {
  return rules.length === 0 ? null : <section aria-label={t.rulesMissing} data-state="unconfigured"><h3>{t.rulesMissing}</h3><p>{t.rulesMissingHint}</p><ul>{rules.map(x => <li key={x} data-rule={x}>{word(t, 'rule_' + x)}</li>)}</ul>
    {rules.some(x => x !== 'PersonReservation') && (ws.rules.read ? <Button type="button" variant="link" onClick={() => go(settingsPath)}>{t.openWorkTime}</Button> : <p>{t.askWorkTime}</p>)}</section>
}
