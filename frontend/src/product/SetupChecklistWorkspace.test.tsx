import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { SetupChecklistWorkspace } from './SetupChecklistWorkspace'
import { decodeSetupChecklist, nextSetupStep, setupStepDestination, setupStepKeys } from './setup-checklist-api'
import { menuPlace } from './menu-v2'
import { visibleSettings } from './SettingsNav'

const navigated = vi.hoisted(() => [] as string[])
vi.mock('./app-navigation', async original => ({ ...(await original<typeof import('./app-navigation')>()), navigateTo: (href: string) => { navigated.push(href) } }))

// SET-01: Altyapı › İlk kurulum. Mocked API only; synthetic ids, no credential exists.
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Row = { key: string; state: string; count: number | null }
const rows = (patch: Record<string, Partial<Row>> = {}): Row[] => setupStepKeys.map(key => ({ key, state: 'COMPLETE', count: 2, ...patch[key] }))
const checklist = (steps: Row[] = rows()) => ({ contractVersion: 'setup-checklist.v2', asOf: '2026-12-13T01:00:00Z', steps })
const fetcher = vi.fn()
let reply: () => Response
let destinations: { key: string; href: string }[]
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  destinations = [{ key: 'setup-checklist', href: '/app/setup-checklist' }, { key: 'vessel-registry', href: '/app/vessel-registry' }, { key: 'fleet-groups', href: '/app/fleet-groups' }]
  reply = () => json(checklist(rows({ 'fleet-groups': { state: 'MISSING', count: 0 }, vessels: { state: 'MISSING', count: 0 }, positions: { state: 'NOT_READABLE', count: null }, crew: { state: 'NOT_READABLE', count: null } })))
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.endsWith('/workspace')) return json({ destinations, canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('/setup-checklist')) return reply()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('setup checklist contract', () => {
  it('decodes the 15 steps in setup order and fails closed on a false zero, a missing count or a reordered step', () => {
    const decoded = decodeSetupChecklist(checklist(rows({ vessels: { state: 'MISSING', count: 0 }, users: { state: 'NOT_READABLE', count: null } })))
    expect(decoded.steps.map(s => s.key)).toEqual([...setupStepKeys])
    expect(nextSetupStep(decoded)).toBe('vessels')
    // UNKNOWN is never converted: an unreadable step carries no number, a complete one is never 0 and a missing one is exactly 0.
    expect(() => decodeSetupChecklist(checklist(rows({ users: { state: 'NOT_READABLE', count: 0 } })))).toThrow()
    expect(() => decodeSetupChecklist(checklist(rows({ users: { state: 'COMPLETE', count: 0 } })))).toThrow()
    expect(() => decodeSetupChecklist(checklist(rows({ users: { state: 'MISSING', count: null } })))).toThrow()
    expect(() => decodeSetupChecklist(checklist(rows({ users: { state: 'READY' } })))).toThrow()
    expect(() => decodeSetupChecklist(checklist([...rows()].reverse()))).toThrow()
    expect(() => decodeSetupChecklist(checklist(rows().slice(1)))).toThrow()
    expect(() => decodeSetupChecklist({ ...checklist(), hidden: 1 })).toThrow()
    expect(() => decodeSetupChecklist({ ...checklist(), contractVersion: 'setup-checklist.v0' })).toThrow()
    // v2 (MD-03): training types follow positions; a v1 payload without them is rejected, not padded.
    expect(setupStepKeys.indexOf('training-types')).toBe(setupStepKeys.indexOf('positions') + 1)
    expect(setupStepKeys.indexOf('equipment-types')).toBe(setupStepKeys.indexOf('equipment') - 1)
    expect(() => decodeSetupChecklist({ ...checklist(rows().filter(r => r.key !== 'training-types')), contractVersion: 'setup-checklist.v1' })).toThrow()
  })

  it('an all-unreadable checklist has no next step: unknown is not missing', () => {
    const all = decodeSetupChecklist(checklist(setupStepKeys.map(key => ({ key, state: 'NOT_READABLE', count: null }))))
    expect(nextSetupStep(all)).toBeNull()
  })

  it('places the page first in Altyapı and in the settings hub, and maps every step to a known menu destination', () => {
    const place = menuPlace('setup-checklist')!
    expect(place.section.key).toBe('settings'); expect(place.view.placement).toBe('page')
    expect(visibleSettings(new Set(['setup-checklist'])).flatMap(c => c.items).map(i => i.id)).toEqual(['setup-checklist'])
    for (const key of setupStepKeys) expect(menuPlace(setupStepDestination[key]), key).not.toBeNull()
  })
})

describe('setup checklist page', () => {
  it('shows complete, missing and unreadable steps, marks the next step and links only granted pages', async () => {
    history.replaceState(null, '', '/app/setup-checklist')
    render(<SetupChecklistWorkspace/>)
    const list = await screen.findByTestId('setup-steps')
    expect(screen.getByTestId('setup-summary')).toHaveTextContent('11 / 15 adım tamam')
    expect(screen.getByTestId('setup-summary')).toHaveTextContent('2 adım okunamadı (yetki yok); eksik sayılmaz')
    const fleet = list.querySelector('[data-step="fleet-groups"]') as HTMLElement
    expect(fleet).toHaveAttribute('aria-current', 'step')
    expect(fleet).toHaveTextContent('Eksik'); expect(fleet).toHaveTextContent('0 kayıt'); expect(fleet).toHaveTextContent('Sıradaki adım')
    const positions = list.querySelector('[data-step="positions"]') as HTMLElement
    expect(positions).toHaveTextContent('Okunamadı'); expect(positions).not.toHaveTextContent('kayıt')
    expect(positions).toHaveTextContent('Bu adımın sayfasını açma yetkiniz yok.')
    expect(list.querySelector('[data-step="vessels"]')).not.toHaveAttribute('aria-current')
    expect(within(list.querySelector('[data-step="company"]') as HTMLElement).queryByRole('button')).toBeNull()
    await userEvent.click(within(fleet).getByRole('button', { name: 'Sayfayı aç: Filo grupları' }))
    expect(navigated).toEqual(['/app/fleet-groups'])
  }, 20000)

  it('keeps access denial apart from a read failure and offers a retry only for the failure', async () => {
    reply = () => json({ code: 'permission_denied' }, 403)
    history.replaceState(null, '', '/app/setup-checklist')
    const { unmount } = render(<SetupChecklistWorkspace/>)
    expect(await screen.findByText('Bu sayfayı görme yetkiniz yok.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Yeniden dene' })).toBeNull()
    unmount()
    reply = () => json({ ...checklist(), steps: [] })
    render(<SetupChecklistWorkspace/>)
    expect(await screen.findByText('Kurulum durumu okunamadı.')).toBeInTheDocument()
    reply = () => json(checklist())
    await userEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
    expect(await screen.findByText(/15 \/ 15 adım tamam/)).toBeInTheDocument()
    expect(screen.getByTestId('setup-summary')).toHaveTextContent('tüm adımlar tamam')
  }, 20000)
})
