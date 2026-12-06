import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { AnalyticsShell, metricText, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { metricCatalog, metricScalar, type MetricDefinition, type MetricScalar } from './metrics-api'
import { SystemValue } from '../components/CodeLabel'
import { ReportCard, ReportCardGrid } from '../components/insights'

// SCREENS-REPORTS, 55.01 RPT 09 (read part): registered metric definitions the actor may view plus whether the server
// can compute each one now. Definitions are code-reviewed contracts; nothing is edited here.
type Row = { definition: MetricDefinition; scalar: MetricScalar | 'PILOT_WINDOW' | 'READ_FAILED' }
async function loadCatalog(signal: AbortSignal): Promise<Row[]> {
  const { items } = await metricCatalog(signal)
  return Promise.all(items.map(async (definition): Promise<Row> => {
    if (!definition.scopes.includes('TENANT_VISIBLE')) return { definition, scalar: 'PILOT_WINDOW' }
    // One metric that cannot be read stays visible as an unknown status; it never hides or zeroes the others.
    try { return { definition, scalar: await metricScalar(definition.id, signal) } } catch { return { definition, scalar: 'READ_FAILED' } }
  }))
}

export function MetricCatalogWorkspace() {
  const [href, navigate] = useAnalyticsLocation('/app/metric-catalog')
  return <AnalyticsShell titleKey="pairs.m_7e51a0c3d9b84f12" description={t => t.catalogDescription} invalid={!/^\/app\/metric-catalog\/?$/.test(href)} load={loadCatalog} vessel={null} onNavigate={navigate}>
    {(rows, t) => !rows.length ? <p role="status">{t.noIndicators}</p> : <>
      <p className="technical-note">{t.basis}</p>
      {/* DESIGN-D5-20261206 (Raporlar.dc.html card grid): one card per registered definition, live computability on the card. */}
      <ReportCardGrid label={t.indicators}>{rows.map(row => <ReportCard key={row.definition.id} data-report={row.definition.id} state={row.scalar === 'READ_FAILED' || typeof row.scalar !== 'string' && row.scalar.state !== 'VALUE' ? 'unknown' : undefined}
        code={<code>{row.definition.id} · v{row.definition.version}</code>} title={word(t, 'metric_', row.definition.id)}
        meta={<><dl><dt>{t.unit}</dt><dd>{word(t, 'unit_', row.definition.unitCode)}</dd><dt>{t.owner}</dt><dd>{row.definition.ownerModule}</dd><dt>{t.source}</dt><dd><SystemValue value={row.definition.source}/></dd></dl>
          <div className="metric-computability"><span className="sr-only">{t.computability}: </span><Computability scalar={row.scalar} t={t} onNavigate={navigate}/></div></>}/>)}
      </ReportCardGrid></>}
  </AnalyticsShell>
}

function Computability({ scalar, t, onNavigate }: { scalar: Row['scalar']; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  if (scalar === 'PILOT_WINDOW') return <>{t.pilotWindow} <Button variant="link" onClick={() => onNavigate('/app/pilot-program')}>{t.openSource}</Button></>
  if (scalar === 'READ_FAILED') return <Badge tone="warning">{t.statusReadFailed}</Badge>
  const complete = scalar.state === 'VALUE' && scalar.quality === 'COMPLETE'
  return <><Badge tone={complete ? 'neutral' : scalar.state === 'UNKNOWN' || scalar.state === 'UNAVAILABLE' ? 'unknown' : 'warning'} data-state={scalar.state}>
      {complete ? t.computable : scalar.state === 'VALUE' ? t.partial : scalar.state === 'SUPPRESSED' ? t.suppressed : t.notComputable}</Badge>
    <p>{t.currentValue}: {metricText(t, scalar)}</p>
    {scalar.reasons.length > 0 && <ul className="technical-note">{scalar.reasons.map(r => <li key={r}>{word(t, 'reason_', r)}</li>)}</ul>}</>
}
