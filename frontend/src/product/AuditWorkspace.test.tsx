import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { AuditWorkspace } from './AuditWorkspace'
import { auditCursorPage, auditPageCursor, changes, decodeAuditPage, decodeAuditRecord } from './audit-api'
import { locationPath, readLocation } from './workspace-location'
import { changeAppLanguage } from '../i18n'

const id = '10000000-0000-0000-0000-000000000001'
const vessel = '10000000-0000-0000-0000-000000000002'
const record = { id, occurredAt: '2026-11-01T00:00:00Z', actorReference: null, actorType: 'User', action: 'Modified', entityType: 'RegulatoryDraft', resourceId: vessel, vesselId: vessel, roleContext: null, capabilityContext: 'audit.read,directory.read', changeSummary: '[{"field":"ContentJson","before":null,"after":null,"evidence":"RevisionReference"}]', beforeVersion: 21, afterVersion: 22, beforeRevision: 1, afterRevision: 2, reasonStatus: 'NotRequiredForCommand', correlationId: null, metadataStatus: 'Recorded', revisionHref: `/api/v1/audit/${id}/revision`, entityCode: 'regulatory_draft', actorDisplay: 'UnknownUser' }
const page = { items: [record], total: 1, limit: 25, nextCursor: null }
const response = (value: unknown, status = 200) => ({ ok: status === 200, status, json: async () => value }) as Response
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

// Existing ActorResolver metadata from currently supported operational domains.
// These strings are observations, never client permission or authority grants.
const operationalCapabilities = [
  'operations.downtime.read', 'operations.downtime.write', 'workorder.read', 'workorder.write', 'workorder.release', 'workorder.execute', 'workorder.verify', 'workorder.close', 'spare.read', 'spare.write', 'requisition.propose', 'requisition.approve', 'defect.read', 'defect.write',
  'operations.fuel.read', 'operations.fuel.write', 'operations.port.read', 'operations.port.write',
  'certificate.verify.record', 'certificate.read', 'certificate.extract', 'certificate.write',
  'certificate.renewal.write', 'certificate.renewal.owner', 'certificate.renewal.verify', 'certificate.renewal.complete',
  'certificate.survey.plan', 'certificate.survey.review',
  'daily.noon.review', 'daily.deck.review', 'daily.engine.review', 'daily.noon.read', 'daily.noon.write',
  'daily.deck.read', 'daily.deck.write', 'daily.engine.read', 'daily.engine.write', 'system.health.read',
  'notification.evaluate', 'notification.read', 'notification.manage', 'notification.acknowledge', 'notification.preference.write',
].join(',')

it('opens exact audit history and immutable revision with current operational capability metadata', async () => {
  const current = { ...record, roleContext: vessel, capabilityContext: `audit.read,directory.read,${operationalCapabilities}` }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [current] } : current)))
  render(<AuditWorkspace language="en" selected={id} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByRole('heading', { name: 'Record details' })).toBeVisible()
  expect(screen.getByText(`${current.capabilityContext.split(',').length} permissions`)).toBeVisible()
  expect(screen.getByText(vessel, { selector: 'dd' })).toBeVisible()
  expect(screen.getByRole('link', { name: 'Open exact immutable revision' })).toHaveAttribute('href', record.revisionHref)
  expect(screen.getByText('21 → 22')).toBeVisible()
})

// PO6-C (PO UAT 23.12.2026): every column of the history sorts. QA-062 (UAT 29.12.2026): the correlation id is support detail, so its column
// starts hidden (column chooser); the record details still show it whole.
it('sorts every history column and hides the correlation id column by default', async () => {
  const correlated = { ...record, correlationId: '0123456789abcdef0123456789abcdef' }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [correlated] } : correlated)))
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={vi.fn()} />)
  const table = await screen.findByRole('table')
  expect(within(table).queryByText(correlated.correlationId)).toBeNull()
  const headers = screen.getAllByRole('columnheader').filter(h => !h.className.includes('entity-grid__'))
  expect(headers.length).toBeGreaterThanOrEqual(4)
  for (const header of headers) expect(header, header.textContent ?? '').toHaveAttribute('aria-sort')
  // QA-062 remainder (UAT 30.12.2026): the server sorts the whole history; the page no longer claims a sort within the page only.
  expect(screen.queryByText(/Sorting applies only to the records on this page/)).toBeNull()
})

// QA-062 remainder: a header asks the server for that order (sort/dir in the address, back to the first page); time keeps the address short.
it('asks the server to sort the whole history by the chosen column', async () => {
  const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => response(page)); vi.stubGlobal('fetch', fetch)
  const navigate = vi.fn(), user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} query={`vesselId=${vessel}`} allowed onNavigate={navigate} />)
  await screen.findByRole('table')
  await user.click(within(screen.getByRole('columnheader', { name: /Action/ })).getByRole('button'))
  const asked = new URLSearchParams(String(navigate.mock.calls.at(-1)?.[0]).split('?')[1])
  expect(asked.get('sort')).toBe('action'); expect(asked.get('vesselId')).toBe(vessel); expect(asked.has('cursor')).toBe(false)
  render(<AuditWorkspace language="en" selected={null} query="sort=actor&dir=asc" allowed onNavigate={vi.fn()} />)
  await waitFor(() => expect(fetch.mock.calls.some(c => String(c[0]).includes('sort=actor&dir=asc'))).toBe(true))
})

// m3: the person order groups the rows of one account (not a name order), and the screen says so.
it('says that the person order groups the records of one person', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(page)))
  render(<AuditWorkspace language="en" selected={null} query="sort=actor" allowed onNavigate={vi.fn()} />)
  expect(await screen.findByText(/Grouped by person: the records of one person come together; the groups are not in name order/)).toBeVisible()
})

// m4: an upper-case account id in the address is the same person: it is sent and compared lower-case, so the page opens.
it('accepts an upper-case person id in the address', async () => {
  const person = '10000000-0000-0000-0000-0000000000aa'
  const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url: string) =>
    response(url.includes('audit/people') ? { items: [], incomplete: false } : { ...page, items: [{ ...record, actorReference: person }] })); vi.stubGlobal('fetch', fetch)
  render(<AuditWorkspace language="en" selected={null} query={`actorId=${person.toUpperCase()}`} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByRole('table')).toBeVisible()
  expect(fetch.mock.calls.some(c => String(c[0]).includes(`actorId=${person}`))).toBe(true)
  expect(screen.queryByRole('alert')).toBeNull()
})

// m4: a page chosen by number counts its position in the current page size; a page deeper than the server cap is a clear refusal.
it('counts the page position in the current page size and explains a page beyond the cap', async () => {
  expect(auditPageCursor('638000000000000000~p0', 3, 50)).toBe('638000000000000000~p100')
  expect(auditPageCursor('638000000000000000~p0', 3, 10)).toBe('638000000000000000~p20')
  expect(auditCursorPage('638000000000000000~p100', 50)).toBe(3)
  expect(auditPageCursor(null, 2, 25)).toBeNull()
  vi.stubGlobal('fetch', vi.fn(async () => response({ code: 'audit_page_too_deep' }, 400)))
  render(<AuditWorkspace language="en" selected={null} query="sort=action&cursor=638000000000000000~p10025" allowed onNavigate={vi.fn()} />)
  expect(await screen.findByText(/at most 10,000 records can be skipped/)).toBeVisible()
})

// QA-062 remainder: the person filter finds people by part of the name (server name rights) and sends the chosen account id.
it('filters by a person chosen from the name search', async () => {
  const person = '10000000-0000-0000-0000-0000000000aa'
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('audit/people') ? { items: [{ accountId: person, displayName: 'Ayşe Kaptan' }], incomplete: false } : url.includes('?') ? page : record)))
  const navigate = vi.fn(), user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={navigate} />)
  await screen.findByRole('table')
  await user.type(screen.getByRole('searchbox', { name: 'Search by name (at least 2 characters)' }), 'Ay')
  const picker = screen.getByRole('combobox', { name: 'Person' })
  await waitFor(() => expect(within(picker).getByRole('option', { name: 'Ayşe Kaptan' })).toBeInTheDocument())
  await user.selectOptions(picker, person)
  await user.click(screen.getByRole('button', { name: 'Apply filters' }))
  expect(navigate).toHaveBeenCalledWith(`/app/audit?actorId=${person}`)
})

// UAT2 T37: an unknown token withholds that one record (never shown, never opened), not the whole history.
it('withholds only the record whose operational context includes an unknown token', async () => {
  const invalid = { ...record, id: vessel, capabilityContext: `${operationalCapabilities},notification.external-admin`, revisionHref: null }
  const fetch = vi.fn(async (url: string) => response(url.includes('?') ? { ...page, total: 2, items: [record, invalid] } : invalid))
  vi.stubGlobal('fetch', fetch)
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByText(/1 records on this page arrived in a form this screen does not recognise/)).toBeVisible()
  expect(screen.getAllByRole('row')).toHaveLength(2)
  expect(screen.queryByText(invalid.capabilityContext)).not.toBeInTheDocument()
  expect(fetch.mock.calls.some(([url]) => url === `/api/v1/audit/${vessel}`)).toBe(false)
})

it('still refuses to open the detail of a record outside the closed vocabulary', async () => {
  const invalid = { ...record, id: vessel, capabilityContext: `${operationalCapabilities},notification.external-admin`, revisionHref: null }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [record] } : invalid)))
  render(<AuditWorkspace language="en" selected={vessel} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByRole('alert')).toHaveTextContent('History is unavailable.')
  expect(screen.queryByRole('heading', { name: 'Record details' })).not.toBeInTheDocument()
})

it('renders honest TR/EN details, withheld values, resource versions and exact authorized revision link', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? page : record)))
  const navigate = vi.fn(); const user = userEvent.setup()
  const view = render(<AuditWorkspace language="tr" selected={id} allowed onNavigate={navigate} />)
  expect(await screen.findByRole('heading', { name: 'Kayıt ayrıntıları' })).toBeVisible()
  expect(screen.getByText('21 → 22')).toBeVisible()
  expect(screen.getByRole('link', { name: 'Değişmez revizyonu aç' })).toHaveAttribute('href', record.revisionHref)
  view.rerender(<AuditWorkspace language="en" selected={id} allowed onNavigate={navigate} />)
  expect(screen.getByText('Historical reason unavailable')).toBeVisible()
  const close = screen.getByRole('button', { name: 'Close' }); close.focus(); await user.keyboard('{Enter}')
  expect(navigate).toHaveBeenCalledWith('/app/audit')
})
it('does not fetch or expose records without trusted capability', () => {
  const fetch = vi.fn(); vi.stubGlobal('fetch', fetch)
  render(<AuditWorkspace language="en" selected={id} allowed={false} onNavigate={vi.fn()} />)
  expect(screen.getByRole('alert')).toHaveTextContent('Audit permission is required.')
  expect(fetch).not.toHaveBeenCalled()
})
it.each([401, 403, 404, 503])('clears results on failure %s and retries without stale detail', async status => {
  const fetch = vi.fn().mockResolvedValueOnce(response({}, status)).mockResolvedValue(response(page)); vi.stubGlobal('fetch', fetch)
  const user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByRole('alert')).toBeVisible()
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Retry' }))
  expect(await screen.findByRole('table')).toBeVisible()
})
it('distinguishes empty authorized history and missing historical values', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [], total: 0 } : { ...record, actorReference: null, roleContext: null, capabilityContext: null, changeSummary: null, beforeVersion: null, afterVersion: null, beforeRevision: null, afterRevision: null, revisionHref: null, reasonStatus: null, metadataStatus: 'HistoricalMetadataUnavailable' })))
  render(<AuditWorkspace language="en" selected={id} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByText('No authorized records match these filters.')).toBeVisible()
  expect(screen.getByText('Historical values are unavailable.')).toBeVisible()
  expect(screen.getByText('Historical reason unavailable')).toBeVisible()
  expect(screen.queryByRole('link')).not.toBeInTheDocument()
})
// QA-062: vessel filter as a choice of readable vessels, and a server-side date range carried in the address.
it('offers the readable vessels and a date range as filters', async () => {
  const fleet = { items: [{ id: vessel, companyId: id, code: 'FIC-01', name: 'FICTIONAL Aurora', kind: 'Ship', version: 1, canEdit: false, status: 'Active' }], offset: 0, limit: 25, hasMore: false }
  const fetch = vi.fn(async (url: string) => response(url.includes('vessels?') ? fleet : page))
  vi.stubGlobal('fetch', fetch)
  const navigate = vi.fn(), user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={navigate} />)
  await screen.findByRole('table')
  const choice = await screen.findByRole('combobox', { name: 'Vessel ID' })
  expect(within(choice).getByRole('option', { name: 'FICTIONAL Aurora' })).toBeInTheDocument()
  await user.selectOptions(choice, vessel)
  await user.type(screen.getByLabelText('From date'), '2026-11-01')
  await user.type(screen.getByLabelText('To date'), '2026-11-30')
  await user.click(screen.getByRole('button', { name: 'Apply filters' }))
  expect(navigate).toHaveBeenCalledWith(`/app/audit?vesselId=${vessel}&from=2026-11-01&to=2026-11-30`)
})
it('keeps filters and selected record in shareable URL context and clears cursor on filter changes', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(page)))
  const navigate = vi.fn(); const user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} query={`vesselId=${vessel}&cursor=old`} allowed onNavigate={navigate} />)
  await screen.findByRole('table')
  expect(screen.getByLabelText('Vessel ID')).toHaveValue(vessel)
  await user.selectOptions(screen.getByLabelText('Action'), 'Modified')
  await user.click(screen.getByRole('button', { name: 'Apply filters' }))
  expect(navigate).toHaveBeenCalledWith(`/app/audit?vesselId=${vessel}&action=Modified`)
  const path = `/app/audit/${id}?vesselId=${vessel}&action=Modified`
  expect(locationPath(readLocation(path))).toBe(path)
})
it('submits filters from the keyboard while Clear remains an independent navigation action', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(page)))
  const navigate = vi.fn(), user = userEvent.setup()
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={navigate} />)
  await screen.findByRole('table')
  await user.type(screen.getByLabelText('Vessel ID'), vessel)
  await user.keyboard('{Enter}')
  expect(navigate).toHaveBeenCalledExactlyOnceWith(`/app/audit?vesselId=${vessel}`)
  navigate.mockClear()
  await user.click(screen.getByRole('button', { name: 'Clear filters' }))
  expect(navigate).toHaveBeenCalledExactlyOnceWith('/app/audit')
})
it('discards late response after permission revocation', async () => {
  let resolve!: (v: Response) => void
  vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(r => { resolve = r })))
  const view = render(<AuditWorkspace language="en" selected={null} allowed onNavigate={vi.fn()} />)
  view.rerender(<AuditWorkspace language="en" selected={null} allowed={false} onNavigate={vi.fn()} />)
  resolve(response(page))
  await waitFor(() => expect(screen.getByRole('alert')).toBeVisible())
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
})
it.each([
  { ...record, actorReference: 'personal@example.invalid' },
  { ...record, actorType: ['User'] },
  { ...record, action: ['Modified'] },
  { ...record, metadataStatus: ['Recorded'] },
  { ...record, revisionHref: 'https://outside.example/export' },
  { ...record, id: id + '\n' },
  { ...record, roleContext: null, capabilityContext: 'external-admin' },
  { ...record, payload: 'unexpected body' },
  { ...record, changeSummary: '[{"field":"AccessToken","before":null,"after":"secret","evidence":"Allowlisted"}]' },
  { ...record, changeSummary: '[{"field":"Name","before":null,"after":"unexpected text","evidence":"Allowlisted"}]' },
  { ...record, afterVersion: 4294967296 },
  { ...record, afterRevision: 1.5 },
  { ...record, occurredAt: '2026-02-30T00:00:00Z' },
])('rejects invalid or sensitive runtime audit DTO %j', value => {
  expect(() => decodeAuditRecord(value)).toThrow()
})
it('rejects count/page inconsistency, duplicate rows and unsafe cursors', () => {
  for (const value of [{ ...page, total: 0 }, { ...page, items: [record, record] }, { ...page, limit: 100 }, { ...page, nextCursor: 'arbitrary' }])
    expect(() => decodeAuditPage(value, 25)).toThrow()
})
it.each(['\n', '\r', '\u2028', '\u2029', '\r\n'])('rejects complete numeric-string suffix %j in audit change evidence', suffix => {
  for (const field of ['GrossTonnage', 'BollardPullTonnes', 'Revision']) {
    expect(() => changes(JSON.stringify([{ field, before: null, after: '12' + suffix, evidence: 'Allowlisted' }]))).toThrow()
    expect(changes(JSON.stringify([{ field, before: null, after: '12', evidence: 'Allowlisted' }]))).toHaveLength(1)
  }
})
it('rejects arrays, objects and coercible values at every wire enum and role boundary', () => {
  for (const [field, value] of [['actorType', 'User'], ['action', 'Modified'], ['metadataStatus', 'Recorded']]) {
    for (const invalid of [[value], { toString: () => value }, { value }, null, 1]) expect(() => decodeAuditRecord({ ...record, [field]: invalid })).toThrow()
  }
  for (const evidence of [['Allowlisted'], { value: 'Allowlisted' }, 1])
    expect(() => changes(JSON.stringify([{ field: 'Revision', before: null, after: '1', evidence }]))).toThrow()
  for (const roleContext of [['operator'], 'directory.write', vessel + '\n', `${vessel},${vessel}`])
    expect(() => decodeAuditRecord({ ...record, roleContext })).toThrow()
  expect(decodeAuditRecord({ ...record, roleContext: vessel }).roleContext).toBe(vessel)
})

it.each([
  ['tr', 'Added', 'Oluşturuldu'], ['tr', 'Modified', 'Güncellendi'], ['tr', 'Deleted', 'Silindi'],
  ['en', 'Added', 'Created'], ['de', 'Added', 'Erstellt'],
] as const)('shows the %s label for the server audit action %s in the history table', async (language, action, label) => {
  // Additional locales are lazy catalogs: load the one under test, then restore the default TR runtime.
  await changeAppLanguage(language, false)
  try {
    vi.stubGlobal('fetch', vi.fn(async () => response({ ...page, items: [{ ...record, action }] })))
    render(<AuditWorkspace language={language} selected={null} allowed onNavigate={vi.fn()} />)
    const table = await screen.findByRole('table')
    const cells = table.querySelectorAll('tbody td')
    expect(cells[2]).toHaveTextContent(label)
    expect(cells[2]).not.toHaveTextContent(new RegExp(`^${action}$`))
  } finally { await changeAppLanguage('tr', false) }
})

it('U-15: lists local Turkish time, a localized object label and the actor kind without raw ids or the correlation id', async () => {
  const row = { ...record, actorReference: '10000000-0000-4000-8000-000000000009', actorDisplay: 'TenantUser', correlationId: 'b'.repeat(32), occurredAt: '2026-12-05T19:04:00Z' }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [row] } : row)))
  render(<AuditWorkspace language="tr" selected={null} allowed onNavigate={vi.fn()} />)
  const table = await screen.findByRole('table')
  expect(within(table).getByRole('columnheader', { name: 'Kişi' })).toBeVisible()
  // QA-062: the correlation id is support detail: no column by default (column chooser and record details keep it).
  expect(within(table).queryByRole('columnheader', { name: 'Korelasyon kimliği' })).toBeNull()
  expect(within(table).getByText('05.12.2026 22:04 TSİ')).toBeVisible()
  expect(within(table).getByRole('button', { name: 'Mevzuat taslağı' })).toBeVisible()
  expect(within(table).getByText('Kayıtlı kullanıcı')).toBeVisible()
  expect(within(table).queryByText('b'.repeat(32))).toBeNull()
  expect(table).not.toHaveTextContent(row.actorReference)
  expect(table).not.toHaveTextContent(vessel)
  expect(table).not.toHaveTextContent('RegulatoryDraft')
  expect(table).not.toHaveTextContent('2026-12-05T19:04:00Z')
})

it('U-15: a record without a known person is an unknown user, never a raw reference', async () => {
  const row = { ...record, actorReference: '10000000-0000-4000-8000-000000000009', actorDisplay: 'UnknownUser' }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('?') ? { ...page, items: [row] } : row)))
  render(<AuditWorkspace language="tr" selected={id} allowed onNavigate={vi.fn()} />)
  expect(await screen.findByRole('heading', { name: 'Kayıt ayrıntıları' })).toBeVisible()
  expect(screen.getAllByText('Bilinmeyen kullanıcı').length).toBeGreaterThan(0)
  expect(screen.queryByText(row.actorReference)).not.toBeInTheDocument()
})

// PO6-D (PO UAT 23.12.2026 "Filtre, sıralama ve sayfalama yok; kimlikler kesiliyor"): sort, column filters and the page navigator; the whole correlation id with a copy button.
it('PO6-D: sorts, filters and pages the history without the support-only correlation id column', async () => {
  const rows = Array.from({ length: 30 }, (_, n) => ({ ...record, id: `10000000-0000-0000-0000-${String(100 + n).padStart(12, '0')}`, correlationId: n === 0 ? 'c'.repeat(32) : null, revisionHref: `/api/v1/audit/10000000-0000-0000-0000-${String(100 + n).padStart(12, '0')}/revision`, occurredAt: `2026-11-${String(1 + (n % 28)).padStart(2, '0')}T00:00:00Z` }))
  const cursor = `${'1'.repeat(18)}~${'2'.repeat(18)}~${rows[24].id}`
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.includes('cursor=') ? { items: rows.slice(25), total: 30, limit: 25, nextCursor: null } : { items: rows.slice(0, 25), total: 30, limit: 25, nextCursor: cursor })))
  // userEvent.setup() puts its own clipboard in place, so the stub comes after it.
  const user = userEvent.setup()
  const writeText = vi.fn(async () => undefined); Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
  const navigate = vi.fn()
  render(<AuditWorkspace language="en" selected={null} allowed onNavigate={navigate} />)
  await waitFor(() => expect(document.querySelectorAll('tr[data-row-key]')).toHaveLength(25))
  expect(document.querySelectorAll('.entity-grid__sort').length).toBeGreaterThanOrEqual(4)
  const pager = screen.getByRole('navigation', { name: 'Pages' })
  expect(pager).toHaveTextContent('Page 1 of 2')
  expect(screen.queryByText('c'.repeat(32))).toBeNull()
  expect(writeText).not.toHaveBeenCalled()
  // The next page is a server page under the cutoff of the first read (QA-062: pages stay one consistent list for every sort).
  await user.click(within(pager).getByRole('button', { name: 'Next' }))
  expect(navigate).toHaveBeenCalledWith(`/app/audit?cursor=${'1'.repeat(18)}%7Ep25`)
})
