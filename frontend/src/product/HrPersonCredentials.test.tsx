import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { decodeHr } from './hr-api'
import { credentialShape, showDay } from './person-credential-api'
import { CrewPersonCredentialSummary } from './HrPersonCredentials'
import { readPeopleRoute } from './PeopleWorkspace'

// UAT QA-057 (29.12.2026): after "Save draft" the page moved to /people-workspace/<person>?credential=<id>, which the route reader
// refused as invalid: "Saved" came with "not found" and the person page went blank. The saved document now opens on its person page.
it('opens the person page on the address of a saved document and still refuses any other query', () => {
  const person = '11111111-1111-4111-8111-111111111111', doc = '22222222-2222-4222-8222-222222222222'
  expect(readPeopleRoute(`/app/people-workspace/${person}?credential=${doc}#person-credentials`)).toEqual({ view: 'person', id: person })
  expect(readPeopleRoute(`/app/people-workspace/${person}?credential=not-an-id`)).toEqual({ view: 'invalid' })
  expect(readPeopleRoute(`/app/people-workspace/${person}?credential=${doc}&q=name`)).toEqual({ view: 'invalid' })
  expect(readPeopleRoute(`/app/people-workspace?credential=${doc}`)).toEqual({ view: 'invalid' })
  expect(readPeopleRoute('/app/people-workspace?q=name')).toEqual({ view: 'invalid' })
})

// STCW-01 client contract (PO-20261219-01 #1, E2). Fictional identifiers and documents only; no verified evidence is invented.
const person = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222'
const credential = {
  id, personId: person, typeCode: 'STCW-II-1-COC', number: 'FICTIONAL-001', numberAbsentReason: null, issuer: 'FICTIONAL Authority', issuingCountryCode: 'TR',
  issueDate: '2024-03-01', expiryKind: 'Dated', expiryDate: '2027-01-10', noExpiryReason: null, limitations: null, vesselTypeScope: null, stcwReference: 'II/1',
  endorsementNumber: null, endorsementExpiry: null, notes: null, state: 'Submitted', alertState: 'DUE_SOON', badge: 'CRITICAL', daysLeft: 20, tier: 30,
  reasons: ['CREDENTIAL_EXPIRES_WITHIN_WINDOW', 'CREDENTIAL_UNVERIFIED'], evidenceFileId: null, supersedesCredentialId: null, supersededById: null, legacyCredentialId: null,
  provenance: 'Manual', revision: 2, version: 3, createdAt: '2026-12-01T08:00:00Z', submittedAt: '2026-12-02T08:00:00Z',
  canEdit: false, canSubmit: false, canVerify: false, canRenew: true, submitBlockers: [],
}
const list = { personId: person, person: null, items: [credential, { ...credential, id: '33333333-3333-4333-8333-333333333333', state: 'Cancelled' }],
  summary: { total: 1, critical: 1, renewalDue: 0, expired: 0, reviewRequired: 0, unverified: 1 }, referenceDate: '2026-12-21', canCreate: false,
  tiers: [90, 60, 30, 7, 0], expiryKinds: ['Dated', 'NoStatedExpiry', 'Unknown'], qualifications: [] }

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('accepts only the closed person credential shape', () => {
  expect(decodeHr(credentialShape, credential).badge).toBe('CRITICAL')
  expect(() => decodeHr(credentialShape, { ...credential, state: 'Ready' })).toThrow()
  expect(() => decodeHr(credentialShape, { ...credential, vesselId: person })).toThrow()
  expect(() => decodeHr(credentialShape, { ...credential, expiryDate: '10.01.2027' })).toThrow()
})

it('shows calendar days as dd.mm.yyyy in Turkish without a time zone shift', () => {
  expect(showDay('tr', '2027-01-10')).toBe('10.01.2027')
  expect(showDay('tr', null)).toBe('—')
})

it('reads the documents of the person on the crew card and offers no free-text declaration', async () => {
  const fetch = vi.fn(async () => new Response(JSON.stringify(list), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  vi.stubGlobal('fetch', fetch)
  render(<CrewPersonCredentialSummary person={person} language="en"/>)
  expect(await screen.findByText('STCW-II-1-COC')).toBeTruthy()
  expect(fetch).toHaveBeenCalledWith(`/api/v1/hr/people/${person}/credentials`, expect.anything())
  // Time state first, then the verification state: an unverified document is never shown as plain valid.
  expect(screen.getByText(/Critical \(20 days\) · not verified/)).toBeTruthy()
  expect(screen.getAllByRole('row')).toHaveLength(2)
  expect(screen.getByRole('link', { name: 'Open on the person card' }).getAttribute('href')).toBe(`/app/people-workspace/${person}#person-credentials`)
  expect(screen.queryByRole('textbox')).toBeNull()
  expect(screen.queryByRole('button')).toBeNull()
})
