import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { factValue, followVoyage, linkRefusal, RecordReferenceSelect, ReferenceNames, referenceDepends } from './RecordReferences'
import { recordReferenceApi } from './record-reference-api'

// Links of the operation records. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222', token = `voyage:${id}@3`, port = `port-list:${id}@1`
const option = { token, source: 'voyage', id, revision: 3, label: 'FIC-V1 · A - B', qualification: 'MANUAL_VOYAGE_RECORD_NO_LIVE_POSITION' }
let reply: (url: URL) => unknown, calls: URL[]
beforeEach(async () => {
  await changeAppLanguage('en', false); calls = []
  vi.stubGlobal('fetch', vi.fn(async (input: string) => { const url = new URL(input, 'http://x'); calls.push(url); const body = reply(url); return new Response(JSON.stringify(body ?? { code: 'failed' }), { status: body ? 200 : 503, headers: { 'Content-Type': 'application/json' } }) }))
})
afterEach(() => { vi.unstubAllGlobals() })
const options = (patch: Record<string, unknown> = {}) => ({ vesselId: ship, kind: 'Port', field: 'voyage_id', state: 'AVAILABLE', companyList: null, items: [option], hasMore: false, ...patch })
const picker = (value: string | null, onChange = vi.fn(), disabled = false) => <RecordReferenceSelect id="pick" vessel={ship} kind="Port" field="voyage_id" label="Voyage" known={false} value={value} disabled={disabled} onChange={onChange}/>

it('searches on the server and stores the exact link of the chosen name', async () => {
  reply = () => options(); const change = vi.fn(); render(picker(null, change)); fireEvent.focus(screen.getByRole('combobox'))
  await screen.findByRole('option', { name: option.label })
  fireEvent.change(screen.getByRole('combobox'), { target: { value: token } }); expect(change).toHaveBeenCalledWith(token)
  fireEvent.change(screen.getByRole('searchbox', { name: 'Search: Voyage' }), { target: { value: 'FIC' } })
  await waitFor(() => expect(calls.at(-1)!.searchParams.get('search')).toBe('FIC'))
})

it('reads the choices only when a person comes to the field or a link is stored, and warns about nothing before', async () => {
  reply = () => null; const { unmount } = render(picker(null)); await new Promise(r => setTimeout(r, 350))
  expect(calls).toHaveLength(0); expect(screen.queryByRole('alert')).toBeNull(); expect(screen.queryByRole('status')).toBeNull()
  fireEvent.focus(screen.getByRole('searchbox')); expect(await screen.findByRole('alert')).toHaveTextContent('could not be loaded'); unmount()
  reply = () => options(); render(picker(token)); expect(await screen.findByRole('option', { name: option.label })).toBeInTheDocument()
})

it('says why nothing can be chosen and keeps a failed read apart from an empty list', async () => {
  reply = () => options({ state: 'LIST_NOT_APPROVED', companyList: 'PORT_LIST', items: [] })
  const { container, unmount } = render(picker(null)); fireEvent.focus(screen.getByRole('combobox')); await waitFor(() => expect(container.querySelector('[data-rule-missing="PORT_LIST"]')).not.toBeNull()); unmount()
  reply = () => options({ items: [] }); const empty = render(picker(null)); fireEvent.focus(screen.getByRole('combobox')); expect(await screen.findByText(/There is no record to choose yet/)).toBeInTheDocument(); empty.unmount()
  reply = () => null; render(picker(null)); fireEvent.focus(screen.getByRole('combobox')); expect(await screen.findByRole('alert')).toHaveTextContent('could not be loaded')
  reply = () => options(); fireEvent.click(screen.getByRole('button', { name: 'Try again' })); await screen.findByRole('option', { name: option.label })
})

it('shows the names of stored links with the rights of the reader and never the technical id', async () => {
  const hidden = `voyage:${ship}@1`, facts = { voyage_id: { state: 'Known', value: token }, port: { state: 'Known', value: port }, other: { state: 'Known', value: hidden }, remarks: { state: 'Known', value: 'plain text' } }
  reply = () => ({ vesselId: ship, kind: 'Port', items: [{ field: 'voyage_id', token, state: 'CURRENT', label: 'FIC-V1' }, { field: 'port', token: port, state: 'CHANGED', label: 'FICTIONAL North' }, { field: 'other', token: hidden, state: 'UNAVAILABLE', label: null }] })
  const { container } = render(<ReferenceNames vessel={ship} kind="Port" records={[facts, facts]}><dl>{Object.entries(facts).map(([k, f]) => <dd key={k}>{factValue(k, f.value)}</dd>)}</dl>{picker(token, vi.fn(), true)}</ReferenceNames>)
  await waitFor(() => expect(container).toHaveTextContent('FIC-V1FICTIONAL North (changed since it was chosen)Linked record, no name visible to youplain text'))
  expect(screen.getByRole('combobox')).toHaveTextContent('FIC-V1'); expect(container).not.toHaveTextContent(id); expect(calls).toHaveLength(1)
})

it('says that a person has left the ship and does not call the link withdrawn', async () => {
  const person = `crew-assignment:${ship}@1`
  reply = () => ({ vesselId: ship, kind: 'Port', items: [{ field: 'port', token: person, state: 'NOT_ASSIGNED_NOW', label: 'FICTIONAL PERSON' }] })
  const { container } = render(<ReferenceNames vessel={ship} kind="Port" records={[{ port: { state: 'Known', value: person } }]}>{factValue('port', person)}</ReferenceNames>)
  await waitFor(() => expect(container).toHaveTextContent('FICTIONAL PERSON (no assignment on board today)')); expect(container).not.toHaveTextContent('withdrawn')
})

it('limits a port call to the voyage and the port of the same record, and refuses answers it did not ask for', async () => {
  const facts = { voyage_id: { state: 'Known', value: token }, port: { state: 'Unknown', value: null }, log_date: { state: 'Known', value: '2026-12-04' } }
  expect(referenceDepends('port_call_id', facts)).toEqual({ voyage: token, port: null }); expect(referenceDepends('watch_engineer', facts)).toEqual({ date: '2026-12-04' }); expect(referenceDepends('voyage_id', facts)).toEqual({})
  const ask = () => recordReferenceApi.options(ship, 'Port', 'voyage_id', '', {}, new AbortController().signal)
  for (const bad of [options({ vesselId: id }), options({ state: 'ACCESS_REQUIRED' }), options({ items: [{ ...option, revision: 4 }] }), options({ extra: true })]) { reply = () => bad; await expect(ask()).rejects.toMatchObject({ status: 502 }) }
})

it('keeps the list and the names of a page when one row cannot be read', async () => {
  reply = () => options({ items: [{ ...option, label: '' }, option] }); const picked = render(picker(null)); fireEvent.focus(screen.getByRole('combobox')); await screen.findByRole('option', { name: option.label }); expect(screen.getAllByRole('option')).toHaveLength(2); picked.unmount()
  const facts = { voyage_id: { state: 'Known', value: token }, port: { state: 'Known', value: port } }
  reply = () => ({ vesselId: ship, kind: 'Port', items: [{ field: 'voyage_id', token, state: 'CURRENT', label: '' }, { field: 'port', token: port, state: 'REVIEW_REQUIRED', label: 'FICTIONAL North' }] })
  const { container } = render(<ReferenceNames vessel={ship} kind="Port" records={[facts]}><p>{factValue('voyage_id', token)}</p><p>{factValue('port', port)}</p></ReferenceNames>)
  await waitFor(() => expect(container).toHaveTextContent('Linked record, no name visible to youFICTIONAL North (withdrawn, cancelled or out of use)'))
})

it('takes the port call out when another voyage or port is chosen and names a refused link', () => {
  const call = `port-call:${id}@2`, known = (value: string) => ({ state: 'Known', value }), before = { voyage_id: known(token), port: known(port), port_call_id: known(call), remarks: known('a') }
  expect(followVoyage(before, { ...before, voyage_id: known(`voyage:${ship}@1`) }).port_call_id).toEqual({ state: 'Known', value: '' }); expect(followVoyage(before, { ...before, port: { state: 'Unknown', value: null! } }).port_call_id.value).toBe('')
  const same = { ...before, remarks: known('b') }, both = { ...before, voyage_id: known(`voyage:${ship}@1`), port_call_id: known(`port-call:${ship}@1`) }; expect(followVoyage(before, same)).toBe(same); expect(followVoyage(before, both)).toBe(both)
  const label = (field: string) => field === 'port_call_id' ? 'Port call' : undefined
  expect(linkRefusal({ code: 'linked_resource_unavailable', errors: { port_call_id: ['x'] } }, label, 'en')).toMatch(/^Port call: The linked record/); expect(linkRefusal({ code: 'linked_resource_unavailable', errors: {} }, label, 'en')).toMatch(/^The linked record/)
  expect(linkRefusal({ code: 'validation_failed', errors: {} }, label, 'en')).toBeNull(); expect(linkRefusal(null, label, 'en')).toBeNull()
})
