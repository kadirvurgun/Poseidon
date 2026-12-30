import { Button } from '../components/ui/button'
import { hrApi, hrCommand, type Department, type Employment } from './hr-api'
import { showDay } from './hr-format'
import { movementReasons } from './hr-contract-api'
import { departmentRoles, placementApi, placementCopy, type Checklist, type Placement } from './hr-placement-api'
import { settingsPath, ruleCopy } from './HrRuleScreens'
import { LeaveBadge, type LeaveCtx } from './HrLeaveScreens'
import { Changes, HrForm, HrState, options, PersonName, showTime, useHrData, value, word, type Field } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'
import { presentTitle } from '../lib/synthetic-text'
import { AboutNote } from '../components/patterns/AboutNote'

// OPEN-HR: department, position and manager of a person, and the company's checklist (52.01, paragraph:206-211, 313-318). Used inside pages whose copy already holds the leave and contract words.
type PlaceCtx = Omit<LeaveCtx, 't'> & { t: LeaveCtx['t'] & (typeof ruleCopy)['en'] & (typeof placementCopy)['en'] }
const merge = (ctx: Ctx) => ({ ...ctx, t: { ...ruleCopy[ctx.language], ...ctx.t, ...placementCopy[ctx.language] } }) as PlaceCtx
const people = '/app/people-workspace'

// ---------- Place inside the company ----------
export function Placements({ ctx: shared, employment: e }: { ctx: Ctx; employment: Employment }) {
  const ctx = merge(shared), { t, ws, reload, refresh, disabled, run, go } = ctx, can = ws.capabilities, writes = can.employmentWrite && (e.state === 'Draft' || e.state === 'Active')
  const { data, error, loading } = useHrData(`places:${e.id}:${reload}`, async signal => {
    const [places, departments, colleagues] = await Promise.all([placementApi.list({ employmentId: e.id }, signal), writes && can.organizationRead ? hrApi.departments(e.legalEntityId, signal) : null,
      writes ? hrApi.employments('legalEntityId', e.legalEntityId, signal) : null])
    return { places, departments: departments?.items.filter(x => x.state === 'Active') ?? [], colleagues: colleagues?.items.filter(x => x.state === 'Active' && x.id !== e.id) ?? [] }
  })
  return <section aria-label={t.place}><h3>{t.place}</h3><AboutNote><p>{t.placeHint}</p></AboutNote>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      {data.places.items.length === 0 ? <p data-state="empty">{t.noPlace}</p> : <ul className="hr-list">{data.places.items.map(x => <PlaceRow key={x.id} ctx={ctx} row={x} fields={placeFields(ctx, data, x)}/>)}</ul>}
      {data.places.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {writes && (data.departments.length === 0 ? <p data-state="needs">{t.placeNeeds} {can.organizationRead && <Button type="button" variant="link" onClick={() => go(`${people}/organization/${e.legalEntityId}`)}>{t.openCompany}</Button>}</p>
        : !data.places.items.some(x => x.state === 'Draft' || x.state === 'InReview') && <HrForm t={t} id="place-new" label={t.newPlace} submit={t.saveDraft} disabled={disabled} fields={placeFields(ctx, data)}
          onSubmit={v => void run(hrCommand('POST', 'placements', { employmentId: e.id, ...placeBody(v) }))}><p>{t.placeDraftHint}</p></HrForm>)}</>}
  </section>
}
const placeFields = ({ t }: PlaceCtx, { departments, colleagues }: { departments: Department[]; colleagues: Employment[] }, x?: Placement): Field[] => [
  { name: 'departmentId', kind: 'select', required: true, initial: x?.departmentId, options: departments.map(d => [d.id, `${d.code} · ${d.name}`] as const) }, { name: 'positionTitle', required: true, max: 120, initial: x?.positionTitle },
  { name: 'departmentRole', kind: 'select', required: true, initial: x?.departmentRole ?? 'Member', options: options(t, departmentRoles), hint: t.headHint },
  { name: 'managerEmploymentId', kind: 'select', initial: x?.managerEmploymentId ?? '', options: colleagues.map(c => [c.id, [c.employeeNo, c.person?.displayName].filter(Boolean).join(' · ')] as const), hint: t.managerHint },
  { name: 'effectiveFrom', kind: 'date', required: true, initial: x?.effectiveFrom, hint: t.placeFromHint }, { name: 'sourceRef', max: 64, initial: x?.sourceRef ?? '', hint: t.referenceHint }]
const placeBody = (v: Record<string, string | null>) => ({ departmentId: v.departmentId, positionTitle: v.positionTitle, departmentRole: v.departmentRole, managerEmploymentId: v.managerEmploymentId, effectiveFrom: v.effectiveFrom, sourceRef: v.sourceRef })
const department = (t: PlaceCtx['t'], x: Placement) => x.departmentName === null ? <span data-state="hidden">{t.departmentHidden}</span> : <bdi>{x.departmentName}</bdi>

function PlaceRow({ ctx, row: x, fields }: { ctx: PlaceCtx; row: Placement; fields: Field[] }) {
  const { t, ws, disabled, run, language } = ctx
  const step = (action: Placement['allowedActions'][number], route: 'status' | 'decision') => x.allowedActions.includes(action) && <HrForm key={action} t={t} id={`place-${action}-${x.id}`} label={word(t, 'a_' + action)} submit={word(t, 'a_' + action)} disabled={disabled}
    fields={action === 'Submit' || action === 'Approve' ? [] : [{ name: 'reasonCode', kind: 'select', required: true, options: movementReasons.map(r => [r, word(t, 'r_' + r)] as const) }]}
    onSubmit={v => void run(hrCommand('POST', `placements/${x.id}/${route}`, { expectedVersion: x.version, action, reasonCode: v.reasonCode ?? null }))}/>
  return <li data-place={x.id}>{department(t, x)} · <bdi>{x.positionTitle}</bdi> · {value(t, x.departmentRole)} <LeaveBadge t={t} state={x.state}/>{x.phase && <span data-phase={x.phase}> · {word(t, 'place_' + x.phase)}</span>}
    <p>{showDay(language, x.effectiveFrom, '')} – {x.phase === 'Replaced' ? t.place_Replaced : showDay(language, x.effectiveTo, t.openEnded)}
      {' · '}{t.f_managerEmploymentId}: {x.managerEmploymentId === null ? t.notRecorded : <><bdi>{x.managerEmployeeNo}</bdi>{x.manager?.displayName && <> · <PersonName t={t} person={x.manager}/></>}</>}</p>
    {x.managerLeft && x.phase !== 'Past' && x.phase !== 'Replaced' && x.state !== 'Cancelled' && <p role="alert" data-state="manager-left">{t.managerLeft}</p>}
    {x.state === 'InReview' && ws.capabilities.employmentApprove && !x.allowedActions.includes('Return') && <p data-state="separation">{t.independent}</p>}
    {x.allowedActions.includes('Edit') && <HrForm key={`edit-${x.version}`} t={t} id={`place-edit-${x.id}`} label={t.edit} submit={t.saveDraft} disabled={disabled} fields={fields}
      onSubmit={v => void run(hrCommand('PUT', `placements/${x.id}`, { expectedVersion: x.version, ...placeBody(v) }))}/>}
    {step('Submit', 'status')}{step('Approve', 'decision')}{step('Return', 'decision')}{step('Cancel', 'decision')}{step('Withdraw', 'status')}
    {(x.phase === 'Upcoming' || x.phase === 'Current') && <CompanyChecklist ctx={ctx} process="Placement" subjectId={x.id}/>}
    <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={x.stateChanges?.map(c => ({ ...c, reason: (t as Record<string, string>)['r_' + c.reason] ?? c.reason })) ?? null}/></details></li>
}

// The people of a company by department, on the company page.
export function CompanyStaff({ ctx: shared, company }: { ctx: Ctx; company: string }) {
  const { t, reload, refresh, go, ws } = merge(shared)
  const { data, error, loading } = useHrData(`staff:${company}:${reload}`, async signal => ws.capabilities.employmentRead ? await placementApi.list({ legalEntityId: company, state: 'Approved' }, signal) : null)
  const rows = data?.items.filter(x => x.phase === 'Current') ?? [], units = [...new Set(rows.map(x => x.departmentId))]
  return <section aria-label={t.staff}><h3>{t.staff}</h3><p>{t.staffHint}</p>
    {!ws.capabilities.employmentRead ? <p data-state="hidden">{t.hidden}</p> : !data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : rows.length === 0 ? <p data-state="empty">{t.noPlace}</p>
      : units.map(unit => { const staff = rows.filter(x => x.departmentId === unit).sort((a, b) => Number(b.departmentRole === 'Head') - Number(a.departmentRole === 'Head'))
        return <section key={unit} data-unit={unit}><h4>{department(t, staff[0])}</h4><ul className="hr-list">{staff.map(x => <li key={x.id}>
          <Button type="button" variant="link" onClick={() => go(`${people}/employment/${x.employmentId}`)}><PersonName t={t} person={x.person}/> · <bdi>{x.employeeNo}</bdi></Button> <bdi>{x.positionTitle}</bdi>{x.departmentRole === 'Head' && <> · {t.v_Head}</>}
          {x.managerLeft && <p data-state="manager-left">{t.managerLeft}</p>}</li>)}</ul></section> })}
    {data?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
  </section>
}

// ---------- Company checklist ----------
// An end and a transfer wait for the required items; a new place only follows them up.
export function CompanyChecklist({ ctx: shared, process, subjectId }: { ctx: Ctx; process: Checklist['process']; subjectId: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = merge(shared)
  const { data, error, loading } = useHrData(`checklist:${process}:${subjectId}:${reload}`, signal => placementApi.checklist(process, subjectId, signal))
  const list = data?.checklist
  return <section aria-label={t.checklist} data-checklist={process}><h4>{t.checklist}</h4>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : !data.rule ? <div data-state="unconfigured"><p>{t.checklistNone}</p>
      {ws.rules.read ? <Button type="button" variant="link" onClick={() => go(settingsPath)}>{t.openChecklistSetting}</Button> : <p>{t.askChecklistSetting}</p>}</div> : <>
      <p><bdi>{data.rule.code} · {presentTitle(data.rule.name)}</bdi> · {t.ruleVersion} {new Intl.NumberFormat(language).format(data.rule.revisionNo)}</p>
      {process !== 'Placement' && !list?.settled && <p>{t.checklistRequired}</p>}
      {!list ? data.allowedActions.includes('Start') && <HrForm t={t} id={`checklist-${subjectId}`} label={t.startChecklist} submit={t.startChecklist} disabled={disabled} fields={[]}
        onSubmit={() => void run(hrCommand('POST', 'checklists', { process, subjectId }))}><p>{t.startChecklistHint}</p></HrForm> : <>
        <p role="status" data-state={list.settled ? 'settled' : 'open'}>{list.settled ? t.checklistSettled : t.checklistOpen}</p>
        <ol className="hr-list">{list.steps.map(s => <li key={s.number} data-step={s.number} data-step-state={s.state}><bdi>{s.title}</bdi> · {word(t, 'cat_' + s.category)} · {word(t, 'required_' + s.required)} · {word(t, 'item_' + s.state)}
          {s.at && <p>{showTime(language, s.at, null, t)}{s.reference && <> · <bdi>{s.reference}</bdi></>}</p>}
          {s.allowedActions.map(action => <HrForm key={`${action}-${list.version}`} t={t} id={`item-${action}-${s.number}-${list.id}`} label={word(t, 'do_' + action)} submit={word(t, 'do_' + action)} disabled={disabled}
            fields={action === 'Complete' ? [{ name: 'reference', max: 64, hint: t.referenceHint }] : []}
            onSubmit={v => void run(hrCommand('POST', `checklists/${list.id}/steps`, { expectedVersion: list.version, number: s.number, action, reference: v.reference ?? null }))}/>)}</li>)}</ol></>}</>}
  </section>
}
