import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { ApiError, request, session } from './api'
import { PhotoReadingPanel } from './PhotoReadingPanel'
import { decodeDraft, decodePhotoPage } from './photo-reading-api'

// RAD-007-S1: the AI suggestion is never a reading. Only a person's confirmation (with an editable value) is sent; an unreadable answer
// carries no number; a closed vision setting, an unknown provider or a unit mismatch closes the way instead of guessing.
vi.mock('./api', async () => ({ ...(await vi.importActual('./api')), request: vi.fn(), session: vi.fn() }))
vi.mock('./file-api', async () => ({ ...(await vi.importActual('./file-api')), filePage: vi.fn(async () => ({ available: true, canWrite: true, allowedTypes: ['image/jpeg', 'application/pdf'], maxBytes: 5_000_000, items: [] })) }))
const mocked = vi.mocked(request)
const vessel = '33333333-3333-4333-8333-333333333333', point = '44444444-4444-4444-8444-444444444444', file = '55555555-5555-4555-8555-555555555555', draftId = '66666666-6666-4666-8666-666666666666'
const actor = '77777777-7777-4777-8777-777777777777'
const draft = (over: object = {}) => ({ id: draftId, pointId: point, fileId: file, fileRevision: 1, task: 'METER_READING', state: 'SUGGESTED', readStatus: 'READ', suggestedValue: '12345.6',
  suggestedUnit: 'HOUR', confidence: 0.93, lowConfidence: false, failureCode: null, providerCode: 'SYNTHETIC', modelCode: 'synthetic-vision', promptVersion: 'v1', requestedBy: actor,
  requestedAt: '2026-12-25T08:00:00Z', answeredAt: '2026-12-25T08:00:05Z', decidedBy: null, decidedAt: null, decisionReason: null, readingId: null,
  expiresAt: '2027-01-01T08:00:00Z', revision: 3, version: 2, provenance: 'AiSuggestionUnverified', ...over })
const pageOf = (over: object = {}) => ({ items: [draft()], visionEnabled: true, providerReady: true, canRequest: true, canDecide: true, lowConfidence: 0.8, draftDays: 7, pointUnit: 'HOUR', pointSource: 'MANUAL', ...over })
const posts = () => mocked.mock.calls.filter(call => call[2]?.method === 'POST')
let page: ReturnType<typeof pageOf>
beforeEach(() => {
  vi.clearAllMocks(); page = pageOf()
  vi.mocked(session).mockResolvedValue({ authenticated: true, tenantId: vessel, actorId: actor, csrfToken: 'synthetic-csrf' } as Awaited<ReturnType<typeof session>>)
  mocked.mockImplementation(async (path: string, _signal, init) => {
    if (path === 'auth/session') return { authenticated: true, csrfToken: 'synthetic-csrf' }
    if (init?.method === 'POST' && path.endsWith('/confirm')) return { draft: draft({ state: 'CONFIRMED', decidedBy: actor, version: 3, revision: 4 }), reading: null }
    if (init?.method === 'POST' && path.endsWith('/reject')) return { draft: draft({ state: 'REJECTED', decidedBy: actor, version: 3, revision: 4 }), reading: null }
    if (path.endsWith('/photo-drafts')) return page
    throw new ApiError(404, 'not_found')
  })
})
afterEach(() => cleanup())
const open = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Review' })); return within(await screen.findByTestId('photo-draft')) }

it('shows a suggestion as an unverified AI value and records only the value the person confirms', async () => {
  const changed = vi.fn()
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en" onChanged={changed}/>)
  const card = await open()
  expect(card.getByTestId('ai-badge')).toHaveTextContent('AI suggestion — not verified'); expect(card.getByTestId('suggested-value')).toHaveTextContent('12345.6 HOUR')
  expect(screen.getByTestId('photo-draft').querySelector('.pms-badge-recorded')).toBeNull()
  // The value is never prefilled: the person copies the suggestion on purpose or types the value.
  const value = card.getByRole('textbox', { name: /Value you confirm/ }); expect(value).toHaveValue('')
  expect(card.getByRole('button', { name: 'Confirm reading' })).toBeDisabled()
  fireEvent.click(card.getByRole('button', { name: 'Use suggestion' })); expect(value).toHaveValue('12345.6')
  // The person corrects the suggestion; the stored value is theirs.
  fireEvent.change(value, { target: { value: '12346.0' } }); fireEvent.click(card.getByRole('button', { name: 'Confirm reading' }))
  await waitFor(() => expect(changed).toHaveBeenCalled())
  const [path, , init] = posts()[0]
  expect(path).toBe(`equipment-hierarchy/${vessel}/measurement-points/${point}/photo-drafts/${draftId}/confirm`)
  expect(JSON.parse(init!.body as string)).toMatchObject({ expectedVersion: 2, value: '12346.0', reason: null }); expect((init!.headers as Record<string, string>)['Idempotency-Key']).toBeTruthy()
  expect(await screen.findByText('Reading recorded with your confirmation.')).toBeInTheDocument()
})

it('offers no number for an unreadable meter and needs a typed value; rejecting needs a reason', async () => {
  page = pageOf({ items: [draft({ state: 'UNREADABLE', readStatus: 'UNREADABLE', suggestedValue: null, confidence: null })] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  const card = await open()
  expect(card.queryByTestId('suggested-value')).toBeNull(); expect(card.getByText(/could not read the meter/)).toBeInTheDocument()
  expect(card.getByRole('textbox', { name: /Value you confirm/ })).toHaveValue(''); expect(card.getByRole('button', { name: 'Confirm reading' })).toBeDisabled()
  const reject = card.getByRole('button', { name: 'Reject draft' }); expect(reject).toBeDisabled()
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL glare on the gauge' } }); fireEvent.click(reject)
  await waitFor(() => expect(posts()).toHaveLength(1)); expect(posts()[0][0]).toMatch(/\/reject$/)
  expect(JSON.parse(posts()[0][2]!.body as string)).toEqual({ expectedVersion: 2, reason: 'FICTIONAL glare on the gauge' })
})

it('blocks confirmation when the read unit differs from the point unit', async () => {
  page = pageOf({ items: [draft({ suggestedUnit: 'KWH' })] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  const card = await open()
  expect(card.getByText(/read the unit KWH, but this point uses HOUR/)).toBeInTheDocument(); expect(card.getByRole('button', { name: 'Confirm reading' })).toBeDisabled()
})

it('explains a closed setting or provider instead of offering the camera', async () => {
  page = pageOf({ visionEnabled: false, items: [] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  expect(await screen.findByText(/turned off in the company AI settings/)).toBeInTheDocument()
  expect(screen.queryByTestId('camera-capture')).toBeNull(); expect(screen.queryByRole('button', { name: 'Upload and read' })).toBeNull(); cleanup()
  page = pageOf({ providerReady: false, items: [] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="tr"/>)
  expect(await screen.findByRole('note')).toHaveAttribute('data-blocked'); cleanup()
  page = pageOf({ canRequest: false, canDecide: false, items: [] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  expect(await screen.findByText('You do not have access to this information.')).toBeInTheDocument()
})

it('refuses wire answers that could make an unknown look accepted', () => {
  expect(decodeDraft(draft(), point).state).toBe('SUGGESTED')
  for (const bad of [{ state: 'ACCEPTED' }, { readStatus: 'UNREADABLE' }, { readStatus: 'MAYBE', suggestedValue: null }, { confidence: 1.5 }, { pointId: file }, { version: 1.5 },
    { provenance: 'AI_SUGGESTED' }, { provenance: 'UserVerified' }])
    expect(() => decodeDraft(draft(bad), point)).toThrow(expect.objectContaining({ code: 'invalid_photo_reading_contract' }))
  expect(() => decodePhotoPage({ ...pageOf(), visionEnabled: 'yes' }, point)).toThrow(expect.objectContaining({ code: 'invalid_photo_reading_contract' }))
})

it('closes confirm and reject while offline and explains why', async () => {
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  const card = await open()
  fireEvent.click(card.getByRole('button', { name: 'Use suggestion' }))
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL wrong meter' } })
  expect(card.getByRole('button', { name: 'Confirm reading' })).toBeEnabled(); expect(card.getByRole('button', { name: 'Reject draft' })).toBeEnabled()
  const online = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
  try {
    fireEvent(window, new Event('offline'))
    await waitFor(() => expect(card.getByRole('button', { name: 'Confirm reading' })).toBeDisabled())
    expect(card.getByRole('button', { name: 'Reject draft' })).toBeDisabled()
    expect(card.getByText(/Offline: photo reading needs a connection/)).toBeInTheDocument()
    fireEvent.click(card.getByRole('button', { name: 'Confirm reading' })); expect(posts()).toHaveLength(0)
  } finally { online.mockRestore() }
})

it('highlights a low-confidence suggestion without making it look accepted', async () => {
  page = pageOf({ items: [draft({ confidence: 0.41, lowConfidence: true })] })
  render(<PhotoReadingPanel vessel={vessel} point={point} pointCode="ME-RH" language="en"/>)
  const card = await open()
  expect(screen.getByTestId('photo-draft').querySelector('[data-low-confidence="true"]')).toHaveTextContent(/Low confidence/)
  expect(card.getByText('41%')).toBeInTheDocument(); expect(screen.getByTestId('photo-draft').querySelector('.pms-badge-recorded')).toBeNull()
})
