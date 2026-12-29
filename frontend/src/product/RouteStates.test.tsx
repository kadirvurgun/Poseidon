import { render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RouteNotFound, RouteVesselPicker } from './RouteStates'
import * as api from './api'
import { changeAppLanguage } from '../i18n'
import { AuditWorkspace } from './AuditWorkspace'
import { replaceTo } from './app-navigation'

vi.mock('./EnterpriseChrome', async original => ({ ...(await original<typeof import('./EnterpriseChrome')>()), EnterpriseChrome: () => null }))
vi.mock('./app-navigation', async original => ({ ...(await original<typeof import('./app-navigation')>()), replaceTo: vi.fn() }))
vi.mock('./api', async original => ({ ...(await original<typeof import('./api')>()), session: vi.fn(), vessels: vi.fn() }))

const vessel = 'd1a00000-0000-4000-8000-000000000001'
const other = 'd1a00000-0000-4000-8000-000000000002'
const row = (id: string, code: string, name: string) => ({ id, companyId: 'd1a00000-0000-4000-8000-0000000000c1', code, name, kind: 'Ship', status: 'Active', version: 1, canEdit: false })
const session = (canRead = true) => ({ authenticated: true, canRead, tenantId: 'd1a00000-0000-4000-8000-0000000000f1', actorId: 'd1a00000-0000-4000-8000-0000000000f2', csrfToken: 'c' }) as unknown as api.Session

describe('PO-UAT route states', () => {
  beforeEach(async () => { await changeAppLanguage('tr', false) })
  afterEach(() => vi.clearAllMocks())

  it('U-09 says "Sayfa bulunamadı" with a localized tab title, never "no access"', async () => {
    vi.mocked(api.session).mockResolvedValue(session())
    render(<RouteNotFound />)
    expect(screen.getByRole('heading', { name: 'Sayfa bulunamadı' })).toBeVisible()
    expect(document.title).toBe('POSEIDON · Sayfa bulunamadı')
    expect(screen.queryByText(/erişim yetkiniz yok/)).not.toBeInTheDocument()
  })

  it('U-17 shows the vessel picker; each vessel opens the screen for that vessel', async () => {
    vi.mocked(api.session).mockResolvedValue(session())
    vi.mocked(api.vessels).mockResolvedValue({ items: [row(vessel.toUpperCase(), 'DEMO-SHIP', 'Kurgusal Gemi'), row(other, 'DEMO-TWO', 'Kurgusal İki')], offset: 0, limit: 25, hasMore: false } as unknown as api.Page<api.Vessel>)
    render(<RouteVesselPicker screen="crew-roster" target="/app/crew-roster/{vessel}" />)
    // U-24: loading first, never an access message while the session is unknown.
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor…')
    const link = await screen.findByRole('link', { name: 'DEMO-SHIP · Kurgusal Gemi' })
    expect(link).toHaveAttribute('href', `/app/crew-roster/${vessel}`)
    expect(screen.getByText('Gemi seçin')).toBeVisible()
    expect(document.title).not.toContain('Sistem bağlantısı')
    expect(replaceTo).not.toHaveBeenCalled()
  })

  it('QA-009 opens the screen at once for a reader with a single vessel instead of a list of one', async () => {
    vi.mocked(api.session).mockResolvedValue(session())
    vi.mocked(api.vessels).mockResolvedValue({ items: [row(vessel.toUpperCase(), 'DEMO-SHIP', 'Kurgusal Gemi')], offset: 0, limit: 25, hasMore: false } as unknown as api.Page<api.Vessel>)
    render(<RouteVesselPicker screen="crew-roster" target="/app/crew-roster/{vessel}" />)
    await vi.waitFor(() => expect(replaceTo).toHaveBeenCalledWith(`/app/crew-roster/${vessel}`))
  })

  it('U-17 still refuses a reader without the read grant after the session answered', async () => {
    vi.mocked(api.session).mockResolvedValue(session(false))
    render(<RouteVesselPicker screen="crew-roster" target="/app/crew-roster/{vessel}" />)
    expect(await screen.findByRole('alert')).toHaveTextContent('Bu çalışma alanına erişim yetkiniz yok.')
    expect(api.vessels).not.toHaveBeenCalled()
  })

  it('U-24 audit history shows loading while the grant is unknown, the permission message only after a denial', () => {
    const view = render(<AuditWorkspace language="tr" selected={null} allowed={null} onNavigate={vi.fn()} />)
    expect(screen.getByRole('status')).toHaveTextContent('Yetki bilgisi yükleniyor…')
    expect(screen.queryByText('İşlem geçmişi yetkisi gerekiyor.')).not.toBeInTheDocument()
    view.rerender(<AuditWorkspace language="tr" selected={null} allowed={false} onNavigate={vi.fn()} />)
    expect(screen.getByRole('alert')).toHaveTextContent('İşlem geçmişi yetkisi gerekiyor.')
  })
})
