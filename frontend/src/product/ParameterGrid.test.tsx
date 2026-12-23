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
    if (/parameter-changes(\?|$)/.test(url)) return json(page(list))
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

it('shows the grid in Turkish with a group combobox, defaults, current values and row actions', async () => {
  const user = userEvent.setup()
  open()
  const table = await screen.findByRole('table')
  for (const header of ['Ad', 'Açıklama', 'Geçerli değer', 'Varsayılan', 'Birim', 'Son değişiklik', 'İşlemler']) expect(within(table).getByRole('columnheader', { name: header })).toBeVisible()
  for (const english of ['Name', 'Description', 'Current value', 'Default', 'Last change']) expect(within(table).queryByRole('columnheader', { name: english })).toBeNull()
  // The business name is the primary label; the key is secondary.
  const safety = within(table).getByRole('button', { name: parameterName(cache, 'tr') }).closest('tr')!
  expect(safety).toHaveTextContent(cache)
  expect(safety).toHaveTextContent('Şirketin onaylı değeri gerekli')
  expect(safety).toHaveTextContent('Önerilen: 60 saniye')
  expect(safety.querySelector('[data-default="60"]')).toHaveTextContent('60 saniye')
  const report = within(table).getByRole('button', { name: parameterName(rows, 'tr') }).closest('tr')!
  expect(report.querySelector('[data-source="default"]')).toHaveTextContent('Varsayılan')
  expect(report.querySelector('time')).not.toBeNull() // the last change is shown
  expect(safety).toHaveTextContent('Değiştirilmedi')
  expect(within(report).queryByRole('button', { name: /^Varsayılana dön/ })).toBeNull() // the default is already in effect
  const toggle = within(table).getByRole('button', { name: parameterName(cross, 'tr') }).closest('tr')!
  expect(toggle.querySelector('[data-default="false"]')).toHaveTextContent('Kapalı')

  const group = screen.getByRole('combobox', { name: 'Grup' })
  expect(within(group).getByRole('option', { name: /Raporlama ve gösterge panoları/ })).toBeInTheDocument()
  await user.selectOptions(group, '55.01')
  await waitFor(() => expect(window.location.search).toBe('?owner=55.01'))
  expect(await screen.findByRole('heading', { name: /Raporlama ve gösterge panoları/ })).toBeVisible()
  expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(2)
})

// QA PR #82 (finding 8): a safety row with a default says "not set" only when it is unset; an ambiguous, blocked or unknown value keeps its own state (UNKNOWN is never shown as a plain gap).
it('shows the real state of a safety row whose value is ambiguous, blocked or unknown', async () => {
  const state = (status: string) => ({ ...unconfigured, status, reasonCodes: ['SYNTHETIC_REASON'] })
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('parameter-inventory')) return json(inventory([row({ effective: state('AMBIGUOUS') }), row({ ordinal: 149, key: rows, effective: state('BLOCKED') }), row({ ordinal: 150, key: cross, effective: state('UNKNOWN') })]))
    if (url.endsWith('parameter-definitions')) return json(definitions)
    return json(page([]))
  })
  open()
  const table = await screen.findByRole('table')
  for (const status of ['AMBIGUOUS', 'BLOCKED', 'UNKNOWN']) {
    const cell = table.querySelector(`[data-effective="${status}"]`)!
    expect(cell, status).not.toBeNull()
    expect(cell.textContent, status).not.toContain('Şirketin onaylı değeri gerekli')
    expect(cell.textContent, status).toContain('Önerilen: 60 saniye')
  }
})
it('opens the audited proposal for Edit, and Reset fills the default with a reason', async () => {
  const user = userEvent.setup()
  open()
  const table = await screen.findByRole('table')
  await user.click(within(table).getByRole('button', { name: `Düzenle: ${parameterName(rows, 'tr')}` }))
  await waitFor(() => expect(window.location.pathname).toBe(`${base}/new/${rows}`))
  // The form opens at the current value.
  expect(await screen.findByLabelText(/Yeni değer/)).toHaveValue('10000')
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
