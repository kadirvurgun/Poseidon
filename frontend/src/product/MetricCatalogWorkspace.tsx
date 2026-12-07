import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { AnalyticsShell, metricText, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { metricCatalog, metricScalar, type MetricDefinition, type MetricScalar } from './metrics-api'
import { SystemValue } from '../components/CodeLabel'
import { ReportCard, ReportCardGrid } from '../components/insights'
import { TechnicalDetails } from '../components/TechnicalDetails'

// PO navigation test 06.12 finding 2: the card showed the raw key, the analysis document/class name as owner and paragraph
// locators as source. The card now names the owning unit and the record type in the user's language; the key, version,
// owning module and source locators stay under "Technical details". Longest matching key prefix wins.
const owners = ['onboarding', 'crew', 'pilot', 'technical', 'certificates', 'safety', 'tug'] as const
const records = ['technical.work_orders', 'technical.defects', 'technical.spares', 'safety.events', 'safety.actions', 'onboarding', 'crew', 'pilot', 'certificates', 'tug'] as const
const under = (id: string, prefix: string) => id === prefix || id.startsWith(prefix + '.')
export function metricArea(t: AnalyticsCopy, id: string) {
  const copy = t as Record<string, string>, owner = owners.find(p => under(id, p)), record = records.find(p => under(id, p))
  return { owner: owner ? copy['metricOwner_' + owner] : t.metricAreaUnknown, record: record ? copy['metricRecord_' + record.replace('.', '_')] : t.metricAreaUnknown }
}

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
        title={word(t, 'metric_', row.definition.id)}
        meta={<><dl><dt>{t.unit}</dt><dd>{word(t, 'unit_', row.definition.unitCode)}</dd><dt>{t.owner}</dt><dd>{metricArea(t, row.definition.id).owner}</dd>
          <dt>{t.source}</dt><dd>{metricArea(t, row.definition.id).record}</dd></dl>
          <TechnicalDetails><code>{row.definition.id} · v{row.definition.version}</code><br/><SystemValue value={row.definition.ownerModule}/><br/><SystemValue value={row.definition.source}/></TechnicalDetails>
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
