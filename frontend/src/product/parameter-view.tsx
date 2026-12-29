import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import type { ChangeRoot, EffectiveSummary, InventoryItem, ParameterValue, Revision } from './parameter-api'
import { SystemValue } from '../components/CodeLabel'
import { currentLocale } from '../i18n/presentation'
import { formatInstant } from '../lib/datetime'
import { unitLabel } from './parameter-catalog'

// Shared presentation of the parameter screens (54.01 section 6). Technical keys, hashes and identifiers stay untranslated.
export const parameterCopy = localizedCopy('Parameter_tsx_copy')
export type Copy = (typeof parameterCopy)[AppLocale]
export const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key.replace(/^[a-z]+_/, '')
/** QA-035: a unit in the reader's words ("saat", "°C"); never the bare code ("HOUR", "CEL"). */
export const unitWord = (t: Copy, unit: string) => (t as Record<string, string>)['unit_' + unit] ?? unitLabel(unit, currentLocale())
export const localZone = () => Intl.DateTimeFormat().resolvedOptions().timeZone

// UTC is the authoritative boundary; the reader's IANA zone is shown next to it (CFG-S02).
export function When({ lang, value }: { lang: AppLocale; value: string }) {
  // QA-037 (UAT 29.12.2026): one date format (lib/datetime: "28.12.2026 17:35 UTC"), not the medium "28 Ara 2026" style.
  const zone = localZone()
  return <time dateTime={value}><bdi>{formatInstant(value, { locale: lang, utc: true })}</bdi>{zone && zone !== 'UTC' && <small> (<bdi>{formatInstant(value, { locale: lang, timeZone: zone })}</bdi>)</small>}</time>
}

/** PO6-B: one time in the reader's own zone; the UTC pair stays under the technical details. */
export function LocalWhen({ lang, value }: { lang: AppLocale; value: string }) {
  return <time dateTime={value}>{formatInstant(value, { locale: lang })}</time>
}

export function ValueView({ t, value, unit, inherit = false }: { t: Copy; value: ParameterValue; unit?: string | null; inherit?: boolean }) {
  if (inherit) return <span data-value="inherit">{t.mode_INHERIT}</span>
  if (value === null) return <span data-value="none">{t.noValue}</span>
  if (typeof value === 'boolean') return <span data-value={String(value)}>{value ? t.yes : t.no}</span>
  if (typeof value !== 'object') return <span data-value={String(value)}><bdi>{String(value)}</bdi>{unit && <> {unitWord(t, unit)}</>}</span>
  if (Array.isArray(value)) return <code data-value="list">{JSON.stringify(value)}</code>
  return <dl className="parameter-facts parameter-ref" data-value="reference">{Object.entries(value).map(([k, v]) =>
    <div key={k}><dt>{word(t, 'ref_' + k)}</dt><dd><SystemValue value={typeof v === 'string' ? v : JSON.stringify(v)}/></dd></div>)}</dl>
}

export function ScopeView({ t, root, label }: { t: Copy; root: Pick<ChangeRoot, 'scopeKind' | 'scopeId' | 'applicability'>; label?: string | null }) {
  const selectors = Object.entries(root.applicability)
  return <span data-scope={root.scopeKind}>{word(t, 'scope_' + root.scopeKind)}{root.scopeKind !== 'TENANT' && <> · <bdi>{label ?? root.scopeId}</bdi></>}
    {selectors.map(([k, v]) => <span key={k}> · <code>{k}={v}</code></span>)}</span>
}

export function EffectiveView({ t, lang, effective, unit }: { t: Copy; lang: AppLocale; effective: EffectiveSummary; unit?: string | null }) {
  return <div className="parameter-effective" data-effective={effective.status}>
    <p><Badge tone={effective.status === 'RESOLVED' ? 'info' : 'warning'}>{word(t, 'effective_' + effective.status)}</Badge>{' '}
      {effective.status === 'RESOLVED' && <ValueView t={t} value={effective.value} unit={unit}/>}</p>
    <p><small>{effective.sourceScope && <>{t.valueSource}: {word(t, 'scope_' + effective.sourceScope)}{effective.sourceVersion !== null && <> · {t.revision} {effective.sourceVersion}</>}
      {effective.selectedFrom && <> · <When lang={lang} value={effective.selectedFrom}/></>}</>}</small></p>
    {/* PO6-B: "approved but not activated" belongs to an approved company value only; the default in use never reads as an unactivated approval. */}
    {effective.status === 'RESOLVED' && !effective.positiveUseAllowed && !effective.fallbackUsed && <p data-state="not-activated"><small>{t.notActivated}</small></p>}
    {effective.reasonCodes.length > 0 && <details className="parameter-advanced"><summary>{t.why}</summary>
      <ul aria-label={t.why}>{effective.reasonCodes.map(c => <li key={c} data-reason={c}><small>{word(t, 'why_' + c)}</small></li>)}</ul></details>}
  </div>
}

export function StatusBadge({ t, item }: { t: Copy; item: Pick<InventoryItem, 'status'> }) {
  return <Badge tone={item.status === 'IMPLEMENTED' ? 'info' : item.status === 'OWNER_SCREEN' ? 'neutral' : 'warning'} data-status={item.status}>{word(t, 'status_' + item.status)}</Badge>
}
export function RiskBadge({ t, risk }: { t: Copy; risk: InventoryItem['risk'] }) {
  return <Badge tone={risk === 'SAFETY' ? 'danger' : risk === 'HIGH' ? 'warning' : 'neutral'} data-risk={risk ?? 'none'}>{risk ? word(t, 'risk_' + risk) : t.notDeclared}</Badge>
}
export function RevisionBadge({ t, state }: { t: Copy; state: Revision['state'] }) {
  return <Badge tone={state === 'APPROVED' ? 'info' : state === 'REJECTED' ? 'danger' : 'warning'} data-revision-state={state}>{word(t, 'revision_' + state)}</Badge>
}
