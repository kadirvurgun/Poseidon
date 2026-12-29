import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader, EnterprisePagination, RefreshButton } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { InvitationLifetimeSetting, useAdminCommand } from './UserAdminWorkspace'
import { CompanyRulesPanel } from './CompanyRulesPanel'
import { UsageHealthPanel } from './UsageHealthPanel'
import { ChangeDetail, DefinitionDetail, DraftForm } from './ParameterPanels'
import { RevisionBadge, RiskBadge, ScopeView, ValueView, When, parameterCopy, word, type Copy } from './parameter-view'
import { ListGrid } from './ListGrid'
import type { GridColumn } from '../components/patterns'
import { ParameterGrid, filterGrid, gridHref } from './ParameterGrid'
import { ParameterSchedule } from './ParameterSchedule'
import { ParameterSettings, lastSettingsHref } from './ParameterSettings'
import { parameterName } from './parameter-catalog'
import { classifications, invitationLifetimeKey, inventoryStatuses, ownerScreenHref, parameterApi, parameterKey, risks, sendParameter, type Change, type ChangePage, type ChangeSummary, type Definition, type Inventory,
  type InventoryItem, type ParameterValue } from './parameter-api'
import './parameter.css'
import { DetailDrawer, DrawerLayout } from '../components/manage'
import { SystemValue } from '../components/CodeLabel'
import { documentTitle } from './parameter-presentation'
import { TechnicalDetails } from '../components/TechnicalDetails'
import { navigateTo } from './app-navigation';
import { leaveThen } from './leave-guard';
import { personLabel } from '../lib/person-label'

// 54.01 section 6, CFG-S01..S07 "Parametreler ve sistem tanımları" (13.05 module 24 tenant-configuration). The server owns
// every rule: visibility, typed validation, separation of duties and activation. A definition that is not implemented is
// listed with its owner document and can never be edited; nothing on this page invents a value, an impact or a heartbeat.
const base = '/app/tenant-configuration'
const pageSize = 25
export type InventoryQuery = { q: string; owner: string; risk: string; kind: string; status: string; offset: number; all?: boolean }
const emptyQuery: InventoryQuery = { q: '', owner: '', risk: '', kind: '', status: '', offset: 0 }
export type ParameterRoute = { invalid: boolean } & (
  { view: 'inventory'; query: InventoryQuery } | { view: 'definition'; key: string } | { view: 'new'; key: string; change: string | null; revision: string | null; reset: boolean } |
  { view: 'changes'; all: boolean; offset: number } | { view: 'change'; id: string } | { view: 'schedule'; offset: number } | { view: 'registry' } | { view: 'consumers' } | { view: 'rules' })
const tabs = ['inventory', 'changes', 'schedule', 'registry', 'consumers', 'rules'] as const
const tabHref = (tab: typeof tabs[number]) => tab === 'inventory' ? base : `${base}/${tab}`

export function readParameterRoute(href: string): ParameterRoute {
  const url = new URL(href, 'http://local'), p = url.searchParams
  const invalid: ParameterRoute = { view: 'inventory', query: emptyQuery, invalid: true }
  const m = /^\/app\/tenant-configuration(?:\/([a-z]+)(?:\/([^/]+))?)?\/?$/.exec(url.pathname)
  const only = (...names: string[]) => [...p.keys()].every(k => names.includes(k) && p.getAll(k).length === 1)
  const offsetText = p.get('offset') ?? '0'
  if (!m || !/^\d{1,6}$/.test(offsetText)) return invalid
  const [, section, id] = m, offset = Number(offsetText)
  if (section === undefined) {
    // PO6-B: all=1 also lists the settings that cannot be changed on this screen.
    const query = { q: p.get('q') ?? '', owner: p.get('owner') ?? '', risk: p.get('risk') ?? '', kind: p.get('kind') ?? '', status: p.get('status') ?? '', offset, all: p.get('all') === '1' }
    const known = (value: string, values: readonly string[]) => value === '' || values.includes(value)
    return only('q', 'owner', 'risk', 'kind', 'status', 'offset', 'all') && [null, '1'].includes(p.get('all')) && query.q.length <= 128 && query.owner.length <= 64 && known(query.risk, risks) && known(query.kind, classifications) &&
      known(query.status, inventoryStatuses) ? { view: 'inventory', query, invalid: false } : invalid
  }
  if (section === 'definitions' && parameterKey(id) && only()) return { view: 'definition', key: id, invalid: false }
  if (section === 'new' && parameterKey(id) && only('change', 'revision', 'reset')) {
    // UXF-03: reset=1 opens the proposal with the default value filled in; it never combines with a copied revision.
    const change = p.get('change'), revision = p.get('revision'), reset = p.get('reset')
    return (change === null) === (revision === null) && (change === null || isGuid(change) && isGuid(revision)) && (reset === null || reset === '1' && change === null)
      ? { view: 'new', key: id, change, revision, reset: reset === '1', invalid: false } : invalid
  }
  if (section === 'changes' && id === undefined && only('all', 'offset') && [null, '1'].includes(p.get('all'))) return { view: 'changes', all: p.get('all') === '1', offset, invalid: false }
  if (section === 'changes' && isGuid(id) && only()) return { view: 'change', id: id.toLowerCase(), invalid: false }
  if (section === 'schedule' && id === undefined && only('offset')) return { view: 'schedule', offset, invalid: false }
  if ((section === 'registry' || section === 'consumers' || section === 'rules') && id === undefined && only()) return { view: section, invalid: false }
  return invalid
}
export const inventoryHref = gridHref
// UXF-03: the search also reads the business name and description in the reader's language; `owner` is the module group.
export const filterInventory = (items: InventoryItem[], q: InventoryQuery, lang: AppLocale = 'en') => filterGrid(items, q, lang)

type Loaded = { inventory: Inventory; page: ChangePage | null; change: Change | null; summary: ChangeSummary | null; definitions: Definition[] }

export function ParameterWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = parameterCopy[lang]
  const title = localizedText(lang, 'pairs.m_54010c24e7a1b301')
  const [route, setRoute] = useState(() => readParameterRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null), [data, setData] = useState<Loaded | null>(null)
  const offline = useOnline()
  const refresh = useCallback(() => setReload(x => x + 1), [])
  const go = useCallback((href: string) => { history.pushState(null, '', href); setRoute(readParameterRoute(window.location.href)); refresh() }, [refresh])
  const onDone = useCallback((body: unknown) => {
    const id = body && typeof body === 'object' && 'changeId' in body ? body.changeId : null
    // Receipt confirmed: a new proposal opens its own record, a decision re-reads the open one.
    // UXF-03: a plan made on the change calendar stays on the calendar (the list is read again).
    if (route.view === 'new' && isGuid(id)) go(`${base}/changes/${id}`)
    else refresh()
  }, [route.view, go, refresh])
  const cmd = useAdminCommand(user, offline, onDone, sendParameter), { clear } = cmd
  useEffect(() => {
    const pop = () => { setRoute(readParameterRoute(window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh])
  const move = useCallback((href: string) => {
    if (cmd.busy) return
    if (!/^\/app\/tenant-configuration(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    // DESIGN-07: a move inside the page asks before the unsaved entries of a proposal are left.
    leaveThen(() => { clear(); go(href) })
  }, [cmd.busy, clear, go])
  useEffect(() => {
    const c = new AbortController(), s = c.signal
    ;(async (): Promise<Loaded> => {
      await Promise.resolve()
      if (s.aborted) throw new ApiError(0, 'aborted')
      setLoading(true); setError(null); setData(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      setUser(await readSession(s))
      const inventory = await parameterApi.inventory(s)
      const item = route.view === 'definition' || route.view === 'new' ? inventory.items.find(i => i.key === route.key) : null
      if (item === undefined) throw new ApiError(404, 'resource_not_found')
      const implemented = item?.status === 'IMPLEMENTED'
      const [page, change, definitions] = await Promise.all([
        route.view === 'changes' ? parameterApi.changes({ state: route.all ? '' : 'PENDING', offset: route.offset }, s) : route.view === 'schedule' ? parameterApi.changes({ state: 'PLANNED', offset: route.offset }, s)
          : route.view === 'definition' && implemented ? parameterApi.changes({ key: route.key }, s) : null,
        route.view === 'change' ? parameterApi.change(route.id, s) : route.view === 'new' && route.change ? parameterApi.change(route.change, s) : null,
        route.view === 'registry' || route.view === 'consumers' || route.view === 'schedule' || route.view === 'inventory' || implemented ? parameterApi.definitions(s) : []])
      if (change && route.view === 'new' && (change.key !== route.key || !change.revisions.some(r => r.id === route.revision))) throw new ApiError(404, 'resource_not_found')
      const summary = change && route.view === 'change' ? await parameterApi.exactChange(change, s) : null
      return { inventory, page, change, summary, definitions }
    })().then(value => { if (!s.aborted) { setData(value); setLoading(false) } })
      .catch(e => { if (s.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload])
  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  const item = data && (route.view === 'definition' || route.view === 'new') ? data.inventory.items.find(i => i.key === route.key) : undefined
  const definition = item && data?.definitions.find(d => d.key === item.key)
  const changeItem = data?.change && route.view === 'change' ? data.inventory.items.find(i => i.key === data.change!.key) : undefined
  const currentTab = route.view === 'change' ? 'changes' : route.view === 'definition' || route.view === 'new' ? 'inventory' : route.view
  return <div className="product-shell enterprise-shell parameter-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="parameter-main"
      // DESIGN-02 (no in-page tab rows): the parameter areas are sub-pages listed under this screen in the sidebar; inert while a command runs.
      localViews={tabs.map(tab => ({ key: tab, label: word(t, 'tab_' + tab), href: tabHref(tab), current: tab === currentTab, disabled: cmd.busy }))}/>
    <main id="parameter-main" tabIndex={-1} aria-busy={loading || cmd.busy} data-testid="parameters" data-view={route.view}>
      <>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.boundary}
        actions={<RefreshButton disabled={offline || cmd.busy} onClick={refresh} label={t.refresh}/>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {cmd.notice && <div role={cmd.notice === 'done' ? 'status' : 'alert'} data-notice={cmd.notice}>
        <p>{word(t, 'notice_' + cmd.notice)}{cmd.code && cmd.notice !== 'done' && <> · <span data-code={cmd.code}>{word(t, 'code_' + cmd.code)}</span></>}</p>
        {Object.entries(cmd.errors).length > 0 && <ul>{Object.entries(cmd.errors).map(([field, codes]) =>
          <li key={field} data-field={field}><SystemValue value={field}/>: {codes.map(c => word(t, 'code_' + c)).join(', ')}</li>)}</ul>}
        {cmd.notice === 'uncertain' && cmd.retained && <Button type="button" disabled={cmd.busy || offline} onClick={() => void cmd.run(cmd.retained!)}>{t.retry}</Button>}
        {cmd.notice === 'conflict' && <Button type="button" variant="outline" onClick={refresh}>{t.reload}</Button>}</div>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound : t.error}</p>
        {error.code !== 'invalid_route' && error.status !== 403 && <Button type="button" variant="outline" onClick={refresh}>{t.retry}</Button>}</div>}
      {!loading && !error && data && <>
        {route.view === 'inventory' && <ParameterSettings key={reload} t={t} lang={lang} inventory={data.inventory} definitions={data.definitions} query={route.query} user={user} offline={offline} move={move}/>}
        {item && (route.view === 'definition' || route.view === 'new') && <DrawerLayout
          list={<ParameterGrid t={t} lang={lang} inventory={data.inventory} query={besideQuery(data.inventory, item.key, lang)} move={move} selected={item.key} compact/>}
          drawer={<DetailDrawer eyebrow={t.tab_inventory} title={parameterName(item.key, lang)} onClose={() => move(lastSettingsHref())} data-testid="parameter-drawer">
        {route.view === 'definition' && item.key === invitationLifetimeKey && <InvitationLifetimeSetting user={user} offline={offline}/>}
        {route.view === 'definition' && <DefinitionDetail t={t} lang={lang} item={item} inventory={data.inventory} definition={definition ?? null} page={data.page} disabled={offline || cmd.busy} move={move}/>}
        {route.view === 'new' && (item.writable && definition && data.inventory.canDraft
          ? <DraftForm t={t} lang={lang} item={item} definitionVersion={definition.definitionVersion} canResolve={data.inventory.canResolve} change={data.change}
              revision={data.change?.revisions.find(r => r.id === route.revision) ?? null} reset={route.reset} actorId={user?.actorId ?? null} disabled={disabled} run={cmd.run} move={move}/>
          : <p role="alert" data-state="not-editable">{item.writable ? t.cannotDraft : t.notEditable}</p>)}
          </DetailDrawer>}/>}
        {route.view === 'changes' && data.page && <ChangeList t={t} lang={lang} page={data.page} inventory={data.inventory} heading={route.all ? t.allChanges : t.pendingChanges}
          empty={route.all ? t.noChanges : t.noPending} move={move} href={offset => `${base}/changes?${route.all ? 'all=1&' : ''}offset=${offset}`}
          action={<Button type="button" variant="outline" size="sm" onClick={() => move(route.all ? `${base}/changes` : `${base}/changes?all=1`)}>{route.all ? t.pendingChanges : t.allChanges}</Button>}/>}
        {route.view === 'schedule' && data.page && <ParameterSchedule key={reload} t={t} lang={lang} page={data.page} inventory={data.inventory} definitions={data.definitions}
          actorId={user?.actorId ?? null} disabled={disabled} run={cmd.run} move={move} href={offset => `${base}/schedule?offset=${offset}`}/>}
        {data.change && route.view === 'change' && <ChangeDetail t={t} lang={lang} change={data.change} summary={data.summary} item={changeItem ?? null} inventory={data.inventory}
          actorId={user?.actorId ?? null} disabled={disabled} run={cmd.run} move={move}/>}
        {route.view === 'registry' && <Registry t={t} lang={lang} inventory={data.inventory} move={move}/>}
        {route.view === 'rules' && <CompanyRulesPanel language={lang} user={user} offline={offline}/>}
        {/* UXF-06: "Kullanım sağlığı" counts real use (sign-ins, changes per module and person) instead of unknown parameter heartbeats. */}
        {route.view === 'consumers' && <UsageHealthPanel language={lang} offline={offline}/>}
      </>}
      </>
    </main>
  </div>
}

type Move = (href: string) => void
// PO6-B: the list next to the drawer keeps the search and group of the settings list it was opened from, on the page that holds the key.
function besideQuery(inventory: Inventory, key: string, lang: AppLocale): InventoryQuery {
  const last = readParameterRoute(lastSettingsHref()), kept = last.view === 'inventory' ? { ...emptyQuery, q: last.query.q, owner: last.query.owner } : emptyQuery
  const matches = filterInventory(inventory.items, kept, lang)
  const index = matches.findIndex(i => i.key === key)
  if (index < 0) return { ...emptyQuery, offset: Math.max(0, Math.floor(inventory.items.findIndex(i => i.key === key) / pageSize) * pageSize) }
  return { ...kept, offset: Math.floor(index / pageSize) * pageSize }
}

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Öneriler ve kararlar"): the proposals and decisions are the standard grid over the
// server page (search, sort and column filters act on the rows of this page; the server pages them). View opens the change record, where the
// decision is taken; nothing here decides. A value whose end has passed keeps its warning.
type ChangeState = 'IN_REVIEW' | 'SCHEDULED' | 'NONE'
const changeState = (c: ChangeSummary): ChangeState => c.pending ? 'IN_REVIEW' : c.scheduled.length ? 'SCHEDULED' : 'NONE'
const valueText = (t: Copy, value: ParameterValue, inherit: boolean) => inherit ? t.mode_INHERIT : value === null ? t.noValue : typeof value === 'boolean' ? (value ? t.yes : t.no) : typeof value === 'object' ? JSON.stringify(value) : String(value)
function ChangeList({ t, lang, page, inventory, heading, empty, move, href, action }: { t: Copy; lang: AppLocale; page: ChangePage; inventory: Inventory; heading: string; empty: string
  move: Move; href: (offset: number) => string; action?: ReactNode }) {
  const itemOf = (c: ChangeSummary) => inventory.items.find(i => i.key === c.key)
  const stateText = (c: ChangeSummary) => { const s = changeState(c); return s === 'IN_REVIEW' ? word(t, 'revision_IN_REVIEW') : s === 'SCHEDULED' ? t.scheduled : t.selectedValue }
  const expired = (c: ChangeSummary) => !!c.current?.effectiveTo && Date.parse(c.current.effectiveTo) <= Date.parse(page.asOf)
  const next = (c: ChangeSummary) => c.pending ?? c.scheduled[0] ?? null
  const columns: GridColumn<ChangeSummary>[] = [
    { key: 'parameter', header: t.parameter, keep: true, value: c => parameterName(c.key, lang), sortable: true, filter: { kind: 'text' },
      cell: c => <>{parameterName(c.key, lang)}<span className="definition-grid__meta"><bdi dir="ltr">{c.key}</bdi></span></> },
    { key: 'risk', header: t.risk, value: c => itemOf(c)?.risk ?? '', text: c => { const r = itemOf(c)?.risk; return r ? word(t, 'risk_' + r) : t.notDeclared }, sortable: true,
      filter: { kind: 'select', options: risks.map(r => ({ value: r, label: word(t, 'risk_' + r) })) }, cell: c => <RiskBadge t={t} risk={itemOf(c)?.risk ?? null}/> },
    { key: 'scope', header: t.scope, value: c => c.scopeLabel ?? word(t, 'scope_' + c.scopeKind), sortable: true, cell: c => <ScopeView t={t} root={c} label={c.scopeLabel}/> },
    { key: 'state', header: t.status, value: changeState, text: stateText, sortable: true,
      filter: { kind: 'select', options: (['IN_REVIEW', 'SCHEDULED', 'NONE'] as const).map(s => ({ value: s, label: s === 'IN_REVIEW' ? word(t, 'revision_IN_REVIEW') : s === 'SCHEDULED' ? t.scheduled : t.selectedValue })) },
      cell: c => c.pending ? <RevisionBadge t={t} state="IN_REVIEW"/> : c.scheduled.length ? <Badge tone="neutral">{t.scheduled}</Badge> : <Badge tone="neutral">{t.selectedValue}</Badge> },
    { key: 'proposed', header: t.newValue, value: c => { const r = next(c); return r ? valueText(t, r.value, r.valueMode === 'INHERIT') : '' },
      cell: c => { const r = next(c); return r ? <ValueView t={t} value={r.value} unit={itemOf(c)?.unit} inherit={r.valueMode === 'INHERIT'}/> : '—' } },
    { key: 'from', header: t.effectiveFrom, sortable: true, value: c => c.pending?.effectiveFrom ?? c.scheduled[0]?.decision?.selectedFrom ?? '',
      cell: c => { const at = c.pending?.effectiveFrom ?? c.scheduled[0]?.decision?.selectedFrom; return at ? <When lang={lang} value={at}/> : '—' } },
    { key: 'current', header: t.selectedValue, value: c => c.current ? valueText(t, c.current.value, c.current.valueMode === 'INHERIT') : t.noValue,
      cell: c => <>{c.current ? <ValueView t={t} value={c.current.value} unit={itemOf(c)?.unit} inherit={c.current.valueMode === 'INHERIT'}/> : t.noValue}
        {expired(c) && <> <Badge tone="warning" data-expired="true">{t.expired}</Badge></>}</> },
    { key: 'author', header: t.author, value: c => { const r = next(c); return r ? personLabel(r.authorId, { locale: lang }) : null }, sortable: true },
    { key: 'decider', header: t.approver, value: c => c.scheduled.map(r => personLabel(r.decision!.deciderId, { locale: lang })).join(', ') || null },
  ]
  return <section aria-label={heading} data-testid="parameter-changes">
    <div className="parameter-heading"><h2>{heading}</h2>{action}</div>
    <ListGrid id="parameter-changes" label={heading} language={lang} rows={page.items} columns={columns} rowKey={c => c.id} rowLabel={c => parameterName(c.key, lang)}
      onOpen={c => move(`${base}/changes/${c.id}`)} exportName="parameter-changes" emptyText={<span data-state="empty">{empty}</span>}
      footer={<EnterprisePagination label={heading} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
        onPrevious={() => move(href(Math.max(0, page.offset - page.limit)))} onNext={() => move(href(page.offset + page.limit))}/>}/>
  </section>
}

// CFG-S06: which document owns which definitions and how many of them this build implements. Read only: no tenant can add a key.
function Registry({ t, lang, inventory, move }: { t: Copy; lang: AppLocale; inventory: Inventory; move: Move }) {
  const owners = [...new Set(inventory.items.map(i => i.ownerDomain))].sort().map(owner => {
    const items = inventory.items.filter(i => i.ownerDomain === owner)
    return { owner, document: items[0].ownerDocument, total: items.length, usable: items.filter(i => i.status !== 'NOT_IMPLEMENTED').length }
  })
  return <section aria-label={t.tab_registry}>
    <h2>{t.tab_registry}</h2>
    <p>{t.registryNote}</p>
    <TechnicalDetails language={lang}><small>{t.sourceDocument}: <span className="parameter-wrap">{inventory.source.path}</span> · SHA-256 <SystemValue value={inventory.source.sha256}/></small></TechnicalDetails>
    {/* PO6-D ("Sistem tanımları"): the owners of the definitions as the standard grid; View opens the parameter list of that owner. */}
    <ListGrid id="parameter-registry" label={t.tab_registry} language={lang} rows={owners} rowKey={o => o.owner} rowLabel={o => documentTitle(o.document, lang) ?? o.owner}
      onOpen={o => move(inventoryHref({ ...emptyQuery, owner: o.owner }))} exportName="parameter-registry" columns={[
        { key: 'owner', header: t.owner, keep: true, value: o => documentTitle(o.document, lang) ?? o.owner, sortable: true, filter: { kind: 'text' },
          cell: o => <span data-owner={o.owner}>{documentTitle(o.document, lang) ?? o.owner}</span> },
        { key: 'document', header: t.sourceDocument, value: o => documentTitle(o.document, lang) ?? t.notDeclared, sortable: true,
          cell: o => <>{documentTitle(o.document, lang) ?? t.notDeclared}<TechnicalDetails language={lang}><bdi dir="ltr">{o.owner} · {o.document ?? t.notDeclared}</bdi></TechnicalDetails></> },
        { key: 'total', header: t.total, value: o => o.total, sortable: true, align: 'end' },
        { key: 'usable', header: t.implementedCount, value: o => o.usable, sortable: true, align: 'end' },
        { key: 'missing', header: t.status_NOT_IMPLEMENTED, value: o => o.total - o.usable, sortable: true, align: 'end' }]}/>
    {/* U-20 (moved here by UXF-06 from the old consumer tab): values kept on their owner record, with the screen where they are entered. */}
    <OwnerApplied t={t} inventory={inventory} move={move}/>
  </section>
}

// U-20: a value kept on the record of its owner (for example the notice period of a contract type) is used there, by the function
// that owns it. Its version is the revision of that record, so it is shown with a link to the owner screen, not as a register heartbeat.
export function OwnerApplied({ t, inventory, move }: { t: Copy; inventory: Inventory; move: Move }) {
  const owned = inventory.items.filter(i => i.status === 'OWNER_SCREEN' && i.managedAt)
  if (!owned.length) return null
  return <section aria-labelledby="pm-owner-applied" data-testid="owner-applied"><h3 id="pm-owner-applied">{t.ownerApplied}</h3><p role="note">{t.ownerAppliedNote}</p>
    <ul className="hr-list">{owned.map(i => <li key={i.key} data-owner-applied={i.key}><bdi dir="ltr">{i.key}</bdi> · <Button type="button" variant="link" onClick={() => move(ownerScreenHref(i)!)}>{t.openOwner}</Button></li>)}</ul></section>
}
