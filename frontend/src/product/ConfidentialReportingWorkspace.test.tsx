import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ConfidentialReportingWorkspace, confidentialRoute } from './ConfidentialReportingWorkspace'
import { decodeChannel, emptyDraft } from './safety-events-api'
import { changeAppLanguage } from '../i18n'
import { standardBar } from '../test/form-action-bar'

// SCREENS-REMAINING-A. Synthetic identities and FICTIONAL content only.
const vessel = '11111111-1111-4111-8111-111111111111', eventId = '22222222-2222-4222-8222-222222222222', other = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const channel = (patch: object = {}) => ({ schemaVersion: 'INCIDENT_CHANNEL_V1', vesselId: vessel, state: 'AVAILABLE', supportedIdentityModes: ['CONFIDENTIAL'], submitRouteKeys: ['AUTHENTICATED_PROTECTED'],
  contactPreferences: ['IN_APP_FOLLOW_UP', 'NONE'], anonymousChannel: 'UNAVAILABLE', privacyNotice: 'NOT_CONFIGURED', procedure: 'NOT_CONFIGURED', rule: null, ...patch })
const line = (key: string, area: string, text = 'FICTIONAL ' + key) => ({ key, text, area, required: null, allowNotApplicable: null })
const texts = (patch: object = {}) => ({ id: eventId, kind: 'CONFIDENTIAL_REPORTING_RULE', revision: 2, state: 'APPROVED', title: 'FICTIONAL rule', basis: 'FICTIONAL', items: [line('N1', 'PRIVACY_NOTICE', '<i>FICTIONAL notice</i>'), line('P1', 'REPORTING_PROCEDURE')],
  acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: '2026-12-04T08:00:00+00:00', ...patch })
const closed = { state: 'UNAVAILABLE', supportedIdentityModes: [], submitRouteKeys: [], contactPreferences: [] }
const can = { edit: false, submit: false, withdraw: false, triage: false, readIdentity: false, message: false, investigate: false, reviewInvestigation: false, createAction: false, close: false }
const report = (patch: object = {}) => ({ id: eventId, vesselId: vessel, eventNo: 'SE-FICTIONAL-1', revision: 1, version: 7, state: 'DRAFT', reportingMode: 'CONFIDENTIAL', fields: { ...emptyDraft(), category: 'FATIGUE' }, hash: 'A'.repeat(64),
  missing: [], reporter: { mode: 'CONFIDENTIAL', actorId: null, isCurrentActor: true }, severity: null, severityClaim: null, investigationRequired: null, severityPolicy: 'UNCONFIGURED', origin: 'ONLINE', createdAt: '2026-12-04T08:00:00+00:00',
  savedAt: '2026-12-04T08:00:00+00:00', submittedAt: null, closedBy: null, closedAt: null, closureReason: null, triages: [], investigation: null, actions: [], effectiveness: 'WITHHELD', closureBlockers: [], messages: [],
  can: { ...can, edit: true, submit: true }, followUpSecret: null, provenance: 'UserDeclaredUnverified', sourceVersion: 'synthetic', ...patch })
const fetcher = vi.fn()
let reads: string[] = [], writes: { url: string; init: RequestInit }[] = [], answer: unknown = channel(), reply: (() => Response)[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  reads = []; writes = []; answer = channel(); reply = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: other, tenantId: other, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST' || init?.method === 'PUT') { writes.push({ url, init }); return reply.shift()!() }
    reads.push(url)
    return url.includes('/confidential-reporting?') ? json(answer) : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (tail = `?vessel=${vessel}`) => { history.replaceState(null, '', '/app/confidential-reporting' + tail); return render(<ConfidentialReportingWorkspace/>) }

it('takes only a vessel in the address, never a report or a code', () => {
  expect(confidentialRoute(`/app/confidential-reporting?vessel=${vessel}`)).toEqual({ vessel, invalid: false })
  for (const bad of ['?vessel=x', '?vessel=', `?vessel=${vessel}&event=${eventId}`, '?token=x', `/${vessel}`]) expect(confidentialRoute('/app/confidential-reporting' + bad).invalid, bad).toBe(true)
})

it('refuses channel facts that hold a count, an anonymous mode or an invented notice', () => {
  expect(decodeChannel(channel(), vessel).state).toBe('AVAILABLE'); expect(decodeChannel(channel(closed), vessel).state).toBe('UNAVAILABLE')
  for (const bad of [channel({ openReports: 3 }), channel({ vesselId: other }), channel({ supportedIdentityModes: ['CONFIDENTIAL', 'ANONYMOUS'] }), channel({ privacyNotice: 'REV-1' }), channel({ privacyNotice: 'AVAILABLE', procedure: 'AVAILABLE' }), channel({ privacyNotice: 'AVAILABLE', procedure: 'AVAILABLE', rule: texts({ items: [line('N1', 'PRIVACY_NOTICE')] }) }), channel({ ...closed, submitRouteKeys: ['AUTHENTICATED_PROTECTED'] })])
    expect(() => decodeChannel(bad, vessel)).toThrow()
})

it('writes a confidential draft through the safety event flow, submits it and keeps it out of the address', async () => {
  const user = userEvent.setup()
  reply = [() => json(report()), () => json(report({ state: 'SUBMITTED', version: 8, can, followUpSecret: 'A'.repeat(22) + '.' + 'B'.repeat(43) }))]
  open()
  expect(await screen.findByText(/the report is confidential, not anonymous/)).toBeTruthy()
  expect(screen.getByText(/Privacy notice/).textContent).toContain('Not configured'); expect(screen.getByText(/Anonymous channel/).textContent).toContain('Unavailable')
  expect(screen.queryByLabelText('Named')).toBeNull()
  await user.selectOptions(screen.getByLabelText('Event type'), 'FATIGUE')
  await user.click(screen.getByRole('button', { name: 'Save draft' }))
  await user.click(await screen.findByRole('button', { name: 'Submit report' }))
  expect((await screen.findByTestId('follow-up-secret')).textContent).toHaveLength(66)
  expect(screen.getByTestId('reporter').textContent).toBe('You (kept confidential)')
  expect(writes.map(w => w.url)).toEqual([`/api/v1/safety-events?vesselId=${vessel}`, `/api/v1/safety-events/${eventId}/submit?vesselId=${vessel}`])
  expect(JSON.parse(String(writes[0].init.body))).toMatchObject({ reportingMode: 'CONFIDENTIAL', contactPreference: 'IN_APP_FOLLOW_UP', fields: { category: 'FATIGUE' } })
  expect(location.search).toBe(`?vessel=${vessel}`)
  expect(reads.every(url => url.includes('/confidential-reporting?') || url.includes(`/safety-events/${eventId}/files?`) || url.includes('/safety-events/people?') || url.includes('/me/notices') ||
    // NP-01: the event's own readiness change panel (who may confirm a lowered severity); the server decides what it shows.
    url.endsWith(`/readiness-changes/${vessel}/SAFETY_EVENT/${eventId}`))).toBe(true)
})

it('keeps an uncertain command for an exact retry', async () => {
  const user = userEvent.setup()
  reply = [() => { throw new TypeError('network') }, () => json(report())]
  open()
  await user.click(await screen.findByRole('button', { name: 'Save draft' }))
  const save = screen.getByRole('button', { name: 'Save draft' })
  await waitFor(() => expect((save as HTMLButtonElement).disabled).toBe(true))
  await user.click(await screen.findByRole('button', { name: 'Retry the same command' }))
  await screen.findByRole('button', { name: 'Submit report' })
  expect(writes[1].init.body).toBe(writes[0].init.body); expect(new Headers(writes[1].init.headers).get('Idempotency-Key')).toBe(new Headers(writes[0].init.headers).get('Idempotency-Key'))
})

it('shows the texts of the approved company rule with the version, and names the missing rule', async () => {
  const first = open(); expect(await screen.findByRole('button', { name: 'Open company rules' })).toBeTruthy(); first.unmount()
  answer = channel({ privacyNotice: 'AVAILABLE', procedure: 'AVAILABLE', rule: texts() }); open()
  expect((await screen.findByText('<i>FICTIONAL notice</i>')).closest('[data-text]')?.getAttribute('data-text')).toBe('PRIVACY_NOTICE'); expect(screen.getByText('FICTIONAL P1')).toBeTruthy()
  expect(document.querySelector('[data-rule-revision="2"]')).not.toBeNull(); expect(screen.queryByText('Not configured')).toBeNull()
})

it('offers no form while the channel is closed or its answer is not valid', async () => {
  answer = channel(closed)
  const first = open()
  expect(await screen.findByText(/closed for this session/)).toBeTruthy(); expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
  first.unmount(); answer = channel({ count: 0 }); open()
  expect(await screen.findByText('The service is unavailable. Try again.')).toBeTruthy(); expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
})

it('lists the vessels on the standard grid without a CSV export and opens the channel of the chosen one', async () => {
  const user = userEvent.setup()
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: other, tenantId: other, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes('/vessels?')) return json({ items: [{ id: vessel, companyId: other, code: 'FIC-1', name: 'FICTIONAL Vessel', kind: 'Ship', status: 'Active', version: 1, canEdit: false }], offset: 0, limit: 25, hasMore: false })
    reads.push(url)
    return url.includes('/confidential-reporting?') ? json(answer) : json({}, 404)
  })
  open('')
  const grid = (await screen.findByText('FIC-1 · FICTIONAL Vessel')).closest('section')!
  // Nothing of this channel leaves the page as a file.
  expect(document.querySelector('[data-command="export"]')).toBeNull()
  expect(screen.queryByRole('button', { name: /export|csv/i })).toBeNull()
  await user.click(within(grid).getByRole('radio'))
  await user.click(within(grid.querySelector<HTMLElement>('.entity-grid__selection')!).getByRole('button', { name: 'View' }))
  expect(location.search).toBe(`?vessel=${vessel}`)
  expect(await screen.findByText(/the report is confidential, not anonymous/)).toBeTruthy()
})

it('PO6-D: ends the report form with Cancel before its save, fixed to the bottom, and Cancel drops what was written', async () => {
  const user = userEvent.setup()
  open()
  await user.selectOptions(await screen.findByLabelText('Event type'), 'FATIGUE')
  const shown = standardBar(); expect(shown.order).toEqual(['Cancel', 'Save draft']); expect(shown.inForm).toBe(true)
  await user.click(within(shown.bar).getByRole('button', { name: 'Cancel' }))
  await waitFor(() => expect((screen.getByLabelText('Event type') as HTMLSelectElement).value).toBe(''))
  expect(writes).toHaveLength(0)
})
