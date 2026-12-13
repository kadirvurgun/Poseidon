import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { emptyPermit } from './permit-api'
import { PermitToWorkOfflinePanel, permitRowStatus } from './PermitToWorkOfflinePanel'
import { permitOfflineOps, predecessorRejected, type PermitOfflineCapture, type PermitOfflineConflict, type PermitPending, type PermitToWorkOfflineApplication } from './permit-to-work-offline'

// QA OFF-05 #2/#3/#5 panel behaviour with a synthetic offline application. FICTIONAL data only.
const id = (n: number) => `77777777-7777-4777-8777-${String(n).padStart(12, '0')}`
const vessel = id(100), permitId = id(1), at = '2026-12-13T08:00:00Z'
function row(n: number, operation: PermitOfflineCapture['operation'], extra: Partial<PermitPending> = {}): PermitPending {
  const commandId = id(n)
  return { commandId, revision: 1, body: '{}', capture: { commandId, permitId, keyId: id(8), deviceId: id(7), policyVersion: 'fictional-v1', policyDigest: 'B'.repeat(64),
    sourceVersion: 'synthetic', operation, baseVersion: 9, baseRevision: 4, capturedAt: at, offsetMinutes: 0 }, ...extra }
}
const recorded = (r: PermitPending, result = 'Committed', state = 'ACTIVE') => ({ ...r, outcome: { commandId: r.commandId, operation: r.capture.operation, result, permitId, baseVersion: 9,
  serverVersion: 10, revision: 5, state, parentCommandId: null, receivedAt: at } }) as PermitPending
function app(conflict?: PermitOfflineConflict) {
  return { context: { id: id(3), vesselId: vessel, serverTime: at, expiresAt: '2026-12-13T09:00:00Z' }, leaseState: () => 'active', active: () => true,
    conflict: vi.fn(async () => conflict), captures: vi.fn(async () => []), sync: vi.fn(), discard: vi.fn() } as unknown as PermitToWorkOfflineApplication
}
const panel = (a: PermitToWorkOfflineApplication, rows: PermitPending[]) => render(<PermitToWorkOfflinePanel vessel={vessel} language="en" online app={a} rows={rows} labels={{}}
  onApp={() => undefined} onRows={() => undefined} onSynced={() => undefined}/>)
beforeEach(async () => { await changeAppLanguage('en', false) })

describe('PTW offline panel (QA OFF-05)', () => {
  it('words a recorded gas reading or isolation point as "not verified", never "still a draft", whatever the permit state', () => {
    expect(permitRowStatus(recorded(row(1, permitOfflineOps.gas))).key).toBe('status_recorded')
    expect(permitRowStatus(recorded(row(2, permitOfflineOps.isolation), 'Committed', 'SUBMITTED')).key).toBe('status_recorded')
    expect(permitRowStatus(recorded(row(3, permitOfflineOps.edit), 'Committed', 'DRAFT')).key).toBe('status_committed')
    panel(app(), [recorded(row(1, permitOfflineOps.gas))])
    const line = within(screen.getByTestId('ptw-offline-queue')).getByText('Gas measurement').closest('tr')!
    expect(line).toHaveTextContent('Recorded on the server · captured offline, not verified'); expect(line).not.toHaveTextContent('still a draft')
  })
  it('lists a rejected record and an orphaned successor for an explicit keep/discard and does not count them as pending', () => {
    panel(app(), [row(1, permitOfflineOps.create, { rejection: 'duplicate_code' }), row(2, permitOfflineOps.edit, { rejection: predecessorRejected })])
    const refused = screen.getByTestId('offline-refused-records')
    expect(within(refused).getByText(/Rejected by the server \(duplicate_code\)/)).toBeInTheDocument()
    expect(within(refused).getByText(/the earlier offline change it builds on was refused, rejected or discarded/)).toBeInTheDocument()
    expect(within(refused).getAllByRole('button', { name: 'Keep on device' })).toHaveLength(2)
    expect(screen.getByRole('button', { name: 'Send queued drafts' })).toBeDisabled()
  })
  it('shows a hazard-only difference, names what "apply my offline copy" removes and requires an acknowledgement', async () => {
    const user = userEvent.setup(), base = { ...emptyPermit(), title: 'FICTIONAL same' }
    const hazard = { id: id(20), description: 'FICTIONAL online-only hazard', sourceHazardId: null, controls: [{ id: id(21), description: 'FICTIONAL online control', required: true, confirmation: null }] }
    const conflict: PermitOfflineConflict = { commandId: id(1), enrollmentId: id(3), permitId, operation: permitOfflineOps.edit, currentVersion: 11, currentRevision: 6, state: 'DRAFT',
      base, captured: base, server: { ...base, hazards: [hazard] }, gas: null, isolation: null, choices: ['keepServer', 'useCaptured'], resolved: null }
    panel(app(conflict), [recorded(row(1, permitOfflineOps.edit), 'MaterialConflict', 'DRAFT')])
    await user.click(screen.getByRole('button', { name: 'Review conflict' }))
    const table = await screen.findByTestId('ptw-offline-conflict-diff')
    const hazards = within(table).getAllByRole('row').slice(1)
    expect(hazards).toHaveLength(1); expect(hazards[0]).toHaveAttribute('data-field', 'hazards')
    expect(hazards[0]).toHaveTextContent('FICTIONAL online-only hazard: FICTIONAL online control')
    expect(screen.getByTestId('ptw-offline-conflict-removals')).toHaveTextContent('Hazards and controls: FICTIONAL online-only hazard: FICTIONAL online control')
    const apply = screen.getByRole('button', { name: 'Apply my offline copy' })
    expect(apply).toBeDisabled(); expect(screen.getByRole('button', { name: 'Keep server copy' })).toBeEnabled()
    await user.click(screen.getByLabelText('I have checked these items and accept that they are removed from the permit.'))
    expect(apply).toBeEnabled()
  })
})
