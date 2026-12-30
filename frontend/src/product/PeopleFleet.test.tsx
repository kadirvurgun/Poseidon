import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { CrewFleetWorkspace } from './CrewFleetWorkspace'
import { HrRecordList } from './HrRecordList'
import { gridRow, gridRows, rowAction, rowActions } from './list-grid.test-helper'
import { CyberCaseFleet, CyberControlFleet, DocumentFleet, InspectionFleet } from './PeopleFleetGrids'
import { peopleFleetApi } from './people-fleet-api'

// UX-PEOPLE-GRID: the lists of every vessel. Synthetic identities and FICTIONAL data only; the mocked API proves the UI only (the server rule is
// PeopleFleetListTests).
const shipA = '11111111-1111-4111-8111-111111111111', shipB = '22222222-2222-4222-8222-222222222222', recordA = '33333333-3333-4333-8333-333333333333', recordB = '44444444-4444-4444-8444-444444444444'
const assignment = '55555555-5555-4555-8555-555555555555', actorId = '66666666-6666-4666-8666-666666666666', tenantId = '77777777-7777-4777-8777-777777777777', at = '2026-12-10T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const onA = { id: recordA, vesselId: shipA, vesselCode: 'FICT-A', vesselName: 'FICTIONAL A' }, onB = { id: recordB, vesselId: shipB, vesselCode: 'FICT-B', vesselName: 'FICTIONAL B' }
const fleet = (b = false) => [{ id: shipA, code: 'FICT-A', name: 'FICTIONAL A', kind: 'Ship', status: 'Active', canWrite: true }, { id: shipB, code: 'FICT-B', name: 'FICTIONAL B', kind: 'Ship', status: 'Active', canWrite: b }]
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, truncated: false, canWrite: true, fleet: fleet(), coverage: [], ...patch })
const person = { fullName: 'SYNTHETIC ONE', privacyScope: 'IdentityPermitted', rank: 'FICTIONAL MASTER', capacity: null, department: 'DECK', nationality: null, nationalityState: 'Withheld', from: '2026-12-01', to: null, presenceState: 'OnboardDeclaration', profileStatus: 'ONBOARD', canEdit: true }
const certificate = { assignmentId: assignment, displayName: null, nameState: 'Restricted', positionCode: 'FICT-POS', rank: null, certificateTypeReference: 'FICTIONAL-STCW', issueDate: '2025-01-01', expiryDate: '2027-01-01', endorsementRequired: false, endorsementExpiry: null, status: 'VALID', assertionDuty: null, assertionAt: null, syncState: 'Unknown' }
const control = { code: 'FICT-C1', title: 'FICTIONAL control', responsibleRole: null, implementationState: 'UNKNOWN', state: 'DRAFT', version: 2, canEdit: true, canRevise: false, canRetire: true, savedAt: at }
const incident = { caseNo: 'CYB-FICT-1', summary: 'FICTIONAL case', severity: 'UNASSESSED', observedAt: null, state: 'REPORTED', version: 1, canEdit: true, savedAt: at }
const inspection = { referenceNo: 'FICT-SIRE-1', inspectionDate: '2026-11-01', state: 'OPEN', applicability: 'APPLICABLE', items: 4, openFindings: 1, pendingImport: true }
const document1 = { code: 'FICT-D1', title: 'FICTIONAL manual', classification: 'INTERNAL', currentRevision: null, latestRevision: 3, holdActive: false, retentionState: 'ACTIVE', disposalState: 'NONE' }

let replies: Record<string, unknown> = {}, requests: string[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false); requests = []; replies = {}
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    requests.push(url)
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    const key = Object.keys(replies).find(k => url.includes('/api/v1/' + k))
    return key ? json(replies[key]) : json({}, 404)
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.history.replaceState(null, '', '/') })

it('refuses a fleet row that carries more than the list of one vessel, or a name without the right to it', async () => {
  const read = (body: unknown) => { replies['crew-roster/fleet'] = body; return peopleFleetApi.crew(null, new AbortController().signal) }
  expect((await read(page([{ ...onA, ...person }]))).items[0].fullName).toBe('SYNTHETIC ONE')
  await expect(read(page([{ ...onA, ...person, employeeNo: 'FICT-1' }]))).rejects.toThrow()
  await expect(read(page([{ ...onA, ...person, privacyScope: 'Withheld' }]))).rejects.toThrow()
  replies['crew-certificates/fleet'] = page([{ ...onA, ...certificate, displayName: 'SYNTHETIC ONE' }])
  await expect(peopleFleetApi.certificates(null, new AbortController().signal)).rejects.toThrow()
  // A row of another vessel than the one asked for is never shown under it.
  replies['cyber-controls/fleet'] = page([{ ...onB, ...control }])
  await expect(peopleFleetApi.controls(shipA, new AbortController().signal)).rejects.toThrow()
})

it('lists the crew of every vessel with the vessel, keeps a withheld name withheld and edits only what the server allows', async () => {
  replies['crew-roster/fleet'] = page([{ ...onA, ...person }, { ...onB, ...person, fullName: null, privacyScope: 'Withheld', presenceState: 'Unknown', canEdit: false }])
  render(<CrewFleetWorkspace view="roster"/>)
  expect(await gridRow('SYNTHETIC ONE')).toHaveTextContent('FICT-A · FICTIONAL A'); expect(await gridRow('FICT-B')).toHaveTextContent('Withheld')
  expect(requests.filter(u => u.includes('crew-roster/fleet')).every(u => !u.includes('vesselId'))).toBe(true)
  expect(screen.getByText('Declared records · not a decision').closest('details')).toHaveTextContent('About'); expect(screen.getByRole('button', { name: 'Refresh' })).toBeVisible()
  expect(await rowActions(await gridRow('SYNTHETIC ONE'))).toEqual(['View', 'Edit']); await userEvent.keyboard('{Escape}')
  expect(await rowActions(await gridRow('FICT-B'))).toEqual(['View'])
})

it('lists the crew certificates of every vessel for reading only', async () => {
  replies['crew-certificates/fleet'] = page([{ ...onA, ...certificate }], { canWrite: false })
  render(<CrewFleetWorkspace view="certificates"/>)
  const row = await gridRow('FICTIONAL-STCW'); expect(row).toHaveTextContent('FICT-A · FICTIONAL A'); expect(row).not.toHaveTextContent('SYNTHETIC')
  expect(await rowActions(row)).toEqual(['View']); expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
})

it('opens a cyber control, its form or a new one on its vessel, and asks for the vessel when there are several', async () => {
  replies['cyber-controls/fleet'] = page([{ ...onA, ...control }, { ...onB, ...control, code: 'FICT-C2', state: 'APPROVED', canEdit: false, canRevise: true }]); const go = vi.fn()
  const shown = render(<CyberControlFleet language="en" go={go}/>)
  expect(await rowActions(await gridRow('FICT-C1'))).toEqual(['View', 'Edit', 'Retire']); await rowAction(await gridRow('FICT-C1'), 'Edit')
  expect(go).toHaveBeenLastCalledWith(`/app/cyber-control?vessel=${shipA}#record-${recordA}/control-${recordA}`)
  expect(await rowActions(await gridRow('FICT-C2'))).not.toContain('Edit'); await rowAction(await gridRow('FICT-C2'), 'View')
  expect(go).toHaveBeenLastCalledWith(`/app/cyber-control?vessel=${shipB}#record-${recordB}`)
  await userEvent.click(screen.getByRole('button', { name: 'New' })); expect(go).toHaveBeenLastCalledWith(`/app/cyber-control?vessel=${shipA}#control-new`)
  shown.unmount(); replies['cyber-controls/fleet'] = page([], { fleet: fleet(true) }); render(<CyberControlFleet language="en" go={go}/>)
  await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled()); await userEvent.click(screen.getByRole('button', { name: 'New' }))
  await userEvent.click(within(screen.getByRole('form', { name: 'New record' })).getByRole('button', { name: /^Vessel ?\(required\)/ }))
  await userEvent.click(within(screen.getByRole('dialog')).getByRole('option', { name: /FICTIONAL B/ })); expect(go).toHaveBeenLastCalledWith(`/app/cyber-control?vessel=${shipB}#control-new`)
})

it('lists cyber cases, inspections and controlled documents with their vessel; nothing can be removed there', async () => {
  replies['cyber-incidents/fleet'] = page([{ ...onA, ...incident }]); replies['industry-assurance/fleet'] = page([{ ...onB, ...inspection }]); replies['controlled-documents/fleet'] = page([{ ...onA, ...document1 }], { canWrite: false }); const go = vi.fn()
  render(<CyberCaseFleet language="en" go={go}/>); expect(await gridRow('CYB-FICT-1')).toHaveTextContent('Not assessed'); expect((await rowActions(await gridRow('CYB-FICT-1'))).some(x => /delete|retire|cancel/i.test(x!))).toBe(false); cleanup()
  render(<InspectionFleet language="en" go={go}/>); expect(await rowActions(await gridRow('FICT-SIRE-1'))).toEqual(['View']); await rowAction(await gridRow('FICT-SIRE-1'), 'View')
  expect(go).toHaveBeenLastCalledWith(`/app/industry-assurance?vessel=${shipB}&inspection=${recordB}`); cleanup()
  render(<DocumentFleet language="en" go={go} vessel={null} onVessel={vi.fn()}/>); const row = await gridRow('FICT-D1'); expect(row).toHaveTextContent('Not in operational force'); expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
  await rowAction(row, 'View'); expect(go).toHaveBeenLastCalledWith(`/app/document-compare/${shipA}?document=${recordA}`)
})

it('opens the record that the list of every vessel asked for, and leaves the address clean', async () => {
  window.history.replaceState(null, '', `/app/cyber-control?vessel=${shipA}#record-${recordB}`)
  render(<HrRecordList id="x" label="FICTIONAL list" language="en" reload={0} emptyText="none" rows={[{ id: recordA, name: 'ONE' }, { id: recordB, name: 'TWO' }]} rowLabel={r => r.name} columns={[{ key: 'name', header: 'Name', value: r => r.name }]} detail={r => <p>detail of {r.name}</p>}/>)
  expect(screen.getByText('detail of TWO')).toBeVisible(); expect(gridRows()).toHaveLength(2); await waitFor(() => expect(window.location.hash).toBe(''))
})
