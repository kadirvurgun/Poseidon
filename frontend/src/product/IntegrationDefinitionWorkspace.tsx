import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { connectorPath, decodeConnector, decodeDryRun, decodeMapping, integrationApi, mappingPath, type Connector, type ConnectorContent, type ConnectorOptions, type ConnectorPage, type DryRun, type Head, type Mapping,
  type MappingContent, type MappingOptions, type MappingPage, type SampleValue } from './integration-definition-api'
import { ConnectorCreate, ConnectorEditor, MappingCreate, MappingEditor, SampleForm } from './IntegrationDefinitionForms'
import { authName, blockerText, definitionState, eventName, healthText, integrationCopyOf, missingText, protocolName, refusalText, runtimeText, schemaName, stepName, targetName, type IntegrationCopy } from './integration-definition-view'
import { integrationRunApi, type ActivationPage, type Run, type RunOptions, type RunPage } from './integration-run-api'
import { ConnectorUses, RunDetail, RunList, runsHref } from './IntegrationRuns'
import { personName } from './management-review-view'
import { isSystemActor } from './hr-api'
import { failureKind, freezeRiskCommand, sendRiskCommand, type RiskAttempt } from './risk-api'
import { RiskBanner, RiskReason, reasonValid, type RiskIssue } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import './risk-workspace.css'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo } from './app-navigation';
import { ReturnedNotice } from '../components/ReturnedNotice'
import { BackToList } from '../components/BackToList'
import { ConfirmAction, DefinitionGrid, DefinitionPanel, FourEyesNote, matchesSearch, patternText, type GridCommand } from '../components/patterns'
import { occurring } from './ListGrid'

// connector-catalog and integration-mapping; 63.02 §3-7. Two lists of definitions with the same life: draft, review by another person, new
// version, retirement. Approval covers the text. The
// catalog also has the use of an approved connector for a vessel and the runs of all connections.
export type DefinitionScreen = 'connector-catalog' | 'integration-mapping'
export type DefinitionRoute = { screen: DefinitionScreen; id: string | null; run: string | null; runs: boolean; invalid: boolean }
export function readDefinitionRoute(location: { pathname: string; search: string }): DefinitionRoute {
  const match = /^\/app\/(connector-catalog|integration-mapping)(\/.*)?$/.exec(location.pathname), params = new URLSearchParams(location.search), id = params.get('id')?.toLowerCase() ?? null, run = params.get('run')?.toLowerCase() ?? null, tab = params.get('tab')
  const invalid = !match || !!match[2] && match[2] !== '/' || [...params.keys()].length > 1 || [...params.keys()].some(k => k !== 'id' && (match[1] !== 'connector-catalog' || k !== 'run' && k !== 'tab')) ||
    id !== null && !isGuid(id) || run !== null && !isGuid(run) || tab !== null && tab !== 'runs'
  return { screen: (match?.[1] ?? 'connector-catalog') as DefinitionScreen, id: invalid ? null : id, run: invalid ? null : run, runs: !invalid && (run !== null || tab !== null), invalid }
}
type Connectors = { page: ConnectorPage; record?: Connector; options?: ConnectorOptions; uses?: { options: RunOptions; page: ActivationPage } }
type Mappings = { page: MappingPage; record?: Mapping; options?: MappingOptions }
type Loaded = { user: Session; connectors?: Connectors; mappings?: Mappings; runs?: { page: RunPage; record?: Run } }
type Form = 'create' | 'edit' | null
type Command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => void

export function IntegrationDefinitionWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  // `edit`: the record whose draft editor the row menu asked for; the server still decides whether it may be edited (canEdit).
  const [route, setRoute] = useState(() => readDefinitionRoute(window.location)), [edit, setEdit] = useState<{ id: string; at: number } | null>(null)
  useEffect(() => { const pop = () => setRoute(readDefinitionRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string, edit: string | null = null) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/(connector-catalog|integration-mapping)(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setEdit(edit === null ? null : { id: edit, at: Date.now() }); setRoute(readDefinitionRoute(window.location)) }
    else navigateTo(target)
  }, [])
  return <Surface key={`${route.screen}:${route.id ?? ''}:${route.run ?? ''}:${route.runs}:${edit?.at ?? ''}`} route={route} editing={edit !== null && edit.id === route.id} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route, editing, language, onLanguage, go }: { route: DefinitionRoute; editing: boolean; language: Locale; onLanguage: (value: Locale) => void; go: (href: string, edit?: string | null) => void }) {
  const { screen, id, run, runs, invalid } = route, x = integrationCopyOf(language), { r: t, i } = x, title = x.titles[screen], catalog = screen === 'connector-catalog'
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [offset, setOffset] = useState(0), [useOffset, setUseOffset] = useState(0)
  const [form, setForm] = useState<Form>(editing ? 'edit' : null), [issue, setIssue] = useState<{ kind: RiskIssue; code: string | null }>({ kind: null, code: null }), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<{ frozen: RiskAttempt; back?: string } | null>(null), [offline, setOffline] = useState(() => navigator.onLine === false), [query, setQuery] = useState('')
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      if (runs) { const [page, record] = await Promise.all([integrationRunApi.runs(offset, signal), run ? integrationRunApi.run(run, signal) : undefined]); return { user, runs: { page, record } } }
      if (catalog) {
        // A person without the right to see runs still reads the definition.
        const uses = async (connector: string) => { try { const [options, page] = await Promise.all([integrationRunApi.options(connector, signal), integrationRunApi.activations(connector, useOffset, signal)]); return { options, page } }
          catch (error) { if (error instanceof ApiError && error.status === 403) return undefined; throw error } }
        const [page, record, used] = await Promise.all([integrationApi.connectors(offset, signal), id ? integrationApi.connector(id, signal) : undefined, id ? uses(id) : undefined])
        return { user, connectors: { page, record, uses: used, options: page.canWrite ? await integrationApi.connectorOptions(signal) : undefined } }
      }
      const [page, record] = await Promise.all([integrationApi.mappings(offset, signal), id ? integrationApi.mapping(id, signal) : undefined])
      return { user, mappings: { page, record, options: page.canWrite ? await integrationApi.mappingOptions(signal) : undefined } }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [catalog, id, run, runs, invalid, offset, useOffset, attempt])
  const reload = () => { setFailed(null); setIssue({ kind: null, code: null }); setPending(null); setForm(null); setAttempt(n => n + 1) }

  const here = `/app/${screen}` + (id ? `?id=${id}` : run ? `?run=${run}` : runs ? '?tab=runs' : '')
  const execute = async (frozen: RiskAttempt, back?: string) => {
    if (!loaded?.user.csrfToken) return
    setBusy(true); setPending({ frozen, back }); setIssue({ kind: null, code: null })
    try {
      const answer = await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal), target = back ?? `/app/${screen}?id=${(catalog ? decodeConnector(answer) : decodeMapping(answer)).head.id}`
      setPending(null); setForm(null)
      // Receipt confirmed: the canonical resource identity stays in the URL and the record is read again.
      if (target === here) setAttempt(n => n + 1); else go(target)
    } catch (error) {
      const kind = failureKind(error)
      setIssue({ kind, code: error instanceof ApiError ? error.code : null })
      // The same key and body are kept only while the outcome is unknown (offline or transport failure).
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command: Command = (method, suffix, body) => void execute(freezeRiskCommand(method, (catalog ? connectorPath : mappingPath) + suffix, body, id ?? ''))
  const send = (path: string, body: unknown, back: string) => void execute(freezeRiskCommand('POST', path, body, id ?? run ?? ''), back)
  const locked = busy || offline, close = () => setForm(null), { connectors, mappings } = loaded ?? {}, page = connectors?.page ?? mappings?.page, why = refusalText(issue.code, x)
  const head = [connectors?.record, mappings?.record].find(r => r?.head.id === id)?.head, options = connectors?.options ?? mappings?.options
  const save = (content: ConnectorContent | MappingContent) => { if (head) command('PUT', `/${head.id}/draft`, { expectedVersion: head.version, content }) }
  const create = { x, busy: locked, onCancel: close, onSave: (body: Record<string, unknown>) => command('POST', '', body) }, edit = { x, busy: locked, onCancel: close, onSave: save }
  // UAT2-DEFS-20261207: one compact grid row per definition (name + mono code); the record opens in the side panel.
  const rows: GridRow[] = [...(connectors?.page.items.map(v => ({ id: v.id, code: v.code, title: v.name ?? v.code, state: v.state, versionNo: v.versionNo,
      detail: `${v.company.code} · ${v.connectorType ? word(i, 'ct_', v.connectorType) : x.t.notSet}`, runtime: runtimeText(v.runtimeState, x) + (v.healthState !== 'UNKNOWN' ? ` · ${healthText(v.healthState, x)}` : '') })) ?? []),
    ...(mappings?.page.items.map(v => ({ id: v.id, code: v.code, title: v.code, state: v.state, versionNo: v.versionNo,
      detail: `${v.connector.code} · ${schemaName(v.targetSchema, x)} · ${i.entries}: ${v.entries}`, runtime: runtimeText(v.runtimeState, x) })) ?? [])]
    .filter(v => matchesSearch(query, v.code, v.title, v.detail))

  const commands = definitionCommands<GridRow>({ canWrite: !!options, offline, offlineText: t.offline, language, onNew: () => setForm('create'), onEdit: key => go(`/app/${screen}?id=${key}`, key), onRetire: key => go(`/app/${screen}?id=${key}`) })
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={null} language={language} onLanguageChange={onLanguage} onNavigate={href => go(href)} title={title} mainId="definition-main"/>
    <main id="definition-main" tabIndex={-1} className="risk-workspace" data-testid={screen}>
      <EnterprisePageHeader eyebrow={x.eyebrow} title={title} description={<span className="risk-gate-notice">{catalog ? i.noticeConnector : i.noticeMapping}</span>}/>
      {catalog && <EnterpriseActions><Button variant={runs ? 'outline' : undefined} aria-current={runs ? undefined : 'page'} onClick={() => go(`/app/${screen}`)}>{i.definitions}</Button><Button variant={runs ? undefined : 'outline'} aria-current={runs ? 'page' : undefined} onClick={() => go(runsHref)}>{i.runs}</Button></EnterpriseActions>}
      {connectors?.page.allowList === 'NOT_CONFIGURED' && <p className="risk-banner" role="note" data-state="ALLOW_LIST_NOT_CONFIGURED">{i.allowListMissing}</p>}
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue.kind === 'offline' && <Button variant="outline" disabled={locked} onClick={() => void execute(pending.frozen, pending.back)}>{t.retry}</Button>}
      {why && !head && form === null ? <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div> : <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload}/>}
      {invalid ? <div role="alert"><p>{x.t.invalidRoute}</p><BackToList href={`/app/${screen}`} go={go}/></div>
        : failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? t.offline : i.readFailed}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : loaded?.runs ? <RunList page={loaded.runs.page} current={run} x={x} go={go} setOffset={setOffset}
            panel={loaded.runs.record && <RunDetail key={`${run}:${loaded.runs.record.version}`} record={loaded.runs.record} x={x} busy={locked} send={send} go={go} reload={reload}/>}/>
        : !loaded || !page ? <p role="status">{t.loading}</p>
        : <DefinitionGrid<GridRow> id={`definitions-${screen}`} label={x.s.list} language={language} rows={rows} rowKey={v => v.id} selected={id}
            onSelect={key => go(`/app/${screen}?id=${key}`)} titleHeader={i.definitions} rowTitle={v => v.title} rowMeta={v => v.code}
            search={query} onSearch={setQuery} commands={commands} empty={!page.items.length ? t.empty : undefined}
            // PO6-D (UAT 23.12.2026 "Filtre düğmesi yok"): state, connector and runtime carry column filters, so the grid offers its Filter button.
            columns={[{ key: 'state', header: patternText('status', undefined, language), cell: v => <State state={v.state} x={x}/>, value: v => v.state, filter: occurring(rows, v => v.state, s => definitionState(s as Head['state'], x)) },
              { key: 'version', header: i.versionNo, cell: v => v.versionNo, value: v => v.versionNo, align: 'end' },
              { key: 'detail', header: catalog ? i.connectorType : i.connector, cell: v => v.detail, value: v => v.detail, filter: { kind: 'text' } },
              { key: 'runtime', header: i.runtime, cell: v => v.runtime, value: v => v.runtime, filter: occurring(rows, v => v.runtime, s => s) }]}
            toolbar={(offset > 0 || page.hasMore) ? <><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - page.limit))}>{x.c.previous}</Button>
              <Button variant="outline" disabled={!page.hasMore} onClick={() => setOffset(n => n + page.limit)}>{x.c.next}</Button></> : undefined}
            // UAT5: a new definition and the draft editor open in the side panel; the list stays in view (PO 030 "Ayar ve tanım").
            panel={form === 'create' && (connectors?.options || mappings?.options) ? <DefinitionPanel title={catalog ? i.newConnector : i.newMapping} stage="draft" onClose={close} language={language} testId="definition-form">
                {why && <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div>}
                {connectors?.options ? <ConnectorCreate options={connectors.options} {...create}/> : mappings?.options && <MappingCreate options={mappings.options} {...create}/>}</DefinitionPanel>
              : form === 'edit' && head?.canEdit ? <DefinitionPanel title={head.code} code={`${i.versionNo} ${head.versionNo}`} stage="draft" onClose={close} language={language} testId="definition-form">
                {why && <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div>}
                {connectors?.record ? <ConnectorEditor record={connectors.record} options={connectors.options} {...edit}/> : mappings?.record && <MappingEditor content={mappings.record.content} target={mappings.record.target} {...edit}/>}</DefinitionPanel>
              : head && <Detail key={`${head.id}:${head.version}`} head={head} x={x} busy={locked} command={command} onEdit={() => setForm('edit')} onClose={() => go(`/app/${screen}`)} problem={why}>
              {connectors?.record ? <><ConnectorDetail record={connectors.record} x={x}/>{connectors.uses && <ConnectorUses key={connectors.uses.page.items.map(a => a.id).join()} {...connectors.uses} x={x} busy={locked} send={send} go={go} setOffset={setUseOffset}/>}</> : mappings?.record && <MappingDetail record={mappings.record} user={loaded.user} x={x} busy={locked} go={go}/>}</Detail>}/>}
    </main>
  </div>
}

// Neutral by design: an approved text is not a working connection, and an approved workflow text runs nothing.
export const State = ({ state, x }: { state: Head['state']; x: IntegrationCopy }) => <span className={`risk-badge risk-badge-${state === 'RETIRED' || state === 'REJECTED' || state === 'RETURNED' ? 'muted' : 'open'}`} data-state={state}>{definitionState(state, x)}</span>

/**
 * DEF-GRID-20261215: the row commands of a versioned definition (connector, mapping, workflow, company setting). A version is never deleted: runs and
 * records name the version they used. "Deactivate" opens the record, because retiring needs a written reason there; a version in review has to be decided first.
 */
export function definitionCommands<T extends { id: string; state: string }>({ canWrite, offline, offlineText, language, onNew, onEdit, onRetire, retirable = () => true }: {
  canWrite: boolean; offline: boolean; offlineText: string; language: Locale; onNew: () => void; onEdit: (id: string) => void; onRetire: (id: string) => void; retirable?: (row: T) => boolean }): GridCommand<T>[] {
  if (!canWrite) return []
  const off = offline ? offlineText : null, word = (key: string) => patternText('entity.' + key, undefined, language)
  return [
    { key: 'new', kind: 'new', disabledReason: () => off, run: onNew },
    { key: 'edit', kind: 'edit', disabledReason: rows => off ?? (rows[0] && rows[0].state !== 'DRAFT' && rows[0].state !== 'RETURNED' ? word(rows[0].state === 'IN_REVIEW' ? 'draftLocked' : 'versionLocked') : null), run: rows => onEdit(rows[0].id) },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: row => row.state === 'RETIRED' || !retirable(row), disabledReason: rows => off ?? (rows[0]?.state === 'IN_REVIEW' ? word('draftLocked') : null), run: rows => onRetire(rows[0].id) },
  ]
}

type GridRow = { id: string; code: string; title: string; state: Head['state']; versionNo: number; detail: string; runtime: string }

function Detail({ head, x, busy, command, onEdit, onClose, problem, children }: { head: Head; x: IntegrationCopy; busy: boolean; command: Command; onEdit: () => void; onClose: () => void; problem: string | null; children: ReactNode }) {
  const { i, r: t } = x, [reason, setReason] = useState(''), ready = !busy && reasonValid(reason), { version: expectedVersion, contentHash } = head
  // PO6-A: a step of the administrative import (seed) is the system, never a person.
  const who = (id: string) => isSystemActor(id) ? i.systemActor : personName(id, head.people, x)
  const decide = (decision: string) => command('POST', `/${head.id}/decision`, { expectedVersion, contentHash, decision, reason: reason.trim() })
  const step = (suffix: 'revise' | 'retire') => command('POST', `/${head.id}/${suffix}`, { expectedVersion, reason: reason.trim() })
  const stage = head.state === 'DRAFT' || head.state === 'RETURNED' ? 'draft' as const : head.state === 'IN_REVIEW' ? 'review' as const : head.state === 'APPROVED' ? 'published' as const : 'unknown' as const
  return <DefinitionPanel title={head.code} code={`${i.versionNo} ${head.versionNo}`} stage={stage} onClose={onClose} testId="definition-detail">
    {/* A refusal is shown here, next to the actions, not at the top of the page. */}
    {problem && <div role="alert" className="risk-banner risk-banner-incomplete"><p>{problem}</p></div>}
    <p><State state={head.state} x={x}/> {i.versionNo} {head.versionNo}{head.provenance === 'SyntheticUnverified' && <> · <SystemValue value={head.provenance}/></>}</p>
    <dl className="risk-facts"><dt>{x.m.company}</dt><dd>{name(head.company.code, head.company.name)}</dd><dt>{i.approvedVersion}</dt><dd>{head.approvedVersionNo ?? x.t.notSet}</dd>
      <dt>{i.runtime}</dt><dd data-state={head.runtimeState}>{runtimeText(head.runtimeState, x)}</dd><dt>{i.health}</dt><dd data-state={head.healthState}>{healthText(head.healthState, x)}</dd></dl>
    {head.activationBlockers.length > 0 && <><h3>{i.activation}</h3><ul>{head.activationBlockers.map(code => <li key={code} data-blocker={code}>{blockerText(code, x)}</li>)}</ul></>}
    {children}
    {head.missing.length > 0 && <><h3>{t.blockers}</h3><ul>{head.missing.map(code => <li key={code} data-missing={code}>{missingText(code, x)}</li>)}</ul></>}
    <EnterpriseActions>{head.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{t.edit}</Button>}
      {head.canSubmit && <Button disabled={busy} onClick={() => command('POST', `/${head.id}/submit`, { expectedVersion, contentHash })}>{t.submit}</Button>}</EnterpriseActions>
    <ReturnedNotice state={head.state} history={head.history} person={who}/>
    {head.state === 'IN_REVIEW' && <FourEyesNote>{i.independent}</FourEyesNote>}
    {(head.canDecide || head.canRevise || head.canRetire) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/><EnterpriseActions>
      {head.canDecide && <><ConfirmAction label={i.approveText} disabled={!ready} onConfirm={() => decide('APPROVE')}/><Button variant="outline" disabled={!ready} onClick={() => decide('RETURN')}>{t.returnAction}</Button>
        <ConfirmAction variant="outline" label={t.reject} disabled={!ready} onConfirm={() => decide('REJECT')}/></>}
      {head.canRevise && <Button variant="outline" disabled={!ready} onClick={() => step('revise')}>{i.revise}</Button>}
      {head.canRetire && <ConfirmAction variant="outline" label={i.retire} disabled={!ready} onConfirm={() => step('retire')}/>}</EnterpriseActions></div>}
    <details><summary>{t.revisions}</summary><ul>{head.history.map(e => <li key={e.revision}>{e.revision} · {i.versionNo} {e.versionNo} · {eventName(e.reasonCode, x)} · {definitionState(e.state, x)} · {who(e.actorId)} · {utc(e.savedAt)}
      {e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </DefinitionPanel>
}
type Version<T> = { versionNo: number; state: Head['state']; savedAt: string; content: T }
const Others = <T,>({ versions, x, children }: { versions: Version<T>[]; x: IntegrationCopy; children: (content: T) => ReactNode }) => versions.length === 0 ? null :
  <details><summary>{x.i.otherVersions}</summary>{versions.map(v => <section key={v.versionNo} aria-label={`${x.i.versionNo} ${v.versionNo}`}><h4>{x.i.versionNo} {v.versionNo} · {definitionState(v.state, x)} · {utc(v.savedAt)}</h4>{children(v.content)}</section>)}</details>

function ConnectorDetail({ record, x }: { record: Connector; x: IntegrationCopy }) {
  const { i } = x, none = x.t.notSet, hidden = record.securityFields === 'ACCESS_REQUIRED', { endpoint } = record
  const show = (c: ConnectorContent, address: ReactNode = c.endpointPolicyCode ?? none) => <dl className="risk-facts"><dt>{presentTitle(i.name)}</dt><dd>{c.name ?? none}</dd><dt>{i.connectorType}</dt><dd>{c.connectorType ? word(i, 'ct_', c.connectorType) : none}</dd>
    <dt>{i.direction}</dt><dd>{c.direction ? word(i, 'dir_', c.direction) : none}</dd><dt>{i.protocol}</dt><dd>{c.protocol ? protocolName(c.protocol, x) : none}</dd><dt>{i.authType}</dt><dd>{c.authType ? authName(c.authType, x) : none}</dd>
    {!hidden && <><dt>{i.endpoint}</dt><dd>{address}</dd><dt>{i.secretId}</dt><dd>{c.secretRef ? `${c.secretRef.secretId} · ${i.secretVersion}: ${c.secretRef.versionRef}` : none}</dd></>}
    <dt>{i.domains}</dt><dd>{c.domainCodes.map(d => schemaName(d, x)).join(', ') || none}</dd>
    <dt>{i.schedule}</dt><dd>{c.schedule ? word(i, 'sch_', c.schedule.mode) + (c.schedule.intervalSeconds ? ` · ${i.interval}: ${c.schedule.intervalSeconds}` : '') : none}</dd>
    <dt>{i.criticality}</dt><dd>{c.criticality ? word(i, 'cr_', c.criticality) : none}</dd><dt>{x.e.owner}</dt><dd>{c.ownerId ? personName(c.ownerId, record.head.people, x) : none}</dd><dt>{x.notes}</dt><dd>{c.notes ?? none}</dd></dl>
  return <><h3>{i.definition}</h3>{show(record.content, endpoint ? <>{endpoint.code} · <SystemValue value={endpoint.address}/>{endpoint.state === 'NOT_LISTED' && <> · <strong data-state="NOT_LISTED">{i.ab_endpoint_not_listed}</strong></>}</> : undefined)}
    {hidden && <p className="risk-banner" role="status" data-state="ACCESS_REQUIRED">{i.securityHidden}</p>}
    <Others versions={record.otherVersions} x={x}>{c => show(c)}</Others></>
}

function MappingDetail({ record, user, x, busy, go }: { record: Mapping; user: Session; x: IntegrationCopy; busy: boolean; go: (href: string) => void }) {
  const { i, r: t } = x, [result, setResult] = useState<DryRun | null>(null), [issue, setIssue] = useState<RiskIssue>(null), [running, setRunning] = useState(false), { head, content } = record
  // The check stores nothing on the server and its answer is not kept after the page changes.
  const run = async (values: SampleValue[]) => {
    if (!user.csrfToken) return
    setRunning(true); setResult(null); setIssue(null)
    try { setResult(decodeDryRun(await sendRiskCommand<unknown>(freezeRiskCommand('POST', `${mappingPath}/${head.id}/dry-run`, { expectedRevision: head.revision, values }, head.id), user.csrfToken, new AbortController().signal))) }
    catch (error) { setIssue(failureKind(error)) } finally { setRunning(false) }
  }
  const show = (c: MappingContent) => <>
    <h4>{i.sourceFields}</h4>{!c.sourceFields.length ? <p>{t.empty}</p> : <ul>{c.sourceFields.map(f => <li key={f.path}><SystemValue value={f.path}/> · {word(i, 'ty_', f.type)}{f.stable && <> · {i.stable}</>}{c.identityPaths.includes(f.path) && <> · {i.identity}</>}</li>)}</ul>}
    <h4>{i.entries}</h4>{!c.entries.length ? <p>{t.empty}</p> : <ul>{c.entries.map(e => <li key={e.targetField}><strong>{targetName(e.targetField, x)}</strong> ← {e.literal !== null ? `${i.literal}: ${e.literal}` : e.sourcePaths.join(' + ') || x.t.notSet}
      {e.separator !== null && <> · {i.separator}: <SystemValue value={JSON.stringify(e.separator)}/></>}{e.steps.length > 0 && <> · {e.steps.map(s => stepName(s, x)).join(' → ')}</>}{e.defaultValue !== null && <> · {i.defaultValue}: {e.defaultValue}</>}
      <br/><small>{i.errorPolicy}: {word(i, 'ep_', e.errorPolicy)}{e.notes && <> · {e.notes}</>}</small></li>)}</ul>}</>
  return <><dl className="risk-facts"><dt>{i.connector}</dt><dd><Button variant="link" onClick={() => go(`/app/connector-catalog?id=${record.connector.id}`)}>{name(record.connector.code, record.connector.name)}</Button> · {definitionState(record.connector.state, x)}</dd>
      <dt>{i.target}</dt><dd>{schemaName(record.target.code, x)} · {record.target.templateVersion}</dd></dl>
    <h3>{i.definition}</h3>{show(content)}
    {record.canDryRun && content.sourceFields.length > 0 && <section aria-labelledby="definition-sample"><h3 id="definition-sample">{i.dryRun}</h3><p className="risk-note">{i.dryRunNote}</p>
      <SampleForm fields={content.sourceFields} x={x} busy={busy || running} onRun={values => void run(values)}/>
      <RiskBanner issue={issue} t={t}/>
      {result && <div role="status" data-outcome={result.outcome}><p><strong>{result.outcome === 'MAPPED' ? i.oc_MAPPED : word(i, 'ep_', result.outcome)}</strong></p>
        {result.codes.length > 0 && <ul>{result.codes.map(c => <li key={c}>{word(i, 'rc_', c)}</li>)}</ul>}
        <ul>{result.results.map(r => <li key={r.targetField} data-result={r.state}>{targetName(r.targetField, x)}: {r.state === 'VALUE' ? <SystemValue value={r.value}/> : r.state === 'ERROR' ? word(i, 'rc_', r.code ?? '') : word(i, 'sv_', r.state)}{r.defaultApplied && <> · {i.defaultValue}</>}</li>)}</ul></div>}</section>}
    <Others versions={record.otherVersions} x={x}>{show}</Others></>
}
