import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { EnterpriseField, RefreshButton } from './EnterprisePatterns'
import { useFormRules } from './form-rules'
import { AboutNote, patternText, RecordFormSection } from '../components/patterns'
import { releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { formatDay } from '../lib/datetime'
import { localizedCopy } from '../i18n/messages'
import { session as readSession } from './api'
import { fill } from './AnalyticsShell'
import { checkAnswers, type RuleRef } from './company-rule-api'
import { answerBody, openAnswers, draftOf, ruleCopyOf, RuleAnswerList, RuleAnswers, RuleLine, type AnswerDraft } from './CompanyRuleParts'
import { bases, bulkPurposes, cargoApi, cargoCommand, causes, choices, controlKinds, forms, identifierKinds, packingGroups, purposes, qualities, responsePurposes, temperatureKinds, temperatureUnits,
  type CargoCase, type CargoList, type CargoView, type Details, type Logistics, type Observation, type Option, type Review } from './cargo-records-api'
import { Confirm, Missing, planningCopy, RecordState, say, showInstant, type Ctx } from './crew-planning-shared'
import { Facts, HrFieldErrors, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, wall, type Field } from './hr-shared'
import { useOnline } from './UatWorkspace'
import { RecordHead } from './OperationRecordView'
import type { RecordNav } from './operation-record-route'
import './hr.css'

// SCREENS-CARGO (62.03; 61.02 §17): the records behind the four cargo screens. Every value is what a person read on a paper or saw on
// board. Nothing here compares a value with a limit or gives emergency advice. A ready file meets the cargo rule set of the company; it releases nothing.
const cargo = localizedCopy('CargoRecords_tsx_copy'), cyber = localizedCopy('CyberRecords_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), voyage = localizedCopy('VoyageRecords_tsx_copy'),
  towage = localizedCopy('Towage_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), screens = localizedCopy('TechnicalScreens_tsx_copy'), survey = localizedCopy('SurveyWorkspace_tsx_copy'), audit = localizedCopy('AuditReadyWorkspace_tsx_copy'),
  ledger = localizedCopy('ShipOperationsLedgerPanel_tsx_copy'), safetyScreens = localizedCopy('SafetyScreens_tsx_copy'), permit = localizedCopy('HighRiskWork_tsx_copy'), analytics = localizedCopy('Analytics_tsx_copy'), regulatory = localizedCopy('RegulatoryReview_tsx_copy')

const copyOf = (language: Locale) => {
  const c = cargo[language], p = planningCopy(language), y = cyber[language], s = safety[language], g = towage[language]
  return { ...p, ...c,
    // One word per meaning: names and states keep the label of the screen that owns them.
    nothing: y.nothing, reasonMin: y.reasonMin, codeHint: y.codeHint, writtenByYou: y.writtenByYou, stillMissing: voyage[language].missing, remove: g.remove, f_responsibleRole: screens[language].responsible, f_observedAt: y.f_observedAt,
    f_remarks: ledger[language].remarks, f_voyageId: safetyScreens[language].f_VOYAGE, f_reference: p.reference, f_issuer: survey[language].issuer, f_validUntil: audit[language].validUntil, f_unit: g.unit, f_measureUnit: g.unit, f_value: technical[language].value,
    f_position: g.position, f_type: p.f_kind, f_basis: p.f_kind, f_purpose: p.f_kind, f_identifier: p.f_value, f_outcome: p.outcome, f_result: technical[language].result, f_code: p.f_code, f_description: g.description, f_documentId: p.v_Document, f_issuedOn: analytics[language].col_issueDate,
    st_CLOSED: s.s_CLOSED, st_RETRACTED: s.s_WITHDRAWN, a_CORRECT: voyage[language].a_CORRECT, code_duplicate_code: p.code_already_used,
    code_control_rule_unavailable: c.noPositive, code_cargo_mandate_required: c.notNamed, code_cargo_form_not_covered: c.why_CARGO_FORM_NOT_COVERED, code_rule_changed: ruleCopyOf(language).ruleChanged, code_rule_not_approved: c.why_CARGO_RULE_SET_MISSING,
    val_UNKNOWN: p.unknown, val_OTHER: p.v_Other, val_YES: p.yes, val_NO: p.no, val_I: 'I', val_II: 'II', val_III: 'III', val_CELSIUS: '°C', val_KELVIN: 'K', val_ISO6346: 'ISO 6346', val_DECLARED: dashboard[language].row_DECLARED,
    val_MISSING: p.notRecorded, val_INCONCLUSIVE: s.o_INCONCLUSIVE, val_NOT_READY: permit[language].st_NOT_READY, val_DISPUTED: g.ack_DISPUTED, val_OTHER_SOURCE: c.d_OTHER_SOURCE, val_REJECTED: p.st_REJECTED, val_FAIL: p.check_FAIL, k_EQUIPMENT: s.fc_EQUIPMENT, k_COMPATIBILITY: c.d_COMPATIBILITY,
    o_UNKNOWN: p.unknown, o_ATTENTION: p.state_ATTENTION, o_REVIEW: p.state_REVIEW_REQUIRED, o_PASS: c.o_CORRECT, o_FAIL: c.o_INCORRECT, o_NOT_APPLICABLE: p.g_NOT_APPLICABLE, val_NOT_APPLICABLE: p.g_NOT_APPLICABLE, val_PASS: p.check_PASS, val_VERIFIED: regulatory[language].verdict_CONFIRMED, val_READY: permit[language].st_READY }
}
type Copy = ReturnType<typeof copyOf>
// The open file stays open when a step reloads the list.
type View = Ctx & { v: Copy; open: string | null; setOpen: (id: string | null) => void }
// Words of the same records in the lists of the command screens.
export const cargoWord = (language: Locale, key: string): string | undefined => (copyOf(language) as Record<string, string>)[key]
// The list of the owning screen is replaced by the panel, so one record is never shown twice on one page. A file of unknown form is
// listed on the packaged and on the bulk screen; its form cannot be assumed.
const own: Record<string, { section: string; forms: readonly string[] | null; initial: string }> = { 'cargo-applicability': { section: 'cargo_cases', forms: null, initial: 'UNKNOWN' },
  'imdg-control': { section: 'cargo_packaged', forms: ['PACKAGED', 'UNKNOWN'], initial: 'PACKAGED' }, 'bulk-cargo-readiness': { section: 'cargo_bulk', forms: ['SOLID_BULK', 'UNKNOWN'], initial: 'SOLID_BULK' },
  'dangerous-goods-response': { section: 'cargo_response', forms: null, initial: 'UNKNOWN' } }
export const cargoSection = (screen: string): string | undefined => Object.hasOwn(own, screen) ? own[screen].section : undefined

// UX-OPS-GRID: with nav the panel shows one cargo file or the form of a new one; the list is the grid of the page. Without nav it is the read-only emergency page.
export function CargoRecordsPanel({ screen, vessel, language, onNavigate, nav }: { screen: string; vessel: string; language: Locale; onNavigate: (href: string) => void; nav?: RecordNav }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline()
  const [open, setOpen] = useState<string | null>(null), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  // A step belongs to the account the records were read with; another account on the same browser is refused.
  const head = useHrData(`session:${reload}`, readSession), user = head.data
  const at = useRef(nav)
  useEffect(() => { at.current = nav })
  // After a save, a new file and a closed form go to the record view; the steps of the view stay on it.
  const saved = useCallback((id: string) => { refresh(); const n = at.current; releaseLeaveGuards(); if (n?.record === 'new') n.go(n.href(id)); else if (n && n.mode !== 'view') n.go(n.href(n.record)) }, [refresh])
  const cmd = useHrCommand(user, offline, saved), title = (dashboard[language] as Record<string, string>)[`sec_${own[screen].section}`]
  const ctx: View = { t: v, v, open, setOpen, language, vessel, window: null, reload, refresh, disabled: cmd.busy || offline || user === null || cmd.notice === 'uncertain', run: cmd.run, go: onNavigate }
  return <div className="hr-workspace record-plain" data-testid="cargo-records">
    <HrNotice focus t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    {/* UAT QA-023 (30.12.2026): the fields the server refused on the last save are marked on the form that sent them. */}
    <HrFieldErrors.Provider value={cmd.errors}><section className="technical-panel" aria-label={title} data-own={own[screen].section}>{nav ? <FileRecord ctx={ctx} screen={screen} nav={nav}/> : <><h2>{title}</h2>
      <p><RefreshButton size="sm" onClick={refresh} label={v.refresh}/></p><Response ctx={ctx}/></>}</section></HrFieldErrors.Provider>
  </div>
}

const note = (value: string | null, v: Copy) => value === null ? v.notRecorded : <bdi className="voyage-text">{value}</bdi>
const word = (v: Copy, value: string) => say(v, 'val_' + value, value)
const choose = (v: Copy, values: readonly string[], prefix = 'val_') => values.map(x => [x, say(v, prefix + x, x)] as const)
const pick = (v: Copy, name: string, list: readonly string[], initial: string | null | undefined, prefix = 'val_'): Field =>
  ({ name, kind: 'select', required: true, options: choose(v, list, prefix), initial: initial ?? (list[0] === 'UNKNOWN' ? 'UNKNOWN' : '') })
const reason = (v: Copy): Field => ({ ...reasonField(v), kind: 'area', max: 2000, hint: v.reasonMin })
const paperName = (v: Copy, purpose: string) => say(v, 'd_' + purpose)
const Codes = ({ v, label, codes }: { v: Copy; label: string; codes: string[] }) => <div data-state="blocked" className="mb-5"><p>{label}</p><ul>{codes.map(c => <li key={c} data-code={c}>{say(v, 'why_' + c)}</li>)}</ul></div>

function Rows({ ctx, items, detail }: { ctx: View; items: CargoCase[]; detail: (x: CargoCase) => ReactNode }) {
  const { v, open, setOpen } = ctx
  return items.length === 0 ? <p role="status" data-state="empty">{v.nothing}</p> : <ul className="hr-list">{items.map(x => <li key={x.id} data-record={x.id}>
    <Button type="button" variant="link" aria-expanded={open === x.id} onClick={() => setOpen(open === x.id ? null : x.id)}><bdi>{x.content.code} · {x.content.cargoName}</bdi></Button> <RecordState t={v} state={x.state}/>{' '}
    <Badge tone={x.result === 'NOT_READY' ? 'danger' : x.result === 'READY' ? 'info' : 'warning'} data-result={x.result}>{word(v, x.result)}</Badge>{open === x.id && detail(x)}</li>)}</ul>
}
function FileRecord({ ctx, screen, nav }: { ctx: View; screen: string; nav: RecordNav }) {
  const { v, vessel, reload, language } = ctx, fresh = nav.record === 'new'
  // The rule set, the rights and the link choices belong to the list read; the file itself, also a closed old one, to the record read.
  const read = useHrData(`${vessel}:${nav.record}:${reload}`, signal => Promise.all([cargoApi.list(vessel, signal), fresh ? null : cargoApi.case(vessel, nav.record, signal)])), [list, view] = read.data ?? []
  const back = <RecordHead language={language} nav={nav} title={fresh ? v.newFile : ''}/>
  if (!list) return <>{back}<HrState t={v} loading={read.loading} error={read.error} retry={ctx.refresh}/></>
  const rules = <><p className="technical-note">{v.fileNote}</p><RuleLine rule={list.rule} kind="CARGO_RULE_SET" language={language} go={ctx.go}/>
    {list.requiredPapers.length > 0 && <p className="technical-note">{ruleCopyOf(language).requiredPapers}: {list.requiredPapers.map(p => paperName(v, p)).join(', ')}</p>}<Codes v={v} label={v.notConfirmable} codes={list.missingSources}/></>
  if (!view) return <>{back}{rules}{list.rights.write ? <FileForm ctx={ctx} nav={nav} list={list} form={own[screen].initial}/> : <p role="alert">{v.forbidden}</p>}</>
  return <File key={view.case.revision} ctx={ctx} view={view} list={list} nav={nav} rules={rules}/>
}

// The values of one version. A part the reader may not see says so; it never looks empty.
function Values({ ctx, details: d, logistics: l, voyages }: { ctx: View; details: Details | null; logistics: Logistics | null; voyages: Option[] }) {
  const { v, language } = ctx, many = (rows: ReactNode[]) => rows.length === 0 ? v.notRecorded : <ul>{rows.map((r, i) => <li key={i}>{r}</li>)}</ul>
  const join = (...parts: (string | null)[]) => parts.filter(Boolean).join(' · ')
  return <>
    {d === null ? <p className="technical-note" data-withheld="details">{v.detailsWithheld}</p> : <Facts page items={[[v.f_unNumber, note(d.unNumber, v)], [v.f_properShippingName, note(d.properShippingName, v)], [v.f_classCode, note(d.classCode, v)],
      [v.f_subsidiaryRisks, note(d.subsidiaryRisks.join(', ') || null, v)], [v.f_packingGroup, word(v, d.packingGroup)], [v.f_marinePollutant, word(v, d.marinePollutant)], [v.f_hazardCategory, note(d.hazardCategory, v)], [v.f_pollutionCategory, note(d.pollutionCategory, v)],
      [v.f_bulkSchedule, note(d.bulkSchedule, v)], [v.f_grainProfile, note(d.grainProfile, v)], [v.f_temperatures, many(d.temperatures.map(t => `${word(v, t.kind)}: ${t.value === null ? v.notRecorded : `${t.value} ${word(v, t.unit)} (${word(v, t.quality)})`}`))],
      [v.f_amounts, many(d.amounts.map(a => `${word(v, a.basis)}: ${a.value === null ? v.notRecorded : `${a.value} ${a.unit}`}`))], [v.f_packages, many(d.packages.map(p => `${p.type}: ${p.count ?? v.notRecorded}`))],
      [v.f_responsibleRole, note(d.responsibleRole, v)], [v.f_remarks, note(d.remarks, v), 'full'], [v.f_documents, many(d.documents.map(p => <span data-purpose={p.purpose}>{paperName(v, p.purpose)}: <bdi>{join(p.reference, p.edition, p.issuer, p.lot, p.method)}</bdi>
        {p.issuedOn && ` · ${v.f_issuedOn} ${formatDay(p.issuedOn, { locale: language })}`}{p.validUntil && ` · ${v.f_validUntil} ${formatDay(p.validUntil, { locale: language })}`}{p.noExpiry && ` · ${v.f_noExpiry}`}{p.sampledAt && ` · ${v.f_sampledAt} ${showInstant(language, p.sampledAt, v)}`}{p.measure !== null && ` · ${v.f_measure} ${p.measure} ${p.measureUnit}`}</span>))]]}/>}
    {l === null ? <p className="technical-note" data-withheld="logistics">{v.logisticsWithheld}</p> : <Facts page items={[[v.f_voyageId, note(l.voyageId && (voyages.find(x => x.id === l.voyageId)?.label ?? l.voyageId.slice(0, 8)), v)], [v.f_reportedStowage, note(l.reportedStowage, v)],
      [v.f_units, many(l.units.map(u => `${join(u.identifier, u.seal && `${v.f_seal} ${u.seal}`, u.position)} (${word(v, u.identifierKind)})`))]]}/>}
  </>
}
function Summary({ ctx, item: x }: { ctx: View; item: CargoCase }) {
  const { v, language } = ctx, c = x.content
  return <><Facts page items={[[v.f_form, word(v, c.form)], [v.f_declaredBy, note(c.declaredBy, v)], [v.f_declaredAt, showInstant(language, c.declaredAt, v)], [v.f_submittedVersion, x.versionNo === 0 ? v.none : x.versionNo],
      [v.f_classificationReview, x.classification === null ? v.notReviewed : word(v, x.classification)], [v.f_applicability, word(v, x.applicability)], ...(x.validUntil ? [[v.resultValidUntil, showInstant(language, x.validUntil, v)] as [string, ReactNode]] : []), ...(x.retractionCause ? [[v.f_cause, word(v, x.retractionCause)] as [string, ReactNode]] : [])]}/>
    {x.result === 'READY' ? <p role="status" data-state="ready">{v.readyNote}</p> : <Codes v={v} label={`${v.f_result}: ${word(v, x.result)}`} codes={x.reasons}/>}</>
}

function File({ ctx, view, list, nav, rules }: { ctx: View; view: CargoView; list: CargoList; nav: RecordNav; rules: ReactNode }) {
  const { v, vessel } = ctx, x = view.case, r = list.rights, canEdit = r.write && x.state === 'DRAFT' && x.canEdit, canRetract = r.submit && (x.state === 'DRAFT' || x.state === 'SUBMITTED')
  const act = (action: string, why: string | null, cause: string | null = null) =>
    void ctx.run(cargoCommand(vessel, `/${x.id}/${action === 'ACCEPT_RETRACTION' || action === 'REJECT_RETRACTION' ? 'retraction-review' : 'state'}`, { expectedVersion: x.version, action, cause, reason: why }))
  const step = (action: string, open?: boolean) => <HrForm key={action} open={open} t={v} id={`${action}-${x.id}`} label={say(v, 'a_' + action)} submit={say(v, 'a_' + action)} disabled={ctx.disabled}
    fields={[...(action === 'REQUEST_RETRACTION' ? [pick(v, 'cause', causes, null)] : []), reason(v)]} onSubmit={s => act(action, s.reason, s.cause ?? null)}/>
  const papers = x.missingFields.filter(f => f.startsWith('DOCUMENT_'))
  const head = <RecordHead language={ctx.language} nav={nav} title={<bdi>{x.content.code} · {x.content.cargoName}</bdi>} badges={<><RecordState t={v} state={x.state}/><Badge tone={x.result === 'NOT_READY' ? 'danger' : x.result === 'READY' ? 'info' : 'warning'} data-result={x.result}>{word(v, x.result)}</Badge></>}
    edit={canEdit && nav.mode !== 'edit' ? () => nav.go(nav.href(x.id, 'edit')) : null} remove={canRetract && nav.mode !== 'remove' ? { label: say(v, 'a_REQUEST_RETRACTION'), run: () => nav.go(nav.href(x.id, 'remove')) } : null}/>
  if (nav.mode === 'edit' && canEdit) return <>{head}<FileForm ctx={ctx} nav={nav} list={list} item={x} form={x.content.form}/></>
  return <div data-record={x.id}>{head}{nav.mode === 'remove' && canRetract && step('REQUEST_RETRACTION', true)}{rules}
    <Summary ctx={ctx} item={x}/><Missing t={v} fields={x.missingFields.filter(f => !papers.includes(f))} label={v.stillMissing}/>
    {papers.length > 0 && <div data-state="missing-papers"><p>{v.papersMissing}</p><ul>{papers.map(f => <li key={f} data-field={f}>{paperName(v, f.slice(9))}</li>)}</ul></div>}
    <Values ctx={ctx} details={x.content.details} logistics={x.content.logistics} voyages={list.voyages}/>{x.linksWithheld && <p className="technical-note">{v.linksWithheld}</p>}
    {r.write && x.state === 'DRAFT' && !x.canEdit && <p className="technical-note" data-state="not-editable">{v.cannotEdit}</p>}
    {r.submit && <>{x.state === 'DRAFT' && <Confirm t={v} label={v.a_SUBMIT} disabled={ctx.disabled} strong={false} onConfirm={() => act('SUBMIT', null)}/>}{x.state === 'SUBMITTED' && ['CORRECT', 'CLOSE'].map(a => step(a))}{x.state === 'CLOSED' && step('REOPEN')}</>}
    {x.state === 'RETRACTION_REQUESTED' && r.verifyRetraction && (x.authoredByYou ? <p className="technical-note">{v.writtenByYou}</p> : ['ACCEPT_RETRACTION', 'REJECT_RETRACTION'].map(a => step(a)))}
    <Checks ctx={ctx} item={x} view={view} list={list}/><Steps ctx={ctx} view={view} voyages={list.voyages}/>
  </div>
}

function ReviewForm({ ctx, id, label, results, path, version }: { ctx: View; id: string; label: string; results: string[]; path: string; version: number }) {
  const { v, vessel } = ctx
  return <HrForm t={v} id={id} label={label} submit={label} disabled={ctx.disabled} fields={[pick(v, 'result', results, null), reason(v)]} onSubmit={s => void ctx.run(cargoCommand(vessel, path, { expectedVersion: version, result: s.result, reason: s.reason, ruleId: null, answers: null }))}/>
}
// A positive decision answers the questions of the cargo rule set for this point. The server checks the answers, the person and the version again.
function AcceptForm({ ctx, id, label, rule, area, result, path, version }: { ctx: View; id: string; label: string; rule: RuleRef; area: string; result: string; path: string; version: number }) {
  const { v, vessel, language } = ctx, items = rule.items.filter(i => i.area === area), [draft, setDraft] = useState<AnswerDraft>(() => draftOf()), check = useFormRules(openAnswers(id, items, draft, language), language)
  return <HrForm t={v} id={id} label={label} submit={label} disabled={ctx.disabled} fields={[reason(v)]}
    onSubmit={s => { if (check.pass()) void ctx.run(cargoCommand(vessel, path, { expectedVersion: version, result, reason: s.reason, ruleId: rule.id, answers: answerBody(items, draft) })) }}>{check.summary}
    <RuleAnswers check={check} id={id} items={items} options={checkAnswers} draft={draft} onChange={setDraft} language={language} disabled={ctx.disabled}/></HrForm>
}
const Reviewed = ({ ctx, review: r }: { ctx: View; review: Review }) => <div data-review={r.result}>{word(ctx.v, r.result)} · {showInstant(ctx.language, r.savedAt, ctx.v)} · {r.actorIsYou ? ctx.v.you : ctx.v.otherPerson}<br/><bdi>{r.reason}</bdi>
  {r.rule && r.answers && <><RuleLine rule={r.rule} kind="CARGO_RULE_SET" language={ctx.language} go={ctx.go}/><RuleAnswerList items={r.rule.items} answers={r.answers} language={ctx.language}/></>}</div>
function ObservationForm({ ctx, item, kind, list, earlier }: { ctx: View; item: CargoCase; kind: typeof controlKinds[number]; list: CargoList; earlier?: Observation }) {
  const { v, vessel } = ctx, [id] = useState(() => crypto.randomUUID())
  return <HrForm t={v} id={`observe-${earlier?.id ?? kind}-${item.id}`} label={earlier ? v.correctObservation : `${v.a_OBSERVE}: ${say(v, 'k_' + kind)}`} submit={v.save} zone="UTC" disabled={ctx.disabled}
    fields={[pick(v, 'outcome', list.outcomes.find(o => o.kind === kind)!.outcomes, earlier?.outcome, 'o_'), { name: 'observedAt', kind: 'time', required: true, initial: wall(earlier?.observedAt ?? null, 'UTC'), iso: earlier?.observedAt },
      { name: 'description', kind: 'area', required: true, max: 2000, initial: earlier?.description, hint: v.reasonMin }]}
    onSubmit={s => void ctx.run(cargoCommand(vessel, `/${item.id}/observations`, { id, expectedVersion: item.version, kind, outcome: s.outcome, description: s.description, observedAt: s.observedAt, supersedes: earlier?.id ?? null }))}/>
}
const good = (outcome: string) => ['PASS', 'CORRECT', 'NOT_APPLICABLE'].includes(outcome)
// Observations and reviews belong to one submitted version. Who wrote, submitted or observed for the file cannot review it.
function Checks({ ctx, item: x, view, list }: { ctx: View; item: CargoCase; view: CargoView; list: CargoList }) {
  const { v, language } = ctx, r = view.rights, submitted = x.state === 'SUBMITTED', rule = list.rule, positive = rule !== null && rule.acceptableAreas.includes(x.content.form)
  const outdated = x.classification === 'VERIFIED' && x.reasons.some(c => c === 'CARGO_RULE_CHANGED' || c === 'RESULT_EXPIRED')
  if (view.observations === null || view.classificationReviews === null) return <p className="technical-note" data-withheld="checks">{v.checksWithheld}</p>
  return <>
    <section aria-label={v.f_classificationReview}><h3>{v.f_classificationReview}</h3>
      {view.classificationReviews.length === 0 ? <p data-state="empty">{v.notReviewed}</p> : <ul className="hr-list">{view.classificationReviews.map((c, n) => <li key={n}>{v.f_submittedVersion} {c.versionNo}: <Reviewed ctx={ctx} review={c}/></li>)}</ul>}
      {submitted && (x.classification === null || x.classification === 'VERIFIED') && r.verifyClassification && (x.authoredByYou ? <p className="technical-note">{v.writtenByYou}</p> : <>
        <ReviewForm ctx={ctx} id={'class-' + x.id} label={v.a_REVIEW_CLASSIFICATION} results={x.classification === null ? ['INCONCLUSIVE', 'REJECTED'] : ['REJECTED']} path={`/${x.id}/classification-review`} version={x.version}/>
        {(x.classification === null || outdated) && (positive && r.confirmClassification ? <AcceptForm ctx={ctx} id={'confirm-' + x.id} label={v.a_CONFIRM} rule={rule} area="CLASSIFICATION" result="VERIFIED" path={`/${x.id}/classification-review`} version={x.version}/>
          : <p className="technical-note" data-state="no-positive">{rule === null ? v.noPositive : !positive ? v.why_CARGO_FORM_NOT_COVERED : v.notNamed}</p>)}</>)}</section>
    <section aria-label={v.observations}><h3>{v.observations}</h3>{/* UAT-QA-031: what an observation is (not a passed check) is a standing explanation. */}<AboutNote language={language}>{v.observationNote}</AboutNote>
      {view.observations.length === 0 ? <p data-state="empty">{v.nothing}</p> : <ul className="hr-list">{view.observations.map(o => {
        const current = submitted && o.versionNo === x.versionNo && o.correctedBy === null, accepted = o.review !== null && good(o.review.result)
        return <li key={o.id} data-observation={o.id}><strong>{say(v, 'k_' + o.kind)}</strong> · {say(v, 'o_' + o.outcome)} · {showInstant(language, o.observedAt, v)} · {o.actorIsYou ? v.you : v.otherPerson}<br/><bdi>{o.description}</bdi>
          {o.versionNo !== x.versionNo && <p className="technical-note">{fill(v.olderVersion, { n: o.versionNo })}</p>}{o.correctedBy !== null && <p className="technical-note">{v.corrected}</p>}
          <div>{v.a_REVIEW_OBSERVATION}: {o.review === null ? v.notReviewed : <Reviewed ctx={ctx} review={o.review}/>}</div>{o.earlierReviews.map((e, n) => <div key={n} data-earlier>{v.earlierDecision}: <Reviewed ctx={ctx} review={e}/></div>)}
          {current && (o.review === null || accepted) && r.reviewObservation && (x.authoredByYou ? <p className="technical-note">{v.writtenByYou}</p> : x.observedByYou ? <p className="technical-note">{v.observedByYou}</p>
            : accepted ? <ReviewForm ctx={ctx} id={'back-' + o.id} label={v.a_TAKE_BACK} results={['UNKNOWN', 'FAIL']} path={`/${x.id}/observations/${o.id}/review`} version={x.version}/>
            : <><ReviewForm ctx={ctx} id={'check-' + o.id} label={v.a_REVIEW_OBSERVATION} results={['UNKNOWN', 'FAIL']} path={`/${x.id}/observations/${o.id}/review`} version={x.version}/>
              {good(o.outcome) && (positive && (o.outcome === 'NOT_APPLICABLE' ? r.acceptNotApplicable : r.acceptPass) ? <AcceptForm ctx={ctx} id={'accept-' + o.id} label={o.outcome === 'NOT_APPLICABLE' ? v.a_ACCEPT_NA : v.a_ACCEPT_PASS} rule={rule} area={o.kind}
                result={o.outcome === 'NOT_APPLICABLE' ? 'NOT_APPLICABLE' : 'PASS'} path={`/${x.id}/observations/${o.id}/review`} version={x.version}/> : <p className="technical-note" data-state="no-positive">{rule === null ? v.noPositive : !positive ? v.why_CARGO_FORM_NOT_COVERED : v.notNamed}</p>)}</>)}
          {current && r.observe && <ObservationForm ctx={ctx} item={x} kind={o.kind} list={list} earlier={o}/>}</li> })}</ul>}
      {submitted && r.observe && controlKinds.map(kind => <ObservationForm key={kind} ctx={ctx} item={x} kind={kind} list={list}/>)}</section>
  </>
}
function Steps({ ctx, view, voyages }: { ctx: View; view: CargoView; voyages: Option[] }) {
  const { v, language } = ctx
  return <section aria-label={v.stateHistory}><h3>{v.stateHistory}</h3><ol className="hr-list">{view.history.map(h => <li key={h.revision} data-revision={h.revision}>
    {h.revision} · {say(v, 'a_' + h.action)} <RecordState t={v} state={h.state}/> · {showInstant(language, h.savedAt, v)} · {h.actorIsYou ? v.you : v.otherPerson}{h.cause && ` · ${word(v, h.cause)}`}{h.reason && <><br/><bdi>{h.reason}</bdi></>}
    {h.content && <details><summary><bdi>{h.content.code} · {h.content.cargoName}</bdi></summary><Facts items={[[v.f_form, word(v, h.content.form)], [v.f_declaredBy, note(h.content.declaredBy, v)], [v.f_declaredAt, showInstant(language, h.content.declaredAt, v)]]}/>
      <Values ctx={ctx} details={h.content.details} logistics={h.content.logistics} voyages={voyages}/></details>}</li>)}</ol>{view.historyTruncated && <p className="technical-note">{v.truncated}</p>}</section>
}

// A list of short rows inside the form. Every cell is sent as it is written; an empty cell stays unknown.
type Choices = readonly (readonly [string, string])[]
type Line = Record<string, string>
type Cell = { name: string; options?: (row: Line) => Choices; type?: 'date' | 'datetime-local' | 'number'; max?: number; required?: boolean; hidden?: (row: Line) => boolean }
function Lines({ v, id, label, cells, rows, limit, blank, checked, onChange }: { v: Copy; checked: boolean; id: string; label: string; cells: Cell[]; rows: Line[]; limit: number; blank: Line; onChange: (rows: Line[]) => void }) {
  return <RecordFormSection columns="rows" fieldset title={label}>{rows.map((row, i) => <div key={i} className="form-row" data-lines={id} role="group" aria-label={`${label} ${i + 1}`}>
    <div className="form-row__head"><h4 className="form-row__title">{label} {i + 1}</h4><Button type="button" variant="outline" size="sm" aria-label={`${v.remove}: ${label} ${i + 1}`} onClick={() => onChange(rows.filter((_, n) => n !== i))}>{v.remove}</Button></div>
    <div className="form-grid">{cells.filter(c => !c.hidden?.(row)).map(c => { const set = (value: string) => onChange(rows.map((x, n) => n === i ? { ...x, [c.name]: value } : x)), cell = `${id}-${i}-${c.name}`, bad = checked && c.required === true && !row[c.name].trim()
      return <EnterpriseField key={c.name} htmlFor={cell} size={c.type || c.max !== undefined && c.max <= 32 ? 'short' : 'medium'} required={c.required} label={<>{say(v, 'f_' + c.name)}{c.type === 'datetime-local' && ' (UTC)'}</>}>{c.options ? <select id={cell} value={row[c.name]} onChange={e => set(e.target.value)}>{c.options(row).map(([k, text]) => <option key={k} value={k}>{text}</option>)}</select>
        : <input id={cell} required={c.required} aria-invalid={bad} aria-describedby={bad ? cell + '-hint' : undefined} autoComplete="off" type={c.type ?? 'text'} min={c.type === 'number' ? 0 : undefined} maxLength={c.type ? undefined : c.max ?? 80} value={row[c.name]} onChange={e => set(e.target.value)}/>}{bad && <small id={cell + '-hint'} data-invalid>{v.required}</small>}</EnterpriseField> })}</div></div>)}
    {rows.length < limit && <Button type="button" variant="outline" size="sm" aria-label={`${v.addRow}: ${label}`} onClick={() => onChange([...rows, { ...blank }])}>{v.addRow}</Button>}</RecordFormSection>
}
const line = (row: Record<string, string | number | boolean | null>): Line => Object.fromEntries(Object.entries(row).map(([k, x]) => [k, x === null ? '' : String(x)]))
const orNull = (value: string) => value.trim() || null
const isBulk = (purpose: string) => (bulkPurposes as readonly string[]).includes(purpose)
// An untouched sampling time goes back exactly as it was stored, with its seconds.
const sampled = (row: Line) => row.sampledAt === '' ? null : row.sampledIso && wall(row.sampledIso, 'UTC') === row.sampledAt ? row.sampledIso : new Date(row.sampledAt + 'Z').toISOString()

function FileForm({ ctx, nav, list, item, form }: { ctx: View; nav: RecordNav; list: CargoList; item?: CargoCase; form: string }) {
  const { v, vessel } = ctx, c = item?.content, d = c?.details, l = c?.logistics, [id] = useState(() => item?.id ?? crypto.randomUUID()), key = item?.id ?? 'new'
  const [temperatures, setTemperatures] = useState(() => (d?.temperatures ?? []).map(line)), [amounts, setAmounts] = useState(() => (d?.amounts ?? []).map(line)), [packages, setPackages] = useState(() => (d?.packages ?? []).map(line))
  const [units, setUnits] = useState(() => (l?.units ?? []).map(line)), [papers, setPapers] = useState(() => (d?.documents ?? []).map((p): Line => ({ ...line(p), sampledAt: wall(p.sampledAt, 'UTC'), sampledIso: p.sampledAt ?? '' })))
  const text = (name: string, max: number, initial: string | null | undefined, hint?: string): Field => ({ name, max, initial: initial ?? '', hint }), options = (values: readonly string[], prefix?: string) => { const all = choose(v, values, prefix); return () => all }
  // A linked voyage or document outside the offered list stays selected, so that saving never drops a recorded link.
  const keep = (rows: Option[], linked: string): Choices => [...rows.map(x => [x.id, x.label] as const), ...(linked && !rows.some(x => x.id === linked) ? [[linked, linked.slice(0, 8)] as const] : [])]
  const paper = (p: Line) => ({ purpose: p.purpose, reference: p.reference.trim(), edition: orNull(p.edition), issuer: orNull(p.issuer), issuedOn: orNull(p.issuedOn), validUntil: orNull(p.validUntil), documentId: orNull(p.documentId), noExpiry: p.noExpiry === 'false' ? false : p.noExpiry === 'true' && !p.validUntil ? true : null,
    ...(isBulk(p.purpose) ? { lot: orNull(p.lot), method: orNull(p.method), sampledAt: sampled(p), measure: orNull(p.measure), measureUnit: orNull(p.measureUnit) } : { lot: null, method: null, sampledAt: null, measure: null, measureUnit: null }) })
  const [checked, setChecked] = useState(false), blanks = [[amounts, 'unit'], [packages, 'type'], [units, 'identifier'], [papers, 'reference']] as const
  const bulkCell = (name: string, max: number, type?: Cell['type']): Cell => ({ name, max, type, hidden: row => !isBulk(row.purpose) })
  // The rows below the fields are typed values too; a row with an empty required cell is refused and gets the focus.
  const [first] = useState([temperatures, amounts, packages, units, papers]), leaving = useLeaveGuard([temperatures, amounts, packages, units, papers].some((rows, n) => rows !== first[n]))
  const refuse = () => { setChecked(true); setTimeout(() => document.querySelector<HTMLElement>(`[data-lines$="-${key}"] [aria-invalid="true"]`)?.focus()) }
  return <HrForm page onCancel={() => nav.go(item ? nav.href(item.id) : nav.back)} sections={[{ title: patternText('details'), fields: ['code', 'cargoName', 'form', 'declaredBy', 'declaredAt'] },
      { title: v.f_properShippingName, fields: ['unNumber', 'properShippingName', 'classCode', 'subsidiaryRisks', 'packingGroup', 'marinePollutant', 'hazardCategory', 'pollutionCategory', 'bulkSchedule', 'grainProfile'] },
      { title: v.f_reportedStowage, fields: ['voyageId', 'reportedStowage', 'responsibleRole', 'remarks'] }]} t={v} id={'cargo-' + key} label={item ? v.edit : v.newFile} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'code', required: true, max: 40, initial: c?.code, hint: v.codeHint }, { name: 'cargoName', required: true, max: 240, initial: c?.cargoName },
      pick(v, 'form', forms, c?.form ?? form), { name: 'declaredBy', required: true, max: 160, initial: c?.declaredBy }, { name: 'declaredAt', kind: 'time', initial: wall(c?.declaredAt ?? null, 'UTC'), iso: c?.declaredAt },
      text('unNumber', 4, d?.unNumber, v.unHint), text('properShippingName', 240, d?.properShippingName), text('classCode', 32, d?.classCode), text('subsidiaryRisks', 340, d?.subsidiaryRisks.join(', '), v.riskHint), pick(v, 'packingGroup', packingGroups, d?.packingGroup),
      pick(v, 'marinePollutant', choices, d?.marinePollutant), text('hazardCategory', 160, d?.hazardCategory), text('pollutionCategory', 160, d?.pollutionCategory), text('bulkSchedule', 160, d?.bulkSchedule), text('grainProfile', 160, d?.grainProfile),
      text('responsibleRole', 160, d?.responsibleRole), { ...text('remarks', 2000, d?.remarks), kind: 'area' }, { name: 'voyageId', kind: 'select', initial: l?.voyageId ?? '', options: keep(list.voyages, l?.voyageId ?? '') }, text('reportedStowage', 240, l?.reportedStowage)]}
    onSubmit={({ code, cargoName, form: shape, declaredBy, declaredAt, voyageId, reportedStowage, subsidiaryRisks, ...x }) => blanks.some(([rows, name]) => rows.some(r => !r[name].trim())) ? refuse() : void ctx.run(cargoCommand(vessel, '', { id, expectedVersion: item?.version ?? null, content: { code, cargoName, form: shape, declaredBy, declaredAt,
      details: { ...x, subsidiaryRisks: (subsidiaryRisks ?? '').split(',').map(r => r.trim()).filter(Boolean), temperatures: temperatures.map(t => ({ kind: t.kind, value: orNull(t.value), unit: t.unit, quality: t.quality })),
        amounts: amounts.map(a => ({ basis: a.basis, value: orNull(a.value), unit: a.unit.trim() })), packages: packages.map(p => ({ type: p.type.trim(), count: p.count === '' ? null : Number(p.count) })), documents: papers.map(paper) },
      logistics: { voyageId, reportedStowage, units: units.map(u => ({ identifierKind: u.identifierKind, identifier: u.identifier.trim(), seal: orNull(u.seal), position: orNull(u.position) })) } } }))} after={<>{leaving}
    <p className="form-section__description">{v.decimalHint}</p>
    <Lines v={v} checked={checked} id={`temperatures-${key}`} label={v.f_temperatures} limit={10} rows={temperatures} onChange={setTemperatures} blank={{ kind: 'FLASH_POINT', value: '', unit: 'CELSIUS', quality: 'DECLARED' }}
      cells={[{ name: 'kind', options: options(temperatureKinds) }, { name: 'value', max: 20 }, { name: 'unit', options: options(temperatureUnits) }, { name: 'quality', options: options(qualities) }]}/>
    <Lines v={v} checked={checked} id={`amounts-${key}`} label={v.f_amounts} limit={20} rows={amounts} onChange={setAmounts} blank={{ basis: 'GROSS', value: '', unit: '' }} cells={[{ name: 'basis', options: options(bases) }, { name: 'value', max: 20 }, { name: 'unit', max: 32, required: true }]}/>
    <Lines v={v} checked={checked} id={`packages-${key}`} label={v.f_packages} limit={100} rows={packages} onChange={setPackages} blank={{ type: '', count: '' }} cells={[{ name: 'type', max: 120, required: true }, { name: 'count', type: 'number' }]}/>
    <Lines v={v} checked={checked} id={`units-${key}`} label={v.f_units} limit={200} rows={units} onChange={setUnits} blank={{ identifierKind: 'UNKNOWN', identifier: '', seal: '', position: '' }}
      cells={[{ name: 'identifierKind', options: options(identifierKinds) }, { name: 'identifier', required: true }, { name: 'seal' }, { name: 'position' }]}/>
    <Lines v={v} checked={checked} id={`papers-${key}`} label={v.f_documents} limit={60} rows={papers} onChange={setPapers} blank={{ purpose: 'DECLARATION', reference: '', edition: '', issuer: '', issuedOn: '', validUntil: '', documentId: '', lot: '', method: '', sampledAt: '', sampledIso: '', measure: '', measureUnit: '', noExpiry: '' }}
      cells={[{ name: 'purpose', options: options(purposes, 'd_') }, { name: 'reference', max: 240, required: true }, { name: 'edition' }, { name: 'issuer', max: 160 }, { name: 'issuedOn', type: 'date' }, { name: 'validUntil', type: 'date' },
        { name: 'noExpiry', hidden: row => row.validUntil !== '', options: () => [['', v.notRecorded], ['true', v.yes], ['false', v.no]] },
        { name: 'documentId', options: row => [['', v.none], ...keep(list.documents, row.documentId)] }, bulkCell('lot', 80), bulkCell('method', 160), bulkCell('sampledAt', 0, 'datetime-local'), bulkCell('measure', 20), bulkCell('measureUnit', 32)]}/></>}/>
}

// 61.02 §17: read only. The recorded papers for an emergency, with the names of the texts the product does not hold.
function Response({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, state = useHrData(`${vessel}:${reload}`, signal => cargoApi.response(vessel, signal)), data = state.data
  return <><p className="technical-banner" data-testid="cargo-emergency">{v.responseNote}</p>{!data ? <HrState t={v} loading={state.loading} error={state.error} retry={ctx.refresh}/> : <>
    <Codes v={v} label={v.responseMissing} codes={data.missingSources}/>{data.truncated && <p className="technical-note">{v.truncated}</p>}
    <Rows ctx={ctx} items={data.items} detail={x => { const papers = x.content.details?.documents.map(p => p.purpose as string), absent = papers ? responsePurposes.filter(p => !papers.includes(p)) : []
      return <div><Summary ctx={ctx} item={x}/>{absent.length > 0 && <div data-state="missing-papers"><p>{v.papersMissing}</p><ul>{absent.map(p => <li key={p} data-field={p}>{paperName(v, p)}</li>)}</ul></div>}
        <Values ctx={ctx} details={x.content.details} logistics={x.content.logistics} voyages={[]}/>{x.linksWithheld && <p className="technical-note">{v.linksWithheld}</p>}</div> }}/>
    <section aria-label={v.responseDocuments}><h3>{v.responseDocuments}</h3>{!data.documentAccess || !data.detailAccess ? <p className="technical-note" data-withheld="documents">{v.linksWithheld}</p> : data.documents.length === 0 ? <p data-state="empty">{v.nothing}</p>
      : <ul className="hr-list">{data.documents.map(d => <li key={d.id}><Button type="button" variant="link" onClick={() => ctx.go(d.href)}><bdi>{d.code} · {d.title}</bdi></Button></li>)}</ul>}</section></>}</>
}
