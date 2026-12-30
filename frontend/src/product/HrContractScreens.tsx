import { useState, type ReactNode } from 'react'
import { BackButton } from '../components/BackLink'
import { DefinitionGrid, DefinitionPanel, matchesSearch, patternText } from '../components/patterns'
import { localizedCopy } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { isGuid } from './identifiers'
import { hrApi, hrCommand, type Employment, type HrWorkspace, type Listed, type StateChange } from './hr-api'
import { contractApi, contractStates, exitStates, movementReasons, ranks, transferStates, type Contract, type ContractAction, type ContractType, type Dependant, type ExitPlan, type Impact, type Transfer } from './hr-contract-api'
import { BalanceFacts, CompanySelect, EmploymentPicker, LeaveBadge, leaveCopy, referenceFields, StateSelect, type LeaveCtx } from './HrLeaveScreens'
import { Changes, companyName, companyZone, Facts, HrForm, HrState, hrCopy, options, PersonName, reasonField, showTime, useHrData, value, wall, word, type Field, type HrCopy } from './hr-shared'
import { leaveApi } from './hr-leave-api'
import { ContractDocument } from './HrContractDocument'
import { CompanyChecklist } from './HrPlacement'
import { placementCopy } from './hr-placement-api'
import { ruleCopy } from './HrRuleScreens'
import { showDay } from './hr-format'
import type { Ctx } from './PeopleWorkspace'
import { localizedText } from './bilingual-display'
import { AboutNote } from '../components/patterns/AboutNote'

// SCREENS-HR-CONTRACT: contracts, leaving and company transfer inside people-workspace (52.01 HR06-HR08). 13.05 gives them no own screen.
// Ending an employment closes nothing else: the records that still depend on it are listed for a person to follow up.
export const contractCopy = localizedCopy('HrContract_tsx_copy')
type ContractCopy = (typeof contractCopy)['en']
const people = '/app/people-workspace', base = `${people}/contracts`
export type ContractRoute = { page: 'contracts' | 'types' | 'leaving' | 'transfers'; id?: undefined }
  | { page: 'new-contract' | 'new-exit' | 'new-transfer' | 'contract' | 'exit' | 'transfer'; id: string }
// The employment is optional on the "new" pages (empty id): the page then asks for it.
export function readContractRoute(tail: string[]): ContractRoute | null {
  const sections = { leaving: ['leaving', 'new-exit', 'exit'], transfers: ['transfers', 'new-transfer', 'transfer'], contracts: ['contracts', 'new-contract', 'contract'] } as const
  const section = tail[0] === 'leaving' || tail[0] === 'transfers' ? tail[0] : 'contracts', rest = section === 'contracts' ? tail : tail.slice(1), [list, create, card] = sections[section]
  if (rest.length === 0) return { page: list }
  if (section === 'contracts' && rest.length === 1 && rest[0] === 'types') return { page: 'types' }
  if (rest[0] === 'new') return rest.length === 1 ? { page: create, id: '' } : rest.length === 2 && isGuid(rest[1]) ? { page: create, id: rest[1].toLowerCase() } : null
  return rest.length === 1 && isGuid(rest[0]) ? { page: card, id: rest[0].toLowerCase() } : null
}
export const contractHome = ({ contracts, capabilities }: HrWorkspace) => contracts.read ? base : capabilities.employmentRead ? `${base}/leaving` : contracts.transferRead ? `${base}/transfers` : null

type ContractCtx = Omit<LeaveCtx, 't'> & { t: LeaveCtx['t'] & ContractCopy }
const merge = (ctx: Ctx): ContractCtx => ({ ...ctx, t: { ...hrCopy[ctx.language], ...leaveCopy[ctx.language], ...ruleCopy[ctx.language], ...placementCopy[ctx.language], ...contractCopy[ctx.language] } as ContractCtx['t'] })
// The server keeps closed codes; the reason of a replacement is the kind of the newer version.
export const movementReason = (copy: HrCopy, changes: StateChange[] | null) => {
  const t = copy as Record<string, string>
  return changes?.map(c => ({ ...c, reason: t['r_' + c.reason] ?? t['v_' + c.reason] ?? c.reason })) ?? null
}
const reasonCode = (t: HrCopy, initial?: string): Field => ({ name: 'reasonCode', kind: 'select', required: true, options: movementReasons.map(x => [x, word(t, 'r_' + x)] as const), initial, hint: word(t, 'reasonCodeHint') })

// One step of a record. The server lists the steps; a step without a reason is sent with none.
type Step = readonly [action: string, route: string, withReason: boolean, hint?: string]
const Steps = ({ ctx: { t, disabled, run }, path, version, steps }: { ctx: ContractCtx; path: string; version: number; steps: (Step | false)[] }) =>
  <>{steps.map(s => s && <HrForm key={s[0]} t={t} id={`step-${s[0]}`} label={word(t, 'a_' + s[0])} submit={word(t, 'a_' + s[0])} disabled={disabled} fields={s[2] ? [reasonCode(t)] : []}
    onSubmit={v => void run(hrCommand('POST', `${path}/${s[1]}`, { expectedVersion: version, action: s[0], reasonCode: v.reasonCode ?? null }))}>{s[3] && <p>{s[3]}</p>}</HrForm>)}</>

export function ContractScreens({ ctx: shared, route }: { ctx: Ctx; route: ContractRoute }) {
  const ctx = merge(shared), { t, ws, go } = ctx, can = ws.contracts, hr = ws.capabilities, id = route.id ?? ''
  const tabs = [['contracts', base, t.contractList, can.read], ['leaving', `${base}/leaving`, t.leaving, hr.employmentRead], ['transfers', `${base}/transfers`, t.transfers, can.transferRead],
    ['types', `${base}/types`, t.contractTypes, can.read]] as const
  const tab = route.page === 'new-contract' || route.page === 'contract' ? 'contracts' : route.page === 'new-exit' || route.page === 'exit' ? 'leaving'
    : route.page === 'new-transfer' || route.page === 'transfer' ? 'transfers' : route.page
  const allowed = tabs.find(x => x[0] === tab)![3] && (route.page === 'new-contract' ? can.write : route.page === 'new-exit' ? hr.employmentWrite : route.page === 'new-transfer' ? can.transferWrite : true)
  return <>
    <nav aria-label={t.contracts}><EnterpriseActions align="start">{tabs.filter(x => x[3]).map(([key, href, label]) =>
      <Button key={key} variant="outline" aria-current={tab === key ? 'page' : undefined} onClick={() => go(href)}>{label}</Button>)}</EnterpriseActions></nav>
    <AboutNote><p>{t.contractBoundary}</p></AboutNote>
    {!allowed ? <p role="alert" data-state="forbidden">{t.forbidden}</p>
      : route.page === 'contracts' ? <><DueContracts ctx={ctx}/><ContractList ctx={ctx}/></> : route.page === 'new-contract' ? <NewContract key={id} ctx={ctx} id={id}/> : route.page === 'contract' ? <ContractCard key={id} ctx={ctx} id={id}/>
      : route.page === 'leaving' ? <ExitList ctx={ctx}/> : route.page === 'new-exit' ? <NewExit key={id} ctx={ctx} id={id}/> : route.page === 'exit' ? <ExitCard key={id} ctx={ctx} id={id}/>
      : route.page === 'transfers' ? <TransferList ctx={ctx}/> : route.page === 'new-transfer' ? <NewTransfer key={id} ctx={ctx} id={id}/> : route.page === 'transfer' ? <TransferCard key={id} ctx={ctx} id={id}/>
      : <Types ctx={ctx}/>}
  </>
}

// ---------- Lists ----------
function Rows<T extends { id: string }>({ t, data, row }: { t: HrCopy; data: Listed<T>; row: (x: T) => ReactNode }) {
  return <>{data.items.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.items.map(x => <li key={x.id} data-record={x.id}>{row(x)}</li>)}</ul>}
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}</>
}
function RecordList<T extends { id: string }>({ ctx, name, title, states, load, create, row }: { ctx: ContractCtx; name: string; title: string; states: readonly string[]; create: readonly [boolean, string, string]
  load: (filters: { legalEntityId: string; state: string }, signal: AbortSignal) => Promise<Listed<T>>; row: (x: T) => ReactNode }) {
  const { t, reload, refresh, disabled, go } = ctx, [company, setCompany] = useState(''), [state, setState] = useState('')
  const { data, error, loading } = useHrData(`${name}:${reload}:${company}:${state}`, signal => load({ legalEntityId: company, state }, signal))
  return <section aria-label={title}><h2>{title}</h2>
    {create[0] && <EnterpriseActions align="start"><Button disabled={disabled} onClick={() => go(create[1])}>{create[2]}</Button></EnterpriseActions>}
    <div className="hr-filters"><CompanySelect ctx={ctx} id={`${name}-company`} selected={company} onChange={setCompany} all={t.all}/>
      <StateSelect t={t} id={`${name}-state`} states={states} selected={state} onChange={setState}/></div>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>{data && <Rows t={t} data={data} row={row}/>}</section>
}
const contractRow = ({ t, ws, go, language }: ContractCtx) => (x: Contract) => <>
  <Button type="button" variant="link" onClick={() => go(`${base}/${x.id}`)}><PersonName t={t} person={x.person}/> · <bdi>{x.code}</bdi></Button> <LeaveBadge t={t} state={x.state}/>{x.phase && <> · {word(t, 'phase_' + x.phase)}</>}
  <p>{companyName(ws, x.legalEntityId)} · <bdi>{x.contractTypeName}</bdi> · {value(t, x.rank)} · {showDay(language, x.validFrom, '')} – {showDay(language, x.effectiveLastDay ?? x.lastDay, t.openEnded)}</p>
  {x.attention && <p data-attention={x.attention}>{word(t, 'attention_' + x.attention)}</p>}</>
const exitRow = ({ t, ws, go, language }: ContractCtx) => (x: ExitPlan) => <>
  <Button type="button" variant="link" onClick={() => go(`${base}/leaving/${x.id}`)}><PersonName t={t} person={x.person}/></Button> <LeaveBadge t={t} state={x.state}/>
  <p>{companyName(ws, x.legalEntityId)} · {t.f_endAt}: {showTime(language, x.endAt, companyZone(ws, x.legalEntityId), t)}</p></>
const transferRow = ({ t, ws, go, language }: ContractCtx) => (x: Transfer) => <>
  <Button type="button" variant="link" onClick={() => go(`${base}/transfers/${x.id}`)}><PersonName t={t} person={x.person}/></Button> <LeaveBadge t={t} state={x.state}/>
  <p>{companyName(ws, x.sourceLegalEntityId)} → {companyName(ws, x.targetLegalEntityId)} · {showTime(language, x.boundaryAt, companyZone(ws, x.targetLegalEntityId), t)}</p></>
const ContractList = ({ ctx }: { ctx: ContractCtx }) => <RecordList ctx={ctx} name="contract" title={ctx.t.contractList} states={contractStates} load={contractApi.contracts} row={contractRow(ctx)}
  create={[ctx.ws.contracts.write, `${base}/new`, ctx.t.newContract]}/>
// Contracts whose own notice days have been reached, whose period has passed or whose type has no notice days.
function DueContracts({ ctx }: { ctx: ContractCtx }) {
  const { t, reload, refresh } = ctx, { data, error, loading } = useHrData(`due:${reload}`, signal => contractApi.due('', signal))
  return <section aria-label={t.due}><h2>{t.due}</h2><p>{t.dueHint}</p>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : data.items.length === 0 && !data.truncated ? <p data-state="empty">{t.dueNone}</p> : <Rows t={t} data={data} row={contractRow(ctx)}/>}</section>
}
// One line on the people page. Nothing is shown when nothing is due; a failed check is never read as "nothing".
export function DueNotice({ ctx: { language, ws, reload, refresh, go, t } }: { ctx: Ctx }) {
  const copy = contractCopy[language], { data, error } = useHrData(`due-notice:${reload}`, async signal => ws.contracts.read ? await contractApi.due('', signal) : null)
  return error ? <section aria-label={copy.due}><h2>{copy.due}</h2><HrState t={t} loading={false} error={error} retry={refresh}/></section>
    : !data || data.items.length === 0 && !data.truncated ? null : <p role="status" data-state="due"><Button type="button" variant="link" onClick={() => go(base)}>{copy.due}: {new Intl.NumberFormat(language).format(data.items.length)}{data.truncated && '+'}</Button></p>
}
const ExitList = ({ ctx }: { ctx: ContractCtx }) => <RecordList ctx={ctx} name="exit" title={ctx.t.leaving} states={exitStates} load={contractApi.exits} row={exitRow(ctx)}
  create={[ctx.ws.capabilities.employmentWrite, `${base}/leaving/new`, ctx.t.newExit]}/>
const TransferList = ({ ctx }: { ctx: ContractCtx }) => <RecordList ctx={ctx} name="transfer" title={ctx.t.transfers} states={transferStates} load={contractApi.transfers} row={transferRow(ctx)}
  create={[ctx.ws.contracts.transferWrite, `${base}/transfers/new`, ctx.t.newTransfer]}/>

// The same three lists for one employment, on the employment card.
export function EmploymentRecords({ ctx: shared, employment: e }: { ctx: Ctx; employment: Employment }) {
  const ctx = merge(shared), { t, ws, reload, refresh, disabled, go } = ctx, can = ws.contracts, hr = ws.capabilities
  const { data, error, loading } = useHrData(`employment-records:${e.id}:${reload}`, async signal => {
    const filter = { employmentId: e.id }
    const [contracts, exits, transfers] = await Promise.all([can.read ? contractApi.contracts(filter, signal) : null, contractApi.exits(filter, signal), can.transferRead ? contractApi.transfers(filter, signal) : null])
    return { contracts, exits, transfers }
  })
  return <section aria-label={t.contracts}><h3>{t.contracts}</h3>
    <EnterpriseActions align="start">
      {can.read && can.write && (e.state === 'Draft' || e.state === 'Active') && <Button variant="outline" disabled={disabled} onClick={() => go(`${base}/new/${e.id}`)}>{t.newContract}</Button>}
      {hr.employmentWrite && e.state === 'Active' && <Button variant="outline" disabled={disabled} onClick={() => go(`${base}/leaving/new/${e.id}`)}>{t.newExit}</Button>}
      {can.transferRead && can.transferWrite && e.state === 'Active' && <Button variant="outline" disabled={disabled} onClick={() => go(`${base}/transfers/new/${e.id}`)}>{t.newTransfer}</Button>}</EnterpriseActions>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      <h4>{t.contractList}</h4>{data.contracts ? <Rows t={t} data={data.contracts} row={contractRow(ctx)}/> : <p data-state="hidden">{t.hidden}</p>}
      <h4>{t.leaving}</h4><Rows t={t} data={data.exits} row={exitRow(ctx)}/>
      <h4>{t.transfers}</h4>{data.transfers ? <Rows t={t} data={data.transfers} row={transferRow(ctx)}/> : <p data-state="hidden">{t.hidden}</p>}</>}
  </section>
}

function NewFor({ ctx, title, id, hint, states, path, children }: { ctx: ContractCtx; title: string; id: string; hint: string; states: readonly string[]; path: string; children: ReactNode }) {
  return <section aria-label={title}><h2>{title}</h2><p>{hint}</p>
    {!id || !ctx.ws.capabilities.employmentRead ? <EmploymentPicker ctx={ctx} states={states} open={e => ctx.go(`${path}/new/${e}`)}/> : children}</section>
}
function EmploymentFacts({ ctx: { t, ws, language }, row: e }: { ctx: ContractCtx; row: Employment }) {
  const zone = companyZone(ws, e.legalEntityId)
  return <Facts items={[[t.person, <PersonName key="p" t={t} person={e.person}/>], [t.f_legalEntityId, companyName(ws, e.legalEntityId)], [t.employment, <bdi key="e">{e.employeeNo}</bdi>],
    [t.f_startAt, showTime(language, e.startAt, zone, t)], [t.f_endAt, e.endAt ? showTime(language, e.endAt, zone, t) : t.openEnded]]}/>
}

// ---------- Contracts ----------
// A renewal has new days; a renewal and a correction both need their own document, so the old one is never copied.
const contractFields = (t: ContractCtx['t'], types: ContractType[], c?: Contract, kind?: 'Renewal' | 'Correction'): Field[] => [
  { name: 'contractTypeId', kind: 'select', required: true, options: types.map(x => [x.id, `${x.code} · ${x.name}`] as const), initial: types.some(x => x.id === c?.contractTypeId) ? c!.contractTypeId : '' },
  { name: 'code', required: true, max: 64, initial: kind ? '' : c?.code, hint: t.contractCodeHint }, { name: 'rank', kind: 'select', required: true, options: options(t, ranks), initial: c?.rank, hint: t.rankHint },
  { name: 'validFrom', kind: 'date', rowStart: true, required: true, initial: kind === 'Renewal' ? '' : c?.validFrom }, { name: 'lastDay', kind: 'date', initial: kind === 'Renewal' ? '' : c?.lastDay ?? '', hint: t.lastDayHint },
  ...referenceFields(t).map(f => ({ ...f, required: false, initial: kind ? '' : (f.name === 'sourceKind' ? c?.sourceKind : c?.sourceRef) ?? '', hint: f.name === 'sourceRef' ? t.evidenceHint : f.hint }))]
const contractBody = (v: Record<string, string | null>) => ({ contractTypeId: v.contractTypeId, code: v.code, rank: v.rank, validFrom: v.validFrom, lastDay: v.lastDay, sourceKind: v.sourceKind, sourceRef: v.sourceRef })

function NewContract({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run } = ctx
  const { data, error, loading } = useHrData(`contract-new:${id}:${reload}`, async signal => {
    if (!id || !ws.capabilities.employmentRead) return null
    const employment = await hrApi.employment(id, signal)
    return { employment, types: (await contractApi.types(employment.legalEntityId, signal)).items.filter(x => x.state === 'Active') }
  })
  return <NewFor ctx={ctx} title={t.newContract} id={id} hint={t.contractDraftHint} states={['Draft', 'Active']} path={base}>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <><EmploymentFacts ctx={ctx} row={data.employment}/>
      {data.types.length === 0 ? <p data-state="empty">{t.noContractTypes}</p> : <HrForm t={t} id="contract-new" page onCancel={() => ctx.go(base)} label={t.newContract} submit={t.saveDraft} disabled={disabled} fields={contractFields(t, data.types)}
        onSubmit={v => void run(hrCommand('POST', 'contracts', { employmentId: id, previousContractId: null, kind: 'Initial', ...contractBody(v) }), x => `${base}/${x}`)}/>}</>}
  </NewFor>
}

function ContractCard({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx
  const { data, error, loading } = useHrData(`contract:${id}:${reload}`, async signal => {
    const row = await contractApi.contract(id, signal), editable = row.allowedActions.some(a => a === 'Edit' || a === 'Renew' || a === 'Correct')
    return { row, types: editable ? (await contractApi.types(row.legalEntityId, signal)).items.filter(x => x.state === 'Active') : [] }
  })
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const { row: c, types } = data, can = (a: ContractAction) => c.allowedActions.includes(a), day = (d: string | null) => showDay(language, d, t.openEnded), at = (iso: string | null) => showTime(language, iso, c.zoneId, t)
  const step = (a: ContractAction, route: string, withReason: boolean, hint?: string): Step | false => can(a) && [a, route, withReason, hint]
  // The reader may approve in general, but not a record they prepared themselves.
  const own = ws.contracts.activate && (c.state === 'InReview' && !can('Return') || c.state === 'EndRequested' && !can('ApproveEnd'))
  const successor = (kind: 'Renewal' | 'Correction', action: 'Renew' | 'Correct', hint: string) => can(action) && <HrForm t={t} id={`contract-${action}`} label={word(t, 'a_' + action)} submit={t.saveDraft} disabled={disabled}
    fields={contractFields(t, types, c, kind)} onSubmit={v => void run(hrCommand('POST', 'contracts', { employmentId: c.employmentId, previousContractId: id, kind, ...contractBody(v) }), x => `${base}/${x}`)}><p>{hint}</p></HrForm>
  return <article aria-label={t.contract}>
    <BackButton onClick={() => go(base)}/>
    <EnterpriseActions align="start">
      {ws.capabilities.employmentRead && <Button variant="outline" onClick={() => go(`${people}/employment/${c.employmentId}`)}>{t.employment}</Button>}
      {c.previousContractId && <Button variant="outline" onClick={() => go(`${base}/${c.previousContractId}`)}>{t.previousVersion}</Button>}
      {c.replacedById && <Button variant="outline" onClick={() => go(`${base}/${c.replacedById}`)}>{t.nextVersion}</Button>}</EnterpriseActions>
    <h2><PersonName t={t} person={c.person}/> · <bdi>{c.code}</bdi> <LeaveBadge t={t} state={c.state}/></h2>
    {c.attention && <p role="status" data-attention={c.attention}>{word(t, 'attention_' + c.attention)}</p>}
    <Facts items={[[t.f_legalEntityId, companyName(ws, c.legalEntityId)], [t.f_contractTypeId, <bdi key="t">{c.contractTypeCode} · {c.contractTypeName}</bdi>], [t.contractKind, value(t, c.kind)], [t.f_rank, value(t, c.rank)],
      [t.f_validFrom, day(c.validFrom)], [t.f_lastDay, day(c.lastDay)], ...(c.activatedAt ? [[t.effectiveLastDay, day(c.effectiveLastDay)] as [string, ReactNode]] : []), [t.f_zoneId, <bdi key="z">{c.zoneId}</bdi>],
      [t.phase, c.phase ? word(t, 'phase_' + c.phase) : t.none], [t.f_sourceRef, c.sourceRef ? <span key="s">{c.sourceKind && value(t, c.sourceKind)} (<bdi>{c.sourceRef}</bdi>)</span> : t.notRecorded],
      [t.evidence, <LeaveBadge key="e" t={t} state={c.evidenceState}/>], [t.submittedAt, at(c.submittedAt)], [t.approvedAt, at(c.activatedAt)]]}/>
    {c.endLastDay && <section aria-label={t.a_RequestEnd}><h3>{t.a_RequestEnd}</h3><Facts items={[[t.f_lastDay, day(c.endLastDay)], [t.f_sourceRef, <bdi key="r">{c.endSourceRef}</bdi>], [t.f_reasonCode, word(t, 'r_' + c.endReasonCode)]]}/></section>}
    {own && <p data-state="separation">{t.authorsHint}</p>}
    <ContractDocument ctx={ctx} contract={c}/>
    {can('Edit') && <HrForm key={`edit-${c.version}`} t={t} id="contract-edit" label={t.edit} submit={t.saveDraft} disabled={disabled} fields={contractFields(t, types, c)}
      onSubmit={v => void run(hrCommand('PUT', `contracts/${id}`, { expectedVersion: c.version, ...contractBody(v) }))}/>}
    <Steps ctx={ctx} path={`contracts/${id}`} version={c.version} steps={[step('Submit', 'status', false, t.authorsHint), step('Cancel', 'status', true), step('VerifyEvidence', 'evidence', false), step('RejectEvidence', 'evidence', true),
      step('Activate', 'decision', false), step('Return', 'decision', true), step('Reject', 'decision', true), step('ApproveEnd', 'decision', false, t.endHint), step('RefuseEnd', 'decision', true)]}/>
    {successor('Renewal', 'Renew', t.renewHint)}{successor('Correction', 'Correct', t.correctHint)}
    {can('RequestEnd') && <HrForm t={t} id="contract-end" label={t.a_RequestEnd} submit={t.a_RequestEnd} disabled={disabled} fields={[{ name: 'lastDay', kind: 'date', required: true }, { name: 'sourceRef', required: true, max: 64, hint: t.referenceHint }, reasonCode(t)]}
      onSubmit={v => void run(hrCommand('POST', `contracts/${id}/end`, { expectedVersion: c.version, lastDay: v.lastDay, sourceRef: v.sourceRef, reasonCode: v.reasonCode }))}><p>{t.endHint}</p></HrForm>}
    <Changes t={t} language={language} changes={movementReason(t, c.stateChanges)}/>
  </article>
}

// UAT2-DEFS-20261207 (PO 030 "Ayar ve tanım"): contract types as a definition grid; a type opens in the side panel with only the
// state changes the server allows (allowedActions). Approval stays with an independent person (four eyes).
function Types({ ctx }: { ctx: ContractCtx }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx, [company, setCompany] = useState(''), names = { Active: t.approve, Cancelled: t.cancelRecord, Retired: t.retire }
  const [selected, setSelected] = useState<string | null>(null), [query, setQuery] = useState('')
  const { data, error, loading } = useHrData(`contract-types:${reload}:${company}`, signal => contractApi.types(company, signal))
  const chosen = data?.items.find(x => x.id === selected) ?? null
  const rows = data?.items.filter(x => matchesSearch(query, x.code, x.name, x.nameEn ?? '')) ?? []
  return <section aria-label={t.contractTypes}><h2>{t.contractTypes}</h2><p>{t.contractTypeHint}</p>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data && <DefinitionGrid id="contract-types" label={t.contractTypes} language={language} rows={rows} total={data.items.length} rowKey={x => x.id} selected={selected} onSelect={setSelected}
      titleHeader={t.contractTypes} rowTitle={x => <bdi>{localizedText(language, x.name, x.nameEn)}</bdi>} rowMeta={x => x.code} search={query} onSearch={setQuery} empty={data.items.length === 0 ? t.empty : undefined}
      filters={<div className="hr-filters"><CompanySelect ctx={ctx} id="contract-type-company" selected={company} onChange={setCompany} all={t.all}/></div>}
      columns={[{ key: 'state', header: patternText('status', undefined, language), cell: x => <LeaveBadge t={t} state={x.state}/> },
        { key: 'company', header: t.f_legalEntityId ?? '', cell: x => companyName(ws, x.legalEntityId) },
        { key: 'notice', header: t.f_noticeDays, cell: x => x.noticeDays === null ? <span data-state="unconfigured">{t.noticeNone}</span> : new Intl.NumberFormat(language).format(x.noticeDays) }]}
      panel={chosen && <DefinitionPanel key={`${chosen.id}:${chosen.version}`} title={<bdi>{localizedText(language, chosen.name, chosen.nameEn)}</bdi>} code={chosen.code} onClose={() => setSelected(null)} language={language} testId="contract-type-detail"
          stage={chosen.state === 'Draft' ? 'review' : chosen.state === 'Active' ? 'published' : 'unknown'} fourEyes={chosen.allowedActions.includes('Active')}>
        <p><LeaveBadge t={t} state={chosen.state}/> · {companyName(ws, chosen.legalEntityId)}</p>
        <p><bdi>{chosen.name}</bdi>{chosen.nameEn && <> · <bdi lang="en">{chosen.nameEn}</bdi></>}</p>
        {chosen.allowedActions.map(target => <HrForm key={target} t={t} id={`contract-type-${target}-${chosen.id}`} label={names[target]} submit={names[target]} disabled={disabled} fields={[reasonField(t)]}
          onSubmit={v => void run(hrCommand('POST', `contract-types/${chosen.id}/status`, { expectedVersion: chosen.version, targetState: target, reason: v.reason }))}>{target === 'Active' && <p>{t.independent}</p>}</HrForm>)}
        {chosen.stateChanges && <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={chosen.stateChanges}/></details>}
      </DefinitionPanel>}/>}
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {ws.contracts.typeWrite && <HrForm t={t} id="contract-type" label={t.addContractType} submit={t.saveDraft} disabled={disabled} language={language} fields={[
      { name: 'legalEntityId', kind: 'select', required: true, options: ws.legalEntities.map(c => [c.id, `${c.code} · ${c.name}`] as const) }, { name: 'code', required: true, max: 64, hint: t.typeCodeHint },
      { name: 'name', required: true, max: 200, hint: t.contractNameHint, en: { name: 'nameEn', max: 200 } }, { name: 'noticeDays', kind: 'number', min: 1, max: 365, hint: t.noticeHint }]}
      onSubmit={v => void run(hrCommand('POST', 'contract-types', { legalEntityId: v.legalEntityId, code: v.code, name: v.name, ...(v.nameEn ? { nameEn: v.nameEn } : {}), noticeDays: v.noticeDays === null ? null : Number(v.noticeDays) }))}/>}
  </section>
}

// ---------- What still depends on the employment ----------
const dependantHref = (x: Dependant, employment: string) => ({ DepartmentHead: `${people}/employment/${employment}`, AccountLink: `${people}/employment/${employment}`, ReportingPerson: `${people}/employment/${x.recordId}`,
   LeaveRequest: `${people}/leave/${x.recordId}`, Absence: `${people}/leave/absences/${x.recordId}`, Assignment: `/app/crew-assignments/${x.recordId}`,
  OpenCheckIn: `/app/crew-assignments/${x.recordId}`, Contract: `${base}/${x.recordId}`,
  ShiftRoster: `${people}/shifts/${x.recordId}`, ShiftAttendance: `${people}/shifts/${x.recordId}/attendance` })[x.kind]
function ImpactList({ ctx: { t, go, language }, impact, employment, zone, open }: { ctx: ContractCtx; impact: Impact; employment: string; zone: string; open: boolean }) {
  return <section aria-label={t.impact}><h3>{t.impact}</h3><p>{t.impactHint}</p>
    {open && impact.changedSinceSubmission && <p role="alert" data-state="stale">{t.impactChanged}</p>}
    {open && impact.blocked && <p role="alert" data-state="blocked">{t.impactBlocked}</p>}
    {impact.items.length === 0 ? impact.hidden === 0 && <p data-state="empty">{t.impactNone}</p> : <ul className="hr-list">{impact.items.map(x => <li key={x.kind + x.recordId} data-dependant={x.kind}>
      <Button type="button" variant="link" onClick={() => go(dependantHref(x, employment))}>{word(t, 'k_' + x.kind)}</Button> <LeaveBadge t={t} state={x.state}/>
      {x.from && <p>{showTime(language, x.from, zone, t)} – {x.to ? showTime(language, x.to, zone, t) : t.notRecorded}</p>}{x.blocks && <p>{t.blocks}</p>}</li>)}</ul>}
    {impact.hidden > 0 && <p data-state="hidden">{t.impactHidden}: {new Intl.NumberFormat(language).format(impact.hidden)}</p>}
    <AboutNote><p data-state="unrecorded">{t.notInList}</p></AboutNote></section>
}

// Shown for follow-up only: no balance is paid, closed or moved by leaving or by a transfer.
function RemainingLeave({ ctx, employmentId }: { ctx: ContractCtx; employmentId: string }) {
  const { t, ws, reload, refresh, go } = ctx
  const { data, error, loading } = useHrData(`remaining:${employmentId}:${reload}`, async signal => ws.leave.read ? await leaveApi.balances(employmentId, signal) : null)
  return <section aria-label={t.remaining}><h3>{t.remaining}</h3><AboutNote><p>{t.remainingHint}</p></AboutNote>
    {!ws.leave.read ? <p data-state="hidden">{t.hidden}</p> : !data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : data.items.length === 0 ? <p data-state="empty">{t.noLedgerTypes}</p>
      : <>{data.items.map(b => <section key={b.leaveTypeId} aria-label={b.leaveTypeName} data-balance-type={b.leaveTypeId}><h4><bdi>{b.leaveTypeCode} · {b.leaveTypeName}</bdi></h4><BalanceFacts ctx={ctx} row={b}/></section>)}
        <Button type="button" variant="link" onClick={() => go(`${people}/leave/balance/${employmentId}`)}>{t.balances}</Button></>}</section>
}

// ---------- Leaving ----------
const exitFields = (t: ContractCtx['t'], zone: string, x?: ExitPlan): Field[] => [{ name: 'endAt', kind: 'time', required: true, initial: x && wall(x.endAt, zone), iso: x?.endAt }, reasonCode(t, x?.reasonCode),
  { name: 'handoverRef', max: 64, initial: x?.handoverRef ?? '', hint: t.referenceHint }]
const exitBody = (v: Record<string, string | null>) => ({ endAt: v.endAt, reasonCode: v.reasonCode, handoverRef: v.handoverRef })

function NewExit({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run } = ctx
  const { data: e, error, loading } = useHrData(`exit-new:${id}:${reload}`, async signal => id && ws.capabilities.employmentRead ? await hrApi.employment(id, signal) : null)
  return <NewFor ctx={ctx} title={t.newExit} id={id} hint={t.exitHint} states={['Active']} path={`${base}/leaving`}>
    {!e ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <><EmploymentFacts ctx={ctx} row={e}/>
      {e.state !== 'Active' ? <p role="alert">{t.code_hr_employment_not_active}</p> : <HrForm t={t} id="exit-new" page onCancel={() => ctx.go(`${base}/leaving`)} label={t.newExit} submit={t.saveDraft} zone={companyZone(ws, e.legalEntityId)} disabled={disabled}
        fields={exitFields(t, companyZone(ws, e.legalEntityId))} onSubmit={v => void run(hrCommand('POST', 'exit-plans', { employmentId: id, ...exitBody(v) }), x => `${base}/leaving/${x}`)}/>}</>}
  </NewFor>
}

function ExitCard({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx
  const { data: x, error, loading } = useHrData(`exit:${id}:${reload}`, signal => contractApi.exit(id, signal))
  if (!x) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const zone = companyZone(ws, x.legalEntityId), at = (iso: string | null) => showTime(language, iso, zone, t)
  const step = (a: ExitPlan['allowedActions'][number], route: string, withReason: boolean, hint?: string): Step | false => x.allowedActions.includes(a) && [a, route, withReason, hint]
  return <article aria-label={t.exitPlan}>
    <BackButton onClick={() => go(`${base}/leaving`)}/>
    <EnterpriseActions align="start">
      <Button variant="outline" onClick={() => go(`${people}/employment/${x.employmentId}`)}>{t.employment}</Button></EnterpriseActions>
    <h2>{t.exitPlan} · <PersonName t={t} person={x.person}/> <LeaveBadge t={t} state={x.state}/></h2><p>{t.exitHint}</p>
    <Facts items={[[t.f_legalEntityId, companyName(ws, x.legalEntityId)], [t.f_endAt, at(x.endAt)], [t.f_reasonCode, word(t, 'r_' + x.reasonCode)], [t.f_handoverRef, x.handoverRef ? <bdi key="h">{x.handoverRef}</bdi> : t.notRecorded],
      [t.submittedAt, at(x.submittedAt)], [t.approvedAt, at(x.approvedAt)], [t.appliedAt, at(x.appliedAt)]]}/>
    <ImpactList ctx={ctx} impact={x.impact!} employment={x.employmentId} zone={zone} open={x.state !== 'Applied' && x.state !== 'Cancelled'}/><CompanyChecklist ctx={ctx} process="Exit" subjectId={id}/><RemainingLeave ctx={ctx} employmentId={x.employmentId}/>
    {x.state === 'InReview' && ws.capabilities.employmentApprove && !x.allowedActions.includes('Return') && <p data-state="separation">{t.authorsHint}</p>}
    {x.allowedActions.includes('Edit') && <HrForm key={`edit-${x.version}`} t={t} id="exit-edit" label={t.edit} submit={t.saveDraft} zone={zone} disabled={disabled} fields={exitFields(t, zone, x)}
      onSubmit={v => void run(hrCommand('PUT', `exit-plans/${id}`, { expectedVersion: x.version, ...exitBody(v) }))}/>}
    <Steps ctx={ctx} path={`exit-plans/${id}`} version={x.version} steps={[step('Submit', 'status', false, t.authorsHint), step('Approve', 'decision', false), step('Apply', 'status', false, t.impactHint), step('Return', 'decision', true),
      step('Cancel', 'decision', true), step('Withdraw', 'status', true)]}/>
    <Changes t={t} language={language} changes={movementReason(t, x.stateChanges)}/>
  </article>
}

// ---------- Transfer to another company ----------
const transferFields = (t: ContractCtx['t'], x?: Transfer): Field[] => [reasonCode(t, x?.reasonCode), { name: 'checklistRef', max: 64, initial: x?.checklistRef ?? '', hint: t.checklistHint }]

function NewTransfer({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, language } = ctx
  const { data, error, loading } = useHrData(`transfer-new:${id}:${reload}`, async signal => {
    if (!id || !ws.capabilities.employmentRead) return null
    const source = await hrApi.employment(id, signal)
    return { source, targets: (await hrApi.employments('personId', source.personId, signal)).items.filter(e => e.state === 'Draft' && e.legalEntityId !== source.legalEntityId) }
  })
  return <NewFor ctx={ctx} title={t.newTransfer} id={id} hint={t.transferHint} states={['Active']} path={`${base}/transfers`}>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <><EmploymentFacts ctx={ctx} row={data.source}/>
      {data.source.state !== 'Active' ? <p role="alert">{t.code_hr_employment_not_active}</p> : data.targets.length === 0 ? <p data-state="empty">{t.noTarget}</p>
        : <HrForm t={t} id="transfer-new" page onCancel={() => ctx.go(`${base}/transfers`)} label={t.newTransfer} submit={t.saveDraft} disabled={disabled} fields={[{ name: 'targetEmploymentId', kind: 'select', required: true,
          options: data.targets.map(e => [e.id, `${companyName(ws, e.legalEntityId)} · ${e.employeeNo} · ${showTime(language, e.startAt, companyZone(ws, e.legalEntityId), t)}`] as const) }, ...transferFields(t)]}
          onSubmit={v => void run(hrCommand('POST', 'transfers', { sourceEmploymentId: id, targetEmploymentId: v.targetEmploymentId, reasonCode: v.reasonCode, checklistRef: v.checklistRef }), x => `${base}/transfers/${x}`)}>
          <p>{t.twoPeople}</p></HrForm>}</>}
  </NewFor>
}

function TransferCard({ ctx, id }: { ctx: ContractCtx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx
  const { data: x, error, loading } = useHrData(`transfer:${id}:${reload}`, signal => contractApi.transfer(id, signal))
  if (!x) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const zone = companyZone(ws, x.targetLegalEntityId), at = (iso: string | null) => showTime(language, iso, zone, t), deciding = x.state === 'InReview' || x.state === 'PartlyApproved'
  const step = (a: Transfer['allowedActions'][number], route: string, withReason: boolean, hint?: string): Step | false => x.allowedActions.includes(a) && [a, route, withReason, hint]
  return <article aria-label={t.transfer}>
    <BackButton onClick={() => go(`${base}/transfers`)}/>
    <EnterpriseActions align="start">
      {ws.capabilities.employmentRead && <><Button variant="outline" onClick={() => go(`${people}/employment/${x.sourceEmploymentId}`)}>{t.f_sourceEmploymentId}</Button>
        <Button variant="outline" onClick={() => go(`${people}/employment/${x.targetEmploymentId}`)}>{t.f_targetEmploymentId}</Button></>}</EnterpriseActions>
    <h2>{t.transfer} · <PersonName t={t} person={x.person}/> <LeaveBadge t={t} state={x.state}/></h2><p>{t.twoPeople}</p>
    <Facts items={[[t.r_SourceSide, companyName(ws, x.sourceLegalEntityId)], [t.r_TargetSide, companyName(ws, x.targetLegalEntityId)], [t.f_boundaryAt, at(x.boundaryAt)], [t.f_reasonCode, word(t, 'r_' + x.reasonCode)],
      [t.f_checklistRef, x.checklistRef ? <bdi key="c">{x.checklistRef}</bdi> : t.notRecorded], [t.submittedAt, at(x.submittedAt)], [t.sourceApprovedAt, at(x.sourceApprovedAt)], [t.targetApprovedAt, at(x.targetApprovedAt)],
      [t.appliedAt, at(x.appliedAt)]]}/>
    <ImpactList ctx={ctx} impact={x.impact!} employment={x.sourceEmploymentId} zone={zone} open={x.state !== 'Applied' && x.state !== 'Cancelled'}/><CompanyChecklist ctx={ctx} process="Transfer" subjectId={id}/><RemainingLeave ctx={ctx} employmentId={x.sourceEmploymentId}/>
    {deciding && ws.contracts.transferApprove && !x.allowedActions.some(a => a === 'ApproveSource' || a === 'ApproveTarget') && <p data-state="separation">{t.authorsHint}</p>}
    {x.allowedActions.includes('Edit') && <HrForm key={`edit-${x.version}`} t={t} id="transfer-edit" label={t.edit} submit={t.saveDraft} disabled={disabled} fields={transferFields(t, x)}
      onSubmit={v => void run(hrCommand('PUT', `transfers/${id}`, { expectedVersion: x.version, reasonCode: v.reasonCode, checklistRef: v.checklistRef }))}/>}
    {x.state === 'Draft' && !x.checklistRef && <p data-state="missing">{t.code_hr_transfer_checklist_missing}</p>}
    <Steps ctx={ctx} path={`transfers/${id}`} version={x.version} steps={[step('Submit', 'status', false, t.authorsHint), step('ApproveSource', 'decision', false), step('ApproveTarget', 'decision', false),
      step('Apply', 'status', false, t.impactHint), step('Return', 'decision', true), step('Cancel', 'decision', true), step('Withdraw', 'status', true)]}/>
    <Changes t={t} language={language} changes={movementReason(t, x.stateChanges)}/>
  </article>
}
