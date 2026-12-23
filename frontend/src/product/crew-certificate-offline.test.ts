import { describe, expect, it } from 'vitest'
import { crewCertificateOfflinePath, crewCertificateSnapshotFreshness, decodeCrewCertificateOfflineSnapshot, offlineCertificatePresentation,
  type CrewCertificateOfflineItem } from './crew-certificate-offline'

// OFF-03 (RAD-001-AC4) strict decoder and presentation: an unknown/unverified certificate or an expired copy is never valid.
const vessel = '11111111-1111-4111-8111-111111111111'
const item = (overrides: Record<string, unknown> = {}) => ({
  credentialId: '33333333-3333-4333-8333-333333333333', assignmentId: '22222222-2222-4222-8222-222222222222', holderDisplayName: 'FICTIONAL Person',
  holderNameState: 'Visible', positionCode: 'DEMO.MASTER', rank: null, certificateTypeReference: 'FICTIONAL-COC',
  issueDate: '2025-01-01', expiryDate: '2030-01-01', endorsementRequired: false, endorsementExpiry: null, verificationState: 'Unverified',
  assertionState: null, assertionCurrent: false, statusAtSnapshot: 'UNVERIFIED', ...overrides })
const offlineSnapshot = (overrides: Record<string, unknown> = {}) => ({
  vesselId: vessel, policyVersion: 'crew-certificate-offline-snapshot.v2', snapshotAt: '2026-12-13T08:00:00.1234567+00:00', notAfter: '2026-12-14T08:00:00.1234567+00:00',
  referenceDate: '2026-12-13', items: [item()], truncated: false, excludedHealthCount: 1, excludedFields: ['DateOfBirth', 'MedicalData'],
  qualifications: ['READ_ONLY_LAST_SYNCHRONIZED_COPY'], classification: 'ReadOnlyLookupSnapshot;NotAnEligibilityOrAssignmentDecision',
  sourceVersion: 'po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03', ...overrides })

describe('crew certificate offline snapshot decoder', () => {
  it('accepts the server contract and keeps the stored verification state unchanged', () => {
    const decoded = decodeCrewCertificateOfflineSnapshot(offlineSnapshot({ items: [item({ verificationState: 'PENDING_VERIFICATION' }), item({
      credentialId: '44444444-4444-4444-8444-444444444444', verificationState: 'UNKNOWN', statusAtSnapshot: 'EXPIRY_UNKNOWN', expiryDate: null })] }), vessel)
    expect(decoded.items.map(i => i.verificationState)).toEqual(['PENDING_VERIFICATION', 'UNKNOWN'])
    expect(decoded.excludedHealthCount).toBe(1)
  })
  it.each([
    ['an extra personal field', { items: [{ ...item(), dateOfBirth: '1990-01-01' }] }],
    ['a certificate number (minimized out until the privacy decision)', { items: [{ ...item(), certificateNumber: 'FICTIONAL-NO-1' }] }],
    ['a previous policy version', { policyVersion: 'crew-certificate-offline-snapshot.v1' }],
    ['a medical field', { items: [{ ...item(), medicalExpiry: '2027-01-01' }] }],
    ['a VERIFIED_CURRENT row without a current human Verified assertion', { items: [item({ statusAtSnapshot: 'VERIFIED_CURRENT' })] }],
    ['an unknown status', { items: [item({ statusAtSnapshot: 'VALID' })] }],
    ['a hidden name that still carries a name', { items: [item({ holderNameState: 'Restricted' })] }],
    ['an empty verification state', { items: [item({ verificationState: ' ' })] }],
    ['a copy readable longer than 24 hours', { notAfter: '2026-12-14T08:00:01.1234567+00:00' }],
    ['a notAfter before snapshotAt', { notAfter: '2026-12-13T07:00:00Z' }],
    ['a non-UTC server time', { snapshotAt: '2026-12-13T09:00:00+01:00' }],
    ['another vessel', { vesselId: '55555555-5555-4555-8555-555555555555' }],
    ['another policy', { policyVersion: 'v0' }],
    ['a reference date that is not the snapshot date', { referenceDate: '2026-12-12' }],
    ['a decision classification', { classification: 'Eligibility' }],
    ['more than 200 items', { items: Array.from({ length: 201 }, (_, n) => item({ credentialId: `33333333-3333-4333-8333-${String(n).padStart(12, '0')}` })) }],
    ['duplicate rows', { items: [item(), item()] }],
    ['a missing truncated flag', { truncated: undefined }],
  ])('refuses %s', (_, overrides) => {
    expect(() => decodeCrewCertificateOfflineSnapshot(offlineSnapshot(overrides), vessel)).toThrow()
  })
  it('builds the scoped read path only for a GUID vessel', () => {
    expect(crewCertificateOfflinePath(vessel)).toBe(`vessels/${vessel}/crew-certificate-offline/snapshot`)
    expect(() => crewCertificateOfflinePath('../x')).toThrow()
  })
})

describe('crew certificate offline presentation', () => {
  const s = decodeCrewCertificateOfflineSnapshot(offlineSnapshot(), vessel)
  const row = (overrides: Record<string, unknown>) => ({ ...s.items[0], ...overrides }) as CrewCertificateOfflineItem
  it('is current only strictly before notAfter and suspect when the device clock is behind the server', () => {
    expect(crewCertificateSnapshotFreshness(s, Date.parse('2026-12-13T12:00:00Z'))).toBe('current')
    expect(crewCertificateSnapshotFreshness(s, Date.parse(s.notAfter))).toBe('expired')
    expect(crewCertificateSnapshotFreshness(s, Date.parse('2026-12-20T00:00:00Z'))).toBe('expired')
    expect(crewCertificateSnapshotFreshness(s, Date.parse('2026-12-13T07:00:00Z'))).toBe('clock')
    expect(crewCertificateSnapshotFreshness(s, Number.NaN)).toBe('clock')
  })
  it('never presents an expired or clock-suspect copy as verified', () => {
    const verified = row({ statusAtSnapshot: 'VERIFIED_CURRENT', assertionState: 'Verified', assertionCurrent: true })
    expect(offlineCertificatePresentation(verified, 'current', '2026-12-13')).toEqual({ status: 'VERIFIED_CURRENT', tone: 'info' })
    expect(offlineCertificatePresentation(verified, 'expired', '2026-12-13')).toEqual({ status: 'SNAPSHOT_EXPIRED_UNVERIFIED', tone: 'warning' })
    expect(offlineCertificatePresentation(verified, 'clock', '2026-12-13')).toEqual({ status: 'SNAPSHOT_EXPIRED_UNVERIFIED', tone: 'warning' })
  })
  it('keeps UNKNOWN and unverified rows in a warning state and expired certificates as expired', () => {
    for (const status of ['UNVERIFIED', 'EXPIRY_UNKNOWN', 'VERIFICATION_NOT_CURRENT'])
      expect(offlineCertificatePresentation(row({ statusAtSnapshot: status, verificationState: 'UNKNOWN' }), 'current', '2026-12-13').tone).toBe('warning')
    expect(offlineCertificatePresentation(row({ expiryDate: '2026-12-13' }), 'current', '2026-12-13')).toEqual({ status: 'EXPIRED', tone: 'danger' })
    expect(offlineCertificatePresentation(row({ statusAtSnapshot: 'VERIFICATION_NEGATIVE' }), 'expired', '2026-12-13').tone).toBe('danger')
  })
})
