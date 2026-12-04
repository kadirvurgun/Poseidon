import type { ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { RiskBanner, RiskField } from './RiskWorkspaceParts'
import { refusal, stateText, type Commander, type FollowUpCopy } from './follow-up-view'
import { textOrNull } from './risk-api'

export type Pair = readonly [string, string]
// No answer is preset: a choice starts empty.
export const Choice = ({ label, value, options, onChange, x, hint, empty }: { label: string; value: string | null; options: readonly Pair[]; onChange: (value: string | null) => void; x: FollowUpCopy; hint?: string; empty?: string }) =>
  <RiskField label={label} hint={hint}><select value={value ?? ''} onChange={e => onChange(textOrNull(e.target.value))}><option value="">{empty ?? x.t.notSet}</option>{options.map(([id, text]) => <option key={id} value={id}>{text}</option>)}</select></RiskField>
export const DateField = ({ label, value, onChange, min, max, hint }: { label: string; value: string | null; onChange: (value: string | null) => void; min?: string; max?: string; hint?: string }) =>
  <RiskField label={label} hint={hint}><input type="date" value={value ?? ''} min={min} max={max} onChange={e => onChange(textOrNull(e.target.value))}/></RiskField>
// Neutral by design: an end state is a record of what a person wrote, not proof that something is safe or done.
export const StateBadge = ({ state, x }: { state: string; x: FollowUpCopy }) => <span className={`risk-badge risk-badge-${['CLOSED', 'CANCELLED', 'REJECTED', 'RETURNED', 'WITHDRAWN'].includes(state) ? 'muted' : 'open'}`} data-state={state}>{stateText(state, x)}</span>
export const day = (offset = 0) => new Date(Date.now() + offset * 86_400_000).toISOString().slice(0, 10)
export const tidy = (value: string | null) => value === null ? null : textOrNull(value.trim())

export function CommandStatus({ command, offline, x, reload }: { command: Commander; offline: boolean; x: FollowUpCopy; reload: () => void }) {
  const { issue, pending, busy } = command, why = refusal(issue.code, x)
  return <>{offline && <RiskBanner issue="offline" t={x.r}/>}
    {pending && <Button variant="outline" disabled={busy || offline} onClick={command.retry}>{x.r.retry}</Button>}
    {why ? <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p><Button variant="outline" size="sm" onClick={reload}>{x.r.reload}</Button></div> : <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={x.r} onReload={reload}/>}</>
}
export const Failed = ({ status, x, reload }: { status: number; x: FollowUpCopy; reload: () => void }) => <div role="alert" className="risk-banner risk-banner-error">
  <p>{status === 403 ? x.t.forbidden : status === 404 ? x.e.notFound : status === 0 ? x.r.offline : x.i.readFailed}</p><Button variant="outline" onClick={reload}>{x.r.retry}</Button></div>
export const Facts = ({ rows, x }: { rows: readonly (readonly [string, ReactNode])[]; x: FollowUpCopy }) => <dl className="risk-facts">{rows.flatMap(([term, value]) => [<dt key={term}>{term}</dt>, <dd key={term + ':'}>{value ?? x.t.notSet}</dd>])}</dl>
