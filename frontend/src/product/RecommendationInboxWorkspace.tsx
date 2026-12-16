import { useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader'
import { EnterpriseActions } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { patternText, type GridColumn } from '../components/patterns'
import { occurring } from './ListGrid'
import { RecordHead } from './OperationRecordView'
import { pathListHref, pathOpener, pathRecordHref, pathRecordKey, readPathRecord, type PathRecord } from './operation-record-route'
import { DateTimeText } from '../components/DateTimeText'
import type { Person } from './management-review-api'
import { isGuid } from './identifiers'
import { decodeRecommendation, dispositions, domains, priorities, recommendationApi, recommendationPath, type Recommendation, type InboxVessel, type RecommendationInbox, type RecommendationRow, type Step } from './follow-up-api'
import { eventText, followUpCopyOf, stateText, useCommand, useOffline, usePageRoute, type FollowUpCopy } from './follow-up-view'
import { Choice, CommandStatus, DateField, day, Facts, Failed, StateBadge } from './FollowUpPageParts'
import { personName } from './management-review-view'
import { RiskField, RiskReason, reasonValid } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import './risk-workspace.css'

// recommendation-inbox; 17.01 §34. Written recommendations of one ship with an owner, a date and an end. The text belongs to its source and is
// never changed here; a follow-up approves nothing and starts no work. The machine origin of the source is closed: no model is approved.
// OP-06: without a vessel the page opens on the follow-ups of every vessel in the reader's scope; ?new=1 on a vessel opens the empty form.
// UX-SAFETY-GRID: a vessel shows the same grid filtered to it. A follow-up opens read only; `mode` opens its plan form or its cancel step.
type Route = PathRecord & { invalid: boolean }
export function readRecommendationRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/recommendation-inbox(?:\/([^/]+))?\/?$/.exec(location.pathname), params = new URLSearchParams(location.search), vessel = match?.[1]?.toLowerCase() ?? null, id = params.get('id')?.toLowerCase() ?? null
  const create = params.get('new'), { bad, mode, list } = readPathRecord(params, id)
  const invalid = !match || vessel !== null && !isGuid(vessel) || [...params.keys()].some(k => k !== 'id' && k !== 'new' && !pathRecordKey(k)) || bad || params.getAll('id').length > 1 || id !== null && (!vessel || !isGuid(id)) ||
    params.getAll('new').length > 1 || create !== null && (create !== '1' || !vessel || id !== null)
  return invalid ? { vessel: null, id: null, invalid } : { vessel, id, invalid, ...(create ? { create: true } : {}), ...(mode ? { mode } : {}), ...(list ? { list } : {}) }
}
const inside = /^\/app\/recommendation-inbox(?:\/|$|\?)/
const path = '/app/recommendation-inbox'
type Fleet = { items: RecommendationRow[]; vessels: InboxVessel[]; people: Person[]; truncated: boolean }
type Loaded = { user: Session; fleet?: Fleet; inbox?: RecommendationInbox; record?: Recommendation }

export function RecommendationInboxWorkspace() {
  const [language, setLanguage] = useAppLanguage(), [route, go] = usePageRoute(inside, readRecommendationRoute), { vessel, id, invalid, create } = route, x = followUpCopyOf(language), { f, r: t } = x, title = x.titles.recommendation, offline = useOffline()
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      const read = (offset: number) => vessel ? recommendationApi.inbox(vessel, offset, signal) : recommendationApi.inboxAll(offset, signal)
      const [inbox, record] = await Promise.all([read(0), vessel && id ? recommendationApi.read(vessel, id, signal) : undefined])
      if (id || create) return { user, inbox, record }
      // At most eight pages are read; past it the grid says that the list is cut.
      const items: RecommendationRow[] = [], people = new Map<string, Person>(); let next = inbox, pages = 1
      for (;;) { items.push(...next.items); next.people.forEach(p => people.set(p.id, p)); if (!next.hasMore || pages >= 8) break; next = await read(items.length); pages++ }
      return { user, inbox, fleet: { items, vessels: next.vessels.filter(v => vessel === null || v.id === vessel), people: [...people.values()], truncated: next.hasMore } }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } }).catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [vessel, id, invalid, create, attempt])
  const command = useCommand(loaded?.user.csrfToken, answer => { const saved = decodeRecommendation(answer, vessel!); setAttempt(n => n + 1); if (saved.row.id !== id || route.mode) go(pathRecordHref(path, { vessel, id: saved.row.id, list: route.list })) })
  const back = pathListHref(path, route), open = pathOpener(path, vessel, go)
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  const send = (suffix: string, body: unknown) => { if (vessel) command.send('POST', recommendationPath(vessel, suffix), body, vessel) }
  const inbox = loaded?.inbox?.vesselId === vessel ? loaded?.inbox : undefined, record = loaded?.record?.row.id === id ? loaded?.record : undefined, busy = command.busy || offline || command.pending !== null

  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="recommendation-main"/>
    <main id="recommendation-main" tabIndex={-1} className="risk-workspace" data-testid="recommendation-inbox">
      <ListHeader language={language} title={title} description={<span className="risk-gate-notice">{f.noticeRec} {f.aiClosed}</span>} note="recommendation" onRefresh={!id && !create ? reload : undefined} refreshDisabled={offline}
        context={vessel && !invalid && !id && !create && <Button variant="link" onClick={() => go('/app/recommendation-inbox')}>{operationCopy(language).backToAll}</Button>}/>
      <CommandStatus command={command} offline={offline} x={x} reload={reload}/>
      {invalid ? <p role="alert">{x.t.invalidRoute}</p> : failed ? <Failed status={failed.status} x={x} reload={reload}/> : !loaded ? <p role="status">{t.loading}</p>
        : !vessel || !id && !create ? loaded.fleet && loaded.inbox?.vesselId === vessel ? <><FleetInbox fleet={loaded.fleet} x={x} language={language} open={open} canWrite={loaded.inbox.canWrite} onVessel={vessel ? undefined : v => go(pathRecordHref(path, { vessel: v, id: null }))}/>
            {inbox && (!inbox.reportsReadable || inbox.reports.length > 0) && <section className="risk-panel" aria-label={f.waiting}>
              {!inbox.reportsReadable && <p className="risk-note" data-state="ACCESS_REQUIRED">{f.reportsHidden}</p>}
              {inbox.reports.length > 0 && <><h2>{f.waiting}</h2><ul className="risk-list">{inbox.reports.map(r => <Report key={r.id} report={r} x={x} busy={busy} canWrite={inbox.canWrite} onFollow={(domain, priority) =>
                send('', { id: crypto.randomUUID(), origin: 'SERVICE_REPORT', sourceId: r.id, sourceRevision: r.revision, title: null, text: null, domain, priority })}/>)}</ul></>}</section>}</> : <p role="status">{t.loading}</p>
        : create ? <><RecordHead language={language} nav={{ back, go }} title={f.newRec}/>{inbox?.canWrite ? <Write x={x} busy={busy} onCancel={() => go(back)} onSave={body => send('', body)}/> : inbox && <p role="note">{x.t.forbidden}</p>}</>
        : !inbox || !record ? <p role="status">{t.loading}</p>
        : <Detail key={`${record.row.id}:${record.version}:${route.mode ?? 'view'}`} record={record} x={x} busy={busy} go={go} send={send} mode={route.mode} back={back} open={mode => go(pathRecordHref(path, { vessel, id, mode, list: route.list }))}/>}
    </main>
  </div>
}
function FleetInbox({ fleet, x, language, open, canWrite, onVessel }: { fleet: Fleet; x: FollowUpCopy; language: Locale; open: ReturnType<typeof pathOpener>; canWrite: boolean; onVessel?: (vessel: string) => void }) {
  const o = operationCopy(language), { f } = x
  const columns: GridColumn<RecommendationRow>[] = [
    { key: 'title', header: o.title, value: r => rowName(r, x), sortable: true },
    { key: 'domain', header: f.domain, value: r => r.domain, cell: r => word(x.domain, '', r.domain),
      filter: { kind: 'select', options: domains.map(d => ({ value: d, label: word(x.domain, '', d) })) } },
    { key: 'priority', header: x.priority, value: r => r.priority, cell: r => word(x.prio, 'prio_', r.priority), filter: occurring(fleet.items, r => r.priority, v => word(x.prio, 'prio_', v)) },
    { key: 'owner', header: x.e.owner, value: r => r.ownerId, cell: r => r.ownerId ? personName(r.ownerId, fleet.people, x) : f.noOwner },
    { key: 'due', header: x.e.due, value: r => r.dueDate, sortable: true, cell: r => <><DateTimeText value={r.dueDate} empty={x.t.notSet}/>{r.overdue && <> <strong data-overdue>{x.e.overdue}</strong></>}</> },
    { key: 'savedAt', header: o.savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
    { key: 'state', keep: true, header: patternText('status', undefined, language), value: r => r.state, cell: r => <StateBadge state={r.state} x={x}/>,
      filter: { kind: 'select', options: [...new Set(fleet.items.map(r => r.state))].map(s => ({ value: s, label: stateText(s, x) })) } },
  ]
  return <OperationGrid id="recommendation-inbox" label={x.s.list} language={language} rows={fleet.items} vessels={fleet.vessels} columns={columns}
    rowLabel={r => `${rowName(r, x)} ${r.vesselCode}`} truncated={fleet.truncated} emptyText={x.r.empty}
    onOpen={r => open(r.vesselId, r.id)} onNew={canWrite ? v => open(v, 'new') : null} onVessel={onVessel}
    extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canPlan, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: word(f, 'sp_', 'CANCEL'), hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}
const originText = (origin: string, x: FollowUpCopy) => word(x.f, 'or_', origin)
const rowName = (r: RecommendationRow, x: FollowUpCopy) => r.title ?? name(originText(r.origin, x), r.source?.reference)
const domainOptions = (x: FollowUpCopy) => domains.map(d => [d, x.domain[d]] as const), priorityOptions = (x: FollowUpCopy) => priorities.map(p => [p, word(x.prio, 'prio_', p)] as const)

function Report({ report, x, busy, canWrite, onFollow }: { report: RecommendationInbox['reports'][number]; x: FollowUpCopy; busy: boolean; canWrite: boolean; onFollow: (domain: string, priority: string) => void }) {
  const [open, setOpen] = useState(false), [domain, setDomain] = useState<string | null>(null), [priority, setPriority] = useState<string | null>(null)
  return <li data-report={report.id}><strong>{name(report.reference, report.serviceProvider)}</strong><p className="risk-text">{report.text}</p>
    {canWrite && (!open ? <Button variant="outline" size="sm" disabled={busy} aria-label={`${x.f.follow}: ${report.reference}`} onClick={() => setOpen(true)}>{x.f.follow}</Button>
      : <><Choice label={x.f.domain} value={domain} options={domainOptions(x)} onChange={setDomain} x={x}/><Choice label={x.priority} value={priority} options={priorityOptions(x)} onChange={setPriority} x={x}/>
          <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => setOpen(false)}>{x.r.cancel}</Button><Button disabled={busy || !domain || !priority} onClick={() => { if (domain && priority) onFollow(domain, priority) }}>{x.f.follow}</Button></EnterpriseActions></>)}</li>
}

function Write({ x, busy, onCancel, onSave }: { x: FollowUpCopy; busy: boolean; onCancel: () => void; onSave: (body: unknown) => void }) {
  const [id] = useState(() => crypto.randomUUID()), [title, setTitle] = useState(''), [text, setText] = useState(''), [domain, setDomain] = useState<string | null>(null), [priority, setPriority] = useState<string | null>(null)
  return <section className="risk-panel risk-editor" aria-label={x.f.newRec}><h2>{x.f.newRec}</h2><p className="risk-note">{x.f.fixedText}</p>
    <RiskField label={x.r.fieldTitle}><input value={title} maxLength={200} onChange={e => setTitle(e.target.value)}/></RiskField>
    <RiskField label={x.f.text}><textarea rows={6} value={text} maxLength={4000} onChange={e => setText(e.target.value)}/></RiskField>
    <Choice label={x.f.domain} value={domain} options={domainOptions(x)} onChange={setDomain} x={x}/><Choice label={x.priority} value={priority} options={priorityOptions(x)} onChange={setPriority} x={x}/>
    <EnterpriseActions><Button variant="outline" disabled={busy} onClick={onCancel}>{x.r.cancel}</Button>
      <Button disabled={busy || title.trim().length < 3 || text.trim().length < 10 || !domain || !priority} onClick={() => onSave({ id, origin: 'PERSON', sourceId: null, sourceRevision: null, title: title.trim(), text: text.trim(), domain, priority })}>{x.c.save}</Button></EnterpriseActions></section>
}

function Detail({ record, x, busy, go, mode, back, open, send }: { record: Recommendation; x: FollowUpCopy; busy: boolean; go: (href: string) => void; mode?: 'edit' | 'remove'; back: string; open: (mode: 'edit' | 'remove') => void; send: (suffix: string, body: unknown) => void }) {
  const { f, r: t } = x, { row } = record, [owner, setOwner] = useState(row.ownerId), [priority, setPriority] = useState<string | null>(row.priority), [due, setDue] = useState(row.dueDate), [reason, setReason] = useState('')
  const [chosen, setChosen] = useState<Step | null>(mode === 'remove' && record.steps.includes('CANCEL') ? 'CANCEL' : null), [why, setWhy] = useState(''), [result, setResult] = useState<string | null>(null), [resume, setResume] = useState<string | null>(null)
  const person = (id: string | null) => id ? personName(id, [...record.people, ...record.owners], x) : f.noOwner, plain = chosen === 'BEGIN' || chosen === 'RESUME'
  const ready = !busy && (plain || reasonValid(why)) && (chosen !== 'CLOSE' || result !== null) && (chosen !== 'DEFER' || resume !== null)
  const options = record.owners.map(p => [p.id, person(p.id)] as const), kept = row.ownerId && !record.owners.some(p => p.id === row.ownerId) ? [[row.ownerId, person(row.ownerId)] as const] : []
  return <section className="risk-panel risk-detail" aria-label={rowName(row, x)}>
    <RecordHead language={x.language} nav={{ back, go }} title={rowName(row, x)} badges={<><StateBadge state={row.state} x={x}/>{row.overdue && <strong data-overdue>{x.e.overdue}</strong>}</>} edit={record.canPlan && mode !== 'edit' ? () => open('edit') : null}
      remove={record.steps.includes('CANCEL') && mode !== 'remove' ? { label: word(f, 'sp_', 'CANCEL'), run: () => open('remove') } : null}/>
    {row.source?.state === 'STALE' ? <p className="risk-banner" role="status" data-state="STALE">{f.sourceStale}</p> : <><h3>{f.text}</h3><p className="risk-text">{record.text ?? x.t.notSet}</p></>}
    <Facts x={x} rows={[[x.o.source, row.source ? <Button key="source" variant="link" onClick={() => go(`/app/service-engineer-report/${record.vesselId}?id=${row.source!.id}`)}>{name(originText(row.origin, x), row.source.reference)}</Button> : originText(row.origin, x)],
      [f.domain, word(x.domain, '', row.domain)], [x.priority, word(x.prio, 'prio_', row.priority)], [x.e.owner, person(row.ownerId)], [x.e.due, <DateTimeText value={row.dueDate} language={x.language} empty={x.t.notSet}/>], ...(row.resumeOn ? [[f.resumeOn, <DateTimeText value={row.resumeOn} language={x.language}/>] as const] : []),
      ...(row.disposition !== 'NONE' ? [[x.t.result, word(f, 'dp_', row.disposition)] as const] : [])]}/>
    {record.canPlan && mode === 'edit' && <fieldset className="risk-decision" disabled={busy}><legend>{f.plan}</legend><p className="risk-note">{f.authorNote}</p><Choice label={x.e.owner} value={owner} options={[...options, ...kept]} onChange={setOwner} x={x} empty={f.noOwner} hint={x.m.personNote}/>
      <Choice label={x.priority} value={priority} options={priorityOptions(x)} onChange={setPriority} x={x}/><DateField label={x.e.due} value={due} min={day()} onChange={setDue}/><RiskReason value={reason} onChange={setReason} t={t}/>
      <Button variant="outline" disabled={!priority || !reasonValid(reason)} onClick={() => send(`/${row.id}/plan`, { expectedVersion: record.version, ownerId: owner, priority, dueDate: due, reason: reason.trim() })}>{x.c.save}</Button></fieldset>}
    {record.steps.length > 0 && <fieldset className="risk-decision" disabled={busy}><legend>{x.o.nextStep}</legend><EnterpriseActions>{record.steps.map(s => <Button key={s} variant="outline" aria-pressed={chosen === s} onClick={() => setChosen(s)}>{word(f, 'sp_', s)}</Button>)}</EnterpriseActions>
      {chosen && <>{chosen === 'CLOSE' && <Choice label={x.t.result} value={result} options={dispositions.map(d => [d, word(f, 'dp_', d)])} onChange={setResult} x={x}/>}
        {chosen === 'DEFER' && <DateField label={f.resumeOn} value={resume} min={day(1)} max={day(365)} onChange={setResume}/>}{!plain && <RiskReason value={why} onChange={setWhy} t={t}/>}
        <Button disabled={!ready} onClick={() => send(`/${row.id}/step`, { expectedVersion: record.version, step: chosen, reason: plain ? null : why.trim(), disposition: chosen === 'CLOSE' ? result : null, resumeOn: chosen === 'DEFER' ? resume : null })}>{x.c.save}: {word(f, 'sp_', chosen)}</Button></>}</fieldset>}
    <details><summary>{t.revisions}</summary><ul>{record.history.map(e => <li key={e.revision}>{e.revision} · {eventText(e.reasonCode, x)} · <StateBadge state={e.state} x={x}/> · {person(e.ownerId)} · {personName(e.actorId, record.people, x)} · {utc(e.savedAt)}{e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </section>
}
