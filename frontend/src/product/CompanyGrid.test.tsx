import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { CompanyGrid, decodeEntity, decodeStatuses } from './CompanyGrid'

// UAT5-SCREENS-20261207: companies grid + side panel. Synthetic companies only; status changes go to the 52.01 legal-entity API.
const one = { id: '10000000-0000-4000-8000-000000000001', code: 'FIC-A', name: 'Synthetic Alpha Shipping', version: 4, canEdit: true }
const two = { id: '10000000-0000-4000-8000-000000000002', code: 'FIC-B', name: 'Synthetic Beta Towage', version: 2, canEdit: true }
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const entity = (patch: Record<string, unknown> = {}) => ({ id: one.id, code: one.code, name: one.name, status: 'Active', version: 4, canEdit: true, missingForActivation: [], ...patch })
let entityReply: () => Response = () => json(entity())
let listReply: () => Response = () => json({ items: [{ id: one.id, status: 'Active' }, { id: two.id, status: 'Draft' }], truncated: false })
const posts: { url: string; init: RequestInit }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false); posts.length = 0
  entityReply = () => json(entity()); listReply = () => json({ items: [{ id: one.id, status: 'Active' }, { id: two.id, status: 'Draft' }], truncated: false })
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { posts.push({ url, init }); return json({ id: one.id }) }
    if (url.endsWith('hr/legal-entities')) return listReply()
    if (url.endsWith(`hr/legal-entities/${one.id}`)) return entityReply()
    return json({}, 404)
  }))
})
afterEach(() => vi.unstubAllGlobals())

function grid(patch: Partial<Parameters<typeof CompanyGrid>[0]> = {}) {
  const props: Parameters<typeof CompanyGrid>[0] = { language: 'tr', csrf: 'synthetic-only', records: { state: 'ok', data: { items: [one, two], offset: 0, limit: 25, hasMore: false } },
    detail: null, selected: null, searchInput: '', onSearchInput: vi.fn(), offset: 0, onPage: vi.fn(), onSelect: vi.fn(), onClose: vi.fn(), onEdit: vi.fn(), editor: null,
    creating: false, saving: false, onRetry: vi.fn(), onChanged: vi.fn(), failure: () => <p role="alert">failed</p>, emptyText: 'Kayıt bulunamadı.', ...patch }
  return { props, ...render(<CompanyGrid {...props}/>) }
}

describe('CompanyGrid', () => {
  it('decodes only the closed status contract', () => {
    expect(decodeStatuses({ items: [{ id: one.id, status: 'Inactive' }] })?.get(one.id)).toBe('Inactive')
    expect(decodeStatuses({ items: [{ id: one.id, status: 'Closed' }] })).toBeNull()
    expect(decodeStatuses({ items: [{ id: one.id, code: 'FIC-A', name: 'x', version: 1, canEdit: false }] })).toBeNull() // a directory page is not a status list
    expect(decodeEntity(entity({ status: 'Unknown' }))).toBeNull()
  })

  it('lists companies with their legal-entity status, status chips and a row that opens the panel', async () => {
    const user = userEvent.setup(); const { props } = grid()
    const table = await screen.findByRole('table')
    await waitFor(() => expect(within(table).getByText('Aktif')).toBeTruthy())
    expect(within(table).getByText('Taslak')).toBeTruthy()
    await user.click(screen.getByRole('button', { name: /Taslak/ }))
    expect(screen.queryByRole('button', { name: one.name })).toBeNull()
    await user.click(screen.getByRole('button', { name: two.name }))
    expect(props.onSelect).toHaveBeenCalledWith(two.id)
  })

  it('never shows a status the caller may not read as active and offers no status change', async () => {
    listReply = () => json({ code: 'permission_denied' }, 403); entityReply = () => json({ code: 'permission_denied' }, 403)
    grid({ selected: one.id, detail: { state: 'ok', data: one } })
    const panel = await screen.findByTestId('company-panel')
    await waitFor(() => expect(panel.querySelector('[data-state=status-hidden]')).not.toBeNull())
    expect(screen.queryByText('Aktif')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Pasife al' })).toBeNull()
    expect(within(panel).getByRole('button', { name: 'Düzenle' })).toBeTruthy()
  })

  it('deactivates instead of deleting: reason required, explicit confirmation, version and idempotency key sent', async () => {
    const user = userEvent.setup(); const { props } = grid({ selected: one.id, detail: { state: 'ok', data: one } })
    const panel = await screen.findByTestId('company-panel')
    expect(within(panel).getByText(/silinmez/)).toBeTruthy()
    await user.click(await within(panel).findByRole('button', { name: 'Pasife al' }))
    const dialog = within(panel).getByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Pasife al' }))
    expect(await within(panel).findByText(/Gerekçe girin./)).toBeTruthy()
    expect(posts).toHaveLength(0)
    await user.type(within(panel).getByLabelText(/Gerekçe/), 'FICTIONAL company ceased operations')
    await user.click(within(panel).getByRole('button', { name: 'Pasife al' }))
    await user.click(within(within(panel).getByRole('alertdialog')).getByRole('button', { name: 'Pasife al' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].url).toBe(`/api/v1/hr/legal-entities/${one.id}/status`)
    expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 4, targetState: 'Inactive', reason: 'FICTIONAL company ceased operations' })
    expect((posts[0].init.headers as Record<string, string>)['Idempotency-Key']).toBeTruthy()
    await waitFor(() => expect(props.onChanged).toHaveBeenCalled())
  })

  it('shows a version conflict with a reload action', async () => {
    const user = userEvent.setup()
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => init?.method === 'POST' ? json({ code: 'version_conflict' }, 409)
      : url.endsWith('hr/legal-entities') ? listReply() : entityReply()))
    const { props } = grid({ selected: one.id, detail: { state: 'ok', data: one } })
    const panel = await screen.findByTestId('company-panel')
    await user.type(await within(panel).findByLabelText(/Gerekçe/), 'FICTIONAL reason')
    await user.click(within(panel).getByRole('button', { name: 'Pasife al' }))
    await user.click(within(within(panel).getByRole('alertdialog')).getByRole('button', { name: 'Pasife al' }))
    await waitFor(() => expect(panel.querySelector('[data-outcome=conflict]')).not.toBeNull())
    await user.click(within(panel).getByRole('button', { name: 'Güncel hâli yükle' }))
    expect(props.onRetry).toHaveBeenCalled()
  })
})
