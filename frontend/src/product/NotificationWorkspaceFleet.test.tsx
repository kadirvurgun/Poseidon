import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import * as api from './api'
import { NotificationWorkspace } from './NotificationWorkspace'
import * as service from './notification-inbox-api'
import { notificationInbox, notificationPreference, noticeVessel, noticeId } from './notification.test-fixture'
import { changeAppLanguage } from '../i18n'

// QA-009 (UAT 30.12.2026): Bildirim yükseltme kuralları opened with no vessel (none in the address, none in the top bar) shows the fleet
// summary of the readable vessels instead of a vessel choice; no notice is read without a vessel, so each state stays unknown, and a row
// opens the notices of that vessel. Synthetic FICTIONAL values only; the server still authorizes every read.
vi.mock('./EnterpriseChrome', () => ({ EnterpriseChrome: () => <nav aria-label="chrome"/> }))
vi.mock('./NotificationEscalationRules', () => ({ NotificationEscalationRules: () => null }))
vi.mock('./api', async original => ({ ...await original<typeof import('./api')>(), session: vi.fn(), vessels: vi.fn() }))
vi.mock('./notification-inbox-api', async original => ({ ...await original<typeof import('./notification-inbox-api')>(), loadInbox: vi.fn(), loadPreference: vi.fn() }))
const tenant = '10000000-0000-4000-8000-000000000009'

beforeEach(async () => {
  await changeAppLanguage('en', false)
  history.replaceState(null, '', '/app/notification-escalation')
  vi.mocked(api.session).mockResolvedValue({ authenticated: true, canRead: true, actorId: noticeId, tenantId: tenant, tenantName: 'FICTIONAL tenant', csrfToken: 'synthetic-only', setupRequired: false, canCreate: false, canReadCompanies: false, canSearch: false })
  vi.mocked(api.vessels).mockResolvedValue({ items: [{ id: noticeVessel, companyId: tenant, code: 'FIC-N1', name: 'FICTIONAL ship', kind: 'Ship', status: 'Active', version: 1, canEdit: false }], offset: 0, limit: 25, hasMore: false })
  vi.mocked(service.loadInbox).mockResolvedValue(notificationInbox()); vi.mocked(service.loadPreference).mockResolvedValue(notificationPreference())
})
afterEach(() => { vi.resetAllMocks(); history.replaceState(null, '', '/') })

it('QA-009 opens without a vessel on the fleet summary and a row opens the notices of that vessel', async () => {
  render(<NotificationWorkspace/>)
  const summary = await screen.findByTestId('fleet-summary')
  const row = await within(summary).findByRole('row', { name: 'FIC-N1 · FICTIONAL ship' })
  expect(row.querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
  expect(document.querySelector('main select option[value=""]')).toBeNull(); expect(service.loadInbox).not.toHaveBeenCalled()
  fireEvent.doubleClick(within(row).getAllByRole('cell')[0])
  await waitFor(() => expect(window.location.search).toBe(`?vessel=${noticeVessel}`))
  await waitFor(() => expect(service.loadInbox).toHaveBeenCalled())
  expect(screen.queryByTestId('fleet-summary')).toBeNull()
})
