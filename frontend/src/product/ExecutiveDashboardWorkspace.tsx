import { useCallback, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { analyticsApi, type AnalyticsVessel, type ExecutiveDashboard, type Indicator } from './analytics-api'
import { AnalyticsShell, fill, metricText, noRecords, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { ChartCard } from '../components/insights'
import { EnterpriseField } from './EnterprisePatterns'
import { isGuid } from './identifiers'
import { DateTimeText } from '../components/DateTimeText'

// SCREENS-REPORTS, 13.05 screen 4 (executive-dashboard). Server-computed indicators over operational records.
// No target, threshold, score or ranking: vessels keep code order and colour never carries a verdict.
export function readDashboardRoute(href: string): { vessel: string | null; invalid: boolean } {
  const url = new URL(href, window.location.origin), p = url.searchParams, vessel = p.get('vessel')
  const invalid = !/^\/app\/executive-dashboard\/?$/.test(url.pathname) || [...p.keys()].some(k => k !== 'vessel') || p.getAll('vessel').length > 1 || vessel !== null && !isGuid(vessel)
  return { vessel: invalid ? null : vessel?.toLowerCase() ?? null, invalid }
}
export function indicatorHref(metricId: string, vessel: string): string | null {
  switch (metricId) {
    case 'technical.defects.open': return `/app/defects/${vessel}`
    case 'technical.work_orders.open': return `/app/work-order-center/${vessel}`
    case 'technical.spares.low_stock': return `/app/critical-spares/${vessel}`
    case 'certificates.vessel.expired': case 'certificates.vessel.due_30d': return `/app/certificate-command-center/${vessel}`
    case 'safety.events.open': case 'safety.actions.overdue': return `/app/safety-events?vessel=${vessel}`
    case 'tug.jobs.open': return `/app/tug-job-board?vessel=${vessel}`
    default: return null
  }
}

export function ExecutiveDashboardWorkspace() {
  const [href, navigate] = useAnalyticsLocation('/app/executive-dashboard')
  const { vessel, invalid } = readDashboardRoute(href)
  const load = useCallback((signal: AbortSignal) => analyticsApi.dashboard(signal, vessel ?? undefined), [vessel])
  return <AnalyticsShell titleKey="pairs.m_7e51a0c3d9b84f10" description={t => t.dashboardDescription} invalid={invalid} load={load} vessel={vessel} onNavigate={navigate}>
    {(data, t) => <Dashboard data={data} t={t} onNavigate={navigate}/>}
  </AnalyticsShell>
}

function Dashboard({ data, t, onNavigate }: { data: ExecutiveDashboard; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  const [selected, setSelected] = useState(data.indicators[0]?.metric.metricId ?? '')
  const indicator = data.indicators.find(i => i.metric.metricId === selected)
  return <>
    {data.vesselId ? <div className="technical-actions"><strong>{data.vessels[0]?.code} · {data.vessels[0]?.name}</strong>
        <Button variant="outline" size="sm" onClick={() => onNavigate('/app/executive-dashboard')}>{t.allVessels}</Button></div>
      : <EnterpriseField label={t.vessel} htmlFor="dashboard-vessel"><select id="dashboard-vessel" value="" onChange={e => onNavigate('/app/executive-dashboard?vessel=' + e.target.value)}>
          <option value="">{t.allVessels}</option>{data.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></EnterpriseField>}
    <p className="technical-note">{t.asOf}: <DateTimeText value={data.asOf}/> · {t.basis}</p>
    {!data.indicators.length ? <p role="status">{t.noIndicators}</p> : <section aria-label={t.indicators} className="analytics-tiles">
      {data.indicators.map(i => <Tile key={i.metric.metricId} indicator={i} vessel={data.vesselId} selected={!data.vesselId && i.metric.metricId === selected} t={t}
        onSelect={() => setSelected(i.metric.metricId)} onNavigate={onNavigate}/>)}</section>}
    {!data.vesselId && indicator && <Breakdown indicator={indicator} vessels={data.vessels} t={t} onNavigate={onNavigate}/>}
    {!data.vesselId && data.vessels.length > 0 && data.indicators.length > 0 && <Matrix data={data} t={t} onNavigate={onNavigate}/>}
  </>
}

export function Tile({ indicator, vessel, selected, t, onSelect, onNavigate }: { indicator: Indicator; vessel: string | null; selected: boolean; t: AnalyticsCopy
  onSelect: () => void; onNavigate: (href: string) => void }) {
  const m = indicator.metric, target = vessel ? indicatorHref(m.metricId, vessel) : null
  // DESIGN-D5-20261206 (Panolar.dc.html KPI card): the tone says how complete the figure is, never whether it is good.
  const tone = m.state !== 'VALUE' ? (noRecords(m) ? 'none' : 'unknown') : m.quality === 'PARTIAL' ? 'warning' : undefined
  return <article className="analytics-tile" data-metric={m.metricId} data-state={m.state} data-tone={tone} data-selected={selected || undefined}>
    <h2>{tone && tone !== 'none' && <span className="analytics-tile-dot" aria-hidden="true"/>}{word(t, 'metric_', m.metricId)}</h2>
    <p className="analytics-value">{metricText(t, m)}</p>
    {m.quality === 'PARTIAL' && <Badge tone="warning">{t.partial}</Badge>}
    {m.reasons.length > 0 && <ul className="technical-note">{m.reasons.map(r => <li key={r}>{word(t, 'reason_', r)}</li>)}</ul>}
    {/* UI-ALIGN-20261223: coverage and the card action sit on the card's bottom edge, the action as a start-aligned button. */}
    <div className="analytics-tile-foot">
      <p className="technical-note">{fill(t.sourceCoverage, { read: m.scope.readSources, total: m.scope.expectedSources })}</p>
      {vessel ? target && <Button variant="outline" size="sm" onClick={() => onNavigate(target)}>{t.openSource}</Button>
        : <Button variant="outline" size="sm" aria-pressed={selected} onClick={onSelect}>{t.showByVessel}</Button>}
    </div>
  </article>
}

// One series, one hue: the heading names it, so there is no legend; every bar carries its value as text.
export function Breakdown({ indicator, vessels, t, onNavigate }: { indicator: Indicator; vessels: AnalyticsVessel[]; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  const byId = new Map(indicator.byVessel.map(v => [v.vesselId, v])), name = word(t, 'metric_', indicator.metric.metricId)
  const rows = vessels.flatMap(v => { const value = byId.get(v.id); return value ? [{ vessel: v, value }] : [] })
  const max = Math.max(1, ...rows.map(r => Number(r.value.value ?? 0)))
  // DESIGN-D5-20261206 (Analiz.dc.html chart card): the same rows are offered as a table; the bar colour is the chart token.
  const chart = !rows.length ? <p role="status">{t.noVessels}</p> : <ul className="analytics-bars">{rows.map(({ vessel, value }) => {
      const label = metricText(t, value), target = indicatorHref(indicator.metric.metricId, vessel.id)
      return <li key={vessel.id} data-state={value.state} title={`${vessel.code} · ${vessel.name}: ${label}${value.reasons.map(r => ' · ' + word(t, 'reason_', r)).join('')}`}>
        <span className="analytics-bar-label">{target ? <Button variant="link" onClick={() => onNavigate(target)}>{vessel.code} · {vessel.name}</Button> : `${vessel.code} · ${vessel.name}`}</span>
        <span className="analytics-track" aria-hidden="true">{value.value !== null && value.value !== '0' && <span style={{ inlineSize: `${Number(value.value) / max * 100}%` }}/>}</span>
        <span className="analytics-bar-value">{label}</span>
      </li>
    })}</ul>
  const table = !rows.length ? <p role="status">{t.noVessels}</p> : <div className="analytics-table" tabIndex={0} role="region" aria-label={fill(t.byVesselTitle, { name })}><table>
    <thead><tr><th scope="col">{t.vessel}</th><th scope="col">{name}</th></tr></thead>
    <tbody>{rows.map(({ vessel, value }) => <tr key={vessel.id}><th scope="row">{vessel.code} · {vessel.name}</th><td data-state={value.state}>{metricText(t, value)}</td></tr>)}</tbody></table></div>
  return <ChartCard data-testid="dashboard-breakdown" title={fill(t.byVesselTitle, { name })} chart={chart} table={table}/>
}

export function Matrix({ data, t, onNavigate, vesselHref }: { data: Pick<ExecutiveDashboard, 'vessels' | 'indicators'>; t: AnalyticsCopy; onNavigate: (href: string) => void; vesselHref?: (id: string) => string }) {
  const cells = new Map(data.indicators.flatMap(i => i.byVessel.map(v => [i.metric.metricId + v.vesselId, v] as const)))
  return <section className="technical-panel" aria-labelledby="dashboard-matrix">
    <h2 id="dashboard-matrix">{t.matrixTitle}</h2>
    <div className="analytics-table" tabIndex={0} role="region" aria-labelledby="dashboard-matrix"><table>
      <thead><tr><th scope="col">{t.vessel}</th>{data.indicators.map(i => <th scope="col" key={i.metric.metricId}>{word(t, 'metric_', i.metric.metricId)}</th>)}</tr></thead>
      <tbody>{data.vessels.map(v => <tr key={v.id}><th scope="row">{vesselHref ? <Button variant="link" onClick={() => onNavigate(vesselHref(v.id))}>{v.code} · {v.name}</Button> : `${v.code} · ${v.name}`}</th>{data.indicators.map(i => {
        const value = cells.get(i.metric.metricId + v.id), target = indicatorHref(i.metric.metricId, v.id)
        return <td key={i.metric.metricId} data-state={value?.state ?? 'OUT_OF_SCOPE'}>{!value ? t.notInScope : target
          ? <Button variant="link" aria-label={`${v.code} · ${word(t, 'metric_', i.metric.metricId)}: ${metricText(t, value)}`} onClick={() => onNavigate(target)}>{metricText(t, value)}</Button> : metricText(t, value)}</td>
      })}</tr>)}</tbody>
    </table></div>
  </section>
}
