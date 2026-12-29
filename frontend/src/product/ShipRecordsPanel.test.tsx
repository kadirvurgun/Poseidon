import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { gridRow, gridRows } from './list-grid.test-helper'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { rowStateText, factText } from './CommandDashboardWorkspace'
import type { CommandRow } from './command-dashboard-api'
import { shipRecordsApi } from './ship-records-api'
import { shipSections, ShipRecordsPanel } from './ShipRecordsPanel'
import { standardBar } from '../test/form-action-bar'

// SHIP-RECORD-BOOKS UI. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333'
const tank = 'equipment:44444444-4444-4444-8444-444444444444@1'
const at = '2026-12-04T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fields = [
  { key: 'operation', type: 'Select', need: 'REQUIRED', options: ['GARBAGE_HANDOVER', 'INCINERATION', 'OTHER_REPORTED'], unit: null, min: null, max: null, whenField: null, whenValues: null },
  { key: 'operation_text', type: 'Narrative', need: 'REQUIRED', options: [], unit: null, min: null, max: null, whenField: 'operation', whenValues: ['OTHER_REPORTED'] },
  { key: 'start_time', type: 'Instant', need: 'REQUIRED', options: [], unit: null, min: null, max: null, whenField: null, whenValues: null },
  { key: 'method', type: 'Text', need: 'EXPLAINED', options: [], unit: null, min: null, max: null, whenField: null, whenValues: null },
]
const content = { fields: { operation: { state: 'Known', value: 'GARBAGE_HANDOVER', reason: null }, start_time: { state: 'Known', value: '2026-12-04T08:00:00Z', reason: null },
  method: { state: 'Unknown', value: null, reason: 'FICTIONAL not read' } }, amounts: [{ tankId: null, name: 'FICTIONAL plastics', quantity: null, unit: 'm3', quality: 'MISSING' }] }
const item = (patch: object = {}) => ({ id: record, kind: 'GARBAGE', revision: 3, version: 9, state: 'SUBMITTED', category: 'GARBAGE_HANDOVER', occurredAt: at, content, total: null, totalGap: 'MISSING_PART', componentResult: null,
  acceptedRevision: null, accepted: null, missing: [], unknowns: ['method', 'amounts'], actions: ['RETURN', 'INCONCLUSIVE'], canEdit: false, savedAt: at, entries: [], ...patch })
const book = { acceptanceState: 'NOT_RECORDED', acceptedBy: null, acceptanceDocument: null, conditions: null, acceptedFrom: null, acceptedUntil: null, lines: 0, signedLines: 0, lastSignedAt: null }
const list = (items: object[], patch: object = {}) => ({ vesselId: ship, kind: 'GARBAGE', fields, items, hasMore: false, canWrite: true, canVerify: true, canExport: true, book, ...patch })
const detail = (head: object = item()) => ({ id: record, record: head, history: [{ revision: 3, action: 'SUBMIT', state: 'SUBMITTED', cause: null, reason: null, content, actorIsYou: false, savedAt: at }] })

let replies: Record<string, unknown>, sent: { path: string; body: Record<string, unknown> }[], refusal: { status: number; body: object } | null, exported: string[], exportReply: Response
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; replies = {}; refusal = null; exported = []; exportReply = json({ code: 'record_limit_reached' }, 422)
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: ship, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return refusal ? json(refusal.body, refusal.status) : json(detail()) }
    if (path.includes('/export')) { exported.push(path); return exportReply }
    if (path.startsWith('record-references/')) return json({ vesselId: ship, kind: 'GARBAGE', field: 'tank_id', state: 'AVAILABLE', companyList: null, items: [], hasMore: false })
    return Object.hasOwn(replies, path) ? json(replies[path]) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
const listPath = (kind = 'GARBAGE') => `ship-records/${kind}?vesselId=${ship}`
const serve = (head: object = item(), patch: object = {}) => { replies[listPath()] = list([head], patch); replies[`ship-records/GARBAGE/${record}?vesselId=${ship}`] = detail(head) }
const show = () => render(<ShipRecordsPanel screen="environmental-ops" sections={['environmental_record_book']} vessel={ship} language="en"/>)

it('says that the book is a company record without a recorded flag acceptance and keeps an unknown total unknown', async () => {
  serve(); const shown = show()
  fireEvent.click(await screen.findByRole('button', { name: 'Garbage record book' }))
  expect(await screen.findByText('Company record. Flag acceptance not recorded.')).toBeTruthy()
  expect(shown.container.querySelector('[data-acceptance]')?.getAttribute('data-acceptance')).toBe('NOT_RECORDED')
  expect(shown.container.querySelector('[data-total]')?.getAttribute('data-total')).toBe('unknown')
  expect(shown.container.querySelector('[data-total]')?.textContent).toBe('Total unknown: a quantity is missing')
  // A refused export is a message with its reason, never a downloaded file.
  const exporter = screen.getByRole('form', { name: 'Export the book (CSV)' })
  fireEvent.change(within(exporter).getByLabelText('From (UTC date)'), { target: { value: '2026-12-01' } })
  fireEvent.change(within(exporter).getByLabelText('To (UTC date)'), { target: { value: '2026-12-04' } })
  fireEvent.click(within(exporter).getByRole('button', { name: 'Export the book (CSV)' }))
  expect((await within(exporter).findByRole('alert')).getAttribute('data-code')).toBe('record_limit_reached')
  expect(exported).toEqual([`ship-records/GARBAGE/export?vesselId=${ship}&from=2026-12-01&to=2026-12-04`])
  fireEvent.change(within(exporter).getByLabelText('From (UTC date)'), { target: { value: '2026-12-05' } })
  // UXF-10: Export stays open; a reversed window is named on press and nothing is read.
  expect(within(exporter).getByRole('button', { name: 'Export the book (CSV)' })).toHaveProperty('disabled', false)
  fireEvent.click(within(exporter).getByRole('button', { name: 'Export the book (CSV)' }))
  expect(exporter.querySelector('.form-error-summary')?.textContent).toContain('To (UTC date)')
  expect(exported).toHaveLength(1)
  fireEvent.click(await gridRow(/Handed over to a reception facility/))
  const facts = await waitFor(() => { const node = shown.container.querySelector('[data-detail]'); expect(node).toBeTruthy(); return node as HTMLElement })
  expect(facts.querySelector('[data-field=method]')?.getAttribute('data-fact')).toBe('Unknown')
  expect(within(facts).getAllByText(/FICTIONAL not read/).length).toBeGreaterThan(0)
  // A book entry with unknown facts offers no verification.
  expect(within(facts).queryByRole('button', { name: 'Verify' })).toBeNull()
  expect(facts.querySelector('[data-state=unknown] [data-field=method]')).toBeTruthy()
})

it('returns a record with the reason of the person who decides and names a refused link by its field', async () => {
  serve(); const shown = show()
  fireEvent.click(await screen.findByRole('button', { name: 'Garbage record book' }))
  fireEvent.click(await gridRow(/Handed over to a reception facility/))
  const form = await screen.findByRole('form', { name: 'Return', hidden: true })
  fireEvent.change(within(form).getByLabelText(/Reason/), { target: { value: 'FICTIONAL quantity not measured' } })
  await waitFor(() => expect(form.querySelector<HTMLButtonElement>('button[type=submit]')?.disabled).toBe(false))
  fireEvent.click(form.querySelector('button[type=submit]')!)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toEqual({ path: `ship-records/GARBAGE/${record}/steps?vesselId=${ship}`, body: { expectedVersion: 9, action: 'RETURN', cause: null, reason: 'FICTIONAL quantity not measured', confirmed: false } })

  refusal = { status: 422, body: { code: 'linked_resource_unavailable', missing: ['tank_id'], correlationId: 'synthetic' } }
  const draft = await screen.findByRole('form', { name: 'New record', hidden: true })
  // UAT QA-005: a new record states one fact before it is sent at all.
  fireEvent.change(within(draft).getByLabelText('Answer for Operation *'), { target: { value: 'Known' } })
  fireEvent.change(within(draft).getByLabelText('Operation *'), { target: { value: 'OTHER_REPORTED' } })
  fireEvent.click(within(draft).getByRole('button', { name: 'Save' }))
  const alert = await screen.findByRole('alert')
  expect(alert.getAttribute('data-code')).toBe('linked_resource_unavailable')
  expect(alert.querySelector('[data-field=tank_id]')?.textContent).toBe('Tank')
  expect(shown.container.querySelector('[data-testid=ship-records]')).toBeTruthy()
})

// UAT QA-005 (29.12.2026): an environmental or load line record with nothing in it was saved and listed as "not recorded".
it('refuses to send a new record that states no fact and no amount', async () => {
  serve(item(), { items: [] }); replies[listPath()] = list([]); show()
  fireEvent.click(await screen.findByRole('button', { name: 'Garbage record book' }))
  const draft = await screen.findByRole('form', { name: 'New record', hidden: true })
  fireEvent.click(within(draft).getByRole('button', { name: 'Save' }))
  expect(await within(draft).findByTestId('record-identity-missing')).toHaveTextContent('An empty record cannot be saved')
  expect(sent).toHaveLength(0)
})

it('offers only the conditional fields that apply and writes times in UTC', async () => {
  serve(item(), { items: [] }); replies[listPath()] = list([]); show()
  fireEvent.click(await screen.findByRole('button', { name: 'Garbage record book' }))
  const draft = await screen.findByRole('form', { name: 'New record', hidden: true })
  expect(draft.querySelector('[data-field=operation_text]')).toBeNull()
  fireEvent.change(within(draft).getByLabelText('Answer for Operation *'), { target: { value: 'Known' } })
  fireEvent.change(within(draft).getByLabelText('Operation *'), { target: { value: 'OTHER_REPORTED' } })
  expect(draft.querySelector('[data-field=operation_text]')).toBeTruthy()
  fireEvent.change(within(draft).getByLabelText('Answer for Start *'), { target: { value: 'Known' } })
  fireEvent.change(within(draft).getByLabelText('Start *'), { target: { value: '2026-12-04T07:30' } })
  fireEvent.change(within(draft).getByLabelText('Answer for Method or equipment used *'), { target: { value: 'Unknown' } })
  fireEvent.change(within(draft).getByLabelText('Why Method or equipment used * is not known'), { target: { value: 'FICTIONAL not read' } })
  fireEvent.click(within(draft).getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(sent).toHaveLength(1))
  const body = sent[0].body as { expectedVersion: unknown; content: { fields: Record<string, unknown>; amounts: unknown[] } }
  expect(body.expectedVersion).toBeNull()
  expect(body.content.fields).toEqual({ operation: { state: 'Known', value: 'OTHER_REPORTED', reason: null }, start_time: { state: 'Known', value: '2026-12-04T07:30Z', reason: null },
    method: { state: 'Unknown', value: null, reason: 'FICTIONAL not read' } })
  expect(body.content.amounts).toEqual([])
})

it('refuses answers that break the contract', async () => {
  const ok = list([item()])
  const decode = (value: unknown) => { replies[listPath()] = value; return shipRecordsApi.list(ship, 'GARBAGE', 0, new AbortController().signal) }
  await expect(decode(ok)).resolves.toBeTruthy()
  // A verified record without its verified revision, a total over a missing part, a claimed acceptance without its document.
  await expect(decode(list([item({ state: 'VERIFIED', actions: [] })]))).rejects.toBeTruthy()
  await expect(decode(list([item({ total: { quantity: '1', unit: 'm3' } })]))).rejects.toBeTruthy()
  await expect(decode(list([item()], { book: { ...book, acceptanceState: 'RECORDED_BY_COMPANY' } }))).rejects.toBeTruthy()
  await expect(decode(list([item({ componentResult: 'READY' })]))).rejects.toBeTruthy()
  // A book without a total says why; a total and a reason together contradict each other.
  await expect(decode(list([item({ totalGap: null })]))).rejects.toBeTruthy()
  // A load line result belongs to the verified version in force only, never to a draft.
  const loadline = (patch: object) => ({ ...list([item({ kind: 'LOADLINE', category: null, totalGap: null, content: { fields: {}, amounts: [] }, ...patch })], { kind: 'LOADLINE', book: null, canExport: false }) })
  const decodeLoadLine = (value: unknown) => { replies[`ship-records/LOADLINE?vesselId=${ship}`] = value; return shipRecordsApi.list(ship, 'LOADLINE', 0, new AbortController().signal) }
  await expect(decodeLoadLine(loadline({ state: 'DRAFT', componentResult: 'READY' }))).rejects.toBeTruthy()
  await expect(decodeLoadLine(loadline({ state: 'DRAFT', componentResult: null }))).resolves.toBeTruthy()
  await expect(decodeLoadLine(loadline({ state: 'VERIFIED', acceptedRevision: 3, actions: [], componentResult: 'UNKNOWN' }))).resolves.toBeTruthy()
  // Re-review 1: while a correction is open or a retraction is requested, current use is on hold and the result in force is Unknown.
  await expect(decodeLoadLine(loadline({ state: 'DRAFT', acceptedRevision: 2, componentResult: 'READY' }))).rejects.toBeTruthy()
  await expect(decodeLoadLine(loadline({ state: 'RETRACTION_REQUESTED', acceptedRevision: 2, actions: [], componentResult: 'READY' }))).rejects.toBeTruthy()
  await expect(decodeLoadLine(loadline({ state: 'DRAFT', acceptedRevision: 2, componentResult: 'UNKNOWN' }))).resolves.toBeTruthy()
  await expect(decodeLoadLine(loadline({ state: 'RETRACTED', acceptedRevision: 2, actions: [], componentResult: 'NO_GO' }))).rejects.toBeTruthy()
  await expect(decode(list([item({ content: { ...content, amounts: [{ tankId: tank, name: 'FICTIONAL', quantity: '1', unit: 'm3', quality: 'MEASURED' }] } })]))).rejects.toBeTruthy()
  await expect(decode({ ...ok, vesselId: actor })).rejects.toBeTruthy()
})

it('holds the load line result while a correction is open and keeps the verified version readable', async () => {
  const fact = (value: string) => ({ state: 'Known', value, reason: null })
  const verified = { fields: { observed_at: fact('2026-12-04T08:00:00Z'), draft_forward: fact('8.1') }, amounts: [] }
  const head = item({ kind: 'LOADLINE', category: null, state: 'DRAFT', totalGap: null, componentResult: 'UNKNOWN', acceptedRevision: 2, accepted: verified, unknowns: [], actions: [],
    content: { fields: { observed_at: fact('2026-12-04T08:00:00Z'), draft_forward: fact('10.2') }, amounts: [] } })
  replies[listPath('LOADLINE')] = list([head], { kind: 'LOADLINE', book: null, canExport: false, canWrite: false })
  replies[`ship-records/LOADLINE/${record}?vesselId=${ship}`] = detail(head)
  const shown = render(<ShipRecordsPanel screen="loadline-control" sections={['loadline_measurement']} vessel={ship} language="en"/>)
  const tab = document.querySelector<HTMLElement>('[data-kind]'); if (tab) fireEvent.click(tab)
  // PO6-D: the records are grid rows; a click on the row opens the record beside the list.
  const toggle = await waitFor(() => { const row = gridRows()[0]; expect(row).toBeTruthy(); return row })
  expect(toggle.textContent).toContain('Unknown')
  fireEvent.click(toggle)
  const facts = await waitFor(() => { const node = shown.container.querySelector('[data-detail]'); expect(node).toBeTruthy(); return node as HTMLElement })
  expect(facts.querySelector('[data-hold-note]')?.textContent).toContain('on hold')
  expect(within(facts).getByText('Verified version in force (2)')).toBeTruthy()
  // The method note uses the words of the result badge, never the raw codes.
  const note = facts.querySelector('[data-method-note]')?.textContent ?? ''
  expect(note).toContain('Not ready'); expect(note).not.toContain('NO-GO'); expect(note).not.toContain('READY')
})

it('opens only for readable sections and names ship record rows on the command screens', () => {
  expect(shipSections('seafarer-welfare', ship, ['crew_terms', 'dmlc_records'])).toEqual(['dmlc_records'])
  expect(shipSections('isps-security', null, ['security_records'])).toEqual([])
  expect(shipSections('isps-security', ship, ['security_certificates'])).toEqual([])
  const row: CommandRow = { section: 'loadline_measurement', kind: 'ShipRecord', sourceId: record, vesselId: ship, reference: null, title: 'LOADLINE', state: 'RETRACTION_REQUESTED', severity: null, dueDate: null, at,
    reasons: [], href: `/app/loadline-control?vessel=${ship}`, facts: [] }
  expect(rowStateText('en', row)).toBe('Retraction requested')
  expect(factText('en', 'ShipRecord', { key: 'loadline_result', value: 'UNKNOWN' })).toEqual({ label: 'Result of this check', value: 'Unknown' })
  expect(factText('en', 'ShipRecord', { key: 'record_kind', value: 'BWM' })).toEqual({ label: 'Record', value: 'Ballast water record book' })
})

it('PO6-D: ends the record form with Cancel · Save fixed to the bottom, in titled sections, and Cancel drops what was typed', async () => {
  serve(item(), { items: [] }); replies[listPath()] = list([]); show()
  fireEvent.click(await screen.findByRole('button', { name: 'Garbage record book' }))
  const draft = await screen.findByRole('form', { name: 'New record', hidden: true })
  const shown = standardBar(draft); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
  // The long form stands in titled sections in the shared column grid, not in one column of boxes.
  expect([...draft.querySelectorAll('.form-section__title')].map(h => h.textContent)).toEqual(['Record details', 'Quantities'])
  expect(draft.querySelector('.form-grid [data-field=operation]')).toBeTruthy()
  expect(draft.querySelector('fieldset[data-field]')).toBeNull()
  // "Add a quantity" stands in its own row of normal buttons and is never stretched by the form.
  expect(within(draft).getByRole('button', { name: 'Add a quantity', hidden: true }).parentElement?.hasAttribute('data-add-amount')).toBe(true)
  fireEvent.change(within(draft).getByLabelText('Answer for Operation *'), { target: { value: 'Known' } })
  fireEvent.click(within(shown.bar).getByRole('button', { name: 'Cancel', hidden: true }))
  expect((within(draft).getByLabelText('Answer for Operation *') as HTMLSelectElement).value).toBe('')
  expect(sent).toHaveLength(0)
})
