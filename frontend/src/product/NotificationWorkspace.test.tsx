import { formatDay } from '../lib/datetime'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { NotificationInbox } from './NotificationWorkspace'
import * as service from './notification-inbox-api'
import { ApiError } from './api'
import { notificationInbox, notificationPreference, noticeVessel, noticeId } from './notification.test-fixture'
import type { Session } from './directory-contract'
import { formatInstant } from '../lib/datetime'

vi.mock('./notification-inbox-api', async original => ({ ...await original<typeof import('./notification-inbox-api')>(), loadInbox: vi.fn(), loadPreference: vi.fn(), sendNoticeCommand: vi.fn() }))
const session: Session = { authenticated: true, canRead: true, tenantId: noticeVessel, actorId: noticeId, tenantName: 'FICTIONAL tenant', csrfToken: 'synthetic-only', setupRequired: false, canCreate: false, canReadCompanies: false, canSearch: false }
const props = () => ({ vessel: noticeVessel, session, authorized: true, epoch: 0, language: 'en' as const, onDirty: vi.fn(), onSaving: vi.fn(), onNavigate: vi.fn() })
beforeEach(() => { vi.mocked(service.loadInbox).mockResolvedValue(notificationInbox()); vi.mocked(service.loadPreference).mockResolvedValue(notificationPreference()); vi.mocked(service.sendNoticeCommand).mockResolvedValue({ id: noticeId, revision: 2, version: 8, state: 'Acknowledged' }) })
afterEach(() => vi.resetAllMocks())

it('shows scoped severity/source/due state and mandatory routing even when advisory notifications are muted', async () => {
  vi.mocked(service.loadPreference).mockResolvedValue({ ...notificationPreference(), mutedAdvisory: true })
  render(<NotificationInbox {...props()} />)
  // UAT5: the notices are a grid; the first notice is open in the side panel with its rule and actions.
  const detail = within(await screen.findByTestId('notification-detail'))
  expect(detail.getByText('Critical')).toBeVisible()
  expect(screen.getByRole('heading', { name: 'Maintenance due' })).toBeVisible()
  expect(screen.getByText('Mandatory route · cannot be muted')).toBeVisible()
  expect(screen.getByRole('checkbox')).toBeChecked()
  expect(detail.getByText(formatDay('2026-11-05'))).toBeVisible()
  expect(screen.getByText(/in-app delivery only/)).toBeVisible()
  expect(screen.queryByRole('button', { name: /mute critical/i })).not.toBeInTheDocument()
})
it('lists notices in a grid, filters them by state and closes the side panel on request', async () => {
  const first = notificationInbox().items[0]
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [first, { ...first, id: '99999999-9999-4999-8999-999999999999', ruleKey: 'FICTIONAL_SECOND', state: 'Acknowledged' }] })
  render(<NotificationInbox {...props()} />)
  const grid = await screen.findByRole('table'); expect(within(grid).getAllByRole('row')).toHaveLength(3)
  fireEvent.click(screen.getByRole('button', { name: /^Acknowledged/ })); expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(2)
  fireEvent.keyDown(screen.getByTestId('notification-detail'), { key: 'Escape' }); expect(screen.queryByTestId('notification-detail')).toBeNull()
})
it('FINAL-CLEANUP-20261223 names a tenant-rule escalation and shows an unavailable rule target instead of hiding it', async () => {
  const first = notificationInbox().items[0], rule = '10000000-0000-4000-8000-000000000009'
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [{ ...first, state: 'Escalated', escalationRuleId: rule, escalationTarget: 'PERSON', escalationIssue: null }] })
  const view = render(<NotificationInbox {...props()} />)
  expect(within(await screen.findByTestId('notification-detail')).getByTestId('notification-escalation-rule')).toHaveTextContent('escalated to the person named in a company escalation rule')
  view.unmount()
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [{ ...first, state: 'Open', escalationRuleId: rule, escalationTarget: null, escalationIssue: 'TargetUnavailable' }] })
  render(<NotificationInbox {...props()} />)
  expect(await screen.findByTestId('notification-escalation-issue')).toHaveTextContent('target is no longer available')
  expect(within(screen.getByRole('table')).getByText('Escalation target unavailable')).toBeVisible()
})
it('FINAL-CLEANUP-20261223 rejects an escalation issue or target without the rule that caused it', () => {
  const first = notificationInbox().items[0]
  expect(() => service.decodeInbox({ ...notificationInbox(), items: [{ ...first, escalationIssue: 'TargetUnavailable' }] }, noticeVessel, 0)).toThrow()
  expect(() => service.decodeInbox({ ...notificationInbox(), items: [{ ...first, escalationTarget: 'ROLE' }] }, noticeVessel, 0)).toThrow()
  expect(() => service.decodeInbox({ ...notificationInbox(), items: [{ ...first, escalationTarget: 'TEAM', escalationRuleId: noticeId }] }, noticeVessel, 0)).toThrow()
  expect(service.decodeInbox(notificationInbox(), noticeVessel, 0).items[0].escalationIssue).toBeNull()
})
it('does not infer acknowledgement or preference write authority from read access', async () => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), canAcknowledge: false, canWritePreference: false })
  render(<NotificationInbox {...props()} />); await screen.findByTestId('notification-detail')
  expect(screen.queryByRole('button', { name: 'Acknowledge' })).not.toBeInTheDocument()
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
  expect(service.loadPreference).not.toHaveBeenCalled(); expect(service.sendNoticeCommand).not.toHaveBeenCalled()
})
it.each(['Acknowledged', 'SourceChanged', 'SourceUnavailable'] as const)('keeps %s notices read-only despite an acknowledgement capability', async state => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [{ ...notificationInbox().items[0], state }] })
  render(<NotificationInbox {...props()} />)
  expect(await screen.findByRole('button', { name: 'Acknowledge' })).toBeDisabled()
  expect(service.sendNoticeCommand).not.toHaveBeenCalled()
})
it('retains the exact acknowledgement key/body through an uncertain outcome, translation and explicit retry', async () => {
  vi.mocked(service.sendNoticeCommand).mockRejectedValueOnce(new ApiError(503))
  const p = props(), user = userEvent.setup(), view = render(<NotificationInbox {...p} />)
  await user.click(await screen.findByRole('button', { name: 'Acknowledge' }))
  await screen.findByRole('button', { name: 'Retry exact notification command' })
  expect(service.sendNoticeCommand).toHaveBeenCalledTimes(1)
  const original = vi.mocked(service.sendNoticeCommand).mock.calls[0][1]
  expect(JSON.parse(original.body)).toEqual({ expectedVersion: 7 })
  expect(p.onSaving).toHaveBeenLastCalledWith(true)
  view.rerender(<NotificationInbox {...p} language="tr" />)
  await user.click(screen.getByRole('button', { name: 'Aynı bildirim komutunu yinele' }))
  await waitFor(() => expect(service.sendNoticeCommand).toHaveBeenCalledTimes(2))
  expect(vi.mocked(service.sendNoticeCommand).mock.calls[1][1]).toEqual(original)
})
it('withdraws notices and preserves an unsaved preference through temporary authorization loss', async () => {
  const p = props(), user = userEvent.setup(), view = render(<NotificationInbox {...p} />)
  await user.click(await screen.findByRole('checkbox'))
  expect(p.onDirty).toHaveBeenLastCalledWith(true)
  view.rerender(<NotificationInbox {...p} authorized={false} epoch={1} />)
  expect(screen.queryByText('Critical')).not.toBeInTheDocument()
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
  expect(service.sendNoticeCommand).not.toHaveBeenCalled()
  view.rerender(<NotificationInbox {...p} authorized epoch={2} />)
  expect(await screen.findByRole('checkbox')).toBeChecked()
  expect(service.sendNoticeCommand).not.toHaveBeenCalled()
})
it('keeps unavailable policy explicit rather than describing an empty page as healthy', async () => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [], policyState: 'Unavailable' })
  render(<NotificationInbox {...props()} />)
  expect(await screen.findByText(/Notification policy unavailable/)).toHaveTextContent('does not mean all clear')
  expect(screen.getByText('No returned notifications on this page.')).toBeVisible()
  // UAT2 T38: the page names what is missing and where returns and approvals show instead.
  expect(screen.getByText(/What is missing: an approved notification rule for this vessel/)).toHaveTextContent('approval queue')
})

// PO navigation test 06.12 finding 1: no full browser load when leaving the notifications page.
it('leaves the notifications page in place, never through a full browser load', async () => {
  const { readFileSync } = await import('node:fs')
  const source = readFileSync(`${process.cwd()}/src/product/NotificationWorkspace.tsx`, 'utf8') // vitest runs from frontend/
  expect(source).not.toMatch(/location\.(assign|replace|reload)\(|location\.href\s*=/)
  expect(source).toMatch(/navigateTo\(href\)/)
})

it('shows unavailable source as unresolved recorded history without acknowledgement or a fabricated clear', async () => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), items: [{ ...notificationInbox().items[0], state: 'SourceUnavailable' }] })
  render(<NotificationInbox {...props()} />)
  expect(within(await screen.findByTestId('notification-detail')).getAllByText('Source unavailable')[0]).toBeVisible()
  expect(screen.getByText(/does not clear or rearm/)).toBeVisible()
  expect(screen.queryByText('Source changed')).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Acknowledge' })).toBeDisabled()
  expect(service.sendNoticeCommand).not.toHaveBeenCalled()
})

it('DEV-036 saves complete quiet hours with the exact expected version and blocks partial settings before sending', async () => {
  vi.mocked(service.loadPreference).mockResolvedValue({ ...notificationPreference(), revision: 1, version: 5 })
  vi.mocked(service.sendNoticeCommand).mockResolvedValue({ ...notificationPreference(), quietStart: '22:00', quietEnd: '07:00', zoneId: 'Europe/Istanbul', revision: 2, version: 6 })
  const user = userEvent.setup(); render(<NotificationInbox {...props()} />)
  fireEvent.change(await screen.findByLabelText('Quiet hours start'), { target: { value: '22:00' } })
  expect(screen.getByRole('alert')).toHaveTextContent('start must differ from the end')
  expect(screen.getByRole('button', { name: 'Save advisory preference' })).toBeDisabled()
  fireEvent.change(screen.getByLabelText('Quiet hours end'), { target: { value: '07:00' } })
  await user.type(screen.getByLabelText('Time zone (IANA, e.g. Europe/Istanbul)'), 'Europe/Istanbul')
  expect(screen.queryByText(/start must differ from the end/)).not.toBeInTheDocument()
  expect(screen.getByText(/Mandatory and critical notices are always shown immediately/)).toBeVisible()
  await user.click(screen.getByRole('button', { name: 'Save advisory preference' }))
  await waitFor(() => expect(service.sendNoticeCommand).toHaveBeenCalledTimes(1))
  const command = vi.mocked(service.sendNoticeCommand).mock.calls[0][1]
  expect(command.kind).toBe('preference')
  expect(JSON.parse(command.body)).toEqual({ expectedVersion: 5, mutedAdvisory: false, quietStart: '22:00', quietEnd: '07:00', zoneId: 'Europe/Istanbul' })
})
it('DEV-036 clears quiet hours as an explicit all-null setting', async () => {
  vi.mocked(service.loadPreference).mockResolvedValue({ ...notificationPreference(), quietStart: '22:00', quietEnd: '07:00', zoneId: 'Europe/Istanbul', revision: 1, version: 5 })
  const user = userEvent.setup(); render(<NotificationInbox {...props()} />)
  await user.click(await screen.findByRole('button', { name: 'Clear quiet hours' }))
  await user.click(screen.getByRole('button', { name: 'Save advisory preference' }))
  await waitFor(() => expect(service.sendNoticeCommand).toHaveBeenCalledTimes(1))
  expect(JSON.parse(vi.mocked(service.sendNoticeCommand).mock.calls[0][1].body)).toEqual({ expectedVersion: 5, mutedAdvisory: false, quietStart: null, quietEnd: null, zoneId: null })
})
it('DEV-036 shows the server quiet window while the mandatory notice stays visible and actionable', async () => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), quietHoursState: 'Active', quietUntil: '2026-11-20T04:00:00Z' })
  render(<NotificationInbox {...props()} />)
  expect(await screen.findByText(/Optional notices raised during this period are deferred until/)).toHaveTextContent(formatInstant('2026-11-20T04:00:00Z'))
  expect(within(screen.getByTestId('notification-detail')).getByText('Critical')).toBeVisible()
  expect(screen.getByRole('button', { name: 'Acknowledge' })).toBeEnabled()
})
it('DEV-036 states that unapplied quiet hours show every notice rather than hiding any', async () => {
  vi.mocked(service.loadInbox).mockResolvedValue({ ...notificationInbox(), quietHoursState: 'Unavailable', quietUntil: null })
  render(<NotificationInbox {...props()} />)
  expect(await screen.findByText(/could not be applied, so all notices are shown/)).toBeVisible()
})
