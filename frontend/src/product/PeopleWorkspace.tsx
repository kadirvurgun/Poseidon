import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { BackButton } from '../components/BackLink'
import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { GridColumn, GridQuery } from '../components/patterns'
import { EnterpriseActions, EnterprisePageHeader, EnterprisePagination, RefreshButton } from './EnterprisePatterns'
import { formHref } from './form-target'
import { ListGrid, occurring } from './ListGrid'
import { usePageSort } from './page-sort'
import { session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { baseLocales, companyRoles, employmentTypes, hrApi, hrCommand, identifierTypes, masterStates, personTypes, type Assignment, type Department,
  type HrWorkspace, type LegalEntity, type PeopleQuery } from './hr-api'
import { contractCopy, contractHome, ContractScreens, DueNotice, EmploymentRecords, movementReason, readContractRoute, type ContractRoute } from './HrContractScreens'
import { CompanyStaff, Placements } from './HrPlacement'
import { placementCopy } from './hr-placement-api'
import { LeaveScreens, leaveCopy, leaveHome, readLeaveRoute, type LeaveRoute } from './HrLeaveScreens'
import { RuleScreens, ruleCopy, settingsPath } from './HrRuleScreens'
import { AccountLinks } from './HrShiftCase'
import { shiftCopy } from './hr-shift-parts'
import { readShiftRoute, shiftHome, ShiftScreens, type ShiftRoute } from './HrShiftScreens'
import { blockedText, Changes, companyName, companyZone, Facts, HrForm, HrNotice, HrState, hrCopy, options, PersonName, positionName, reasonField, Revisions, showTime, sourceFields, StateBadge,
  useHrCommand, useHrData, value, vesselName, wall, word, type HrCopy, type Run } from './hr-shared'
import { leaveThen } from './leave-guard'
import { EntityCard } from '../components/cards/entity-card'
import { cardsCopy, monogram } from '../components/cards/cards-copy'
import { navigateTo } from './app-navigation';
import { credentialCodes, credentialCopy, PersonCredentials } from './HrPersonCredentials'
import { AboutNote } from '../components/patterns/AboutNote'

// SCREENS-HR "Personel ve organizasyon" (13.05 people-workspace; 52.01 HR01, HR03, HR04, HR05, paragraph:952-971).
// The person is the one crew person master; names, employments and plans appear only as far as the server sends them.
const base = '/app/people-workspace'
export type PeopleRoute = { view: 'people' | 'new' | 'organization' | 'positions' | 'settings' | 'invalid' } | { view: 'person' | 'employment' | 'company'; id: string } | { view: 'leave'; leave: LeaveRoute }
  | { view: 'contracts'; contracts: ContractRoute }
  | { view: 'shifts'; shifts: ShiftRoute }
export function readPeopleRoute(href: string): PeopleRoute {
  const url = new URL(href, 'http://local'), path = url.pathname.replace(/\/$/, '')
  // Filters never travel in the address: a name or employee number must not reach the browser history or server logs.
  // UAT QA-057 (29.12.2026): a saved document opens on its person page through ?credential=<id> (a record id, not a filter); the
  // address used to be refused as invalid, so "Saved" came with "not found" and the page went blank. Only that one key is accepted.
  const keys = [...url.searchParams.keys()], credential = url.searchParams.get('credential')
  const credentialOnly = keys.length === 1 && keys[0] === 'credential' && credential !== null && isGuid(credential)
  if (url.search !== '' && !credentialOnly) return { view: 'invalid' }
  if (path === base) return credentialOnly ? { view: 'invalid' } : { view: 'people' }
  const tail = path.startsWith(base + '/') ? path.slice(base.length + 1).split('/') : []
  if (tail[0] === 'leave') { const leave = readLeaveRoute(tail.slice(1)); return leave ? { view: 'leave', leave } : { view: 'invalid' } }
  if (tail[0] === 'contracts') { const contracts = readContractRoute(tail.slice(1)); return contracts ? { view: 'contracts', contracts } : { view: 'invalid' } }
  if (tail[0] === 'shifts') { const shifts = readShiftRoute(tail.slice(1)); return shifts ? { view: 'shifts', shifts } : { view: 'invalid' } }
  if (tail.length === 1 && (tail[0] === 'new' || tail[0] === 'organization' || tail[0] === 'positions' || tail[0] === 'settings')) return { view: tail[0] }
  if (tail.length === 1 && isGuid(tail[0])) return { view: 'person', id: tail[0].toLowerCase() }
  if (credentialOnly) return { view: 'invalid' }
  if (tail.length === 2 && isGuid(tail[1]) && (tail[0] === 'employment' || tail[0] === 'organization'))
    return { view: tail[0] === 'employment' ? 'employment' : 'company', id: tail[1].toLowerCase() }
  return { view: 'invalid' }
}

export type Ctx = { t: HrCopy; language: AppLocale; ws: HrWorkspace; reload: number; refresh: () => void; disabled: boolean; run: Run; go: (href: string) => void }
type Values = Record<string, string | null>
type Person = Awaited<ReturnType<typeof hrApi.people>>['items'][number]
const emptyQuery: PeopleQuery = { q: '', personType: '', masterState: '', legalEntityId: '', offset: 0 }

export function PeopleWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), title = localizedText(lang, 'pairs.m_5201a0b000000001')
  const [route, setRoute] = useState(() => readPeopleRoute(window.location.href))
  const t: HrCopy = route.view === 'leave' ? { ...hrCopy[lang], ...leaveCopy[lang], ...ruleCopy[lang] }
    : route.view === 'settings' ? { ...hrCopy[lang], ...leaveCopy[lang], ...contractCopy[lang], ...ruleCopy[lang], ...placementCopy[lang] }
    : route.view === 'employment' ? { ...shiftCopy[lang], ...hrCopy[lang], ...leaveCopy[lang], ...placementCopy[lang], ...contractCopy[lang] }
    : route.view === 'contracts' ? { ...hrCopy[lang], ...leaveCopy[lang], ...placementCopy[lang], ...contractCopy[lang] }
    : route.view === 'shifts' ? { ...hrCopy[lang], ...leaveCopy[lang], ...shiftCopy[lang] }
    : route.view === 'person' ? { ...hrCopy[lang], ...credentialCodes(lang) } : hrCopy[lang]
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0), [query, setQuery] = useState(emptyQuery)
  const offline = useOnline(), refresh = useCallback(() => setReload(x => x + 1), [])
  const go = useCallback((href: string) => { history.pushState(null, '', href); setRoute(readPeopleRoute(window.location.href)); refresh() }, [refresh])
  const onDone = useCallback((id: string, to?: (id: string) => string) => { if (to) go(to(id)); else refresh() }, [go, refresh])
  const cmd = useHrCommand(user, offline, onDone), { clear, busy } = cmd
  useEffect(() => {
    const pop = () => { setRoute(readPeopleRoute(window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh])
  const move = useCallback((href: string) => {
    if (busy) return
    if (!/^\/app\/people-workspace(?:\/|$)/.test(href)) { navigateTo(href); return }
    leaveThen(() => { clear(); go(href) })
  }, [busy, clear, go])
  const head = useHrData(`ws:${reload}`, async signal => { setUser(await readSession(signal)); return hrApi.workspace(signal) })
  const ws = head.data, can = ws?.capabilities, leaveHref = ws && leaveHome(ws), contractHref = ws && contractHome(ws), shiftHref = ws && shiftHome(ws), disabled = busy || offline || cmd.notice === 'uncertain'
  const ctx: Ctx | null = ws && { t, language: lang, ws, reload, refresh, disabled, run: cmd.run, go: move }
  const tab = route.view === 'organization' || route.view === 'company' ? 'organization' : route.view === 'positions' || route.view === 'settings' || route.view === 'leave' || route.view === 'contracts' || route.view === 'shifts' ? route.view : 'people'
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="people-main"/>
    <main id="people-main" tabIndex={-1} aria-busy={head.loading || busy} data-testid="people-workspace">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.peopleBoundary} actions={<EnterpriseActions>
        <RefreshButton disabled={offline || busy} onClick={refresh} label={t.refresh}/></EnterpriseActions>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {can && <nav aria-label={title}><EnterpriseActions align="start">
        {can.personRead && <Button variant="outline" aria-current={tab === 'people' ? 'page' : undefined} disabled={busy} onClick={() => move(base)}>{t.people}</Button>}
        {(can.legalEntityRead || can.organizationRead) && <Button variant="outline" aria-current={tab === 'organization' ? 'page' : undefined} disabled={busy}
          onClick={() => move(`${base}/organization`)}>{t.organization}</Button>}
        {(can.assignmentRead || can.organizationRead) && <Button variant="outline" aria-current={tab === 'positions' ? 'page' : undefined} disabled={busy}
          onClick={() => move(`${base}/positions`)}>{t.positions}</Button>}
        {leaveHref && <Button variant="outline" aria-current={tab === 'leave' ? 'page' : undefined} disabled={busy} onClick={() => move(leaveHref)}>{leaveCopy[lang].leave}</Button>}
        {contractHref && <Button variant="outline" aria-current={tab === 'contracts' ? 'page' : undefined} disabled={busy} onClick={() => move(contractHref)}>{contractCopy[lang].contracts}</Button>}
        {shiftHref && <Button variant="outline" aria-current={tab === 'shifts' ? 'page' : undefined} disabled={busy} onClick={() => move(shiftHref)}>{shiftCopy[lang].shifts}</Button>}
        {ws?.rules.read && <Button variant="outline" aria-current={tab === 'settings' ? 'page' : undefined} disabled={busy} onClick={() => move(settingsPath)}>{ruleCopy[lang].settings}</Button>}
        {can.assignmentRead && <Button variant="link" disabled={busy} onClick={() => move('/app/crew-assignments')}>{localizedText(lang, 'pairs.m_5201a0b000000002')}</Button>}
      </EnterpriseActions></nav>}
      <HrNotice t={t} cmd={cmd} offline={offline} reload={refresh}/>
      {route.view === 'invalid' ? <p role="alert" data-state="error">{t.notFound}</p> : <HrState t={t} loading={head.loading} error={head.error} retry={refresh}/>}
      {ws?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {ctx && route.view === 'people' && (ctx.ws.capabilities.personRead ? <PeopleList ctx={ctx} query={query} setQuery={setQuery}/> : <p data-state="forbidden">{t.forbidden}</p>)}
      {ctx && route.view === 'new' && <NewPerson ctx={ctx}/>}
      {ctx && route.view === 'person' && <PersonCard key={route.id} ctx={ctx} id={route.id}/>}
      {ctx && route.view === 'employment' && <EmploymentCard key={route.id} ctx={ctx} id={route.id}/>}
      {ctx && route.view === 'organization' && <Companies ctx={ctx}/>}
      {ctx && route.view === 'company' && <Company key={route.id} ctx={ctx} id={route.id}/>}
      {ctx && route.view === 'positions' && <Positions ctx={ctx}/>}
      {ctx && route.view === 'leave' && <LeaveScreens ctx={ctx} route={route.leave}/>}
      {ctx && route.view === 'contracts' && <ContractScreens ctx={ctx} route={route.contracts}/>}
      {ctx && route.view === 'settings' && <RuleScreens ctx={ctx}/>}
      {ctx && route.view === 'shifts' && <ShiftScreens ctx={ctx} route={route.shifts}/>}
    </main>
  </div>
}

const noPeople: readonly Person[] = []
function PeopleList({ ctx, query, setQuery }: { ctx: Ctx; query: PeopleQuery; setQuery: (q: PeopleQuery) => void }) {
  const { t, ws, reload, refresh, go, language, disabled } = ctx, can = ws.capabilities
  const { data: page, error, loading } = useHrData(`people:${reload}:${JSON.stringify(query)}`, signal => hrApi.people(query, signal))
  // The server searches, filters and pages (names are stored encrypted); a typed search is sent once the typing stops.
  const [text, setText] = useState(query.q)
  useEffect(() => {
    if (text.trim() === query.q) return
    const timer = setTimeout(() => setQuery({ ...query, q: text.trim(), offset: 0 }), 400)
    return () => clearTimeout(timer)
  }, [text, query, setQuery])
  const columns = useMemo<GridColumn<Person>[]>(() => [
    { key: 'name', header: t.person, value: p => p.displayName, sortable: true, cell: p => <><PersonName t={t} person={p}/>{!p.displayName && p.employments?.[0]?.employeeNo && <> · <bdi dir="ltr">{p.employments[0].employeeNo}</bdi></>}</> },
    { key: 'type', header: t.f_personType, value: p => p.personType, text: p => value(t, p.personType), sortable: true, cell: p => value(t, p.personType), filter: { kind: 'select', options: personTypes.map(v => ({ value: v, label: value(t, v) })) } },
    { key: 'state', header: t.f_masterState, value: p => p.masterState, text: p => value(t, p.masterState), sortable: true, cell: p => <StateBadge t={t} state={p.masterState}/>, filter: { kind: 'select', options: masterStates.map(v => ({ value: v, label: value(t, v) })) } },
    { key: 'company', header: t.employments, value: p => p.employments?.[0]?.legalEntityId ?? null, sortable: true, text: p => { const first = p.employments?.[0]; return first ? String(companyName(ws, first.legalEntityId)) : '' },
      ...(ws.capabilities.employmentRead ? { filter: { kind: 'select' as const, options: ws.legalEntities.map(c => ({ value: c.id, label: `${c.code} · ${c.name}` })) } } : {}),
      cell: p => p.employments === null ? t.hidden : p.employments.length === 0 ? t.noEmployment
        : p.employments.map(e => <div key={e.id}>{companyName(ws, e.legalEntityId)} · <bdi>{e.employeeNo}</bdi> <StateBadge t={t} state={e.state}/></div>) },
    ...(ws.capabilities.assignmentRead ? [{ key: 'plan', header: t.currentPlan, cell: (p: Person) => p.currentPlans?.map(d => <div key={d.assignmentId}>{d.kind === 'Shore' ? t.v_Shore : vesselName(ws, t, d.vesselId)} · {positionName(ws, t, d.positionId)}
      {' · '}{showTime(language, d.plannedTo, null, t)}</div>) }] : []),
  ], [t, ws, language])
  // PO6-D (UAT 23.12.2026 "Sıralama yok"): names are stored encrypted and the server has no sort order; the column headers sort the page in view.
  const order = usePageSort(page?.items ?? noPeople, columns, language)
  const grid: GridQuery = { q: text, sort: order.sort, dir: order.dir, page: 1, pageSize: 25, filters: { type: query.personType, state: query.masterState, company: query.legalEntityId } }
  const change = (next: GridQuery) => {
    if (order.take(next)) return
    setText(next.q.slice(0, 100))
    const wanted = { personType: next.filters.type ?? '', masterState: next.filters.state ?? '', legalEntityId: next.filters.company ?? '' }
    if (wanted.personType !== query.personType || wanted.masterState !== query.masterState || wanted.legalEntityId !== query.legalEntityId) setQuery({ ...query, ...wanted, offset: 0 })
  }
  return <>
    <DueNotice ctx={ctx}/>
    {error ? <HrState t={t} loading={false} error={error} retry={refresh}/> : <section aria-label={t.people}><h2>{t.people}</h2>
      {page?.windowTruncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {page && !page.searchAvailable && <p role="note" data-state="search-unavailable">{t.searchUnavailable}</p>}
      <ListGrid id="people" label={t.people} language={language} mode="server" rows={order.rows} columns={columns} rowKey={p => p.id} rowLabel={p => p.displayName ?? p.employments?.[0]?.employeeNo ?? value(t, 'Name' + p.nameState)} loading={loading} emptyText={t.empty}
        query={grid} onQueryChange={change} searchable={page?.searchAvailable !== false} searchPlaceholder={t.searchHint} onOpen={p => go(`${base}/${p.id}`)}
        create={can.personWrite && { label: t.newPerson, blocked: blockedText(t, disabled), run: () => go(`${base}/new`) }}
        commands={can.personWrite ? [{ key: 'edit', kind: 'edit', run: ([p]) => go(formHref(`${base}/${p.id}`, 'hr-type')) }] : []}
        footer={<EnterprisePagination label={t.people} previous={t.previous} next={t.next} previousDisabled={loading || query.offset === 0} nextDisabled={!page?.hasMore}
          onPrevious={() => setQuery({ ...query, offset: Math.max(0, query.offset - 25) })} onNext={() => setQuery({ ...query, offset: query.offset + 25 })}/>}/>
    </section>}
  </>
}

function NewPerson({ ctx }: { ctx: Ctx }) {
  const { t, ws, disabled, run, go } = ctx
  if (!ws.capabilities.personWrite) return <p role="alert" data-state="forbidden">{t.forbidden}</p>
  return <HrForm t={t} id="hr-new" page onCancel={() => go(base)} label={t.newPerson} submit={t.saveDraft} disabled={disabled} fields={[
    ...ws.capabilities.identityWrite ? [{ name: 'displayName', max: 200 }] : [],
    { name: 'personType', kind: 'select', required: true, options: options(t, personTypes) }, ...sourceFields(t)]}
    onSubmit={v => void run(hrCommand('POST', 'people', { personType: v.personType, displayName: v.displayName ?? null, sourceKind: v.sourceKind, sourceRef: v.sourceRef }), id => `${base}/${id}`)}>
    <p>{t.newPersonHint}</p>{!ws.capabilities.identityWrite && <p data-state="restricted">{t.nameNotAllowed}</p>}
  </HrForm>
}

function AssignmentRows({ ctx, rows, truncated }: { ctx: Ctx; rows: Assignment[]; truncated: boolean }) {
  const { t, ws, go, language } = ctx
  if (rows.length === 0) return <p data-state="empty">{t.empty}</p>
  return <><ul className="hr-list">{rows.map(a => <li key={a.id} data-assignment={a.id}>
    <Button type="button" variant="link" onClick={() => go(`/app/crew-assignments/${a.id}`)}>{a.kind === 'Shore' ? t.v_Shore : vesselName(ws, t, a.vesselId)}</Button>{' '}
    <StateBadge t={t} state={a.plan.state}/> <StateBadge t={t} state={a.actual.status}/>
    <p>{t.plan}: {showTime(language, a.plan.plannedFrom, a.plan.plannedZoneId, t)} – {showTime(language, a.plan.plannedTo, a.plan.plannedZoneId, t)}</p></li>)}</ul>
    {truncated && <p role="status" data-state="truncated">{t.truncated}</p>}</>
}

function PersonCard({ ctx, id }: { ctx: Ctx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, can = ws.capabilities
  const { data, error, loading } = useHrData(`person:${id}:${reload}`, async signal => {
    const [person, history, employments, assignments] = await Promise.all([hrApi.person(id, signal), hrApi.personRevisions(id, signal),
      can.employmentRead ? hrApi.employments('personId', id, signal) : null, can.assignmentRead ? hrApi.assignments('personId', id, signal) : null])
    return { person, history, employments, assignments }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const { person, history, employments, assignments } = data
  // DESIGN-WAVE3-20261206 (PersonelKarti.dc.html): the person as a card; every section stays on the page and the tabs jump to it.
  // A list the caller may not read is counted as unknown, never as zero.
  const k = cardsCopy[language]
  return <><BackButton onClick={() => go(base)}/><EntityCard aria-label={t.personCard} monogram={monogram(person.displayName)} title={<PersonName t={t} person={{ id: person.id, displayName: person.displayName, nameState: person.nameState ?? 'Unavailable' }}/>}
    meta={value(t, person.personType)} badges={<StateBadge t={t} state={person.masterState}/>}
    factsLabel={k.keyFigures}
    facts={[{ id: 'employments', label: t.employments, value: employments ? employments.items.length : null }, { id: 'assignments', label: t.assignments, value: assignments ? assignments.items.length : null },
      { id: 'crew', label: t.crewRecords, value: person.crewRecords ? person.crewRecords.length : null }]}
    tabMode="sections" tabs={[{ id: 'person-general', label: k.overview }, { id: 'person-employments', label: t.employments }, { id: 'person-assignments', label: t.assignments },
      { id: 'person-credentials', label: credentialCopy[language].title }, { id: 'person-crew', label: t.crewRecords }, { id: 'person-history', label: t.fieldHistory }]}>
    <div id="person-general" className="entity-card-section">
    <Facts items={[[t.f_personType, value(t, person.personType)], [t.f_masterState, <StateBadge key="s" t={t} state={person.masterState}/>]]}/>
    {/* UAT-QA-058: one edit form for the name and the basic details; the name only for holders of the crew identity write right. */}
    {person.canEdit && <HrForm t={t} id="hr-type" cancellable label={t.editType} submit={t.save} disabled={disabled} fields={[
      ...can.identityWrite ? [{ name: 'displayName', max: 200, initial: person.displayName ?? undefined }] : [],
      { name: 'personType', kind: 'select', required: true, options: options(t, personTypes), initial: person.personType }, ...sourceFields(t), { ...reasonField(t), required: false }]}
      onSubmit={v => void run(hrCommand('PUT', `people/${id}`, { expectedVersion: person.version, personType: v.personType, sourceKind: v.sourceKind, sourceRef: v.sourceRef, reason: v.reason,
        ...can.identityWrite && v.displayName && v.displayName !== person.displayName ? { displayName: v.displayName } : {} }))}/>}
    {person.canVerify && person.masterState === 'Draft' && <HrForm t={t} id="hr-verify" label={t.verify} submit={t.verify} disabled={disabled} fields={[reasonField(t)]}
      onSubmit={v => void run(hrCommand('POST', `people/${id}/verify`, { expectedVersion: person.version, targetState: 'Verified', reason: v.reason }))}><p>{t.independent}</p></HrForm>}
    </div>
    <section id="person-employments" className="entity-card-section" aria-label={t.employments}><h3>{t.employments}</h3>
      {!employments ? <p data-state="hidden">{t.hidden}</p> : employments.items.length === 0 ? <p data-state="empty">{t.noEmployment}</p>
        : <ul className="hr-list">{employments.items.map(e => { const zone = companyZone(ws, e.legalEntityId); return <li key={e.id} data-employment={e.id}>
          <Button type="button" variant="link" onClick={() => go(`${base}/employment/${e.id}`)}>{companyName(ws, e.legalEntityId)} · <bdi>{e.employeeNo}</bdi></Button> <StateBadge t={t} state={e.state}/>
          <p>{value(t, e.employmentType)} · {showTime(language, e.startAt, zone, t)} – {e.endAt ? showTime(language, e.endAt, zone, t) : t.openEnded}</p></li> })}</ul>}
      {employments?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {can.employmentWrite && <HrForm t={t} id="hr-employment" cancellable label={t.addEmployment} submit={t.saveDraft} disabled={disabled} fields={[
        { name: 'legalEntityId', kind: 'select', required: true, options: ws.legalEntities.map(c => [c.id, `${c.code} · ${c.name} (${value(t, c.status)})`] as const) },
        { name: 'employeeNo', required: true, max: 64 }, { name: 'employmentType', kind: 'select', required: true, options: options(t, employmentTypes) },
        { name: 'zoneId', kind: 'zone', required: true }, { name: 'startAt', kind: 'time', required: true }, { name: 'endAt', kind: 'time' }]}
        onSubmit={v => void run(hrCommand('POST', 'employments', { personId: id, legalEntityId: v.legalEntityId, employeeNo: v.employeeNo, employmentType: v.employmentType,
          startAt: v.startAt, endAt: v.endAt }), e => `${base}/employment/${e}`)}/>}
    </section>
    <section id="person-assignments" className="entity-card-section" aria-label={t.assignments}><h3>{t.assignments}</h3>
      {assignments ? <AssignmentRows ctx={ctx} rows={assignments.items} truncated={assignments.truncated}/> : <p data-state="hidden">{t.hidden}</p>}</section>
    {ws.capabilities.credentialRead && <PersonCredentials ctx={ctx} person={id}/>}
    <section id="person-crew" className="entity-card-section" aria-label={t.crewRecords}><h3>{t.crewRecords}</h3><p>{t.crewRecordsHint}</p>
      {person.crewRecords === null ? <p data-state="hidden">{t.hidden}</p> : person.crewRecords.length === 0 ? <p data-state="empty">{t.empty}</p>
        : <ul className="hr-list">{person.crewRecords.map(c => <li key={c.assignmentId}>
          <a href={`/app/crew-roster/${c.vesselId}/crew-profile/${c.assignmentId}`}>{vesselName(ws, t, c.vesselId)}</a></li>)}</ul>}
    </section>
    <div id="person-history" className="entity-card-section"><Revisions t={t} language={language} rows={history}/></div>
  </EntityCard></>
}

function EmploymentCard({ ctx, id }: { ctx: Ctx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, can = ws.capabilities
  const { data, error, loading } = useHrData(`employment:${id}:${reload}`, async signal => {
    const [row, assignments] = await Promise.all([hrApi.employment(id, signal), can.assignmentRead ? hrApi.assignments('employmentId', id, signal) : null])
    return { row, assignments }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const e = data.row, zone = companyZone(ws, e.legalEntityId)
  const status = (targetState: string, v: Values) =>
    void run(hrCommand('POST', `employments/${id}/status`, { expectedVersion: e.version, targetState, reason: v.reason }))
  return <article aria-label={t.employment}>
    <EnterpriseActions align="start">
      {can.personRead && <Button variant="outline" onClick={() => go(`${base}/${e.personId}`)}>{t.personCard}</Button>}
      {can.assignmentWrite && e.state === 'Active' && <Button variant="outline" disabled={disabled} onClick={() => go(`/app/crew-assignments/new?employmentId=${id}`)}>{t.newAssignment}</Button>}
      {ws.leave.read && ws.leave.write && e.state === 'Active' && <Button variant="outline" disabled={disabled} onClick={() => go(`${base}/leave/new/${id}`)}>{leaveCopy[ctx.language].newRequest}</Button>}
      {ws.leave.read && <Button variant="outline" onClick={() => go(`${base}/leave/balance/${id}`)}>{leaveCopy[ctx.language].balances}</Button>}</EnterpriseActions>
    <h2>{t.employment} <bdi>{e.employeeNo}</bdi> <StateBadge t={t} state={e.state}/></h2>
    <Facts items={[[t.person, <PersonName key="p" t={t} person={e.person}/>], [t.f_legalEntityId, companyName(ws, e.legalEntityId)], [t.f_employmentType, value(t, e.employmentType)],
      [t.f_startAt, showTime(language, e.startAt, zone, t)], [t.f_endAt, e.endAt ? showTime(language, e.endAt, zone, t) : t.openEnded], [t.approvedAt, showTime(language, e.activatedAt, zone, t)]]}/>
    {/* UAT5 T18: the server says who may approve this record (approval right and not the preparer); the button is never shown and then refused. */}
    {e.state === 'Draft' && can.employmentApprove && !e.canApprove && <p role="note" data-state="separation">{t.independent}</p>}
    {e.state === 'Draft' && e.canApprove && <HrForm t={t} id="hr-activate" label={t.approve} submit={t.approve} disabled={disabled} fields={[reasonField(t)]}
      onSubmit={v => status('Active', v)}><p>{t.independent} {t.employmentNeeds}</p></HrForm>}
    {e.state === 'Draft' && can.employmentWrite && <HrForm t={t} id="hr-cancel" label={t.cancelRecord} submit={t.cancelRecord} disabled={disabled} fields={[reasonField(t)]} onSubmit={v => status('Cancelled', v)}/>}
    <Placements ctx={ctx} employment={e}/>
    <EmploymentRecords ctx={ctx} employment={e}/>
    <AccountLinks ctx={ctx} employment={e}/>
    <section aria-label={t.assignments}><h3>{t.assignments}</h3>
      {data.assignments ? <AssignmentRows ctx={ctx} rows={data.assignments.items} truncated={data.assignments.truncated}/> : <p data-state="hidden">{t.hidden}</p>}</section>
    <Changes t={t} language={language} changes={movementReason(t, e.stateChanges)}/>
  </article>
}

type CompanyOption = HrWorkspace['legalEntities'][number]
function Companies({ ctx }: { ctx: Ctx }) {
  const { t, ws, go, language } = ctx, can = ws.capabilities, open = (c: CompanyOption) => `${base}/organization/${c.id}`
  if (!can.legalEntityRead && !can.organizationRead) return <p role="alert" data-state="forbidden">{t.forbidden}</p>
  const edits = can.legalEntityRead && can.legalEntityWrite
  return <section aria-label={t.organization}><h2>{t.organization}</h2><p>{t.companyHint}</p>
    <ListGrid id="hr-companies" label={t.organization} language={language} rows={ws.legalEntities} rowKey={c => c.id} rowLabel={c => `${c.code} · ${c.name}`} emptyText={t.empty} exportName="companies" onOpen={c => go(open(c))}
      columns={[{ key: 'code', header: t.f_code, value: c => c.code, cell: c => <bdi>{c.code}</bdi>, sortable: true }, { key: 'name', header: t.f_name, value: c => c.name, cell: c => <bdi>{c.name}</bdi>, sortable: true },
        { key: 'status', header: t.status, value: c => c.status, cell: c => <StateBadge t={t} state={c.status}/>, sortable: true, filter: occurring(ws.legalEntities, c => c.status, v => value(t, v)) }]}
      commands={edits ? [{ key: 'edit', kind: 'edit', run: ([c]) => go(formHref(open(c), 'hr-entity')) },
        { key: 'activate', kind: 'activate', label: t.activate, hidden: c => c.status === 'Active', run: ([c]) => go(formHref(open(c), 'hr-entity-status')) },
        { key: 'deactivate', kind: 'retire', selection: 'one', label: t.deactivate, hidden: c => c.status !== 'Active', run: ([c]) => go(formHref(open(c), 'hr-entity-status')) }] : []}/>
  </section>
}

function Company({ ctx, id }: { ctx: Ctx; id: string }) {
  const { t, ws, reload, refresh, go, language } = ctx, can = ws.capabilities
  const { data, error, loading } = useHrData(`company:${id}:${reload}`, async signal => {
    const [entity, history, departments] = await Promise.all([can.legalEntityRead ? hrApi.legalEntity(id, signal) : null,
      can.legalEntityRead ? hrApi.legalEntityRevisions(id, signal) : null, can.organizationRead ? hrApi.departments(id, signal) : null])
    return { entity, history, departments }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <article aria-label={t.f_legalEntityId}>
    <BackButton onClick={() => go(`${base}/organization`)}/>
    <h2>{companyName(ws, id)}</h2>
    {data.entity ? <EntityPanel ctx={ctx} entity={data.entity}/> : <p data-state="hidden">{t.hidden}</p>}
    {data.departments ? <Departments ctx={ctx} company={id} rows={data.departments.items} truncated={data.departments.truncated}/>
      : <section aria-label={t.departments}><h3>{t.departments}</h3><p data-state="hidden">{t.hidden}</p></section>}
    <CompanyStaff ctx={ctx} company={id}/>
    {data.entity && <Changes t={t} language={language} changes={data.entity.stateChanges}/>}
    {data.history && <Revisions t={t} language={language} rows={data.history}/>}
  </article>
}

function EntityPanel({ ctx, entity: e }: { ctx: Ctx; entity: LegalEntity }) {
  const { t, ws, disabled, run, language } = ctx, zone = e.hrTimeZone ?? 'UTC', path = `legal-entities/${e.id}`
  const target = e.status === 'Active' ? 'Inactive' : 'Active', action = target === 'Active' ? t.activate : t.deactivate
  return <>
    <Facts items={[[t.status, <StateBadge key="s" t={t} state={e.status}/>], [t.f_legalName, e.legalName ?? t.notRecorded], [t.f_countryCode, e.countryCode ?? t.notRecorded],
      [t.f_hrTimeZone, e.hrTimeZone ?? t.notRecorded], [t.f_baseLocale, e.baseLocale ?? t.notRecorded], [t.f_effectiveFrom, showTime(language, e.effectiveFrom, zone, t)],
      [t.f_effectiveTo, e.effectiveTo ? showTime(language, e.effectiveTo, zone, t) : t.openEnded]]}/>
    {e.missingForActivation.length > 0 && <p role="status" data-state="incomplete">{t.missing}: {e.missingForActivation.map(f => word(t, 'f_' + f)).join(', ')}</p>}
    {e.canEdit && <>
      <HrForm t={t} id="hr-entity" label={t.editCompany} submit={t.save} zone={zone} disabled={disabled} fields={[{ name: 'legalName', max: 300, initial: e.legalName ?? '' },
        { name: 'countryCode', max: 2, initial: e.countryCode ?? '', hint: t.countryHint }, { name: 'hrTimeZone', kind: 'zone', initial: e.hrTimeZone ?? '' },
        { name: 'baseLocale', kind: 'select', options: baseLocales.map(x => [x, x] as const), initial: e.baseLocale ?? '' },
        { name: 'effectiveFrom', kind: 'time', initial: wall(e.effectiveFrom, zone), iso: e.effectiveFrom }, { name: 'effectiveTo', kind: 'time', initial: wall(e.effectiveTo, zone), iso: e.effectiveTo },
        ...sourceFields(t), { ...reasonField(t), required: false }]}
        onSubmit={v => void run(hrCommand('PUT', path, { expectedVersion: e.version, legalName: v.legalName, countryCode: v.countryCode?.toUpperCase() ?? null, hrTimeZone: v.hrTimeZone,
          baseLocale: v.baseLocale, effectiveFrom: v.effectiveFrom, effectiveTo: v.effectiveTo, sourceKind: v.sourceKind, sourceRef: v.sourceRef, reason: v.reason }))}/>
      <HrForm t={t} id="hr-entity-status" label={action} submit={action} disabled={disabled} fields={[reasonField(t)]}
        onSubmit={v => void run(hrCommand('POST', `${path}/status`, { expectedVersion: e.version, targetState: target, reason: v.reason }))}/></>}

    <section aria-label={t.identifiers}><h3>{t.identifiers}</h3>
      {e.identifiers.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{e.identifiers.map(i => <li key={i.id} data-identifier={i.id}>
        {value(t, i.type)} · <bdi>{i.issuer}</bdi> · <bdi dir="ltr" translate="no">{i.maskedValue}</bdi> · {value(t, i.sourceKind)} {i.retiredAt && <StateBadge t={t} state="Retired"/>}
        {e.canEdit && !i.retiredAt && <HrForm t={t} id={`hr-id-${i.id}`} label={t.retire} submit={t.retire} disabled={disabled} fields={[reasonField(t)]}
          onSubmit={v => void run(hrCommand('POST', `${path}/identifiers/${i.id}/retire`, { expectedVersion: i.version, reason: v.reason }))}/>}</li>)}</ul>}
      {e.canEdit && <HrForm t={t} id="hr-identifier" label={t.addIdentifier} submit={t.save} disabled={disabled} fields={[{ name: 'type', kind: 'select', required: true, options: options(t, identifierTypes) },
        { name: 'issuer', required: true, max: 100 }, { name: 'value', required: true, max: 100 }, ...sourceFields(t)]}
        onSubmit={v => void run(hrCommand('POST', `${path}/identifiers`, { type: v.type, issuer: v.issuer, value: v.value, sourceKind: v.sourceKind, sourceRef: v.sourceRef }))}/>}
    </section>
    <section aria-label={t.roles}><h3>{t.roles}</h3>
      {e.roles.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{e.roles.map(r => <li key={r.id} data-role={r.id}>
        {value(t, r.role)}{r.vesselId && <> · {vesselName(ws, t, r.vesselId)}</>} <StateBadge t={t} state={r.state}/> <StateBadge t={t} state={r.verificationState}/>
        <p>{showTime(language, r.effectiveFrom, zone, t)} – {r.effectiveTo ? showTime(language, r.effectiveTo, zone, t) : t.openEnded}</p>
        {e.canEdit && r.state === 'Recorded' && <>
          {!r.effectiveTo && <HrForm t={t} id={`hr-end-${r.id}`} label={t.endRecord} submit={t.endRecord} zone={zone} disabled={disabled}
            fields={[{ name: 'effectiveTo', kind: 'time', required: true }, reasonField(t)]}
            onSubmit={v => void run(hrCommand('POST', `${path}/roles/${r.id}/end`, { expectedVersion: r.version, reason: v.reason, effectiveTo: v.effectiveTo }))}/>}
          <HrForm t={t} id={`hr-cancel-${r.id}`} label={t.cancelRecord} submit={t.cancelRecord} disabled={disabled} fields={[reasonField(t)]}
            onSubmit={v => void run(hrCommand('POST', `${path}/roles/${r.id}/cancel`, { expectedVersion: r.version, reason: v.reason }))}><p>{t.independent}</p></HrForm></>}</li>)}</ul>}
      {e.canEdit && <HrForm t={t} id="hr-role" label={t.addRole} submit={t.save} zone={zone} disabled={disabled} fields={[{ name: 'role', kind: 'select', required: true, options: options(t, companyRoles) },
        { name: 'vesselId', kind: 'select', options: ws.vessels.map(v => [v.id, `${v.code} · ${v.name}`] as const), hint: t.roleVesselHint },
        { name: 'effectiveFrom', kind: 'time', required: true }, { name: 'effectiveTo', kind: 'time' }, ...sourceFields(t)]}
        onSubmit={v => void run(hrCommand('POST', `${path}/roles`, { role: v.role, vesselId: v.vesselId, effectiveFrom: v.effectiveFrom, effectiveTo: v.effectiveTo, sourceKind: v.sourceKind, sourceRef: v.sourceRef }))}/>}
    </section>
  </>
}

function Departments({ ctx, company, rows, truncated }: { ctx: Ctx; company: string; rows: Department[]; truncated: boolean }) {
  const { t, ws, disabled, run } = ctx, zone = companyZone(ws, company), known = new Set(rows.map(d => d.id))
  const parents = (self?: string) => rows.filter(d => d.id !== self && (d.state === 'Draft' || d.state === 'Active')).map(d => [d.id, `${d.code} · ${d.name}`] as const)
  // A unit whose parent lies outside a truncated answer is shown at the top level instead of disappearing.
  const branch = (parent: string | null): ReactNode => {
    const list = rows.filter(d => parent === null ? d.parentId === null || !known.has(d.parentId) : d.parentId === parent)
    return list.length > 0 && <ul className="hr-tree">{list.map(d => <li key={d.id}><DepartmentRow ctx={ctx} row={d} zone={zone} parents={parents(d.id)}/>{branch(d.id)}</li>)}</ul>
  }
  return <section aria-label={t.departments}><h3>{t.departments}</h3><AboutNote><p>{t.departmentHint}</p></AboutNote>
    {truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {rows.length === 0 ? <p data-state="empty">{t.empty}</p> : branch(null)}
    {ws.capabilities.organizationWrite && <HrForm t={t} id="hr-department" label={t.addDepartment} submit={t.saveDraft} zone={zone} disabled={disabled}
      fields={[{ name: 'code', required: true, max: 64, hint: t.codeHint }, { name: 'name', required: true, max: 200 },
        { name: 'parentId', kind: 'select', options: parents() }, { name: 'effectiveFrom', kind: 'time' }]}
      onSubmit={v => void run(hrCommand('POST', 'departments', { legalEntityId: company, code: v.code, name: v.name, parentId: v.parentId, effectiveFrom: v.effectiveFrom }))}/>}
  </section>
}

function DepartmentRow({ ctx, row: d, zone, parents }: { ctx: Ctx; row: Department; zone: string; parents: (readonly [string, string])[] }) {
  const { t, ws, disabled, run, language } = ctx, can = ws.capabilities, [history, setHistory] = useState(false)
  const status = (targetState: string, v: Values) =>
    void run(hrCommand('POST', `departments/${d.id}/status`, { expectedVersion: d.version, targetState, reason: v.reason, endAt: v.endAt ?? null }))
  return <div data-department={d.id}><strong><bdi>{d.code}</bdi> · <bdi>{d.name}</bdi></strong> <StateBadge t={t} state={d.state}/>
    <p>{showTime(language, d.effectiveFrom, zone, t)} – {d.effectiveTo ? showTime(language, d.effectiveTo, zone, t) : t.openEnded}</p>
    {d.state === 'Draft' && can.organizationWrite && <HrForm t={t} id={`hr-dep-${d.id}`} label={t.edit} submit={t.saveDraft} zone={zone} disabled={disabled}
      fields={[{ name: 'name', required: true, max: 200, initial: d.name }, { name: 'parentId', kind: 'select', options: parents, initial: d.parentId ?? '' },
        { name: 'effectiveFrom', kind: 'time', initial: wall(d.effectiveFrom, zone), iso: d.effectiveFrom }]}
      onSubmit={v => void run(hrCommand('PUT', `departments/${d.id}`, { expectedVersion: d.version, name: v.name, parentId: v.parentId, effectiveFrom: v.effectiveFrom }))}/>}
    {d.state === 'Draft' && can.organizationApprove && !d.canApprove && <p role="note" data-state="separation">{t.independent}</p>}
    {d.state === 'Draft' && d.canApprove && <HrForm t={t} id={`hr-dep-a-${d.id}`} label={t.approve} submit={t.approve} disabled={disabled}
      fields={[reasonField(t)]} onSubmit={v => status('Active', v)}><p>{t.independent}</p></HrForm>}
    {d.state === 'Draft' && can.organizationWrite && <HrForm t={t} id={`hr-dep-c-${d.id}`} label={t.cancelRecord} submit={t.cancelRecord} disabled={disabled}
      fields={[reasonField(t)]} onSubmit={v => status('Cancelled', v)}/>}
    {d.state === 'Active' && can.organizationWrite && can.organizationApprove && <HrForm t={t} id={`hr-dep-r-${d.id}`} label={t.retire} submit={t.retire} zone={zone} disabled={disabled}
      fields={[{ name: 'endAt', kind: 'time' }, reasonField(t)]} onSubmit={v => status('Retired', v)}/>}
    <details onToggle={e => setHistory(e.currentTarget.open)}><summary>{t.stateHistory}</summary>{history && <DepartmentHistory ctx={ctx} id={d.id}/>}</details>
  </div>
}
function DepartmentHistory({ ctx, id }: { ctx: Ctx; id: string }) {
  const { data, error, loading } = useHrData(`department:${id}:${ctx.reload}`, signal => hrApi.department(id, signal))
  return data ? <Changes t={ctx.t} language={ctx.language} changes={data.stateChanges}/> : <HrState t={ctx.t} loading={loading} error={error} retry={ctx.refresh}/>
}

// HR03 today: the vessel-local crew positions. They are declarations, not an approved position catalogue or a crewing need.
function Positions({ ctx }: { ctx: Ctx }) {
  const { t, ws } = ctx
  if (!ws.capabilities.assignmentRead && !ws.capabilities.organizationRead) return <p role="alert" data-state="forbidden">{t.forbidden}</p>
  return <section aria-label={t.positions}><h2>{t.positions}</h2><AboutNote><p>{t.positionHint}</p></AboutNote>
    {ws.vessels.length === 0 && <p data-state="empty">{t.empty}</p>}
    {ws.vessels.map(v => { const list = ws.positions.filter(p => p.vesselId === v.id); return <section key={v.id} aria-label={v.name}><h3>{v.code} · {v.name}</h3>
      <a href={`/app/crew-roster/${v.id}`}>{t.openRoster}</a>
      {list.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{list.map(p => <li key={p.id} data-position={p.id}><strong><bdi>{p.code}</bdi></strong> <StateBadge t={t} state="Unverified"/>
        <Facts items={[[t.f_rank, p.rank ?? t.notRecorded], [t.f_capacity, p.capacity ?? t.notRecorded], [t.f_department, p.department ?? t.notRecorded]]}/></li>)}</ul>}</section> })}
  </section>
}
