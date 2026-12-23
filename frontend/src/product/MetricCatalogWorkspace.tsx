import { useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { AnalyticsShell, metricText, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { metricCatalog, metricScalar, type MetricDefinition, type MetricScalar } from './metrics-api'
import { SystemValue } from '../components/CodeLabel'
import { DefinitionFacts, DefinitionGrid, DefinitionPanel } from '../components/patterns'
import { useAppLanguage } from '../i18n'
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
      <p className="technical-note">{t.basis}</p><MetricGrid rows={rows} t={t} onNavigate={navigate}/></>}
  </AnalyticsShell>
}

// DEF-GRID-20261215: one grid row per registered definition; a row opens its read-only view. A definition is part of the product
// (code-reviewed contract), so there is no New, Edit or Delete here.
function MetricGrid({ rows, t, onNavigate }: { rows: Row[]; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  const [language] = useAppLanguage(), [selected, setSelected] = useState<string | null>(null), open = rows.find(r => r.definition.id === selected) ?? null
  const title = (r: Row) => word(t, 'metric_', r.definition.id), unit = (r: Row) => word(t, 'unit_', r.definition.unitCode), area = (r: Row) => metricArea(t, r.definition.id)
  return <DefinitionGrid id="metric-catalog" label={t.indicators} language={language} rows={rows} rowKey={r => r.definition.id} rowTitle={title} titleHeader={t.indicators} selected={selected} onSelect={setSelected} exportName="gosterge-katalogu"
    columns={[{ key: 'unit', header: t.unit, cell: unit }, { key: 'owner', header: t.owner, cell: r => area(r).owner }, { key: 'source', header: t.source, cell: r => area(r).record },
      { key: 'state', header: t.computability, value: r => computabilityText(r.scalar, t), cell: r => <ComputabilityBadge scalar={r.scalar} t={t}/> }]}
    panel={open && <DefinitionPanel title={title(open)} eyebrow={t.indicators} onClose={() => setSelected(null)} language={language} testId="metric-detail">
      <DefinitionFacts items={[{ key: 'unit', label: t.unit, value: unit(open) }, { key: 'owner', label: t.owner, value: area(open).owner }, { key: 'source', label: t.source, value: area(open).record }]}/>
      <div className="metric-computability"><span className="sr-only">{t.computability}: </span><Computability scalar={open.scalar} t={t} onNavigate={onNavigate}/></div>
      <TechnicalDetails><code>{open.definition.id} · v{open.definition.version}</code><br/><SystemValue value={open.definition.ownerModule}/><br/><SystemValue value={open.definition.source}/></TechnicalDetails>
    </DefinitionPanel>}/>
}

const complete = (scalar: MetricScalar) => scalar.state === 'VALUE' && scalar.quality === 'COMPLETE'
const computabilityText = (scalar: Row['scalar'], t: AnalyticsCopy) => scalar === 'PILOT_WINDOW' ? t.pilotWindow : scalar === 'READ_FAILED' ? t.statusReadFailed
  : complete(scalar) ? t.computable : scalar.state === 'VALUE' ? t.partial : scalar.state === 'SUPPRESSED' ? t.suppressed : t.notComputable
function ComputabilityBadge({ scalar, t }: { scalar: Row['scalar']; t: AnalyticsCopy }) {
  if (scalar === 'PILOT_WINDOW') return <>{t.pilotWindow}</>
  return <Badge tone={scalar === 'READ_FAILED' ? 'warning' : complete(scalar) ? 'neutral' : scalar.state === 'UNKNOWN' || scalar.state === 'UNAVAILABLE' ? 'unknown' : 'warning'}
    data-state={scalar === 'READ_FAILED' ? undefined : scalar.state}>{computabilityText(scalar, t)}</Badge>
}

function Computability({ scalar, t, onNavigate }: { scalar: Row['scalar']; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  if (scalar === 'PILOT_WINDOW') return <>{t.pilotWindow} <Button variant="link" onClick={() => onNavigate('/app/pilot-program')}>{t.openSource}</Button></>
  if (scalar === 'READ_FAILED') return <ComputabilityBadge scalar={scalar} t={t}/>
  return <><ComputabilityBadge scalar={scalar} t={t}/>
    <p>{t.currentValue}: {metricText(t, scalar)}</p>
    {scalar.reasons.length > 0 && <ul className="technical-note">{scalar.reasons.map(r => <li key={r}>{word(t, 'reason_', r)}</li>)}</ul>}</>
}
