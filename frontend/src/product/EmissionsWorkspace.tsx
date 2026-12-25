import { useCallback, useEffect, useId, useMemo, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { DateTimeText } from '../components/DateTimeText'
import { BarList, ChartCard } from '../components/insights/chart-card'
import { FormActionBar, type GridColumn } from '../components/patterns'
import { SegmentedControl } from '../components/patterns/SegmentedControl'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import type { Session } from './api'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader } from './EnterprisePatterns'
import { emissionApi, emptyReport, fuels, reportReasoned, reportStates, scopes, type Allocation, type CostFigures, type Figure, type FuelSwitch, type Quantity, type Report, type ReportContent, type ReportRow, type Scenario, type ScenarioInput, type Summary, type Waste } from './emission-api'
import { useOffline, usePageRoute } from './follow-up-view'
import { Facts, hrCopy, HrNotice, HrState, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import { opener, RecordGrid, savedColumn } from './OperationRecordGrids'
import { RecordHead } from './OperationRecordView'
import { recordHref, recordListHref, recordPageRoute, type RecordMode } from './operation-record-route'
import { PersonRef } from './person-directory'
import { Choice, DateInput, StepForm, TextInput } from './record-form'
import { useSession } from './record-session'
import { CheckedForm } from './checked-form'

// NP-05: energy and emissions of a vessel. The fuel reports of every vessel come first; with a vessel chosen, the year figures (CII, EEOI, EU ETS,
// FuelEU) and the waste balance from the record books. Every figure shows its state: UNKNOWN has no number, a ship that is not rated has no rating.
// The figures are the company's own calculation; they are no verified emissions report and no rating of an administration.
const copy = localizedCopy('Emission_tsx_copy')
const base = '/app/emissions', screen = 'emissions', inside = /^\/app\/emissions\/?(?:\?|$)/
const readRoute = (location: { pathname: string; search: string }) => recordPageRoute(screen, location)
type Words = (key: string) => string
// An unknown code stays visible as the code itself.
const wordsOf = (language: Locale): Words => key => (copy[language] as Record<string, string>)[key] ?? key.replace(/^[a-z]+_/, '')
const refusals = (language: Locale): HrCopy => ({ ...hrCopy[language], ...Object.fromEntries(Object.entries(copy[language]).filter(([k]) => k.startsWith('code_') || k.startsWith('mi_')).map(([k, v]) => [k.replace(/^mi_/, 'f_'), v])) })
// Only a final figure may look final: a provisional one is a warning, never a success.
const tones: Readonly<Record<string, BadgeTone>> = { SUBMITTED: 'info', VERIFIED: 'success', KNOWN: 'info', PROVISIONAL: 'warning', FINAL: 'info', RETURNED: 'warning', UNKNOWN: 'unknown', NOT_APPLICABLE: 'neutral', A: 'success', B: 'success', C: 'info', D: 'warning', E: 'danger' }
const Mark = ({ w, state, prefix = 'st_' }: { w: Words; state: string; prefix?: string }) => <Badge tone={tones[state] ?? 'neutral'} data-status={state}>{w(prefix + state)}</Badge>
const format = (language: Locale, value: number, digits = 2) => new Intl.NumberFormat(language, { maximumFractionDigits: digits }).format(value)
const reasonsText = (w: Words, reasons: readonly string[]) => reasons.map(r => w('why_' + r)).join(' · ')
/** A figure as text: a number with its unit, or the state and why. */
const figureText = (language: Locale, w: Words, f: Figure, unit: string, digits = 2) => f.value !== null && (f.state === 'KNOWN' || f.state === 'PROVISIONAL')
  ? `${format(language, f.value, digits)} ${unit}`.trim() + (f.state === 'PROVISIONAL' ? ` (${w('st_PROVISIONAL')})` : '') : w('st_' + f.state)
const utcInput = (iso: string | null) => iso ? iso.slice(0, 16) : ''
const fromUtcInput = (value: string) => value ? `${value}:00Z` : null

export function EmissionsWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = copy[language], w = wordsOf(language), t = hrCopy[language], offline = useOffline(), user = useSession()
  const [route, go] = usePageRoute(inside, readRoute)
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="emissions-main"/>
    <main id="emissions-main" tabIndex={-1} className="record-page" data-testid="emissions">
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={c.intro}/>
      <p role="note" className="technical-note">{c.boundary}</p>{offline && <p role="status" data-state="OFFLINE">{t.offline}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={t.notFound}/>
        : route.record && route.vessel ? <ReportPage key={route.record} language={language} w={w} user={user} offline={offline} vessel={route.vessel} record={route.record} mode={route.mode} go={go}/>
        : <Overview language={language} w={w} vessel={route.vessel} go={go}/>}
    </main>
  </div>
}

type View = 'figures' | 'cost' | 'reports' | 'waste'
function Overview({ language, w, vessel, go }: { language: Locale; w: Words; vessel: string | null; go: (href: string) => void }) {
  const [view, setView] = useState<View>(vessel ? 'figures' : 'reports')
  const shown: View = vessel ? view : 'reports'
  return <>
    {vessel ? <SegmentedControl label={w('view')} value={shown} onChange={setView} options={(['figures', 'cost', 'reports', 'waste'] as const).map(value => ({ value, label: w('v_' + value) }))}/>
      : <p role="note" data-state="NO_VESSEL">{w('chooseVessel')}</p>}
    {shown === 'figures' && vessel && <Figures language={language} w={w} vessel={vessel}/>}
    {shown === 'cost' && vessel && <CostView language={language} w={w} vessel={vessel}/>}
    {shown === 'reports' && <ReportList language={language} w={w} vessel={vessel} go={go}/>}
    {shown === 'waste' && vessel && <WasteView language={language} w={w} vessel={vessel}/>}
  </>
}

function ReportList({ language, w, vessel, go }: { language: Locale; w: Words; vessel: string | null; go: (href: string) => void }) {
  const t = hrCopy[language], open = opener(base, go)
  const columns = useMemo<GridColumn<ReportRow>[]>(() => {
    const x = wordsOf(language), none = hrCopy[language].notRecorded
    return [
      { key: 'period', header: x('period'), value: r => r.startAt ?? '', cell: r => r.startAt ? <><DateTimeText value={r.startAt}/> – {r.endAt ? <DateTimeText value={r.endAt}/> : none}</> : none, sortable: true },
      { key: 'state', header: x('status'), value: r => r.state, cell: r => <Mark w={x} state={r.state}/>, sortable: true, filter: { kind: 'select', options: reportStates.map(value => ({ value, label: x('st_' + value) })) } },
      { key: 'scope', header: x('scope'), value: r => r.scope ?? '', cell: r => r.scope ? x('sc_' + r.scope) : none, sortable: true },
      { key: 'route', header: x('route'), value: r => `${r.fromPort ?? ''} ${r.toPort ?? ''}`, cell: r => r.fromPort || r.toPort ? <bdi>{r.fromPort ?? none} → {r.toPort ?? none}</bdi> : none },
      { key: 'missing', header: x('missing'), value: r => r.missingCount, cell: r => r.missingCount, sortable: true, align: 'end' }, savedColumn(language)]
  }, [language])
  return <RecordGrid id={screen} label={w('reports')} language={language} vessel={vessel} load={emissionApi.reports} columns={columns} open={open} rowLabel={r => `${r.vesselCode} · ${r.startAt ?? t.notRecorded}`} emptyText={t.empty}
    onVessel={v => go(`${base}?vessel=${v}`)} commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') }]}/>
}

function Figures({ language, w, vessel }: { language: Locale; w: Words; vessel: string }) {
  const t = hrCopy[language], now = new Date().getUTCFullYear(), [year, setYear] = useState(now), [reload, setReload] = useState(0)
  const data = useHrData<Summary>(`summary:${vessel}:${year}:${reload}`, signal => emissionApi.summary(vessel, year, signal)), s = data.data
  const years = Array.from({ length: Math.max(1, now - 2019 + 1) }, (_, i) => String(now - i))
  if (data.loading || data.error || !s) return <HrState t={t} loading={data.loading} error={data.error} retry={() => setReload(n => n + 1)}/>
  const f = (x: Figure, unit: string, digits = 2) => figureText(language, w, x, unit, digits)
  const why = (x: Figure) => x.reasons.length > 0 ? <small data-reasons={x.reasons.join(' ')}>{reasonsText(w, x.reasons)}</small> : null
  const missingSets = s.sets.filter(x => x.id === null)
  const bars = s.totals.fuels.map(x => ({ id: x.fuel, label: w('fu_' + x.fuel), name: w('fu_' + x.fuel), value: x.mass.value, text: f(x.mass, 't', 3), state: x.mass.value !== null ? 'value' as const : 'unknown' as const }))
  return <section aria-label={w('v_figures')} data-testid="emission-figures">
    <div className="entry-form__columns"><Choice label={w('year')} value={String(year)} onChange={v => setYear(Number(v ?? now))} empty={String(now)} options={years.map(y => [y, y])}/></div>
    <Facts items={[[w('vesselKind'), w('k_' + s.facts.kind)], [w('shipType'), s.facts.shipType ? w('ty_' + s.facts.shipType) : w('st_UNKNOWN')], [w('grossTonnage'), s.facts.grossTonnage === null ? w('st_UNKNOWN') : format(language, s.facts.grossTonnage, 0)],
      [w('coverage'), s.coverage.fullYear ? w('fullYear') : s.coverage.coveredUntil ? <span key="c">{w('coveredUntil')} <DateTimeText value={s.coverage.coveredUntil}/></span> : w('notCovered')], [w('reports'), `${s.coverage.reports} (${w('unverified')}: ${s.coverage.unverified})`]]}/>
    {missingSets.length > 0 && <p role="note" data-state="NO_APPROVED_SET">{w('noApprovedSet')}: {missingSets.map(x => w('kind_' + x.kind)).join(', ')}</p>}
    {s.coverage.gaps.length > 0 && <p role="note" data-state="COVERAGE_GAP">{w('gapHint')} ({s.coverage.gaps.length})</p>}
    <p role="status" data-testid="emission-finality" data-finality={s.finality}>{w('finality')}: <Mark w={w} state={s.finality} prefix="fin_"/>{s.finalityReasons.length > 0 && <small> {reasonsText(w, s.finalityReasons)}</small>}</p>
    {s.coverage.tail && <p role="note" data-state="YEAR_TO_DATE">{w('tailHint')} <DateTimeText value={s.coverage.tail.from}/></p>}
    {s.coverage.unverified > 0 && <p role="note" data-state="PROVISIONAL">{w('provisional')}</p>}
    <ChartCard title={w('fuelUse')} data-testid="emission-fuel-chart" note={`${w('co2')}: ${f(s.totals.co2, 't', 3)}`} chart={bars.length === 0 ? <p>{t.none}</p> : <BarList label={w('fuelUse')} items={bars}/>}
      table={<table className="ir-table"><thead><tr><th scope="col">{w('fuel')}</th><th scope="col">{w('mass')}</th></tr></thead><tbody>{s.totals.fuels.map(x => <tr key={x.fuel}><td>{w('fu_' + x.fuel)}</td><td>{f(x.mass, 't', 3)} {why(x.mass)}</td></tr>)}</tbody></table>}/>
    <dl className="record-facts" data-testid="emission-totals"><dt>{w('co2')}</dt><dd>{f(s.totals.co2, 't', 3)} {why(s.totals.co2)}</dd><dt>{w('distance')}</dt><dd>{f(s.totals.distance, 'nm', 1)} {why(s.totals.distance)}</dd>
      <dt>{w('transportWork')}</dt><dd>{f(s.totals.transportWork, 't·nm', 0)} {why(s.totals.transportWork)}</dd></dl>
    <section aria-label="CII" data-testid="emission-cii" data-applicability={s.cii.applicability}><h2>CII</h2>
      {s.cii.applicability !== 'APPLICABLE' ? <p><Mark w={w} state={s.cii.applicability}/> {reasonsText(w, s.cii.applicabilityReasons)}</p> : <>
        <p>{w('rating')}: {s.cii.rating ? <Mark w={w} state={s.cii.rating} prefix="r_"/> : <Mark w={w} state="UNKNOWN"/>} {s.cii.reasons.length > 0 && <small>{reasonsText(w, s.cii.reasons)}</small>}</p>
        <dl className="record-facts"><dt>{w('attained')}</dt><dd>{f(s.cii.attained, 'g/(t·nm)', 4)}</dd><dt>{w('required')}</dt><dd>{f(s.cii.required, 'g/(t·nm)', 4)}</dd>
          <dt>{w('reference')}</dt><dd>{f(s.cii.reference, '', 4)}</dd><dt>{w('reduction')}</dt><dd>{f(s.cii.reductionFactor, '%', 3)}</dd>
          {s.cii.capacity !== null && <><dt>{w('capacity')}</dt><dd>{format(language, s.cii.capacity, 0)} {s.cii.metric}</dd></>}</dl></>}</section>
    <section aria-label="EEOI" data-testid="emission-eeoi"><h2>EEOI</h2><p>{f(s.eeoi, 'g/(t·nm)', 4)} {why(s.eeoi)}</p></section>
    <section aria-label="EU ETS" data-testid="emission-ets" data-applicability={s.ets.applicability}><h2>EU ETS</h2>
      {s.ets.applicability !== 'APPLICABLE' ? <p><Mark w={w} state={s.ets.applicability}/> {reasonsText(w, s.ets.applicabilityReasons)}</p>
        : <dl className="record-facts"><dt>{w('etsEmissions')}</dt><dd>{f(s.ets.emissions, 't CO2e', 1)} {why(s.ets.emissions)}</dd><dt>{w('surrenderShare')}</dt><dd>{f(s.ets.surrenderShare, '%', 0)}</dd>
          <dt>{w('surrender')}</dt><dd>{f(s.ets.surrender, 'EUA', 1)} {why(s.ets.surrender)}</dd><dt>{w('nonCo2')}</dt><dd>{s.ets.nonCo2Included ? w('yes') : w('no')}</dd></dl>}</section>
    <section aria-label="FuelEU Maritime" data-testid="emission-fueleu" data-applicability={s.fuelEu.applicability}><h2>FuelEU Maritime</h2>
      {s.fuelEu.applicability !== 'APPLICABLE' ? <p><Mark w={w} state={s.fuelEu.applicability}/> {reasonsText(w, s.fuelEu.applicabilityReasons)}</p>
        : <dl className="record-facts"><dt>{w('energy')}</dt><dd>{f(s.fuelEu.energy, 'MJ', 0)} {why(s.fuelEu.energy)}</dd><dt>{w('intensity')}</dt><dd>{f(s.fuelEu.intensity, 'gCO2e/MJ', 4)}</dd>
          <dt>{w('target')}</dt><dd>{f(s.fuelEu.target, 'gCO2e/MJ', 4)}</dd><dt>{w('balance')}</dt><dd>{f(s.fuelEu.balance, 'gCO2e', 0)}</dd><dt>{w('penalty')}</dt><dd>{f(s.fuelEu.penalty, 'EUR', 2)} {why(s.fuelEu.penalty)}</dd></dl>}</section>
    <section aria-label={w('limits')}><h3>{w('limits')}</h3><ul>{s.limits.map(l => <li key={l} data-limit={l}>{w('lim_' + l)}</li>)}</ul></section>
  </section>
}

// RAD-013 / RAD-014: the cost of the year by an assumed EUA price, a fuel switch at the same energy and the split by a contract share. The server stores
// nothing; the inputs live in this view only. Every unknown stays unknown with its reason, and a hint is decision support, never a decision.
const noScenario: ScenarioInput = { switches: [], euaPriceEur: null, chartererEtsPct: null, chartererFuelEuPct: null }
function CostView({ language, w, vessel }: { language: Locale; w: Words; vessel: string }) {
  const t = hrCopy[language], now = new Date().getUTCFullYear(), [year, setYear] = useState(now), [draft, setDraft] = useState<ScenarioInput>(noScenario)
  const [asked, setAsked] = useState<{ input: ScenarioInput; n: number }>({ input: noScenario, n: 0 })
  const key = `cost:${vessel}:${year}:${asked.n}`
  const data = useHrData<Scenario>(key, signal => emissionApi.scenario(vessel, year, asked.input, signal)), x = data.data
  const years = Array.from({ length: Math.max(1, now - 2019 + 1) }, (_, i) => String(now - i))
  const set = (next: Partial<ScenarioInput>) => setDraft(old => ({ ...old, ...next }))
  const change = (i: number, next: Partial<FuelSwitch>) => set({ switches: draft.switches.map((s, k) => k === i ? { ...s, ...next } : s) })
  const used = new Set(draft.switches.map(s => s.from)), free = fuels.filter(f => !used.has(f))
  const complete = draft.switches.every(s => s.from !== s.to && s.percent > 0 && s.percent <= 100)
  const why = (r: string) => { const [code, fuel] = r.split(':'); return fuel ? `${w('why_' + code)} ${w('fu_' + fuel)}` : w('why_' + code) }
  const fig = (f: Figure, unit: string, digits = 2) => <span data-state={f.state} data-reasons={f.reasons.join(' ') || undefined}>{figureText(language, w, f, unit, digits)}
    {f.reasons.length > 0 && f.state !== 'KNOWN' && <small> {f.reasons.map(why).join(' · ')}</small>}</span>
  const rating = (c: CostFigures) => c.ciiRating ? <Mark w={w} state={c.ciiRating} prefix="r_"/> : <Mark w={w} state="UNKNOWN"/>
  const rows: [string, (c: CostFigures) => ReactNode, Figure | null][] = x ? [
    ['rowEtsSurrender', c => fig(c.etsSurrender, 'EUA', 1), null], ['rowEtsCost', c => fig(c.etsCost, 'EUR'), x.delta.etsCost],
    ['rowFuelEuIntensity', c => fig(c.fuelEuIntensity, 'gCO2e/MJ', 4), null], ['rowFuelEuBalance', c => fig(c.fuelEuBalance, 'gCO2e', 0), x.delta.fuelEuBalance],
    ['rowFuelEuPenalty', c => fig(c.fuelEuPenalty, 'EUR'), x.delta.fuelEuPenalty], ['rowTotal', c => fig(c.total, 'EUR'), x.delta.total],
    ['rowCo2', c => fig(c.co2, 't', 1), x.delta.co2], ['rowCiiRating', rating, null]] : []
  const split = (a: Allocation, label: string) => <tr key={label}><th scope="row">{w(label)}</th><td>{fig(a.ownerEts, 'EUR')}</td><td>{fig(a.chartererEts, 'EUR')}</td><td>{fig(a.ownerFuelEu, 'EUR')}</td>
    <td>{fig(a.chartererFuelEu, 'EUR')}</td><td>{fig(a.ownerTotal, 'EUR')}</td><td>{fig(a.chartererTotal, 'EUR')}</td></tr>
  return <section aria-label={w('v_cost')} data-testid="emission-cost">
    <p role="note">{w('costIntro')}</p>
    <form className="entry-form" data-testid="emission-cost-form" onSubmit={e => { e.preventDefault(); if (complete) setAsked(a => ({ input: draft, n: a.n + 1 })) }}>
      <div className="entry-form__columns">
        <Choice label={w('year')} value={String(year)} onChange={v => setYear(Number(v ?? now))} empty={String(now)} options={years.map(y => [y, y])}/>
        <NumberInput label={w('euaPrice')} value={draft.euaPriceEur} onChange={v => set({ euaPriceEur: v })}/>
        <NumberInput label={w('chartererEts')} value={draft.chartererEtsPct} onChange={v => set({ chartererEtsPct: v === null ? null : Math.min(100, v) })}/>
        <NumberInput label={w('chartererFuelEu')} value={draft.chartererFuelEuPct} onChange={v => set({ chartererFuelEuPct: v === null ? null : Math.min(100, v) })}/>
      </div>
      <fieldset><legend>{w('switches')}</legend>
        {draft.switches.map((s, i) => <div key={i} className="entry-form__columns" data-testid="emission-switch">
          <Choice label={w('switchFrom')} value={s.from} onChange={v => v && change(i, { from: v })} empty={w('switchFrom')} options={fuels.filter(f => f === s.from || !used.has(f)).map(f => [f, w('fu_' + f)])}/>
          <Choice label={w('switchTo')} value={s.to} onChange={v => v && change(i, { to: v })} empty={w('switchTo')} options={fuels.filter(f => f !== s.from).map(f => [f, w('fu_' + f)])}/>
          <NumberInput label={w('switchPct')} value={s.percent} onChange={v => change(i, { percent: v ?? 0 })}/>
          <Button type="button" variant="outline" onClick={() => set({ switches: draft.switches.filter((_, k) => k !== i) })}>{w('removeSwitch')}</Button>
        </div>)}
        {draft.switches.length < 5 && free.length > 0 && <Button type="button" variant="outline" onClick={() => set({ switches: [...draft.switches, { from: free[0], to: free[0] === 'LNG' ? 'MDO_MGO' : 'LNG', percent: 10 }] })}>{w('addSwitch')}</Button>}
      </fieldset>
      <Button type="submit" disabled={!complete}>{w('calculate')}</Button>
    </form>
    {data.loading || data.error || !x ? <HrState t={t} loading={data.loading} error={data.error} retry={() => setAsked(a => ({ ...a, n: a.n + 1 }))}/> : <>
      <p role="status" data-testid="emission-cost-finality" data-finality={x.finality}>{w('finality')}: <Mark w={w} state={x.finality} prefix="fin_"/>{x.finalityReasons.length > 0 && <small> {reasonsText(w, x.finalityReasons)}</small>}</p>
      <div className="record-scroll" role="region" aria-label={w('v_cost')} tabIndex={0}><table className="ir-table" data-testid="emission-cost-table">
        <thead><tr><th scope="col">{w('colItem')}</th><th scope="col">{w('colBaseline')}</th><th scope="col">{w('colScenario')}</th><th scope="col">{w('colDelta')}</th></tr></thead>
        <tbody>{rows.map(([k, cell, delta]) => <tr key={k} data-row={k}><th scope="row">{w(k)}</th><td>{cell(x.baseline)}</td><td>{cell(x.scenario)}</td><td>{delta ? fig(delta, k === 'rowCo2' ? 't' : k === 'rowFuelEuBalance' ? 'gCO2e' : 'EUR', k === 'rowFuelEuBalance' ? 0 : 2) : '—'}</td></tr>)}</tbody></table></div>
      <h3>{w('allocation')}</h3>
      <div className="record-scroll" role="region" aria-label={w('allocation')} tabIndex={0}><table className="ir-table" data-testid="emission-cost-split">
        <thead><tr><th scope="col">{w('colItem')}</th><th scope="col">{w('owner')} · ETS</th><th scope="col">{w('charterer')} · ETS</th><th scope="col">{w('owner')} · FuelEU</th><th scope="col">{w('charterer')} · FuelEU</th>
          <th scope="col">{w('owner')} · {w('rowTotal')}</th><th scope="col">{w('charterer')} · {w('rowTotal')}</th></tr></thead>
        <tbody>{split(x.baselineAllocation, 'colBaseline')}{split(x.scenarioAllocation, 'colScenario')}</tbody></table></div>
      {x.hints.length > 0 && <section aria-label={w('hints')} data-testid="emission-cost-hints"><h3>{w('hints')}</h3><p role="note">{w('hintNote')}</p><ul>{x.hints.map(h => <li key={h} data-hint={h}>{w('hint_' + h)}</li>)}</ul></section>}
      <section aria-label={w('assumptions')}><h3>{w('assumptions')}</h3><ul>{x.assumptions.map(a => <li key={a} data-assumption={a}>{w('as_' + a)}</li>)}</ul></section>
      <section aria-label={w('limits')}><h3>{w('limits')}</h3><ul>{x.limits.map(l => <li key={l} data-limit={l}>{w('lim_' + l)}</li>)}</ul></section>
    </>}
  </section>
}

function WasteView({ language, w, vessel }: { language: Locale; w: Words; vessel: string }) {
  const t = hrCopy[language], today = new Date().toISOString().slice(0, 10), [from, setFrom] = useState(`${today.slice(0, 4)}-01-01`), [to, setTo] = useState(today), [reload, setReload] = useState(0)
  const data = useHrData<Waste>(`waste:${vessel}:${from}:${to}:${reload}`, signal => emissionApi.waste(vessel, from, to, signal)), x = data.data
  const q = (v: Quantity) => v.state === 'KNOWN' ? `${v.quantity} ${v.unit ?? ''}`.trim() : <span data-state={v.state} title={reasonsText(w, v.reasons)}>{w('st_' + v.state)}</span>
  const record = (id: string) => { const r = x?.records.find(l => l.id === id); return <li key={id}>{r?.kind ? w('book_' + r.kind) : w('unavailable')} {r?.occurredAt && <DateTimeText value={r.occurredAt}/>} {r && <Mark w={w} state={r.state} prefix="rs_"/>}</li> }
  return <section aria-label={w('v_waste')} data-testid="emission-waste">
    <div className="entry-form__columns"><DateInput label={w('from')} value={from} onChange={v => v && setFrom(v)} max={to}/><DateInput label={w('to')} value={to} onChange={v => v && setTo(v)} min={from}/></div>
    {data.loading || data.error || !x ? <HrState t={t} loading={data.loading} error={data.error} retry={() => setReload(n => n + 1)}/> : <>
      {x.pending > 0 && <p role="note" data-state="PENDING">{w('pendingRecords')}: {x.pending}</p>}
      {x.soundingGaps.length > 0 && <section role="note" aria-label={w('soundingGaps')} data-testid="emission-sounding-gaps"><h3>{w('soundingGaps')}</h3>
        <ul>{x.soundingGaps.map(g => <li key={g.tankId} data-tank={g.tankId}><bdi>{g.label}</bdi>: {g.missing.map(m => w('sg_' + m)).join(', ')}</li>)}</ul></section>}
      <h2>{w('epi')}</h2>
      <div className="record-scroll" role="region" aria-label={w('epi')} tabIndex={0}><table className="ir-table" data-testid="emission-epi"><thead><tr><th scope="col">{w('stream')}</th><th scope="col">{w('measure')}</th><th scope="col">{w('quantity')}</th><th scope="col">{w('records')}</th></tr></thead>
        <tbody>{x.epi.map(e => <tr key={e.stream + e.measure} data-measure={e.measure}><td>{e.stream.startsWith('GARBAGE:') ? `${w('stream_GARBAGE')} ${e.stream.slice(8)}` : w('stream_' + e.stream)}</td><td>{w('m_' + e.measure)}</td>
          <td>{q(e.quantity)} {!e.verified && <Badge tone="warning">{w('unverified')}</Badge>}</td><td><details><summary>{e.records.length}</summary><ul>{e.records.map(record)}</ul></details></td></tr>)}</tbody></table></div>
      <h2>{w('tanks')}</h2>{x.tanks.length === 0 ? <p>{t.none}</p> :
      <div className="record-scroll" role="region" aria-label={w('tanks')} tabIndex={0}><table className="ir-table" data-testid="emission-tanks"><thead><tr>{['tank', 'opening', 'generatedTank', 'landed', 'incinerated', 'transferred', 'closing'].map(k => <th key={k} scope="col">{w(k)}</th>)}</tr></thead>
        <tbody>{x.tanks.map(k => <tr key={k.tankId}><td><bdi>{k.label}</bdi> {!k.verified && <Badge tone="warning">{w('unverified')}</Badge>}</td><td>{q(k.opening)}</td><td>{q(k.generated)}</td><td>{q(k.landed)}</td><td>{q(k.incinerated)}</td><td>{q(k.transferred)}</td><td>{q(k.closing)}</td></tr>)}</tbody></table></div>}
    </>}
  </section>
}

type PageProps = { language: Locale; w: Words; user: Session | null; offline: boolean; vessel: string; record: string; mode: RecordMode; go: (href: string) => void }
function ReportPage({ language, w, user, offline, vessel, record, mode, go }: PageProps) {
  const t = useMemo(() => refusals(language), [language]), fresh = record === 'new', [reload, setReload] = useState(0), again = () => setReload(n => n + 1)
  const data = useHrData<Report | null>(`${record}:${reload}`, signal => fresh ? Promise.resolve(null) : emissionApi.report(vessel, record, signal)), report = data.data
  const href = (id: string, next: RecordMode = 'view') => recordHref(base, window.location.search, vessel, id, next), back = recordListHref(base, window.location.search)
  const done = useCallback((id: string, to?: (id: string) => string) => { setReload(n => n + 1); if (to) go(to(id)) }, [go, setReload])
  const cmd = useHrCommand(user, offline, done, emissionApi.sendReport), disabled = offline || cmd.busy
  if (!fresh && (data.loading || data.error)) return <><RecordHead language={language} nav={{ back, go }} title={w('report')}/><HrState t={t} loading={data.loading} error={data.error} retry={again}/></>
  const editing = fresh || mode === 'edit' && report?.canSave === true
  return <article aria-label={w('report')}>
    <RecordHead language={language} nav={{ back, go }} title={<>{w('report')}{report && <> · <bdi>{report.vesselCode}</bdi></>}</>} badges={report && <Mark w={w} state={report.state}/>} edit={!editing && report?.canSave ? () => go(href(report.id, 'edit')) : null}/>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={again}/>
    {editing ? <ReportForm key={report?.version ?? 'new'} w={w} report={report} disabled={disabled} onCancel={() => go(report ? href(report.id) : back)} onSave={content => void cmd.run(report ? emissionApi.saveReport(report, content) : emissionApi.createReport(vessel, content), id => href(id))}/>
      : report && <ReportView language={language} w={w} t={t} report={report} disabled={disabled} self={user?.actorId ?? null} run={c => void cmd.run(c)}/>}
  </article>
}

function ReportView({ language, w, t, report, disabled, self, run }: { language: Locale; w: Words; t: HrCopy; report: Report; disabled: boolean; self: string | null; run: (command: ReturnType<typeof emissionApi.stepReport>) => void }) {
  const c = report.content, person = (id: string) => <PersonRef id={id} self={self} locale={language}/>
  const value = (v: ReportContent['distance'], unit: string) => v === null ? t.notRecorded : v.state === 'Known' && v.value !== null ? `${format(language, v.value, 3)} ${unit}` : `${w('st_UNKNOWN')}${v.reason ? ` · ${v.reason}` : ''}`
  return <>
    <Facts items={[[t.f_vesselId, <bdi key="v">{report.vesselCode} · {report.vesselName}</bdi>], [w('period'), c.startAt ? <span key="p"><DateTimeText value={c.startAt}/> – {c.endAt ? <DateTimeText value={c.endAt}/> : t.notRecorded}</span> : t.notRecorded],
      [w('scope'), c.scope ? w('sc_' + c.scope) : t.notRecorded], [w('route'), `${c.fromPort ?? t.notRecorded} → ${c.toPort ?? t.notRecorded}`], [w('distance'), value(c.distance, 'nm')], [w('cargo'), value(c.cargo, 't')],
      [w('createdBy'), <span key="c">{person(report.createdBy)} · <DateTimeText value={report.createdAt}/></span>], ...(report.verifiedBy ? [[w('verifiedBy'), <span key="vb">{person(report.verifiedBy)} · {report.verifiedAt && <DateTimeText value={report.verifiedAt}/>}</span>] as [string, ReactNode]] : [])]}/>
    {report.missing.length > 0 && <section aria-label={w('missing')} data-testid="emission-report-missing"><h3>{w('missing')}</h3><ul>{report.missing.map(m => <li key={m} data-missing={m}>{w('mi_' + m)}</li>)}</ul></section>}
    {report.steps.map(s => <StepForm key={s + report.version} name={s} label={w('a_' + s)} note={s === 'SUBMIT' ? w('submitHint') : s === 'VERIFY' ? w('verifyHint') : undefined} reason={reportReasoned.includes(s) ? t.f_reason : null} reasonHint={t.reasonHint}
      disabled={disabled} blocked={s === 'SUBMIT' && report.missing.length > 0} onRun={reason => run(emissionApi.stepReport(report, s, reason))}/>)}
    <section aria-label={w('fuelUse')}><h3>{w('fuelUse')}</h3>{c.fuels.length === 0 ? <p>{t.none}</p> : <ul className="record-list">{c.fuels.map((f, i) => <li key={f.fuel + i}>{w('fu_' + f.fuel)}: {f.state === 'Known' && f.mass !== null ? `${format(language, f.mass, 3)} t` : `${w('st_UNKNOWN')}${f.reason ? ` · ${f.reason}` : ''}`}</li>)}</ul>}</section>
    <section aria-label={w('records')}><h3>{w('records')}</h3>{report.records.length === 0 ? <p>{t.none}</p> : <ul className="record-list">{report.records.map(r => <li key={r.id} data-record={r.state}>{r.kind ? w('book_' + r.kind) : w('unavailable')} {r.occurredAt && <DateTimeText value={r.occurredAt}/>}</li>)}</ul>}</section>
    {c.note && <p className="record-text">{c.note}</p>}
    <details><summary>{w('history')}</summary><ul className="record-list">{report.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · {person(h.actorId)} · <DateTimeText value={h.savedAt}/>{h.reason && <p className="record-text">{h.reason}</p>}</li>)}</ul></details>
  </>
}

function NumberInput({ label, value, onChange, disabled, unit }: { label: string; value: number | null; onChange: (value: number | null) => void; disabled?: boolean; unit?: string }) {
  const id = useId()
  return <EnterpriseField label={unit ? `${label} (${unit})` : label} htmlFor={id}><input id={id} type="number" inputMode="decimal" min={0} step="any" value={value ?? ''} disabled={disabled}
    onChange={e => { const n = e.target.value === '' ? null : Number(e.target.value); onChange(n !== null && Number.isFinite(n) ? n : null) }}/></EnterpriseField>
}
/** A quantity that is known with its number, or unknown with the reason; an empty number is never sent as zero. */
function Known({ w, label, unit, value, onChange, disabled }: { w: Words; label: string; unit: string; value: ReportContent['distance']; onChange: (v: ReportContent['distance']) => void; disabled: boolean }) {
  const state = value?.state ?? null
  return <fieldset disabled={disabled}><legend>{label}</legend><div className="entry-form__columns">
    <Choice label={w('knowledge')} value={state} onChange={s => onChange(s === null ? null : { state: s as 'Known' | 'Unknown', value: s === 'Known' ? value?.value ?? null : null, reason: s === 'Unknown' ? value?.reason ?? null : null })} empty={w('notEntered')} options={[['Known', w('known')], ['Unknown', w('st_UNKNOWN')]]}/>
    {state === 'Known' && <NumberInput label={label} unit={unit} value={value?.value ?? null} onChange={v => onChange({ state: 'Known', value: v, reason: null })}/>}
    {state === 'Unknown' && <TextInput label={w('unknownReason')} value={value?.reason ?? null} onChange={r => onChange({ state: 'Unknown', value: null, reason: r })} max={1000}/>}</div></fieldset>
}

function ReportForm({ w, report, disabled, onCancel, onSave }: { w: Words; report: Report | null; disabled: boolean; onCancel: () => void; onSave: (content: ReportContent) => void }) {
  const [v, setV] = useState<ReportContent>(report?.content ?? emptyReport), set = (next: Partial<ReportContent>) => setV(old => ({ ...old, ...next }))
  const fuel = (i: number, next: Partial<ReportContent['fuels'][number]>) => set({ fuels: v.fuels.map((f, k) => k === i ? { ...f, ...next } : f) })
  // UXF-10: a draft may stay incomplete (POL-DEFAULT-01); Save names only what is not valid (a number out of range, a half-typed time) and sends nothing then.
  return <CheckedForm className="entry-form" aria-label={w('report')} onSubmit={e => { e.preventDefault(); onSave(v) }}>
    <p role="note">{w('formHint')}</p>
    <div className="entry-form__columns">
      <EnterpriseField label={`${w('startAt')} (UTC)`} htmlFor="emission-start"><input id="emission-start" type="datetime-local" value={utcInput(v.startAt)} disabled={disabled} onChange={e => set({ startAt: fromUtcInput(e.target.value) })}/></EnterpriseField>
      <EnterpriseField label={`${w('endAt')} (UTC)`} htmlFor="emission-end"><input id="emission-end" type="datetime-local" value={utcInput(v.endAt)} disabled={disabled} onChange={e => set({ endAt: fromUtcInput(e.target.value) })}/></EnterpriseField></div>
    <div className="entry-form__columns"><Choice label={w('scope')} value={v.scope} onChange={scope => set({ scope })} empty={w('notEntered')} disabled={disabled} options={scopes.map(s => [s, w('sc_' + s)])}/>
      {v.scope === 'UNKNOWN' && <TextInput label={w('unknownReason')} value={v.scopeReason} onChange={scopeReason => set({ scopeReason })} max={1000} disabled={disabled}/>}</div>
    <div className="entry-form__columns"><TextInput label={w('fromPort')} value={v.fromPort} onChange={fromPort => set({ fromPort })} max={200} disabled={disabled}/><TextInput label={w('toPort')} value={v.toPort} onChange={toPort => set({ toPort })} max={200} disabled={disabled}/></div>
    <Known w={w} label={w('distance')} unit="nm" value={v.distance} onChange={distance => set({ distance })} disabled={disabled}/>
    <Known w={w} label={w('cargo')} unit="t" value={v.cargo} onChange={cargo => set({ cargo })} disabled={disabled}/>
    <fieldset disabled={disabled} data-testid="emission-fuels"><legend>{w('fuelUse')}</legend>
      {v.fuels.map((f, i) => <div key={i} className="entry-form__columns" data-fuel={f.fuel}>
        <Choice label={w('fuel')} value={f.fuel} onChange={x => x && fuel(i, { fuel: x })} empty={w('notEntered')} options={fuels.map(x => [x, w('fu_' + x)])}/>
        <Choice label={w('knowledge')} value={f.state} onChange={s => s && fuel(i, { state: s as 'Known' | 'Unknown', mass: s === 'Known' ? f.mass : null, reason: s === 'Unknown' ? f.reason : null })} empty={w('notEntered')} options={[['Known', w('known')], ['Unknown', w('st_UNKNOWN')]]}/>
        {f.state === 'Known' ? <NumberInput label={w('mass')} unit="t" value={f.mass} onChange={mass => fuel(i, { mass })}/> : <TextInput label={w('unknownReason')} value={f.reason} onChange={reason => fuel(i, { reason })} max={1000}/>}
        <Button type="button" size="sm" variant="outline" onClick={() => set({ fuels: v.fuels.filter((_, k) => k !== i) })}>{w('remove')}</Button></div>)}
      <EnterpriseActions aria-label={w('fuelUse')}><Button type="button" size="sm" variant="outline" disabled={v.fuels.length >= 20} onClick={() => set({ fuels: [...v.fuels, { fuel: 'HFO', state: 'Known', mass: null, reason: null }] })}>{w('addFuel')}</Button></EnterpriseActions>
    </fieldset>
    <TextInput label={w('note')} value={v.note} onChange={note => set({ note })} area disabled={disabled}/>
    {/* PO UAT 23.12.2026: the standard bar "Cancel · Save", a direct child of the form, at its bottom right and fixed to the window. */}
    <FormActionBar label={w('report')} onCancel={onCancel} saveDisabled={disabled}/>
  </CheckedForm>
}
