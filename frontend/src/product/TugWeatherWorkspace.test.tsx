import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { TugWeatherWorkspace } from './TugWeatherWorkspace'
import { decodeWeatherPage, emptyWeather, weatherErrors, weatherInputs, weatherPath } from './tug-weather-api'
import { ruleCopyOf, ruleWord } from './CompanyRuleParts'
import { ruleShape } from './company-rule-api'
import { showAllColumns } from './list-grid.test-helper'

// NP-02: Römorkaj hava durumu. Mocked API only; synthetic ids and FICTIONAL text.
const a = '66666666-6666-4666-8666-666666666661', b = '66666666-6666-4666-8666-666666666662', tug = '77777777-7777-4777-8777-777777777771', jobId = '88888888-8888-4888-8888-888888888881', actor = '44444444-4444-4444-8444-444444444444'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const inputs = { kind: 'FORECAST', source: 'KURGUSAL hava servisi', issuedAt: '2026-12-15T06:00:00Z', validFrom: '2026-12-15T08:00:00Z', validTo: '2026-12-15T20:00:00Z', location: 'KURGUSAL liman', windKnots: 12, gustKnots: 18, waveMetres: 0.5, visibilityMiles: null, currentKnots: 1, notes: null }
const row = (patch: Record<string, unknown> = {}) => ({ id: a, vesselId: tug, vesselName: 'KURGUSAL römorkör', jobId, jobType: 'Harbour Towage', operationArea: 'KURGUSAL bölge', state: 'DRAFT', canReview: false, boundArea: 'KURGUSAL bölge', currentRequest: true, revision: 1, version: 5, inputs, createdBy: actor, createdAt: '2026-12-15T06:05:00Z', savedAt: '2026-12-15T06:05:00Z', fresh: null, canWrite: true, history: null, withdrawal: null, ...patch })
const job = { id: jobId, vesselId: tug, vesselName: 'KURGUSAL römorkör', jobType: 'Harbour Towage', operationArea: 'KURGUSAL bölge', requestedStart: '2026-12-15T09:00:00Z', requestedEnd: '2026-12-15T12:00:00Z', canWrite: true }
const page = (patch: Record<string, unknown> = {}) => ({ items: [row(), row({ id: b, state: 'WITHDRAWN', canWrite: false, createdBy: null })], offset: 0, limit: 25, total: 2, jobs: [job], jobsTruncated: false, limitRule: null, maximumAgeMinutes: null, observationAgeMinutes: null, startWithinMinutes: null, assessments: [], asOf: '2026-12-15T07:00:00Z', ...patch })
const fetcher = vi.fn()
let calls: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = [], refusal: Response | null = null, single: Record<string, unknown> = {}, list: Record<string, unknown> = page(), reviewer = false
beforeEach(async () => {
  await changeAppLanguage('tr', false); calls = []; refusal = null; single = {}; reviewer = false; list = page(); fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: actor, tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') {
      calls.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> })
      return refusal ?? json(row({ revision: 2, version: 6, history: [] }))
    }
    if (url.includes('/tug-weather?')) return json(list)
    if (url.includes(`/tug-weather/${a}?vesselId=${tug}`)) return json(row({ canReview: reviewer, canWrite: !reviewer, history: [{ revision: 1, action: 'CREATE', state: 'DRAFT', actorId: actor, reason: null, savedAt: '2026-12-15T06:05:00Z', inputs }], ...single }))
    return json({ code: 'resource_not_found' }, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('towage weather contract', () => {
  it('maps the grid query and never accepts a judgement without an approved limit setting', () => {
    const path = weatherPath({ ...defaultGridQuery, q: ' liman ', sort: 'validFrom', dir: 'desc', filters: { vessel: tug, job: jobId, kind: 'FORECAST', state: 'VERIFIED' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ vessel: tug, job: jobId, kind: 'FORECAST', state: 'VERIFIED', q: 'liman', sort: '-validFrom', offset: '0', limit: '25' })
    expect(weatherPath({ ...defaultGridQuery, sort: 'tenantId', filters: { vessel: 'x', kind: 'GUESS' } })).toBe('tug-weather?offset=0&limit=25')
    expect(decodeWeatherPage(page()).items[0].inputs.visibilityMiles).toBeNull()
    expect(() => decodeWeatherPage(page({ items: [row({ fresh: true })] }))).toThrow()
    expect(() => decodeWeatherPage(page({ assessments: [{ assignmentId: a, tugId: tug, from: inputs.validFrom, to: inputs.validTo, result: 'PASS', reasons: ['WholeWindowWithinApprovedLimits'] }] }))).toThrow()
    expect(() => decodeWeatherPage(page({ items: [row({ extra: 1 })] }))).toThrow()
    expect(() => decodeWeatherPage(page({ items: [row({ state: 'VERIFIED', canReview: true })] }))).toThrow()
    expect(() => decodeWeatherPage(page({ limitRule: 3, maximumAgeMinutes: 360 }))).toThrow()
  })
  it('refuses the same values as the server and sends an empty value as null, never as zero', () => {
    const now = Date.parse('2026-12-15T10:00:00Z'), draft = { ...emptyWeather, kind: 'OBSERVATION', source: 'KURGUSAL', location: 'KURGUSAL', issuedAt: '2026-12-15T06:00:00Z', validFrom: '2026-12-15T05:00:00Z', validTo: '2026-12-15T06:00:00Z', windKnots: '10', gustKnots: '10,5' }
    expect(weatherErrors(draft, now)).toEqual({})
    expect(weatherErrors(emptyWeather, now)).toEqual({ kind: 'required', source: 'required', issuedAt: 'required', validFrom: 'required', validTo: 'required', location: 'required' })
    expect(weatherErrors({ ...draft, validTo: '2026-12-15T07:00:00Z' }, now)).toEqual({ validTo: 'time' })
    expect(weatherErrors({ ...draft, issuedAt: '2026-12-16T06:00:00Z' }, now).issuedAt).toBe('invalid')
    expect(weatherErrors({ ...draft, gustKnots: '9', waveMetres: '41', visibilityMiles: 'iyi' }, now)).toEqual({ gustKnots: 'invalid', waveMetres: 'invalid', visibilityMiles: 'invalid' })
    expect(weatherInputs(draft)).toMatchObject({ windKnots: 10, gustKnots: 10.5, waveMetres: null, visibilityMiles: null, currentKnots: null, notes: null })
  })
  it('names every limit of the company rule in words', () => {
    const areas = ruleShape.TUG_WEATHER_LIMITS.areas!
    expect(areas).toHaveLength(37)
    for (const language of ['tr', 'en'] as const) for (const area of areas) expect(ruleWord(ruleCopyOf(language), 'ar_' + area), area).not.toBe(area)
    expect(ruleWord(ruleCopyOf('en'), 'ar_HARBOUR_TOWAGE__VISIBILITY_MIN')).toContain('Visibility · lower limit (NM)')
  })
})

describe('towage weather page', () => {
  it('keeps a record in force until a person who neither asked for the withdrawal nor wrote it confirms', async () => {
    const user = userEvent.setup(), asked = { actorId: actor, reason: 'KURGUSAL yanlış iş', requestedAt: '2026-12-15T06:10:00Z', canConfirm: false, canRefuse: true }, pending = { state: 'VERIFIED', canWrite: false, withdrawal: asked }
    expect(() => decodeWeatherPage(page({ items: [row({ ...pending, canWrite: true })] }))).toThrow(); expect(() => decodeWeatherPage(page({ items: [row({ ...pending, state: 'WITHDRAWN' })] }))).toThrow()
    list = page({ items: [row(pending), row({ id: b })] }); history.replaceState(null, '', '/app/tug-weather'); let view = render(<TugWeatherWorkspace/>); const grid = await screen.findByRole('table'), pick = await within(grid).findAllByRole('radio')
    expect(within(grid).getByText('Geri çekme istendi')).toBeInTheDocument(); await user.click(pick[1]); expect(screen.getByRole('button', { name: 'Geri çekmeyi onayla' })).toBeDisabled()
    await user.click(pick[0]); expect(screen.getByRole('button', { name: 'Geri çekmeyi onayla' })).toBeEnabled(); expect(screen.getByRole('button', { name: 'Düzelt' })).toBeDisabled(); view.unmount()
    // The requester and the writer may take the request back only.
    single = pending; history.replaceState(null, '', `/app/tug-weather/${a}?vessel=${tug}&action=settle`); view = render(<TugWeatherWorkspace/>)
    let section = (await screen.findByLabelText('Gerekçe')).closest('section')!; const blocked = within(section).getByRole('button', { name: 'Geri çekmeyi onayla' }); expect(blocked).toBeDisabled(); expect(blocked).toHaveAccessibleDescription('Geri çekmeyi isteyen kişi ve kaydı yazanlar bunu onaylayamaz.')
    await user.type(within(section).getByLabelText('Gerekçe'), 'KURGUSAL kayıt doğru'); await user.click(within(section).getByRole('button', { name: 'Kaydı koru' })); await waitFor(() => expect(calls).toHaveLength(1)); view.unmount()
    expect(calls[0].url).toContain(`/tug-weather/${a}/withdraw/decision?vesselId=${tug}`); expect(calls[0].body).toEqual({ expectedVersion: 5, decision: 'REFUSE', reason: 'KURGUSAL kayıt doğru' })
    single = { ...pending, withdrawal: { ...asked, canConfirm: true } }; history.replaceState(null, '', `/app/tug-weather/${a}?vessel=${tug}&action=settle`); render(<TugWeatherWorkspace/>)
    section = (await screen.findByLabelText('Gerekçe')).closest('section')!; await user.type(within(section).getByLabelText('Gerekçe'), 'KURGUSAL yanlış iş'); await user.click(within(section).getByRole('button', { name: 'Geri çekmeyi onayla' }))
    await waitFor(() => expect(calls).toHaveLength(2)); expect(calls[1].body).toMatchObject({ decision: 'CONFIRM' })
  }, 20000) // three renders of the grid and the record page; over 5 s on a loaded machine (also on main)
  it('lets only a second person verify or return a record, with a reason', async () => {
    const user = userEvent.setup(); list = page({ items: [row(), row({ id: b, canWrite: false, canReview: true, currentRequest: false })] })
    history.replaceState(null, '', '/app/tug-weather'); const view = render(<TugWeatherWorkspace/>); const grid = await screen.findByRole('table'), pick = await within(grid).findAllByRole('radio')
    await user.click(pick[0]); expect(screen.getByRole('button', { name: 'Doğrula' })).toBeDisabled()
    await user.click(pick[1]); expect(screen.getByRole('button', { name: 'Doğrula' })).toBeEnabled(); expect(within(grid).getByText('Güncel iş için geçerli değil')).toBeInTheDocument(); view.unmount()
    reviewer = true; history.replaceState(null, '', `/app/tug-weather/${a}?vessel=${tug}&action=review`); render(<TugWeatherWorkspace/>)
    const reason = await screen.findByLabelText('Gerekçe'), section = reason.closest('section')!
    await user.click(within(section).getByRole('button', { name: 'Doğrula' })); expect(calls).toHaveLength(0); expect(reason).toHaveAttribute('aria-invalid', 'true')
    await user.type(reason, 'KURGUSAL bültenle aynı'); await user.click(within(section).getByRole('button', { name: 'Doğrula' })); await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toContain(`/tug-weather/${a}/review?vesselId=${tug}`); expect(calls[0].body).toEqual({ expectedVersion: 5, decision: 'VERIFY', reason: 'KURGUSAL bültenle aynı' })
  }, 20000)
  it('opens on the grid, shows a missing value as unknown and says why a withdrawn record cannot change', async () => {
    const user = userEvent.setup(); history.replaceState(null, '', '/app/tug-weather'); render(<TugWeatherWorkspace/>)
    const grid = await screen.findByRole('table')
    await showAllColumns()
    expect((await within(grid).findAllByText('KURGUSAL hava servisi'))).toHaveLength(2)
    expect(within(grid).getAllByText('Bilinmiyor').length).toBeGreaterThanOrEqual(2)
    expect(document.querySelector('[data-state="not-configured"]')).not.toBeNull()
    const pick = within(grid).getAllByRole('radio')
    await user.click(pick[1]); expect(screen.getByRole('button', { name: 'Düzelt' })).toBeDisabled(); expect(screen.getByRole('button', { name: 'Geri çekme iste' })).toBeDisabled()
    await user.click(pick[0]); expect(screen.getByRole('button', { name: 'Düzelt' })).toBeEnabled()
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('shows the check of the planned time for a chosen job with a way to the readiness page', async () => {
    list = page({ limitRule: 3, maximumAgeMinutes: 360, observationAgeMinutes: 60, startWithinMinutes: 120, items: [row({ fresh: false })], total: 1, assessments: [{ assignmentId: b, tugId: tug, from: inputs.validFrom, to: inputs.validTo, result: 'UNKNOWN', reasons: ['WeatherRecordStale', 'WeatherValueMissing:WaterCurrent'] }] })
    history.replaceState(null, '', `/app/tug-weather?f.vessel=${tug}&f.job=${jobId}`); render(<TugWeatherWorkspace/>)
    expect(await screen.findByText('Bir hava durumu kaydı çok eski')).toBeInTheDocument()
    expect(screen.getByText('Bir hava değeri eksik: Su akıntısı')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Operasyon hazırlık kapısı' })).toHaveAttribute('href', `/app/tug-readiness?vessel=${tug}&assignment=${b}`)
    expect(fetcher.mock.calls.some(([url]) => String(url).includes(`job=${jobId}`))).toBe(true)
  })
  it('records a forecast for the job it came from and shows which field the server refused', async () => {
    const user = userEvent.setup(); history.replaceState(null, '', `/app/tug-weather/new?job=${jobId}`); render(<TugWeatherWorkspace/>)
    await user.selectOptions(await screen.findByLabelText('Tür'), 'FORECAST')
    await user.click(screen.getByRole('button', { name: 'Kaydet' })); expect(screen.getByLabelText('Kaynak')).toHaveAttribute('aria-invalid', 'true'); expect(calls).toHaveLength(0)
    await user.type(screen.getByLabelText('Kaynak'), 'KURGUSAL hava servisi'); await user.type(screen.getByLabelText('Yer'), 'KURGUSAL liman')
    for (const [label, value] of [['Yayın zamanı', '2026-01-01T06:00'], ['Geçerlilik başlangıcı', '2026-01-01T07:00'], ['Geçerlilik sonu', '2026-01-01T19:00']]) fireEvent.change(screen.getByLabelText(label), { target: { value } })
    await user.type(screen.getByLabelText('Rüzgâr (kn)'), '12')
    refusal = json({ code: 'weather_record_invalid', missing: ['location'], correlationId: 'x' }, 422)
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(screen.getByLabelText('Yer')).toHaveAttribute('aria-invalid', 'true'))
    refusal = null; await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(window.location.pathname).toBe(`/app/tug-weather/${a}`))
    expect(calls[1].url).toContain(`tug-weather?vesselId=${tug}`); expect(calls[1].body).toMatchObject({ jobId, inputs: { kind: 'FORECAST', windKnots: 12, gustKnots: null, currentKnots: null } })
    expect(calls[1].headers['X-CSRF-TOKEN']).toBe('synthetic-only'); expect(calls[1].headers['Idempotency-Key']).toBe(calls[0].headers['Idempotency-Key'])
  })
  it('UXF-10: puts Vazgeç first and Kaydet last, keeps Kaydet open and names the open fields in a summary without sending', async () => {
    const user = userEvent.setup(); history.replaceState(null, '', `/app/tug-weather/new?job=${jobId}`); render(<TugWeatherWorkspace/>)
    await screen.findByLabelText('Tür'); const save = screen.getByRole('button', { name: 'Kaydet' }), bar = save.closest('.record-form-actions') as HTMLElement
    expect(within(bar).getAllByRole('button')[0]).toHaveTextContent('Vazgeç'); expect(within(bar).getAllByRole('button').at(-1)).toBe(save); expect(save).toBeEnabled()
    await user.click(save)
    const summary = document.querySelector('.form-error-summary')!; expect(summary).not.toBeNull(); expect(summary).toHaveTextContent('Kaynak'); expect(summary).toHaveFocus(); expect(calls).toHaveLength(0)
  })
  it('corrects with a reason as a new revision and withdraws without deleting the history', async () => {
    const user = userEvent.setup(); history.replaceState(null, '', `/app/tug-weather/${a}/edit?vessel=${tug}`); const view = render(<TugWeatherWorkspace/>)
    const wind = await screen.findByLabelText('Rüzgâr (kn)'); await user.clear(wind); await user.type(wind, '14')
    await user.click(screen.getByRole('button', { name: 'Kaydet' })); expect(calls).toHaveLength(0); expect(screen.getByLabelText('Gerekçe')).toHaveAttribute('aria-invalid', 'true')
    await user.type(screen.getByLabelText('Gerekçe'), 'KURGUSAL yazım düzeltmesi'); await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1)); expect(calls[0].url).toContain(`/tug-weather/${a}/corrections?vesselId=${tug}`)
    expect(calls[0].body).toEqual({ expectedVersion: 5, reason: 'KURGUSAL yazım düzeltmesi', inputs: { ...inputs, windKnots: 14 } })
    view.unmount(); history.replaceState(null, '', `/app/tug-weather/${a}?vessel=${tug}&action=withdraw`); render(<TugWeatherWorkspace/>)
    await user.type(await screen.findByLabelText('Gerekçe'), 'KURGUSAL yanlış iş'); const buttons = screen.getAllByRole('button', { name: 'Geri çekme iste' }); await user.click(buttons[buttons.length - 1])
    await waitFor(() => expect(calls).toHaveLength(2)); expect(calls[1].url).toContain(`/tug-weather/${a}/withdraw?vesselId=${tug}`); expect(calls[1].body).toEqual({ expectedVersion: 5, reason: 'KURGUSAL yanlış iş' })
  })
})
