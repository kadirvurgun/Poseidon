import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { ApiError, request, session } from './api'
import { PhotoDefectPanel } from './PhotoDefectPanel'
import { decodeDefectPhotoDraft, decodeDefectPhotoPage } from './photo-defect-api'

// RAD-007-S2: the photo description is never a defect. The person writes the defect text (never prefilled); "nothing visible" is not an
// inspection result; an unreadable or failed answer carries no text; offline, a missing right or a closed setting closes the way.
vi.mock('./api', async () => ({ ...(await vi.importActual('./api')), request: vi.fn(), session: vi.fn() }))
vi.mock('./file-api', async () => ({ ...(await vi.importActual('./file-api')), filePage: vi.fn(async () => ({ available: true, canWrite: true, allowedTypes: ['image/jpeg', 'application/pdf'], maxBytes: 5_000_000, items: [] })) }))
const mocked = vi.mocked(request)
const vessel = '33333333-3333-4333-8333-333333333333', file = '55555555-5555-4555-8555-555555555555', draftId = '66666666-6666-4666-8666-666666666666'
const actor = '77777777-7777-4777-8777-777777777777', defect = '88888888-8888-4888-8888-888888888888'
const suggestion = 'FICTIONAL brown rust patch on the pump flange.'
const draft = (over: object = {}) => ({ id: draftId, vesselId: vessel, fileId: file, fileRevision: 1, task: 'DEFECT_OBSERVATION', state: 'SUGGESTED', observationStatus: 'OBSERVED',
  suggestedKind: 'CORROSION', suggestedText: suggestion, confidence: 0.88, lowConfidence: false, failureCode: null, providerCode: 'SYNTHETIC', modelCode: 'synthetic-vision',
  promptVersion: 'v1', requestedBy: actor, requestedAt: '2026-12-28T08:00:00Z', answeredAt: '2026-12-28T08:00:05Z', decidedBy: null, decidedAt: null, decisionReason: null,
  defectId: null, expiresAt: '2027-01-04T08:00:00Z', revision: 3, version: 2, provenance: 'AiSuggestionUnverified', ...over })
const pageOf = (over: object = {}) => ({ items: [draft()], visionEnabled: true, providerReady: true, canRequest: true, canDecide: true, lowConfidence: 0.7, draftDays: 7,
  kinds: ['CORROSION', 'LEAK', 'CRACK', 'DEFORMATION', 'WEAR', 'MISSING_PART', 'LOOSE_FASTENER', 'DAMAGED_INSULATION', 'CONTAMINATION', 'OTHER'], maxNotes: 4000, ...over })
const posts = () => mocked.mock.calls.filter(call => call[2]?.method === 'POST')
let page: ReturnType<typeof pageOf>
beforeEach(() => {
  vi.clearAllMocks(); page = pageOf()
  vi.mocked(session).mockResolvedValue({ authenticated: true, tenantId: vessel, actorId: actor, csrfToken: 'synthetic-csrf' } as Awaited<ReturnType<typeof session>>)
  mocked.mockImplementation(async (path: string, _signal, init) => {
    if (init?.method === 'POST' && path.endsWith('/confirm')) {
      const sent = JSON.parse(init.body as string) as { defectId: string }
      return { draft: draft({ state: 'CONFIRMED', decidedBy: actor, defectId: sent.defectId, version: 3, revision: 4 }) }
    }
    if (init?.method === 'POST' && path.endsWith('/reject')) return { draft: draft({ state: 'REJECTED', decidedBy: actor, version: 3, revision: 4 }) }
    if (path === `defect-photo-drafts/${vessel}`) return page
    throw new ApiError(404, 'not_found')
  })
})
let offline: { mockRestore: () => void } | null = null
afterEach(() => { cleanup(); offline?.mockRestore(); offline = null })
const open = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Review' })); return within(await screen.findByTestId('photo-defect-draft')) }

it('shows the description as an unverified AI suggestion and declares only the text the person writes', async () => {
  const changed = vi.fn(), opened = vi.fn()
  render(<PhotoDefectPanel vessel={vessel} language="en" onChanged={changed} onOpenDefect={opened}/>)
  const card = await open()
  expect(card.getByTestId('ai-badge')).toHaveTextContent('AI suggestion — not verified'); expect(card.getByTestId('suggested-kind')).toHaveTextContent('Corrosion')
  expect(card.getByTestId('suggested-text')).toHaveTextContent(suggestion)
  expect(screen.getByTestId('photo-defect-draft').querySelector('.pms-badge-recorded')).toBeNull()
  // The text is never prefilled: confirming needs the person's own text.
  const notes = card.getByRole('textbox', { name: /Defect description/ }); expect(notes).toHaveValue('')
  const confirm = card.getByRole('button', { name: 'Declare defect' }); expect(confirm).toBeDisabled()
  fireEvent.click(card.getByRole('button', { name: 'Add suggestion to text' })); expect(notes).toHaveValue(suggestion)
  fireEvent.change(notes, { target: { value: 'FICTIONAL rust on the flange of the ballast pump, about 5 cm.' } }); fireEvent.click(confirm)
  await waitFor(() => expect(changed).toHaveBeenCalled())
  const [path, , init] = posts()[0]
  expect(path).toBe(`defect-photo-drafts/${vessel}/${draftId}/confirm`)
  const body = JSON.parse(init!.body as string)
  expect(body).toMatchObject({ expectedVersion: 2, notes: 'FICTIONAL rust on the flange of the ballast pump, about 5 cm.', reason: null })
  // The person stated no observation time: none is sent, the declaration keeps it Missing (never the upload time).
  expect(body).not.toHaveProperty('observedAt')
  expect(body.defectId).toMatch(/^[0-9a-f-]{36}$/); expect((init!.headers as Record<string, string>)['Idempotency-Key']).toBeTruthy()
  expect(await screen.findByText(/Defect declared with your confirmation/)).toBeInTheDocument()
  // The created defect opens by its id in the address.
  const link = screen.getByTestId('photo-defect-link'); expect(link).toHaveAttribute('href', `/app/defects/${vessel}?id=${body.defectId}`)
  fireEvent.click(link); expect(opened).toHaveBeenCalledWith(`/app/defects/${vessel}?id=${body.defectId}`)
})

it('says "nothing visible" is not an inspection result and offers no text', async () => {
  page = pageOf({ items: [draft({ state: 'NOTHING_FOUND', observationStatus: 'NOTHING_VISIBLE', suggestedKind: null, suggestedText: null, confidence: 0.9 })] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  const card = await open()
  expect(card.getByText(/saw no visible sign of a defect in this photo\. This is not an inspection result and does not mean that there is no defect/)).toBeInTheDocument()
  expect(card.queryByTestId('suggested-text')).toBeNull(); expect(card.queryByRole('button', { name: 'Add suggestion to text' })).toBeNull()
  expect(card.getByRole('textbox', { name: /Defect description/ })).toHaveValue(''); expect(card.getByRole('button', { name: 'Declare defect' })).toBeDisabled()
})

it('shows no text for an unreadable or failed answer and needs a reason to reject', async () => {
  page = pageOf({ items: [draft({ state: 'UNREADABLE', observationStatus: 'UNREADABLE', suggestedKind: null, suggestedText: null, confidence: null })] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  const card = await open()
  expect(card.getByText(/could not make out the equipment/)).toBeInTheDocument(); expect(card.queryByTestId('suggested-text')).toBeNull()
  const reject = card.getByRole('button', { name: 'Reject draft' }); expect(reject).toBeDisabled()
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL photo of the wrong pump' } }); fireEvent.click(reject)
  await waitFor(() => expect(posts()).toHaveLength(1)); expect(posts()[0][0]).toMatch(/\/reject$/)
  expect(JSON.parse(posts()[0][2]!.body as string)).toEqual({ expectedVersion: 2, reason: 'FICTIONAL photo of the wrong pump' })
  expect(await screen.findByText('Draft rejected; no defect was declared.')).toBeInTheDocument(); cleanup()
  page = pageOf({ items: [draft({ state: 'FAILED', observationStatus: null, suggestedKind: null, suggestedText: null, confidence: null, failureCode: 'vision_output_invalid' })] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  const failed = await open()
  expect(failed.getByText(/gave no usable answer/)).toBeInTheDocument(); expect(failed.queryByTestId('suggested-kind')).toBeNull()
})

it('highlights low confidence and closes confirm and reject while offline', async () => {
  page = pageOf({ items: [draft({ confidence: 0.35, lowConfidence: true })] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  const card = await open()
  expect(screen.getByTestId('photo-defect-draft').querySelector('[data-low-confidence="true"]')).toHaveTextContent(/Low confidence/)
  fireEvent.change(card.getByRole('textbox', { name: /Defect description/ }), { target: { value: 'FICTIONAL rust' } })
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL unclear' } })
  expect(card.getByRole('button', { name: 'Declare defect' })).toBeEnabled()
  offline = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
  fireEvent(window, new Event('offline'))
  await waitFor(() => expect(card.getByRole('button', { name: 'Declare defect' })).toBeDisabled())
  expect(card.getByRole('button', { name: 'Reject draft' })).toBeDisabled()
  expect(screen.getAllByText(/Offline: describing a photo needs a connection/).length).toBeGreaterThan(0)
  expect(screen.getByRole('button', { name: 'Describe from photo' })).toBeDisabled(); expect(posts()).toHaveLength(0)
})

it('explains a closed setting, a missing provider, missing rights and an expired draft', async () => {
  page = pageOf({ visionEnabled: false, items: [] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  expect(await screen.findByText(/turned off in the company AI settings/)).toBeInTheDocument()
  expect(screen.queryByTestId('camera-capture')).toBeNull(); expect(screen.queryByRole('button', { name: 'Describe from photo' })).toBeNull(); cleanup()
  page = pageOf({ providerReady: false, items: [] })
  render(<PhotoDefectPanel vessel={vessel} language="tr"/>)
  expect(await screen.findByText(/YZ servisi yok/)).toHaveAttribute('data-blocked', 'provider'); cleanup()
  page = pageOf({ canDecide: false })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  expect(await screen.findByText(/do not have the right to declare a defect/)).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Review' })).toBeInTheDocument(); fireEvent.click(screen.getByRole('button', { name: 'Review' }))
  expect(within(await screen.findByTestId('photo-defect-draft')).queryByRole('button', { name: 'Declare defect' })).toBeNull(); cleanup()
  page = pageOf({ canRequest: false, canDecide: false, items: [] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  expect(await screen.findByText('You do not have access to photo defect drafts.')).toBeInTheDocument(); cleanup()
  page = pageOf({ items: [draft({ state: 'EXPIRED' })] })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  expect(await screen.findByText('Expired')).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Review' })).toBeNull()
})

it('names a refused confirmation in words', async () => {
  mocked.mockImplementation(async (path: string, _signal, init) => {
    if (init?.method === 'POST' && path.endsWith('/confirm')) throw new ApiError(409, 'photo_draft_pending')
    if (path === `defect-photo-drafts/${vessel}`) return page
    throw new ApiError(404, 'not_found')
  })
  render(<PhotoDefectPanel vessel={vessel} language="en"/>)
  const card = await open()
  fireEvent.change(card.getByRole('textbox', { name: /Defect description/ }), { target: { value: 'FICTIONAL leak' } })
  fireEvent.click(card.getByRole('button', { name: 'Declare defect' }))
  expect(await screen.findByText(/still being read; there is no answer yet/)).toBeInTheDocument()
})

it('refuses wire answers that could make an AI description look like a verified defect', () => {
  expect(decodeDefectPhotoDraft(draft(), vessel).state).toBe('SUGGESTED')
  for (const bad of [{ state: 'ACCEPTED' }, { provenance: 'UserDeclaredUnverified' }, { suggestedKind: 'FIRE' }, { observationStatus: 'MAYBE' },
    { state: 'NOTHING_FOUND', observationStatus: 'NOTHING_VISIBLE' }, { state: 'UNREADABLE', observationStatus: 'UNREADABLE', suggestedKind: null },
    { observationStatus: 'NOTHING_VISIBLE', suggestedKind: null, suggestedText: null }, { confidence: 1.5 }, { vesselId: file }, { version: 1.5 },
    { state: 'CONFIRMED', defectId: null }, { defectId: defect }])
    expect(() => decodeDefectPhotoDraft(draft(bad), vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_defect_contract' }))
  expect(decodeDefectPhotoDraft(draft({ state: 'CONFIRMED', defectId: defect }), vessel).defectId).toBe(defect)
  expect(() => decodeDefectPhotoPage({ ...pageOf(), kinds: ['CORROSION', 'SMOKE'] }, vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_defect_contract' }))
  expect(() => decodeDefectPhotoPage({ ...pageOf(), canDecide: 'yes' }, vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_defect_contract' }))
})
