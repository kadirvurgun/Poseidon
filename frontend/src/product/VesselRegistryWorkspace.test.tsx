import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { classificationFailure, loadAllClassification, particularsFieldText, VesselRegistryWorkspace } from './VesselRegistryWorkspace'
import { ApiError } from './api'
import { localizedCopy } from '../i18n/messages'
import { decodeRegistryPage, isImoNumber, particularsDraft, readParticulars, readRegistryRoute, registryPath } from './vessel-registry-api'
import { menuPlace, visibleMenu } from './menu-v2'

// MD-01: Tanımlamalar › Gemiler ve römorkörler. Mocked API only; synthetic ids and names, no credential exists.
const tenantId = '55555555-5555-4555-8555-555555555555', actorId = '44444444-4444-4444-8444-444444444444'
const shipId = '11111111-1111-4111-8111-111111111111', tugId = '22222222-2222-4222-8222-222222222222'
const companyId = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const row = (patch: Record<string, unknown> = {}) => ({ id: shipId, code: 'SYN-SHIP-01', name: 'Sentetik Ege', kind: 'Ship', companyId, companyCode: 'SYN', companyName: 'Sentetik Denizcilik',
  status: 'Active', statusChangedAt: null, statusReason: null, version: 4, canEdit: true, canManage: true,
  imo: '9074729', flag: 'TR', shipType: 'Bulk carrier', classSociety: 'Synthetic Class', grossTonnage: 12000, particularsWithheld: false,
  registryParticulars: particulars(), ...patch })
// MD-01 registry particulars: FICTIONAL values (IMO with a valid check digit, MMSI on the unallocated MID 200).
function particulars(patch: Record<string, unknown> = {}) {
  return { imoNumber: '9074729', mmsi: '200000019', callSign: 'FIC0001', grossTonnage: 12000, netTonnage: 6400, deadweight: 17500,
    buildYear: 2011, portOfRegistry: 'KURGUSAL Liman A', bollardPullTonnes: null, ...patch }
}
const unknownParticulars = { imoNumber: null, mmsi: null, callSign: null, grossTonnage: null, netTonnage: null, deadweight: null, buildYear: null, portOfRegistry: null, bollardPullTonnes: null }
const tug = row({ id: tugId, code: 'SYN-TUG-01', name: 'Sentetik Kartal', kind: 'Tug', imo: null, flag: null, shipType: null, classSociety: null, grossTonnage: null, particularsWithheld: true,
  registryParticulars: unknownParticulars })
let session: Record<string, unknown>
const fetcher = vi.fn()
let posts: { url: string; body: unknown; headers: Record<string, string> }[] = []
let listUrls: string[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  session = { authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId, tenantId, csrfToken: 'synthetic-only' }
  posts = []; listUrls = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json(session)
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') {
      posts.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> })
      return json(row({ status: 'Retired', statusChangedAt: '2026-12-11T08:00:00Z', statusReason: 'Satıldı', version: 5 }))
    }
    if (url.includes('/vessel-registry?')) { listUrls.push(url); return json({ items: [row(), tug], offset: 0, limit: 25, total: 2 }) }
    if (url.endsWith(`/vessel-registry/${shipId}`)) return json(row())
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('vessel registry contract', () => {
  it('reads the page address: list, new, record, edit and the retire action; anything else is not this page', () => {
    expect(readRegistryRoute('/app/vessel-registry')).toEqual({ view: 'list' })
    expect(readRegistryRoute('/app/vessel-registry/new')).toEqual({ view: 'new' })
    expect(readRegistryRoute(`/app/vessel-registry/${shipId.toUpperCase()}/edit`)).toEqual({ view: 'record', id: shipId, edit: true, retire: false })
    expect(readRegistryRoute(`/app/vessel-registry/${shipId}`, '?action=retire')).toMatchObject({ retire: true, edit: false })
    expect(readRegistryRoute('/app/vessel-registry/not-a-guid')).toBeNull()
    expect(readRegistryRoute('/app/fleet')).toBeNull()
  })
  it('maps the grid query to the server query and decodes the page strictly', () => {
    const path = registryPath({ ...defaultGridQuery, q: ' ege ', sort: 'gt', dir: 'desc', page: 3, pageSize: 50, filters: { kind: 'Tug', status: 'Retired', bogus: 'x' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'ege', kind: 'Tug', status: 'Retired', sort: 'gt', dir: 'desc', offset: '100', limit: '50' })
    expect(registryPath({ ...defaultGridQuery, sort: 'secret' })).not.toContain('sort=')
    expect(decodeRegistryPage({ items: [row()], offset: 0, limit: 25, total: 1 }).items[0].grossTonnage).toBe(12000)
    expect(() => decodeRegistryPage({ items: [row({ status: 'Deleted' })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeRegistryPage({ items: [], offset: 0, limit: 25 })).toThrow()
    // NP-02 QA4: a vessel type change that waits for a second person is a flag of the row, never a silently settled type.
    expect(decodeRegistryPage({ items: [row({ typeWaiting: true })], offset: 0, limit: 25, total: 1 }).items[0].typeWaiting).toBe(true)
    expect(decodeRegistryPage({ items: [row()], offset: 0, limit: 25, total: 1 }).items[0].typeWaiting).toBe(false)
    expect(() => decodeRegistryPage({ items: [row({ typeWaiting: 'yes' })], offset: 0, limit: 25, total: 1 })).toThrow()
  })
  it('has a menu place under Tanımlamalar and shows only when the server projects the destination', () => {
    expect(menuPlace('vessel-registry')).toMatchObject({ section: { key: 'settings' }, group: { key: 'definitions' }, page: { id: 'vessels-tugs' }, view: { placement: 'page' } })
    expect(visibleMenu([{ key: 'vessel-registry', href: '/app/vessel-registry' }], null).map(s => s.section.key)).toEqual(['settings'])
    expect(visibleMenu([{ key: 'fleet', href: '/app/fleet' }], null).some(s => s.section.key === 'settings')).toBe(false)
  })
})

describe('VesselRegistryWorkspace', () => {
  it('opens on the fleet-wide grid with particulars, withholds unreadable particulars and offers New only when the caller may create', async () => {
    history.replaceState(null, '', '/app/vessel-registry')
    // QA-027: the registry opens on six columns; the reader has shown MMSI, call sign and flag with the column chooser (kept for the tab).
    sessionStorage.setItem('poseidon.grid.columns.vessel-registry', JSON.stringify({ mmsi: true, callSign: true, flag: true }))
    render(<VesselRegistryWorkspace/>)
    const grid = await screen.findByRole('row', { name: 'SYN-SHIP-01 Sentetik Ege' })
    expect(within(grid).getByText('9074729')).toBeInTheDocument()
    expect(within(grid).getByText('200000019')).toBeInTheDocument()
    expect(within(grid).getByText('FIC0001')).toBeInTheDocument()
    expect(within(grid).getByText('Aktif')).toBeInTheDocument()
    const tugRow = screen.getByRole('row', { name: 'SYN-TUG-01 Sentetik Kartal' })
    expect(within(tugRow).getAllByText('Gizli').length).toBeGreaterThan(0)
    expect(screen.getByText('1–2 / 2 kayıt')).toBeInTheDocument()
    expect(screen.getByRole('toolbar', { name: 'Kayıt işlemleri' })).toContainElement(screen.getByRole('button', { name: 'Yeni' }))
    expect(new URL(listUrls[0], 'http://x').searchParams.get('sort')).toBe('code')
  })

  it('hides New without the create permission and keeps the grid query in the address', async () => {
    session = { ...session, canCreate: false }
    history.replaceState(null, '', '/app/vessel-registry?q=ege')
    render(<VesselRegistryWorkspace/>)
    await screen.findByRole('row', { name: 'SYN-SHIP-01 Sentetik Ege' })
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Yeni' })).not.toBeInTheDocument())
    expect(new URL(listUrls.at(-1)!, 'http://x').searchParams.get('q')).toBe('ege')
    // DESIGN-01: the toolbar's column-filter button is labelled "Filtre".
    await userEvent.click(screen.getByRole('button', { name: 'Filtre' }))
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Durum filtresi' }), 'Retired')
    await waitFor(() => expect(new URL(listUrls.at(-1)!, 'http://x').searchParams.get('status')).toBe('Retired'))
    expect(new URLSearchParams(window.location.search).get('f.status')).toBe('Retired')
  })

  it('QA-012: back at the bare list address after a record, the search, page size and filter are restored', async () => {
    history.replaceState(null, '', '/app/vessel-registry?q=ege&pageSize=10&f.status=Active')
    const first = render(<VesselRegistryWorkspace/>)
    await screen.findByRole('row', { name: 'SYN-SHIP-01 Sentetik Ege' })
    first.unmount()
    // "Listeye dön" links to the list without its query.
    history.replaceState(null, '', '/app/vessel-registry')
    render(<VesselRegistryWorkspace/>)
    await screen.findByRole('row', { name: 'SYN-SHIP-01 Sentetik Ege' })
    const asked = new URL(listUrls.at(-1)!, 'http://x').searchParams
    expect([asked.get('q'), asked.get('status')]).toEqual(['ege', 'Active'])
    expect(screen.getByRole('combobox', { name: 'Sayfa başına' })).toHaveValue('10')
    expect(screen.getByRole('searchbox')).toHaveValue('ege')
    expect(new URLSearchParams(window.location.search).get('q')).toBe('ege')
  })

  it('opens a record from the grid, then retires it with a reason, keeping the idempotency key and expected version', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/vessel-registry')
    render(<VesselRegistryWorkspace/>)
    await user.click(await screen.findByRole('radio', { name: 'SYN-SHIP-01 Sentetik Ege kaydını seç' }))
    await user.click(screen.getByRole('button', { name: 'Pasife al' }))
    expect(window.location.pathname).toBe(`/app/vessel-registry/${shipId}`)
    expect(window.location.search).toBe('?action=retire')
    expect(await screen.findByRole('heading', { name: 'Gemi bilgileri' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Gemi bilgilerini düzenle (IMO, bayrak, tip, tonaj)' })).toHaveAttribute('href', `/app/fleet/${shipId}/profile`)
    const retire = screen.getByRole('region', { name: 'Pasife al' })
    await user.click(within(retire).getByRole('button', { name: 'Pasife al' }))
    expect(screen.getByText('Gerekçe girin.')).toBeInTheDocument()
    expect(posts).toHaveLength(0)
    await user.type(within(retire).getByLabelText('Pasife alma gerekçesi'), 'Satıldı')
    await user.click(within(retire).getByRole('button', { name: 'Pasife al' }))
    await screen.findByText('Durum kaydedildi.')
    expect(posts[0].url).toBe(`/api/v1/vessels/${shipId}/status`)
    expect(posts[0].body).toEqual({ status: 'Retired', reason: 'Satıldı', expectedVersion: 4 })
    expect(posts[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(posts[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(window.location.search).toBe('')
    expect(screen.getByRole('button', { name: 'Aktifleştir' })).toBeInTheDocument()
  })

  it('opens the record with a double-click and shows the not-found message for an unknown record', async () => {
    history.replaceState(null, '', '/app/vessel-registry')
    render(<VesselRegistryWorkspace/>)
    const tugRow = await screen.findByRole('row', { name: 'SYN-TUG-01 Sentetik Kartal' })
    await userEvent.dblClick(within(tugRow).getByText('Sentetik Kartal'))
    expect(window.location.pathname).toBe(`/app/vessel-registry/${tugId}`)
    expect(await screen.findByText('Kayıt bulunamadı.')).toBeInTheDocument()
  })
})

// QA B2 (13.12.2026): the classification command needs a tenant-wide manager (server 403 otherwise); a per-vessel editor
// sees the classification read-only instead of a form that is always refused.
describe('vessel classification access', () => {
  it('shows fleet group and vessel type read-only to a per-vessel editor and as a form to a manager', async () => {
    let manage = false
    fetcher.mockImplementation(async (url: string) => {
      if (url.endsWith('auth/session')) return json(session)
      if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (url.endsWith(`/vessel-registry/${shipId}`)) return json(row({ canEdit: true, canManage: manage }))
      if (url.includes('fleet-groups') || url.includes('vessel-types')) return json({ items: [], offset: 0, limit: 100, total: 0 })
      return json({}, 404)
    })
    history.replaceState(null, '', `/app/vessel-registry/${shipId}`)
    const first = render(<VesselRegistryWorkspace/>)
    const heading = await screen.findByRole('heading', { name: 'Sınıflandırma' })
    const section = heading.closest('section') as HTMLElement
    expect(section.querySelector('dl')).not.toBeNull()
    expect(section.querySelector('select')).toBeNull()
    first.unmount()
    manage = true
    render(<VesselRegistryWorkspace/>)
    const managed = (await screen.findByRole('heading', { name: 'Sınıflandırma' })).closest('section') as HTMLElement
    await waitFor(() => expect(managed.querySelector('select')).not.toBeNull())
  })
})

// QA B6 (13.12.2026): options are read page by page (no silent cut at 100) and a failed read is said, not swallowed.
describe('vessel classification options', () => {
  const group = (n: number) => ({ id: `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`, code: `G${String(n).padStart(3, '0')}`, name: `FICTIONAL ${n}`, description: null,
    status: 'Active', statusChangedAt: null, statusReason: null, vesselCount: 0, version: 1, canManage: true, canDelete: true })
  it('reads every page of the catalog in code order', async () => {
    const all = Array.from({ length: 230 }, (_, i) => group(i + 1)), urls: string[] = []
    fetcher.mockImplementation(async (url: string) => {
      urls.push(url)
      const params = new URLSearchParams(url.split('?')[1]), offset = Number(params.get('offset')), limit = Number(params.get('limit'))
      return json({ items: all.slice(offset, offset + limit), offset, limit, total: all.length })
    })
    const rows = await loadAllClassification('fleet-groups', new AbortController().signal)
    expect(rows).toHaveLength(230)
    expect(urls.map(u => new URLSearchParams(u.split('?')[1]).get('offset'))).toEqual(['0', '100', '200'])
  })
  it('says that the options could not be read and keeps the current assignment selectable', async () => {
    fetcher.mockImplementation(async (url: string) => {
      if (url.endsWith('auth/session')) return json(session)
      if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (url.endsWith(`/vessel-registry/${shipId}`)) return json(row({ fleetGroup: { id: group(7).id, code: 'G007', name: 'FICTIONAL 7', status: 'Active' } }))
      if (url.includes('fleet-groups') || url.includes('vessel-types')) return json({ code: 'unavailable' }, 503)
      return json({}, 404)
    })
    history.replaceState(null, '', `/app/vessel-registry/${shipId}`)
    render(<VesselRegistryWorkspace/>)
    expect(await screen.findByText(/seçenekleri okunamadı/)).toBeInTheDocument()
    const select = document.getElementById('vr-group') as HTMLSelectElement
    expect(select.value).toBe(group(7).id)
  })
})

// MD-02: the classification field codes say what is wrong with the choice instead of a generic load error.
describe('vessel classification refusals', () => {
  const c = localizedCopy('VesselRegistryWorkspace_tsx_copy').tr
  it('maps each field code of the classification command', () => {
    expect(classificationFailure(c, new ApiError(400, 'validation_failed', { vesselTypeId: ['kind_mismatch'] }))).toBe(c.classKindMismatch)
    expect(classificationFailure(c, new ApiError(400, 'validation_failed', { fleetGroupId: ['retired'] }))).toBe(c.classRetired)
    expect(classificationFailure(c, new ApiError(400, 'validation_failed', { fleetGroupId: ['unknown_reference'] }))).toBe(c.classUnknown)
    expect(classificationFailure(c, new ApiError(400, 'validation_failed', {}))).toBe(c.classInvalid)
    expect(classificationFailure(c, new ApiError(409, 'version_conflict'))).toBe(c.versionConflict)
  })
})

// MD-01 registry particulars: decoder, client-side rules mirroring VesselRegistryParticularsPolicy, read view and the edit form.
describe('vessel registry particulars', () => {
  const c = localizedCopy('VesselRegistryWorkspace_tsx_copy').tr
  it('decodes the registry particulars strictly and sorts on the registry identifiers on the server', () => {
    expect(decodeRegistryPage({ items: [row()], offset: 0, limit: 25, total: 1 }).items[0].registryParticulars).toMatchObject({ imoNumber: '9074729', mmsi: '200000019' })
    expect(() => decodeRegistryPage({ items: [row({ registryParticulars: undefined })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeRegistryPage({ items: [row({ registryParticulars: particulars({ grossTonnage: '12000' }) })], offset: 0, limit: 25, total: 1 })).toThrow()
    for (const sort of ['imoNumber', 'mmsi', 'callSign']) expect(registryPath({ ...defaultGridQuery, sort })).toContain(`sort=${sort}`)
  })
  it('checks the IMO check digit and the field formats; empty fields stay unknown, never 0', () => {
    expect(isImoNumber('9074729')).toBe(true)
    expect(isImoNumber('9074728')).toBe(false)
    expect(isImoNumber('1000019')).toBe(true)
    const empty = particularsDraft(unknownParticulars as never)
    expect(readParticulars(empty, false, 2026)).toEqual({ value: unknownParticulars, errors: {} })
    const ok = readParticulars({ ...empty, imoNumber: 'IMO 9074729', mmsi: '200000019', callSign: 'fic 0001', grossTonnage: '12000', netTonnage: '6400,5', buildYear: '2011', portOfRegistry: ' Valletta ' }, false, 2026)
    expect(ok.value).toEqual({ ...unknownParticulars, imoNumber: '9074729', mmsi: '200000019', callSign: 'FIC0001', grossTonnage: 12000, netTonnage: 6400.5, buildYear: 2011, portOfRegistry: 'Valletta' })
    const bad = readParticulars({ ...empty, imoNumber: '9074728', mmsi: '2000', callSign: '1234', grossTonnage: '0', deadweight: '1.234', buildYear: '1700', portOfRegistry: 'a\nb' }, false, 2026)
    expect(bad.value).toBeNull()
    expect(bad.errors).toEqual({ imoNumber: 'invalid_check_digit', mmsi: 'nine_digits_required', callSign: 'invalid_call_sign', grossTonnage: 'out_of_range',
      deadweight: 'too_many_decimals', buildYear: 'out_of_range', portOfRegistry: 'invalid_length_or_control' })
    expect(readParticulars({ ...empty, imoNumber: '12345' }, false, 2026).errors.imoNumber).toBe('seven_digits_required')
    expect(readParticulars({ ...empty, grossTonnage: '100', netTonnage: '101' }, false, 2026).errors.netTonnage).toBe('exceeds_gross_tonnage')
    // QA 13.12.2026: trailing control whitespace is trimmed like the server; non-ASCII call signs are refused, not folded ('ß' → 'SS').
    expect(readParticulars({ ...empty, portOfRegistry: 'Valletta\n' }, false, 2026).value?.portOfRegistry).toBe('Valletta')
    expect(readParticulars({ ...empty, portOfRegistry: '\t\n' }, false, 2026).value?.portOfRegistry).toBeNull()
    expect(readParticulars({ ...empty, callSign: 'aß1' }, false, 2026).errors.callSign).toBe('invalid_call_sign')
    // Bollard pull is read for a tug only.
    expect(readParticulars({ ...empty, bollardPullTonnes: '65' }, true, 2026).value?.bollardPullTonnes).toBe(65)
    expect(readParticulars({ ...empty, bollardPullTonnes: '65' }, false, 2026).value?.bollardPullTonnes).toBeNull()
    expect(particularsFieldText(c, 'imoNumber', 'invalid_check_digit', 2026)).toBe(c.errImoCheck)
    expect(particularsFieldText(c, 'buildYear', 'out_of_range', 2026)).toBe(c.errBuildYear.replace('{{max}}', '2031'))
    expect(particularsFieldText(c, 'mmsi', 'unknown_code', 2026)).toBe(c.registryInvalid)
  })
  it('shows the registry particulars on the record and says when the regulatory profile records another IMO number', async () => {
    fetcher.mockImplementation(async (url: string) => {
      if (url.endsWith('auth/session')) return json(session)
      if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (url.endsWith(`/vessel-registry/${shipId}`)) return json(row({ imo: '1000019' }))
      if (url.includes('fleet-groups') || url.includes('vessel-types')) return json({ items: [], offset: 0, limit: 100, total: 0 })
      return json({}, 404)
    })
    history.replaceState(null, '', `/app/vessel-registry/${shipId}`)
    render(<VesselRegistryWorkspace/>)
    const section = (await screen.findByRole('heading', { name: c.registryTitle })).closest('section') as HTMLElement
    expect(within(section).getByText('200000019')).toBeInTheDocument()
    expect(within(section).getByText('KURGUSAL Liman A')).toBeInTheDocument()
    expect(within(section).getByRole('note')).toHaveTextContent('1000019')
    expect(within(section).queryByText(c.colBollardPull)).not.toBeInTheDocument()
  })
  // PO6-D (UAT 23.12.2026: "Kaydet" and "Tescil bilgilerini kaydet" on one page): the edit page has one form and one Save for both parts.
  const editServer = (puts: { url: string; body: unknown }[], duplicateFirst: boolean) => {
    let duplicate = duplicateFirst
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('auth/session')) return json(session)
      if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (init?.method === 'POST' && url.endsWith('/registry-particulars')) {
        posts.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> })
        if (duplicate) { duplicate = false; return json({ code: 'duplicate_imo', errors: { imoNumber: ['duplicate_imo'] } }, 409) }
        return json(row({ kind: 'Tug', version: 5, registryParticulars: particulars({ imoNumber: '1000021', bollardPullTonnes: 65 }) }))
      }
      if (init?.method === 'PUT' && url.endsWith(`/vessels/${shipId}`)) {
        puts.push({ url, body: JSON.parse(String(init.body)) })
        return json({ id: shipId, companyId, code: 'SYN-SHIP-01', name: 'Sentetik Ege 2', kind: 'Tug', version: 6, canEdit: true, status: 'Active' })
      }
      if (url.endsWith(`/vessel-registry/${shipId}`)) return json(row({ kind: 'Tug', registryParticulars: unknownParticulars }))
      if (url.endsWith(`/vessels/${shipId}`)) return json({ id: shipId, companyId, code: 'SYN-SHIP-01', name: 'Sentetik Ege', kind: 'Tug', version: 4, canEdit: true, status: 'Active' })
      if (url.includes('fleet-groups') || url.includes('vessel-types')) return json({ items: [], offset: 0, limit: 100, total: 0 })
      return json({}, 404)
    })
  }
  it('has one Save for the general fields and the registry particulars; the particulars are checked first and a duplicate IMO is marked on its field', async () => {
    const user = userEvent.setup(), puts: { url: string; body: unknown }[] = []
    editServer(puts, true)
    history.replaceState(null, '', `/app/vessel-registry/${shipId}/edit`)
    render(<VesselRegistryWorkspace/>)
    const section = (await screen.findByRole('heading', { name: c.registryTitle })).closest('section') as HTMLElement
    const form = section.closest('form') as HTMLFormElement
    expect(form).not.toBeNull()
    // One action bar: Vazgeç · Kaydet, fixed to the window; no second save.
    expect(screen.queryByRole('button', { name: c.saveRegistry })).toBeNull()
    expect(within(form).getAllByRole('button', { name: 'Kaydet' })).toHaveLength(1)
    const bar = within(form).getByRole('button', { name: 'Kaydet' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement).toBe(form)
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Kaydet'])
    await user.type(within(section).getByLabelText(c.colImo), '1000018')
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }))
    expect(within(section).getByText(c.errImoCheck)).toBeInTheDocument()
    expect(posts).toHaveLength(0); expect(puts).toHaveLength(0)
    await user.clear(within(section).getByLabelText(c.colImo))
    await user.type(within(section).getByLabelText(c.colImo), '1000021')
    await user.type(within(section).getByLabelText(c.colBollardPull), '65')
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }))
    expect(await within(section).findByText(c.errImoDuplicate)).toBeInTheDocument()
    expect(posts[0].url).toBe(`/api/v1/vessels/${shipId}/registry-particulars`)
    expect(posts[0].body).toEqual({ ...unknownParticulars, imoNumber: '1000021', bollardPullTonnes: 65, expectedVersion: 4 })
    expect(posts[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    // A refused part stops the save: the general fields are not sent.
    expect(puts).toHaveLength(0)
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }))
    // Only the particulars changed: they are saved and the page goes to the record without a second command.
    await waitFor(() => expect(location.pathname).toBe(`/app/vessel-registry/${shipId}`))
    expect(posts).toHaveLength(2); expect(puts).toHaveLength(0)
  })
  it('saves both parts one after the other with one Save: the general fields carry the version the particulars left', async () => {
    const user = userEvent.setup(), puts: { url: string; body: unknown }[] = []
    editServer(puts, false)
    history.replaceState(null, '', `/app/vessel-registry/${shipId}/edit`)
    render(<VesselRegistryWorkspace/>)
    const section = (await screen.findByRole('heading', { name: c.registryTitle })).closest('section') as HTMLElement
    const form = section.closest('form') as HTMLFormElement
    await user.type(within(section).getByLabelText(c.colImo), '1000021')
    await user.type(within(section).getByLabelText(c.colBollardPull), '65')
    const name = within(form).getByDisplayValue('Sentetik Ege')
    await user.clear(name); await user.type(name, 'Sentetik Ege 2')
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(posts).toHaveLength(1)
    expect(posts[0].body).toMatchObject({ expectedVersion: 4 })
    expect(puts[0]).toMatchObject({ url: `/api/v1/vessels/${shipId}`, body: { code: 'SYN-SHIP-01', name: 'Sentetik Ege 2', expectedVersion: 5 } })
    await waitFor(() => expect(location.pathname).toBe(`/app/vessel-registry/${shipId}`))
  })
  it('sends the reloaded record version after a version conflict, not the one the particulars left before (QA PO6-D)', async () => {
    const user = userEvent.setup(), puts: { url: string; body: unknown }[] = []
    let conflict = true, reloaded = false
    editServer(puts, false)
    const base = fetcher.getMockImplementation()!
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
      if (init?.method === 'PUT' && url.endsWith(`/vessels/${shipId}`) && conflict) {
        conflict = false; puts.push({ url, body: JSON.parse(String(init.body)) })
        return json({ code: 'version_conflict' }, 409)
      }
      if (!init?.method && reloaded && url.endsWith(`/vessels/${shipId}`)) return json({ id: shipId, companyId, code: 'SYN-SHIP-01', name: 'Sentetik Ege', kind: 'Tug', version: 7, canEdit: true, status: 'Active' })
      if (!init?.method && reloaded && url.endsWith(`/vessel-registry/${shipId}`)) return json(row({ kind: 'Tug', version: 7, registryParticulars: particulars({ imoNumber: '1000021', bollardPullTonnes: 65 }) }))
      return base(url, init)
    })
    history.replaceState(null, '', `/app/vessel-registry/${shipId}/edit`)
    render(<VesselRegistryWorkspace/>)
    const section = (await screen.findByRole('heading', { name: c.registryTitle })).closest('section') as HTMLElement
    const form = section.closest('form') as HTMLFormElement
    await user.type(within(section).getByLabelText(c.colImo), '1000021')
    await user.type(within(section).getByLabelText(c.colBollardPull), '65')
    const name = within(form).getByDisplayValue('Sentetik Ege')
    await user.clear(name); await user.type(name, 'Sentetik Ege 2')
    await user.click(within(form).getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0].body).toMatchObject({ expectedVersion: 5 })
    // Reload latest: the record (version 7) and the particulars are read again; the next save names version 7.
    reloaded = true
    const alert = await within(form).findByRole('alert')
    await user.click(within(alert).getByRole('button'))
    // The page reads the record again (it may mount a new form): look the form up afresh.
    await waitFor(() => expect(screen.getByDisplayValue('1000021')).toBeInTheDocument())
    const fresh = screen.getByDisplayValue('1000021').closest('form') as HTMLFormElement
    const again = within(fresh).queryByDisplayValue('Sentetik Ege 2') ?? within(fresh).getByDisplayValue('Sentetik Ege')
    await user.clear(again); await user.type(again, 'Sentetik Ege 3')
    await user.click(within(fresh).getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(puts).toHaveLength(2))
    expect(puts[1].body).toMatchObject({ name: 'Sentetik Ege 3', expectedVersion: 7 })
  })
  it('names the regulatory ship type and the company vessel type differently', async () => {
    for (const language of ['tr', 'en', 'de', 'ar', 'zh-Hans'] as const) {
      await changeAppLanguage(language, false)
      const copy = localizedCopy('VesselRegistryWorkspace_tsx_copy')[language]
      expect(copy.colType).not.toBe(copy.colVesselType)
    }
  })
})

// DEF-GRID-20261215: "Sil" is permanent, so it names the vessel first; a used vessel is refused by the server and the screen offers retirement.
describe('vessel delete', () => {
  const deleteFrom = async (reply: () => Response) => {
    const user = userEvent.setup(), sent: { url: string; body: unknown }[] = [], base = fetcher.getMockImplementation()!
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => { if (init?.method !== 'DELETE') return base(url, init); sent.push({ url, body: JSON.parse(String(init.body)) }); return reply() })
    history.replaceState(null, '', '/app/vessel-registry')
    render(<VesselRegistryWorkspace/>)
    const line = within((await screen.findByText('SYN-SHIP-01')).closest('tr')!)
    await user.click(line.getByRole('button', { name: /işlem/i }))
    expect(line.getAllByRole('listitem').map(i => i.querySelector('button')!.dataset.command)).toEqual(['view', 'edit', 'retire', 'delete'])
    await user.click(line.getByRole('button', { name: 'Sil' }))
    expect(screen.getByRole('alertdialog')).toHaveTextContent('Sentetik Ege')
    expect(sent).toHaveLength(0)
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].url).toMatch(new RegExp(`/vessels/${shipId}$`)); expect(sent[0].body).toEqual({ expectedVersion: 4 })
  }
  it('deletes an unused vessel with the expected version', async () => {
    await deleteFrom(() => json({ id: shipId }))
    expect(await screen.findByText(/SYN-SHIP-01 silindi/)).toBeInTheDocument()
  })
  it('explains a vessel that is in use and what to do instead', async () => {
    await deleteFrom(() => json({ code: 'resource_in_use' }, 409))
    expect(await screen.findByText(/kullanıldığı için silinemez|kullanımda olduğu için silinemez|silinemez/)).toBeInTheDocument()
  })
})
