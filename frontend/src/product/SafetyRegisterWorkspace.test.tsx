import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { decodeSafetyRegister, isClosed, recordHref, registerTypes, type RegisterRow } from './safety-register-api'
import { readRegisterRoute, registerHref, SafetyRegisterWorkspace } from './SafetyRegisterWorkspace'
import { settleAppRoute } from './route-registry'
import { menuPlace } from './menu-v2'
import { techActor, techTenant, techVessel as vessel } from './technical-records-test-fixtures'

// UAT5 design 004 "Emniyet kayıtları". Synthetic FICTIONAL data only.
const id = (n: number) => `99999999-9999-4999-8999-${String(n).padStart(12, '0')}`, at = '2026-12-05T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const reads: string[] = []
function serve(path: string, read: (route: string) => unknown) {
  window.history.replaceState(null, '', path); reads.length = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const target = new URL(url, 'https://synthetic.invalid'), route = target.pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    reads.push(route + target.search)
    const value = read(route + target.search); return value === undefined ? json({ code: 'permission_denied' }, 403) : value instanceof Response ? value : json(value)
  }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

const row = (over: Partial<RegisterRow> = {}): RegisterRow => ({ type: 'PERMIT', id: id(10), eventId: null, vesselId: vessel, vesselCode: 'FV1', vesselName: 'FICTIONAL Vessel', reference: 'PER-0001',
  title: 'FICTIONAL ballast tank entry', state: 'SUBMITTED', category: 'ENCLOSED_SPACE', dueDate: '2026-12-07', overdue: false, recordedAt: at, ...over })
const sources = (states: Record<string, string> = {}) => registerTypes.map(type => ({ type, state: states[type] ?? 'AVAILABLE', truncated: false, reason: states[type] === 'UNKNOWN' ? 'PROJECTION_UNAVAILABLE' : null }))
const view = (over: Record<string, unknown> = {}) => ({ vesselId: null, from: null, to: null, asOf: at, sources: sources(), limit: 200, vessels: [{ id: vessel, code: 'FV1', name: 'FICTIONAL Vessel' }],
  items: [row(), row({ type: 'NEAR_MISS', id: id(11), reference: 'NM-0017', title: 'FICTIONAL slippery ladder step', state: 'CLOSED', category: 'NEAR_MISS', dueDate: null }),
    row({ type: 'CAPA', id: id(12), eventId: id(11), reference: 'NM-0017', title: 'FICTIONAL replace step treads', state: 'OPEN', category: 'CORRECTIVE', dueDate: '2026-12-01', overdue: true }),
    row({ type: 'IDEA', id: id(13), vesselId: null, vesselCode: null, vesselName: null, reference: 'IDEA-0001', title: 'FICTIONAL mark lines', state: 'SUBMITTED', category: 'SAFETY', dueDate: null })], ...over })

describe('safety records list (design 004)', () => {
  it('reads only its own address and keeps the filters in it', () => {
    expect(readRegisterRoute({ pathname: '/app/safety-register', search: `?vessel=${vessel}&type=CAPA&status=open&from=2026-12-01&to=2026-12-07` }))
      .toEqual({ vessel, type: 'CAPA', status: 'open', from: '2026-12-01', to: '2026-12-07', invalid: false })
    for (const search of ['?type=DEFECT', '?status=late', '?from=07.12.2026', '?from=2026-12-07&to=2026-12-01', '?vessel=x', '?vessel=' + vessel + '&vessel=' + vessel, '?tenant=1'])
      expect(readRegisterRoute({ pathname: '/app/safety-register', search }).invalid, search).toBe(true)
    expect(registerHref({ vessel: null, type: 'MOC', status: null, from: null, to: '2026-12-07' })).toBe('/app/safety-register?type=MOC&to=2026-12-07')
    // Menu v2: a view of Emniyet › Emniyet genel bakış; the vessel switcher keeps the query form.
    expect(menuPlace('safety-register')).toMatchObject({ section: { key: 'safety' }, page: { id: 'safety-overview' }, view: { placement: 'tab' } })
    expect(settleAppRoute(`/app/safety-register/${vessel}`).href).toBe(`/app/safety-register?vessel=${vessel}`)
  })

  it('refuses rows of a type the caller cannot read, a CAPA row without its event and an answer for another filter', () => {
    const q = { vessel: null, from: null, to: null }
    expect(decodeSafetyRegister(view(), q).items).toHaveLength(4)
    expect(() => decodeSafetyRegister(view({ sources: sources({ PERMIT: 'ACCESS_REQUIRED' }) }), q)).toThrow()
    expect(() => decodeSafetyRegister(view({ sources: sources({ PERMIT: 'UNKNOWN' }) }), q)).toThrow()
    expect(() => decodeSafetyRegister(view({ items: [row({ type: 'CAPA', eventId: null })] }), q)).toThrow()
    expect(() => decodeSafetyRegister(view({ sources: sources().slice(1) }), q)).toThrow()
    expect(() => decodeSafetyRegister(view(), { ...q, vessel })).toThrow()
    expect(() => decodeSafetyRegister(view({ items: [row({ overdue: true, dueDate: null })] }), q)).toThrow()
  })

  it('opens each record on its own screen; a CAPA action opens its event', () => {
    expect(recordHref(row())).toBe(`/app/ptw-center?vessel=${vessel}&permit=${id(10)}`)
    expect(recordHref(row({ type: 'RISK_ASSESSMENT' }))).toBe(`/app/risk-assessment/${vessel}?id=${id(10)}`)
    expect(recordHref(row({ type: 'INCIDENT' }))).toBe(`/app/safety-events?vessel=${vessel}&event=${id(10)}`)
    expect(recordHref(row({ type: 'CAPA', eventId: id(11) }))).toBe(`/app/safety-events?vessel=${vessel}&event=${id(11)}`)
    expect(recordHref(row({ type: 'MOC' }))).toBe(`/app/management-of-change/${vessel}?id=${id(10)}`)
    expect(recordHref(row({ type: 'IDEA', vesselId: null }))).toBe(`/app/idea-inbox?id=${id(10)}`)
    expect([isClosed({ type: 'CAPA', state: 'VERIFIED' }), isClosed({ type: 'MOC', state: 'VERIFIED' }), isClosed({ type: 'PERMIT', state: 'CLOSED' })]).toEqual([true, false, true])
  })

  it('lists every readable type with counts, marks no access and unknown, and filters by type, status and search', async () => {
    serve('/app/safety-register', route => route === 'hse/safety-register' ? view({ sources: sources({ MOC: 'ACCESS_REQUIRED', RISK_ASSESSMENT: 'UNKNOWN' }) }) : undefined)
    const user = userEvent.setup(); render(<SafetyRegisterWorkspace/>)
    const types = await screen.findByRole('group', { name: 'Record types' })
    expect(within(types).getByRole('button', { name: /^All 4/ })).toHaveAttribute('aria-pressed', 'true')
    expect(within(types).getByRole('button', { name: 'Change no access' })).toBeDisabled()
    expect(within(types).getByRole('button', { name: 'Risk unknown' })).toBeEnabled()
    expect(within(types).getByRole('button', { name: 'Incident 0' })).toBeEnabled()
    // An unreadable type is stated, never an empty list.
    expect(screen.getByText('Some types could not be read')).toBeInTheDocument()
    expect(screen.getByText(/Types you have no access to are not listed or counted: Change/)).toBeInTheDocument()
    const table = screen.getByRole('table')
    expect(within(table).getAllByRole('row')).toHaveLength(5)
    expect(within(table).getByText('Overdue')).toBeInTheDocument(); expect(within(table).getByText('Fleet')).toBeInTheDocument()

    await user.click(within(types).getByRole('button', { name: 'CAPA 1' }))
    expect(window.location.search).toBe('?type=CAPA'); expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(2)
    await user.click(within(types).getByRole('button', { name: /^All/ }))
    await user.selectOptions(screen.getByLabelText('Status'), 'closed')
    expect(window.location.search).toBe('?status=closed'); expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(2)
    expect(screen.getByText('Status: Closed')).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Status'), '')
    await user.type(screen.getByLabelText('Search'), 'ladder')
    expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(2)
    await user.clear(screen.getByLabelText('Search')); await user.type(screen.getByLabelText('Search'), 'nothing like this')
    expect(screen.getByText('No records for this filter')).toBeInTheDocument()
  })

  it('reads one vessel and a date window from the server, and says so when the read fails', async () => {
    serve(`/app/safety-register?vessel=${vessel}&from=2026-12-01`, route => route === `hse/safety-register?vesselId=${vessel}&from=2026-12-01`
      ? view({ vesselId: vessel, from: '2026-12-01', items: [row()] }) : undefined)
    render(<SafetyRegisterWorkspace/>)
    expect(await screen.findByText('FICTIONAL ballast tank entry')).toBeInTheDocument()
    expect(reads).toContain(`hse/safety-register?vesselId=${vessel}&from=2026-12-01`)
    expect(screen.getByText('Vessel: FICTIONAL Vessel')).toBeInTheDocument()

    serve('/app/safety-register', () => json({ code: 'database_unavailable' }, 503))
    render(<SafetyRegisterWorkspace/>)
    expect(await screen.findByText('The list could not be read')).toBeInTheDocument()
    expect(screen.getByText('No type was counted as empty.')).toBeInTheDocument()
  })

  it('names the missing read right instead of an empty list', async () => {
    serve('/app/safety-register', () => undefined)
    render(<SafetyRegisterWorkspace/>)
    expect(await screen.findByText('You may read none of the safety record types.')).toBeInTheDocument()
  })
})
