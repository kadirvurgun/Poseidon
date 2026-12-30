import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { gridRow, gridRows } from './list-grid.test-helper'
import { decodeHr } from './hr-api'
import { credentialTypeShape, parseCodes, parseDays, typeOptions, type CredentialType } from './credential-type-api'
import { CredentialTypeWorkspace } from './CredentialTypeWorkspace'

// STCW-02 client contract (PO-20261219-02 "Belge türü kataloğu"). Fictional types only; nothing is published by the client.
const type: CredentialType = {
  id: '44444444-4444-4444-8444-444444444444', code: 'STCW-III-2-COC', name: 'FICTIONAL III/2 CoC', group: 'Coc', stcwReference: 'STCW III/2', defaultValidityMonths: 60,
  noExpiryAllowed: false, endorsementRequired: true, noticeDays: [90, 30, 0], substitutes: ['STCW-III-1-COC'], notes: null, state: 'Active', provenance: 'Manual',
  createdBy: 'a', createdAt: '2026-12-01T08:00:00Z', approvedBy: 'b', approvedAt: '2026-12-02T08:00:00Z', statusReason: null, revision: 2, version: 3,
  canEdit: false, canPublish: false, canRetire: false, canCancel: false,
}
const draft: CredentialType = { ...type, id: '55555555-5555-4555-8555-555555555555', code: 'STCW-VI-1-BST', name: 'FICTIONAL VI/1', group: 'Cop', state: 'Draft',
  provenance: 'CandidateUnverified', approvedBy: null, approvedAt: null, canEdit: true, canCancel: true }

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('accepts only the closed catalog type shape', () => {
  expect(decodeHr(credentialTypeShape, type).code).toBe('STCW-III-2-COC')
  expect(() => decodeHr(credentialTypeShape, { ...type, state: 'Approved' })).toThrow()
  expect(() => decodeHr(credentialTypeShape, { ...type, group: 'Other' })).toThrow()
  expect(() => decodeHr(credentialTypeShape, { ...type, vesselId: type.id })).toThrow()
})

it('offers only published types on a person document, keeping the record\'s own unpublished code visible', () => {
  expect(typeOptions([type, draft]).map(x => x[0])).toEqual(['STCW-III-2-COC'])
  expect(typeOptions([type, draft], 'LEGACY-FREE-TEXT').map(x => x[0])).toEqual(['LEGACY-FREE-TEXT', 'STCW-III-2-COC'])
  expect(typeOptions([type], 'STCW-III-2-COC')).toHaveLength(1)
})

it('reads warning tiers and substitute codes as typed', () => {
  expect(parseDays('90, 60 / 30 7 0')).toEqual([90, 60, 30, 7, 0])
  expect(parseDays('  ')).toBeNull()
  expect(parseCodes('stcw-ii-1-coc, STCW-II-2-COC-CM')).toEqual(['STCW-II-1-COC', 'STCW-II-2-COC-CM'])
})

it('lists the catalog and marks candidate content as an unverified draft', async () => {
  const list = { items: [type, draft], canCreate: false, canLoadCandidates: false, groups: ['Coc', 'Cop'], defaultNoticeDays: [90, 60, 30, 7, 0], candidateCount: 30 }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify(url.includes('/session') ? { authenticated: false } : list),
    { status: 200, headers: { 'Content-Type': 'application/json' } })))
  render(<CredentialTypeWorkspace/>)
  expect(await screen.findByText('STCW-III-2-COC')).toBeTruthy()
  // The page opens in the default language (Turkish).
  expect(screen.getByText('Taslak · aday içerik, doğrulanmadı')).toBeTruthy()
  expect(document.querySelector('.state-badge[data-state="Active"]')?.textContent).toBe('Yayımlandı')
  expect(screen.queryByRole('button', { name: 'Yayımla' })).toBeNull()
})

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Belge türü kataloğu"): the catalog is the standard grid; a row opens the type beside it.
it('PO6-D lists the catalog on the standard grid and opens a type beside the list', async () => {
  const list = { items: [type, draft], canCreate: false, canLoadCandidates: false, groups: ['Coc', 'Cop'], defaultNoticeDays: [90, 60, 30, 7, 0], candidateCount: 30 }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify(url.includes('/session') ? { authenticated: false } : list),
    { status: 200, headers: { 'Content-Type': 'application/json' } })))
  render(<CredentialTypeWorkspace/>)
  await waitFor(() => expect(gridRows()).toHaveLength(2))
  expect(document.querySelector('[data-testid="credential-types"] input[type="search"]')).not.toBeNull()
  fireEvent.click(await gridRow('STCW-VI-1-BST'))
  const panel = await screen.findByTestId('credential-type-record')
  expect(panel.querySelector('[data-type="55555555-5555-4555-8555-555555555555"]')).not.toBeNull()
  // Without the right to add a type there is no New command.
  expect(screen.queryByRole('button', { name: 'Yeni belge türü' })).toBeNull()
})

// QA-045 (UAT 29.12.2026): no folded creation areas under the list; "New" opens the creation form and the candidate loader as one page.
it('opens the new type form as its own page instead of folded areas under the list', async () => {
  const list = { items: [type], canCreate: true, canLoadCandidates: true, groups: ['Coc', 'Cop'], defaultNoticeDays: [90, 60, 30, 7, 0], candidateCount: 30 }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify(url.includes('/session') ? { authenticated: false } : list),
    { status: 200, headers: { 'Content-Type': 'application/json' } })))
  render(<CredentialTypeWorkspace/>)
  await waitFor(() => expect(gridRows()).toHaveLength(1))
  expect(document.getElementById('credential-type-new-box')).toBeNull()
  expect(document.querySelectorAll('[data-testid="credential-types"] form')).toHaveLength(0)
  fireEvent.click(screen.getAllByRole('button', { name: /Yeni belge türü/ })[0])
  const page = await screen.findByTestId('credential-type-new')
  expect(page.querySelector('#credential-type-new-box form')).not.toBeNull()
  // The draft form and the candidate loader, both on the creation page.
  expect(page.querySelectorAll('form')).toHaveLength(2)
})

// UAT QA-023 (30.12.2026): a type the server refuses names its fields; the open form marks exactly those.
it('marks the fields the server refused on the new type form', async () => {
  const list = { items: [type], canCreate: true, canLoadCandidates: false, groups: ['Coc', 'Cop'], defaultNoticeDays: [90, 60, 30, 7, 0], candidateCount: 0 }
  const fetch = vi.fn(async (url: string, init?: RequestInit) => new Response(JSON.stringify(
    url.includes('/session') ? { authenticated: true, canRead: true, actorId: '66666666-6666-4666-8666-666666666666', tenantId: '77777777-7777-4777-8777-777777777777', csrfToken: 'synthetic-only' }
      : init?.method === 'POST' ? { code: 'validation_failed', errors: { noticeDays: ['validation_failed'] }, correlationId: 'c1' } : list),
    { status: init?.method === 'POST' ? 400 : 200, headers: { 'Content-Type': 'application/json' } }))
  vi.stubGlobal('fetch', fetch)
  render(<CredentialTypeWorkspace/>)
  await waitFor(() => expect(gridRows()).toHaveLength(1))
  fireEvent.click(screen.getAllByRole('button', { name: /Yeni belge türü/ })[0])
  await screen.findByTestId('credential-type-new')
  fireEvent.change(document.getElementById('credential-type-new-code')!, { target: { value: 'STCW-VI-2-PSC' } })
  fireEvent.change(document.getElementById('credential-type-new-name')!, { target: { value: 'FICTIONAL VI/2' } })
  fireEvent.change(document.getElementById('credential-type-new-noticeDays')!, { target: { value: '90, 400' } })
  fireEvent.submit(document.querySelector('#credential-type-new-box form')!)
  await waitFor(() => expect(document.getElementById('credential-type-new-noticeDays')).toHaveAttribute('aria-invalid', 'true'))
  expect(document.getElementById('credential-type-new-code')).toHaveAttribute('aria-invalid', 'false')
})

// UAT QA-023: a duplicate code (409 credential_type_code_duplicate) carries no field list; the form still marks the code.
it('marks the code field when the server refuses a duplicate code', async () => {
  const list = { items: [type], canCreate: true, canLoadCandidates: false, groups: ['Coc', 'Cop'], defaultNoticeDays: [90, 60, 30, 7, 0], candidateCount: 0 }
  const fetch = vi.fn(async (url: string, init?: RequestInit) => new Response(JSON.stringify(
    url.includes('/session') ? { authenticated: true, canRead: true, actorId: '66666666-6666-4666-8666-666666666666', tenantId: '77777777-7777-4777-8777-777777777777', csrfToken: 'synthetic-only' }
      : init?.method === 'POST' ? { code: 'credential_type_code_duplicate', correlationId: 'c1' } : list),
    { status: init?.method === 'POST' ? 409 : 200, headers: { 'Content-Type': 'application/json' } }))
  vi.stubGlobal('fetch', fetch)
  render(<CredentialTypeWorkspace/>)
  await waitFor(() => expect(gridRows()).toHaveLength(1))
  fireEvent.click(screen.getAllByRole('button', { name: /Yeni belge türü/ })[0])
  await screen.findByTestId('credential-type-new')
  fireEvent.change(document.getElementById('credential-type-new-code')!, { target: { value: 'STCW-VI-2-PSC' } })
  fireEvent.change(document.getElementById('credential-type-new-name')!, { target: { value: 'FICTIONAL VI/2' } })
  fireEvent.submit(document.querySelector('#credential-type-new-box form')!)
  await waitFor(() => expect(document.getElementById('credential-type-new-code')).toHaveAttribute('aria-invalid', 'true'))
  expect(document.getElementById('credential-type-new-name')).toHaveAttribute('aria-invalid', 'false')
})
