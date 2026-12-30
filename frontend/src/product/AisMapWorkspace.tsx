import { lazy, Suspense, useCallback, useMemo, useState } from 'react'
import { formatInstant } from '../lib/datetime'
import { EntityGrid, usePatternText, type GridColumn } from '../components/patterns'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { aisApi, aisItemStates, type AisPosition, type AisPositions, type AisStatus } from './ais-api'
import { failureText, useSupplyList } from './purchasing-view'
import { isGuid } from './identifiers'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-15 (Nozzle parity): "AIS konumu ve harita". The positions are AIS observations of the operator's provider, each with its time and age; they never
// replace a human record. NOT_CONFIGURED shows no map and no position; external tiles are requested only when the operator switched them on.
const copy = localizedCopy('AisMap_tsx_copy')
type Copy = (typeof copy)[Locale]
const base = '/app/ais-map'
const AisMap = lazy(() => import('./AisMap'))
const tones: Readonly<Record<string, BadgeTone>> = { OBSERVED: 'info', NO_MMSI: 'unknown', NO_OBSERVATION: 'unknown' }
const stateText = (c: Copy, state: string) => (c as Record<string, string>)['st_' + state] ?? state
const vesselParam = () => { const v = new URLSearchParams(window.location.search).get('vessel'); return v && isGuid(v) ? v : null }
/** Age of an observation in the reader's words ("12 dakika önce"). */
export function ageText(observedAt: string, now: number, language: Locale): string {
  const seconds = Math.round((Date.parse(observedAt) - now) / 1000), format = new Intl.RelativeTimeFormat(language, { numeric: 'auto' }), abs = Math.abs(seconds)
  if (abs < 60) return format.format(seconds, 'second')
  if (abs < 3600) return format.format(Math.round(seconds / 60), 'minute')
  if (abs < 86400) return format.format(Math.round(seconds / 3600), 'hour')
  return format.format(Math.round(seconds / 86400), 'day')
}
const number = (value: number | null, language: Locale, digits: number) => value === null ? '—' : new Intl.NumberFormat(language, { maximumFractionDigits: digits }).format(value)

type Loaded = { status: AisStatus; positions: AisPositions | null }
export function AisMapWorkspace() {
  const [language] = useAppLanguage(), c = copy[language]
  return <EntityWorkspace base={base} title={c.title} testId="ais-map" notFound={c.notFound}>{() => <AisPage c={c} language={language}/>}</EntityWorkspace>
}
function AisPage({ c, language }: { c: Copy; language: Locale }) {
  const pt = usePatternText(language)
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const status = await aisApi.status(signal)
    // No provider: nothing is asked for, nothing is drawn.
    return { status, positions: status.state === 'NOT_CONFIGURED' ? null : await aisApi.positions(vesselParam(), signal) }
  }, [])
  const data = useSupplyList(load)
  return <>
    <EnterprisePageHeader title={c.title} description={<span>{c.intro}</span>}
      actions={<Button variant="outline" disabled={data.loading} onClick={data.retry}>{c.refresh}</Button>}/>
    <AboutNote><p data-testid="ais-human-record-note">{c.humanRecordNote}</p></AboutNote>
    {data.data ? <AisBody c={c} language={language} loaded={data.data}/>
      : data.error ? <div role="alert"><p>{failureText(data.error, language)}</p><Button variant="outline" size="sm" onClick={data.retry}>{pt('entity.retry')}</Button></div>
      : <p role="status">{pt('entity.loading')}</p>}
  </>
}
function AisBody({ c, language, loaded: { status, positions } }: { c: Copy; language: Locale; loaded: Loaded }) {
  const state = positions?.state ?? status.state
  if (status.state === 'NOT_CONFIGURED' || state === 'NOT_CONFIGURED') return <p role="alert" data-state="NOT_CONFIGURED">{c.notConfigured}</p>
  if (status.state === 'SECRET_UNAVAILABLE' || state === 'SECRET_UNAVAILABLE') return <p role="alert" data-state="SECRET_UNAVAILABLE">{c.secretUnavailable}</p>
  return <>
    <p className="vessel-registry__hint">{c.provider}: {status.provider ?? positions?.provider ?? '—'}{positions?.retrievedAt && <> · {c.retrievedAt}: <DateTimeText value={positions.retrievedAt}/></>}</p>
    {state === 'UNAVAILABLE' && <p role="alert" data-state="UNAVAILABLE">{c.unavailable}</p>}
    {state === 'OK' && positions && <Positions key={positions.retrievedAt ?? 'answer'} c={c} language={language} status={status} positions={positions}/>}
  </>
}
function Positions({ c, language, status, positions }: { c: Copy; language: Locale; status: AisStatus; positions: AisPositions }) {
  // The age is counted from the moment this answer was shown; a refresh shows a new answer (key) and counts again.
  const [now] = useState(() => Date.now())
  const observed = useMemo(() => positions.items.filter(i => i.state === 'OBSERVED' && i.latitude !== null && i.longitude !== null), [positions])
  const when = useCallback((i: AisPosition) => i.observedAt ? `${formatInstant(new Date(i.observedAt), { locale: language })} (${ageText(i.observedAt, now, language)})` : '—', [language, now])
  const describe = useCallback((i: AisPosition) => `${i.vesselCode} · ${i.vesselName} · ${c.observation} · ${when(i)}`, [c, when])
  const columns = useMemo<GridColumn<AisPosition>[]>(() => [
    { key: 'vessel', header: c.colVessel, value: r => `${r.vesselCode} · ${r.vesselName}`, sortable: true },
    { key: 'mmsi', header: c.colMmsi, value: r => r.mmsi ?? '', cell: r => r.mmsi ?? '—' },
    { key: 'state', header: c.colState, value: r => r.state, cell: r => <Badge tone={tones[r.state] ?? 'unknown'} data-state={r.state}>{stateText(c, r.state)}</Badge>,
      filter: { kind: 'select', options: aisItemStates.map(value => ({ value, label: stateText(c, value) })) } },
    { key: 'latitude', header: c.colLat, value: r => r.latitude, align: 'end', cell: r => number(r.latitude, language, 5) },
    { key: 'longitude', header: c.colLon, value: r => r.longitude, align: 'end', cell: r => number(r.longitude, language, 5) },
    { key: 'speed', header: c.colSpeed, value: r => r.speedKnots, align: 'end', cell: r => r.speedKnots === null ? '—' : `${number(r.speedKnots, language, 1)} kn` },
    { key: 'course', header: c.colCourse, value: r => r.courseDegrees, align: 'end', cell: r => r.courseDegrees === null ? '—' : `${number(r.courseDegrees, language, 1)}°` },
    { key: 'observedAt', header: c.colObserved, value: r => r.observedAt, sortable: true, defaultHidden: false, // the age of a position stays in sight

      cell: r => r.observedAt ? <span data-source={r.source}><span data-slot="badge" data-tone="info">{c.observation}</span> <DateTimeText value={r.observedAt}/> · {ageText(r.observedAt, now, language)}</span> : '—' },
  ], [c, language, now])
  return <>
    <section className="vessel-registry__section" aria-labelledby="ais-map-title">
      <h2 id="ais-map-title">{c.mapTitle}</h2>
      <p className="vessel-registry__hint" data-testid="ais-tiles-note">{status.map.tilesEnabled ? c.tilesOn : c.tilesOff}</p>
      {observed.length === 0 ? <p role="status">{c.noPositions}</p>
        : <Suspense fallback={<p role="status">{c.mapLoading}</p>}><AisMap items={observed} map={status.map} label={c.mapLabel} describe={describe}/></Suspense>}
    </section>
    <EntityGrid id="ais-positions" label={c.gridTitle} columns={columns} rows={positions.items} rowKey={r => r.vesselId} rowLabel={r => `${r.vesselCode} · ${r.vesselName}`}
      selection="none" emptyText={c.noVessels} exportName="ais-positions" language={language}/>
  </>
}
