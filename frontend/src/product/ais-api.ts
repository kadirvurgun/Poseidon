import { ApiError, request } from './api'

// NP-15 (Nozzle parity): AIS positions of the fleet from the operator's AIS provider (/api/v1/ais/status, /api/v1/ais/positions). A position is an AIS
// OBSERVATION with its time; it never stands in for a human record (noon report, log book). Without a configured provider the server says NOT_CONFIGURED
// and the screen shows no map position at all. External map tiles are off unless the operator switched them on (Ais:Map); then only the server's template is used.
export const aisStatusStates = ['NOT_CONFIGURED', 'CONFIGURED', 'SECRET_UNAVAILABLE'] as const
export const aisPositionStates = ['NOT_CONFIGURED', 'OK', 'UNAVAILABLE', 'SECRET_UNAVAILABLE'] as const
export const aisItemStates = ['OBSERVED', 'NO_MMSI', 'NO_OBSERVATION'] as const
export type AisStatus = Readonly<{
  schemaVersion: 'ais-status.v1'; state: typeof aisStatusStates[number]; provider: string | null
  map: Readonly<{ tilesEnabled: boolean; tileUrlTemplate: string | null; attribution: string | null; maxZoom: number }>
}>
export type AisPosition = Readonly<{
  vesselId: string; vesselCode: string; vesselName: string; mmsi: string | null; state: typeof aisItemStates[number]
  latitude: number | null; longitude: number | null; speedKnots: number | null; courseDegrees: number | null; headingDegrees: number | null
  navigationalStatus: string | null; observedAt: string | null; source: 'AIS_OBSERVATION'
}>
export type AisPositions = Readonly<{ schemaVersion: 'ais-positions.v1'; state: typeof aisPositionStates[number]; provider: string | null; retrievedAt: string | null; items: readonly AisPosition[] }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const optNum = (v: unknown) => v === null || v === undefined || (typeof v === 'number' && Number.isFinite(v))
const oneOf = <T extends string>(list: readonly T[], v: unknown): v is T => typeof v === 'string' && (list as readonly string[]).includes(v)
const text = (v: unknown) => (v as string | null | undefined) ?? null
const num = (v: unknown) => (v as number | null | undefined) ?? null
const bad = () => new ApiError(502, 'invalid_contract')
/** Only an https template with the usual {z}/{x}/{y} placeholders is accepted; anything else leaves the map without tiles. */
const safeTemplate = (v: string | null) => v && /^https:\/\/[^\s"'<>]+$/i.test(v) && v.includes('{z}') && v.includes('{x}') && v.includes('{y}') ? v : null

export function decodeAisStatus(value: unknown): AisStatus {
  if (!isObject(value) || value.schemaVersion !== 'ais-status.v1' || !oneOf(aisStatusStates, value.state) || !optStr(value.provider) || !isObject(value.map)) throw bad()
  const m = value.map
  if (typeof m.tilesEnabled !== 'boolean' || !optStr(m.tileUrlTemplate) || !optStr(m.attribution) || typeof m.maxZoom !== 'number' || !Number.isInteger(m.maxZoom) || m.maxZoom < 1 || m.maxZoom > 22) throw bad()
  const template = safeTemplate(text(m.tileUrlTemplate))
  return { schemaVersion: 'ais-status.v1', state: value.state, provider: text(value.provider),
    map: { tilesEnabled: m.tilesEnabled && template !== null, tileUrlTemplate: template, attribution: text(m.attribution), maxZoom: m.maxZoom } }
}
export function decodeAisPositions(value: unknown): AisPositions {
  if (!isObject(value) || value.schemaVersion !== 'ais-positions.v1' || !oneOf(aisPositionStates, value.state) || !optStr(value.provider) || !optStr(value.retrievedAt) || !Array.isArray(value.items)) throw bad()
  const items = value.items.map(x => {
    if (!isObject(x) || typeof x.vesselId !== 'string' || typeof x.vesselCode !== 'string' || typeof x.vesselName !== 'string' || !optStr(x.mmsi) || !oneOf(aisItemStates, x.state) ||
        !optNum(x.latitude) || !optNum(x.longitude) || !optNum(x.speedKnots) || !optNum(x.courseDegrees) || !optNum(x.headingDegrees) || !optStr(x.navigationalStatus) ||
        !optStr(x.observedAt) || x.source !== 'AIS_OBSERVATION') throw bad()
    const lat = num(x.latitude), lon = num(x.longitude)
    // A position outside the globe, or a position without its observation time, is not shown as a position.
    const valid = x.state === 'OBSERVED' && lat !== null && lon !== null && Math.abs(lat) <= 90 && Math.abs(lon) <= 180 && typeof x.observedAt === 'string'
    return { vesselId: x.vesselId, vesselCode: x.vesselCode, vesselName: x.vesselName, mmsi: text(x.mmsi), state: valid || x.state !== 'OBSERVED' ? x.state : 'NO_OBSERVATION',
      latitude: valid ? lat : null, longitude: valid ? lon : null, speedKnots: num(x.speedKnots), courseDegrees: num(x.courseDegrees), headingDegrees: num(x.headingDegrees),
      navigationalStatus: text(x.navigationalStatus), observedAt: text(x.observedAt), source: 'AIS_OBSERVATION' as const }
  })
  // Without a working provider there is no position, whatever the list says.
  return { schemaVersion: 'ais-positions.v1', state: value.state, provider: text(value.provider), retrievedAt: text(value.retrievedAt),
    items: value.state === 'OK' ? items : items.map(i => ({ ...i, state: i.state === 'OBSERVED' ? 'NO_OBSERVATION' as const : i.state, latitude: null, longitude: null })) }
}
export const aisApi = {
  status: async (signal: AbortSignal) => decodeAisStatus(await request<unknown>('ais/status', signal)),
  positions: async (vesselId: string | null, signal: AbortSignal) =>
    decodeAisPositions(await request<unknown>(vesselId ? `ais/positions?vesselId=${encodeURIComponent(vesselId)}` : 'ais/positions', signal)),
}
