import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DefinitionGrid, DefinitionPanel, EntityGrid, matchesSearch, type GridCommand, type GridFilter } from '../components/patterns'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import type { FieldSize } from '../components/patterns/RecordFacts'
import { DecisionForm, openField, useDecisionForm, type DecisionFormState } from './decision-form'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ListGrid, occurring } from './ListGrid'
import { ContextLine, PageActions } from './ContextLine'
import { ApiError, request, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { usePageRoute, useOffline } from './follow-up-view'
import { Facts, showDay, showInstant } from './ideas-risk-view'
import { hrApi, type PersonItem, type PersonLabel } from './hr-api'
import { positionStates, reviewDecisions, reviewStates, splitRefs, talentApi, trainingStates, type Dashboard, type PositionCatalog, type PositionDefinition, type PositionRevision,
  type QualificationList, type QualificationReview, type TrainingGap, type TrainingItem, type TrainingPlan } from './hr-talent-api'
import { TrainingTypeLink, TrainingTypeSelect, trainingTypeSelectCopy, useTrainingTypeOptions } from './TrainingTypeSelect'
import type { TrainingTypeRef } from './training-types-api'
import './ideas-risk.css'
import './hr-talent.css'
import { crewRoleText } from '../lib/crew-role'

// HR-PARTIAL-SCREENS-20261207 (PO UAT U-01): position-definitions, training-plan, crew-qualification-review and crew-hr-dashboard.
// 53.01 paragraph:102 (training.plan / training.record / training.verify) and paragraph:849. The server decides who sees and who may act;
// this page shows its answer. It never verifies a completion, never decides a qualification, never shows fitness for duty and never
// turns a source it may not read into zero.
export const hrTalentCopy = localizedCopy('HrTalent_tsx_copy')
export type HrTalentCopy = (typeof hrTalentCopy)[Locale]
const word = (t: HrTalentCopy, prefix: string, code: string | null | undefined) => code == null ? t.notRecorded : (t as Record<string, string>)[prefix + code] ?? t.unknownValue

export const talentViews = ['position-definitions', 'training-plan', 'crew-qualification-review', 'crew-hr-dashboard'] as const
export type TalentView = typeof talentViews[number]
type Route = { view: TalentView; id: string | null; state: string | null; vessel: string | null; person: string | null; invalid: boolean }
const allowed: Record<TalentView, readonly string[]> = { 'position-definitions': ['id', 'state'], 'training-plan': ['vessel', 'person', 'state'], 'crew-qualification-review': ['id', 'state'], 'crew-hr-dashboard': [] }
const states: Record<TalentView, readonly string[]> = { 'position-definitions': positionStates, 'training-plan': trainingStates, 'crew-qualification-review': reviewStates, 'crew-hr-dashboard': [] }
export function readTalentRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/(position-definitions|training-plan|crew-qualification-review|crew-hr-dashboard)\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const view = (match?.[1] ?? 'crew-hr-dashboard') as TalentView
  const get = (k: string) => params.get(k), id = get('id')?.toLowerCase() ?? null, vessel = get('vessel')?.toLowerCase() ?? null, person = get('person')?.toLowerCase() ?? null, state = get('state')
  const invalid = !match || [...params.keys()].some(k => !allowed[view].includes(k) || params.getAll(k).length > 1) || [id, vessel, person].some(x => x !== null && !isGuid(x)) ||
    state !== null && !states[view].includes(state)
  return invalid ? { view, id: null, state: null, vessel: null, person: null, invalid } : { view, id, state, vessel, person, invalid }
}
const inside = /^\/app\/(position-definitions|training-plan|crew-qualification-review|crew-hr-dashboard)(?:\/|$|\?)/
export const talentHref = (view: TalentView, query: Record<string, string | null | undefined> = {}) => {
  const q = new URLSearchParams(Object.entries(query).filter((e): e is [string, string] => !!e[1])); return `/app/${view}${q.size ? `?${q}` : ''}`
}

const tones: Readonly<Record<string, BadgeTone>> = {
  Active: 'success', Retired: 'neutral', Planned: 'info', Scheduled: 'info', Completed: 'warning', Cancelled: 'neutral', NotVerified: 'unknown', Verified: 'success',
  NoDueDate: 'unknown', OnTrack: 'success', DueSoon: 'warning', Overdue: 'danger', Closed: 'neutral', Open: 'info', NeedsInfo: 'warning', Accepted: 'success', Rejected: 'danger',
  NotDecidedHere: 'unknown',
}
function Status({ t, prefix, code }: { t: HrTalentCopy; prefix: string; code: string }) {
  return <Badge tone={tones[code] ?? 'unknown'} data-state={code}>{word(t, prefix, code)}</Badge>
}
const personName = (t: HrTalentCopy, p: PersonLabel | null) => p === null ? t.ns_Hidden : p.displayName ?? word(t, 'ns_', p.nameState)
const who = (t: HrTalentCopy, id: string, me: string | null) => id === me ? t.you : t.anotherPerson

// One command keeps one Idempotency-Key and body until its outcome is known; an unknown outcome is retried as the same command.
type Frozen = { method: 'POST' | 'PUT'; path: string; key: string; body: string }
type Issue = { kind: 'offline' | 'conflict' | 'refused' | null; code: string | null }
function useTalentCommand(csrf: string | null | undefined, onSaved: () => void) {
  const [busy, setBusy] = useState(false), [issue, setIssue] = useState<Issue>({ kind: null, code: null }), [pending, setPending] = useState<Frozen | null>(null)
  const execute = async (frozen: Frozen) => {
    if (!csrf) return
    setBusy(true); setPending(frozen); setIssue({ kind: null, code: null })
    try {
      await request<unknown>(frozen.path, new AbortController().signal, { method: frozen.method, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': frozen.key }, body: frozen.body })
      setPending(null); onSaved()
    } catch (error) {
      const status = error instanceof ApiError ? error.status : 0, code = error instanceof ApiError ? error.code ?? null : null
      const kind = status === 0 || status >= 500 && status !== 502 ? 'offline' : status === 409 && code === 'version_conflict' ? 'conflict' : 'refused'
      setIssue({ kind, code }); if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  return { busy, issue, pending: issue.kind === 'offline' ? pending : null, retry: () => { if (pending) void execute(pending) }, clear: () => { setPending(null); setIssue({ kind: null, code: null }) },
    send: (method: 'POST' | 'PUT', path: string, body: Record<string, unknown>) => void execute({ method, path: `hr/${path}`, key: crypto.randomUUID(), body: JSON.stringify(body) }) }
}
type Commander = ReturnType<typeof useTalentCommand>
type Send = Commander['send']

const refusals: readonly string[] = ['version_conflict', 'separation_of_duties', 'human_actor_required', 'invalid_transition', 'hr_position_code_duplicate', 'hr_position_definition_inactive',
  'hr_training_item_open', 'training_schedule_incomplete', 'validation_failed', 'permission_denied', 'resource_not_found']
function CommandState({ t, command, offline, onReload }: { t: HrTalentCopy; command: Commander; offline: boolean; onReload: () => void }) {
  const [language] = useAppLanguage()
  if (offline) return <StateMessage kind="offline" title={t.offline}>{t.offlineText}</StateMessage>
  if (command.busy) return <StateMessage kind="loading" title={t.saving}/>
  const { kind, code } = command.issue
  if (kind === null) return null
  if (kind === 'offline') return <StateMessage kind="warning" title={t.sendUnknown} actions={<Button onClick={command.retry}>{t.retry}</Button>}>{t.sendUnknownText}</StateMessage>
  return <StateMessage kind={kind === 'conflict' ? 'warning' : 'error'} title={t.refused} supportCode={code ?? undefined}
    actions={kind === 'conflict' ? <Button variant="outline" onClick={onReload}>{t.reload}</Button> : undefined}>
    {code === 'training_type_inactive' ? trainingTypeSelectCopy[language].inactiveRefused
      : code !== null && refusals.includes(code) ? (t as Record<string, string>)['refused_' + code] : t.refusedText}</StateMessage>
}
function ReadState({ t, failed, onRetry }: { t: HrTalentCopy; failed: ApiError | null; onRetry: () => void }) {
  if (!failed) return <StateMessage kind="loading" title={t.loading}/>
  if (failed.status === 403) return <StateMessage kind="denied" title={t.denied}>{t.deniedText}</StateMessage>
  if (failed.status === 404) return <StateMessage kind="not-found" title={t.notFound}/>
  if (failed.status === 0) return <StateMessage kind="offline" title={t.offline} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.offlineText}</StateMessage>
  return <StateMessage kind="error" title={t.readFailed} supportCode={failed.code} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.readFailedText}</StateMessage>
}

type Data = { kind: 'positions'; value: PositionCatalog } | { kind: 'training'; value: TrainingPlan } | { kind: 'reviews'; value: QualificationList } | { kind: 'dashboard'; value: Dashboard }
const load = (route: Route, signal: AbortSignal): Promise<Data> =>
  route.view === 'position-definitions' ? talentApi.catalog(route.state, signal).then(value => ({ kind: 'positions', value }))
  : route.view === 'training-plan' ? talentApi.plan({ personId: route.person, vesselId: route.vessel, state: route.state }, signal).then(value => ({ kind: 'training', value }))
  : route.view === 'crew-qualification-review' ? talentApi.reviews(route.state, signal).then(value => ({ kind: 'reviews', value }))
  : talentApi.dashboard(signal).then(value => ({ kind: 'dashboard', value }))

export function HrTalentWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = hrTalentCopy[language], offline = useOffline()
  const [route, go] = usePageRoute(inside, readTalentRoute), title = word(t, 'view_', route.view)
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ key: string; attempt: number; value: Data } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  // PO6-A: only what the read depends on reloads the list. Choosing a row (`id`) keeps the list, its search and the editing intent of a row
  // menu; before, every row choice reloaded the page and `Düzenle` arrived as the read-only panel.
  const loadKey = JSON.stringify({ view: route.view, state: route.state, vessel: route.vessel, person: route.person, invalid: route.invalid })
  // Data loaded for an earlier read or attempt is never shown: it is dropped here instead of being reset inside the effect.
  const data = loaded && loaded.key === loadKey && loaded.attempt === attempt ? loaded.value : null
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  // UAT3 B-13: the session is read on its own, so the top context bar (fleet, company, role, sign out) is shown like on the other
  // HR pages even while the list loads or when it fails; before, a failed list also withheld the session from the chrome.
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows the read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    const read = { ...JSON.parse(loadKey) as Omit<Route, 'id'>, id: null }
    if (read.invalid) return
    const controller = new AbortController(), signal = controller.signal
    load(read, signal).then(value => { if (!signal.aborted) { setFailed(null); setLoaded({ key: loadKey, attempt, value }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [loadKey, attempt])
  const command = useTalentCommand(user?.csrfToken, () => setAttempt(n => n + 1))
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  const busy = command.busy || offline || command.pending !== null, me = user?.actorId ?? null
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="hr-talent-main"/>
    <main id="hr-talent-main" tabIndex={-1} className="ir-page" data-testid={`hr-talent-${route.view}`}>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={word(t, 'viewText_', route.view)} actions={<PageActions language={language} disabled={offline || command.busy} onRefresh={reload}/>}/>
      <CommandState t={t} command={command} offline={offline} onReload={reload}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : !data ? <ReadState t={t} failed={failed} onRetry={reload}/>
        : data.kind === 'positions' ? <Positions t={t} language={language} data={data.value} route={route} me={me} go={go} busy={busy} send={command.send}/>
        : data.kind === 'training' ? <Training t={t} language={language} data={data.value} route={route} me={me} go={go} busy={busy} send={command.send}/>
        : data.kind === 'reviews' ? <Reviews t={t} language={language} data={data.value} route={route} me={me} go={go} busy={busy} send={command.send}/>
        : <HrDashboard t={t} language={language} data={data.value} go={go}/>}
    </main>
  </div>
}

type ViewProps<T> = { t: HrTalentCopy; language: string; data: T; route: Route; me: string | null; go: (href: string) => void; busy: boolean; send: Send }

function StateFilter({ t, route, values, prefix, go }: { t: HrTalentCopy; route: Route; values: readonly string[]; prefix: string; go: (href: string) => void }) {
  return <select aria-label={t.state} value={route.state ?? ''} onChange={e => go(talentHref(route.view, { vessel: route.vessel, person: route.person, state: e.target.value }))}>
    <option value="">{t.state}: {t.all}</option>{values.map(s => <option key={s} value={s}>{word(t, prefix, s)}</option>)}</select>
}
const lines = (value: readonly string[]) => value.length ? value.join(', ') : null
function TextArea({ id, label, value, onChange, hint, required = false, form }: { id: string; label: string; value: string; onChange: (v: string) => void; hint?: string; required?: boolean; form?: DecisionFormState }) {
  return <EnterpriseField required={required} label={label} htmlFor={id}><textarea {...form ? form.input(id, hint ? id + '-hint' : undefined) : { id, 'aria-describedby': hint ? id + '-hint' : undefined }} rows={3} value={value} onChange={e => onChange(e.target.value)}/>
    {hint && <small id={id + '-hint'}>{hint}</small>}{form?.error(id)}</EnterpriseField>
}
/** DESIGN-07: `required` adds the shared "(required)" word; inside a form its message stands under the field after a failed press. */
function Input({ id, label, value, onChange, type = 'text', required = false, form, size }: { id: string; label: string; value: string; onChange: (v: string) => void; type?: string; required?: boolean
  form?: DecisionFormState; size?: FieldSize }) {
  return <EnterpriseField size={size ?? (type === 'date' ? 'short' : undefined)} required={required} label={label} htmlFor={id}><input {...form ? form.input(id) : { id }} type={type} value={value} onChange={e => onChange(e.target.value)}/>{form?.error(id)}</EnterpriseField>
}
const orNull = (v: string) => v.trim() === '' ? null : v.trim()

// ---- Position catalog ----------------------------------------------------------------------------------------------------------
// UAT5 (PO 030 "Ayar ve tanım"): the position catalogue as a definition grid. State chips filter on the server, the search box on this page;
// a row and a new position open in the side panel next to the list. Who may write, retire or reactivate stays the server's answer.
function Positions({ t, language, data, route, me, go, busy, send }: ViewProps<PositionCatalog>) {
  const chosen = data.items.find(x => x.id === route.id) ?? null, [creating, setCreating] = useState(false), [query, setQuery] = useState('')
  const rows = data.items.filter(x => matchesSearch(query, x.code, x.title, x.department, x.rankLevel))
  const list = (state: string | null) => talentHref('position-definitions', { state })
  // DEF-GRID-20261215: a position is retired with a reason, never deleted (people and vessel positions refer to it).
  const [editId, setEditId] = useState<string | null>(null), keyOf = (x: PositionDefinition) => `${x.id}:${x.version}`
  const openRow = (key: string, edit?: PositionDefinition) => { setCreating(false); setEditId(edit ? keyOf(edit) : null); go(talentHref('position-definitions', { id: key, state: route.state })) }
  const commands: GridCommand<PositionDefinition>[] = data.capabilities.positionWrite ? [
    { key: 'new', kind: 'new', disabledReason: () => busy ? t.loading : null, run: () => setCreating(true) },
    { key: 'edit', kind: 'edit', hidden: x => !x.allowedActions.includes('Edit'), run: picked => openRow(picked[0].id, picked[0]) },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: x => !x.allowedActions.includes('Retire'), run: picked => openRow(picked[0].id) },
    { key: 'activate', kind: 'activate', hidden: x => !x.allowedActions.includes('Reactivate'), run: picked => openRow(picked[0].id) },
  ] : []
  const panel = creating ? <DefinitionPanel title={t.newPosition} stage="draft" onClose={() => setCreating(false)} language={language as Locale} testId="hr-position-new">
      <PositionForm t={t} record={null} busy={busy} onCancel={() => setCreating(false)} send={(m, p, b) => { setCreating(false); send(m, p, b) }}/></DefinitionPanel>
    : chosen && <PositionSide key={`${keyOf(chosen)}:${editId === keyOf(chosen)}`} startEditing={editId === keyOf(chosen)} t={t} language={language} data={data} position={chosen} me={me} busy={busy} send={send} onClose={() => { setEditId(null); go(list(route.state)) }}/>
  return <section aria-label={t.view_positionList}>
    <DefinitionGrid id="hr-position-catalog" label={t.view_positionList} language={language as Locale} rows={rows} total={data.items.length} rowKey={x => x.id} selected={creating ? null : route.id}
      onSelect={key => openRow(key)} commands={commands} titleHeader={t.titleField} rowTitle={x => x.title} rowMeta={x => x.code}
      categories={[{ key: '', label: t.all }, ...positionStates.map(s => ({ key: s, label: word(t, 'st_', s) }))]} category={route.state ?? ''} onCategory={key => go(list(key || null))}
      search={query} onSearch={setQuery} empty={data.items.length === 0 ? <StateMessage kind="empty" title={t.noPositions}>{t.noPositionsText}</StateMessage> : undefined}
      // PO6-D (UAT 23.12.2026 "Filtre düğmesi yok"): the columns carry their own filters, so the grid offers its Filter button.
      columns={[{ key: 'department', header: t.department, cell: x => x.department ?? t.notRecorded, value: x => x.department ?? '', filter: occurring(data.items, x => x.department, v => v) as GridFilter },
        { key: 'rank', header: t.rankLevel, cell: x => x.rankLevel ?? t.notRecorded, value: x => x.rankLevel ?? '', filter: occurring(data.items, x => x.rankLevel, v => v) as GridFilter },
        { key: 'linked', header: t.linkedPositions, cell: x => x.linkedPositionIds.length, value: x => x.linkedPositionIds.length, align: 'end' },
        { key: 'state', header: t.state, cell: x => <Status t={t} prefix="st_" code={x.state}/>, value: x => x.state, filter: { kind: 'select', options: positionStates.map(s => ({ value: s, label: word(t, 'st_', s) })) } }]}
      panel={panel}/>
    {data.truncated && <p className="ir-note">{t.listTruncated}</p>}
  </section>
}

function PositionForm({ t, record, busy, onCancel, send }: { t: HrTalentCopy; record: PositionDefinition | null; busy: boolean; onCancel: () => void; send: Send }) {
  const [code, setCode] = useState(''), [title, setTitle] = useState(record?.title ?? ''), [department, setDepartment] = useState(record?.department ?? ''), [rank, setRank] = useState(record?.rankLevel ?? '')
  const [certs, setCerts] = useState(record?.requiredCertificates.join('\n') ?? ''), [comps, setComps] = useState(record?.requiredCompetences.join('\n') ?? ''), [reason, setReason] = useState('')
  const submit = () => {
    const body = { expectedVersion: record?.version ?? null, code: record ? null : orNull(code), title: orNull(title), department: orNull(department), rankLevel: orNull(rank),
      requiredCertificates: splitRefs(certs), requiredCompetences: splitRefs(comps), reason: record ? orNull(reason) : null }
    if (record) send('PUT', `position-definitions/${record.id}`, body); else send('POST', 'position-definitions', body)
  }
  const form = useDecisionForm({ code, title, department, rank, certs, comps, reason }, [!record && !code.trim() && openField('hr-position-code', t.code), !title.trim() && openField('hr-position-title', t.titleField),
    !!record && !reason.trim() && openField('hr-position-reason', t.reason)])
  const label = record ? t.editPosition : t.newPosition
  return <DecisionForm label={label} form={form} onSubmit={() => { if (!busy) submit() }}
    start={<Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>} submit={<Button type="submit" disabled={busy}>{t.save}</Button>}>
    {!record && <Input id="hr-position-code" size="short" label={t.code} value={code} onChange={setCode} required form={form}/>}
    <Input id="hr-position-title" label={t.titleField} value={title} onChange={setTitle} required form={form}/>
    <Input id="hr-position-department" label={t.department} value={department} onChange={setDepartment}/>
    <Input id="hr-position-rank" size="short" label={t.rankLevel} value={rank} onChange={setRank}/>
    <TextArea id="hr-position-certs" label={t.requiredCertificates} value={certs} onChange={setCerts} hint={t.refsHint}/>
    <TextArea id="hr-position-comps" label={t.requiredCompetences} value={comps} onChange={setComps} hint={t.refsHint}/>
    {record && <Input id="hr-position-reason" size="full" label={t.reason} value={reason} onChange={setReason} required form={form}/>}
  </DecisionForm>
}

function PositionSide({ startEditing, t, language, data, position, me, busy, send, onClose }: { startEditing: boolean; t: HrTalentCopy; language: string; data: PositionCatalog; position: PositionDefinition; me: string | null; busy: boolean; send: Send; onClose: () => void }) {
  const [editing, setEditing] = useState(startEditing && position.allowedActions.includes('Edit')), [revisions, setRevisions] = useState<PositionRevision[] | null>(null), [revisionsFailed, setRevisionsFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    talentApi.revisions(position.id, controller.signal).then(setRevisions).catch(() => { if (!controller.signal.aborted) setRevisionsFailed(true) })
    return () => controller.abort()
  }, [position.id])
  const writable = data.capabilities.positionWrite
  // UAT QA-060 (29.12.2026): a position definition has no approval step (Active | Retired, saved by one person). The panel showed
  // "Draft ✓ Approval ✓ Published ✓" though nobody approved it; it now shows no publish steps, only the state.
  return <DefinitionPanel title={position.title} code={position.code} onClose={onClose} language={language as Locale} testId="hr-position-side">
    <p><Status t={t} prefix="st_" code={position.state}/></p>
    <Facts rows={[[t.department, position.department], [t.rankLevel, position.rankLevel], [t.requiredCertificates, lines(position.requiredCertificates)],
      [t.requiredCompetences, lines(position.requiredCompetences)], [t.revision, String(position.revision)], [t.updatedAt, showInstant(language, position.updatedAt)]]}/>
    {editing ? <PositionForm t={t} record={position} busy={busy} onCancel={() => setEditing(false)} send={send}/>
      : position.allowedActions.length > 0 && <>
        {position.allowedActions.includes('Edit') && <EnterpriseActions align="start"><Button variant="outline" onClick={() => setEditing(true)} disabled={busy}>{t.editPosition}</Button></EnterpriseActions>}
        {(position.allowedActions.includes('Retire') || position.allowedActions.includes('Reactivate')) && <PositionStatusForm t={t} position={position} busy={busy} send={send}/>}</>}
    <h3>{t.vesselPositions}</h3>
    {data.vesselPositions.length === 0 ? <p className="ir-note">{t.noVesselPositions}</p>
      : <table className="ir-table"><thead><tr><th scope="col">{t.vessel}</th><th scope="col">{t.crewPosition}</th><th scope="col">{t.linkedTo}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></tr></thead>
        <tbody>{data.vesselPositions.map(p => {
          const linkedHere = p.definitionId === position.id, other = p.definitionId && !linkedHere ? data.items.find(x => x.id === p.definitionId)?.code ?? t.otherPosition : null
          const expectedVersion = p.revision > 0 ? p.version : null
          return <tr key={p.crewPositionId}><td>{p.vesselName}</td><td>{crewRoleText(p.code, p.rank, language as Locale)}</td><td>{linkedHere ? position.code : other ?? t.notLinked}</td>
            <td>{writable && (linkedHere ? <Button size="sm" variant="outline" disabled={busy} onClick={() => send('POST', `position-links/${p.crewPositionId}`, { expectedVersion, definitionId: null })}>{t.unlink}</Button>
              : position.state === 'Active' && <Button size="sm" variant="outline" disabled={busy} onClick={() => send('POST', `position-links/${p.crewPositionId}`, { expectedVersion, definitionId: position.id })}>{t.link}</Button>)}</td></tr>
        })}</tbody></table>}
    {data.vesselPositionsTruncated && <p className="ir-note">{t.listTruncated}</p>}
    <h3>{t.history}</h3>
    {revisionsFailed ? <p className="ir-note">{t.readFailed}</p> : revisions === null ? <p className="ir-note">{t.loading}</p>
      : <ol className="ir-history">{revisions.map(r => <li key={r.revision}><strong>{word(t, 'change_', r.change)}</strong> · {t.revision} {r.revision} · {who(t, r.actorId, me)} · {showInstant(language, r.recordedAt)}
        {r.reason && <> · {r.reason}</>}</li>)}</ol>}
  </DefinitionPanel>
}

// DESIGN-07: retiring or reactivating a position is a step with a stated reason, on the shared form layout.
function PositionStatusForm({ t, position, busy, send }: { t: HrTalentCopy; position: PositionDefinition; busy: boolean; send: Send }) {
  const [reason, setReason] = useState('')
  const form = useDecisionForm({ reason }, [!reason.trim() && openField('hr-position-step-reason', t.reason)])
  const step = (action: 'Retire' | 'Reactivate') => { if (!busy && form.pass()) send('POST', `position-definitions/${position.id}/status`, { expectedVersion: position.version, action, reason: orNull(reason) }) }
  const retire = position.allowedActions.includes('Retire'), reactivate = position.allowedActions.includes('Reactivate')
  // Enter in the reason field takes the one step offered; with both offered it only checks the reason.
  return <DecisionForm label={retire && reactivate ? `${t.retire} / ${t.reactivate}` : retire ? t.retire : t.reactivate} form={form}
    onSubmit={() => { if (retire !== reactivate) step(retire ? 'Retire' : 'Reactivate') }}
    start={retire && reactivate ? <Button type="button" variant="outline" onClick={() => step('Retire')} disabled={busy}>{t.retire}</Button> : undefined}
    submit={retire && !reactivate ? <Button type="submit" variant="outline" disabled={busy}>{t.retire}</Button> : <Button type={retire ? 'button' : 'submit'} onClick={retire ? () => step('Reactivate') : undefined} disabled={busy}>{t.reactivate}</Button>}>
    <Input id="hr-position-step-reason" size="full" label={t.reason} value={reason} onChange={setReason} required form={form}/>
  </DecisionForm>
}

// ---- Training plan -------------------------------------------------------------------------------------------------------------
function PersonPicker({ t, value, onChange, error }: { t: HrTalentCopy; value: string | null; onChange: (id: string | null) => void; error?: ReactNode }) {
  const [query, setQuery] = useState(''), [people, setPeople] = useState<PersonItem[] | null>(null), [denied, setDenied] = useState(false)
  const search = useCallback(() => {
    const controller = new AbortController()
    hrApi.people({ q: query, personType: '', masterState: '', legalEntityId: '', offset: 0 }, controller.signal).then(page => { setPeople(page.items); setDenied(false) })
      .catch(error => { setPeople([]); setDenied(error instanceof ApiError && error.status === 403) })
  }, [query])
  return <div className="ir-person-picker">
    {/* DESIGN-07: the person is required; a failed press names it here, at the search that finds people. */}
    <EnterpriseField label={t.personSearch} htmlFor="hr-talent-person-q"><input id="hr-talent-person-q" aria-invalid={error ? true : undefined} aria-describedby={error ? 'hr-talent-person-q-error' : undefined} value={query} onChange={e => setQuery(e.target.value)}/>{error}</EnterpriseField>
    <Button type="button" size="sm" variant="outline" onClick={search}>{t.search}</Button>
    {denied ? <p className="ir-note">{t.personDenied}</p> : people !== null && (people.length === 0 ? <p className="ir-note">{t.noPeople}</p>
      : <EnterpriseField required label={t.person} htmlFor="hr-talent-person"><select id="hr-talent-person" value={value ?? ''} onChange={e => onChange(e.target.value || null)}>
        <option value="">{t.choose}</option>{people.map(p => <option key={p.id} value={p.id}>{personName(t, p)}</option>)}</select></EnterpriseField>)}
  </div>
}

function Training({ t, language, data, route, me, go, busy, send }: ViewProps<TrainingPlan>) {
  const [creating, setCreating] = useState<TrainingGap | 'manual' | null>(null), [open, setOpen] = useState<{ id: string; form: TrainingStep | null } | null>(null)
  const row = data.items.find(x => x.id === open?.id) ?? null
  return <div className="ir-layout ir-layout--single">
    <section aria-label={t.view_trainingList}>
      <ContextLine language={language as Locale} details={<p>{t.threeStatementsText}</p>}><strong>{t.threeStatements}</strong></ContextLine>
      <ListGrid id="hr-training-plan" label={t.view_trainingList} language={language as Locale} rows={data.items} rowKey={x => x.id} rowLabel={x => `${personName(t, x.person)} · ${x.title}`} emptyText={<><strong>{t.noItems}</strong> {t.noItemsText}</>}
        toolbar={<div className="list-toolbar" role="group" aria-label={t.filters}><StateFilter t={t} route={route} values={trainingStates} prefix="tst_" go={go}/>
          {route.person && <Button size="sm" variant="outline" onClick={() => go(talentHref('training-plan', { vessel: route.vessel, state: route.state }))}>{t.allPeople}</Button>}</div>}
        activeKey={creating ? null : open?.id ?? null} onOpen={x => { setCreating(null); setOpen({ id: x.id, form: null }) }} create={data.capabilities.trainingPlan && { label: t.newItem, blocked: busy ? t.saving : null, run: () => setCreating('manual') }}
        panel={creating ? <DefinitionPanel title={t.newItem} stage="draft" onClose={() => setCreating(null)} language={language as Locale} testId="hr-training-new">
            <TrainingForm key={creating === 'manual' ? 'manual' : creating.assignmentId + creating.requirementId} t={t} gap={creating === 'manual' ? null : creating} vessel={route.vessel} busy={busy}
              onCancel={() => setCreating(null)} send={(m, p, b) => { setCreating(null); send(m, p, b) }}/></DefinitionPanel> : row ? <TrainingPanel key={`${row.id}:${row.version}:${open?.form ?? ''}`} t={t} language={language} item={row} me={me} busy={busy} send={send} form={open?.form ?? null} onClose={() => setOpen(null)}
          onForm={form => setOpen({ id: row.id, form })} onPerson={() => go(talentHref('training-plan', { person: row.personId, vessel: route.vessel }))}/> : null}
        columns={[{ key: 'person', header: t.person, value: x => personName(t, x.person), sortable: true }, { key: 'title', header: t.titleField, value: x => x.title, sortable: true,
            cell: x => <>{x.title}{(x.trainingType || x.requirementCode) && <small> · <TrainingTypeLink type={x.trainingType} state={x.trainingTypeState} text={x.requirementCode}/></small>}</> },
          { key: 'state', header: t.state, value: x => x.state, text: x => `${word(t, 'tst_', x.state)}, ${word(t, 'tl_', x.timeliness)}`, cell: x => <><Status t={t} prefix="tst_" code={x.state}/> <Status t={t} prefix="tl_" code={x.timeliness}/></>, sortable: true },
          { key: 'due', header: t.dueDate, value: x => x.dueDate, cell: x => showDay(language, x.dueDate) ?? t.notRecorded, sortable: true }, { key: 'planned', header: t.plannedDate, value: x => x.plannedDate, cell: x => showDay(language, x.plannedDate) ?? t.notRecorded, sortable: true },
          { key: 'provider', header: t.provider, value: x => x.provider, cell: x => x.provider ?? t.notRecorded, sortable: true }, { key: 'completed', header: t.completedLabel, value: x => x.completedOn, cell: x => x.completedOn ? showDay(language, x.completedOn) : t.notCompleted, sortable: true },
          { key: 'verified', header: t.verifiedLabel, value: x => x.verificationState, cell: x => <Status t={t} prefix="ver_" code={x.verificationState}/>, filter: occurring(data.items, x => x.verificationState, v => word(t, 'ver_', v)) },
          { key: 'fitness', header: t.fitnessLabel, cell: x => <Status t={t} prefix="fit_" code={x.fitnessForDuty}/> }]}
        commands={trainingSteps.map(action => ({ key: action, kind: action === 'Edit' ? 'edit' as const : action === 'Cancel' ? 'delete' as const : 'custom' as const, selection: 'one' as const, label: word(t, 'act_', action),
          hidden: (x: TrainingItem) => !x.allowedActions.includes(action), disabledReason: () => busy ? t.saving : null, run: ([x]: readonly TrainingItem[]) => { setCreating(null); setOpen({ id: x.id, form: action }) } }))}/>
      {data.truncated && <p className="ir-note">{t.listTruncated}</p>}
    </section>
    <section className="ir-panel" aria-labelledby="hr-training-gaps">
      <h2 id="hr-training-gaps">{t.gaps}</h2>
      {data.gapState === 'Value' ? (data.gaps.length === 0 ? <StateMessage kind="success" title={t.noGaps}>{t.noGapsText}</StateMessage>
        : <EntityGrid id="hr-training-gaps-grid" label={t.gaps} language={language as Locale} rows={data.gaps} selection="single" exportName="training-gaps"
            rowKey={g => g.assignmentId + g.requirementId} rowLabel={g => `${personName(t, g.person)} · ${g.reference}`}
            columns={[
              { key: 'person', header: t.person, value: g => personName(t, g.person), sortable: true, filter: { kind: 'text' }, keep: true },
              { key: 'requirement', header: t.requirement, value: g => g.reference, sortable: true, filter: { kind: 'text' } },
              { key: 'position', header: t.crewPosition, value: g => g.positionCode ? crewRoleText(g.positionCode, null, language as Locale) : t.notRecorded, sortable: true },
              { key: 'reason', header: t.gapReason, value: g => g.reason, text: g => word(t, 'gr_', g.reason), cell: g => <Status t={t} prefix="gr_" code={g.reason}/>, sortable: true },
            ]}
            commands={data.capabilities.trainingPlan ? [{ key: 'plan', kind: 'custom', selection: 'one', label: t.planGap, disabledReason: () => busy ? t.saving : null, run: ([g]) => setCreating(g) }] : []}/>)
        : <StateMessage kind={data.gapState === 'NotRequested' ? 'info' : 'unknown'} title={word(t, 'gap_', data.gapState)}>{word(t, 'gapText_', data.gapState)}</StateMessage>}
      {data.gapState === 'NotRequested' && <p><Button variant="outline" onClick={() => go('/app/training-position-matrix')}>{t.toMatrix}</Button></p>}
      {data.gapsTruncated && <p className="ir-note">{t.listTruncated}</p>}
    </section>
  </div>
}

const trainingSteps = ['Edit', 'Schedule', 'Complete', 'Verify', 'Cancel'] as const
type TrainingStep = typeof trainingSteps[number]
/** One item beside the list: what is recorded, the step the reader chose (the server offers it) and the history. A verified item has no step. */
function TrainingPanel({ t, language, item, me, busy, send, form: open, onForm, onClose, onPerson }: { t: HrTalentCopy; language: string; item: TrainingItem; me: string | null; busy: boolean; send: Send; form: TrainingStep | null
  onForm: (form: TrainingStep | null) => void; onClose: () => void; onPerson: () => void }) {
  const recorded = !!item.plannedDate && !!item.provider, allowed = open && item.allowedActions.includes(open) ? open : null
  return <DefinitionPanel title={item.title} eyebrow={t.view_trainingList} onClose={onClose} language={language as Locale} testId="training-item"
    actions={!allowed && item.allowedActions.length > 0 ? trainingSteps.filter(a => item.allowedActions.includes(a)).map(a => <Button key={a} size="sm" variant={a === 'Edit' ? 'default' : 'outline'} disabled={busy} onClick={() => onForm(a)}>{word(t, 'act_', a)}</Button>) : undefined}>
    <Facts rows={[[t.person, <Button key="p" variant="link" onClick={onPerson}>{personName(t, item.person)}</Button>], [t.state, <Status key="s" t={t} prefix="tst_" code={item.state}/>], [t.dueDate, showDay(language, item.dueDate)], [t.plannedDate, showDay(language, item.plannedDate)],
      [t.provider, item.provider], [t.completedLabel, item.completedOn ? showDay(language, item.completedOn) : t.notCompleted], [t.verifiedLabel, <Status key="v" t={t} prefix="ver_" code={item.verificationState}/>], [t.fitnessLabel, <Status key="f" t={t} prefix="fit_" code={item.fitnessForDuty}/>]]}/>
    {allowed && <TrainingStepForm t={t} item={item} allowed={allowed} recorded={recorded} busy={busy} onClose={() => onForm(null)} send={send}/>}
    <h3>{t.history}</h3>
    <ol className="ir-history">{item.history.map(e => <li key={e.revision}><strong>{word(t, 'act_', e.action)}</strong> · {word(t, 'tst_', e.state)} · {word(t, 'ver_', e.verificationState)} · {who(t, e.actorId, me)} · {showInstant(language, e.recordedAt)}{e.reason && <> · {e.reason}</>}</li>)}</ol>
  </DefinitionPanel>
}
// DESIGN-07: the step the reader chose, on the shared form layout. Verify records the verification of a person; nothing is preset.
function TrainingStepForm({ t, item, allowed, recorded, busy, onClose, send }: { t: HrTalentCopy; item: TrainingItem; allowed: TrainingStep; recorded: boolean; busy: boolean; onClose: () => void; send: Send }) {
  const [planned, setPlanned] = useState(item.plannedDate ?? ''), [provider, setProvider] = useState(item.provider ?? ''), [completedOn, setCompletedOn] = useState(''), [reason, setReason] = useState('')
  const [due, setDue] = useState(item.dueDate ?? ''), [title, setTitle] = useState(item.title), [type, setType] = useState<TrainingTypeRef | null>(item.trainingType)
  const step = (path: 'status' | 'completion' | 'verification', action: string, extra: Record<string, unknown> = {}) =>
    send('POST', `training-plan/${item.id}/${path}`, { expectedVersion: item.version, action, ...extra })
  // MD-03: the edit replaces the item with its training type; without a chosen type the recorded code text is kept as it was.
  const save = () => send('PUT', `training-plan/${item.id}`, { expectedVersion: item.version, requirementCode: type ? null : item.requirementCode, ...type ? { trainingTypeId: type.id } : {},
    title: orNull(title), dueDate: orNull(due), plannedDate: orNull(planned), provider: orNull(provider) })
  const plan = allowed === 'Edit' || allowed === 'Schedule' && !recorded, id = (name: string) => `tp-${name}-${item.id}`
  const form = useDecisionForm({ planned, provider, completedOn, reason, due, title, type }, [allowed === 'Edit' && !title.trim() && openField(id('title'), t.titleField),
    allowed === 'Schedule' && !recorded && planned === '' && openField(id('planned'), t.plannedDate), allowed === 'Schedule' && !recorded && !provider.trim() && openField(id('provider'), t.provider),
    allowed === 'Complete' && completedOn === '' && openField(id('done'), t.completedOn), allowed === 'Cancel' && !reason.trim() && openField(id('reason'), t.reason)])
  const submit = () => {
    if (allowed === 'Edit' || allowed === 'Schedule' && !recorded) save()
    else if (allowed === 'Schedule') step('status', 'Schedule')
    else if (allowed === 'Complete') step('completion', 'Complete', { completedOn: orNull(completedOn) })
    else if (allowed === 'Verify') step('verification', 'Verify')
    else step('status', 'Cancel', { reason: orNull(reason) })
    onClose()
  }
  return <DecisionForm label={word(t, 'act_', allowed)} form={form} onSubmit={() => { if (!busy) submit() }}
    after={<>{allowed === 'Schedule' && !recorded && <p className="ir-note">{t.scheduleHint}</p>}{allowed === 'Complete' && <p className="ir-note">{t.completeHint}</p>}</>}
    start={<Button type="button" variant="outline" onClick={onClose}>{t.cancel}</Button>}
    submit={<Button type="submit" disabled={busy}>{['Edit', 'Complete'].includes(allowed) || plan ? t.save : word(t, 'act_', allowed)}</Button>}>
    {allowed === 'Edit' && <><Input id={id('title')} label={t.titleField} value={title} onChange={setTitle} required form={form}/><Input id={id('due')} label={t.dueDate} type="date" value={due} onChange={setDue}/>
      {/* QA MD-03 #1: a gap item of a certificate/medical/endorsement/competence requirement names no training type. */}
      {!(item.requirementId && item.trainingTypeState === 'None' && !item.trainingType) && <TrainingTypeField id={id('type')} value={type} current={item.trainingType} onChange={setType}/>}</>}
    {plan && <><Input id={id('planned')} label={t.plannedDate} type="date" value={planned} onChange={setPlanned} required={allowed === 'Schedule'} form={form}/>
      <Input id={id('provider')} label={t.provider} value={provider} onChange={setProvider} required={allowed === 'Schedule'} form={form}/></>}
    {allowed === 'Complete' && <Input id={id('done')} label={t.completedOn} type="date" value={completedOn} onChange={setCompletedOn} required form={form}/>}
    {allowed === 'Cancel' && <Input id={id('reason')} size="full" label={t.reason} value={reason} onChange={setReason} required form={form}/>}
  </DecisionForm>
}
// Scheduling needs a planned date and a provider on the item (server rule): without them the Schedule button first opens the form that
// saves both on the item; the Schedule step itself is sent only when both are already recorded.

// MD-03: the training type comes from the tenant catalog (Active types only for a new choice), never typed as a free code.
function TrainingTypeField({ id, value, current, onChange }: { id: string; value: TrainingTypeRef | null; current: TrainingTypeRef | null; onChange: (type: TrainingTypeRef | null) => void }) {
  const options = useTrainingTypeOptions()
  return <TrainingTypeSelect id={id} value={value?.id ?? ''} current={current} options={options} onChange={onChange}/>
}

function TrainingForm({ t, gap, vessel, busy, onCancel, send }: { t: HrTalentCopy; gap: TrainingGap | null; vessel: string | null; busy: boolean; onCancel: () => void; send: Send }) {
  const [person, setPerson] = useState<string | null>(gap?.personId ?? null), [title, setTitle] = useState(gap ? gap.reference : ''), [type, setType] = useState<TrainingTypeRef | null>(null)
  const [due, setDue] = useState(''), [planned, setPlanned] = useState(''), [provider, setProvider] = useState('')
  const form = useDecisionForm({ person, title, type, due, planned, provider }, [person === null && openField('hr-talent-person-q', t.person), !title.trim() && openField('tp-new-title', t.titleField)])
  return <DecisionForm label={t.newItem} form={form} onSubmit={() => { if (!busy) send('POST', 'training-plan', { personId: person, vesselId: gap ? vessel : null,
    // A gap item keeps the matrix reference as its code (the server links the requirement's own training type); a chosen type gives its code.
    requirementId: gap?.requirementId ?? null, requirementCode: type ? null : gap?.reference ?? null, ...type ? { trainingTypeId: type.id } : {}, title: orNull(title), dueDate: orNull(due), plannedDate: orNull(planned), provider: orNull(provider) }) }}
    intro={gap ? <p>{t.person}: <strong>{personName(t, gap.person)}</strong> · {t.source}: {t.src_MatrixGap}</p> : <PersonPicker t={t} value={person} onChange={setPerson} error={form.error('hr-talent-person-q')}/>}
    start={<Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>} submit={<Button type="submit" disabled={busy}>{t.save}</Button>}>
    <Input id="tp-new-title" label={t.titleField} value={title} onChange={setTitle} required form={form}/>
    {(!gap || ['TRAINING', 'FAMILIARIZATION'].includes(gap.requirementType)) && <TrainingTypeField id="tp-new-type" value={type} current={null} onChange={setType}/>}
    <Input id="tp-new-due" label={t.dueDate} type="date" value={due} onChange={setDue}/>
    <Input id="tp-new-planned" label={t.plannedDate} type="date" value={planned} onChange={setPlanned}/>
    <Input id="tp-new-provider" label={t.provider} value={provider} onChange={setProvider}/>
  </DecisionForm>
}

// ---- Qualification review ------------------------------------------------------------------------------------------------------
// DESIGN-07: the qualification decision of another person, on the shared form layout. No decision is preselected; Accepted needs evidence.
function ReviewDecisionForm({ t, review, busy, send }: { t: HrTalentCopy; review: QualificationReview; busy: boolean; send: Send }) {
  const [decision, setDecision] = useState(''), [reason, setReason] = useState(''), [evidence, setEvidence] = useState('')
  const refs = splitRefs(evidence)
  const form = useDecisionForm({ decision, reason, evidence }, [!decision && openField('qr-decision', t.decision), !reason.trim() && openField('qr-reason', t.reason),
    decision === 'Accepted' && refs.length === 0 && openField('qr-evidence', t.evidenceRefs)])
  return <DecisionForm label={t.decide} form={form} onSubmit={() => { if (!busy) send('POST', `qualification-reviews/${review.id}/decision`,
      { expectedVersion: review.version, decision, reason: orNull(reason), evidenceRefs: refs.length ? refs : null }) }}
    submit={<Button type="submit" disabled={busy}>{t.decide}</Button>}>
    <EnterpriseField size="short" required label={t.decision} htmlFor="qr-decision"><select {...form.input('qr-decision')} value={decision} onChange={e => setDecision(e.target.value)}>
      <option value="">{t.choose}</option>{reviewDecisions.map(d => <option key={d} value={d}>{word(t, 'dec_', d)}</option>)}</select>{form.error('qr-decision')}</EnterpriseField>
    <Input id="qr-reason" label={t.reason} value={reason} onChange={setReason} required form={form}/>
    <TextArea id="qr-evidence" label={t.evidenceRefs} value={evidence} onChange={setEvidence} hint={t.evidenceHint} required={decision === 'Accepted'} form={form}/>
  </DecisionForm>
}
function Reviews({ t, language, data, route, me, go, busy, send }: ViewProps<QualificationList>) {
  const chosen = data.items.find(x => x.id === route.id) ?? null, [opening, setOpening] = useState(false)
  const show = (x: QualificationReview) => go(talentHref('crew-qualification-review', { id: x.id, state: route.state }))
  return <div className="ir-layout">
    <section aria-label={t.view_reviewList}>
      <ContextLine language={language as Locale} details={<p>{t.humanOnlyText}</p>}><strong>{t.humanOnly}</strong></ContextLine>
      <ListGrid id="hr-qualification-reviews" label={t.view_reviewList} language={language as Locale} rows={data.items} rowKey={x => x.id} rowLabel={x => `${personName(t, x.person)} · ${x.subject}`} emptyText={<><strong>{t.noReviews}</strong> {t.noReviewsText}</>} activeKey={route.id}
        onOpen={show} create={data.capabilities.qualificationWrite && { label: t.openReview, blocked: busy ? t.saving : null, run: () => setOpening(true) }}
        toolbar={<div className="list-toolbar" role="group" aria-label={t.filters}><StateFilter t={t} route={route} values={reviewStates} prefix="rst_" go={go}/></div>}
        panel={opening ? <DefinitionPanel title={t.openReview} stage="draft" onClose={() => setOpening(false)} language={language as Locale} testId="hr-review-new"><OpenReviewForm t={t} busy={busy} onCancel={() => setOpening(false)} send={(m, p, b) => { setOpening(false); send(m, p, b) }}/></DefinitionPanel> : null}
        columns={[{ key: 'person', header: t.person, value: x => personName(t, x.person), sortable: true }, { key: 'subject', header: t.subject, value: x => x.subject, sortable: true }, { key: 'position', header: t.positionDefinition, value: x => x.positionCode ? crewRoleText(x.positionCode, null, language as Locale) : null, cell: x => x.positionCode ? crewRoleText(x.positionCode, null, language as Locale) : t.notRecorded, sortable: true },
          { key: 'state', header: t.state, value: x => x.state, text: x => word(t, 'rst_', x.state), cell: x => <Status t={t} prefix="rst_" code={x.state}/>, sortable: true }, { key: 'openedAt', header: t.openedAt, value: x => x.openedAt, cell: x => showInstant(language, x.openedAt), sortable: true }]}
        commands={[{ key: 'decide', kind: 'custom', selection: 'one', label: t.decide, hidden: x => !x.allowedActions.includes('Decide'), run: ([x]) => show(x) }]}/>
      {data.truncated && <p className="ir-note">{t.listTruncated}</p>}
    </section>
    {chosen && <ReviewSide key={`${chosen.id}:${chosen.version}`} t={t} language={language} review={chosen} me={me} busy={busy} send={send}/>}
  </div>
}

function OpenReviewForm({ t, busy, onCancel, send }: { t: HrTalentCopy; busy: boolean; onCancel: () => void; send: Send }) {
  const [person, setPerson] = useState<string | null>(null), [subject, setSubject] = useState('')
  const form = useDecisionForm({ person, subject }, [person === null && openField('hr-talent-person-q', t.person), !subject.trim() && openField('qr-subject', t.subject)])
  return <DecisionForm label={t.openReview} form={form} onSubmit={() => { if (!busy) send('POST', 'qualification-reviews', { personId: person, vesselId: null, positionDefinitionId: null, subject: orNull(subject) }) }}
    intro={<PersonPicker t={t} value={person} onChange={setPerson} error={form.error('hr-talent-person-q')}/>}
    start={<Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>} submit={<Button type="submit" disabled={busy}>{t.save}</Button>}>
    <Input id="qr-subject" size="full" label={t.subject} value={subject} onChange={setSubject} required form={form}/>
  </DecisionForm>
}

function ReviewSide({ t, language, review, me, busy, send }: { t: HrTalentCopy; language: string; review: QualificationReview; me: string | null; busy: boolean; send: Send }) {
  return <aside className="ir-panel ir-side" aria-labelledby="qr-side-title">
    <h2 id="qr-side-title">{personName(t, review.person)} · {review.subject}</h2>
    <p><Status t={t} prefix="rst_" code={review.state}/></p>
    <Facts rows={[[t.positionDefinition, review.positionCode && crewRoleText(review.positionCode, null, language as Locale)], [t.openedBy, who(t, review.openedBy, me)], [t.openedAt, showInstant(language, review.openedAt)]]}/>
    {review.allowedActions.includes('Decide') ? <ReviewDecisionForm t={t} review={review} busy={busy} send={send}/>
 : (review.state === 'Open' || review.state === 'NeedsInfo') && <p className="ir-note">{review.openedBy === me ? t.notYourDecision : t.noDecideRight}</p>}
    <h3>{t.decisions}</h3>
    {review.decisions.length === 0 ? <p className="ir-note">{t.noDecisions}</p>
      : <ol className="ir-history">{review.decisions.map(d => <li key={d.sequence}><strong>{word(t, 'dec_', d.decision)}</strong> · {who(t, d.reviewerId, me)} · {showInstant(language, d.decidedAt)}
        <br/>{d.reason}{d.evidenceRefs.length > 0 && <> · {t.evidenceRefs}: {d.evidenceRefs.join(', ')}</>}</li>)}</ol>}
  </aside>
}

// ---- HR manager dashboard ------------------------------------------------------------------------------------------------------
function HrDashboard({ t, language, data, go }: { t: HrTalentCopy; language: string; data: Dashboard; go: (href: string) => void }) {
  const headcount = (state: string, rows: Dashboard['companies'], label: string, id: string) => <section className="ir-panel" aria-labelledby={id}>
    <h2 id={id}>{label}</h2>
    {state !== 'Value' ? <StateMessage kind="unknown" title={word(t, 'ms_', state)}>{t.noData}</StateMessage>
      : rows.length === 0 ? <StateMessage kind="empty" title={t.noData}/>
      : <table className="ir-table"><thead><tr><th scope="col">{t.code}</th><th scope="col">{t.name}</th><th scope="col">{t.headcount}</th></tr></thead>
        <tbody>{rows.map(r => <tr key={r.id}><td>{r.code}</td><td>{r.name}</td><td>{r.count}</td></tr>)}</tbody></table>}
  </section>
  return <div className="ir-layout ir-layout--single">
    <p className="ir-note">{t.asOf}: {showDay(language, data.asOf)} · {t.windowDays}: {data.windowDays}</p>
    <ul className="ir-metrics" aria-label={t.view_dashboardMetrics}>{data.metrics.map(m => <li key={m.key} className="ir-panel" data-state={m.state}>
      <h2>{word(t, 'metric_', m.key)}</h2>
      {m.state === 'Value' ? <p className="ir-metric-value">{m.value}</p> : <p><Badge tone="unknown">{word(t, 'ms_', m.state)}</Badge> <span className="ir-note">{t.noData}</span></p>}
      <Button size="sm" variant="outline" onClick={() => go(m.href)}>{t.openSource}</Button>
    </li>)}</ul>
    {headcount(data.companyHeadcountState, data.companies, t.companyHeadcount, 'hr-dash-companies')}
    {headcount(data.vesselHeadcountState, data.vessels, t.vesselHeadcount, 'hr-dash-vessels')}
  </div>
}
