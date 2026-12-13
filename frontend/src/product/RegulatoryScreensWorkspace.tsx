import { useCallback, useState, type FormEvent, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy, localizedText, localizedTuple } from '../i18n/messages'
import { AnalyticsShell, fill, useAnalyticsLocation, type AnalyticsCopy } from './AnalyticsShell'
import { EnterpriseField, EnterprisePagination } from './EnterprisePatterns'
import { familyFilters, readRegulatoryRoute, readRegulatoryScreen, regulatoryHref, regulatoryScreens, type Assessment, type Change, type Control, type Count, type Coverage, type Criterion, type Declared, type Fact, type Gate, type Impact,
  type Page, type PlanSource, type Radar, type Reason, type RegulatoryRoute, type RegulatoryScreen, type Requirement, type RuleRow, type SchemaField, type SourceRow, type Summary } from './regulatory-screens-api'
import { lensLabels } from './workspace-lens-api'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { DiffColumns, MatrixLegend } from '../components/insights'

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

type View = { data: RegulatoryScreen; route: RegulatoryRoute; t: AnalyticsCopy; c: Copy; language: Locale; onNavigate: (href: string) => void }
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

function Screen(view: View) {
  const { data, route, t, c, language, onNavigate } = view, sections = regulatoryScreens[data.screenId].sections
  const vesselScreen = sections.some(s => ['SUMMARY', 'COVERAGE', 'REQUIREMENTS', 'IMPACT', 'REASONS', 'CONTROLS', 'GATES'].includes(s))
  return <>
    <p className="technical-note">{t.asOf}: <DateTimeText value={data.asOf}/></p>
    <p className="technical-banner">{c.notice}</p>
    {data.truncated && <p className="technical-banner" role="status">{c.truncated}</p>}
    <Filters {...view} vesselScreen={vesselScreen}/>
    {vesselScreen && <AssessmentPanel assessment={data.assessment} {...view}/>}
    {data.profile && <Profile facts={data.profile} {...view}/>}
    {data.summary && <SummaryPanel summary={data.summary} {...view}/>}
    {data.coverage && <CoverageTable rows={data.coverage} {...view}/>}
    {data.requirements && <section className="technical-panel" aria-labelledby="regulatory-requirements"><h2 id="regulatory-requirements">{say(language, 'requirements')}</h2>
      <PageOf page={data.requirements} {...view} empty={<EmptyRegister list="requirements" {...view}/>}>{items => items.map(r => <RequirementRow key={r.id} row={r} {...view}/>)}</PageOf></section>}
    {data.sources && <section className="technical-panel" aria-labelledby="regulatory-sources"><h2 id="regulatory-sources">{localizedTuple(lensLabels.sources, language, 1)}</h2><p className="technical-note">{c.sourceNote}</p>
      <PageOf page={data.sources} {...view} empty={<EmptyRegister list="sources" {...view}/>}>{items => items.map(s => <SourceItem key={s.id} row={s} {...view}/>)}</PageOf></section>}
    {data.plan && <PlanSources rows={data.plan} {...view}/>}
    {data.schema && <SchemaTable rows={data.schema} {...view}/>}
    {data.ruleRowsWithheld && <p role="status">{c.ruleRowsWithheld}</p>}
    {data.changes && <section className="technical-panel" aria-labelledby="regulatory-changes"><h2 id="regulatory-changes">{c.change}</h2>
      {route.source && <Button variant="outline" size="sm" onClick={() => onNavigate(regulatoryHref(route, { source: null }))}>{c.allSources}</Button>}
      <PageOf page={data.changes} {...view}>{items => items.map(x => <ChangeItem key={x.kind + x.id + x.revision} row={x} {...view}/>)}</PageOf></section>}
    {data.impact && <section className="technical-panel" aria-labelledby="regulatory-impact"><h2 id="regulatory-impact">{c.record}</h2><p className="technical-note">{c.impactNote}</p>
      <PageOf page={data.impact} {...view}>{items => items.map(x => <ImpactItem key={x.kind + x.id + x.upstreamKind + x.upstreamId + x.pinnedRevision} row={x} {...view}/>)}</PageOf></section>}
    {data.radar && <section className="technical-panel" aria-labelledby="regulatory-radar"><h2 id="regulatory-radar">{c.record}</h2><p className="technical-note">{c.radarNote}</p>
      <PageOf page={data.radar} {...view}>{items => items.map(x => <RadarItem key={x.kind + x.id} row={x} {...view}/>)}</PageOf></section>}
    {data.reasons && <section className="technical-panel" aria-labelledby="regulatory-reasons"><h2 id="regulatory-reasons">{say(language, 'APPLICABILITY')}</h2>
      <PageOf page={data.reasons} {...view}>{items => items.map(x => <ReasonItem key={x.ruleId + x.revision} row={x} {...view}/>)}</PageOf></section>}
    {data.controls && <section className="technical-panel" aria-labelledby="regulatory-controls"><h2 id="regulatory-controls">{say(language, 'CONTROL')}</h2>
      <PageOf page={data.controls} {...view}>{items => items.map(x => <li key={x.id}><ControlFacts control={x} {...view}/></li>)}</PageOf></section>}
    {data.gates && <section className="technical-panel" aria-labelledby="regulatory-gates"><h2 id="regulatory-gates">{c.openSteps}</h2><p className="technical-note">{c.gateNote}</p>
      <PageOf page={data.gates} {...view}>{items => items.map(x => <GateItem key={x.requirementId + (x.control?.id ?? '')} row={x} {...view}/>)}</PageOf></section>}
    {sections.includes('RULES') && <section className="technical-panel" aria-labelledby="regulatory-rules"><h2 id="regulatory-rules">{c.kind_RULE}</h2>
      {!data.rules ? <p role="status">{c.rulesWithheld}</p> : <PageOf page={data.rules} {...view}>{items => items.map(x => <RuleItem key={x.id} row={x} {...view}/>)}</PageOf>}</section>}
  </>
}

function Filters({ data, route, t, c, language, onNavigate, vesselScreen }: View & { vesselScreen: boolean }) {
  const [query, setQuery] = useState(route.query), { sections, family } = regulatoryScreens[data.screenId]
  const rows = sections.includes('REQUIREMENTS') || sections.includes('COVERAGE'), searchable = rows || data.sources !== null
  const submit = (event: FormEvent) => { event.preventDefault(); onNavigate(regulatoryHref(route, { query: query.trim() })) }
  return <form className="technical-filters" onSubmit={submit}>
    {vesselScreen && <EnterpriseField label={t.vessel} htmlFor="regulatory-vessel"><select id="regulatory-vessel" value={route.vessel ?? ''} onChange={e => onNavigate(regulatoryHref(route, { vessel: e.target.value || null }))}>
      <option value="">{c.noVessel}</option>{data.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></EnterpriseField>}
    {rows && !family && <EnterpriseField label={c.family} htmlFor="regulatory-family"><select id="regulatory-family" value={route.family ?? ''} onChange={e => onNavigate(regulatoryHref(route, { family: e.target.value || null }))}>
      <option value="">{c.allFamilies}</option>{familyFilters.map(f => <option key={f} value={f}>{familyText(c, f)}</option>)}</select></EnterpriseField>}
    {searchable && <><EnterpriseField label={say(language, 'search')} htmlFor="regulatory-query"><input id="regulatory-query" type="search" maxLength={100} value={query} onChange={e => setQuery(e.target.value)}/></EnterpriseField>
      <Button type="submit" variant="outline">{t.apply}</Button></>}
    {(route.query || route.family) && <Button type="button" variant="ghost" onClick={() => onNavigate(regulatoryHref(route, { query: '', family: null }))}>{t.clear}</Button>}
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

function CoverageTable({ rows, ...view }: View & { rows: Coverage[] }) {
  const { c, language } = view
  return <section className="technical-panel" aria-labelledby="regulatory-coverage"><h2 id="regulatory-coverage">{c.planned}</h2><p className="technical-note">{c.planNote}</p>
    {/* DESIGN-D5-20261206 (Matris.dc.html): sticky header row and first column; a clause without a record is a dashed unknown cell. */}
    {!rows.length ? <p role="status">{c.empty}</p> : <><MatrixLegend states={['unknown']}/><div className="analytics-table matrix-sticky" tabIndex={0} role="region" aria-labelledby="regulatory-coverage"><table>
      <thead><tr><th scope="col">{c.clause}</th><th scope="col">{c.planned}</th><th scope="col">{c.recorded}</th><th scope="col">{say(language, 'APPLICABILITY')}</th></tr></thead>
      <tbody>{rows.map(r => <tr key={r.family + (r.clause ?? '')} data-family={r.family}>
        <th scope="row">{familyText(c, r.family)} {r.clause ?? (r.family === 'OTHER' || r.family === 'UNDECLARED' ? '' : `· ${c.clauseUnknown}`)}</th>
        <td>{!r.planned.length ? c.noPlan : r.planned.map(p => <details key={p.id}><summary>{p.id} · {p.topic}</summary>
          <dl><dt>{c.planControl}</dt><dd>{p.control}</dd><dt>{c.planEvidence}</dt><dd>{p.evidence}</dd><dt>{c.planGate}</dt><dd>{p.gate}</dd></dl><p className="technical-note"><SystemValue value={p.locator}/></p></details>)}</td>
        <td data-state={r.recorded ? 'VALUE' : 'UNKNOWN'}>{!r.recorded ? c.noneRecorded : <><strong>{r.recorded}</strong><ul className="technical-note">{r.lifecycle.map(x => <li key={x.key}>{lifecycleText(language, x.key)}: {x.count}</li>)}</ul></>}</td>
        <td data-state={r.applicability?.length ? 'VALUE' : 'UNKNOWN'}>{r.applicability === null ? stateText(view, view.data.assessment.state) : !r.applicability.length ? '—' :
          <ul className="technical-note">{[...r.applicability, ...r.binding ?? []].map(x => <li key={x.key}>{stateText(view, x.key)}: {x.count}</li>)}</ul>}</td>
      </tr>)}</tbody></table></div></>}</section>
}

// `empty` replaces the generic empty text when the owning register can receive the first record.
function PageOf<T>({ page, children, empty, route, c, t, onNavigate }: View & { page: Page<T>; children: (items: T[]) => ReactNode; empty?: ReactNode }) {
  return <>
    {!page.items.length ? empty ?? <p role="status">{c.empty}</p> : <ul className="technical-list">{children(page.items)}</ul>}
    {(page.offset > 0 || page.hasMore) && <EnterprisePagination label={c.record} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
      onPrevious={() => onNavigate(regulatoryHref(route, { offset: Math.max(0, page.offset - page.limit) }))} onNext={() => onNavigate(regulatoryHref(route, { offset: page.offset + page.limit }))}>
      {page.items.length > 0 && fill(c.pageSummary, { first: page.offset + 1, last: page.offset + page.items.length })}</EnterprisePagination>}
  </>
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
    <p className="technical-note">{familyText(c, r.family)} · {c.clause}: {r.clause ?? c.clauseUnknown} · {say(language, 'amendment')}: {value(r.amendment)} · {say(language, 'effectiveDate')}: {value(r.effectiveDate)}</p>
    {r.gaps.length > 0 && <p className="technical-note">{c.gaps}: {r.gaps.map(g => pick(c, 'gap_' + g) ?? g).join(' · ')}</p>}
    <details open={view.data.screenId === 'regulatory-trace'}><summary>{c.details}</summary>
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
      <Item label={say(language, 'effectiveDate')}>{value(s.effectiveDate)}</Item>
      <Item label={c.uses}>{fill(c.usesText, { requirements: s.requirements, outdated: s.outdatedRequirements, rules: s.rules })}</Item>
      <Item label={c.lifecycle}><SystemValue value={s.lifecycleBasis}/></Item>
    </dl>
    <Saved row={s} c={c}/>
    {data.screenId !== 'regulatory-corpus' && <Button variant="outline" size="sm" onClick={() => onNavigate(`/app/regulatory-versioning?source=${s.id}`)}>{c.openVersions}</Button>}
    {s.observedAt.state !== 'Known' ? null : <p className="technical-note">{t.asOf}: {s.observedAt.value}</p>}
  </li>
}

function PlanSources({ rows, c, language }: View & { rows: PlanSource[] }) {
  return <section className="technical-panel" aria-labelledby="regulatory-plan"><h2 id="regulatory-plan">{c.planSources}</h2><p className="technical-note">{c.planNote}</p>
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
    {x.control && <details><summary>{say(language, 'CONTROL')}: {presentTitle(x.control.title) ?? say(language, 'missing')}</summary><ControlFacts control={x.control} {...view}/></details>}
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
      <p className="technical-note">{say(language, 'effectiveDate')}: {x.effectiveFrom} → {x.effectiveTo ?? '—'} · {c.ruleResult}: {stateText(view, x.result!)}</p>
      {table(c.scope, x.scope)}{table(c.criteria, x.criteria)}</>}
    <Saved row={x} c={c}/>
  </li>
}

function SchemaTable({ rows, c, t, language }: View & { rows: SchemaField[] }) {
  const owner = (key: string) => pick(c, 'own_' + key) ?? (key === 'VESSEL_PROFILE' ? c.profile : sharedOr(language, key)) ?? key
  return <section className="technical-panel" aria-labelledby="regulatory-schema"><h2 id="regulatory-schema">{say(language, 'field')}</h2>
    <div className="analytics-table" tabIndex={0} role="region" aria-labelledby="regulatory-schema"><table>
      <thead><tr><th scope="col">{say(language, 'field')}</th><th scope="col">{c.owner}</th><th scope="col">{c.declared}</th><th scope="col">{t.unknown}</th><th scope="col">{say(language, 'missing')}</th></tr></thead>
      <tbody>{rows.map(f => <tr key={f.key} data-owner={f.owner}><th scope="row"><SystemValue value={f.key}/></th><td>{owner(f.owner)}</td>
        {f.known === null ? <td colSpan={3} data-state="UNKNOWN">{f.owner === 'NOT_STORED' ? c.own_NOT_STORED : c.perRecord}</td> : <><td>{f.known}</td><td>{f.unknown}</td><td>{f.missing}</td></>}</tr>)}</tbody></table></div></section>
}
