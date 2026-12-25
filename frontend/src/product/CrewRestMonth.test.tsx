import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RestMonthRecord, RestViolationList } from './CrewRestMonth'
import { gridSegments, monthDays, monthEndMs, restRecordApi } from './crew-planning-api'
import { changeAppLanguage } from '../i18n'
import { planningCopy, type Ctx } from './crew-planning-shared'

// NP-04 monthly rest-hour record. Fictional people, vessel and records only.
const vessel = '33333333-3333-4333-8333-333333333333', assignment = '11111111-1111-4111-8111-111111111111', person = '22222222-2222-4222-8222-222222222222'
const ledgerId = '66666666-6666-4666-8666-666666666666', exId = '77777777-7777-4777-8777-777777777777'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const member = { assignmentId: assignment, personId: person, displayName: 'FICTIONAL Seafarer', nameState: 'Visible', positionCode: 'DEMO-AB', rank: null, from: '2026-11-01', to: null, presence: 'Unknown' }
const six = 'R'.repeat(12) + 'W'.repeat(12) + 'R'.repeat(12) + 'W'.repeat(12)
const day = (n: number, patch: object = {}) => ({ date: `2026-11-${String(n).padStart(2, '0')}`, workSeconds: 43200, restSeconds: 43200, unknownSeconds: 0, restPeriods: 2, longestRestSeconds: 21600, state: 'COMPLIANT', reason: 'REST_RULE_MET', ...patch })
const ledger = (state = 'DRAFT') => ({ id: ledgerId, assignmentId: assignment, coverageStart: '2026-11-01T00:00:00Z', coverageEnd: '2026-12-01T00:00:00Z', state, revision: 3, version: 9 })
const monthView = (patch: object = {}) => ({ vesselId: vessel, month: '2026-11', member, ledger: ledger(), grid: Array.from({ length: 30 }, () => six), days: Array.from({ length: 30 }, (_, i) => day(i + 1)),
  contentRevision: 3, signatures: [], exceptions: [], ruleState: 'APPROVED', ruleReason: 'COMPANY_RULE_APPROVED', assessedAt: '2026-12-01T08:00:00Z', canWrite: true, canVerify: false,
  canSignAsSeafarer: false, canSignAsMaster: false, aligned: true, qualifications: [], signAsDelegate: false, canAuthorize: false, ...patch })
const noDelegation = { delegationId: null, onBehalfPosition: null, authorizationCurrent: null }
const authId = '88888888-8888-4888-8888-888888888888'
const authorization = (patch: object = {}) => ({ id: authId, delegateAssignmentId: assignment, delegatePositionCode: 'DEMO-CO', delegateName: 'FICTIONAL Chief Officer', validFrom: '2026-12-01T00:00:00Z',
  validTo: '2026-12-20T00:00:00Z', state: 'ACTIVE', grantedByYou: true, forYou: false, reason: 'FICTIONAL master ashore', grantedAt: '2026-12-01T00:00:00Z', revokedAt: null, canRevoke: true, revision: 1, version: 5, ...patch })
let authBody: unknown = { vesselId: vessel, items: [], canAuthorize: false, maximumDays: 184, qualifications: [] }
const exception = (patch: object = {}) => ({ id: exId, assignmentId: assignment, periodStart: '2026-11-10T00:00:00Z', periodEnd: '2026-11-11T00:00:00Z', basis: 'SHIP_SAFETY', reason: 'FICTIONAL drill',
  state: 'REQUESTED', requestedByYou: false, requestedAt: '2026-11-11T08:00:00Z', decidedAt: null, decisionReason: null, revision: 1, version: 4, ...patch })
const violations = (patch: object = {}) => ({ vesselId: vessel, month: '2026-11', rows: [{ member, day: '2026-11-10', state: 'BREACH', reason: 'REST_24H_BELOW_MINIMUM', excepted: false, exceptionId: null }],
  unknown: [{ member, unknownDays: 3, reason: 'INCOMPLETE_RECORD' }], exceptions: [exception()], ruleState: 'APPROVED', ruleReason: 'COMPANY_RULE_APPROVED', truncated: false, assessedAt: '2026-12-01T08:00:00Z',
  canRequestException: true, canDecideException: true, exceptionBases: ['SHIP_SAFETY', 'CARGO'], qualifications: [], ...patch })
const fetcher = vi.fn(); let body: unknown = null
const signal = () => new AbortController().signal
beforeEach(async () => {
  await changeAppLanguage('en', false)
  authBody = { vesselId: vessel, items: [], canAuthorize: false, maximumDays: 184, qualifications: [] }
  fetcher.mockReset(); fetcher.mockImplementation(async (url: unknown) => json(String(url).includes('/work-rest/authorizations') ? authBody : body)); vi.stubGlobal('fetch', fetcher)
  vi.useFakeTimers({ toFake: ['Date'] }); vi.setSystemTime(new Date('2026-12-05T10:00:00Z'))
})
afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals(); vi.restoreAllMocks() })
const ctx = (run = vi.fn(async () => undefined)): Ctx => ({ t: planningCopy('en'), language: 'en', vessel, run, disabled: false, reload: 0, refresh: vi.fn() } as unknown as Ctx)

it('turns the grid back into segments that end at the last whole half hour and leave unknown time out', () => {
  const grid = ['R'.repeat(20) + 'U'.repeat(4) + 'W'.repeat(24), 'W'.repeat(48)]
  expect(gridSegments('2026-11', grid, Date.parse('2026-11-02T06:00:00Z'))).toEqual([
    { startUtc: '2026-11-01T00:00:00Z', endUtc: '2026-11-01T10:00:00Z', classification: 'REST', workCategory: null },
    { startUtc: '2026-11-01T12:00:00Z', endUtc: '2026-11-02T06:00:00Z', classification: 'WORK', workCategory: null }])
  expect(monthDays('2026-02')).toBe(28); expect(monthDays('2028-02')).toBe(29)
  expect(new Date(monthEndMs('2026-12', Date.parse('2026-12-05T10:47:00Z'))).toISOString()).toBe('2026-12-05T10:30:00.000Z')
  expect(new Date(monthEndMs('2026-11', Date.parse('2026-12-05T10:47:00Z'))).toISOString()).toBe('2026-12-01T00:00:00.000Z')
})

it('refuses a month that judges days without an approved rule or belongs to another person', async () => {
  body = monthView({ ruleState: 'REVIEW' }); await expect(restRecordApi.month(vessel, assignment, '2026-11', signal())).rejects.toMatchObject({ status: 502 })
  body = monthView({ ruleState: 'REVIEW', days: [day(1, { state: 'UNKNOWN', reason: 'RULE_NOT_APPROVED' })] }); await expect(restRecordApi.month(vessel, assignment, '2026-11', signal())).resolves.toBeTruthy()
  body = monthView({ member: { ...member, assignmentId: ledgerId } }); await expect(restRecordApi.month(vessel, assignment, '2026-11', signal())).rejects.toMatchObject({ status: 502 })
  body = monthView({ grid: ['X'.repeat(48)] }); await expect(restRecordApi.month(vessel, assignment, '2026-11', signal())).rejects.toMatchObject({ status: 502 })
  body = violations({ ruleState: 'REVIEW' }); await expect(restRecordApi.violations(vessel, '2026-11', signal())).rejects.toMatchObject({ status: 502 })
})

it('saves the painted month as segments of the draft with its version', async () => {
  const run = vi.fn(async () => undefined)
  body = monthView()
  render(<RestMonthRecord ctx={ctx(run)} people={[member] as never}/>)
  fireEvent.click(await screen.findByRole('radio', { name: /Work/ }))
  fireEvent.pointerDown(screen.getByRole('button', { name: '1 00:00 Rest' }))
  fireEvent.click(screen.getByRole('button', { name: 'Save month as draft' }))
  expect(run).toHaveBeenCalledTimes(1)
  const command = (run.mock.calls[0] as unknown[])[0] as { path: string; body: { expectedVersion: number; coverageEnd: string; segments: { startUtc: string; classification: string }[] } }
  expect(JSON.stringify(command)).toContain('work-rest/ledgers')
  const sent = JSON.parse(JSON.stringify(command)) as Record<string, unknown>, payload = (sent.body ?? sent) as { expectedVersion: number; coverageEnd: string; segments: { startUtc: string; endUtc: string; classification: string }[] }
  expect(payload.expectedVersion).toBe(9)
  expect(payload.coverageEnd).toBe('2026-12-01T00:00:00Z')
  expect(payload.segments[0]).toMatchObject({ startUtc: '2026-11-01T00:00:00Z', endUtc: '2026-11-01T00:30:00Z', classification: 'WORK' })
  expect(screen.getAllByText('Within the rule').length).toBeGreaterThan(0)
}, 20000)

it('offers no grid save for a record with times off the half hour or mixed cells, so nothing is lost', async () => {
  body = monthView({ aligned: false })
  const first = render(<RestMonthRecord ctx={ctx()} people={[member] as never}/>)
  expect(await screen.findByText(/Saving from the grid would lose them/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Save month as draft' })).toBeNull()
  first.unmount()
  body = monthView({ grid: [six.slice(0, 47) + 'M', ...Array.from({ length: 29 }, () => six)] })
  render(<RestMonthRecord ctx={ctx()} people={[member] as never}/>)
  expect(await screen.findByText(/Saving from the grid would lose them/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Save month as draft' })).toBeNull()
}, 20000)

it('keeps a verified record read-only, shows earlier signatures as earlier and offers the master signature only when allowed', async () => {
  const user = userEvent.setup(), run = vi.fn(async () => undefined)
  body = monthView({ ledger: ledger('VERIFIED'), canSignAsMaster: true, signatures: [
    { id: exId, role: 'SEAFARER', contentRevision: 3, current: true, signerName: 'FICTIONAL Seafarer', signerIsYou: false, signedAt: '2026-12-01T09:00:00Z', authorityId: null, appointmentCurrent: null, ...noDelegation },
    { id: ledgerId, role: 'MASTER', contentRevision: 1, current: false, signerName: null, signerIsYou: false, signedAt: '2026-11-20T09:00:00Z', authorityId: '7a1d2c3e-0000-4000-8000-00000000a001', appointmentCurrent: false, ...noDelegation }] })
  render(<RestMonthRecord ctx={ctx(run)} people={[member] as never}/>)
  expect(await screen.findByText(/This record is submitted or verified/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Save month as draft' })).toBeNull()
  expect(screen.getByText('Not signed for the current revision')).toBeTruthy()
  // NP-04: the master signs only under a current Master appointment; an earlier master signature names its appointment, which has ended since.
  expect(screen.getByTestId('master-appointment-note').textContent).toContain('current Master appointment')
  const appointment = screen.getByTestId('signature-appointment')
  expect(appointment.getAttribute('data-current')).toBe('false')
  expect(appointment.textContent).toContain('7a1d2c3e')
  expect(appointment.textContent).toContain('the appointment is no longer current')
  expect(screen.queryByRole('button', { name: 'Sign as seafarer' })).toBeNull()
  expect(screen.getByRole('link', { name: 'Download PDF' }).getAttribute('href')).toBe(`/api/v1/vessels/${vessel}/crew/work-rest/ledgers/${ledgerId}/export?format=pdf`)
  await user.click(screen.getByRole('button', { name: 'Sign as master' }))
  expect(JSON.stringify(run.mock.calls[0])).toContain('"role":"MASTER"')
  expect(JSON.stringify(run.mock.calls[0])).toContain(`ledgers/${ledgerId}/signatures`)
})

it('shows unknown days apart from breaches, keeps the decision for a second person and never hides a covered breach', async () => {
  const user = userEvent.setup(), run = vi.fn(async () => undefined)
  body = violations()
  const first = render(<RestViolationList ctx={ctx(run)} people={[member] as never}/>)
  expect(await screen.findByText('Breach list')).toBeTruthy()
  expect(screen.getByText('Days that could not be judged')).toBeTruthy()
  const approve = screen.getByRole('button', { name: 'Approve' }) as HTMLButtonElement
  expect(approve.disabled).toBe(true)
  await user.click(screen.getByLabelText('I have checked this record.'))
  await user.click(approve)
  expect(JSON.stringify(run.mock.calls[0])).toContain('"decision":"APPROVE"')
  expect(JSON.stringify(run.mock.calls[0])).toContain('"expectedVersion":4')
  first.unmount()
  body = violations({ rows: [{ member, day: '2026-11-10', state: 'EXCEPTED_A2_3_14', reason: 'REST_24H_BELOW_MINIMUM', excepted: true, exceptionId: exId }], exceptions: [exception({ requestedByYou: true })] })
  render(<RestViolationList ctx={ctx(run)} people={[member] as never}/>)
  expect(await screen.findByText('Breach (covered by an approved exception)')).toBeTruthy()
  expect(screen.getByText('The person who requested the exception and the seafarer concerned cannot decide it.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
})

// REST-BACKEND-20261224 (MLC A2.3.12): a person authorized by the master signs on behalf of the master; the master grants and revokes.
it('lets a person authorized by the master sign on behalf of the master and shows the position and an ended authorization on the signature', async () => {
  const user = userEvent.setup(), run = vi.fn(async () => undefined)
  body = monthView({ ledger: ledger('VERIFIED'), canSignAsMaster: true, signAsDelegate: true, signatures: [
    { id: ledgerId, role: 'MASTER', contentRevision: 1, current: false, signerName: 'FICTIONAL Chief Officer', signerIsYou: true, signedAt: '2026-11-20T09:00:00Z',
      authorityId: '7a1d2c3e-0000-4000-8000-00000000a001', appointmentCurrent: true, delegationId: authId, onBehalfPosition: 'DEMO-CO', authorizationCurrent: false }] })
  authBody = { vesselId: vessel, items: [authorization({ grantedByYou: false, forYou: true, canRevoke: false, state: 'REVOKED', revokedAt: '2026-12-02T00:00:00Z' })], canAuthorize: false, maximumDays: 184, qualifications: [] }
  render(<RestMonthRecord ctx={ctx(run)} people={[member] as never}/>)
  const onBehalf = await screen.findByTestId('signature-on-behalf')
  expect(onBehalf.textContent).toContain('on behalf of the master: DEMO-CO')
  expect(onBehalf.textContent).toContain('the authorization is no longer current; the signature stays valid')
  expect(screen.queryByRole('button', { name: 'Sign as master' })).toBeNull()
  await user.click(screen.getByRole('button', { name: 'Sign on behalf of the master' }))
  expect(JSON.stringify(run.mock.calls[0])).toContain('"role":"MASTER"')
  // The delegate sees the own authorization but cannot grant or revoke.
  expect(await screen.findByText('Authorizations to sign on behalf of the master')).toBeTruthy()
  expect(screen.queryByTestId('grant-authorization')).toBeNull()
  expect(screen.queryByRole('button', { name: 'Revoke authorization' })).toBeNull()
}, 20000)

it('lets the appointed master grant an authorization with a reason and an end, and revoke it with the current version', async () => {
  const user = userEvent.setup(), run = vi.fn(async () => undefined)
  body = monthView({ ledger: ledger('VERIFIED'), canAuthorize: true })
  authBody = { vesselId: vessel, items: [authorization()], canAuthorize: true, maximumDays: 184, qualifications: [] }
  render(<RestMonthRecord ctx={ctx(run)} people={[member] as never}/>)
  await user.click(await screen.findByTestId('grant-authorization'))
  await user.click(screen.getByRole('button', { name: 'Grant authorization' }))
  expect(screen.getByRole('alert')).toBeTruthy(); expect(run).not.toHaveBeenCalled()
  await user.selectOptions(screen.getByLabelText('Authorized person *'), assignment)
  fireEvent.change(screen.getByLabelText(/\*/, { selector: '#rest-auth-to' }), { target: { value: '2026-12-15T12:00' } })
  await user.type(screen.getByLabelText(/\*/, { selector: '#rest-auth-reason' }), 'FICTIONAL master ashore')
  await user.click(screen.getByRole('button', { name: 'Grant authorization' }))
  const grant = JSON.stringify(run.mock.calls[0])
  expect(grant).toContain('work-rest/authorizations'); expect(grant).toContain(`"delegateAssignmentId":"${assignment}"`); expect(grant).toContain('"validTo":"2026-12-15T12:00:00Z"')
  const revoke = screen.getByRole('button', { name: 'Revoke authorization' }) as HTMLButtonElement
  expect(revoke.disabled).toBe(true)
  await user.type(screen.getByLabelText(/\*/, { selector: `#rest-auth-revoke-${authId}` }), 'FICTIONAL master back')
  await user.click(revoke)
  expect(JSON.stringify(run.mock.calls[1])).toContain(`authorizations/${authId}/revoke`); expect(JSON.stringify(run.mock.calls[1])).toContain('"expectedVersion":5')
}, 20000)
