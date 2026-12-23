import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { ParameterWorkspace } from './ParameterWorkspace'
import { decodeChange, decodeInventory } from './parameter-api'
import { catalogued, formatDefault, groupLabel, groupOf, parameterDescription, parameterName } from './parameter-catalog'
import { filterGrid } from './ParameterGrid'
import { changeAppLanguage } from '../i18n'
import { rowAction, rowMenu } from './list-grid.test-helper'

// PO6-D: a planned change is a grid row; its state badge carries the revision id.
const planRow = (id: string) => waitFor(() => { const badge = document.querySelector(`[data-plan="${id}"]`); expect(badge).not.toBeNull(); return badge!.closest('tr') as HTMLElement })

// UXF-03 (PO UAT 21.12.2026): parameter grid with a group combobox, Turkish names/descriptions, defaults, edit/reset, and a
// working change calendar (New / View / Edit / Delete). Synthetic identities and values only.
const actorId = '44444444-4444-4444-8444-444444444444', otherId = '22222222-2222-4222-8222-222222222222', tenantId = '55555555-5555-4555-8555-555555555555'
const changeId = '11111111-1111-4111-8111-111111111111', pendingId = '33333333-3333-4333-8333-333333333333', approvedId = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-01T08:00:00Z', later = '2027-01-15T08:00:00Z', base = '/app/tenant-configuration'
const cache = 'regulatory.cache.max_age_seconds', rows = 'rpt.export.rows', cross = 'hr.team.cross_company.enabled'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const unconfigured = { status: 'UNCONFIGURED', value: null, sourceScope: null, sourceVersion: null, selectedFrom: null, fallbackUsed: false, positiveUseAllowed: false,
  reasonCodes: ['NO_APPROVED_VALUE_AT_SCOPE', 'PRODUCT_DEFAULT_NOT_DEPLOYMENT_ACCEPTED'] }
const resolvedDefault = (value: unknown) => ({ status: 'RESOLVED', value, sourceScope: 'GLOBAL', sourceVersion: null, selectedFrom: null, fallbackUsed: true, positiveUseAllowed: false,
  reasonCodes: ['NO_APPROVED_VALUE_AT_SCOPE', 'APPROVED_PRODUCT_DEFAULT', 'OWNER_VERIFICATION_REQUIRED_FOR_POSITIVE_USE'] })
const row = (patch: Record<string, unknown> = {}) => ({ ordinal: 148, key: cache, classification: 'PARAMETER', ownerDomain: '60.03', ownerDocument: '60.03_Synthetic.docx',
  sourceLocator: 'paragraph:2496', risk: 'SAFETY', valueType: 'INTEGER', unit: 'SECOND', minimum: '1', maximum: '60', allowedScopes: ['TENANT'], requiredSelectors: [],
  fallback: 'APPROVED_DEFAULT', sourceDefault: '60', status: 'IMPLEMENTED', writable: true, managedAt: null, effectiveState: 'EVALUATED', effective: unconfigured,
  lastChangedAt: null, pendingChangeId: null, ...patch })
const exportRows = row({ ordinal: 20, key: rows, ownerDomain: '55.01', ownerDocument: '55.01_Synthetic.docx', risk: 'HIGH', unit: 'COUNT', minimum: '1', maximum: '100000',
  allowedScopes: ['GLOBAL', 'TENANT'], sourceDefault: '10000', effective: resolvedDefault(10000), lastChangedAt: at })
const crossCompany = row({ ordinal: 3, key: cross, ownerDomain: '52.01', ownerDocument: '52.01_Synthetic.docx', risk: 'HIGH', valueType: 'BOOLEAN', unit: null, minimum: null,
  maximum: null, sourceDefault: 'false', effective: resolvedDefault(false) })
const inventory = (items = [crossCompany, exportRows, row()]) => ({ items, source: { path: 'synthetic/54.01.docx', sha256: 'a'.repeat(64) }, canResolve: true, canDraft: true,
  canApprove: true, canReject: true })
const revision = (patch: Record<string, unknown> = {}) => ({ id: pendingId, sequence: 2, definitionVersion: 1, valueMode: 'VALUE', value: 5000, effectiveFrom: later, effectiveTo: null,
  reason: 'Synthetic planned change', authorId: actorId, authoredAt: at, provenance: 'DeclaredUnverified', contentHash: 'b'.repeat(64), state: 'IN_REVIEW', decision: null, ...patch })
const approved = revision({ id: approvedId, sequence: 1, value: 8000, authorId: otherId, state: 'APPROVED', contentHash: 'c'.repeat(64),
  decision: { id: '77777777-7777-4777-8777-777777777777', outcome: 'APPROVED', deciderId: actorId, decidedAt: at, selectedFrom: later, reason: 'Synthetic decision reason' } })
const root = { id: changeId, key: rows, scopeKind: 'TENANT', scopeId: tenantId, applicability: {}, revision: 2, version: 9 }
const summary = (patch: Record<string, unknown> = {}) => ({ ...root, scopeLabel: null, pending: revision(), current: null, scheduled: [], ...patch })
const page = (items: unknown[]) => ({ items, offset: 0, limit: 25, hasMore: false, asOf: at })
const definitions = { items: [cache, rows, cross].map(key => ({ key, definitionVersion: 1, ownerVerification: 'OWNER_ADAPTER_NOT_REGISTERED', runtimeStatus: 'FOUNDATION_REGISTERED_OWNER_ADAPTER_NOT_REGISTERED' })) }

const fetcher = vi.fn()
let posts: { url: string; init: RequestInit }[] = [], list: unknown[], detail: unknown
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  posts = []; list = []; detail = { ...root, pendingRevisionId: pendingId, revisions: [revision()] }
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') { posts.push({ url, init }); return json({ changeId, revisionId: pendingId, state: url.endsWith('withdraw') ? 'WITHDRAWN' : 'IN_REVIEW', version: 10 }) }
    if (url.endsWith('parameter-inventory')) return json(inventory())
    if (url.endsWith('parameter-definitions')) return json(definitions)
    if (url.includes('effective-parameters?')) { const asked = new URL(url, 'http://local').searchParams.get('key')!; return json({ requestedKey: asked, key: asked, aliasOf: null, definitionVersion: 1, mode: 'CURRENT', effectiveAt: at, knownAt: at,
      scopeKind: 'TENANT', scopeId: tenantId, valueClass: 'PARAMETER', valueMode: null, sourceRevisionId: null, sourceScopeId: null, contentHash: null,
      ownerVerification: 'OWNER_ADAPTER_NOT_REGISTERED', applicabilityHash: 'd'.repeat(64), ...resolvedDefault(10000) }) }
    if (url.endsWith(`parameter-changes/${changeId}`)) return json(detail)
    // An exact context read (key + scope) answers only the roots of that key, like the server.
    if (/parameter-changes(\?|$)/.test(url)) { const p = new URL(url, 'http://local').searchParams
      return json(page(p.get('scopeKind') ? (list as { key: string }[]).filter(i => i.key === p.get('key')) : list)) }
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path = '') => { history.replaceState(null, '', base + path); return render(<ParameterWorkspace/>) }

it('names every one of the 354 source definitions in Turkish and English and never only by its key', () => {
  const contract = JSON.parse(readFileSync(resolve(process.cwd(), '../contracts/parameters.v1.json'), 'utf8')) as { inventory: { key: string; ownerDomain: string }[] }
  expect(contract.inventory).toHaveLength(354)
  for (const { key, ownerDomain } of contract.inventory) {
    expect(catalogued(key), key).toBe(true)
    for (const lang of ['tr', 'en'] as const) {
      expect(parameterName(key, lang), key).not.toBe(key)
      expect(parameterName(key, lang).length, key).toBeGreaterThan(2)
      expect(parameterDescription(key, lang).length, key).toBeGreaterThan(10)
      expect(groupLabel(groupOf({ ownerDomain }), lang), ownerDomain).not.toMatch(/^\d\d\.\d\d$/)
    }
  }
})

it('formats defaults as a person reads them', () => {
  expect(formatDefault('60', 'SECOND', 'tr', { on: 'Açık', off: 'Kapalı' })).toBe('60 saniye')
  expect(formatDefault('false', null, 'tr', { on: 'Açık', off: 'Kapalı' })).toBe('Kapalı')
  expect(formatDefault(null, 'SECOND', 'tr', { on: 'Açık', off: 'Kapalı' })).toBe('')
  const items = decodeInventory(inventory()).items
  // The search reads the business name in the reader's language, not only the key.
  const name = parameterName(cache, 'tr')
  expect(filterGrid(items, { q: name.slice(0, 12), owner: '', risk: '', kind: '', status: '', offset: 0 }, 'tr').map(i => i.key)).toContain(cache)
  expect(filterGrid(items, { q: '', owner: '55.01', risk: '', kind: '', status: '', offset: 0 }, 'tr').map(i => i.key)).toEqual([rows])
})

// PO6-B (PO UAT 23.12.2026): groups left, the settings of the chosen group right; one control per type, one state badge,
// the key and source under "Teknik ayrıntı", one sticky bar "Vazgeç · Onaya gönder" with the reason in that step.
it('PO6-B shows groups on the left and each setting with its control, one state badge and folded technical details', async () => {
  const user = userEvent.setup()
  open()
  const settings = await screen.findByTestId('parameter-settings')
  const groups = within(settings).getByRole('navigation', { name: 'Parametre grupları' })
  expect(within(groups).getByRole('button', { name: /Raporlama ve gösterge panoları/ })).toBeVisible()
  const safety = settings.querySelector(`[data-parameter="${cache}"]`) as HTMLElement
  // A number has its unit and the allowed range; an unset safety value says so and never shows a number.
  const input = within(safety).getByLabelText(parameterName(cache, 'tr'))
  expect(input).toHaveValue('')
  expect(safety).toHaveTextContent('İzin verilen: 1–60 saniye')
  expect(safety).toHaveTextContent('Önerilen: 60 saniye')
  expect(safety.querySelector('[data-setting-state]')).toHaveAttribute('data-setting-state', 'NOT_SET')
  expect(safety.querySelector('[data-setting-state]')).toHaveTextContent('Değer yok')
  // One state per row: the default in use is "Varsayılan", never "Uygulandı" or "Onaylandı ama etkinleştirilmedi".
  const report = settings.querySelector(`[data-parameter="${rows}"]`) as HTMLElement
  expect(within(report).getByLabelText(parameterName(rows, 'tr'))).toHaveValue('10000')
  expect(report.querySelectorAll('[data-setting-state]')).toHaveLength(1)
  expect(report.querySelector('[data-setting-state]')).toHaveTextContent('Varsayılan')
  expect(report).not.toHaveTextContent('Uygulandı')
  expect(report).not.toHaveTextContent('etkinleştirilmedi')
  // On/off is a switch named after the parameter.
  expect(within(settings.querySelector(`[data-parameter="${cross}"]`) as HTMLElement).getByRole('switch', { name: new RegExp(parameterName(cross, 'tr')) })).toHaveAttribute('aria-checked', 'false')
  // The technical key and the source hash are folded under "Teknik ayrıntı".
  const technical = report.querySelector('details.parameter-setting__technical') as HTMLDetailsElement
  expect(technical.open).toBe(false)
  expect(technical).toHaveTextContent(rows)
  expect(technical).toHaveTextContent('a'.repeat(64))
  expect(within(report).queryByText(rows, { selector: '.parameter-setting__text *' })).toBeNull()
  // A group is chosen in place: the address keeps it, nothing is reloaded.
  const reads = fetcher.mock.calls.filter(([url]) => String(url).endsWith('parameter-inventory')).length
  await user.click(within(groups).getByRole('button', { name: /Raporlama ve gösterge panoları/ }))
  expect(window.location.search).toBe('?owner=55.01')
  expect(settings.querySelectorAll('[data-parameter]')).toHaveLength(1)
  await user.type(within(settings).getByRole('searchbox'), 'zzz')
  expect(window.location.search).toBe('?q=zzz&owner=55.01')
  expect(within(settings).getByText('Bu grupta aramaya uyan ayar yok.')).toBeVisible()
  expect(fetcher.mock.calls.filter(([url]) => String(url).endsWith('parameter-inventory')).length).toBe(reads)
})

it('PO6-B hides settings that cannot be changed here until "Tümünü göster"', async () => {
  const user = userEvent.setup()
  const fixed = row({ ordinal: 7, key: 'common.list.default_limit', ownerDomain: '58.03', classification: 'INVARIANT', risk: null, writable: false, unit: 'COUNT', minimum: '25', maximum: '25', sourceDefault: '25',
    effective: { status: 'RESOLVED', value: 25, sourceScope: 'GLOBAL', sourceVersion: null, selectedFrom: null, fallbackUsed: false, positiveUseAllowed: true, reasonCodes: ['PRODUCT_INVARIANT'] } })
  const missing = row({ ordinal: 8, key: 'rpt.not_built', ownerDomain: '55.01', risk: 'HIGH', status: 'NOT_IMPLEMENTED', writable: false, effectiveState: 'NOT_IMPLEMENTED', effective: null })
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('parameter-inventory')) return json(inventory([row(), fixed, missing]))
    if (url.endsWith('parameter-definitions')) return json(definitions)
    return json(page([]))
  })
  open()
  const settings = await screen.findByTestId('parameter-settings')
  expect(settings.querySelectorAll('[data-parameter]')).toHaveLength(1)
  expect(settings).toHaveTextContent('Bu ekrandan değiştirilemeyen 2 ayar gizlendi.')
  await user.click(within(settings).getByRole('button', { name: 'Tümünü göster (3)' }))
  expect(window.location.search).toBe('?all=1')
  expect(settings.querySelectorAll('[data-parameter]')).toHaveLength(3)
  // A product invariant is "Sabit", never "Değiştirildi"; an unconnected module is not a value.
  expect(settings.querySelector('[data-parameter="common.list.default_limit"] [data-setting-state]')).toHaveAttribute('data-setting-state', 'READ_ONLY')
  expect(settings.querySelector('[data-parameter="rpt.not_built"] [data-setting-state]')).toHaveAttribute('data-setting-state', 'NOT_CONNECTED')
  expect(settings.querySelector('[data-parameter="rpt.not_built"] input')).toBeNull()
})

it('PO6-B shows the real state of a value that is ambiguous, blocked or unknown (never a positive state)', async () => {
  const state = (status: string) => ({ ...unconfigured, status, reasonCodes: ['SYNTHETIC_REASON'] })
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('parameter-inventory')) return json(inventory([row({ effective: state('AMBIGUOUS') }), row({ ordinal: 149, key: rows, effective: state('BLOCKED') }), row({ ordinal: 150, key: cross, valueType: 'BOOLEAN', unit: null, minimum: null, maximum: null, sourceDefault: 'false', effective: state('UNKNOWN') })]))
    if (url.endsWith('parameter-definitions')) return json(definitions)
    return json(page([]))
  })
  open()
  const settings = await screen.findByTestId('parameter-settings')
  for (const key of [cache, rows, cross]) {
    const badge = settings.querySelector(`[data-parameter="${key}"] [data-setting-state]`)!
    expect(badge, key).toHaveAttribute('data-setting-state', 'UNRESOLVED')
    expect(badge, key).toHaveAttribute('data-tone', 'warning')
    expect(badge.textContent, key).toBe('Değer belirlenemedi')
  }
  // QA PO6-B: a switch has no empty position, so an unknown on/off value is not drawn as "Kapalı"; it opens in the detailed form.
  const unknownSwitch = settings.querySelector(`[data-parameter="${cross}"]`) as HTMLElement
  expect(within(unknownSwitch).queryByRole('switch')).toBeNull()
  expect(within(unknownSwitch).getByRole('button', { name: 'Ayrıntılı düzenle' })).toBeEnabled()
})

it('PO6-B sends changed values for approval from one sticky bar, with the reason asked in that step', async () => {
  const user = userEvent.setup()
  list = [summary({ pending: null })]
  open()
  const settings = await screen.findByTestId('parameter-settings')
  expect(within(settings).queryByRole('region', { name: 'Gönderilmemiş değişiklikler' })).toBeNull()
  const input = within(settings).getByLabelText(parameterName(rows, 'tr'))
  await user.clear(input); await user.type(input, '20000')
  const toggle = within(settings).getByRole('switch', { name: new RegExp(parameterName(cross, 'tr')) })
  await user.click(toggle)
  const bar = within(settings).getByRole('region', { name: 'Gönderilmemiş değişiklikler' })
  expect(bar).toHaveTextContent('Değişiklik: 2')
  expect(settings.querySelector(`[data-parameter="${rows}"] [data-setting-state]`)).toHaveTextContent('Henüz gönderilmedi')
  await user.click(within(bar).getByRole('button', { name: 'Onaya gönder' }))
  const send = within(bar).getByRole('button', { name: 'Onaya gönder' })
  expect(send).toBeDisabled() // the reason comes first
  await user.type(within(bar).getByLabelText('Değişiklik gerekçesi'), 'Synthetic export limit change')
  await user.click(send)
  await waitFor(() => expect(posts).toHaveLength(2))
  const bodies = posts.map(p => JSON.parse(String(p.init.body)))
  expect(bodies).toEqual(expect.arrayContaining([
    { expectedVersion: 9, key: rows, definitionVersion: 1, scopeKind: 'TENANT', applicability: {}, valueMode: 'VALUE', value: 20000, effectiveFrom: null, effectiveTo: null, reason: 'Synthetic export limit change' },
    expect.objectContaining({ key: cross, value: true, reason: 'Synthetic export limit change' })]))
  for (const p of posts) {
    expect(p.url).toBe('/api/v1/parameter-changes')
    expect((p.init.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('synthetic-only')
  }
  expect(await within(settings).findByText(/Onaya gönderilen: 2/)).toBeVisible()
  expect(within(settings).queryByText('Değişiklik: 2')).toBeNull()
})

it('PO6-B keeps a change uncertain when the session cannot be read, and sends it on retry', async () => {
  const user = userEvent.setup()
  const base = fetcher.getMockImplementation()!
  let sessionDown = false
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => sessionDown && url.endsWith('auth/session') ? json({}, 503) : base(url, init))
  open()
  const settings = await screen.findByTestId('parameter-settings')
  const input = within(settings).getByLabelText(parameterName(rows, 'tr'))
  await user.clear(input); await user.type(input, '20000')
  const bar = within(settings).getByRole('region', { name: 'Gönderilmemiş değişiklikler' })
  await user.click(within(bar).getByRole('button', { name: 'Onaya gönder' }))
  await user.type(within(bar).getByLabelText('Değişiklik gerekçesi'), 'Synthetic export limit change')
  sessionDown = true
  await user.click(within(bar).getByRole('button', { name: 'Onaya gönder' }))
  const row = settings.querySelector(`[data-parameter="${rows}"]`) as HTMLElement
  expect(await within(row).findByText('Bu değişikliğin sonucu belirsiz. “Tekrar dene”yi kullanın.')).toHaveAttribute('data-outcome', 'uncertain')
  expect(posts).toHaveLength(0)
  sessionDown = false
  await user.click(within(bar).getByRole('button', { name: /Tekrar dene|Onaya gönder/ }))
  await waitFor(() => expect(posts).toHaveLength(1))
})

it('PO6-B keeps an out-of-range value on the row, names it and sends nothing', async () => {
  const user = userEvent.setup()
  open()
  const settings = await screen.findByTestId('parameter-settings')
  const input = within(settings).getByLabelText(parameterName(cache, 'tr'))
  await user.type(input, '99')
  expect(input).toHaveAttribute('aria-invalid', 'true')
  expect(within(settings).getByText('İzin verilen aralıkta bir tam sayı girin.')).toBeVisible()
  const bar = within(settings).getByRole('region', { name: 'Gönderilmemiş değişiklikler' })
  expect(within(bar).getByRole('button', { name: 'Onaya gönder' })).toBeDisabled()
  await user.click(within(bar).getByRole('button', { name: 'Vazgeç' }))
  expect(input).toHaveValue('')
  expect(posts).toHaveLength(0)
})

it('sends the default for approval when a safety parameter has no company value', async () => {
  const user = userEvent.setup()
  open(`/new/${cache}?reset=1`)
  expect(await screen.findByLabelText(/Yeni değer/)).toHaveValue('60')
  expect(screen.getByText(/Varsayılan değer forma yazıldı/)).toBeVisible()
  expect(screen.getByLabelText('Gerekçe (zorunlu)')).toHaveValue('Varsayılan değere dönülüyor.')
  await user.click(screen.getByRole('button', { name: 'Kontrol et' }))
  await user.click(await screen.findByRole('button', { name: 'Karara gönder' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body))).toMatchObject({ key: cache, valueMode: 'VALUE', value: 60, reason: 'Varsayılan değere dönülüyor.' })
})

it('uses a switch for an on/off parameter', async () => {
  const user = userEvent.setup()
  open(`/new/${cross}`)
  const toggle = await screen.findByRole('switch')
  expect(toggle).toHaveAttribute('aria-checked', 'false')
  await user.click(toggle)
  expect(toggle).toHaveAttribute('aria-checked', 'true')
})

it('lists planned changes with View / Edit / Delete; the author withdraws an own open proposal', async () => {
  const user = userEvent.setup()
  list = [summary(), summary({ id: '88888888-8888-4888-8888-888888888888', key: cache, pending: null, scheduled: [approved] })]
  open('/schedule')
  // PO6-D: the calendar is the standard grid; the row commands are in the row menu.
  const pending = await planRow(pendingId), scheduled = await planRow(approvedId)
  expect(pending).toHaveTextContent('Onay bekliyor')
  expect(scheduled).toHaveTextContent('Zamanlandı')
  expect(document.querySelector('[data-testid="parameter-schedule"] input[type="search"]')).not.toBeNull()
  // An approved plan is never withdrawn.
  expect(within(await rowMenu(scheduled)).getByRole('button', { name: 'Geri çek' })).toBeDisabled()
  await user.keyboard('{Escape}')
  await rowAction(pending, 'Geri çek')
  const panel = await screen.findByTestId('schedule-withdraw')
  const withdraw = within(panel).getByRole('button', { name: 'Geri çek' })
  expect(withdraw).toBeDisabled()
  await user.type(within(panel).getByLabelText(/Geri çekme gerekçesi/), 'Synthetic plan is no longer needed')
  await user.click(withdraw)
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/parameter-changes/${changeId}/commands/withdraw`)
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 9, revisionId: pendingId, reason: 'Synthetic plan is no longer needed' })
})

it('closes Edit and Delete of another person\u2019s open proposal', async () => {
  list = [summary({ pending: revision({ authorId: otherId }) })]
  open('/schedule')
  const menu = within(await rowMenu(await planRow(pendingId)))
  expect(menu.getByRole('button', { name: 'Düzenle' })).toBeDisabled()
  expect(menu.getByRole('button', { name: 'Geri çek' })).toBeDisabled()
  expect(menu.getByRole('button', { name: 'Görüntüle' })).toBeEnabled()
})

it('edits an own open proposal in place: the edited one replaces it', async () => {
  const user = userEvent.setup()
  list = [summary()]
  open(`/new/${rows}?change=${changeId}&revision=${pendingId}`)
  expect(await screen.findByText(/Karar bekleyen önerinizi düzenliyorsunuz/)).toBeVisible()
  const value = screen.getByLabelText(/Yeni değer/)
  expect(value).toHaveValue('5000')
  await user.clear(value); await user.type(value, '6000')
  await user.type(screen.getByLabelText('Gerekçe (zorunlu)'), 'Synthetic corrected plan')
  await user.click(screen.getByRole('button', { name: 'Kontrol et' }))
  await user.click(await screen.findByRole('button', { name: 'Karara gönder' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body))).toMatchObject({ expectedVersion: 9, key: rows, value: 6000, replacesRevisionId: pendingId })
})

it('creates a planned change from an empty calendar and asks for its start date', async () => {
  const user = userEvent.setup()
  open('/schedule')
  expect(await screen.findByText('Henüz planlanmış bir değişiklik yok.')).toBeVisible()
  await user.click(screen.getAllByRole('button', { name: 'Yeni planlı değişiklik' })[0])
  const panel = await screen.findByTestId('schedule-new')
  await user.selectOptions(within(panel).getByRole('combobox', { name: /Parametre/ }), rows)
  const value = await within(panel).findByLabelText(/Yeni değer/)
  await user.clear(value); await user.type(value, '7000')
  await user.type(within(panel).getByLabelText('Gerekçe (zorunlu)'), 'Synthetic planned export limit')
  await user.click(within(panel).getByRole('button', { name: 'Kontrol et' }))
  // Without a start date the form names the field and reads nothing.
  expect(within(panel).getByRole('link', { name: /^Başlangıç/ })).toBeInTheDocument()
  expect(posts).toHaveLength(0)
})

it('decodes a withdrawn revision only when its author withdrew it', () => {
  const withdrawn = { ...revision(), state: 'WITHDRAWN', decision: { id: '99999999-9999-4999-8999-999999999999', outcome: 'WITHDRAWN', deciderId: actorId, decidedAt: at,
    selectedFrom: null, reason: 'Synthetic withdrawal reason' } }
  expect(decodeChange({ ...root, pendingRevisionId: null, revisions: [withdrawn] }).revisions[0].state).toBe('WITHDRAWN')
  expect(() => decodeChange({ ...root, pendingRevisionId: null, revisions: [{ ...withdrawn, decision: { ...withdrawn.decision, deciderId: otherId } }] })).toThrow()
  expect(() => decodeChange({ ...root, pendingRevisionId: null, revisions: [{ ...approved, decision: { ...(approved.decision as unknown as Record<string, unknown>), deciderId: otherId } }] })).toThrow()
})
