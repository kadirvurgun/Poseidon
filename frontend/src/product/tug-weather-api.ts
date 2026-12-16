import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'
import { arr, bool, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { sendAssessmentCommand } from './risk-api'

// NP-02 (60.02 Rev2 §9): weather that a person writes down for a towage job (/api/v1/tug-weather). Units are fixed: knots, metres, nautical miles.
// A value that the source does not give stays null and is never shown as zero; `fresh` is null while the company has no approved limits.
export const weatherKinds = ['FORECAST', 'OBSERVATION'] as const
export const weatherStates = ['DRAFT', 'VERIFIED', 'RETURNED', 'WITHDRAWN'] as const
export const weatherActions = ['CREATE', 'CORRECT', 'VERIFY', 'RETURN', 'REQUEST_WITHDRAWAL', 'REFUSE_WITHDRAWAL', 'WITHDRAW'] as const
export const weatherValues = ['windKnots', 'gustKnots', 'waveMetres', 'visibilityMiles', 'currentKnots'] as const
export type WeatherValue = typeof weatherValues[number]
export type WeatherInputs = Readonly<{ kind: typeof weatherKinds[number]; source: string; issuedAt: string; validFrom: string; validTo: string; location: string; notes: string | null } & Record<WeatherValue, number | null>>
export type WeatherHistory = Readonly<{ revision: number; action: typeof weatherActions[number]; state: typeof weatherStates[number]; actorId: string | null; reason: string | null; savedAt: string; inputs: WeatherInputs }>
// Somebody asked for the withdrawal. The record goes on counting until a person who neither asked for it nor wrote the record confirms it.
export type WeatherWithdrawal = Readonly<{ actorId: string; reason: string; requestedAt: string; canConfirm: boolean; canRefuse: boolean }>
export type WeatherRow = Readonly<{ id: string; vesselId: string; vesselName: string; jobId: string; jobType: string | null; operationArea: string | null; state: typeof weatherStates[number]; revision: number; version: number
  inputs: WeatherInputs; createdBy: string | null; createdAt: string; savedAt: string; fresh: boolean | null; canWrite: boolean
  // boundArea and currentRequest: the place the record was written for, and whether the request is still the same one. Otherwise it does not count.
  canReview: boolean; boundArea: string | null; currentRequest: boolean; history: WeatherHistory[] | null; withdrawal: WeatherWithdrawal | null }>
export type WeatherJob = Readonly<{ id: string; vesselId: string; vesselName: string; jobType: string | null; operationArea: string | null; requestedStart: string | null; requestedEnd: string | null; canWrite: boolean }>
export type WeatherAssessment = Readonly<{ assignmentId: string; tugId: string; from: string; to: string; result: 'PASS' | 'FAIL' | 'UNKNOWN'; reasons: string[] }>
export type WeatherPage = Readonly<{ items: WeatherRow[]; offset: number; limit: number; total: number; jobs: WeatherJob[]; jobsTruncated: boolean; limitRule: number | null; maximumAgeMinutes: number | null; observationAgeMinutes: number | null; startWithinMinutes: number | null; assessments: WeatherAssessment[]; asOf: string }>

const value: Check<number | null> = (v): v is number | null => v === null || typeof v === 'number' && Number.isFinite(v) && v >= 0
const string: Check<string> = (v): v is string => typeof v === 'string'
const inputs = rec<WeatherInputs>({ kind: one(weatherKinds), source: text, issuedAt: time, validFrom: time, validTo: time, location: text, notes: nul(string), windKnots: value, gustKnots: value, waveMetres: value, visibilityMiles: value, currentKnots: value } as never)
const past = rec<WeatherHistory>({ revision: int, action: one(weatherActions), state: one(weatherStates), actorId: nul(guid), reason: nul(string), savedAt: time, inputs } as never)
const row = rec<WeatherRow>({ id: guid, vesselId: guid, vesselName: string, jobId: guid, jobType: nul(text), operationArea: nul(string), state: one(weatherStates), revision: int, version: int, inputs, createdBy: nul(guid), createdAt: time, savedAt: time,
  fresh: nul(bool), canWrite: bool, canReview: bool, boundArea: nul(string), currentRequest: bool, history: nul(arr(past, 200)), withdrawal: nul(rec<WeatherWithdrawal>({ actorId: guid, reason: text, requestedAt: time, canConfirm: bool, canRefuse: bool } as never)) } as never)
const job = rec<WeatherJob>({ id: guid, vesselId: guid, vesselName: string, jobType: nul(text), operationArea: nul(string), requestedStart: nul(time), requestedEnd: nul(time), canWrite: bool } as never)
const assessment = rec<WeatherAssessment>({ assignmentId: guid, tugId: guid, from: time, to: time, result: one(['PASS', 'FAIL', 'UNKNOWN']), reasons: arr(text, 1000) } as never)
const page = rec<WeatherPage>({ items: arr(row, 200), offset: int, limit: int, total: int, jobs: arr(job, 500), jobsTruncated: bool, limitRule: nul(int), maximumAgeMinutes: nul(int), observationAgeMinutes: nul(int), startWithinMinutes: nul(int), assessments: arr(assessment, 50), asOf: time } as never)
function decode<T>(check: Check<T>, v: unknown, more: (v: T) => boolean = () => true): T { if (!check(v) || !more(v)) throw new ApiError(502, 'invalid_contract'); return v }
// Nothing else may happen to a record while its withdrawal waits for the second person.
const reviewable = (r: WeatherRow) => (!r.canReview || r.state === 'DRAFT') && (r.withdrawal === null || r.state !== 'WITHDRAWN' && !r.canWrite && !r.canReview)
// An age is judged only against an approved limit setting; without one nothing may be called fresh, and no check may pass.
export const decodeWeatherPage = (v: unknown) => decode(page, v, p => [p.maximumAgeMinutes, p.observationAgeMinutes, p.startWithinMinutes].every(m => (m === null) === (p.limitRule === null)) && p.items.every(reviewable) && (p.limitRule !== null || p.items.every(i => i.fresh === null) && p.assessments.every(a => a.result !== 'PASS')))
export const decodeWeatherRow = (v: unknown) => decode(row, v, reviewable)

const sorts: Readonly<Record<string, string>> = { validFrom: 'validFrom', issuedAt: 'issuedAt', source: 'source', location: 'location' }
const id = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
export function weatherPath(query: GridQuery): string {
  const p = new URLSearchParams(), f = query.filters
  if (f.vessel && id.test(f.vessel)) p.set('vessel', f.vessel)
  if (f.job && id.test(f.job)) p.set('job', f.job)
  if ((weatherKinds as readonly string[]).includes(f.kind ?? '')) p.set('kind', f.kind)
  if ((weatherStates as readonly string[]).includes(f.state ?? '')) p.set('state', f.state)
  if (query.q.trim()) p.set('q', query.q.trim().slice(0, 200))
  if (query.sort && sorts[query.sort]) p.set('sort', (query.dir === 'desc' ? '-' : '') + sorts[query.sort])
  p.set('offset', String((query.page - 1) * query.pageSize)); p.set('limit', String(query.pageSize))
  return `tug-weather?${p.toString()}`
}
export const weatherBase = '/app/tug-weather'
export const weatherListHref = (vessel: string, jobId: string) => `${weatherBase}?f.vessel=${vessel}&f.job=${jobId}`
export const weatherRecordHref = (r: Pick<WeatherRow, 'id' | 'vesselId'>, suffix = '', action = '') => `${weatherBase}/${r.id}${suffix}?vessel=${r.vesselId}${action ? `&action=${action}` : ''}`
export const listWeather = async (query: GridQuery, signal: AbortSignal) => decodeWeatherPage(await request<unknown>(weatherPath(query), signal))
export const readWeather = async (vessel: string, recordId: string, signal: AbortSignal) => decodeWeatherRow(await request<unknown>(`tug-weather/${recordId}?vesselId=${vessel}`, signal))

export type WeatherDraft = Readonly<{ kind: string; source: string; issuedAt: string; validFrom: string; validTo: string; location: string; notes: string } & Record<WeatherValue, string>>
const local = (iso: string) => { const d = new Date(iso), n = (v: number) => String(v).padStart(2, '0'); return `${d.getFullYear()}-${n(d.getMonth() + 1)}-${n(d.getDate())}T${n(d.getHours())}:${n(d.getMinutes())}` }
export const emptyWeather: WeatherDraft = { kind: '', source: '', issuedAt: '', validFrom: '', validTo: '', location: '', notes: '', windKnots: '', gustKnots: '', waveMetres: '', visibilityMiles: '', currentKnots: '' }
export const weatherDraft = (i: WeatherInputs): WeatherDraft => ({ kind: i.kind, source: i.source, issuedAt: local(i.issuedAt), validFrom: local(i.validFrom), validTo: local(i.validTo), location: i.location, notes: i.notes ?? '',
  ...Object.fromEntries(weatherValues.map(k => [k, i[k] === null ? '' : String(i[k])])) as Record<WeatherValue, string> })
const maximum: Record<WeatherValue, number> = { windKnots: 250, gustKnots: 250, waveMetres: 40, visibilityMiles: 100, currentKnots: 250 }
const number = (v: string) => v.trim().replace(',', '.')
/** The same limits as TugWeatherPolicy.Invalid, so that a person sees the wrong field before sending; the server decides. */
export function weatherErrors(d: WeatherDraft, now: number): Partial<Record<keyof WeatherDraft, 'required' | 'invalid' | 'time'>> {
  const e: Partial<Record<keyof WeatherDraft, 'required' | 'invalid' | 'time'>> = {}
  for (const k of ['kind', 'source', 'issuedAt', 'validFrom', 'validTo', 'location'] as const) if (!d[k].trim()) e[k] = 'required'
  const at = (k: 'issuedAt' | 'validFrom' | 'validTo') => Date.parse(d[k]), issued = at('issuedAt'), from = at('validFrom'), to = at('validTo')
  if (!e.issuedAt && !(issued <= now)) e.issuedAt = 'invalid'
  if (!e.validTo && !e.validFrom && (!(to > from) || to - from > 16 * 86_400_000 || !e.issuedAt && (d.kind === 'OBSERVATION' && to > issued || d.kind === 'FORECAST' && to <= issued))) e.validTo = 'time'
  for (const k of weatherValues) { const v = number(d[k]); if (v !== '' && (!/^\d{1,3}(?:\.\d{1,2})?$/.test(v) || Number(v) > maximum[k])) e[k] = 'invalid' }
  if (!e.windKnots && !e.gustKnots && d.windKnots.trim() && d.gustKnots.trim() && Number(number(d.gustKnots)) < Number(number(d.windKnots))) e.gustKnots = 'invalid'
  return e
}
const instant = (v: string) => new Date(v).toISOString()
export const weatherInputs = (d: WeatherDraft): WeatherInputs => ({ kind: d.kind as WeatherInputs['kind'], source: d.source.trim(), issuedAt: instant(d.issuedAt), validFrom: instant(d.validFrom), validTo: instant(d.validTo), location: d.location.trim(),
  ...Object.fromEntries(weatherValues.map(k => [k, d[k].trim() === '' ? null : Number(number(d[k]))])) as Record<WeatherValue, number | null>, notes: d.notes.trim() || null })
/** Server field names of a 422 weather_record_invalid to the fields of this form. */
export const weatherField: Readonly<Record<string, keyof WeatherDraft>> = { kind: 'kind', source: 'source', location: 'location', notes: 'notes', issued_at: 'issuedAt', valid_to: 'validTo', wind: 'windKnots', gust: 'gustKnots', wave: 'waveMetres', visibility: 'visibilityMiles', current: 'currentKnots' }

// A refusal names the fields it is about (sendAssessmentCommand reads `missing`).
const post = async (path: string, vessel: string, body: object, csrf: string, key: string, signal: AbortSignal) =>
  decodeWeatherRow(await sendAssessmentCommand({ method: 'POST', path: `tug-weather${path}?vesselId=${vessel}`, key, body: JSON.stringify(body), scope: vessel }, csrf, signal))
export const createWeather = (vessel: string, body: { id: string; jobId: string; inputs: WeatherInputs }, csrf: string, key: string, signal: AbortSignal) => post('', vessel, body, csrf, key, signal)
export const correctWeather = (vessel: string, recordId: string, body: { expectedVersion: number; inputs: WeatherInputs; reason: string }, csrf: string, key: string, signal: AbortSignal) => post(`/${recordId}/corrections`, vessel, body, csrf, key, signal)
export const withdrawWeather = (vessel: string, recordId: string, body: { expectedVersion: number; reason: string }, csrf: string, key: string, signal: AbortSignal) => post(`/${recordId}/withdraw`, vessel, body, csrf, key, signal)
export const settleWithdrawal = (vessel: string, recordId: string, body: { expectedVersion: number; decision: 'CONFIRM' | 'REFUSE'; reason: string }, csrf: string, key: string, signal: AbortSignal) => post(`/${recordId}/withdraw/decision`, vessel, body, csrf, key, signal)
export const reviewWeather = (vessel: string, recordId: string, body: { expectedVersion: number; decision: 'VERIFY' | 'RETURN'; reason: string }, csrf: string, key: string, signal: AbortSignal) => post(`/${recordId}/review`, vessel, body, csrf, key, signal)
