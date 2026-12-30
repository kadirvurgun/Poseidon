import { useCallback, useEffect, useMemo, useState, type FormEvent, type ReactNode } from 'react'
import type { GridColumn } from '../components/patterns'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { hasPresentationText } from '../i18n/presentation'
import * as api from './api'
import { EntityBackLink, EntityWorkspace } from './EntityWorkspace'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { isGuid } from './identifiers'
import { ListGrid, occurring } from './ListGrid'
import { PersonRef } from './person-directory'
import { useAttempt, useLoad } from './pms-hooks'
import { businessProblemMessage } from './request-problem'
import * as remote from './remote-operations-api'
import { word as configWord, type ConfigCopy } from './ConfigShell'
import './pms-panels.css'

// RAD-008-S1 "Uzaktan operasyon" (docs/analysis/rad-008-remote-operations-20261230.md §2, §6): one vessel's remote operation profile, its
// operation event log and the intervention queue. POSEIDON records and queues; it never steers, commands or decides for the vessel or the remote
// operation centre. Without an approved profile the feature is off and is never shown as normal (NOT_CONFIGURED / PENDING_APPROVAL are warnings,
// never green). Only a person claims, resolves or hands over an intervention; a source's "link restored" or "alarm cleared" is a note on it.
// RAD-008-S2: a delayed LINK_LOST shows when it opens; an intervention shows who was told (overdue, passed on by a company rule) as codes and a count,
// and "nobody could be told" is a warning, never a success. A person may open an intervention from a recorded event.
export const remoteCopy = localizedCopy('RemoteOperations_tsx_copy')
type Copy = (typeof remoteCopy)[Locale]
const base = '/app/remote-operations'
// RAD-008-S3: the label of a role the overdue notice may go to (a fixed bundle in the user's language, an operator role by its name and code).
const admin = localizedCopy('UserAdmin_tsx_copy')
const roleText = (language: Locale, r: remote.RoleOption) => r.name ? `${r.name} (${r.code})` : configWord(admin[language] as unknown as ConfigCopy, 'bundle_', r.code)
const word = (c: Copy, key: string) => typeof (c as Record<string, unknown>)[key] === 'string' ? (c as Record<string, string>)[key] : null
const typeText = (c: Copy, type: string) => word(c, 'type_' + type) ?? type
const stateText = (c: Copy, state: string) => word(c, 'st_' + state) ?? state
const vesselOf = (search: string) => { const v = new URLSearchParams(search).get('vessel')?.toLowerCase() ?? null; return v && isGuid(v) ? v : null }
const overviewHref = (vessel: string) => `${base}?vessel=${encodeURIComponent(vessel)}`
const interventionHref = (vessel: string, id: string, action?: string) => `${base}/${encodeURIComponent(id)}?vessel=${encodeURIComponent(vessel)}${action ? `&action=${action}` : ''}`
const interventionTones: Readonly<Record<string, BadgeTone>> = { OPEN: 'warning', CLAIMED: 'info', RESOLVED: 'neutral', HANDED_OVER: 'neutral' }
// The overview state is never success-green: an approved profile is the customer's declaration, not a verified class.
const overviewTones: Readonly<Record<string, BadgeTone>> = { NOT_CONFIGURED: 'unknown', PENDING_APPROVAL: 'warning', ACTIVE: 'info' }
// Telling a person is information, not a resolution: RAISED is neutral-info, NO_RECIPIENT a warning.
const noticeTones: Readonly<Record<string, BadgeTone>> = { RAISED: 'info', NO_RECIPIENT: 'warning' }

/** A refusal in this screen's words, then the shared presentation sentence, then the generic one. Never the raw code. */
export function remoteRefusal(c: Copy, code: string | null | undefined) {
  if (!code) return c.e_generic
  return word(c, 'e_' + code) ?? (hasPresentationText('problem.codes.' + code) ? businessProblemMessage(code) : c.e_generic)
}
function useOnline() {
  const [online, setOnline] = useState(() => typeof navigator === 'undefined' || navigator.onLine !== false)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine !== false)
    window.addEventListener('online', update); window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  return online
}
function Field({ label, hint, children }: { label: string; hint?: ReactNode; children: ReactNode }) {
  return <label className="pms-field"><span>{label}</span>{children}{hint && <small>{hint}</small>}</label>
}
function Fact({ label, children }: { label: string; children: ReactNode }) {
  return <div><dt>{label}</dt><dd>{children ?? '—'}</dd></div>
}
const blank = (v: string | null | undefined) => v === null || v === undefined || v === '' ? '—' : v

export function RemoteOperationsWorkspace() {
  const [language] = useAppLanguage(), c = remoteCopy[language]
  return <EntityWorkspace base={base} title={c.title} testId="remote-operations" notFound={c.notFound}>{({ route, session, go }) => {
    const t = remoteCopy[language], vessel = vesselOf(window.location.search)
    if (route.view === 'new') return <p role="alert">{t.notFound}</p>
    if (!vessel) return route.view === 'record' ? <p role="alert">{t.notFound}</p> : <VesselList t={t} language={language} go={go}/>
    if (route.view === 'record') return <InterventionView key={`${vessel}:${route.id}`} t={t} language={language} vessel={vessel} id={route.id} action={route.action} actor={session?.actorId ?? null} go={go}/>
    return <OverviewView key={vessel} t={t} language={language} vessel={vessel} actor={session?.actorId ?? null} go={go}/>
  }}</EntityWorkspace>
}

function Boundary({ t }: { t: Copy }) {
  return <p role="note" className="pms-boundary" data-testid="remote-boundary">{t.boundary}</p>
}
function LoadIssue({ t, issue, reload }: { t: Copy; issue: string | null; reload: () => void }) {
  if (!issue) return <p role="status">{t.loading}</p>
  return <div role="alert"><p>{issue === 'offline' ? t.offline : issue === 'forbidden' ? t.denied : t.loadFailed}</p>
    {issue !== 'offline' && <Button type="button" variant="outline" size="sm" onClick={reload}>{t.retry}</Button>}</div>
}

function VesselList({ t, language, go }: { t: Copy; language: Locale; go: (href: string) => void }) {
  const load = useLoad(useCallback((signal: AbortSignal) => api.vessels(0, '', signal), []), 'remote-vessels')
  const columns = useMemo<GridColumn<api.Vessel>[]>(() => [
    { key: 'code', header: t.colCode, value: v => v.code, sortable: true },
    { key: 'name', header: t.colVessel, value: v => v.name, sortable: true },
  ], [t])
  return <>
    <EnterprisePageHeader title={t.title} description={t.intro}/>
    <Boundary t={t}/>
    <p className="pms-boundary">{t.pickVessel}</p>
    {load.value ? <ListGrid id="remote-vessels" label={t.vesselsTitle} language={language} rows={load.value.items} columns={columns} rowKey={v => v.id} rowLabel={v => `${v.code} · ${v.name}`}
      onOpen={v => go(overviewHref(v.id.toLowerCase()))} emptyText={t.noVessels}/> : <LoadIssue t={t} issue={load.issue} reload={load.reload}/>}
  </>
}

// A command's outcome: 409 version conflict asks for a reload; any other refusal reads its own sentence; an unknown outcome keeps the attempt.
function CommandIssue({ t, command, reload }: { t: Copy; command: ReturnType<typeof useAttempt>; reload: () => void }) {
  if (!command.issue) return null
  const text = command.issue === 'offline' ? t.offline : command.issue === 'conflict' ? t.conflict : command.issue === 'unknown' ? t.unknownOutcome
    : command.issue === 'forbidden' ? remoteRefusal(t, command.code ?? 'permission_denied') : remoteRefusal(t, command.code)
  return <div role="alert" className="pms-banner" data-issue={command.issue}><p>{text}</p>
    {command.issue === 'unknown' ? <span>{t.retryHint}</span> : <Button type="button" variant="outline" size="sm" onClick={() => { command.clear(); reload() }}>{t.reload}</Button>}</div>
}

function OverviewView({ t, language, vessel, actor, go }: { t: Copy; language: Locale; vessel: string; actor: string | null; go: (href: string) => void }) {
  const online = useOnline()
  const loader = useLoad(useCallback((signal: AbortSignal) => remote.readOverview(vessel, signal), [vessel]), `remote/${vessel}`)
  const [form, setForm] = useState<'profile' | 'event' | 'intervention' | null>(null), [done, setDone] = useState<string | null>(null)
  const [fromEvent, setFromEvent] = useState<remote.RemoteEvent | null>(null)
  const command = useAttempt(() => loader.reload())
  const o = loader.value
  const header = <EnterprisePageHeader title={t.title} description={t.intro}
    actions={<Button variant="outline" disabled={!online} onClick={() => { command.clear(); loader.reload() }}>{t.refresh}</Button>}/>
  const back = <EntityBackLink href={base} label={t.backToVessels} go={go}/>
  if (!o) return <>{back}{header}<Boundary t={t}/><LoadIssue t={t} issue={loader.issue} reload={loader.reload}/></>
  const active = o.state === 'ACTIVE', busy = command.busy || !online
  const send = (attempt: { path: string; key: string; body: string }, message: string, after?: () => void) => {
    setDone(null)
    void command.run<unknown>(command.pending() ? null : attempt, () => { setDone(message); setForm(null); after?.() })
  }
  return <>
    {back}{header}<Boundary t={t}/>
    {!online && <p role="status" data-state="offline">{t.offline}</p>}
    <section className="pms-panel" aria-labelledby="remote-state-title" data-testid="remote-state" data-state={o.state}>
      <h2 id="remote-state-title">{t.stateTitle} <Badge tone={overviewTones[o.state] ?? 'unknown'} data-state={o.state}>{stateText(t, o.state)}</Badge></h2>
      <p role={active ? undefined : 'alert'}>{o.state === 'NOT_CONFIGURED' ? t.notConfigured : o.state === 'PENDING_APPROVAL' ? t.pendingApproval : t.activeNote}</p>
      {active && o.draft?.kind === 'RETIREMENT' && <p role="alert" data-testid="retirement-pending">{t.retirementPending}</p>}
      {active && <p data-testid="remote-counts">{t.openCount}: <strong>{o.openInterventions}</strong> · {t.overdueCount}: {o.overdueInterventions > 0
        ? <Badge tone="danger" data-overdue="true">{o.overdueInterventions}</Badge> : <strong>{o.overdueInterventions}</strong>}
        {o.pendingOpenings > 0 && <> · {t.pendingCount}: <Badge tone="warning" data-pending="true">{o.pendingOpenings}</Badge></>}</p>}
    </section>
    <CommandIssue t={t} command={command} reload={loader.reload}/>
    {done && !command.issue && <p role="status">{done}</p>}
    <ProfileSection t={t} language={language} o={o} actor={actor} busy={busy} unknown={command.issue === 'unknown'} editing={form === 'profile'}
      onEdit={() => { command.clear(); setForm(form === 'profile' ? null : 'profile') }}
      onSave={body => send(remote.draftProfileAttempt(vessel, body, crypto.randomUUID()), t.draftSaved)}
      onApprove={p => send(remote.approveProfileAttempt(vessel, p.id, p.version, crypto.randomUUID()), p.kind === 'RETIREMENT' ? t.retired : t.approved)}
      onRetire={() => send(remote.retireProfileAttempt(vessel, { id: crypto.randomUUID(), draftVersion: o.draft?.version ?? null }, crypto.randomUUID()), t.retireSaved)}/>
    <InterventionGrid t={t} language={language} o={o} vessel={vessel} go={go} online={online}
      onNew={o.canWrite ? () => { command.clear(); setFromEvent(null); setForm(form === 'intervention' ? null : 'intervention') } : null}/>
    {form === 'intervention' && <OpenInterventionForm key={fromEvent?.id ?? 'manual'} t={t} from={fromEvent} busy={busy} unknown={command.issue === 'unknown'} onCancel={() => { setForm(null); setFromEvent(null) }}
      onSubmit={summary => send(remote.openInterventionAttempt(vessel, { id: crypto.randomUUID(), summary, eventId: fromEvent?.id ?? null }, crypto.randomUUID()), t.interventionOpened,
        () => setFromEvent(null))}/>}
    <EventGrid t={t} language={language} events={o.events} vessel={vessel} go={go} online={online} active={active}
      onNew={o.canWrite ? () => { command.clear(); setForm(form === 'event' ? null : 'event') } : null}
      onOpenFrom={o.canWrite && active && online ? e => { command.clear(); setFromEvent(e); setForm('intervention') } : null}/>
    {form === 'event' && <EventForm t={t} types={o.personEventTypes} maxNote={o.maxNote} busy={busy} unknown={command.issue === 'unknown'} onCancel={() => setForm(null)}
      onSubmit={body => send(remote.recordEventAttempt(vessel, { id: crypto.randomUUID(), ...body }, crypto.randomUUID()), t.eventRecorded)}/>}
  </>
}

function ProfileFacts({ t, language, p, roles }: { t: Copy; language: Locale; p: remote.RemoteProfile; roles?: readonly remote.RoleOption[] | null }) {
  const role = p.overdueTargetRoleId ? roles?.find(r => r.id === p.overdueTargetRoleId) : null
  return <dl className="pms-facts" data-testid={`profile-${p.state}`}>
    <Fact label={t.autonomyClass}>{p.autonomyClass} <Badge tone="warning">{t.declaredBadge}</Badge></Fact>
    <Fact label={t.rocName}>{blank(p.rocName)}</Fact>
    <Fact label={t.rocIdentifier}>{blank(p.rocIdentifier)}</Fact>
    <Fact label={t.rocContact}>{blank(p.rocContact)}</Fact>
    <Fact label={t.openOn}>{p.openOn.length ? p.openOn.map(x => typeText(t, x)).join(', ') : t.openOnNone}</Fact>
    <Fact label={t.alarmClasses}>{p.alarmClasses.length ? p.alarmClasses.join(', ') : p.openOn.includes('ALARM_RAISED') ? t.alarmClassesAll : '—'}</Fact>
    <Fact label={t.responseMinutes}>{t.minutes.replace('{{n}}', String(p.responseMinutes))}</Fact>
    <Fact label={t.openDelay}>{p.openDelayMinutes > 0 ? t.minutes.replace('{{n}}', String(p.openDelayMinutes)) : p.openOn.includes('LINK_LOST') ? t.openDelayNone : '—'}</Fact>
    {/* QA S3 #1: the role list comes only with the configure right; without it a named role is shown as set, never as missing. */}
    <Fact label={t.overdueTarget}>{!p.overdueTargetRoleId ? t.overdueTargetActing : role ? roleText(language, role) : roles == null ? t.overdueTargetRole
      : <Badge tone="warning" data-testid="overdue-target-unknown">{t.overdueTargetUnknown}</Badge>}</Fact>
    <Fact label={t.revision}>{p.revision}</Fact>
    <Fact label={t.draftedBy}><PersonRef id={p.draftedBy}/> · <DateTimeText value={p.draftedAt}/></Fact>
    {p.approvedBy && <Fact label={t.approvedBy}><PersonRef id={p.approvedBy}/> · <DateTimeText value={p.approvedAt}/></Fact>}
  </dl>
}
function ProfileSection({ t, language, o, actor, busy, unknown, editing, onEdit, onSave, onApprove, onRetire }: {
  t: Copy; language: Locale; o: remote.RemoteOverview; actor: string | null; busy: boolean; unknown: boolean; editing: boolean; onEdit: () => void
  onSave: (body: remote.ProfileDraft) => void; onApprove: (p: remote.RemoteProfile) => void; onRetire: () => void
}) {
  const own = !!o.draft && !!actor && o.draft.draftedBy.toLowerCase() === actor.toLowerCase()
  const retirement = o.draft?.kind === 'RETIREMENT', [confirming, setConfirming] = useState(false)
  return <section className="pms-panel" aria-labelledby="remote-profile-title" data-testid="remote-profile">
    <h2 id="remote-profile-title">{t.profileTitle}</h2>
    <p className="pms-boundary">{t.profileHint}</p>
    {o.active ? <><h3>{t.activeProfile}</h3><ProfileFacts t={t} language={language} p={o.active} roles={o.targetRoles}/></> : <p data-testid="no-active-profile">{t.noActiveProfile}</p>}
    {o.draft && <article data-testid="remote-draft" data-kind={o.draft.kind}>
      <h3>{retirement ? t.retirementDraft : t.draftProfile} <Badge tone="warning" data-state="DRAFT">{retirement ? t.kind_RETIREMENT : t.st_DRAFT}</Badge></h3>
      {retirement ? <p role="note" data-testid="retirement-note">{t.retirementNote}</p> : <ProfileFacts t={t} language={language} p={o.draft} roles={o.targetRoles}/>}
      <p role="note" data-testid="four-eyes">{own ? t.ownDraft : t.fourEyes}</p>
      {o.canApprove && <EnterpriseActions align="start" aria-label={t.draftProfile}>
        <Button type="button" variant={retirement ? 'destructive' : 'default'} disabled={busy} onClick={() => onApprove(o.draft!)}>{unknown ? t.retry : retirement ? t.approveRetirement : t.approve}</Button></EnterpriseActions>}
    </article>}
    {o.canConfigure ? <>
      <EnterpriseActions align="start" aria-label={t.profileTitle}>
        <Button type="button" variant="outline" aria-expanded={editing} onClick={onEdit}>{o.draft && !retirement ? t.editDraft : t.newDraft}</Button>
        {o.active && !retirement && <Button type="button" variant="outline" aria-expanded={confirming} disabled={busy} onClick={() => setConfirming(x => !x)}>{t.retire}</Button>}</EnterpriseActions>
      {confirming && o.active && !retirement && <div role="group" aria-label={t.retire} className="pms-banner" data-testid="retire-confirm">
        <p>{t.retireConfirm}</p>{o.draft && <p>{t.retireReplacesDraft}</p>}
        <EnterpriseActions align="start" aria-label={t.retire}>
          <Button type="button" variant="destructive" disabled={busy} onClick={() => { setConfirming(false); onRetire() }}>{unknown ? t.retry : t.retireSubmit}</Button>
          <Button type="button" variant="outline" onClick={() => setConfirming(false)}>{t.cancel}</Button></EnterpriseActions></div>}
      {editing && <ProfileForm key={o.draft?.id ?? o.active?.id ?? 'new'} t={t} language={language} from={o.draft && !retirement ? o.draft : o.active} draft={o.draft} roles={o.targetRoles ?? []} busy={busy} unknown={unknown} onSave={onSave}/>}
    </> : <p role="note" data-blocked="configure">{t.noConfigureRight}</p>}
  </section>
}
function ProfileForm({ t, language, from, draft, roles, busy, unknown, onSave }: {
  t: Copy; language: Locale; from: remote.RemoteProfile | null; draft: remote.RemoteProfile | null; roles: readonly remote.RoleOption[]; busy: boolean; unknown: boolean
  onSave: (body: remote.ProfileDraft) => void
}) {
  const [f, setF] = useState(() => ({ autonomyClass: from?.autonomyClass ?? '', rocName: from?.rocName ?? '', rocIdentifier: from?.rocIdentifier ?? '', rocContact: from?.rocContact ?? '',
    openOn: [...(from?.openOn ?? [])] as string[], alarmClasses: (from?.alarmClasses ?? []).join(', '), responseMinutes: String(from?.responseMinutes ?? 15),
    openDelayMinutes: String(from?.openDelayMinutes ?? 0), overdueTargetRoleId: from?.overdueTargetRoleId ?? '' }))
  const [tried, setTried] = useState(false)
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => { const v = e.target.value; setF(x => ({ ...x, [k]: v })) }
  const classes = f.alarmClasses.split(',').map(x => x.trim()).filter(Boolean), minutes = Number(f.responseMinutes), delay = f.openDelayMinutes.trim() === '' ? 0 : Number(f.openDelayMinutes)
  const errors: string[] = []
  if (!f.autonomyClass.trim() || f.autonomyClass.trim().length > remote.limits.code) errors.push(t.v_autonomyClass)
  if (!Number.isInteger(minutes) || minutes < remote.limits.minMinutes || minutes > remote.limits.maxMinutes) errors.push(t.v_responseMinutes)
  if (classes.length > remote.limits.alarmClasses || classes.some(x => !remote.isRemoteCode(x)) || new Set(classes).size !== classes.length) errors.push(t.v_alarmClasses)
  else if (classes.length && !f.openOn.includes('ALARM_RAISED')) errors.push(t.v_alarmRule)
  if (!Number.isInteger(delay) || delay < 0 || delay > remote.limits.maxDelay) errors.push(t.v_openDelay)
  else if (delay > 0 && !f.openOn.includes('LINK_LOST')) errors.push(t.v_openDelayRule)
  // A role that is no longer offered (retired since) is not saved again silently: the person chooses again.
  if (f.overdueTargetRoleId && !roles.some(r => r.id === f.overdueTargetRoleId)) errors.push(t.v_overdueTarget)
  if (f.rocName.trim().length > remote.limits.text || f.rocIdentifier.trim().length > remote.limits.text || f.rocContact.trim().length > remote.limits.contact) errors.push(t.v_text)
  const submit = (e: FormEvent) => {
    e.preventDefault(); setTried(true)
    if (errors.length) return
    const opt = (v: string) => v.trim() || null
    onSave({ id: crypto.randomUUID(), autonomyClass: f.autonomyClass.trim(), openOn: remote.openingTypes.filter(x => f.openOn.includes(x)), responseMinutes: minutes, alarmClasses: classes,
      rocName: opt(f.rocName), rocIdentifier: opt(f.rocIdentifier), rocContact: opt(f.rocContact), draftVersion: draft?.version ?? null, openDelayMinutes: delay,
      overdueTargetRoleId: f.overdueTargetRoleId || null })
  }
  return <form className="pms-form" onSubmit={submit} aria-label={t.profileForm} data-testid="profile-form">
    <fieldset disabled={busy}><legend>{t.profileForm}</legend>
      <Field label={t.autonomyClass} hint={t.autonomyClassHint}><input required maxLength={remote.limits.code} value={f.autonomyClass} onChange={set('autonomyClass')}/></Field>
      <Field label={t.rocName}><input maxLength={remote.limits.text} value={f.rocName} onChange={set('rocName')}/></Field>
      <Field label={t.rocIdentifier}><input maxLength={remote.limits.text} value={f.rocIdentifier} onChange={set('rocIdentifier')}/></Field>
      <Field label={t.rocContact}><input maxLength={remote.limits.contact} value={f.rocContact} onChange={set('rocContact')}/></Field>
      <fieldset><legend>{t.openOn}</legend><small>{t.openOnHint}</small>
        {remote.openingTypes.map(x => <label key={x} className="pms-check"><input type="checkbox" checked={f.openOn.includes(x)}
          onChange={e => { const on = e.target.checked; setF(v => ({ ...v, openOn: on ? [...v.openOn, x] : v.openOn.filter(y => y !== x) })) }}/> {typeText(t, x)}</label>)}
      </fieldset>
      <Field label={t.openDelay} hint={t.openDelayHint}><input type="number" min={0} max={remote.limits.maxDelay} value={f.openDelayMinutes} onChange={set('openDelayMinutes')}/></Field>
      <Field label={t.alarmClasses} hint={t.alarmClassesHint}><input value={f.alarmClasses} onChange={set('alarmClasses')}/></Field>
      <Field label={t.overdueTarget} hint={t.overdueTargetHint}><select value={f.overdueTargetRoleId} onChange={set('overdueTargetRoleId')} data-testid="overdue-target">
        <option value="">{t.overdueTargetActing}</option>
        {f.overdueTargetRoleId && !roles.some(r => r.id === f.overdueTargetRoleId) && <option value={f.overdueTargetRoleId}>{t.overdueTargetUnknown}</option>}
        {roles.map(r => <option key={r.id} value={r.id}>{roleText(language, r)}</option>)}</select></Field>
      <Field label={t.responseMinutes} hint={t.responseMinutesHint}><input type="number" required min={remote.limits.minMinutes} max={remote.limits.maxMinutes} value={f.responseMinutes} onChange={set('responseMinutes')}/></Field>
    </fieldset>
    {tried && errors.length > 0 && <div role="alert" data-testid="profile-errors"><ul>{errors.map(x => <li key={x}>{x}</li>)}</ul></div>}
    <p role="note">{t.draftNeedsApproval}</p>
    <EnterpriseActions layout="form" aria-label={t.profileForm}><Button type="submit" disabled={busy}>{unknown ? t.retry : t.saveDraft}</Button></EnterpriseActions>
  </form>
}

function InterventionGrid({ t, language, o, vessel, go, online, onNew }: {
  t: Copy; language: Locale; o: remote.RemoteOverview; vessel: string; go: (href: string) => void; online: boolean; onNew: (() => void) | null
}) {
  const columns = useMemo<GridColumn<remote.Intervention>[]>(() => [
    { key: 'state', header: t.colState, value: i => i.state, text: i => stateText(t, i.state),
      cell: i => <><Badge tone={interventionTones[i.state] ?? 'unknown'} data-state={i.state}>{stateText(t, i.state)}</Badge>{i.overdue && <> <Badge tone="danger" data-overdue="true">{t.overdue}</Badge></>}</>,
      filter: { kind: 'select', options: remote.interventionStates.map(value => ({ value, label: stateText(t, value) })) } },
    { key: 'subject', header: t.colSubject, value: i => i.summary ?? (i.openingType ? `${typeText(t, i.openingType)} ${i.openingSubject ?? ''}` : ''), sortable: true },
    { key: 'trigger', header: t.colTrigger, value: i => i.trigger, text: i => word(t, 'trigger_' + i.trigger) ?? i.trigger, cell: i => word(t, 'trigger_' + i.trigger) ?? i.trigger,
      filter: { kind: 'select', options: remote.triggers.map(value => ({ value, label: word(t, 'trigger_' + value) ?? value })) } },
    { key: 'source', header: t.colSource, value: i => i.openingSource ?? '' },
    { key: 'openedAt', header: t.colOpened, value: i => i.openedAt, sortable: true, cell: i => <DateTimeText value={i.openedAt}/> },
    { key: 'dueAt', header: t.colDue, value: i => i.dueAt, sortable: true, cell: i => <span data-due={i.overdue ? 'overdue' : undefined}><DateTimeText value={i.dueAt}/></span> },
    { key: 'claimedBy', header: t.colClaimedBy, value: i => i.claimedBy ?? '', cell: i => i.claimedBy ? <PersonRef id={i.claimedBy}/> : '—', searchable: false },
  ], [t])
  return <section aria-labelledby="remote-interventions-title" data-testid="remote-interventions">
    <h2 id="remote-interventions-title">{t.interventionsTitle}</h2>
    <p className="pms-boundary">{t.interventionsHint}</p>
    <ListGrid id="remote-interventions" label={t.interventionsTitle} language={language} rows={o.interventions} columns={columns} rowKey={i => i.id}
      rowLabel={i => `${stateText(t, i.state)} · ${i.summary ?? typeText(t, i.openingType ?? '')}`} onOpen={i => go(interventionHref(vessel, i.id))}
      create={onNew ? { label: t.newIntervention, run: onNew, blocked: o.state !== 'ACTIVE' ? t.blockedNotConfigured : !online ? t.offline : null } : null}
      emptyText={o.state === 'ACTIVE' ? t.noInterventions : t.blockedNotConfigured} exportName="remote-interventions"/>
  </section>
}

function EventGrid({ t, language, events, vessel, go, online, active, onNew, onOpenFrom }: {
  t: Copy; language: Locale; events: readonly remote.RemoteEvent[]; vessel: string; go: (href: string) => void; online: boolean; active: boolean; onNew: (() => void) | null
  onOpenFrom: ((e: remote.RemoteEvent) => void) | null
}) {
  const columns = useMemo<GridColumn<remote.RemoteEvent>[]>(() => [
    { key: 'receivedAt', header: t.colReceived, value: e => e.receivedAt, sortable: true, cell: e => <DateTimeText value={e.receivedAt}/> },
    { key: 'type', header: t.colType, value: e => e.type, text: e => typeText(t, e.type), cell: e => <EventType t={t} e={e}/>,
      filter: occurring(events, e => e.type, v => typeText(t, v)) },
    { key: 'origin', header: t.colOrigin, value: e => e.origin, text: e => word(t, 'origin_' + e.origin) ?? e.origin, cell: e => word(t, 'origin_' + e.origin) ?? e.origin,
      filter: { kind: 'select', options: remote.origins.map(value => ({ value, label: word(t, 'origin_' + value) ?? value })) } },
    { key: 'source', header: t.colSource, value: e => e.source ?? '' },
    { key: 'subject', header: t.colSubjectCode, value: e => e.subjectCode ?? '' },
    { key: 'note', header: t.colNote, value: e => e.note ?? '' },
    { key: 'sourceTime', header: t.colSourceTime, value: e => e.sourceTime, sortable: true, cell: e => <DateTimeText value={e.sourceTime}/> },
    { key: 'intervention', header: t.colIntervention, value: e => e.openedInterventionId ?? e.interventionId ?? '', searchable: false, exported: false,
      cell: e => { const id = e.openedInterventionId ?? e.interventionId; return id ? <a href={interventionHref(vessel, id)} onClick={x => { x.preventDefault(); go(interventionHref(vessel, id)) }}>
        {e.openedInterventionId ? t.openedIntervention : t.linkedIntervention}</a>
        : <>{e.opensAt && <Badge tone="warning" data-opens-at={e.opensAt}>{t.opensAt} <DateTimeText value={e.opensAt}/></Badge>}
          {onOpenFrom && !remote.sourceNoteTypes.includes(e.type) && <> <Button type="button" variant="outline" size="sm" data-open-from={e.id}
            onClick={x => { x.stopPropagation(); onOpenFrom(e) }}>{t.openFromEvent}</Button></>}
          {!e.opensAt && !onOpenFrom && '—'}</> } },
  ], [t, events, vessel, go, onOpenFrom])
  return <section aria-labelledby="remote-events-title" data-testid="remote-events">
    <h2 id="remote-events-title">{t.eventsTitle}</h2>
    <p className="pms-boundary">{t.eventsHint}</p>
    <ListGrid id="remote-events" label={t.eventsTitle} language={language} rows={events} columns={columns} rowKey={e => e.id} rowLabel={e => `${typeText(t, e.type)} · ${e.receivedAt}`}
      onOpen={e => { const id = e.openedInterventionId ?? e.interventionId; if (id) go(interventionHref(vessel, id)) }} initial={{ sort: 'receivedAt', dir: 'desc' }}
      create={onNew ? { label: t.newEvent, run: onNew, blocked: !active ? t.blockedNotConfigured : !online ? t.offline : null } : null}
      emptyText={t.noEvents} exportName="remote-events"/>
  </section>
}
function EventType({ t, e }: { t: Copy; e: remote.RemoteEvent }) {
  const note = remote.sourceNoteTypes.includes(e.type)
  return <span data-type={e.type}>{typeText(t, e.type)}{note && <> <Badge tone="neutral" data-source-note="true">{t.sourceNoteBadge}</Badge></>}</span>
}

function EventForm({ t, types, maxNote, busy, unknown, onCancel, onSubmit, fixedType }: {
  t: Copy; types: readonly string[]; maxNote: number; busy: boolean; unknown: boolean; onCancel: () => void; fixedType?: string
  onSubmit: (body: { type: string; subjectCode: string | null; note: string | null; sourceTime: string | null; interventionId?: string | null }) => void
}) {
  const [type, setType] = useState(fixedType ?? types[0] ?? 'OPERATOR_NOTE'), [subject, setSubject] = useState(''), [note, setNote] = useState(''), [at, setAt] = useState('')
  const [tried, setTried] = useState(false)
  const needsSubject = remote.subjectTypes.includes(type), errors: string[] = []
  if (needsSubject && !remote.isRemoteCode(subject.trim())) errors.push(t.v_subject)
  if (type === 'OPERATOR_NOTE' && !note.trim()) errors.push(t.v_note)
  if (note.trim().length > maxNote) errors.push(t.v_noteLength.replace('{{max}}', String(maxNote)))
  if (at && Number.isNaN(Date.parse(at))) errors.push(t.v_time)
  const submit = (e: FormEvent) => {
    e.preventDefault(); setTried(true)
    if (errors.length) return
    onSubmit({ type, subjectCode: needsSubject ? subject.trim() : null, note: note.trim() || null, sourceTime: at ? new Date(at).toISOString() : null })
  }
  return <form className="pms-form" onSubmit={submit} aria-label={t.eventForm} data-testid="event-form">
    <fieldset disabled={busy}><legend>{t.eventForm}</legend>
      {!fixedType && <Field label={t.colType}><select value={type} onChange={e => setType(e.target.value)}>
        {types.map(x => <option key={x} value={x}>{typeText(t, x)}</option>)}</select></Field>}
      {needsSubject && <Field label={type === 'MODE_CHANGE' ? t.subjectMode : t.subjectStation} hint={t.subjectHint}>
        <input maxLength={remote.limits.code} value={subject} onChange={e => setSubject(e.target.value)}/></Field>}
      <Field label={t.colNote} hint={`${note.length}/${maxNote}`}><textarea rows={3} maxLength={maxNote} value={note} onChange={e => setNote(e.target.value)}/></Field>
      {!fixedType && <Field label={t.colSourceTime} hint={t.sourceTimeHint}><input type="datetime-local" value={at} onChange={e => setAt(e.target.value)}/></Field>}
    </fieldset>
    {type !== 'OPERATOR_NOTE' && <p role="note">{t.declaredNote}</p>}
    {tried && errors.length > 0 && <div role="alert" data-testid="event-errors"><ul>{errors.map(x => <li key={x}>{x}</li>)}</ul></div>}
    <EnterpriseActions layout="form" aria-label={t.eventForm}>
      <Button type="submit" disabled={busy}>{unknown ? t.retry : t.recordEvent}</Button>
      <Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>
    </EnterpriseActions>
  </form>
}
function OpenInterventionForm({ t, from, busy, unknown, onCancel, onSubmit }: {
  t: Copy; from: remote.RemoteEvent | null; busy: boolean; unknown: boolean; onCancel: () => void; onSubmit: (summary: string) => void
}) {
  const [summary, setSummary] = useState(''), [tried, setTried] = useState(false), bad = !summary.trim() || summary.trim().length > remote.limits.summary
  return <form className="pms-form" aria-label={t.newIntervention} data-testid="intervention-form" data-from-event={from?.id} onSubmit={e => { e.preventDefault(); setTried(true); if (!bad) onSubmit(summary.trim()) }}>
    <fieldset disabled={busy}><legend>{t.newIntervention}</legend>
      {from && <p role="note" data-testid="from-event">{t.fromEvent}: {typeText(t, from.type)}{from.source && <> · {from.source}</>}{from.subjectCode && <> · {from.subjectCode}</>} · <DateTimeText value={from.receivedAt}/></p>}
      <Field label={t.colSubject} hint={t.summaryHint}><input maxLength={remote.limits.summary} value={summary} onChange={e => setSummary(e.target.value)}/></Field></fieldset>
    {tried && bad && <p role="alert">{t.v_summary}</p>}
    <EnterpriseActions layout="form" aria-label={t.newIntervention}>
      <Button type="submit" disabled={busy}>{unknown ? t.retry : t.openIntervention}</Button>
      <Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>
    </EnterpriseActions>
  </form>
}

function InterventionView({ t, language, vessel, id, action, actor, go }: {
  t: Copy; language: Locale; vessel: string; id: string; action: string | null; actor: string | null; go: (href: string) => void
}) {
  const online = useOnline()
  const loader = useLoad(useCallback((signal: AbortSignal) => remote.readIntervention(vessel, id, signal), [vessel, id]), `remote/${vessel}/${id}`)
  const overview = useLoad(useCallback((signal: AbortSignal) => remote.readOverview(vessel, signal), [vessel]), `remote/${vessel}/limits`)
  const [done, setDone] = useState<string | null>(null), [noting, setNoting] = useState(false)
  const command = useAttempt(() => loader.reload())
  const back = <EntityBackLink href={overviewHref(vessel)} label={t.backToOverview} go={go}/>
  const value = loader.value
  if (!value) return <>{back}<Boundary t={t}/><LoadIssue t={t} issue={loader.issue} reload={loader.reload}/></>
  const i = value.intervention, busy = command.busy || !online, unknown = command.issue === 'unknown'
  const send = (attempt: { path: string; key: string; body: string }, message: string) => {
    setDone(null)
    void command.run<unknown>(command.pending() ? null : attempt, () => { setDone(message); setNoting(false); go(interventionHref(vessel, i.id)) })
  }
  const closing = action === 'resolve' || action === 'handover' ? action : null
  const canWrite = overview.value?.canWrite ?? false
  return <>
    {back}
    <EnterprisePageHeader title={`${t.interventionTitle} · ${i.summary ?? typeText(t, i.openingType ?? '')}`} description={t.interventionsHint}
      actions={<Button variant="outline" disabled={!online} onClick={() => { command.clear(); loader.reload() }}>{t.refresh}</Button>}/>
    <Boundary t={t}/>
    {!online && <p role="status" data-state="offline">{t.offline}</p>}
    <CommandIssue t={t} command={command} reload={loader.reload}/>
    {done && !command.issue && <p role="status">{done}</p>}
    <section className="pms-panel" data-testid="intervention" data-state={i.state} aria-label={t.interventionTitle}>
      <p><Badge tone={interventionTones[i.state] ?? 'unknown'} data-state={i.state}>{stateText(t, i.state)}</Badge>
        {i.overdue && <> <Badge tone="danger" data-overdue="true">{t.overdue}</Badge></>}</p>
      <dl className="pms-facts">
        <Fact label={t.colTrigger}>{word(t, 'trigger_' + i.trigger) ?? i.trigger}</Fact>
        {i.openingType && <Fact label={t.openingEvent}>{typeText(t, i.openingType)}{i.openingSource && <> · {i.openingSource}</>}{i.openingSubject && <> · {i.openingSubject}</>}</Fact>}
        <Fact label={t.colOpened}><PersonRef id={i.openedBy}/> · <DateTimeText value={i.openedAt}/></Fact>
        <Fact label={t.colDue}><DateTimeText value={i.dueAt}/></Fact>
        <Fact label={t.revision}>{t.profileRevision.replace('{{n}}', String(i.profileRevision))}</Fact>
        {i.claimedBy && <Fact label={t.colClaimedBy}><PersonRef id={i.claimedBy}/> · <DateTimeText value={i.claimedAt}/></Fact>}
        {i.closedBy && <Fact label={t.closedBy}><PersonRef id={i.closedBy}/> · <DateTimeText value={i.closedAt}/></Fact>}
        {i.reason && <Fact label={t.reason}>{i.reason}</Fact>}
        {i.actionTaken && <Fact label={t.actionTaken}>{i.actionTaken}</Fact>}
        {i.recipient && <Fact label={t.recipient}>{i.recipient}</Fact>}
      </dl>
      {remote.live(i.state) && !i.canClaim && !i.canClose && <p role="note" data-blocked="act">{i.state === 'CLAIMED' ? t.claimedByOther : t.noWriteRight}</p>}
      {(i.canClaim || i.canClose) && !closing && <EnterpriseActions align="start" aria-label={t.interventionTitle}>
        {i.canClaim && <Button type="button" disabled={busy} onClick={() => send(remote.claimAttempt(vessel, i.id, i.version, crypto.randomUUID()), t.claimed)}>{unknown ? t.retry : t.claim}</Button>}
        {i.canClose && <Button type="button" disabled={busy} onClick={() => { command.clear(); go(interventionHref(vessel, i.id, 'resolve')) }}>{t.resolve}</Button>}
        {i.canClose && <Button type="button" variant="outline" disabled={busy} onClick={() => { command.clear(); go(interventionHref(vessel, i.id, 'handover')) }}>{t.handOver}</Button>}
      </EnterpriseActions>}
      {closing && i.canClose && <CloseForm key={closing} t={t} kind={closing} busy={busy} unknown={unknown} onCancel={() => go(interventionHref(vessel, i.id))}
        onSubmit={(reason, other) => send(closing === 'resolve'
          ? remote.resolveAttempt(vessel, i.id, { expectedVersion: i.version, reason, actionTaken: other }, crypto.randomUUID())
          : remote.handOverAttempt(vessel, i.id, { expectedVersion: i.version, reason, recipient: other }, crypto.randomUUID()), closing === 'resolve' ? t.resolved : t.handedOver)}/>}
      {closing && !i.canClose && <p role="note">{t.cannotClose}</p>}
    </section>
    <NoticeList t={t} notices={i.notices}/>
    <section aria-labelledby="intervention-events-title" data-testid="intervention-events">
      <h2 id="intervention-events-title">{t.linkedEvents}</h2>
      <p className="pms-boundary">{t.sourceNoteHint}</p>
      {value.events.length === 0 ? <p>{t.noLinkedEvents}</p> : <ul className="pms-list">{value.events.map(e => <li key={e.id} data-type={e.type}>
        <DateTimeText value={e.receivedAt}/> · <EventType t={t} e={e}/> · {word(t, 'origin_' + e.origin) ?? e.origin}{e.source && <> · {e.source}</>}{e.subjectCode && <> · {e.subjectCode}</>}
        {e.note && <> · <span>{e.note}</span></>}{e.id === i.openingEventId && <> <Badge tone="info">{t.openingBadge}</Badge></>}
        {e.origin === 'PERSON' && <small> · <PersonRef id={e.recordedBy} self={actor}/></small>}
      </li>)}</ul>}
      {canWrite && remote.live(i.state) && (noting
        ? <EventForm t={t} types={['OPERATOR_NOTE']} fixedType="OPERATOR_NOTE" maxNote={overview.value?.maxNote ?? 1000} busy={busy} unknown={unknown} onCancel={() => setNoting(false)}
          onSubmit={body => send(remote.recordEventAttempt(vessel, { id: crypto.randomUUID(), type: 'OPERATOR_NOTE', note: body.note, interventionId: i.id }, crypto.randomUUID()), t.eventRecorded)}/>
        : <EnterpriseActions align="start" aria-label={t.linkedEvents}><Button type="button" variant="outline" disabled={busy} onClick={() => { command.clear(); setNoting(true) }}>{t.addNote}</Button></EnterpriseActions>)}
    </section>
    <p className="pms-boundary" lang={language}>{t.humanOnly}</p>
  </>
}

function NoticeList({ t, notices }: { t: Copy; notices: readonly remote.InterventionNotice[] }) {
  return <section aria-labelledby="intervention-notices-title" data-testid="intervention-notices">
    <h2 id="intervention-notices-title">{t.noticesTitle}</h2>
    <p className="pms-boundary">{t.noticesHint}</p>
    {notices.length === 0 ? <p>{t.noticesNone}</p> : <ul className="pms-list">{notices.map(n => <li key={`${n.kind}-${n.step ?? 0}`} data-kind={n.kind} data-state={n.state} data-step={n.step ?? undefined}>
      {n.step != null && <span data-testid="notice-step">{t.noticeStep.replace('{{n}}', String(n.step))} · </span>}<strong>{word(t, 'notice_' + n.kind) ?? n.kind}</strong> <Badge tone={noticeTones[n.state] ?? 'unknown'} data-state={n.state}>{word(t, 'noticeState_' + n.state) ?? n.state}</Badge>
      {n.state === 'RAISED' && <> · {t.noticeRecipients.replace('{{n}}', String(n.recipientCount))}</>}
      {n.targetKind && <> · {word(t, 'target_' + n.targetKind) ?? n.targetKind}</>}
      {n.waitMinutes != null && <> · {t.noticeWait.replace('{{n}}', String(n.waitMinutes))}</>}
      {' · '}<DateTimeText value={n.updatedAt}/>
    </li>)}</ul>}
  </section>
}

function CloseForm({ t, kind, busy, unknown, onCancel, onSubmit }: {
  t: Copy; kind: 'resolve' | 'handover'; busy: boolean; unknown: boolean; onCancel: () => void; onSubmit: (reason: string, other: string) => void
}) {
  const [reason, setReason] = useState(''), [other, setOther] = useState(''), [tried, setTried] = useState(false)
  const resolve = kind === 'resolve', otherMax = resolve ? remote.limits.actionTaken : remote.limits.recipient
  const errors: string[] = []
  if (!reason.trim()) errors.push(t.v_reason)
  if (!other.trim()) errors.push(resolve ? t.v_actionTaken : t.v_recipient)
  const submit = (e: FormEvent) => { e.preventDefault(); setTried(true); if (!errors.length) onSubmit(reason.trim(), other.trim()) }
  return <form className="pms-form" onSubmit={submit} aria-label={resolve ? t.resolve : t.handOver} data-testid={`${kind}-form`} noValidate>
    <fieldset disabled={busy}><legend>{resolve ? t.resolve : t.handOver}</legend>
      <Field label={t.reason}><textarea rows={3} maxLength={remote.limits.reason} value={reason} aria-invalid={tried && !reason.trim() || undefined} onChange={e => setReason(e.target.value)}/></Field>
      {resolve ? <Field label={t.actionTaken} hint={t.actionTakenHint}><textarea rows={4} maxLength={otherMax} value={other} aria-invalid={tried && !other.trim() || undefined} onChange={e => setOther(e.target.value)}/></Field>
        : <Field label={t.recipient} hint={t.recipientHint}><input maxLength={otherMax} value={other} aria-invalid={tried && !other.trim() || undefined} onChange={e => setOther(e.target.value)}/></Field>}
    </fieldset>
    {tried && errors.length > 0 && <div role="alert" data-testid="close-errors"><ul>{errors.map(x => <li key={x}>{x}</li>)}</ul></div>}
    <p role="note">{resolve ? t.resolveNote : t.handOverNote}</p>
    <EnterpriseActions layout="form" aria-label={resolve ? t.resolve : t.handOver}>
      <Button type="submit" disabled={busy}>{unknown ? t.retry : resolve ? t.resolve : t.handOver}</Button>
      <Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>
    </EnterpriseActions>
  </form>
}
