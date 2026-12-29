import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ParameterWorkspace, filterInventory, readParameterRoute } from './ParameterWorkspace'
import { decodeChange, decodeEffective, decodeInventory, inheritAllowed, parseInteger, revisionRefValid } from './parameter-api'
import { changeAppLanguage } from '../i18n'
import { gridRow, gridRows, rowAction } from './list-grid.test-helper'
import { parameterName } from './parameter-catalog'

// 54.01 CFG-S01..S07 screens. Synthetic identities and values only; no approval, activation or consumer report is fabricated.
const actorId = '44444444-4444-4444-8444-444444444444', otherId = '22222222-2222-4222-8222-222222222222', tenantId = '55555555-5555-4555-8555-555555555555'
const changeId = '11111111-1111-4111-8111-111111111111', pendingId = '33333333-3333-4333-8333-333333333333', approvedId = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-01T08:00:00Z', key = 'regulatory.cache.max_age_seconds', base = '/app/tenant-configuration'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const unconfigured = { status: 'UNCONFIGURED', value: null, sourceScope: null, sourceVersion: null, selectedFrom: null, fallbackUsed: false, positiveUseAllowed: false,
  reasonCodes: ['NO_APPROVED_VALUE_AT_SCOPE', 'PRODUCT_DEFAULT_NOT_DEPLOYMENT_ACCEPTED'] }
const row = (patch: Record<string, unknown> = {}) => ({ ordinal: 148, key, classification: 'PARAMETER', ownerDomain: '60.03', ownerDocument: '60.03_Synthetic.docx', sourceLocator: 'paragraph:2496',
  risk: 'SAFETY', valueType: 'INTEGER', unit: 'SECOND', minimum: '1', maximum: '60', allowedScopes: ['TENANT'], requiredSelectors: [], fallback: 'APPROVED_DEFAULT', sourceDefault: '60',
  status: 'IMPLEMENTED', writable: true, managedAt: null, effectiveState: 'EVALUATED', effective: unconfigured, ...patch })
const absent = row({ ordinal: 1, key: 'rpt.not_built', ownerDomain: '55.01', ownerDocument: '55.01_Synthetic.docx', risk: 'HIGH', status: 'NOT_IMPLEMENTED', writable: false,
  effectiveState: 'NOT_IMPLEMENTED', effective: null })
const invite = row({ ordinal: 227, key: 'account.invite_hours', ownerDomain: '52.02', ownerDocument: '52.02_Synthetic.docx', risk: 'HIGH', status: 'OWNER_SCREEN', writable: false,
  managedAt: '/app/user-admin', effectiveState: 'OWNER_SCREEN', effective: null })
const inventory = (patch: Record<string, unknown> = {}) => ({ items: [absent, row(), invite], source: { path: 'synthetic/54.01.docx', sha256: 'a'.repeat(64) }, canResolve: true, canDraft: true,
  canApprove: true, canReject: true, ...patch })
const revision = (patch: Record<string, unknown> = {}) => ({ id: pendingId, sequence: 2, definitionVersion: 1, valueMode: 'VALUE', value: 45, effectiveFrom: at, effectiveTo: null,
  reason: 'Synthetic proposal reason', authorId: otherId, authoredAt: at, provenance: 'DeclaredUnverified', contentHash: 'b'.repeat(64), state: 'IN_REVIEW', decision: null, ...patch })
const approved = revision({ id: approvedId, sequence: 1, value: 30, state: 'APPROVED', contentHash: 'c'.repeat(64),
  decision: { id: '77777777-7777-4777-8777-777777777777', outcome: 'APPROVED', deciderId: actorId, decidedAt: at, selectedFrom: at, reason: 'Synthetic decision reason' } })
const root = { id: changeId, key, scopeKind: 'TENANT', scopeId: tenantId, applicability: {}, revision: 2, version: 9 }
const change = (patch: Record<string, unknown> = {}) => ({ ...root, pendingRevisionId: pendingId, revisions: [approved, revision()], ...patch })
const summary = (patch: Record<string, unknown> = {}) => ({ ...root, scopeLabel: null, pending: revision(), current: approved, scheduled: [], ...patch })
const page = (items: unknown[]) => ({ items, offset: 0, limit: 25, hasMore: false, asOf: at })
const effective = (patch: Record<string, unknown> = {}) => ({ requestedKey: key, key, aliasOf: null, definitionVersion: 1, mode: 'CURRENT', effectiveAt: at, knownAt: at, scopeKind: 'TENANT',
  scopeId: tenantId, valueClass: 'SETTING', valueMode: null, sourceRevisionId: null, sourceScopeId: null, contentHash: null, ownerVerification: 'OWNER_ADAPTER_NOT_REGISTERED',
  applicabilityHash: 'd'.repeat(64), ...unconfigured, ...patch })

const content = { title: 'Synthetic closing rule', basis: 'Synthetic company document', items: [{ key: 'Q-1', text: 'Synthetic question', area: null, required: true, allowNotApplicable: false }], acceptableAreas: [], validityMinutes: null, requireDeparture: true, minimumPresent: null,
  requiredInputs: [], mandates: [], chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null }
const companyRule = (patch: Record<string, unknown> = {}) => ({ id: changeId, kind: 'VOYAGE_CLOSURE_RULE', revision: 1, version: 5, state: 'DRAFT', content, hash: 'E'.repeat(64), missing: [], actorId: otherId, savedAt: at, provenance: 'SyntheticUnverified',
  approvedBy: null, approvedAt: null, approvalReason: null, endedAt: null, endReason: null, canEdit: true, canApprove: true, canWithdraw: true, ...patch })
const ruleList = (item: unknown) => ({ items: [item], people: [], roles: ['master'], canDraft: true, canApprove: true , copilot: { provider: 'TEST_EXTRACT', models: [], defaultModel: null } })
let rules: unknown = null
const fetcher = vi.fn()
let posts: { url: string; init: RequestInit }[] = [], inventoryReply: () => Response, detail: unknown, list: unknown[], postReply: () => Response
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  posts = []; inventoryReply = () => json(inventory()); detail = change(); list = [summary()]
  postReply = () => json({ changeId, revisionId: pendingId, state: 'IN_REVIEW', version: 1 })
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') { posts.push({ url, init }); return postReply() }
    if (url.endsWith('company-rules')) return json(rules)
    if (url.endsWith('parameter-inventory')) return inventoryReply()
    if (url.endsWith('parameter-definitions')) return json({ items: [{ key, definitionVersion: 1, ownerVerification: 'OWNER_ADAPTER_NOT_REGISTERED', runtimeStatus: 'FOUNDATION_REGISTERED_OWNER_ADAPTER_NOT_REGISTERED' }] })
    if (url.includes('effective-parameters?')) return json(effective())
    if (url.endsWith(`parameter-changes/${changeId}`)) return json(detail)
    if (/parameter-changes(\?|$)/.test(url)) return json(page(list))
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path = '') => { history.replaceState(null, '', base + path); return render(<ParameterWorkspace/>) }

it('rejects contract shapes that would make a missing value look usable', () => {
  expect(decodeInventory(inventory()).items).toHaveLength(3)
  expect(() => decodeInventory(inventory({ items: [{ ...absent, writable: true }] }))).toThrow()
  expect(() => decodeInventory(inventory({ items: [{ ...absent, effective: unconfigured, effectiveState: 'EVALUATED' }] }))).toThrow()
  expect(() => decodeInventory(inventory({ items: [row({ effective: { ...unconfigured, value: 0 } })] }))).toThrow() // UNCONFIGURED never carries a number
  expect(() => decodeInventory(inventory({ items: [row({ effective: { ...unconfigured, positiveUseAllowed: true } })] }))).toThrow()
  expect(() => decodeInventory(inventory({ items: [row(), row()] }))).toThrow()
  expect(() => decodeEffective(effective({ status: 'RESOLVED', value: 30, mode: 'HISTORICAL', positiveUseAllowed: true }))).toThrow()
  expect(() => decodeChange(change({ pendingRevisionId: null }))).toThrow()
  expect(() => decodeChange(change({ revisions: [{ ...approved, authorId: actorId }, revision()] }))).toThrow() // nobody decided their own proposal
  expect(() => decodeChange(change(), otherId)).toThrow()
})

it('parses typed values without guessing', () => {
  expect(parseInteger('30', '1', '60')).toBe(30)
  for (const bad of ['', '0', '61', '3.5', '1e1', '030', '3 0']) expect(parseInteger(bad, '1', '60')).toBeNull()
  const ref = { ownerDomain: '60.01', objectType: 'SyntheticPolicy', objectId: changeId, revisionId: pendingId, contentHash: 'a'.repeat(64) }
  expect(revisionRefValid(ref)).toBe(true)
  expect(revisionRefValid({ ...ref, contentHash: 'A'.repeat(64) })).toBe(false)
  const [item] = decodeInventory(inventory({ items: [row({ allowedScopes: ['COMPANY', 'VESSEL'] })] })).items
  expect(inheritAllowed(item, 'VESSEL')).toBe(true)
  expect(inheritAllowed(item, 'COMPANY')).toBe(false)
})

it('reads only closed routes', () => {
  expect(readParameterRoute(`${base}?q=cache&risk=SAFETY&status=IMPLEMENTED&offset=25`)).toMatchObject({ view: 'inventory', invalid: false, query: { q: 'cache', risk: 'SAFETY', offset: 25 } })
  expect(readParameterRoute(`${base}/definitions/${key}`)).toMatchObject({ view: 'definition', key, invalid: false })
  expect(readParameterRoute(`${base}/new/${key}?change=${changeId}&revision=${approvedId}`)).toMatchObject({ view: 'new', change: changeId, invalid: false })
  expect(readParameterRoute(`${base}/changes/${changeId}`)).toMatchObject({ view: 'change', id: changeId, invalid: false })
  for (const view of ['schedule', 'registry', 'consumers', 'rules']) expect(readParameterRoute(`${base}/${view}`)).toMatchObject({ view, invalid: false })
  expect(readParameterRoute(`${base}/new/${key}?reset=1`)).toMatchObject({ view: 'new', reset: true, invalid: false })
  for (const bad of ['?risk=LOW', '?tenantId=1', '?q=a&q=b', '/definitions/..%2F', `/new/${key}?change=${changeId}`, `/new/${key}?reset=2`, `/new/${key}?reset=1&change=${changeId}&revision=${approvedId}`, '/changes/1', '/changes?all=2', '/unknown', '/registry?x=1', '?offset=-1'])
    expect(readParameterRoute(base + bad).invalid, bad).toBe(true)
  const items = decodeInventory(inventory()).items, none = { q: '', owner: '', risk: '', kind: '', status: '', offset: 0 }
  expect(filterInventory(items, { ...none, q: 'CACHE' }).map(i => i.key)).toEqual([key])
  expect(filterInventory(items, { ...none, owner: '55.01', status: 'NOT_IMPLEMENTED' }).map(i => i.key)).toEqual(['rpt.not_built'])
  expect(filterInventory(items, { ...none, risk: 'SAFETY', kind: 'ALIAS' })).toEqual([])
})

it('lists the changeable settings first; an unconfigured or unimplemented one shows no number and no ready state', async () => {
  const user = userEvent.setup()
  open()
  const settings = await screen.findByTestId('parameter-settings')
  expect(settings.querySelectorAll('[data-parameter]')).toHaveLength(1)
  const built = settings.querySelector(`[data-parameter="${key}"]`)!
  expect(built.querySelector('[data-setting-state="NOT_SET"]')).not.toBeNull()
  expect(built.querySelector('input')).toHaveValue('')
  // PO6-B: the settings that cannot be changed here are hidden until "Show all".
  await user.click(within(settings).getByRole('button', { name: 'Show all (3)' }))
  const missing = settings.querySelector('[data-parameter="rpt.not_built"]')!, owner = settings.querySelector('[data-parameter="account.invite_hours"]') as HTMLElement
  // UXF-03: an unimplemented definition shows its labelled default and that it applies once the module is connected.
  expect(missing).toHaveTextContent('Applies once the module is connected')
  expect(missing.querySelector('[data-setting-state="NOT_CONNECTED"]')).not.toBeNull()
  expect(within(owner).getByRole('button', { name: 'Managed on its own screen' })).toBeEnabled()
  expect(owner.querySelector('[data-setting-state="ELSEWHERE"]')).not.toBeNull()
})

it('keeps an unimplemented definition read only, also on a direct draft link', async () => {
  const view = open('/definitions/rpt.not_built')
  expect(await screen.findByText(/no product feature reads it/)).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Propose a value' })).toBeNull()
  view.unmount()
  open('/new/rpt.not_built')
  expect(await screen.findByRole('alert')).toHaveAttribute('data-state', 'not-editable')
  expect(screen.queryByRole('textbox', { name: /Reason/ })).toBeNull()
})

it('sends a checked proposal once with CSRF, idempotency key and the exact record version', async () => {
  const user = userEvent.setup()
  list = [summary({ pending: null })]
  open(`/new/${key}`)
  await user.type(await screen.findByLabelText(/New value/), '45')
  const check = screen.getByRole('button', { name: 'Check' })
  // DESIGN-07: Check stays open; a press without a reason names it, reads nothing, and the bar is the shared sticky one.
  expect(screen.getByRole('group', { name: 'Propose a value: Actions' })).toHaveClass('record-form-actions--sticky')
  await user.click(check)
  expect(within(screen.getByRole('group', { name: 'Fix 1 field' })).getByRole('link', { name: /^Reason: / })).toBeInTheDocument()
  expect(screen.getByLabelText('Reason (required)')).toHaveAttribute('aria-invalid', 'true')
  expect(screen.queryByRole('region', { name: 'Compare before sending' })).toBeNull()
  await user.type(screen.getByLabelText('Reason (required)'), 'Synthetic change reason')
  expect(screen.queryByRole('button', { name: 'Send for decision' })).toBeNull()
  await user.click(check)
  const send = await screen.findByRole('button', { name: 'Send for decision' })
  expect(screen.getByText(/Impact analysis is not configured/)).toBeVisible()
  await user.click(send)
  await waitFor(() => expect(posts).toHaveLength(1))
  const headers = posts[0].init.headers as Record<string, string>
  expect(posts[0].url).toBe('/api/v1/parameter-changes')
  expect(headers['X-CSRF-TOKEN']).toBe('synthetic-only')
  expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 9, key, definitionVersion: 1, scopeKind: 'TENANT', applicability: {}, valueMode: 'VALUE', value: 45,
    effectiveFrom: null, effectiveTo: null, reason: 'Synthetic change reason' })
  await waitFor(() => expect(window.location.pathname).toBe(`${base}/changes/${changeId}`))
})

it('drops the comparison when the form changes and blocks a second waiting proposal', async () => {
  const user = userEvent.setup()
  open(`/new/${key}`)
  await user.type(await screen.findByLabelText(/New value/), '45')
  await user.type(screen.getByLabelText('Reason (required)'), 'Synthetic change reason')
  await user.click(screen.getByRole('button', { name: 'Check' }))
  expect(await screen.findByText(/already waiting/)).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Send for decision' })).toBeNull()
  await user.type(screen.getByLabelText('Reason (required)'), ' edited')
  expect(screen.queryByText(/already waiting/)).toBeNull()
  expect(posts).toHaveLength(0)
})

it('keeps the same idempotency key when an uncertain outcome is retried', async () => {
  const user = userEvent.setup()
  open(`/changes/${changeId}`)
  await user.type(await screen.findByLabelText('Decision reason (required)'), 'Synthetic independent decision')
  postReply = () => json({}, 503)
  await user.click(screen.getByRole('button', { name: 'Reject' }))
  await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Reject' }))
  await user.click(await screen.findByRole('button', { name: 'Retry' }))
  await waitFor(() => expect(posts).toHaveLength(2))
  const keys = posts.map(p => (p.init.headers as Record<string, string>)['Idempotency-Key'])
  expect(keys[0]).toBe(keys[1])
})

it('lets an independent person decide the exact pending revision', async () => {
  const user = userEvent.setup()
  open(`/changes/${changeId}`)
  const approve = await screen.findByRole('button', { name: 'Approve' })
  // DESIGN-07: Approve without a reason names the reason and opens no confirmation.
  await user.click(approve)
  expect(screen.queryByRole('alertdialog')).toBeNull()
  expect(within(screen.getByRole('group', { name: 'Fix 1 field' })).getByRole('link', { name: /^Decision reason: / })).toBeInTheDocument()
  expect(screen.getByRole('group', { name: 'Decision: Actions' })).toHaveClass('record-form-actions--sticky')
  await user.type(screen.getByLabelText('Decision reason (required)'), 'Synthetic independent decision')
  await user.click(approve)
  // UAT2-DEFS: an approval is confirmed in place before anything is sent.
  expect(posts).toHaveLength(0)
  await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Approve' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/parameter-changes/${changeId}/commands/approve`)
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 9, revisionId: pendingId, reason: 'Synthetic independent decision' })
})

it('closes the decision for the proposer, for synthetic fixtures and without decision rights', async () => {
  const user = userEvent.setup()
  detail = change({ revisions: [approved, revision({ authorId: actorId })] }); list = [summary({ pending: revision({ authorId: actorId }) })]
  let view = open(`/changes/${changeId}`)
  expect(await screen.findByText(/Another authorized person must decide/)).toBeVisible()
  // The proposer sees no decision controls at all.
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'Reject' })).toBeNull()
  view.unmount()

  const fixture = revision({ authorId: '00000000-0000-0000-0000-000000000000', provenance: 'SyntheticFixture' })
  detail = change({ revisions: [approved, fixture] }); list = [summary({ pending: fixture })]
  view = open(`/changes/${changeId}`)
  await user.type(await screen.findByLabelText('Decision reason (required)'), 'Synthetic independent decision')
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
  expect(screen.getByRole('button', { name: 'Reject' })).toBeEnabled()
  view.unmount()

  inventoryReply = () => json(inventory({ canApprove: false, canReject: false }))
  open(`/changes/${changeId}`)
  expect(await screen.findByText('You are not authorized to decide proposals.')).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
})

it('shows the immutable history and offers an old value only as a new proposal', async () => {
  const user = userEvent.setup()
  detail = change({ pendingRevisionId: null, revisions: [approved] }); list = [summary({ pending: null })]
  open(`/changes/${changeId}`)
  const history = await screen.findByRole('region', { name: 'History' })
  expect(history).toHaveTextContent('c'.repeat(64))
  expect(history).toHaveTextContent('Synthetic decision reason')
  await user.click(within(history).getByRole('button', { name: 'Propose this value again' }))
  expect(window.location.pathname + window.location.search).toBe(`${base}/new/${key}?change=${changeId}&revision=${approvedId}`)
  expect(await screen.findByLabelText(/New value/)).toHaveValue('30')
  expect(screen.getByLabelText('Reason (required)')).toHaveValue('') // neither the old reason nor the old approval is carried over
  expect(posts).toHaveLength(0)
})

it('shows a guiding empty change calendar and the consumer facts instead of drawing healthy data', async () => {
  list = []
  const view = open('/schedule')
  // UXF-03: the calendar lists open and approved future changes and offers a new planned change.
  expect(await screen.findByText('No change is planned yet.')).toBeVisible()
  expect(screen.getAllByRole('button', { name: 'New planned change' }).length).toBeGreaterThan(0)
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('parameter-changes?state=PLANNED'))).toBe(true)
  view.unmount()
  // UXF-06: the usage tab reads real usage counts (UsageHealthPanel.test.tsx); it no longer draws unknown parameter heartbeats.
  const consumers = open('/consumers')
  const usage = await screen.findByTestId('usage-health')
  expect(usage.querySelector('[data-heartbeat]')).toBeNull()
  expect(await within(usage).findByRole('alert')).toHaveTextContent('Usage could not be read.')
  consumers.unmount()
  // U-20: a value kept on its owner record is listed with the screen where it is entered and applied (now under the system definitions).
  open('/registry')
  const owned = await screen.findByTestId('owner-applied'); expect(owned.querySelector('[data-owner-applied="account.invite_hours"]')).not.toBeNull()
  expect(owned.querySelector('[data-owner-applied="rpt.not_built"]')).toBeNull()
  expect(within(owned).getByRole('button', { name: 'Open the owner page' })).toBeVisible()
})

it('shows a closed page without permission', async () => {
  inventoryReply = () => json({ code: 'permission_denied' }, 403)
  open()
  expect(await screen.findByText('You are not authorized to view parameters.')).toBeVisible()
  expect(screen.queryByRole('table')).toBeNull()
})

it('approves the company rule of another person with its exact version and content', async () => {
  rules = ruleList(companyRule()); open('/rules'); const user = userEvent.setup()
  // UXF-04: the company rules are a grid of revisions; a row opens the page of that revision.
  await user.dblClick((await screen.findByText('Synthetic closing rule')).closest('tr')!)
  const card = within(await screen.findByTestId('company-rule-detail')); expect(card.getByText(/complete and awaits approval/)).toBeInTheDocument(); expect(card.getByText(/Fictional example for testing/)).toBeInTheDocument()
  const approve = card.getByRole('button', { name: 'Approve as company rule' }); expect(approve).toBeDisabled()
  await user.type(card.getByLabelText('Reason (at least 10 characters)'), 'Synthetic approval reason'); await user.click(approve)
  await waitFor(() => expect(posts).toHaveLength(1)); expect(posts[0].url).toMatch(new RegExp(`company-rules/${changeId}/decision$`))
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 5, contentHash: 'E'.repeat(64), decision: 'APPROVE', reason: 'Synthetic approval reason' })
})

it('lets nobody approve the own version, names the open points and saves an unanswered field as open', async () => {
  rules = ruleList(companyRule({ canApprove: false, canWithdraw: false })); const first = open('/rules')
  fireEvent.doubleClick((await screen.findByText('Synthetic closing rule')).closest('tr')!)
  expect(await screen.findByText(/You worked on this version/)).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Approve as company rule' })).toBeNull(); first.unmount()
  rules = ruleList(companyRule({ canApprove: false, missing: ['items'], content: { ...content, items: [] } })); open('/rules'); const user = userEvent.setup()
  await user.dblClick((await screen.findByText('Synthetic closing rule')).closest('tr')!)
  const detail = within(await screen.findByTestId('company-rule-detail')); expect(detail.getByText('No question is entered')).toBeInTheDocument(); expect(detail.getByText(/has missing fields/)).toBeInTheDocument()
  await user.click(detail.getByRole('button', { name: 'Edit draft' }))
  const card = within(await screen.findByTestId('company-rule-form'))
  await user.click(card.getByRole('button', { name: 'Add question' })); await user.type(card.getByLabelText('Question'), 'Synthetic new question'); await user.click(card.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body))).toMatchObject({ id: changeId, kind: 'VOYAGE_CLOSURE_RULE', expectedVersion: 5, content: { items: [{ key: 'Q-1', text: 'Synthetic new question', area: null, required: null, allowNotApplicable: null }] } })
})

it('refuses a company rule that calls itself approved by its own author', async () => {
  rules = ruleList(companyRule({ state: 'APPROVED', approvedBy: otherId, approvedAt: at, approvalReason: 'Synthetic', canEdit: false, canApprove: false })); open('/rules')
  expect((await screen.findAllByRole('alert')).length).toBeGreaterThan(0); expect(screen.queryByText('Synthetic closing rule')).toBeNull()
})

it('asks a measuring method for its own fields only and sends the chosen period', async () => {
  rules = { items: [], people: [], roles: [], canDraft: true, canApprove: false, copilot: { provider: 'TEST_EXTRACT', models: [], defaultModel: null } }; open('/rules'); const user = userEvent.setup()
  // UXF-04: an undefined type opens the "new rule" page with that type chosen.
  await user.dblClick(within(await screen.findByRole('table')).getByText('Method for the safety culture measures').closest('tr')!)
  const card = within(await screen.findByTestId('company-rule-new')); const form = card.getByRole('form')
  expect(within(form).queryByLabelText(/Required/)).toBeNull(); expect(within(form).getByText(/At least 10/)).toBeInTheDocument(); expect(within(form).queryByLabelText('External')).toBeNull()
  await user.type(within(form).getByLabelText('Fewest different reporters for a result'), '9'); expect(within(form).getByRole('button', { name: /^Save/ })).toBeDisabled()
  await user.clear(within(form).getByLabelText('Fewest different reporters for a result')); await user.type(within(form).getByLabelText('Fewest different reporters for a result'), '12')
  await user.selectOptions(within(form).getByLabelText('Length of a period (months)'), '3'); await user.click(within(form).getByLabelText('Near miss')); expect(within(form).getByRole('button', { name: /^Save/ })).toBeEnabled()
})

it('PO6-B opens the details of a setting and returns to the same group and search', async () => {
  const user = userEvent.setup()
  open('?owner=60.03&q=cache')
  const settings = await screen.findByTestId('parameter-settings')
  const row = settings.querySelector(`[data-parameter="${key}"]`) as HTMLElement
  await user.click(within(row).getByText('Technical details'))
  await user.click(within(row).getByRole('button', { name: 'History and all details' }))
  const drawer = await screen.findByTestId('parameter-drawer')
  // One state for the reader: no "Implemented" badge beside the value.
  expect(drawer.querySelector('[data-status]')).toBeNull()
  expect(drawer.querySelector('[data-setting-state="NOT_SET"]')).not.toBeNull()
  // QA-011: the record is its own page; "Back to list" returns to the same group and search.
  await user.click(within(drawer).getByRole('button', { name: /Back to list/ }))
  await waitFor(() => expect(window.location.search).toBe('?q=cache&owner=60.03'))
  expect(await screen.findByTestId('parameter-settings')).toBeInTheDocument()
  expect(screen.getByRole('searchbox')).toHaveValue('cache')
})

it('PO6-B: an approved company value reads "Changed"; the default in use never reads as an unactivated approval', async () => {
  const resolved = (fallbackUsed: boolean) => ({ status: 'RESOLVED', value: 30, sourceScope: fallbackUsed ? 'GLOBAL' : 'TENANT', sourceVersion: fallbackUsed ? null : 1, selectedFrom: null, fallbackUsed,
    positiveUseAllowed: false, reasonCodes: fallbackUsed ? ['APPROVED_PRODUCT_DEFAULT'] : ['APPROVED_NOT_ACTIVATED'] })
  inventoryReply = () => json(inventory({ items: [row({ effective: resolved(false) }), row({ ordinal: 149, key: 'rpt.export.rows', ownerDomain: '55.01', effective: resolved(true) }),
    row({ ordinal: 150, key: 'rpt.preview.rows', ownerDomain: '55.01', pendingChangeId: changeId, lastChangedAt: at })] }))
  open()
  const settings = await screen.findByTestId('parameter-settings')
  expect(settings.querySelector(`[data-parameter="${key}"] [data-setting-state]`)).toHaveTextContent('Changed')
  // QA PO6-B: an approved company value is not yet allowed for positive use; the row says it is not active yet.
  expect(settings.querySelector(`[data-parameter="${key}"] [data-state="not-active"]`)).toHaveTextContent('Approved, not yet active')
  expect(settings.querySelector('[data-parameter="rpt.export.rows"] [data-state="not-active"]')).toBeNull()
  expect(settings.querySelector('[data-parameter="rpt.export.rows"] [data-setting-state]')).toHaveTextContent('Default')
  const pending = settings.querySelector('[data-parameter="rpt.preview.rows"]') as HTMLElement
  expect(pending.querySelector('[data-setting-state]')).toHaveTextContent('Awaiting approval')
  expect(pending.querySelector('input')).toBeNull() // nothing is changed in place while a proposal waits
  expect(within(pending).getByRole('button', { name: 'Open the change awaiting approval' })).toBeEnabled()
})

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Öneriler ve kararlar, Sistem tanımları"): both lists are standard grids.
it('PO6-D lists the proposals and decisions on the standard grid; View opens the change record', async () => {
  const user = userEvent.setup()
  open('/changes')
  const row = await gridRow(parameterName(key, 'en'))
  expect(row).toHaveTextContent('Waiting for a decision')
  expect(document.querySelector('[data-testid="parameter-changes"] input[type="search"]')).not.toBeNull()
  await rowAction(row, 'View')
  await waitFor(() => expect(window.location.pathname).toBe(`${base}/changes/${changeId}`))
  void user
})

it('PO6-D lists the owners of the system definitions on the standard grid and opens the parameters of one owner', async () => {
  open('/registry')
  await waitFor(() => expect(gridRows()).toHaveLength(3))
  const owner = document.querySelector('[data-owner="60.03"]')!.closest('tr') as HTMLElement
  expect(owner).toHaveTextContent('1')
  await rowAction(owner, 'View')
  await waitFor(() => expect(window.location.search).toContain('owner=60.03'))
})
