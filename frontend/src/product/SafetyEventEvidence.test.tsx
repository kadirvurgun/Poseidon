import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { personText, SafetyEventEvidence } from './SafetyEventEvidence'
import { evidenceApi } from './safety-event-files-api'
import type { SafetyEvent } from './safety-events-api'
import { changeAppLanguage } from '../i18n'

// FIELDS-SAFETY. FICTIONAL content only.
const vessel = '11111111-1111-4111-8111-111111111111', eventId = '22222222-2222-4222-8222-222222222222', fileId = '33333333-3333-4333-8333-333333333333', person = '44444444-4444-4444-8444-444444444444', twin = '55555555-5555-4555-8555-555555555555'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const event = { id: eventId, version: 7, actions: [] } as unknown as SafetyEvent
const file = (patch: object = {}) => ({ id: fileId, eventId, purpose: 'REPORT', actionId: null, caption: 'FICTIONAL line', name: 'evidence-report.png', mime: 'image/png', length: 209715, state: 'CleanTransport',
  createdAt: '2026-12-01T08:00:00+00:00', uploadedBy: null, canWithdraw: true, version: 3, ...patch })
let list: unknown, sent: { url: string; init: RequestInit }[]
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []
  list = { items: [file()], uploadPurposes: ['REPORT'], uploadActions: [], available: true, maxBytes: 1048576, allowedTypes: ['image/png'] }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, csrfToken: 'synthetic-only' })
    if (init?.method) { sent.push({ url, init }); return json(url.includes('/withdraw') ? file({ state: 'Withdrawn', canWithdraw: false }) : file({ state: init.method === 'PUT' ? 'CleanTransport' : 'Pending' })) }
    return json(list)
  }))
})
afterEach(() => vi.unstubAllGlobals())

it('lists the files without an uploader for a report and withdraws the own file', async () => {
  render(<SafetyEventEvidence vessel={vessel} event={event} people={null} disabled={false}/>)
  const section = await screen.findByTestId('safety-evidence')
  expect(await within(section).findByText('FICTIONAL line')).toBeInTheDocument()
  expect(section).not.toHaveTextContent(fileId)
  await userEvent.click(within(section).getByRole('button', { name: 'Remove' }))
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0].url).toContain(`/files/${fileId}/withdraw`); expect(JSON.parse(String(sent[0].init.body))).toEqual({ expectedVersion: 3 })
})

it('declares the checksum first and sends the same bytes; the file name stays on the device', async () => {
  list = { ...list as object, items: [] }
  render(<SafetyEventEvidence vessel={vessel} event={event} people={null} disabled={false}/>)
  expect(await screen.findByText('No file is attached.')).toBeInTheDocument()
  const picture = new File([new Uint8Array([1, 2, 3])], 'private-name.png', { type: 'image/png' })
  picture.arrayBuffer = async () => new Uint8Array([1, 2, 3]).buffer
  vi.spyOn(crypto.subtle, 'digest').mockResolvedValue(new Uint8Array(32).buffer) // jsdom buffers belong to another realm
  await userEvent.type(screen.getByLabelText('What the file shows'), 'FICTIONAL deck')
  await userEvent.upload(document.querySelector<HTMLInputElement>('#se-file')!, picture)
  await userEvent.click(document.querySelector<HTMLButtonElement>('form button[type=submit]')!)
  await waitFor(() => expect(sent).toHaveLength(2))
  const declared = JSON.parse(String(sent[0].init.body))
  expect(declared).toMatchObject({ purpose: 'REPORT', actionId: null, caption: 'FICTIONAL deck', mime: 'image/png', length: 3 }); expect(declared.checksum).toMatch(/^[0-9A-F]{64}$/)
  expect(JSON.stringify(sent[0])).not.toContain('private-name'); expect(sent[1].init.method).toBe('PUT')
})

// UAT QA-002 (29.12.2026): the UAT answer was 200 with available true, no action and PNG named twice (bound default plus configured list).
it('opens the list and the upload form for the real answer with a repeated type and no action', async () => {
  list = { items: [], uploadPurposes: ['REPORT', 'INVESTIGATION'], uploadActions: [], available: true, maxBytes: 5242880, allowedTypes: ['image/png', 'image/png', 'image/jpeg', 'application/pdf'] }
  render(<SafetyEventEvidence vessel={vessel} event={event} people={null} disabled={false}/>)
  expect(await screen.findByText('No file is attached.')).toBeInTheDocument()
  expect(screen.queryByRole('alert')).toBeNull()
  expect(document.querySelector<HTMLInputElement>('#se-file')!.accept).toBe('image/png,image/jpeg,application/pdf')
  expect(within(screen.getByLabelText('Belongs to')).getAllByRole('option')).toHaveLength(2)
})

it('still refuses a file type outside the closed list', async () => {
  list = { ...list as object, allowedTypes: ['image/png', 'text/plain'] }
  await expect(evidenceApi.list(vessel, eventId, new AbortController().signal)).rejects.toMatchObject({ status: 502 })
})

it('refuses an answer that names the uploader of a report', async () => {
  list = { ...list as object, items: [file({ uploadedBy: person })] }
  await expect(evidenceApi.list(vessel, eventId, new AbortController().signal)).rejects.toMatchObject({ status: 502 })
})

it('shows an account by its roles and keeps two equal ones apart', () => {
  const people = [{ id: person, roles: ['MASTER'], canOwn: true }, { id: twin, roles: ['MASTER'], canOwn: true }]
  expect(personText(null, people, 'en')).toBeNull()
  expect(personText(person, people, 'en')).toContain('(4444)')
  expect(personText(person, people.slice(0, 1), 'en')).not.toContain('4444')
  expect(personText(person, null, 'en')).not.toContain('4444')
})
