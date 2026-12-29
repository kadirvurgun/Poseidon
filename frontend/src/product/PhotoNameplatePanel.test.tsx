import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { ApiError, request, session } from './api'
import { PhotoNameplatePanel, type NameplateEquipment } from './PhotoNameplatePanel'
import { decodeNameplateDraft, decodeNameplatePage } from './photo-nameplate-api'

// RAD-007-S3: a nameplate reading is never an equipment change. Candidates are a suggestion and never preselected; the person chooses the
// equipment and types the values (never prefilled; empty = keep); an unreadable or missing plate carries no value; offline closes the way.
vi.mock('./api', async () => ({ ...(await vi.importActual('./api')), request: vi.fn(), session: vi.fn() }))
vi.mock('./file-api', async () => ({ ...(await vi.importActual('./file-api')), filePage: vi.fn(async () => ({ available: true, canWrite: true, allowedTypes: ['image/jpeg', 'application/pdf'], maxBytes: 5_000_000, items: [] })) }))
const mocked = vi.mocked(request)
const vessel = '33333333-3333-4333-8333-333333333333', file = '55555555-5555-4555-8555-555555555555', draftId = '66666666-6666-4666-8666-666666666666'
const actor = '77777777-7777-4777-8777-777777777777', pump = '88888888-8888-4888-8888-888888888888', fan = '99999999-9999-4999-8999-999999999999'
const other = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'
const candidate = (over: object = {}) => ({ assetId: pump, code: 'FICT-P-01', name: 'FICTIONAL ballast pump', maker: 'FICTO', model: 'BP-200', serialNumber: null,
  status: 'Active', version: 4, match: 'MAKER_MODEL', ...over })
const draft = (over: object = {}) => ({ id: draftId, vesselId: vessel, fileId: file, fileRevision: 1, task: 'NAMEPLATE_READING', state: 'SUGGESTED', readStatus: 'READ',
  suggestedMaker: 'FICTO', suggestedModel: 'BP-200', suggestedSerial: 'SN-0001', confidence: 0.91, lowConfidence: false, failureCode: null, providerCode: 'SYNTHETIC',
  modelCode: 'synthetic-vision', promptVersion: 'RAD-007-S3.v1', requestedBy: actor, requestedAt: '2026-12-28T08:00:00Z', answeredAt: '2026-12-28T08:00:05Z',
  decidedBy: null, decidedAt: null, decisionReason: null, assetId: null, assetRevision: null, appliedFields: null,
  candidates: [candidate(), candidate({ assetId: fan, code: 'FICT-F-02', name: 'FICTIONAL fan', maker: 'OTHER', match: 'MODEL', version: 2 })],
  expiresAt: '2027-01-04T08:00:00Z', revision: 3, version: 2, provenance: 'AiSuggestionUnverified', ...over })
const unread = { readStatus: 'UNREADABLE', state: 'UNREADABLE', suggestedMaker: null, suggestedModel: null, suggestedSerial: null, confidence: null, candidates: [] }
const pageOf = (over: object = {}) => ({ items: [draft()], visionEnabled: true, providerReady: true, canRequest: true, canDecide: true, lowConfidence: 0.7, draftDays: 7, maxValue: 80, ...over })
const equipment: NameplateEquipment[] = [
  { id: pump, code: 'FICT-P-01', name: 'FICTIONAL ballast pump', maker: 'FICTO', model: 'BP-200', serialNumber: null, status: 'Active', version: 4 },
  { id: other, code: 'FICT-G-03', name: 'FICTIONAL generator', maker: null, model: null, serialNumber: 'OLD-9', status: 'Active', version: 7 },
]
const posts = () => mocked.mock.calls.filter(call => call[2]?.method === 'POST')
let page: ReturnType<typeof pageOf>
beforeEach(() => {
  vi.clearAllMocks(); page = pageOf()
  vi.mocked(session).mockResolvedValue({ authenticated: true, tenantId: vessel, actorId: actor, csrfToken: 'synthetic-csrf' } as Awaited<ReturnType<typeof session>>)
  mocked.mockImplementation(async (path: string, _signal, init) => {
    if (init?.method === 'POST' && path.endsWith('/confirm')) {
      const sent = JSON.parse(init.body as string) as { assetId: string }
      return { draft: draft({ state: 'CONFIRMED', decidedBy: actor, assetId: sent.assetId, assetRevision: 5, appliedFields: 'SERIAL', candidates: [], version: 3, revision: 4 }) }
    }
    if (init?.method === 'POST' && path.endsWith('/reject')) return { draft: draft({ state: 'REJECTED', decidedBy: actor, candidates: [], version: 3, revision: 4 }) }
    if (path === `equipment-photo-drafts/${vessel}`) return page
    throw new ApiError(404, 'not_found')
  })
})
let offline: { mockRestore: () => void } | null = null
afterEach(() => { cleanup(); offline?.mockRestore(); offline = null })
const open = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Review' })); return within(await screen.findByTestId('photo-nameplate-draft')) }

it('shows the read values as an unverified AI suggestion and preselects no equipment', async () => {
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const card = await open()
  expect(card.getByTestId('ai-badge')).toHaveTextContent('AI suggestion — not verified')
  expect(card.getByTestId('read-maker')).toHaveTextContent('FICTO'); expect(card.getByTestId('read-serial')).toHaveTextContent('SN-0001')
  expect(screen.getByTestId('photo-nameplate-draft').querySelector('.pms-badge-recorded')).toBeNull()
  expect(card.queryByText(/Low confidence/)).toBeNull()
  const radios = card.getAllByRole('radio'); expect(radios).toHaveLength(2); radios.forEach(r => expect(r).not.toBeChecked())
  expect(card.getAllByTestId('match').map(m => m.textContent)).toEqual(['Maker and model match', 'Model matches'])
  // The person's fields are never prefilled and nothing can be confirmed before the person chooses.
  for (const name of ['Maker', 'Model / type', 'Serial number']) expect(card.getByRole('textbox', { name })).toHaveValue('')
  expect(card.getByRole('button', { name: 'Link to equipment' })).toBeDisabled()
  expect(card.getByText('Choose the equipment first.')).toBeInTheDocument()
  // Equipment outside the candidates can be chosen from the vessel list.
  expect(within(card.getByRole('combobox', { name: 'Other equipment of this vessel' })).getAllByRole('option').map(o => o.textContent))
    .toEqual(['Choose equipment', 'FICT-G-03 · FICTIONAL generator'])
})

it('sends only the values the person typed and shows what will change', async () => {
  const changed = vi.fn(), opened = vi.fn()
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment} onChanged={changed} onOpenEquipment={opened}/>)
  const card = await open()
  fireEvent.click(card.getAllByRole('radio')[0])
  const confirm = card.getByRole('button', { name: 'Link to equipment' }); expect(confirm).toBeEnabled()
  expect(card.getByText(/No equipment value changes/)).toBeInTheDocument()
  fireEvent.change(card.getByRole('textbox', { name: 'Serial number' }), { target: { value: '  SN-0001 ' } })
  fireEvent.change(card.getByRole('textbox', { name: 'Maker' }), { target: { value: 'FICTO' } })
  const changes = within(card.getByTestId('nameplate-changes'))
  expect(changes.getByText('Serial number: — → SN-0001')).toHaveAttribute('data-change', 'change')
  expect(changes.getByText('Maker: same as recorded, no change')).toHaveAttribute('data-change', 'same')
  expect(changes.getByText('Model / type: kept (BP-200)')).toHaveAttribute('data-change', 'keep')
  fireEvent.click(confirm)
  await waitFor(() => expect(changed).toHaveBeenCalled())
  const [path, , init] = posts()[0]
  expect(path).toBe(`equipment-photo-drafts/${vessel}/${draftId}/confirm`)
  // The model field stayed empty: it is not sent, the recorded value is kept. Nothing of the AI reading is copied by the screen.
  expect(JSON.parse(init!.body as string)).toEqual({ expectedVersion: 2, assetId: pump, assetVersion: 4, maker: 'FICTO', serial: 'SN-0001', reason: null })
  expect((init!.headers as Record<string, string>)['Idempotency-Key']).toBeTruthy()
  expect(await screen.findByText(/Photo linked to the equipment with your confirmation/)).toBeInTheDocument()
  const link = screen.getByTestId('photo-nameplate-link'); expect(link).toHaveAttribute('href', `/app/equipment-hierarchy/${vessel}?id=${pump}`)
  fireEvent.click(link); expect(opened).toHaveBeenCalledWith(pump)
})

it('copies the read values only on the person\'s click and refuses characters the server refuses', async () => {
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const card = await open()
  fireEvent.change(card.getByRole('combobox', { name: 'Other equipment of this vessel' }), { target: { value: other } })
  fireEvent.click(card.getByRole('button', { name: 'Use read values' }))
  expect(card.getByRole('textbox', { name: 'Model / type' })).toHaveValue('BP-200')
  fireEvent.change(card.getByRole('textbox', { name: 'Serial number' }), { target: { value: 'SN<script>' } })
  expect(card.getByRole('alert')).toHaveTextContent(/Serial number: use only letters/)
  expect(card.getByRole('button', { name: 'Link to equipment' })).toBeDisabled()
  fireEvent.change(card.getByRole('textbox', { name: 'Serial number' }), { target: { value: 'SN-0001' } })
  fireEvent.click(card.getByRole('button', { name: 'Link to equipment' }))
  await waitFor(() => expect(posts()).toHaveLength(1))
  expect(JSON.parse(posts()[0][2]!.body as string)).toMatchObject({ assetId: other, assetVersion: 7, maker: 'FICTO', model: 'BP-200', serial: 'SN-0001' })
})

it('highlights low confidence and shows no values for an unreadable or missing plate', async () => {
  page = pageOf({ items: [draft({ confidence: 0.4, lowConfidence: true })] })
  render(<PhotoNameplatePanel vessel={vessel} language="en"/>)
  const lowCard = await open()
  expect(screen.getByTestId('photo-nameplate-draft').querySelector('[data-low-confidence="true"]')).toHaveTextContent(/Low confidence/)
  // Without a vessel list only the candidates can be chosen, and the screen says so.
  expect(lowCard.getByText(/only the suggested equipment can be chosen/)).toBeInTheDocument(); cleanup()
  page = pageOf({ items: [draft(unread)] })
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const card = await open()
  expect(card.getByText(/could not read the nameplate/)).toBeInTheDocument(); expect(card.queryByTestId('read-values')).toBeNull()
  expect(card.queryByRole('radio')).toBeNull(); expect(card.getByText(/No recorded equipment matches/)).toBeInTheDocument()
  expect(card.queryByRole('button', { name: 'Use read values' })).toBeNull(); cleanup()
  page = pageOf({ items: [draft({ ...unread, state: 'NOT_FOUND', readStatus: 'NOT_PRESENT' })] })
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const missing = await open()
  expect(missing.getByText(/found no nameplate in the photo/)).toBeInTheDocument(); expect(missing.queryByTestId('read-values')).toBeNull()
  expect(missing.getByRole('textbox', { name: 'Maker' })).toHaveValue('')
})

it('needs a reason to reject', async () => {
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const card = await open()
  const reject = card.getByRole('button', { name: 'Reject draft' }); expect(reject).toBeDisabled()
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL plate of another pump' } }); fireEvent.click(reject)
  await waitFor(() => expect(posts()).toHaveLength(1)); expect(posts()[0][0]).toMatch(/\/reject$/)
  expect(JSON.parse(posts()[0][2]!.body as string)).toEqual({ expectedVersion: 2, reason: 'FICTIONAL plate of another pump' })
  expect(await screen.findByText('Draft rejected; no equipment was changed.')).toBeInTheDocument()
})

it('closes reading, confirm and reject while offline', async () => {
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const card = await open()
  fireEvent.click(card.getAllByRole('radio')[0])
  fireEvent.change(card.getByRole('textbox', { name: /rejection reason/ }), { target: { value: 'FICTIONAL unclear' } })
  expect(card.getByRole('button', { name: 'Link to equipment' })).toBeEnabled()
  offline = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
  fireEvent(window, new Event('offline'))
  await waitFor(() => expect(card.getByRole('button', { name: 'Link to equipment' })).toBeDisabled())
  expect(card.getByRole('button', { name: 'Reject draft' })).toBeDisabled()
  expect(screen.getAllByText(/Offline: reading a nameplate needs a connection/).length).toBeGreaterThan(0)
  expect(screen.getByRole('button', { name: 'Read nameplate' })).toBeDisabled(); expect(posts()).toHaveLength(0)
})

it('asks to reload on a conflict and shows the linked equipment of a decided draft', async () => {
  mocked.mockImplementation(async (path: string, _signal, init) => {
    if (init?.method === 'POST' && path.endsWith('/confirm')) throw new ApiError(409, 'version_conflict')
    if (path === `equipment-photo-drafts/${vessel}`) return page
    throw new ApiError(404, 'not_found')
  })
  const changed = vi.fn()
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment} onChanged={changed}/>)
  const card = await open()
  fireEvent.click(card.getAllByRole('radio')[0]); fireEvent.click(card.getByRole('button', { name: 'Link to equipment' }))
  expect(await screen.findByText(/changed meanwhile\. Reload and check again/)).toBeInTheDocument()
  // QA S3 #2: reloading also refreshes the screen's equipment list, so a stale equipment version is not sent again.
  fireEvent.click(screen.getByRole('button', { name: 'Reload' }))
  expect(changed).toHaveBeenCalled(); cleanup()
  page = pageOf({ items: [draft({ state: 'CONFIRMED', decidedBy: actor, assetId: pump, assetRevision: 5, appliedFields: 'MAKER,SERIAL', candidates: [] })] })
  render(<PhotoNameplatePanel vessel={vessel} language="en" equipment={equipment}/>)
  const linked = await screen.findByTestId('photo-nameplate-linked')
  expect(linked).toHaveTextContent('Linked equipment: FICT-P-01 · FICTIONAL ballast pump · Changed fields: Maker, Serial number')
  expect(screen.queryByRole('button', { name: 'Review' })).toBeNull()
})

it('refuses wire answers that could make an AI reading look like a verified equipment change', () => {
  expect(decodeNameplateDraft(draft(), vessel).state).toBe('SUGGESTED')
  for (const bad of [{ state: 'ACCEPTED' }, { provenance: 'UserDeclaredUnverified' }, { task: 'METER_READING' }, { readStatus: 'MAYBE' },
    { ...unread, suggestedSerial: 'SN-1' }, { ...unread, lowConfidence: true }, { suggestedMaker: null, suggestedModel: null, suggestedSerial: null },
    { state: 'UNREADABLE' }, { ...unread, candidates: [candidate()] }, { candidates: [candidate({ match: 'NAME' })] }, { candidates: [candidate({ version: 0 })] },
    { state: 'CONFIRMED', assetId: null }, { assetId: pump }, { state: 'CONFIRMED', assetId: pump, assetRevision: 5, appliedFields: 'SERIAL,MAKER', candidates: [] },
    { state: 'REJECTED' }, { confidence: 1.5 }, { vesselId: file }, { version: 1.5 }])
    expect(() => decodeNameplateDraft(draft(bad), vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_nameplate_contract' }))
  expect(decodeNameplateDraft(draft({ state: 'CONFIRMED', assetId: pump, assetRevision: 5, appliedFields: '', candidates: [] }), vessel).assetId).toBe(pump)
  expect(() => decodeNameplatePage({ ...pageOf(), maxValue: 0 }, vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_nameplate_contract' }))
  expect(() => decodeNameplatePage({ ...pageOf(), canDecide: 'yes' }, vessel)).toThrow(expect.objectContaining({ code: 'invalid_photo_nameplate_contract' }))
})
