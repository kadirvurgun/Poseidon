import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RegulatoryRegister } from './RegulatoryRegister'
import { blankContent, decodeDraft, decodeRevision, saveDraft } from './register-api'
import type { Draft } from './register-api'
import { decodeRequirement } from './requirement-api'
import { changeAppLanguage } from '../i18n'

const id = '10000000-0000-0000-0000-000000000001'
const source = '10000000-0000-0000-0000-000000000002'
const draft: Draft = { version: 19, canEdit: true, current: { id, kind: 'Source', revision: 1, savedAt: '2026-11-01T00:00:00Z', provenance: 'DeclaredUnverified', hash: 'A'.repeat(64), content: blankContent(), sourceId: null, sourceRevision: null, lifecycle: 'DRAFT' } }
const response = (body: unknown, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body }) as Response
const page = <T,>(items: T[]) => ({ items, offset: 0, limit: 25, hasMore: false })
const props = () => ({ kind: 'sources' as const, id, language: 'en' as const, csrf: 'synthetic-csrf', canWrite: true, offline: false, onDirty: vi.fn(), onSaving: vi.fn(), onNavigate: vi.fn() })
function mock(save: (init: RequestInit) => Promise<Response> = async () => response({ ...draft, version: 20, current: { ...draft.current, revision: 2 } })) {
  const fetch = vi.fn((url: string, init: RequestInit) => init?.method ? save(init) : Promise.resolve(response(url.includes('/history') ? page([draft.current]) : draft)))
  vi.stubGlobal('fetch', fetch); return fetch
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); history.replaceState(null, '', '/') })
// A saved record opens read-only; the row menu and its Edit button open the fields (`#edit`). Most cases below are about the open fields.
beforeEach(() => history.replaceState(null, '', `/app/sources/${id}#edit`))

describe('REG-SOURCE-DRAFT-01 authored component/transport tests; mocked transport only, NOT RUN', () => {
  it('retains exact frozen command bytes and editor nodes through Italian and updates the saved notice on return', async () => {
    let attempt = 0
    const fetch = mock(async () => ++attempt === 1 ? Promise.reject(new TypeError('synthetic transport loss')) : response({ ...draft, version: 20 }))
    const p = props(), user = userEvent.setup()
    const { rerender } = render(<RegulatoryRegister {...p} />)
    const state = await screen.findByLabelText('Title · State')
    await user.selectOptions(state, 'Known')
    const title = screen.getByLabelText('Title', { exact: true })
    await user.type(title, 'SYNTHETIC retained source')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await screen.findByRole('button', { name: 'Retry frozen command' })
    await changeAppLanguage('it', false)
    rerender(<RegulatoryRegister {...p} language="it" />)
    expect(state).toBeInTheDocument()
    expect(state).toHaveValue('Known')
    expect(title).toHaveValue('SYNTHETIC retained source')
    expect(title).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Riprova il comando congelato' }))
    expect(await screen.findByText('Bozza salvata. Non verificata.')).toBeVisible()
    const saves = fetch.mock.calls.filter(([, init]) => init?.method === 'PUT')
    expect(saves).toHaveLength(2)
    expect(saves[1][1].body).toBe(saves[0][1].body)
    expect(saves[1][1].headers).toEqual(saves[0][1].headers)
    await changeAppLanguage('en', false)
    rerender(<RegulatoryRegister {...p} language="en" />)
    expect(screen.getByText('Draft saved. Unverified.')).toBeVisible()
    expect(screen.queryByText('Bozza salvata. Non verificata.')).not.toBeInTheDocument()
  })

  it('keeps register navigation separate from the explicitly submitted draft command', async () => {
    history.replaceState(null, '', `/app/sources/${id}`)
    const fetch = mock(); const p = props(); const user = userEvent.setup()
    render(<RegulatoryRegister {...p} />)
    await screen.findByRole('button', { name: 'Edit' })
    const actions = screen.getByRole('group', { name: 'Draft actions' })
    const back = within(actions).getByRole('button', { name: 'Back to register' })
    back.focus(); await user.keyboard('{Enter}')
    expect(p.onNavigate).toHaveBeenCalledWith('/app/sources')
    expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
    await user.click(within(actions).getByRole('button', { name: 'Edit' })); await user.click(within(actions).getByRole('button', { name: 'Save draft' }))
    await screen.findByText('Draft saved. Unverified.')
    expect(fetch.mock.calls.filter(([, init]) => init?.method === 'PUT')).toHaveLength(1)
  })
  it('retains an unsaved new source before switching into lifecycle preparation', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => response(page([]))))
    const p = props(); render(<RegulatoryRegister {...p} id={null} />); const user = userEvent.setup()
    await screen.findByRole('button', { name: 'New draft' }); await user.click(screen.getByRole('button', { name: 'New draft' }))
    await user.selectOptions(await screen.findByLabelText('Title · State'), 'Known'); await user.type(screen.getByLabelText('Title', { exact: true }), 'FICTIONAL retained source')
    await user.click(screen.getByRole('button', { name: 'Lifecycle and applicability' })); await screen.findByRole('dialog')
    await user.click(screen.getByRole('button', { name: 'Keep editing' }))
    expect(screen.getByLabelText('Title', { exact: true })).toHaveValue('FICTIONAL retained source')
    expect(screen.queryByRole('region', { name: 'Lifecycle and applicability preparation' })).not.toBeInTheDocument()
  })
  it('saves incomplete explicit Unknown without inventing approval or fetching a declared locator', async () => {
    const fetch = mock(); const p = props(); render(<RegulatoryRegister {...p} />); const user = userEvent.setup()
    await screen.findByLabelText('Title · State'); await user.selectOptions(screen.getByLabelText('Title · State'), 'Unknown')
    await user.selectOptions(screen.getByLabelText('Source reference (text only) · State'), 'Known')
    await user.type(screen.getByLabelText('Source reference (text only)', { exact: true }), 'file:///declared-only')
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByText('Draft saved. Unverified.')
    const call = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!
    expect(JSON.parse(call[1].body as string)).toMatchObject({ expectedVersion: 19, content: { title: { state: 'Unknown', value: null } } })
    expect(fetch.mock.calls.every(([url]) => url.startsWith('/api/v1/'))).toBe(true)
    expect(screen.queryByRole('button', { name: /Approve|Activate|Verify/ })).not.toBeInTheDocument()
    expect(p.onDirty).toHaveBeenLastCalledWith(false)
  })
  it('freezes an uncertain command and retries identical bytes/key through a language change', async () => {
    let count = 0; const fetch = mock(async () => ++count === 1 ? Promise.reject(new TypeError('network')) : response({ ...draft, version: 20 }))
    const p = props(); const { rerender } = render(<RegulatoryRegister {...p} />); const user = userEvent.setup()
    await screen.findByLabelText('Title · State'); await user.selectOptions(screen.getByLabelText('Title · State'), 'Unknown')
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByRole('button', { name: 'Retry frozen command' })
    expect(screen.getByLabelText('Title · State')).toBeDisabled()
    rerender(<RegulatoryRegister {...p} language="tr" />); await user.click(screen.getByRole('button', { name: 'Sabit komutu tekrar dene' }))
    await screen.findByText('Taslak kaydedildi. Doğrulanmadı.')
    const saves = fetch.mock.calls.filter(([, init]) => init?.method === 'PUT'); expect(saves).toHaveLength(2)
    expect(saves[0][1].body).toBe(saves[1][1].body); expect(saves[0][1].headers).toEqual(saves[1][1].headers)
  })
  it('retains dirty values and frozen bytes/key after an ambiguous malformed successful save response', async () => {
    let saves = 0
    const fetch = mock(async () => response(++saves === 1 ? { ...draft, unexpected: true } : draft))
    const p = props(); render(<RegulatoryRegister {...p} />); const user = userEvent.setup()
    await screen.findByLabelText('Title · State')
    await user.selectOptions(screen.getByLabelText('Title · State'), 'Known')
    await user.type(screen.getByLabelText('Title', { exact: true }), 'Retained declaration')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const retry = await screen.findByRole('button', { name: 'Retry frozen command' })
    expect(screen.queryByText('Draft saved. Unverified.')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Title', { exact: true })).toHaveValue('Retained declaration')
    expect(screen.getByLabelText('Title', { exact: true })).toBeDisabled()
    expect(p.onDirty).toHaveBeenLastCalledWith(true)
    await user.click(retry); await screen.findByText('Draft saved. Unverified.')
    const commands = fetch.mock.calls.filter(([, init]) => init?.method === 'PUT')
    expect(commands).toHaveLength(2)
    expect(commands[1][1].body).toBe(commands[0][1].body)
    expect(commands[1][1].headers).toEqual(commands[0][1].headers)
  })
  it('retains dirty values through history failure, history retry, offline reconnect and conflict', async () => {
    let fail = true
    vi.stubGlobal('fetch', vi.fn((url: string, init: RequestInit) => Promise.resolve(response(init?.method ? { code: 'version_conflict' } : url.includes('history') ? fail ? {} : page([draft.current]) : draft, init?.method ? 409 : 200))))
    const p = props(); const { rerender } = render(<RegulatoryRegister {...p} />); const user = userEvent.setup()
    await screen.findByLabelText('Title · State'); await user.selectOptions(screen.getByLabelText('Title · State'), 'Known'); await user.type(screen.getByLabelText('Title', { exact: true }), 'Retained declaration')
    fail = false; await user.click(await screen.findByRole('button', { name: 'Retry history' })); await screen.findByText(/Revision 1 ·/, { selector: 'summary' })
    rerender(<RegulatoryRegister {...p} offline />); rerender(<RegulatoryRegister {...p} offline={false} />)
    await waitFor(() => expect(screen.getByLabelText('Title', { exact: true })).toHaveValue('Retained declaration'))
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByRole('button', { name: 'Reload saved draft' })
    expect(screen.getByLabelText('Title', { exact: true })).toHaveValue('Retained declaration'); expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Reload saved draft' })); expect(p.onNavigate).toHaveBeenCalledWith(`/app/sources/${id}`)
  })
  it('opens a saved draft read-only and edits it only after Edit', async () => {
    history.replaceState(null, '', `/app/sources/${id}`); mock(); render(<RegulatoryRegister {...props()} />)
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeVisible(); expect(screen.getAllByText('Title', { selector: 'dt' })[0]).toBeVisible(); expect(screen.queryByLabelText('Title · State')).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    expect(screen.getByLabelText('Title · State')).toBeEnabled(); expect(screen.getByRole('button', { name: 'Save draft' })).toBeEnabled()
  })
  it('asks before Cancel drops typed values and then shows the saved record again', async () => {
    const fetch = mock(); const user = userEvent.setup(); render(<RegulatoryRegister {...props()} />)
    await user.type(await screen.findByLabelText('Title', { exact: true }), 'FICTIONAL typed'); await user.click(screen.getByRole('button', { name: 'Cancel' }))
    await user.click(await screen.findByRole('button', { name: 'Keep editing' })); expect(screen.getByLabelText('Title', { exact: true })).toHaveValue('FICTIONAL typed')
    await user.click(screen.getByRole('button', { name: 'Cancel' })); await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: /Discard|Leave/ }))
    expect(screen.getByRole('button', { name: 'Edit' })).toBeVisible(); expect(screen.queryByLabelText('Title · State')).not.toBeInTheDocument()
    expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
  })
  it('lists drafts in the grid: Edit only where the server allows it, no removal', async () => {
    const locked = { ...draft, canEdit: false, current: { ...draft.current, id: source, content: { ...blankContent(), title: { state: 'Known', value: 'FICTIONAL locked' } } } }
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(response(page([{ ...draft, current: { ...draft.current, content: { ...blankContent(), title: { state: 'Known', value: 'FICTIONAL open' } } } }, locked])))))
    const p = props(); render(<RegulatoryRegister {...p} id={null} />)
    expect(await rowActions(await gridRow('FICTIONAL open'))).toEqual(['View', 'Edit'])
    await rowAction(await gridRow('FICTIONAL open'), 'Edit'); expect(p.onNavigate).toHaveBeenCalledWith(`/app/sources/${id}#edit`)
    expect(await rowActions(await gridRow('FICTIONAL locked'))).toEqual(['View'])
  })
  it('denies editing for a server read-only projection and exposes immutable history', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(url.includes('history') ? page([draft.current]) : { ...draft, canEdit: false }))))
    render(<RegulatoryRegister {...props()} />); await screen.findByRole('button', { name: 'Back to register' })
    expect(screen.queryByLabelText('Title · State')).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Immutable history' })).toBeVisible()
  })
  it.each([401, 403])('shows a %s response and retains declared edits without another write', async status => {
    mock(async () => response({}, status)); render(<RegulatoryRegister {...props()} />); const user = userEvent.setup()
    await screen.findByLabelText('Title · State'); await user.selectOptions(screen.getByLabelText('Title · State'), 'Unknown'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await screen.findByRole('alert'); expect(screen.getByLabelText('Title · State')).toHaveValue('Unknown'); expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
  })
  it('searches the tenant register and shows an honest empty result', async () => {
    const fetch = vi.fn(() => Promise.resolve(response(page([])))); vi.stubGlobal('fetch', fetch)
    render(<RegulatoryRegister {...props()} id={null} />); const user = userEvent.setup()
    await screen.findByText('No drafts found.'); await user.type(screen.getByPlaceholderText('Search drafts'), 'fictional')
    await waitFor(() => expect(fetch.mock.calls.length).toBe(2))
    expect((fetch.mock.calls as unknown as [string, RequestInit][])[1][0]).toContain('q=fictional')
  })
  it('pins a requirement to a selected immutable source revision instead of current source metadata', async () => {
    const requirement = { ...draft, current: { ...draft.current, kind: 'Requirement', sourceId: source, sourceRevision: 1 } }
    const sourceDraft = { ...draft, current: { ...draft.current, id: source, revision: 2 } }
    const sourceHistory = [sourceDraft.current, { ...sourceDraft.current, revision: 1, hash: 'B'.repeat(64) }]
    const fetch = vi.fn((url: string, init: RequestInit) => Promise.resolve(response(init?.method ? requirement : url.includes('source-drafts') ? url.includes('history') ? page(sourceHistory) : page([sourceDraft]) : url.includes('history') ? page([requirement.current]) : requirement)))
    vi.stubGlobal('fetch', fetch); render(<RegulatoryRegister {...props()} kind="requirements" />); const user = userEvent.setup()
    await screen.findByLabelText('Exact revision'); await waitFor(() => expect(screen.getByLabelText('Exact revision')).toHaveValue('1'))
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByText('Draft saved. Unverified.')
    expect(JSON.parse(fetch.mock.calls.find(([, init]) => init?.method)?.[1].body as string)).toMatchObject({ sourceId: source, sourceRevision: 1 })
  })
  it('labels source and revision selectors independently of their options while creating a requirement', async () => {
    const sourceDraft = { ...draft, current: { ...draft.current, id: source, revision: 2 } }
    const revisions = [sourceDraft.current, { ...sourceDraft.current, revision: 1 }]
    const requirement = { ...draft, current: { ...draft.current, kind: 'Requirement', sourceId: source, sourceRevision: 1 } }
    const fetch = vi.fn((url: string, init: RequestInit) => Promise.resolve(response(init?.method ? requirement : url.includes('source-drafts') ? url.includes('history') ? page(revisions) : page([sourceDraft]) : page([]))))
    vi.stubGlobal('fetch', fetch); render(<RegulatoryRegister {...props()} kind="requirements" id={null} />); const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New draft' }))
    await screen.findByRole('option', { name: source })
    await user.selectOptions(screen.getByRole('combobox', { name: 'Source draft' }), source)
    await screen.findByRole('option', { name: /^1 ·/ })
    await user.selectOptions(screen.getByRole('combobox', { name: 'Exact revision' }), '1')
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByText('Draft saved. Unverified.')
    expect(JSON.parse(fetch.mock.calls.find(([, init]) => init?.method)?.[1].body as string)).toMatchObject({ sourceId: source, sourceRevision: 1 })
  })
  it.each([
    { ...draft, version: 1.5 }, { ...draft, current: { ...draft.current, lifecycle: 'InForce' } },
    { ...draft, current: { ...draft.current, sourceId: source, sourceRevision: 1 } },
    { ...draft, current: { ...draft.current, content: { ...blankContent(), observedAt: { state: 'Known', value: 'yesterday' } } } },
  ])('rejects invalid current contracts safely', value => { expect(() => decodeDraft(value, 'sources')).toThrow('Request failed (502)') })
  it('validates every immutable history field and uses same-origin command transport', async () => {
    expect(() => decodeRevision({ ...draft.current, provenance: 'Verified' }, 'sources')).toThrow()
    const fetch = vi.fn(() => Promise.resolve(response(draft))); vi.stubGlobal('fetch', fetch)
    await saveDraft('sources', id, '{"expectedVersion":19}', 'synthetic-csrf', 'synthetic-command-key', new AbortController().signal)
    expect(fetch).toHaveBeenCalledWith(`/api/v1/source-drafts/${id}`, expect.objectContaining({ credentials: 'same-origin', method: 'PUT', body: '{"expectedVersion":19}', headers: expect.objectContaining({ 'X-CSRF-TOKEN': 'synthetic-csrf', 'Idempotency-Key': 'synthetic-command-key' }) }))
  })
  // S3-WPA / DEV-026: server-derived requirement lifecycle; mocked transport only.
  const rule = '10000000-0000-0000-0000-000000000003'
  const projection = { id, revision: 2, version: 19, lifecycle: 'DRAFT', lifecycleBasis: 'NO_QUALIFIED_RULE', savedAt: '2026-11-01T00:00:00Z', provenance: 'DeclaredUnverified',
    hash: 'C'.repeat(64), content: blankContent(), sourceId: source, sourceRevision: 1,
    qualifications: [{ ruleId: rule, ruleRevision: 1, qualificationRevision: 2, requirementRevision: 1, state: 'IN_FORCE', lifecycle: 'IN_FORCE', current: false, savedAt: '2026-10-01T00:00:00Z' }] }
  const mixed = [{ ...projection.qualifications[0], requirementRevision: 2, current: true },
    { ...projection.qualifications[0], ruleId: '10000000-0000-0000-0000-000000000004', requirementRevision: 2, state: 'DRAFT', lifecycle: 'DRAFT', current: true }]
  it('shows the new requirement revision as a draft while the prior in-force revision stays visible', async () => {
    const requirement = { ...draft, current: { ...draft.current, kind: 'Requirement', revision: 2, sourceId: source, sourceRevision: 1 } }
    const fetch = vi.fn((url: string) => Promise.resolve(response(url.includes('/requirements/') ? projection : url.includes('source-drafts') ? page([]) : url.includes('history') ? page([requirement.current]) : requirement)))
    vi.stubGlobal('fetch', fetch); render(<RegulatoryRegister {...props()} kind="requirements" />)
    expect(await screen.findByText('Recorded lifecycle: Draft · Revision 2')).toBeVisible()
    expect(await screen.findByText(new RegExp(`^In force · Revision 1 · ${rule} / 1 ·`))).toBeVisible()
    expect(fetch.mock.calls.some(([url]) => url === `/api/v1/requirements/${id}`)).toBe(true)
  })
  it('shows Unavailable rather than an assumed draft when the lifecycle projection fails', async () => {
    const requirement = { ...draft, current: { ...draft.current, kind: 'Requirement', sourceId: source, sourceRevision: 1 } }
    const fetch = vi.fn((url: string) => Promise.resolve(url.includes('/requirements/') ? response({ code: 'service_unavailable' }, 503) : response(url.includes('source-drafts') ? page([]) : url.includes('history') ? page([requirement.current]) : requirement)))
    vi.stubGlobal('fetch', fetch); render(<RegulatoryRegister {...props()} kind="requirements" />)
    expect(await screen.findByText('Recorded lifecycle: Unavailable')).toBeVisible()
    expect(screen.queryByText(/^Recorded lifecycle: Draft/)).not.toBeInTheDocument()
  })
  it.each([
    { ...projection, lifecycle: 'READY' },
    { ...projection, lifecycle: 'IN_FORCE' },
    { ...projection, lifecycleBasis: 'RECORDED_QUALIFICATION' },
    { ...projection, qualifications: [{ ...projection.qualifications[0], current: true }] },
    { ...projection, qualifications: [{ ...projection.qualifications[0], state: 'UNKNOWN' }] },
    { ...projection, extra: true },
    // MIXED needs at least two distinct current lifecycle terms and a derived value.
    { ...projection, lifecycle: 'IN_FORCE', lifecycleBasis: 'MIXED_QUALIFICATION_STATES', qualifications: [{ ...projection.qualifications[0], requirementRevision: 2, current: true }] },
    { ...projection, lifecycle: 'UNAVAILABLE', lifecycleBasis: 'MIXED_QUALIFICATION_STATES', qualifications: mixed },
    // RECORDED cannot hide disagreeing rules.
    { ...projection, lifecycle: 'IN_FORCE', lifecycleBasis: 'RECORDED_QUALIFICATION', qualifications: mixed },
    // LIMIT is UNAVAILABLE and carries no partial rule set.
    { ...projection, lifecycle: 'IN_FORCE', lifecycleBasis: 'QUALIFICATION_LIMIT_EXCEEDED', qualifications: [] },
    { ...projection, lifecycle: 'UNAVAILABLE', lifecycleBasis: 'QUALIFICATION_LIMIT_EXCEEDED' },
  ])('rejects lifecycle projections the server contract cannot produce', value => { expect(() => decodeRequirement(value)).toThrow('Request failed (502)') })
  it.each([
    ['MIXED_QUALIFICATION_STATES', 'IN_FORCE', () => mixed, 'Bound rules record different lifecycle states. The shown value is a software precedence; expert review is required.'],
    ['QUALIFICATION_LIMIT_EXCEEDED', 'UNAVAILABLE', () => [], 'More rules are bound than this view can carry; no lifecycle is derived from a partial set.'],
  ] as const)('shows the %s review basis next to the lifecycle', async (lifecycleBasis, lifecycle, qualifications, note) => {
    const requirement = { ...draft, current: { ...draft.current, kind: 'Requirement', revision: 2, sourceId: source, sourceRevision: 1 } }
    const value = { ...projection, lifecycle, lifecycleBasis, qualifications: qualifications() }
    expect(decodeRequirement(value).lifecycleBasis).toBe(lifecycleBasis)
    const fetch = vi.fn((url: string) => Promise.resolve(response(url.includes('/requirements/') ? value : url.includes('source-drafts') ? page([]) : url.includes('history') ? page([requirement.current]) : requirement)))
    vi.stubGlobal('fetch', fetch); render(<RegulatoryRegister {...props()} kind="requirements" />)
    expect(await screen.findByText(note)).toBeVisible()
  })
})

// PO6-D (PO UAT 23.12.2026 "Filtre, sıralama ve sayfalama yok"): the draft list reads every page and the grid sorts, filters and pages it.
describe('PO6-D draft grid', () => {
  const named = (n: number, title: string, kind: 'Source' | 'Requirement' = 'Source'): Draft => ({ ...draft, current: { ...draft.current, kind, id: `10000000-0000-0000-0000-${String(100 + n).padStart(12, '0')}`, content: { ...blankContent(), [kind === 'Source' ? 'title' : 'instrument']: { state: 'Known', value: title } } } })
  it.each(['sources', 'requirements'] as const)('offers sort, Filter and the page navigator for %s', async kind => {
    const k = kind === 'sources' ? 'Source' : 'Requirement', first = Array.from({ length: 25 }, (_, n) => named(n, `FICTIONAL source ${String(n).padStart(2, '0')}`, k)), second = [named(30, 'FICTIONAL source 30', k)]
    const fetch = vi.fn(async (url: string) => response(url.includes('offset=25') ? { items: second, offset: 25, limit: 25, hasMore: false } : { items: first, offset: 0, limit: 25, hasMore: true }))
    vi.stubGlobal('fetch', fetch); history.replaceState(null, '', `/app/${kind}`)
    render(<RegulatoryRegister {...props()} kind={kind} id={null} />)
    await waitFor(() => expect(document.querySelectorAll('tr[data-row-key]')).toHaveLength(25))
    expect(fetch.mock.calls.map(([url]) => String(url)).filter(u => !u.includes('/history')).some(u => u.includes('offset=25'))).toBe(true)
    expect(document.querySelectorAll('.entity-grid__sort').length).toBeGreaterThanOrEqual(4)
    expect(document.querySelector('.entity-grid__filter-toggle')).not.toBeNull()
    const pager = screen.getByRole('navigation', { name: 'Pages' })
    expect(pager).toHaveTextContent('Page 1 of 2')
    await userEvent.setup().click(within(pager).getByRole('button', { name: 'Next' }))
    expect(document.querySelectorAll('tr[data-row-key]')).toHaveLength(1)
  })
})
