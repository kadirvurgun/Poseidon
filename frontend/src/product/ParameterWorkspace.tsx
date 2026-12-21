import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, EnterprisePagination, EnterpriseSearchField, EnterpriseToolbar, RefreshButton } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { useAdminCommand } from './UserAdminWorkspace'
import { CompanyRulesPanel } from './CompanyRulesPanel'
import { ChangeDetail, DefinitionDetail, DraftForm } from './ParameterPanels'
import { EffectiveView, RevisionBadge, RiskBadge, ScopeView, StatusBadge, ValueView, When, parameterCopy, word, type Copy } from './parameter-view'
import { classifications, inventoryStatuses, parameterApi, parameterKey, risks, sendParameter, type Change, type ChangePage, type ChangeSummary, type Definition, type Inventory,
  type InventoryItem } from './parameter-api'
import './parameter.css'
import { DetailDrawer, DrawerLayout } from '../components/manage'
import { DataTable } from '../components/patterns/DataTable'
import { SystemValue } from '../components/CodeLabel'
import { documentTitle, parameterTitle, selectorLabel } from './parameter-presentation'
import { codeLabel } from '../lib/code-label'
import { TechnicalDetails } from '../components/TechnicalDetails'
import { navigateTo } from './app-navigation';
import { leaveThen } from './leave-guard';
import { personLabel } from '../lib/person-label'

// 54.01 section 6, CFG-S01..S07 "Parametreler ve sistem tanımları" (13.05 module 24 tenant-configuration). The server owns
// every rule: visibility, typed validation, separation of duties and activation. A definition that is not implemented is
// listed with its owner document and can never be edited; nothing on this page invents a value, an impact or a heartbeat.
const base = '/app/tenant-configuration'
const pageSize = 25
export type InventoryQuery = { q: string; owner: string; risk: string; kind: string; status: string; offset: number }
const emptyQuery: InventoryQuery = { q: '', owner: '', risk: '', kind: '', status: '', offset: 0 }
export type ParameterRoute = { invalid: boolean } & (
  { view: 'inventory'; query: InventoryQuery } | { view: 'definition'; key: string } | { view: 'new'; key: string; change: string | null; revision: string | null } |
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
    const query = { q: p.get('q') ?? '', owner: p.get('owner') ?? '', risk: p.get('risk') ?? '', kind: p.get('kind') ?? '', status: p.get('status') ?? '', offset }
    const known = (value: string, values: readonly string[]) => value === '' || values.includes(value)
    return only('q', 'owner', 'risk', 'kind', 'status', 'offset') && query.q.length <= 128 && query.owner.length <= 64 && known(query.risk, risks) && known(query.kind, classifications) &&
      known(query.status, inventoryStatuses) ? { view: 'inventory', query, invalid: false } : invalid
  }
  if (section === 'definitions' && parameterKey(id) && only()) return { view: 'definition', key: id, invalid: false }
  if (section === 'new' && parameterKey(id) && only('change', 'revision')) {
    const change = p.get('change'), revision = p.get('revision')
    return (change === null) === (revision === null) && (change === null || isGuid(change) && isGuid(revision)) ? { view: 'new', key: id, change, revision, invalid: false } : invalid
  }
  if (section === 'changes' && id === undefined && only('all', 'offset') && [null, '1'].includes(p.get('all'))) return { view: 'changes', all: p.get('all') === '1', offset, invalid: false }
  if (section === 'changes' && isGuid(id) && only()) return { view: 'change', id: id.toLowerCase(), invalid: false }
  if (section === 'schedule' && id === undefined && only('offset')) return { view: 'schedule', offset, invalid: false }
  if ((section === 'registry' || section === 'consumers' || section === 'rules') && id === undefined && only()) return { view: section, invalid: false }
  return invalid
}
export function inventoryHref(q: InventoryQuery) {
  const p = new URLSearchParams()
  for (const k of ['q', 'owner', 'risk', 'kind', 'status'] as const) if (q[k].trim()) p.set(k, q[k].trim())
  if (q.offset) p.set('offset', String(q.offset))
  const s = p.toString()
  return s ? `${base}?${s}` : base
}
export function filterInventory(items: InventoryItem[], q: InventoryQuery) {
  const needle = q.q.trim().toLowerCase()
  return items.filter(i => (!needle || i.key.toLowerCase().includes(needle)) && (!q.owner || i.ownerDomain === q.owner) && (!q.risk || i.risk === q.risk) &&
    (!q.kind || i.classification === q.kind) && (!q.status || i.status === q.status))
}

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
        route.view === 'changes' ? parameterApi.changes({ state: route.all ? '' : 'PENDING', offset: route.offset }, s) : route.view === 'schedule' ? parameterApi.changes({ state: 'SCHEDULED', offset: route.offset }, s)
          : route.view === 'definition' && implemented ? parameterApi.changes({ key: route.key }, s) : null,
        route.view === 'change' ? parameterApi.change(route.id, s) : route.view === 'new' && route.change ? parameterApi.change(route.change, s) : null,
        route.view === 'registry' || route.view === 'consumers' || implemented ? parameterApi.definitions(s) : []])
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
        {route.view === 'inventory' && <InventoryList key={window.location.search} t={t} lang={lang} inventory={data.inventory} query={route.query} move={move}/>}
        {item && (route.view === 'definition' || route.view === 'new') && <DrawerLayout
          list={<InventoryList t={t} lang={lang} inventory={data.inventory} query={{ ...emptyQuery, offset: pageOf(data.inventory, item.key) }} move={move} selected={item.key} compact/>}
          drawer={<DetailDrawer eyebrow={t.tab_inventory} title={parameterTitle(item.key)} onClose={() => move(base)} data-testid="parameter-drawer">
        {route.view === 'definition' && <DefinitionDetail t={t} lang={lang} item={item} inventory={data.inventory} definition={definition ?? null} page={data.page} disabled={offline || cmd.busy} move={move}/>}
        {route.view === 'new' && (item.writable && definition && data.inventory.canDraft
          ? <DraftForm t={t} lang={lang} item={item} definitionVersion={definition.definitionVersion} canResolve={data.inventory.canResolve} change={data.change}
              revision={data.change?.revisions.find(r => r.id === route.revision) ?? null} disabled={disabled} run={cmd.run} move={move}/>
          : <p role="alert" data-state="not-editable">{item.writable ? t.cannotDraft : t.notEditable}</p>)}
          </DetailDrawer>}/>}
        {route.view === 'changes' && data.page && <ChangeList t={t} lang={lang} page={data.page} inventory={data.inventory} heading={route.all ? t.allChanges : t.pendingChanges}
          empty={route.all ? t.noChanges : t.noPending} move={move} href={offset => `${base}/changes?${route.all ? 'all=1&' : ''}offset=${offset}`}
          action={<Button type="button" variant="outline" size="sm" onClick={() => move(route.all ? `${base}/changes` : `${base}/changes?all=1`)}>{route.all ? t.pendingChanges : t.allChanges}</Button>}/>}
        {route.view === 'schedule' && data.page && <>
          <p data-state="not-configured">{t.scheduleLimit}</p>
          <ChangeList t={t} lang={lang} page={data.page} inventory={data.inventory} heading={t.tab_schedule} empty={t.noScheduled} move={move} href={offset => `${base}/schedule?offset=${offset}`}/></>}
        {data.change && route.view === 'change' && <ChangeDetail t={t} lang={lang} change={data.change} summary={data.summary} item={changeItem ?? null} inventory={data.inventory}
          actorId={user?.actorId ?? null} disabled={disabled} run={cmd.run} move={move}/>}
        {route.view === 'registry' && <Registry t={t} lang={lang} inventory={data.inventory} move={move}/>}
        {route.view === 'rules' && <CompanyRulesPanel language={lang} user={user} offline={offline}/>}
        {route.view === 'consumers' && <Consumers t={t} inventory={data.inventory} definitions={data.definitions} move={move}/>}
      </>}
      </>
    </main>
  </div>
}

type Move = (href: string) => void
// The page of the inventory that holds one key (the list next to the drawer opens there).
const pageOf = (inventory: Inventory, key: string) => Math.max(0, Math.floor(inventory.items.findIndex(i => i.key === key) / pageSize) * pageSize)
// DESIGN-D6-20261206 (Parametreler): the definition list; `compact` is the narrow list next to the editing drawer (name, risk, state).
function InventoryList({ t, lang, inventory, query, move, selected, compact = false }: { t: Copy; lang: AppLocale; inventory: Inventory; query: InventoryQuery; move: Move
  selected?: string; compact?: boolean }) {
  const [form, setForm] = useState(query)
  const owners = [...new Set(inventory.items.map(i => i.ownerDomain))].sort()
  const matches = filterInventory(inventory.items, query), shown = matches.slice(query.offset, query.offset + pageSize)
  const select = (id: 'owner' | 'risk' | 'kind' | 'status', label: string, options: readonly string[], prefix: string) =>
    <label htmlFor={`pm-${id}`}>{label}<select id={`pm-${id}`} value={form[id]} onChange={e => setForm(f => ({ ...f, [id]: e.target.value }))}><option value="">{t.all}</option>
      {options.map(o => <option key={o} value={o}>{prefix ? word(t, prefix + o) : o}</option>)}</select></label>
  // UAT2-DEFS-20261207 (PO 022): owner categories as chips above the filters; each chip is the same owner filter as the select.
  const chips = !compact && owners.length > 1 && <div className="definition-grid__chips" role="group" aria-label={t.owner} data-testid="parameter-owner-chips">
    {['', ...owners].map(o => <button key={o || 'all'} type="button" className="definition-grid__chip" aria-pressed={query.owner === o}
      onClick={() => move(inventoryHref({ ...query, owner: o, offset: 0 }))}>
      <span>{o ? documentTitle(inventory.items.find(i => i.ownerDomain === o)?.ownerDocument) ?? o : t.all}</span>
      <span className="definition-grid__chip-count">{o ? inventory.items.filter(i => i.ownerDomain === o).length : inventory.items.length}</span></button>)}
  </div>
  const open = (key: string) => (event: { target: EventTarget }) => { if (!(event.target instanceof Element && event.target.closest('a, button, summary, details'))) move(`${base}/definitions/${key}`) }
  return <>
    {chips}
    {!compact && <form role="search" aria-label={t.search} onSubmit={e => { e.preventDefault(); move(inventoryHref({ ...form, offset: 0 })) }}>
      <EnterpriseToolbar>
        <EnterpriseSearchField id="pm-q" label={t.search} maxLength={128} value={form.q} onChange={e => setForm(f => ({ ...f, q: e.target.value }))}/>
        {select('owner', t.owner, owners, '')}{select('risk', t.risk, risks, 'risk_')}{select('kind', t.kind, classifications, 'kind_')}{select('status', t.status, inventoryStatuses, 'status_')}
        <Button type="submit">{t.apply}</Button>
      </EnterpriseToolbar>
    </form>}
    <section aria-label={t.tab_inventory}>
      <h2>{t.tab_inventory} <small>· {t.total}: <span data-count="matches">{matches.length}</span> / {inventory.items.length}</small></h2>
      {!inventory.canResolve && <p data-state="cannot-resolve">{t.cannotResolve}</p>}
      {!compact && inventory.unreadable.length > 0 && <div role="alert" data-state="unreadable">
        <p>{t.unreadable} <span data-count="unreadable">{inventory.unreadable.length}</span></p>
        <TechnicalDetails language={lang}><bdi dir="ltr">{inventory.unreadable.join(', ')}</bdi></TechnicalDetails></div>}
      {shown.length === 0 ? <p data-state="empty">{t.empty}</p> : <DataTable id="parameter-inventory" label={t.tab_inventory} language={lang}><div className="parameter-table"><table data-compact={compact || undefined}>
        <thead><tr><th scope="col">{t.parameter}</th>{!compact && <><th scope="col">{t.owner}</th><th scope="col">{t.kind}</th><th scope="col">{t.risk}</th><th scope="col">{t.scope}</th></>}
          <th scope="col">{t.status}</th>{!compact && <th scope="col">{t.effective}</th>}</tr></thead>
        <tbody>{shown.map(i => <tr key={i.key} data-parameter={i.key} aria-selected={selected !== undefined ? i.key === selected : undefined} className="parameter-row" onClick={open(i.key)}>
          <th scope="row"><Button type="button" variant="link" title={i.key} aria-current={i.key === selected ? 'true' : undefined} onClick={() => move(`${base}/definitions/${i.key}`)}>{parameterTitle(i.key)}</Button>
            <span className="definition-grid__meta"><bdi dir="ltr">{i.key}</bdi></span></th>{!compact && <>
          <td data-label={t.owner}>{documentTitle(i.ownerDocument) ?? t.notDeclared}
            <TechnicalDetails language={lang}><bdi dir="ltr">{i.ownerDomain} · {i.ownerDocument ?? t.notDeclared} · {i.sourceLocator}</bdi></TechnicalDetails></td>
          <td data-label={t.kind}>{word(t, 'kind_' + i.classification)}<br/><small>{i.valueType ? codeLabel(i.valueType, lang) : t.notDeclared}</small></td></>}
          {!compact && <td data-label={t.risk}><RiskBadge t={t} risk={i.risk}/></td>}
          {!compact && <td data-label={t.scope}>{i.allowedScopes.map(s => word(t, 'scope_' + s)).join(', ') || t.notDeclared}{i.requiredSelectors.length > 0 && <><br/><small title={i.requiredSelectors.join(', ')}>{i.requiredSelectors.map(name => selectorLabel(name, lang)).join(', ')}</small></>}</td>}
          <td data-label={t.status}><StatusBadge t={t} item={i}/></td>
          {!compact && <td data-label={t.effective}>{i.effective ? <EffectiveView t={t} lang={lang} effective={i.effective} unit={i.unit}/>
            : i.managedAt ? <Button type="button" variant="link" onClick={() => move(i.managedAt!)}>{t.openOwner}</Button> : <span data-effective-state={i.effectiveState}>{word(t, 'state_' + i.effectiveState)}</span>}</td>}
        </tr>)}</tbody></table></div></DataTable>}
      <EnterprisePagination label={t.tab_inventory} previous={t.previous} next={t.next} previousDisabled={query.offset === 0} nextDisabled={query.offset + pageSize >= matches.length}
        onPrevious={() => move(inventoryHref({ ...query, offset: Math.max(0, query.offset - pageSize) }))} onNext={() => move(inventoryHref({ ...query, offset: query.offset + pageSize }))}/>
    </section>
  </>
}

function ChangeList({ t, lang, page, inventory, heading, empty, move, href, action }: { t: Copy; lang: AppLocale; page: ChangePage; inventory: Inventory; heading: string; empty: string
  move: Move; href: (offset: number) => string; action?: ReactNode }) {
  return <section aria-label={heading}>
    <div className="parameter-heading"><h2>{heading}</h2>{action}</div>
    {page.items.length === 0 ? <p data-state="empty">{empty}</p> : <ul className="parameter-cards">{page.items.map(c => {
      const item = inventory.items.find(i => i.key === c.key), unit = item?.unit
      return <li key={c.id} data-change={c.id}>
        <p><Button type="button" variant="link" title={c.key} onClick={() => move(`${base}/changes/${c.id}`)}>{parameterTitle(c.key)}</Button>{' '}<RiskBadge t={t} risk={item?.risk ?? null}/></p>
        <p><ScopeView t={t} root={c} label={c.scopeLabel}/></p>
        {c.pending && <div><RevisionBadge t={t} state="IN_REVIEW"/> <ValueView t={t} value={c.pending.value} unit={unit} inherit={c.pending.valueMode === 'INHERIT'}/>
          {' '}<small>{t.effectiveFrom}: <When lang={lang} value={c.pending.effectiveFrom}/></small></div>}
        {c.scheduled.map(r => <div key={r.id} data-scheduled={r.id}><Badge tone="neutral">{t.scheduled}</Badge> <ValueView t={t} value={r.value} unit={unit} inherit={r.valueMode === 'INHERIT'}/>
          {' '}<small>{t.effectiveFrom}: <When lang={lang} value={r.decision!.selectedFrom!}/> · {t.author}: {personLabel(r.authorId, { locale: lang })} · {t.approver}: {personLabel(r.decision!.deciderId, { locale: lang })}</small></div>)}
        <div><small>{t.selectedValue}:</small> {c.current ? <ValueView t={t} value={c.current.value} unit={unit} inherit={c.current.valueMode === 'INHERIT'}/> : t.noValue}
          {c.current?.effectiveTo && Date.parse(c.current.effectiveTo) <= Date.parse(page.asOf) && <> <Badge tone="warning" data-expired="true">{t.expired}</Badge></>}</div>
      </li> })}</ul>}
    <EnterprisePagination label={heading} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
      onPrevious={() => move(href(Math.max(0, page.offset - page.limit)))} onNext={() => move(href(page.offset + page.limit))}/>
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
    <div className="parameter-table"><table>
      <thead><tr><th scope="col">{t.owner}</th><th scope="col">{t.sourceDocument}</th><th scope="col">{t.total}</th><th scope="col">{t.implementedCount}</th><th scope="col">{t.status_NOT_IMPLEMENTED}</th></tr></thead>
      <tbody>{owners.map(o => <tr key={o.owner} data-owner={o.owner}>
        <th scope="row"><Button type="button" variant="link" title={o.owner} onClick={() => move(inventoryHref({ ...emptyQuery, owner: o.owner }))}>{documentTitle(o.document) ?? o.owner}</Button></th>
        <td data-label={t.sourceDocument}>{documentTitle(o.document) ?? t.notDeclared}<TechnicalDetails language={lang}><bdi dir="ltr">{o.owner} · {o.document ?? t.notDeclared}</bdi></TechnicalDetails></td><td data-label={t.total}>{o.total}</td><td data-label={t.implementedCount}>{o.usable}</td>
        <td data-label={t.status_NOT_IMPLEMENTED}>{o.total - o.usable}</td></tr>)}</tbody></table></div>
  </section>
}

// CFG-S07: only the registration facts the server has. No consumer reports a version, epoch or heartbeat, so none is drawn.
function Consumers({ t, inventory, definitions, move }: { t: Copy; inventory: Inventory; definitions: Definition[]; move: Move }) {
  return <section aria-label={t.tab_consumers}>
    <h2>{t.tab_consumers}</h2>
    <p role="note" data-state="not-configured">{t.consumersNote}</p>
    <div className="parameter-table"><table>
      <thead><tr><th scope="col">{t.parameter}</th><th scope="col">{t.owner}</th><th scope="col">{t.adapter}</th><th scope="col">{t.heartbeat}</th></tr></thead>
      <tbody>{definitions.map(d => <tr key={d.key} data-consumer={d.key}>
        <th scope="row"><Button type="button" variant="link" title={d.key} onClick={() => move(`${base}/definitions/${d.key}`)}>{parameterTitle(d.key)}</Button></th>
        <td data-label={t.owner}>{documentTitle(inventory.items.find(i => i.key === d.key)?.ownerDocument) ?? t.notDeclared}</td>
        <td data-label={t.adapter}><Badge tone={d.ownerVerification === 'NOT_REQUIRED' ? 'neutral' : 'warning'} data-adapter={d.ownerVerification}>{word(t, 'adapter_' + d.ownerVerification)}</Badge></td>
        <td data-label={t.heartbeat}><Badge tone="warning" data-heartbeat="unknown">{t.unknown}</Badge></td></tr>)}</tbody></table></div>
    <OwnerApplied t={t} inventory={inventory} move={move}/>
    <EnterpriseActions align="start"><Button type="button" variant="outline" onClick={() => move('/app/system-health')}>{t.openHealth}</Button></EnterpriseActions>
  </section>
}

// U-20: a value kept on the record of its owner (for example the notice period of a contract type) is used there, by the function
// that owns it. Its version is the revision of that record, so it is shown with a link to the owner screen, not as a register heartbeat.
export function OwnerApplied({ t, inventory, move }: { t: Copy; inventory: Inventory; move: Move }) {
  const owned = inventory.items.filter(i => i.status === 'OWNER_SCREEN' && i.managedAt)
  if (!owned.length) return null
  return <section aria-labelledby="pm-owner-applied" data-testid="owner-applied"><h3 id="pm-owner-applied">{t.ownerApplied}</h3><p role="note">{t.ownerAppliedNote}</p>
    <ul className="hr-list">{owned.map(i => <li key={i.key} data-owner-applied={i.key}><bdi dir="ltr">{i.key}</bdi> · <Button type="button" variant="link" onClick={() => move(i.managedAt!)}>{t.openOwner}</Button></li>)}</ul></section>
}
