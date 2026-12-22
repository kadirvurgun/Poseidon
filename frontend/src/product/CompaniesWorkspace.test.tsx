import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { CompaniesWorkspace } from './CompaniesWorkspace'
import { companyPath, decodeCompanyPage, nextStatuses } from './company-registry-api'

// MD-03: Tanımlamalar › Şirketler. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const activeId = '66666666-6666-4666-8666-666666666666', draftId = '77777777-7777-4777-8777-777777777777'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const row = (patch: Record<string, unknown> = {}) => ({ id: activeId, code: 'FIC-MAR', name: 'FICTIONAL Marine', legalName: 'FICTIONAL Marine Ltd', countryCode: 'TR', status: 'Active',
  effectiveFrom: '2026-01-01T00:00:00Z', effectiveTo: null, vesselCount: 2, version: 5, canEdit: true, canChangeStatus: true, ...patch })
const draft = row({ id: draftId, code: 'FIC-NEW', name: 'FICTIONAL New', legalName: null, countryCode: null, status: 'Draft', effectiveFrom: null, vesselCount: 0, version: 1 })
let calls: { url: string; method: string; body: unknown }[] = []
let statusAnswer: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []; statusAnswer = null
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const url = String(input), method = init?.method ?? 'GET'
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (method !== 'GET') {
      calls.push({ url, method, body: init?.body ? JSON.parse(String(init.body)) : null })
      if (url.includes('/status')) return statusAnswer ?? json({ id: activeId })
      return json({ id: url.endsWith('/companies') ? draftId : activeId, code: 'FIC-NEW', name: 'FICTIONAL New', version: 1, canEdit: true })
    }
    if (url.includes('/company-registry?')) return json({ items: [row(), draft], offset: 0, limit: 25, total: 2 })
    if (url.endsWith(`/company-registry/${activeId}`)) return json(row())
    if (url.endsWith(`/company-registry/${draftId}`)) return json(draft)
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

describe('company registry contract', () => {
  it('builds the server query and refuses an unknown status', () => {
    expect(companyPath({ ...defaultGridQuery, q: ' fic ', sort: 'vessels', dir: 'desc', filters: { status: 'Inactive' } })).toBe('company-registry?q=fic&status=Inactive&sort=vessels&dir=desc&offset=0&limit=25')
    expect(companyPath({ ...defaultGridQuery, filters: { status: 'Retired' } })).toContain('status=all')
    expect(() => decodeCompanyPage({ items: [row({ status: 'Retired' })], offset: 0, limit: 25, total: 1 })).toThrow()
  })
  it('allows only the legal entity transitions', () => {
    expect(nextStatuses('Draft')).toEqual(['Active'])
    expect(nextStatuses('Active')).toEqual(['Inactive'])
    expect(nextStatuses('Inactive')).toEqual(['Active'])
  })
})

describe('companies page', () => {
  it('opens on the grid with status and vessel count and never offers Delete', async () => {
    history.replaceState(null, '', '/app/companies')
    render(<CompaniesWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('FIC-MAR')).toBeInTheDocument()
    expect(within(grid).getByText('Taslak')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Sil' })).toBeNull()
    expect(document.querySelector('[data-state="no-delete"]')).not.toBeNull()
  })

  it('UXF-07: New opens the company form and creates a draft company, then opens it', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/companies')
    render(<CompaniesWorkspace/>)
    await screen.findByRole('table')
    await user.click(screen.getByRole('button', { name: 'Yeni' }))
    expect(await screen.findByRole('heading', { name: 'Yeni şirket' })).toBeInTheDocument()
    expect(screen.getByText(/Yeni şirket taslak olarak açılır/)).toBeInTheDocument()
    // UXF-09: the shared form frame and action row, Vazgeç first and Kaydet last.
    const bar = screen.getByRole('button', { name: 'Kaydet' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Kaydet'])
    expect(document.querySelector('[data-slot="record-form"]')).not.toBeNull()
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(calls).toHaveLength(0)
    await user.type(screen.getByLabelText('Kod'), 'FIC-NEW'); await user.type(screen.getByLabelText('Ad'), 'FICTIONAL New')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { code: 'FIC-NEW', name: 'FICTIONAL New' } })
    expect(calls[0].url).toMatch(/\/companies$/)
    await waitFor(() => expect(location.pathname).toBe(`/app/companies/${draftId}`))
  }, 20000)

  it('offers no New to a reader without the directory manager right', async () => {
    vi.mocked(fetch).mockImplementation(async (input: string | URL | Request) => {
      const url = String(input)
      if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false,
        actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
      if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (url.includes('/company-registry?')) return json({ items: [row({ canEdit: false, canChangeStatus: false })], offset: 0, limit: 25, total: 1 })
      return json({}, 404)
    })
    history.replaceState(null, '', '/app/companies')
    render(<CompaniesWorkspace/>)
    await screen.findByRole('table')
    expect(screen.queryByRole('button', { name: 'Yeni' })).toBeNull()
  })

  it('renaming keeps the version', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/companies/${activeId}/edit`)
    render(<CompaniesWorkspace/>)
    const name = await screen.findByLabelText('Ad')
    await user.clear(name); await user.type(name, 'FICTIONAL Marine Renamed')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { code: 'FIC-MAR', name: 'FICTIONAL Marine Renamed', expectedVersion: 5 } })
  })

  it('deactivates with a reason through the legal entity status command', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/companies/${activeId}`)
    render(<CompaniesWorkspace/>)
    await user.click(await screen.findByRole('button', { name: 'Pasife al' }))
    const submit = screen.getAllByRole('button', { name: 'Pasife al' }).at(-1)!
    expect(within(screen.getByRole('group', { name: 'Pasife al' })).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Pasife al'])
    await user.click(submit)
    expect(await screen.findByText('Gerekçe zorunludur.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.type(screen.getByLabelText('Gerekçe'), 'FICTIONAL company closed')
    await user.click(submit)
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toContain(`/hr/legal-entities/${activeId}/status`)
    expect(calls[0].body).toEqual({ expectedVersion: 5, targetState: 'Inactive', reason: 'FICTIONAL company closed' })
  })

  it('names the missing legal fields when activation is refused', async () => {
    const user = userEvent.setup()
    statusAnswer = json({ code: 'hr_reference_incomplete', errors: { legalName: ['required'], countryCode: ['required'] } }, 422)
    history.replaceState(null, '', `/app/companies/${draftId}`)
    render(<CompaniesWorkspace/>)
    await user.click(await screen.findByRole('button', { name: 'Aktifleştir' }))
    await user.type(screen.getByLabelText('Gerekçe'), 'FICTIONAL start')
    await user.click(screen.getAllByRole('button', { name: 'Aktifleştir' }).at(-1)!)
    const alert = await screen.findByText(/tüzel kişilik bilgileri eksik/)
    expect(alert.textContent).toContain('Ticari unvan')
    expect(alert.textContent).toContain('Ülke')
    expect(screen.getByRole('link', { name: 'Tüzel kişilik kartını aç' })).toHaveAttribute('href', `/app/people-workspace/organization/${draftId}`)
  })
})
