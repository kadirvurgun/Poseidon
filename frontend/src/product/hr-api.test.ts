import { expect, it } from 'vitest'
import { assignmentShape, decodeHr, isoToZoned, legalEntityShape, peoplePath, personPageShape, validZone, zonedToIso } from './hr-api'
import { readPeopleRoute } from './PeopleWorkspace'
import { readAssignmentRoute } from './CrewAssignmentsWorkspace'

// SCREENS-HR client contract. Fictional identifiers only.
const id = '11111111-1111-4111-8111-111111111111', other = '22222222-2222-4222-8222-222222222222', at = '2026-12-01T08:00:00Z'
const item = { id, displayName: 'FICTIONAL Person', nameState: 'Visible', personType: 'Shore', masterState: 'Draft', employments: null, currentPlans: null }
const page = (patch: object = {}) => ({ items: [{ ...item, ...patch }], offset: 0, hasMore: false, windowTruncated: false, searchAvailable: true })
const plan = { plannedFrom: at, plannedTo: '2026-12-31T08:00:00Z', plannedZoneId: 'UTC', state: 'Planned', plannedAt: at, approvedAt: null }
const actual = { status: 'NotStarted', actualFrom: null, actualTo: null, pendingReconciliation: 0, sessions: [], events: [] }
const assignment = { id, employmentId: other, personId: other, legalEntityId: other, kind: 'Shore', vesselId: null, positionId: null, plan, actual, revision: 1, version: 2, canApprove: false, stateChanges: null, person: null }

it('accepts only the closed server shapes', () => {
  expect(decodeHr(personPageShape, page()).items[0].employments).toBeNull()
  expect(() => decodeHr(personPageShape, page({ personType: 'Pilot' }))).toThrow()
  expect(() => decodeHr(personPageShape, page({ nationalId: 'x' }))).toThrow()
  expect(() => decodeHr(personPageShape, { ...page(), offset: -1 })).toThrow()
  expect(decodeHr(assignmentShape, assignment).actual.actualFrom).toBeNull()
  expect(() => decodeHr(assignmentShape, { ...assignment, plan: { ...plan, state: 'Ready' } })).toThrow()
  expect(() => decodeHr(assignmentShape, { ...assignment, person: { id, displayName: 'FICTIONAL Person', nameState: 'Restricted' } })).toThrow()
  expect(() => decodeHr(legalEntityShape, { id })).toThrow()
})

it('builds the people query without empty values', () => {
  expect(peoplePath({ q: ' ab c ', personType: '', masterState: 'Draft', legalEntityId: '', offset: 25 })).toBe('hr/people?q=ab+c&masterState=Draft&offset=25')
})

it('converts wall time only when it names exactly one instant', () => {
  expect(validZone('Europe/Istanbul')).toBe(true)
  expect(validZone('Mars/Base')).toBe(false)
  expect(zonedToIso('2026-12-04T09:30', 'Europe/Istanbul')).toBe('2026-12-04T06:30:00.000Z')
  expect(zonedToIso('2026-12-04T09:30', 'UTC')).toBe('2026-12-04T09:30:00.000Z')
  expect(zonedToIso('2026-03-29T02:30', 'Europe/Berlin')).toBeNull() // skipped hour
  expect(zonedToIso('2026-10-25T02:30', 'Europe/Berlin')).toBeNull() // repeated hour
  expect(zonedToIso('2026-12-04', 'UTC')).toBeNull()
  expect(isoToZoned('2026-12-04T06:30:00Z', 'Europe/Istanbul')).toBe('2026-12-04T09:30')
  expect(isoToZoned(null, 'UTC')).toBe('')
})

it('reads closed routes; only opaque identifiers may appear in the address', () => {
  expect(readPeopleRoute('/app/people-workspace')).toEqual({ view: 'people' })
  expect(readPeopleRoute(`/app/people-workspace/${id}`)).toEqual({ view: 'person', id })
  expect(readPeopleRoute(`/app/people-workspace/organization/${id}`)).toEqual({ view: 'company', id })
  expect(readPeopleRoute('/app/people-workspace?q=name').view).toBe('invalid')
  expect(readPeopleRoute('/app/people-workspace/unknown').view).toBe('invalid')
  expect(readAssignmentRoute(`/app/crew-assignments?vesselId=${id}`)).toEqual({ view: 'list', vesselId: id })
  expect(readAssignmentRoute(`/app/crew-assignments/new?employmentId=${id}`)).toEqual({ view: 'new', employmentId: id })
  expect(readAssignmentRoute('/app/crew-assignments?name=x').view).toBe('invalid')
  expect(readAssignmentRoute(`/app/crew-assignments/${id}?vesselId=${id}`).view).toBe('invalid')
})
