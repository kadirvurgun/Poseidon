import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PlatformAdminWorkspace } from './PlatformAdminWorkspace'
import { validTenantCode } from './platform-api'
import { changeAppLanguage } from '../i18n'

// IDENTITY-LOCAL-01 WP-E platform page (IDN-11). Mocked API, synthetic tenants.
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let calls: { url: string; init?: RequestInit }[] = []
let settings: Record<string, unknown>, tenants: Record<string, unknown>[], putReply: () => Response, settingsStatus = 200

beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  calls = []; settingsStatus = 200
  settings = { tenancyMode: 'MultiTenant', defaultTenantId: 't1', version: 2 }
  tenants = [{ id: 't1', code: 'fleet-a', name: 'FICTIONAL Fleet A', status: 'Active', version: 1 }, { id: 't2', code: 'fleet-b', name: 'FICTIONAL Fleet B', status: 'Active', version: 1 }]
  putReply = () => json({ ...settings })
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    calls.push({ url, init })
    const method = init?.method ?? 'GET', path = url.replace(/^\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: 'a', tenantId: 't1', csrfToken: 'synthetic-csrf' })
    if (path === 'workspace') return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (path === 'platform/settings' && method === 'GET') return settingsStatus === 200 ? json(settings) : json({ code: 'forbidden' }, settingsStatus)
    if (path === 'platform/settings' && method === 'PUT') return putReply()
    if (path === 'platform/tenants' && method === 'GET') return json(tenants)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/platform-admin')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('validates organisation codes as the sign-in address uses them', () => {
  expect(validTenantCode('fleet-a')).toBe(true)
  expect(validTenantCode('Fleet A')).toBe(false)
  expect(validTenantCode('-x')).toBe(false)
})

it('explains both modes and blocks on-prem while more than one tenant is active', async () => {
  const user = userEvent.setup()
  render(<PlatformAdminWorkspace/>)
  const single = await screen.findByRole('radio', { name: /Single tenant \(on-premises\)/ })
  expect(screen.getByText(/The sign-in page asks for the organisation code/)).toBeTruthy()
  expect(screen.getByText(/The sign-in page shows no organisation field/)).toBeTruthy()
  await user.click(single)
  expect(screen.getByText('Switching to single-tenant mode needs exactly one active tenant.')).toBeTruthy()
  expect((screen.getByRole('button', { name: 'Review change' }) as HTMLButtonElement).disabled).toBe(true)
  expect(calls.some(c => c.init?.method === 'PUT')).toBe(false)
})

it('asks for confirmation, then saves with an idempotency key and shows a server refusal', async () => {
  const user = userEvent.setup()
  tenants = [tenants[0]]
  putReply = () => json({ code: 'tenancy_multiple_tenants' }, 409)
  render(<PlatformAdminWorkspace/>)
  await user.click(await screen.findByRole('radio', { name: /Single tenant/ }))
  await user.click(screen.getByRole('button', { name: 'Review change' }))
  const confirm = screen.getByRole('alertdialog')
  // UXF-09: the confirmation row is the shared RecordFormActions, Cancel first and the save last.
  expect(within(confirm).getByRole('group').className).toContain('record-form-actions')
  expect(within(within(confirm).getByRole('group')).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Confirm and save'])
  expect(within(confirm).getByText(/all sign-ins go to the one tenant/)).toBeTruthy()
  await user.click(within(confirm).getByRole('button', { name: 'Confirm and save' }))
  await waitFor(() => expect(calls.some(c => c.init?.method === 'PUT')).toBe(true))
  const put = calls.find(c => c.init?.method === 'PUT')!
  expect(JSON.parse(String(put.init!.body))).toEqual({ tenancyMode: 'SingleTenant', defaultTenantId: 't1', expectedVersion: 2 })
  expect((put.init!.headers as Record<string, string>)['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  expect(await screen.findByText('Switching to single-tenant mode needs exactly one active tenant.')).toBeTruthy()
})

it('hides tenant creation in single-tenant mode', async () => {
  settings = { tenancyMode: 'SingleTenant', defaultTenantId: 't1', version: 5 }
  tenants = [tenants[0]]
  render(<PlatformAdminWorkspace/>)
  expect(await screen.findByText('No new tenant can be created in single-tenant mode. Switch to multi-tenant mode first.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Create tenant' })).toBeNull()
})

it('shows the forbidden state without a retry', async () => {
  settingsStatus = 403
  render(<PlatformAdminWorkspace/>)
  expect(await screen.findByText('This page needs platform administrator permission.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Retry' })).toBeNull()
})

it('lists the tenants in the standard grid: the record opens read-only and has no delete', async () => {
  const user = userEvent.setup()
  render(<PlatformAdminWorkspace/>)
  const line = within((await screen.findByRole('button', { name: 'FICTIONAL Fleet B' })).closest('tr')!)
  await user.click(line.getByRole('button', { name: /Actions for/ }))
  const commands = line.getAllByRole('listitem').map(i => i.querySelector('button')!.dataset.command)
  expect(commands.slice(0, 2)).toEqual(['view', 'edit'])
  expect(commands).not.toContain('delete')
  expect(screen.getByRole('button', { name: 'New' })).toBeEnabled()
  expect(screen.queryByRole('textbox', { name: /name/i })).toBeNull()
  // UXF-09: the rename form ends with the shared action row, Cancel first and Save last.
  await user.click(line.getByRole('button', { name: 'Edit' }))
  const save = await screen.findByRole('button', { name: 'Save' })
  expect(save.closest('[role="group"]')).toHaveClass('record-form-actions')
  expect(within(save.closest('[role="group"]') as HTMLElement).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
  // The mode choice stands in the shared column section.
  expect(document.querySelector('fieldset.form-section .form-grid')).not.toBeNull()
})
