import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy, localizedText, localizedTuple } from '../i18n/messages'
import { AnalyticsShell, fill, useAnalyticsLocation, type AnalyticsCopy } from './AnalyticsShell'
import { EnterprisePagination } from './EnterprisePatterns'
import { familyFilters, readRegulatoryRoute, readRegulatoryScreen, regulatoryHref, regulatoryScreens, type Assessment, type Change, type Control, type Count, type Coverage, type Criterion, type Declared, type Fact, type Gate, type Impact,
  type Page, type PlanSource, type Radar, type Reason, type RegulatoryRoute, type RegulatoryScreen, type Requirement, type RuleRow, type SchemaField, type SourceRow, type Summary } from './regulatory-screens-api'
import { lensLabels } from './workspace-lens-api'
import { DateTimeText } from '../components/DateTimeText'
import { DefinitionPanel, type GridColumn } from '../components/patterns'
import { ListGrid } from './ListGrid'
import { ContextLine, firstSentence, shortNotice, VesselFilter } from './ContextLine'
import { FleetSummary } from './FleetSummary'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { planTopic as seedPlanTopic } from '../lib/seed-text'
import { DiffColumns } from '../components/insights'
import { AboutNote } from '../components/patterns/AboutNote'

// SCREENS-COMPLIANCE-1: the 13.05 compliance, code library and change screens over one server read. A code library is the
// same view filtered by its instrument. No state here is green: a verification is shown in words, never as "compliant".
const regulatoryCopy = localizedCopy('RegulatoryScreens_tsx_copy')
type Copy = (typeof regulatoryCopy)['en']
const pick = (copy: object, name: string): string | undefined => { const value = (copy as Record<string, unknown>)[name]; return typeof value === 'string' ? value : undefined }
// Words already used by the register, onboarding and passport screens.
const shared = {
  DRAFT: 'pairs.m_6f7b0af9992cd6bf', IN_PRINCIPLE: 'copies.RegulatoryQualification_tsx_lifecycle.st_IN_PRINCIPLE', ADOPTED: 'pairs.m_273d3f4a33b570b2', FUTURE: 'pairs.m_3c0a0a26b887c8ad', IN_FORCE: 'pairs.m_a4f326ab525f2a2f', SUPERSEDED: 'pairs.m_61ecb1880ed2d354', UNAVAILABLE: 'pairs.m_49138f2831bf4262',
  title: 'pairs.m_fa3e5e76e1977a4f', authority: 'pairs.m_39db52349248b598', locator: 'pairs.m_be6034131c381637', instrument: 'pairs.m_9ac4381a3797c51f', amendment: 'pairs.m_4871770ea162d7eb',
  effectiveDate: 'pairs.m_de8b1680f4d7cb9a', declaration: 'pairs.m_d2045a0b1f190866', requirements: 'pairs.m_397eb5dca109db14', REQUIREMENT: 'pairs.m_b78129607daa611b', SOURCE: 'pairs.m_10c331bd1a515ec2',
  CONTROL: 'pairs.m_5b5e6cb1ed3d01a8', EVIDENCE: 'pairs.m_da91a98dc9a604e4', APPLICABILITY: 'pairs.m_91396bb51fea9845', field: 'pairs.m_f06cb94166ed86f7', search: 'pairs.m_f9903f43e53b0bd3', before: 'pairs.m_45d6f687dabba870',
  missing: 'pairs.m_a5bd35d90de7c160', frequency: 'pairs.m_ae76bf6fcc92bf2e', evidencePolicy: 'pairs.m_ad21ac911da803c5', verificationPolicy: 'pairs.m_93be913cd6bcee53',
  imo: 'pairs.m_76a9d7c6a28d152e', flag: 'pairs.m_89f14ddcc216bfff', shipType: 'pairs.m_74d2ca24a5449a18', classSociety: 'pairs.m_d6f66d83374b622b', gt: 'pairs.m_289093ee560f5345', buildDate: 'pairs.m_06ae6bdccff9bfb1',
  tradingArea: 'pairs.m_fef35f1e36a8aabf', cargoContext: 'pairs.m_1c28884f28a26286',
} as const
const say = (language: Locale, key: keyof typeof shared) => localizedText(language, shared[key])
const sharedOr = (language: Locale, key: string) => Object.hasOwn(shared, key) ? say(language, key as keyof typeof shared) : undefined
// A recorded qualification event is named with the same lifecycle words the requirement uses.
const qualificationTerm: Record<string, keyof typeof shared> = { DRAFT: 'DRAFT', IN_REVIEW: 'DRAFT', IN_PRINCIPLE: 'IN_PRINCIPLE', ADOPTED: 'ADOPTED', AWAITING: 'ADOPTED', FUTURE_EFFECTIVE: 'FUTURE', FUTURE: 'FUTURE', IN_FORCE: 'IN_FORCE', SUPERSEDED: 'SUPERSEDED' }

type View = { data: RegulatoryScreen; route: RegulatoryRoute; t: AnalyticsCopy; c: Copy; language: Locale; onNavigate: (href: string) => void; /** Set for the first list of the page: the toolbar of its grid. */ filters?: ReactNode }
const stateText = ({ t, c }: Pick<View, 't' | 'c'>, state: string) => state === 'VESSEL_NOT_SELECTED' ? c.noVessel : state === 'WITHHELD' ? t.withheld : state === 'REVIEW_REQUIRED' ? t.val_REVIEW_REQUIRED : pick(c, 'st_' + state) ?? state
const familyText = (c: Copy, family: string) => pick(c, 'family_' + family) ?? family
const lifecycleText = (language: Locale, state: string) => qualificationTerm[state] ? say(language, qualificationTerm[state]) : sharedOr(language, state) ?? state
const declaredText = ({ t, language }: Pick<View, 't' | 'language'>, value: Declared) => value.state === 'Known' ? value.value : value.state === 'Unknown' ? t.unknown : say(language, 'missing')

// The last section names the purpose of the screen.
const description: Record<string, keyof Copy> = { REQUIREMENTS: 'desc_requirements', PLAN: 'desc_sources', COVERAGE: 'desc_coverage', SOURCES: 'desc_sources', SCHEMA: 'desc_schema', CHANGES: 'desc_changes', IMPACT: 'desc_impact', RADAR: 'desc_radar',
  REASONS: 'desc_reasons', CONTROLS: 'desc_controls', GATES: 'desc_gates', RULES: 'desc_rules' }

export function RegulatoryScreensWorkspace() {
  const [language] = useAppLanguage()
  // The screen of this page load is fixed; another screen is another page.
  const [screen] = useState(() => readRegulatoryRoute(window.location.pathname).screen ?? 'regulatory-library')
  const [href, navigate] = useAnalyticsLocation('/app/' + screen)
  const route = readRegulatoryRoute(href), c = regulatoryCopy[language], sections = regulatoryScreens[screen].sections
  const load = useCallback((signal: AbortSignal) => readRegulatoryScreen(readRegulatoryRoute(href), signal), [href])
  return <AnalyticsShell titleKey={regulatoryTitles[screen]} description={() => c[description[sections.at(-1) ?? ''] ?? 'desc_requirements']}
    invalid={route.invalid || route.screen !== screen} load={load} vessel={route.vessel} onNavigate={navigate}>
    {(data, t) => <Screen key={href} data={data} route={route} t={t} c={c} language={language} onNavigate={navigate}/>}
  </AnalyticsShell>
}

// The menu keys pairs.m_7c1d2e9a4b6f3001-17 and 3101-04 in registry order, as in lensLabels.
export const regulatoryTitles = Object.fromEntries(Object.keys(regulatoryScreens).map((key, index) => [key, 'pairs.m_7c1d2e9a4b6f' + (index < 23 ? 0x3001 + index : 0x3101 + index - 23).toString(16)])) as Record<keyof typeof regulatoryScreens, string>

const vesselOnly: readonly string[] = ['REASONS', 'CONTROLS', 'GATES']
function Screen(view: View) {
  const { data, t, c, language } = view, sections = regulatoryScreens[data.screenId].sections
  const vesselScreen = sections.some(s => ['SUMMARY', 'COVERAGE', 'REQUIREMENTS', 'IMPACT', 'REASONS', 'CONTROLS', 'GATES'].includes(s))
  const a = data.assessment, filters = <Filters {...view} vesselScreen={vesselScreen}/>
  // The list comes first. Above it stands one line; the choice of vessel and the search are in the toolbar of the first list, and the
  // assessment, the summary and the coverage follow it.
  const lists: { id: string; title: string; note?: string; body: (own: View) => ReactNode }[] = []
  if (data.requirements) lists.push({ id: 'requirements', title: say(language, 'requirements'), body: own => <Requirements page={data.requirements!} {...own}/> })
  if (data.sources) lists.push({ id: 'sources', title: localizedTuple(lensLabels.sources, language, 1), note: c.sourceNote, body: own => <Sources page={data.sources!} {...own}/> })
  if (data.changes) lists.push({ id: 'changes', title: c.change, body: own => <Changes page={data.changes!} {...own}/> })
  if (data.impact) lists.push({ id: 'impact', title: c.record, note: c.impactNote, body: own => <Impacts page={data.impact!} {...own}/> })
  if (data.radar) lists.push({ id: 'radar', title: c.record, note: c.radarNote, body: own => <Radars page={data.radar!} {...own}/> })
  if (data.reasons) lists.push({ id: 'reasons', title: say(language, 'APPLICABILITY'), body: own => <Reasons page={data.reasons!} {...own}/> })
  if (data.controls) lists.push({ id: 'controls', title: say(language, 'CONTROL'), body: own => <Controls page={data.controls!} {...own}/> })
  if (data.gates) lists.push({ id: 'gates', title: c.openSteps, note: c.gateNote, body: own => <Gates page={data.gates!} {...own}/> })
  if (data.rules) lists.push({ id: 'rules', title: c.kind_RULE, body: own => <Rules page={data.rules!} {...own}/> })
  // QA-009 (UAT 30.12.2026): the pages read only for one vessel (reasons, controls, open steps) open on the top-bar vessel; with none
  // they show the fleet summary of the readable vessels instead of a vessel choice. Nothing of these pages was read without a vessel,
  // so the state of every vessel stays unknown; a row opens the page for that vessel.
  if (!data.vesselId && a.state === 'VESSEL_NOT_SELECTED' && sections.every(s => vesselOnly.includes(s))) return <>
    <ContextLine language={language} details={<><p>{shortNotice('readOnly', language)}</p><p>{c.notice}</p></>}><span>{t.asOf}: <DateTimeText value={data.asOf}/></span></ContextLine>
    <FleetSummary id={data.screenId} language={language} vessels={data.vessels} truncated={data.truncated} open={id => view.onNavigate(regulatoryHref(view.route, { vessel: id }))}/>
  </>
  return <>
    <ContextLine language={language} details={<><p>{shortNotice('readOnly', language)}</p><p>{c.notice}</p>{lists[0]?.note && <p>{lists[0].note}</p>}</>}>
      <span>{t.asOf}: <DateTimeText value={data.asOf}/></span>
      {vesselScreen && a.state !== 'VESSEL_NOT_SELECTED' && <span data-assessment={a.state}>{firstSentence(pick(c, 'assess_' + a.state) ?? a.state)}</span>}{data.truncated && <span role="status">{c.truncated}</span>}</ContextLine>
    {lists.length === 0 && filters}
    {lists.map((list, n) => <section key={list.id} aria-label={list.title}>{n > 0 && <><h2 id={'regulatory-' + list.id}>{list.title}</h2>{list.note && <AboutNote><p>{list.note}</p></AboutNote>}</>}
      {list.body(n > 0 ? view : { ...view, filters })}</section>)}
    {sections.includes('RULES') && !data.rules && <p role="status">{c.rulesWithheld}</p>}
    {data.ruleRowsWithheld && <p role="status">{c.ruleRowsWithheld}</p>}
    {vesselScreen && <AssessmentPanel assessment={a} {...view}/>}
    {data.profile && <Profile facts={data.profile} {...view}/>}
    {data.summary && <SummaryPanel summary={data.summary} {...view}/>}
    {data.coverage && <CoverageTable rows={data.coverage} {...view}/>}
    {data.plan && <PlanSources rows={data.plan} {...view}/>}
    {data.schema && <SchemaTable rows={data.schema} {...view}/>}
  </>
}

// QA-026: the search filters while typing, as on every other list (no Apply button). The server reads the new address after a short pause;
// the page that comes back gives the focus to the search again, the caret at the end, so typing can go on.
export const regulatorySearchDelay = 500
const searchFocus = { pending: false }
function Filters({ data, route, t, c, language, onNavigate, vesselScreen }: View & { vesselScreen: boolean }) {
  const [query, setQuery] = useState(route.query), { sections, family } = regulatoryScreens[data.screenId]
  const rows = sections.includes('REQUIREMENTS') || sections.includes('COVERAGE'), searchable = rows || data.sources !== null
  const input = useRef<HTMLInputElement>(null)
  const go = (text: string) => { searchFocus.pending = true; onNavigate(regulatoryHref(route, { query: text })) }
  useEffect(() => {
    const wanted = (query ?? '').trim()
    if (wanted === (route.query ?? '').trim()) return
    const timer = setTimeout(() => go(wanted), regulatorySearchDelay)
    return () => clearTimeout(timer)
  }, [query]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const box = input.current
    if (!searchFocus.pending || !box) return
    searchFocus.pending = false
    box.focus(); box.setSelectionRange(box.value.length, box.value.length)
  }, [])
  const submit = (event: FormEvent) => { event.preventDefault(); if ((query ?? '').trim() !== (route.query ?? '').trim()) go((query ?? '').trim()) }
  const back = data.changes && route.source && <Button type="button" variant="outline" size="sm" onClick={() => onNavigate(regulatoryHref(route, { source: null }))}>{c.allSources}</Button>
  if (!vesselScreen && !searchable && !route.query && !route.family && !back) return null
  return <form className="list-toolbar" onSubmit={submit}>
    {/* QA-008/QA-009: the shared searchable vessel picker of every list, not a plain select. */}
    {vesselScreen && <VesselFilter id="regulatory-vessel" language={language} vessels={data.vessels} value={route.vessel} onChange={vessel => onNavigate(regulatoryHref(route, { vessel }))}/>}
    {rows && !family && <select id="regulatory-family" aria-label={c.family} value={route.family ?? ''} onChange={e => onNavigate(regulatoryHref(route, { family: e.target.value || null }))}>
      <option value="">{c.allFamilies}</option>{familyFilters.map(f => <option key={f} value={f}>{familyText(c, f)}</option>)}</select>}
    {searchable && <><input ref={input} id="regulatory-query" type="search" aria-label={say(language, 'search')} placeholder={say(language, 'search')} maxLength={100} value={query} onChange={e => setQuery(e.target.value)}/></>}
    {(route.query || route.family) && <Button type="button" variant="ghost" size="sm" onClick={() => onNavigate(regulatoryHref(route, { query: '', family: null }))}>{t.clear}</Button>}{back}
  </form>
}

function AssessmentPanel({ assessment: a, c, t, onNavigate }: View & { assessment: Assessment }) {
  const href = a.href
  return <section className="technical-panel" data-testid="regulatory-assessment" data-state={a.state}>
    <p role="status">{a.state === 'VESSEL_NOT_SELECTED' ? c.chooseVessel : pick(c, 'assess_' + a.state)}</p>
    {a.evaluatedAt && <p className="technical-note">{t.asOf}: <DateTimeText value={a.evaluatedAt}/></p>}
    {a.blockers.length > 0 && <ul className="technical-note">{a.blockers.map(b => <li key={b}><SystemValue value={b}/></li>)}</ul>}
    {href && <Button variant="outline" size="sm" onClick={() => onNavigate(href)}>{c.openPassport}</Button>}
  </section>
}

function Profile({ facts, c, t, language }: View & { facts: Fact[] }) {
  return <section className="technical-panel" aria-labelledby="regulatory-profile"><h2 id="regulatory-profile">{c.profile}</h2>
    <dl className="command-facts">{facts.map(f => <div key={f.key} data-state={f.state}><dt>{sharedOr(language, f.key) ?? f.key}</dt>
      <dd>{f.value ?? (f.state === 'WITHHELD' ? t.withheld : f.state === 'UNKNOWN' ? t.unknown : say(language, 'missing'))}</dd></div>)}</dl></section>
}

function Counts({ title, rows, label }: { title: string; rows: Count[]; label: (key: string) => string }) {
  return <div><dt>{title}</dt><dd>{rows.length === 0 ? '—' : <ul className="technical-note">{rows.map(r => <li key={r.key} data-key={r.key}>{label(r.key)}: <strong>{r.count}</strong></li>)}</ul>}</dd></div>
}
function SummaryPanel({ summary: s, ...view }: View & { summary: Summary }) {
  const { c, language } = view
  return <section className="technical-panel" data-testid="regulatory-summary"><h2>{c.total}: {s.total}</h2>
    <dl className="command-facts">
      <Counts title={c.lifecycle} rows={s.lifecycle} label={key => lifecycleText(language, key)}/>
      {s.applicability && <Counts title={say(language, 'APPLICABILITY')} rows={s.applicability} label={key => stateText(view, key)}/>}
      {s.binding && <Counts title={c.binding} rows={s.binding} label={key => stateText(view, key)}/>}
      <Counts title={c.gaps} rows={s.gaps} label={key => pick(c, 'gap_' + key) ?? key}/>
    </dl></section>
}

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Mevzuat tabloları"): the coverage map is a record list, so it is the standard grid
// (search, sort, column filters, paging, row view). A clause without a record stays the unknown "No requirement recorded", never covered.
// The planned topic is shown in the reader's language when it is still the work plan's own wording; the planned control, evidence and
// decision cells are the verbatim cells of the work plan and stay as written there (side panel, labelled as such).
const planTopicCopy = localizedCopy('RegulatoryPlanTopics_copy')
export function planTopic(language: Locale, item: { id: string; topic: string }): string {
  const own = (planTopicCopy.en as Record<string, string>)[item.id]
  // PO6-C keeps its own regPlan catalogue (lib/seed-text): a topic this catalogue does not know is read there before it is shown as stored.
  return own !== undefined && own === item.topic ? (planTopicCopy[language] as Record<string, string>)[item.id] ?? seedPlanTopic(item.id, item.topic, language) : seedPlanTopic(item.id, item.topic, language)
}
const coverageKey = (r: Coverage) => r.family + '|' + (r.clause ?? '')
function CoverageTable({ rows, ...view }: View & { rows: Coverage[] }) {
  const { c, t, language, data } = view, [open, setOpen] = useState<string | null>(null), picked = rows.find(r => coverageKey(r) === open)
  const clauseText = (r: Coverage) => `${familyText(c, r.family)} ${r.clause ?? (r.family === 'OTHER' || r.family === 'UNDECLARED' ? '' : '· ' + c.clauseUnknown)}`.trim()
  const lifecycle = (r: Coverage) => r.lifecycle.map(x => `${lifecycleText(language, x.key)}: ${x.count}`).join(' · ')
  const applicability = (r: Coverage) => r.applicability === null ? stateText(view, data.assessment.state) : !r.applicability.length ? '—' : [...r.applicability, ...r.binding ?? []].map(x => `${stateText(view, x.key)}: ${x.count}`).join(' · ')
  const families = [...new Set(rows.map(r => r.family))]
  const columns: GridColumn<Coverage>[] = [
    { key: 'clause', header: c.clause, value: clauseText, sortable: true, keep: true },
    ...(families.length > 1 ? [{ key: 'family', header: c.family, value: (r: Coverage) => r.family, cell: (r: Coverage) => familyText(c, r.family), text: (r: Coverage) => familyText(c, r.family), sortable: true,
      filter: { kind: 'select' as const, options: families.map(f => ({ value: f, label: familyText(c, f) })) } }] : []),
    { key: 'planned', header: c.planned, value: r => r.planned.length ? r.planned.map(p => planTopic(language, p)).join('; ') : c.noPlan, sortable: true, filter: { kind: 'text' } },
    { key: 'recorded', header: c.recorded, value: r => r.recorded, align: 'end', sortable: true, keep: true,
      cell: r => <span data-state={r.recorded ? 'VALUE' : 'UNKNOWN'}>{r.recorded ? r.recorded : c.noneRecorded}</span>, text: r => r.recorded ? String(r.recorded) : c.noneRecorded },
    { key: 'lifecycle', header: c.lifecycle, value: r => lifecycle(r) || null },
    { key: 'applicability', header: say(language, 'APPLICABILITY'), value: applicability, sortable: true,
      cell: r => <span data-state={r.applicability?.length ? 'VALUE' : 'UNKNOWN'}>{applicability(r)}</span>, text: applicability },
  ]
  return <section className="technical-panel" aria-labelledby="regulatory-coverage" data-testid="regulatory-coverage"><h2 id="regulatory-coverage">{c.planned}</h2><AboutNote><p>{c.planNote}</p></AboutNote>
    <ListGrid id="regulatory-coverage-grid" label={c.planned} language={language} rows={rows} columns={columns} rowKey={coverageKey} rowLabel={clauseText} emptyText={c.empty}
      exportName="regulatory-coverage" onOpen={r => setOpen(coverageKey(r))} openOnClick activeKey={open}
      panel={picked ? <DefinitionPanel key={open} title={clauseText(picked)} eyebrow={c.planned} language={language} onClose={() => setOpen(null)} testId="regulatory-coverage-record">
        {!picked.planned.length ? <p>{c.noPlan}</p> : <><AboutNote><p>{c.planCellNote}</p></AboutNote><ul className="technical-list">{picked.planned.map(p => <li key={p.id} data-plan={p.id}>
          <strong>{planTopic(language, p)}</strong>
          <dl className="command-facts"><div><dt>{c.planControl}</dt><dd lang="en">{p.control}</dd></div><div><dt>{c.planEvidence}</dt><dd lang="en">{p.evidence}</dd></div><div><dt>{c.planGate}</dt><dd lang="en">{p.gate}</dd></div></dl>
          <p className="technical-note"><SystemValue value={p.locator}/></p></li>)}</ul></>}
        <dl className="command-facts"><div><dt>{c.recorded}</dt><dd data-state={picked.recorded ? 'VALUE' : 'UNKNOWN'}>{picked.recorded || c.noneRecorded}</dd></div>
          <div><dt>{c.lifecycle}</dt><dd>{lifecycle(picked) || '—'}</dd></div><div><dt>{say(language, 'APPLICABILITY')}</dt><dd>{applicability(picked)}</dd></div></dl>
        <p className="technical-note">{t.asOf}: <DateTimeText value={data.asOf}/></p>
      </DefinitionPanel> : null}/>
  </section>
}

// UX-LIST-GRID: one read-only grid for every list of these pages; a row opens the whole record beside it. search and sort
// are offered only when the whole list is on the page (they would otherwise act on 25 rows of many). Where the form above already searches on the
// server, the grid has no second search box.
// `empty` replaces the generic empty text when the owning register can receive the first record.
function PageOf<T>({ id, label, page, columns, rowKey, rowLabel, children, empty, filters, route, c, t, language, onNavigate }: View & { id: string; label: string; page: Page<T>; columns: GridColumn<T>[]; rowKey: (item: T) => string; rowLabel: (item: T) => string
  /** The full record, shown in the side panel. */
  children: (item: T) => ReactNode; empty?: ReactNode }) {
  const [open, setOpen] = useState<string | null>(null), picked = page.items.find(x => rowKey(x) === open), whole = page.offset === 0 && !page.hasMore
  const asksServer = !!route.screen && (['REQUIREMENTS', 'COVERAGE', 'SOURCES'] as const).some(s => (regulatoryScreens[route.screen!].sections as readonly string[]).includes(s))
  return <ListGrid id={id} label={label} language={language} rows={page.items} columns={whole ? columns : columns.map(x => ({ ...x, sortable: false, filter: undefined }))} rowKey={rowKey} rowLabel={rowLabel} searchable={whole && !asksServer} toolbar={filters} emptyText={empty ?? c.empty}
    onOpen={x => setOpen(rowKey(x))} openOnClick activeKey={open}
    panel={picked ? <DefinitionPanel key={open} title={rowLabel(picked)} eyebrow={label} language={language} onClose={() => setOpen(null)} testId="regulatory-record"><ul className="technical-list">{children(picked)}</ul></DefinitionPanel> : null}
    footer={whole ? undefined : <EnterprisePagination label={c.record} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
      onPrevious={() => onNavigate(regulatoryHref(route, { offset: Math.max(0, page.offset - page.limit) }))} onNext={() => onNavigate(regulatoryHref(route, { offset: page.offset + page.limit }))}>
      {page.items.length > 0 && fill(c.pageSummary, { first: page.offset + 1, last: page.offset + page.items.length })}</EnterprisePagination>}/>
}
const column = <T,>(key: string, header: string, value: (row: T) => string | number | null, cell?: (row: T) => ReactNode, choices = false, rows: readonly T[] = []): GridColumn<T> =>
  ({ key, header, value, cell, sortable: true, filter: choices ? { kind: 'select', options: [...new Set(rows.map(value))].filter(v => v !== null).map(v => ({ value: String(v), label: String(v) })) } : undefined })
const when = <T,>(key: string, header: string, read: (row: T) => string | null): GridColumn<T> => ({ key, header, value: read, cell: row => { const value = read(row); return value && <DateTimeText value={value}/> }, sortable: true })
const mark = (text: string, warn = false) => <Badge tone={warn ? 'warning' : 'neutral'}>{text}</Badge>
const ruleTitle = (language: Locale, x: RuleRow) => (language === 'tr' ? x.titleTr ?? x.titleEn : x.titleEn ?? x.titleTr) ?? x.label

/** The columns of each list. A missing or unknown value is said in words; no state is shown as "compliant". */
function Requirements(view: View & { page: Page<Requirement> }) {
  const { c, language, page } = view, value = (v: Declared) => declaredText(view, v) ?? '—'
  return <PageOf {...view} id="regulatory-requirements-list" label={say(language, 'requirements')} rowKey={r => r.id} rowLabel={r => value(r.instrument)} empty={<EmptyRegister list="requirements" {...view}/>}
    columns={[column<Requirement>('instrument', say(language, 'instrument'), r => value(r.instrument)), column<Requirement>('family', c.family, r => familyText(c, r.family), undefined, true, page.items), column<Requirement>('clause', c.clause, r => r.clause ?? c.clauseUnknown),
      column<Requirement>('amendment', say(language, 'amendment'), r => value(r.amendment)), column<Requirement>('effective', say(language, 'effectiveDate'), r => value(r.effectiveDate), r => <DateTimeText value={value(r.effectiveDate)} language={language}/>), column<Requirement>('lifecycle', c.lifecycle, r => lifecycleText(language, r.lifecycle), r => mark(lifecycleText(language, r.lifecycle)), true, page.items),
      column<Requirement>('status', view.t.status, r => stateText(view, r.status), r => mark(stateText(view, r.status), r.status === 'REVIEW_REQUIRED' || r.status === 'UNBOUND'), true, page.items), column<Requirement>('gaps', c.gaps, r => r.gaps.map(g => pick(c, 'gap_' + g) ?? g).join(' · ') || null)]}>
    {r => <RequirementRow row={r} {...view}/>}</PageOf>
}
function Sources(view: View & { page: Page<SourceRow> }) {
  const { c, language, page } = view, value = (v: Declared) => declaredText(view, v) ?? '—'
  return <PageOf {...view} id="regulatory-sources-list" label={localizedTuple(lensLabels.sources, language, 1)} rowKey={s => s.id} rowLabel={s => value(s.title)} empty={<EmptyRegister list="sources" {...view}/>}
    columns={[column<SourceRow>('title', say(language, 'SOURCE'), s => value(s.title)), column<SourceRow>('authority', say(language, 'authority'), s => value(s.authority)), column<SourceRow>('locator', say(language, 'locator'), s => value(s.locator)), column<SourceRow>('effective', say(language, 'effectiveDate'), s => value(s.effectiveDate), s => <DateTimeText value={value(s.effectiveDate)} language={language}/>),
      column<SourceRow>('lifecycle', c.lifecycle, s => lifecycleText(language, s.lifecycle), s => mark(lifecycleText(language, s.lifecycle)), true, page.items), column<SourceRow>('uses', c.uses, s => s.requirements), when<SourceRow>('savedAt', c.savedAt, s => s.savedAt)]}>
    {s => <SourceItem row={s} {...view}/>}</PageOf>
}
function Changes(view: View & { page: Page<Change> }) {
  const { c, language, page } = view, kind = (x: Change) => pick(c, 'kind_' + x.kind) ?? x.kind
  return <PageOf {...view} id="regulatory-changes-list" label={c.change} rowKey={x => x.kind + x.id + x.revision} rowLabel={x => [kind(x), x.label].filter(Boolean).join(' · ')}
    columns={[column<Change>('kind', c.change, kind, undefined, true, page.items), column<Change>('label', c.record, x => x.label), column<Change>('revision', fill(c.revision, { number: '' }).trim(), x => x.revision),
      column<Change>('state', view.t.status, x => x.state && lifecycleText(language, x.state), x => x.state && mark(lifecycleText(language, x.state))), column<Change>('changes', say(language, 'field'), x => x.changes.length || null), when<Change>('savedAt', c.savedAt, x => x.savedAt)]}>
    {x => <ChangeItem row={x} {...view}/>}</PageOf>
}
function Impacts(view: View & { page: Page<Impact> }) {
  const { c, language, page } = view, kind = (x: Impact) => kindText(language, c, x.kind)
  return <PageOf {...view} id="regulatory-impact-list" label={c.record} rowKey={x => x.kind + x.id + x.upstreamKind + x.upstreamId + x.pinnedRevision} rowLabel={x => [kind(x), x.label].filter(Boolean).join(' · ')}
    columns={[column<Impact>('kind', c.change, kind, undefined, true, page.items), column<Impact>('label', c.record, x => x.label), column<Impact>('upstream', say(language, 'SOURCE'), x => kindText(language, c, x.upstreamKind)),
      column<Impact>('revision', fill(c.revision, { number: '' }).trim(), x => fill(c.pinned, { pinned: x.pinnedRevision, current: x.currentRevision }))]}>
    {x => <ImpactItem row={x} {...view}/>}</PageOf>
}
function Radars(view: View & { page: Page<Radar> }) {
  const { c, language, page } = view, kind = (x: Radar) => kindText(language, c, x.kind)
  return <PageOf {...view} id="regulatory-radar-list" label={c.record} rowKey={x => x.kind + x.id} rowLabel={x => [kind(x), x.label].filter(Boolean).join(' · ')}
    columns={[column<Radar>('kind', c.change, kind, undefined, true, page.items), column<Radar>('label', c.record, x => x.label), column<Radar>('state', view.t.status, x => x.state && lifecycleText(language, x.state), x => x.state && mark(lifecycleText(language, x.state))),
      when<Radar>('effective', say(language, 'effectiveDate'), x => x.effectiveDate), when<Radar>('savedAt', c.savedAt, x => x.savedAt)]}>
    {x => <RadarItem row={x} {...view}/>}</PageOf>
}
function Reasons(view: View & { page: Page<Reason> }) {
  const { c, language, page } = view
  return <PageOf {...view} id="regulatory-reasons-list" label={say(language, 'APPLICABILITY')} rowKey={x => x.ruleId + x.revision} rowLabel={x => x.label ?? c.kind_RULE}
    columns={[column<Reason>('label', c.kind_RULE, x => x.label ?? c.kind_RULE), column<Reason>('result', c.ruleResult, x => stateText(view, x.result), x => mark(stateText(view, x.result), x.result === 'REVIEW_REQUIRED'), true, page.items),
      column<Reason>('revision', fill(c.revision, { number: '' }).trim(), x => x.revision), column<Reason>('criteria', c.criteria, x => x.factors.length)]}>
    {x => <ReasonItem row={x} {...view}/>}</PageOf>
}
const controlState = (c: Copy, language: Locale, state: string) => pick(c, 'cs_' + state) ?? sharedOr(language, state) ?? state
const controlCheck = ({ t, c }: Pick<View, 't' | 'c'>, value: string) => value === 'REVIEW_REQUIRED' ? t.val_REVIEW_REQUIRED : pick(c, 'ctl_' + value) ?? value
function Controls(view: View & { page: Page<Control> }) {
  const { c, language, page } = view, title = (x: Control) => presentTitle(x.title) ?? say(language, 'missing')
  return <PageOf {...view} id="regulatory-controls-list" label={say(language, 'CONTROL')} rowKey={x => x.id} rowLabel={title}
    columns={[column<Control>('title', say(language, 'CONTROL'), title), column<Control>('state', view.t.status, x => controlState(c, language, x.state), x => mark(controlState(c, language, x.state)), true, page.items),
      column<Control>('verification', say(language, 'verificationPolicy'), x => controlCheck(view, x.verification), x => mark(controlCheck(view, x.verification)), true, page.items), column<Control>('frequency', say(language, 'frequency'), x => x.frequency ?? say(language, 'missing')),
      column<Control>('evidence', c.evidenceCount, x => x.evidence), when<Control>('verifiedAt', c.lastVerified, x => x.lastVerifiedAt)]}>
    {x => <li><ControlFacts control={x} {...view}/></li>}</PageOf>
}
function Gates(view: View & { page: Page<Gate> }) {
  const { c, language, page } = view, title = (x: Gate) => x.label ?? say(language, 'REQUIREMENT')
  return <PageOf {...view} id="regulatory-gates-list" label={c.openSteps} rowKey={x => x.requirementId + (x.control?.id ?? '')} rowLabel={title}
    columns={[column<Gate>('label', say(language, 'REQUIREMENT'), title), column<Gate>('family', c.family, x => familyText(c, x.family), undefined, true, page.items), column<Gate>('clause', c.clause, x => x.clause ?? c.clauseUnknown), column<Gate>('applicability', say(language, 'APPLICABILITY'), x => stateText(view, x.applicability)),
      column<Gate>('steps', c.openSteps, x => x.openSteps.map(s => c[`step_${s}`]).join(' · ') || c.noOpenStep)]}>
    {x => <GateItem row={x} {...view}/>}</PageOf>
}
function Rules(view: View & { page: Page<RuleRow> }) {
  const { c, language, page } = view, title = (x: RuleRow) => ruleTitle(language, x) ?? c.kind_RULE, qualified = (x: RuleRow) => x.qualification ? lifecycleText(language, x.qualification) : c.gap_QUALIFICATION_NOT_RECORDED
  return <PageOf {...view} id="regulatory-rules-list" label={c.kind_RULE} rowKey={x => x.id} rowLabel={title}
    columns={[column<RuleRow>('title', c.kind_RULE, title), column<RuleRow>('qualification', c.lifecycle, qualified, x => <>{mark(qualified(x))}{x.exampleOnly && <> {mark(c.exampleOnly, true)}</>}</>, true, page.items), column<RuleRow>('effective', say(language, 'effectiveDate'), x => x.effectiveFrom, x => x.effectiveFrom && <><DateTimeText value={x.effectiveFrom} language={language}/> → <DateTimeText value={x.effectiveTo} language={language}/></>),
      column<RuleRow>('result', c.ruleResult, x => x.state === 'READABLE' ? stateText(view, x.result!) : c[`rule_${x.state}`]), column<RuleRow>('revision', fill(c.revision, { number: '' }).trim(), x => x.revision), when<RuleRow>('savedAt', c.savedAt, x => x.savedAt)]}>
    {x => <RuleItem row={x} {...view}/>}</PageOf>
}
// The registers stay the only place where a source or requirement is written.
function EmptyRegister({ list, c, language, onNavigate }: View & { list: 'requirements' | 'sources' }) {
  return <><p role="status">{c.empty}</p><Button variant="outline" onClick={() => onNavigate('/app/' + list)}>{localizedTuple(lensLabels[list], language, 1)}</Button></>
}

function Item({ label, children }: { label: string; children: ReactNode }) { return <div><dt>{label}</dt><dd>{children}</dd></div> }
function Saved({ row, c }: { row: { revision: number; savedAt: string }; c: Copy }) {
  return <p className="technical-note">{fill(c.revision, { number: row.revision })} · {c.savedAt}: <DateTimeText value={row.savedAt}/></p>
}

function RequirementRow({ row: r, ...view }: View & { row: Requirement }) {
  const { c, t, language, onNavigate } = view, value = (v: Declared) => declaredText(view, v), source = r.source
  return <li data-testid="regulatory-requirement" data-status={r.status}>
    <Button variant="link" onClick={() => onNavigate(r.href)}>{value(r.instrument)}</Button>
    <div className="technical-status"><Badge tone="neutral">{lifecycleText(language, r.lifecycle)}</Badge><Badge tone={r.status === 'REVIEW_REQUIRED' || r.status === 'UNBOUND' ? 'warning' : 'neutral'} data-state={r.status}>{stateText(view, r.status)}</Badge></div>
    <p className="technical-note">{familyText(c, r.family)} · {c.clause}: {r.clause ?? c.clauseUnknown} · {say(language, 'amendment')}: {value(r.amendment)} · {say(language, 'effectiveDate')}: <DateTimeText value={value(r.effectiveDate)} language={language}/></p>
    {r.gaps.length > 0 && <p className="technical-note">{c.gaps}: {r.gaps.map(g => pick(c, 'gap_' + g) ?? g).join(' · ')}</p>}
    <details open><summary>{c.details}</summary>
      <dl className="command-facts">
        <Item label={say(language, 'SOURCE')}>{source ? <><Button variant="link" onClick={() => onNavigate(source.href)}>{value(source.title)}</Button><br/>{value(source.authority)} · {value(source.locator)}<br/>
          {fill(c.pinned, { pinned: source.revision, current: source.currentRevision ?? t.unknown })}</> : say(language, 'missing')}</Item>
        <Item label={c.lifecycle}>{lifecycleText(language, r.lifecycle)} · <SystemValue value={r.lifecycleBasis}/></Item>
        <Item label={say(language, 'declaration')}>{value(r.declaration)}</Item>
        <Item label={say(language, 'APPLICABILITY')}>{stateText(view, r.applicability)}</Item>
        {r.missingInputs.length > 0 && <Item label={c.missingInputs}>{r.missingInputs.map(x => <code key={x}>{x} </code>)}</Item>}
        <Item label={c.record}><SystemValue value={r.id}/></Item>
      </dl>
      <Saved row={r} c={c}/>
      {r.controls.map(x => <ControlFacts key={x.id} control={x} {...view}/>)}
      {r.controlCount > r.controls.length && <p className="technical-note">{fill(c.moreControls, { shown: r.controls.length, total: r.controlCount })}</p>}
    </details>
  </li>
}

function ControlFacts({ control: x, c, t, language }: View & { control: Control }) {
  const missing = say(language, 'missing')
  return <section className="technical-panel" data-testid="regulatory-control" data-verification={x.verification}><h3>{say(language, 'CONTROL')}: {presentTitle(x.title) ?? missing}</h3>
    <div className="technical-status"><Badge tone="neutral">{pick(c, 'cs_' + x.state) ?? sharedOr(language, x.state) ?? x.state}</Badge><Badge tone="neutral">{x.verification === 'REVIEW_REQUIRED' ? t.val_REVIEW_REQUIRED : pick(c, 'ctl_' + x.verification)}</Badge></div>
    <dl className="command-facts">
      <Item label={t.owner}>{x.ownerRecorded ? c.ownerRecorded : missing}</Item>
      <Item label={say(language, 'frequency')}>{x.frequency ?? missing}</Item>
      <Item label={say(language, 'evidencePolicy')}>{x.evidencePolicy ?? missing}</Item>
      <Item label={say(language, 'verificationPolicy')}>{x.verificationPolicy ?? missing}</Item>
      <Item label={c.evidenceCount}>{x.evidence}</Item>
      <Item label={c.lastVerified}>{x.lastVerifiedAt ? <DateTimeText value={x.lastVerifiedAt}/> : t.val_NOT_RECORDED}</Item>
      <Item label={c.effectiveness}>{x.effectiveness === 'UNKNOWN' ? t.unknown : x.effectiveness}</Item>
    </dl></section>
}

function SourceItem({ row: s, ...view }: View & { row: SourceRow }) {
  const { c, t, data, language, onNavigate } = view, value = (v: Declared) => declaredText(view, v)
  return <li data-testid="regulatory-source">
    <Button variant="link" onClick={() => onNavigate(s.href)}>{value(s.title)}</Button>
    <div className="technical-status"><Badge tone="neutral">{lifecycleText(language, s.lifecycle)}</Badge></div>
    <dl className="command-facts">
      <Item label={say(language, 'authority')}>{value(s.authority)}</Item>
      <Item label={say(language, 'locator')}>{value(s.locator)}</Item>
      <Item label={say(language, 'amendment')}>{value(s.amendment)}</Item>
      <Item label={say(language, 'effectiveDate')}><DateTimeText value={value(s.effectiveDate)} language={language}/></Item>
      <Item label={c.uses}>{fill(c.usesText, { requirements: s.requirements, outdated: s.outdatedRequirements, rules: s.rules })}</Item>
      <Item label={c.lifecycle}><SystemValue value={s.lifecycleBasis}/></Item>
    </dl>
    <Saved row={s} c={c}/>
    {data.screenId !== 'regulatory-corpus' && <Button variant="outline" size="sm" onClick={() => onNavigate(`/app/regulatory-versioning?source=${s.id}`)}>{c.openVersions}</Button>}
    {s.observedAt.state !== 'Known' ? null : <p className="technical-note">{t.asOf}: {s.observedAt.value}</p>}
  </li>
}

function PlanSources({ rows, c, language }: View & { rows: PlanSource[] }) {
  return <section className="technical-panel" aria-labelledby="regulatory-plan"><h2 id="regulatory-plan">{c.planSources}</h2><AboutNote><p>{c.planNote}</p></AboutNote>
    <div className="analytics-table" tabIndex={0} role="region" aria-labelledby="regulatory-plan"><table>
      <thead><tr><th scope="col">{say(language, 'SOURCE')}</th><th scope="col">{say(language, 'instrument')}</th><th scope="col">{say(language, 'authority')}</th><th scope="col">{say(language, 'locator')}</th></tr></thead>
      <tbody>{rows.map(s => <tr key={s.code}><th scope="row">{s.code}</th><td>{s.instrument}</td><td>{s.owner}</td><td><span className="technical-text">{s.url}</span></td></tr>)}</tbody></table></div></section>
}

function ChangeItem({ row: x, ...view }: View & { row: Change }) {
  const { c, language, onNavigate } = view, href = x.href, label = [pick(c, 'kind_' + x.kind) ?? x.kind, x.label].filter(Boolean).join(' · ')
  const register = x.kind === 'SOURCE_REVISION' || x.kind === 'REQUIREMENT_REVISION'
  return <li data-testid="regulatory-change" data-kind={x.kind}>
    {href ? <Button variant="link" onClick={() => onNavigate(href)}>{label}</Button> : <strong>{label}</strong>}
    {x.state && <div className="technical-status"><Badge tone="neutral">{lifecycleText(language, x.state)}</Badge></div>}
    <Saved row={x} c={c}/>
    {/* DESIGN-D5-20261206 (Karsilastirma.dc.html): the saved field changes of this revision side by side. Only recorded fields are
        listed; an unknown value on either side is "not comparable", never "same". */}
    {register && x.revision > 1 && (!x.changes.length ? <p className="technical-note">{c.noFieldChange}</p> : <DiffColumns label={label} toggle={false} fieldHeader={say(language, 'field')}
      leftHeader={`${say(language, 'before')} · ${fill(c.revision, { number: x.revision - 1 })}`} rightHeader={`${c.after} · ${fill(c.revision, { number: x.revision })}`}
      rows={x.changes.map(f => ({ id: f.field, label: sharedOr(language, f.field) ?? f.field, left: declaredText(view, f.before), right: declaredText(view, f.after),
        status: f.before.state !== 'Known' && f.after.state !== 'Known' || f.before.state === 'Unknown' || f.after.state === 'Unknown' ? 'unknown' : f.before.state !== 'Known' ? 'added' : f.after.state !== 'Known' ? 'removed' : f.before.value === f.after.value ? 'same' : 'changed' }))}/>)}
  </li>
}

const kindText = (language: Locale, c: Copy, kind: string) => pick(c, 'kind_' + kind) ?? sharedOr(language, kind) ?? kind
function ImpactItem({ row: x, c, language, onNavigate }: View & { row: Impact }) {
  const href = x.href, label = [kindText(language, c, x.kind), x.label].filter(Boolean).join(' · ')
  return <li data-testid="regulatory-impact" data-kind={x.kind}>
    {href ? <Button variant="link" onClick={() => onNavigate(href)}>{label}</Button> : <strong>{label}</strong>}
    <p className="technical-note">{kindText(language, c, x.upstreamKind)} · {fill(c.pinned, { pinned: x.pinnedRevision, current: x.currentRevision })}</p>
    <p className="technical-note"><SystemValue value={x.id}/></p></li>
}

function RadarItem({ row: x, c, language, onNavigate }: View & { row: Radar }) {
  const href = x.href, label = [kindText(language, c, x.kind), x.label].filter(Boolean).join(' · ')
  return <li data-testid="regulatory-radar" data-kind={x.kind}>
    {href ? <Button variant="link" onClick={() => onNavigate(href)}>{label}</Button> : <strong>{label}</strong>}
    {x.state && <div className="technical-status"><Badge tone="neutral">{lifecycleText(language, x.state)}</Badge></div>}
    {x.effectiveDate && <p>{say(language, 'effectiveDate')}: <DateTimeText value={x.effectiveDate}/></p>}
    <p className="technical-note">{c.savedAt}: <DateTimeText value={x.savedAt}/></p></li>
}

// The compared fields of the recorded evaluation. The value of a vessel fact stays on the vessel profile.
function ReasonItem({ row: x, ...view }: View & { row: Reason }) {
  const { c, t, language, onNavigate } = view, href = x.href, label = x.label ?? c.kind_RULE
  return <li data-testid="regulatory-reason" data-result={x.result}>
    {href ? <Button variant="link" onClick={() => onNavigate(href)}>{label}</Button> : <strong>{label}</strong>}
    <div className="technical-status"><Badge tone={x.result === 'REVIEW_REQUIRED' ? 'warning' : 'neutral'}>{stateText(view, x.result)}</Badge></div>
    <p className="technical-note">{fill(c.revision, { number: x.revision })} · <SystemValue value={x.ruleId}/></p>
    {x.factors.length > 0 && <div className="analytics-table" tabIndex={0} role="region" aria-label={c.criteria}><table>
      <thead><tr><th scope="col">{say(language, 'field')}</th><th scope="col">{c.operator}</th><th scope="col">{t.status}</th></tr></thead>
      <tbody>{x.factors.map((f, index) => <tr key={f.path + index} data-truth={f.truth}><th scope="row"><SystemValue value={[f.path, f.field].filter(Boolean).join(' · ')}/></th><td><SystemValue value={f.operator ?? '—'}/></td>
        <td>{f.truth === 'UNKNOWN' ? t.unknown : c[`truth_${f.truth}`]} · <SystemValue value={f.reason}/></td></tr>)}</tbody></table></div>}
    {x.blockers.length > 0 && <ul className="technical-note">{x.blockers.map(b => <li key={b}><SystemValue value={b}/></li>)}</ul>}
  </li>
}

function GateItem({ row: x, ...view }: View & { row: Gate }) {
  const { c, language, onNavigate } = view
  return <li data-testid="regulatory-gate" data-steps={x.openSteps.length}>
    <Button variant="link" onClick={() => onNavigate(x.href)}>{x.label ?? say(language, 'REQUIREMENT')}</Button>
    <p className="technical-note">{familyText(c, x.family)} · {c.clause}: {x.clause ?? c.clauseUnknown} · {stateText(view, x.applicability)}</p>
    {!x.openSteps.length ? <p>{c.noOpenStep}</p> : <ul>{x.openSteps.map(s => <li key={s}><Badge tone="warning" data-state={s}>{c[`step_${s}`]}</Badge></li>)}</ul>}
    {x.control && <details open><summary>{say(language, 'CONTROL')}: {presentTitle(x.control.title) ?? say(language, 'missing')}</summary><ControlFacts control={x.control} {...view}/></details>}
  </li>
}

// Saved criteria as codes and values. Changing, reviewing or testing a rule is the work of the owning screens.
function RuleItem({ row: x, ...view }: View & { row: RuleRow }) {
  const { c, language, onNavigate } = view, href = x.href, title = language === 'tr' ? x.titleTr ?? x.titleEn : x.titleEn ?? x.titleTr, label = [title, x.label].filter(Boolean).join(' · ') || c.kind_RULE
  const table = (name: string, rows: Criterion[]) => rows.length > 0 && <div className="analytics-table" tabIndex={0} role="region" aria-label={name}><table><caption>{name}</caption>
    <thead><tr><th scope="col">{say(language, 'field')}</th><th scope="col">{c.operator}</th><th scope="col">{c.declared}</th></tr></thead>
    <tbody>{rows.map((r, index) => <tr key={r.path + index}><th scope="row"><SystemValue value={[r.path, r.field].filter(Boolean).join(' · ')}/></th><td><SystemValue value={r.operator}/></td><td>{r.value ?? '—'}</td></tr>)}</tbody></table></div>
  return <li data-testid="regulatory-rule" data-state={x.state}>
    {href ? <Button variant="link" onClick={() => onNavigate(href)}>{label}</Button> : <strong>{label}</strong>}
    <div className="technical-status"><Badge tone="neutral">{x.qualification ? lifecycleText(language, x.qualification) : c.gap_QUALIFICATION_NOT_RECORDED}</Badge>{x.exampleOnly && <Badge tone="warning">{c.exampleOnly}</Badge>}
      {x.reviewStatus === 'BLOCKED_SOURCE_ADMISSION' && <Badge tone="warning">{c.review_BLOCKED_SOURCE_ADMISSION}</Badge>}</div>
    {x.state !== 'READABLE' ? <p role="status">{c[`rule_${x.state}`]}</p> : <>
      <p className="technical-note">{say(language, 'effectiveDate')}: <DateTimeText value={x.effectiveFrom} language={language}/> → <DateTimeText value={x.effectiveTo} language={language}/> · {c.ruleResult}: {stateText(view, x.result!)}</p>
      {table(c.scope, x.scope)}{table(c.criteria, x.criteria)}</>}
    <Saved row={x} c={c}/>
  </li>
}

// PO6-D: the common regulatory schema as the standard grid. A field the product does not store, or reads per requirement, is not counted.
function SchemaTable({ rows, c, t, language }: View & { rows: SchemaField[] }) {
  const [open, setOpen] = useState<string | null>(null), picked = rows.find(f => f.key === open)
  const owner = (key: string) => pick(c, 'own_' + key) ?? (key === 'VESSEL_PROFILE' ? c.profile : sharedOr(language, key)) ?? key
  const fieldName = (f: SchemaField) => sharedOr(language, f.key) ?? f.key
  const counted = (f: SchemaField) => f.known !== null
  const notCounted = (f: SchemaField) => f.owner === 'NOT_STORED' ? c.own_NOT_STORED : c.perRecord
  const count = (key: 'known' | 'unknown' | 'missing', header: string): GridColumn<SchemaField> => ({ key, header, align: 'end', sortable: true, value: f => f[key],
    cell: f => counted(f) ? f[key] : <span data-state="UNKNOWN">{notCounted(f)}</span>, text: f => counted(f) ? String(f[key]) : notCounted(f) })
  const owners = [...new Set(rows.map(f => f.owner))]
  const columns: GridColumn<SchemaField>[] = [
    { key: 'field', header: say(language, 'field'), value: fieldName, sortable: true, keep: true, cell: f => <>{fieldName(f)}{fieldName(f) !== f.key && <span className="definition-grid__meta"><SystemValue value={f.key}/></span>}</> },
    { key: 'owner', header: c.owner, value: f => f.owner, cell: f => owner(f.owner), text: f => owner(f.owner), sortable: true, filter: { kind: 'select', options: owners.map(o => ({ value: o, label: owner(o) })) } },
    count('known', c.declared), count('unknown', t.unknown), count('missing', say(language, 'missing'))]
  return <section className="technical-panel" aria-labelledby="regulatory-schema" data-testid="regulatory-schema"><h2 id="regulatory-schema">{say(language, 'field')}</h2>
    <ListGrid id="regulatory-schema-grid" label={say(language, 'field')} language={language} rows={rows} columns={columns} rowKey={f => f.key} rowLabel={fieldName} emptyText={c.empty}
      exportName="regulatory-schema" onOpen={f => setOpen(f.key)} openOnClick activeKey={open}
      panel={picked ? <DefinitionPanel key={open} title={fieldName(picked)} eyebrow={say(language, 'field')} language={language} onClose={() => setOpen(null)} testId="regulatory-schema-record">
        <dl className="command-facts"><div><dt>{say(language, 'field')}</dt><dd><SystemValue value={picked.key}/></dd></div><div><dt>{c.owner}</dt><dd>{owner(picked.owner)}</dd></div>
          {counted(picked) ? <><div><dt>{c.declared}</dt><dd>{picked.known}</dd></div><div><dt>{t.unknown}</dt><dd>{picked.unknown}</dd></div><div><dt>{say(language, 'missing')}</dt><dd>{picked.missing}</dd></div></>
            : <div><dt>{c.declared}</dt><dd data-state="UNKNOWN">{notCounted(picked)}</dd></div>}</dl>
      </DefinitionPanel> : null}/></section>
}
