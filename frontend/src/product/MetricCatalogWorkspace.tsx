import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { AnalyticsShell, metricText, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { metricCatalog, metricScalar, type MetricDefinition, type MetricScalar } from './metrics-api'
import { SystemValue } from '../components/CodeLabel'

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
    {(rows, t) => !rows.length ? <p role="status">{t.noIndicators}</p> : <section className="technical-panel" aria-label={t.indicators}>
      <p className="technical-note">{t.basis}</p>
      <div className="analytics-table" tabIndex={0} role="region" aria-label={t.indicators}><table>
        <thead><tr><th scope="col">{t.definition}</th><th scope="col">{t.unit}</th><th scope="col">{t.owner}</th><th scope="col">{t.source}</th><th scope="col">{t.computability}</th></tr></thead>
        <tbody>{rows.map(row => <tr key={row.definition.id} data-metric={row.definition.id}>
          <th scope="row">{word(t, 'metric_', row.definition.id)}<br/><code>{row.definition.id} · v{row.definition.version}</code></th>
          <td>{word(t, 'unit_', row.definition.unitCode)}</td><td>{row.definition.ownerModule}</td><td><SystemValue value={row.definition.source}/></td>
          <td><Computability scalar={row.scalar} t={t} onNavigate={navigate}/></td></tr>)}</tbody>
      </table></div></section>}
  </AnalyticsShell>
}

function Computability({ scalar, t, onNavigate }: { scalar: Row['scalar']; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  if (scalar === 'PILOT_WINDOW') return <>{t.pilotWindow} <Button variant="link" onClick={() => onNavigate('/app/pilot-program')}>{t.openSource}</Button></>
  if (scalar === 'READ_FAILED') return <Badge tone="warning">{t.statusReadFailed}</Badge>
  const complete = scalar.state === 'VALUE' && scalar.quality === 'COMPLETE'
  return <><Badge tone={complete ? 'neutral' : 'warning'} data-state={scalar.state}>
      {complete ? t.computable : scalar.state === 'VALUE' ? t.partial : scalar.state === 'SUPPRESSED' ? t.suppressed : t.notComputable}</Badge>
    <p>{t.currentValue}: {metricText(t, scalar)}</p>
    {scalar.reasons.length > 0 && <ul className="technical-note">{scalar.reasons.map(r => <li key={r}>{word(t, 'reason_', r)}</li>)}</ul>}</>
}
