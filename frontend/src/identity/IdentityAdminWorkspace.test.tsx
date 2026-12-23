import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { IdentityAdminWorkspace, readIdentityAdminTab } from './IdentityAdminWorkspace'
import { PolicyTab } from './admin/PolicyTab'
import { GroupsTab } from './admin/GroupsTab'
import { TitlesTab } from './admin/TitlesTab'
import { ProviderForm } from './admin/ProvidersTab'
import { identityAdminCopy } from './admin/admin-shared'
import { decodePolicy, decodeProviders, defaultPolicy, validatePolicy, type Provider } from './identity-admin-api'
import type { IdentitySession } from './identity-http'
import { syntheticSecret } from '../test-secrets'

// IDENTITY-LOCAL-01 WP-E identity administration UI. Mocked API only (synthetic ids, no credential or secret value exists).
const actorId = '44444444-4444-4444-8444-444444444444', otherId = '99999999-9999-4999-8999-999999999999', tenantId = '55555555-5555-4555-8555-555555555555'
const groupId = '12121212-1212-4212-8212-121212121212', providerId = '13131313-1313-4313-8313-131313131313'
const at = '2026-12-09T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const session = { authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' } as IdentitySession
const draft = (authorId: string) => ({ revision: 2, state: 'Draft', settings: { ...defaultPolicy, passwordMinLength: 14, mfaMode: 'Required' }, reason: 'Stronger sign-in',
  authorId, createdAt: at, decidedBy: null, decidedAt: null, version: 3 })
const policy = (patch: Record<string, unknown> = {}) => ({ source: 'default', effectiveRevision: null, effective: defaultPolicy, draft: null, history: [],
  canDraft: true, canEditDraft: false, canDecide: true, decisionBlockedReason: null, settingNames: [], ...patch })
const t = identityAdminCopy.en
const fetcher = vi.fn()
let posts: { url: string; body: unknown; headers: Record<string, string> }[] = []
let routes: Record<string, () => Response> = {}
let postReply: (url: string) => Response = () => json({})
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  posts = []; routes = {}; postReply = () => json({})
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json(session)
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method && init.method !== 'GET') {
      posts.push({ url, body: init.body ? JSON.parse(String(init.body)) : null, headers: init.headers as Record<string, string> })
      return postReply(url)
    }
    const hit = Object.keys(routes).find(k => url.endsWith(k))
    return hit ? routes[hit]() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('reads the tab from the address and decodes the server shapes strictly', () => {
  expect(readIdentityAdminTab('/app/identity-admin?tab=policy')).toBe('policy')
  expect(readIdentityAdminTab('/app/identity-admin?tab=unknown')).toBe('groups')
  expect(readIdentityAdminTab('/app/identity-admin')).toBe('groups')
  expect(() => decodePolicy(policy({ source: 'guessed' }))).toThrow()
  expect(() => decodePolicy(policy({ effective: { ...defaultPolicy, mfaMode: 'Sometimes' } }))).toThrow()
  expect(validatePolicy({ ...defaultPolicy, passwordMinLength: 6 })).toContain('password_min_length_range')
  expect(validatePolicy({ ...defaultPolicy, allowTotp: false, allowEmailOtp: false })).toEqual(['mfa_method_required'])
  // A provider answer that carries a secret is a contract breach, never rendered.
  expect(() => decodeProviders([{ ...provider(), clientSecret: 'x' }])).toThrow()
})

// DESIGN-02: the former tab row is a list of sub-page links in the sidebar (each its own address); no in-page tab row.
it('UXF-07: opens on the groups grid, keeps the users sub-page and moves between sub-pages from the sidebar', async () => {
  routes = { 'identity/policy': () => json(policy()), 'identity/groups': () => json(groupList), 'access/roles': () => json({}, 403) }
  history.replaceState(null, '', '/app/identity-admin')
  render(<IdentityAdminWorkspace/>)
  expect(await screen.findByRole('button', { name: 'Deck officers' })).toBeInTheDocument()
  expect(screen.getByRole('table')).toBeInTheDocument()
  expect(screen.queryByRole('tablist')).not.toBeInTheDocument()
  expect(screen.getByRole('heading', { level: 2, name: t.tab_groups })).toBeInTheDocument()
  const nav = screen.getByRole('navigation', { name: 'POSEIDON' })
  expect(within(nav).getByRole('link', { name: t.tab_groups })).toHaveAttribute('aria-current', 'page')
  expect(within(nav).getByRole('link', { name: t.tab_groups })).toHaveAttribute('href', '/app/identity-admin')
  expect(within(nav).getByRole('link', { name: t.tab_users })).toHaveAttribute('href', '/app/identity-admin?tab=users')
  await userEvent.click(within(nav).getByRole('link', { name: t.tab_users }))
  expect(await screen.findByRole('button', { name: t.openUsers })).toBeInTheDocument()
  expect(within(nav).getByRole('link', { name: t.tab_policy })).toHaveAttribute('href', '/app/identity-admin?tab=policy')
  await userEvent.click(within(nav).getByRole('link', { name: t.tab_policy }))
  expect(window.location.search).toBe('?tab=policy')
  expect(await screen.findByTestId('identity-policy')).toBeInTheDocument()
  expect(within(nav).getByRole('link', { name: t.tab_policy })).toHaveAttribute('aria-current', 'page')
  expect(screen.getByRole('heading', { level: 2, name: t.tab_policy })).toBeInTheDocument()
  // The open sub-page is the last breadcrumb.
  expect(document.querySelector('.enterprise-breadcrumb')).toHaveTextContent(t.tab_policy)
})

it('maker-checker: the author of the draft sees approve disabled and why', async () => {
  routes = { 'identity/policy': () => json(policy({ draft: draft(actorId), canEditDraft: true, canDecide: false, decisionBlockedReason: 'separation_of_duties' })) }
  render(<PolicyTab language="en" session={session}/>)
  const panel = await screen.findByTestId('policy-draft')
  expect(within(panel).getByText(t.makerChecker)).toBeInTheDocument()
  expect(within(panel).getByText(t.ownDraftBlocked)).toBeInTheDocument()
  expect(within(panel).getByRole('button', { name: t.approve })).toBeDisabled()
  expect(within(panel).getByRole('button', { name: t.reject })).toBeDisabled()
  // UXF-09: the decision row is the shared RecordFormActions: reject at the start, approve at the end.
  expect(within(within(panel).getByRole('group', { name: t.policyDraft })).getAllByRole('button').map(b => b.textContent)).toEqual([t.reject, t.approve])
  // The changed settings are listed against the policy in force.
  expect(within(panel).getByText(t.f_passwordMinLength).closest('tr')).toHaveTextContent('14')
  expect(posts).toHaveLength(0)
})

it('maker-checker: another administrator approves the draft with its revision and version', async () => {
  routes = { 'identity/policy': () => json(policy({ draft: draft(otherId), canDraft: false, canDecide: true })) }
  render(<PolicyTab language="en" session={session}/>)
  const panel = await screen.findByTestId('policy-draft')
  expect(within(panel).queryByText(t.ownDraftBlocked)).toBeNull()
  await userEvent.click(within(panel).getByRole('button', { name: t.approve }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe('/api/v1/identity/policy/draft/approve')
  expect(posts[0].body).toEqual({ revision: 2, expectedVersion: 3 })
  expect(posts[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
  expect(posts[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
})

// SYSADMIN-02 (PO 13.12.2026): with the tenant's self-approval switch on, the server lets the system administrator decide their own draft.
it('self-approval: the system administrator decides their own draft when the server allows it, and is told it is recorded', async () => {
  routes = { 'identity/policy': () => json(policy({ draft: draft(actorId), canEditDraft: true, canDecide: true, decisionBlockedReason: null })) }
  render(<PolicyTab language="en" session={session}/>)
  const panel = await screen.findByTestId('policy-draft')
  expect(within(panel).queryByText(t.ownDraftBlocked)).toBeNull()
  expect(within(panel).getByText(t.ownDraftSelfApproval)).toBeInTheDocument()
  await userEvent.click(within(panel).getByRole('button', { name: t.approve }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe('/api/v1/identity/policy/draft/approve')
})

it('offers the self-approval switch, off by default, and sends it with the other settings', async () => {
  routes = { 'identity/policy': () => json(policy()) }
  render(<PolicyTab language="en" session={session}/>)
  const flag = await screen.findByLabelText(t.f_systemAdministratorSelfApproval)
  expect(flag).not.toBeChecked()
  await userEvent.click(flag)
  await userEvent.type(screen.getByLabelText(t.policyReason), 'One administrator sets up the tenant')
  await userEvent.click(screen.getByRole('button', { name: t.saveDraft }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].body).toEqual({ settings: { ...defaultPolicy, systemAdministratorSelfApproval: true }, reason: 'One administrator sets up the tenant' })
})

it('saves a new draft with every setting and a reason, refusing out-of-range values before sending', async () => {
  routes = { 'identity/policy': () => json(policy()) }
  render(<PolicyTab language="en" session={session}/>)
  const min = await screen.findByLabelText(t.f_passwordMinLength)
  await userEvent.clear(min); await userEvent.type(min, '6')
  expect(screen.getByText(/Minimum password length must be 8–64/)).toBeInTheDocument()
  expect(screen.getByRole('button', { name: t.saveDraft })).toBeDisabled()
  // UXF-09: grouped column sections and the sticky shared action bar.
  expect(document.querySelectorAll('fieldset.form-section .form-grid')).toHaveLength(8)
  expect(screen.getByRole('button', { name: t.saveDraft }).closest('[role="group"]')).toHaveClass('record-form-actions--sticky')
  await userEvent.clear(min); await userEvent.type(min, '16')
  await userEvent.type(screen.getByLabelText(t.policyReason), 'Longer passwords')
  await userEvent.click(screen.getByRole('button', { name: t.saveDraft }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe('/api/v1/identity/policy/draft')
  expect(posts[0].body).toEqual({ settings: { ...defaultPolicy, passwordMinLength: 16 }, reason: 'Longer passwords' })
})

const groupList = { items: [{ id: groupId, code: 'DECK', name: 'Deck officers', description: null, status: 'Active', memberCount: 0, roleCount: 0, permissionCount: 0, version: 1 }],
  canManage: true, groupablePermissions: [] }
const groupDetail = { group: groupList.items[0], members: [], roles: [], permissions: [], grants: [], canManage: true, editorMissing: [] }
const permissionCatalog = { bundles: [], permissions: [
  { code: 'crew.read', module: 'crew', decisionAuthority: false, delegable: true, grantable: true },
  { code: 'defect.read', module: 'defect', decisionAuthority: false, delegable: true, grantable: true },
  { code: 'departure.decide', module: 'departure', decisionAuthority: true, delegable: true, grantable: false }],
  canManage: true, canSecuritySuspend: false, grantorTenantWideRead: false, grantorTenantWideManage: true, vessels: [], companies: [], delegationReasons: [], trustedIssuer: null, actorId }

it('group permission picker filters by search, keeps decision authority out and shows the server refusal', async () => {
  routes = { 'identity/groups': () => json(groupList), [`identity/groups/${groupId}`]: () => json(groupDetail), 'memberships/catalog': () => json(permissionCatalog),
    'access/roles': () => json({}, 403) }
  postReply = () => json({ code: 'exceeds_grantor_authority' }, 403)
  render(<GroupsTab language="en" session={session}/>)
  await userEvent.click(await screen.findByRole('button', { name: 'Deck officers' }))
  // The record opens read-only; the pickers belong to Edit.
  expect(screen.queryByTestId('permission-picker')).toBeNull()
  await userEvent.click(within(screen.getByTestId('group-detail')).getByRole('button', { name: 'Edit' }))
  const picker = await screen.findByTestId('permission-picker')
  await waitFor(() => expect(within(picker).getByText('defect.read')).toBeInTheDocument())
  await userEvent.type(within(picker).getByLabelText(t.permissionSearch), 'crew')
  expect(within(picker).queryByText('defect.read')).toBeNull()
  await userEvent.clear(within(picker).getByLabelText(t.permissionSearch))
  await userEvent.type(within(picker).getByLabelText(t.permissionSearch), 'depart')
  const decision = within(picker).getByText('departure.decide').closest('li')!
  expect(within(decision).getByRole('button', { name: t.add })).toBeDisabled()
  expect(decision).toHaveTextContent(t.code_decision_authority_not_groupable)
  await userEvent.clear(within(picker).getByLabelText(t.permissionSearch))
  await userEvent.type(within(picker).getByLabelText(t.permissionSearch), 'crew')
  await userEvent.click(within(within(picker).getByText('crew.read').closest('li')!).getByRole('button', { name: t.add }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/identity/groups/${groupId}/permissions`)
  expect(posts[0].body).toEqual({ permission: 'crew.read' })
  expect(await screen.findByText(t.code_exceeds_grantor_authority)).toBeInTheDocument()
})

it('group refusal for a decision permission sent by the server uses its own sentence', async () => {
  routes = { 'identity/groups': () => json(groupList), [`identity/groups/${groupId}`]: () => json(groupDetail),
    'memberships/catalog': () => json({ ...permissionCatalog, permissions: [{ ...permissionCatalog.permissions[0] }] }), 'access/roles': () => json({}, 403) }
  postReply = () => json({ code: 'decision_authority_not_groupable' }, 409)
  render(<GroupsTab language="en" session={session}/>)
  await userEvent.click(await screen.findByRole('button', { name: 'Deck officers' }))
  // The record opens read-only; the pickers belong to Edit.
  expect(screen.queryByTestId('permission-picker')).toBeNull()
  await userEvent.click(within(screen.getByTestId('group-detail')).getByRole('button', { name: 'Edit' }))
  const picker = await screen.findByTestId('permission-picker')
  await userEvent.click(await within(picker).findByRole('button', { name: t.add }))
  expect((await screen.findAllByRole('alert')).some(a => a.textContent?.includes(t.code_decision_authority_not_groupable))).toBe(true)
})

function provider(patch: Partial<Provider> = {}): Provider {
  return { id: providerId, kind: 'Microsoft', code: 'ENTRA', displayName: 'Company account', enabled: true, authority: 'https://login.microsoftonline.com/contoso.example/v2.0',
    clientId: 'synthetic-client', secretSet: true, scopes: null, allowedDomains: 'example.invalid', ldapHost: null, ldapPort: null, ldapUseSsl: true, ldapBaseDn: null,
    ldapBindDn: null, ldapUserFilter: null, ldapEmailAttribute: null, linkCount: 2, callbackUrl: null, version: 5, ...patch }
}

it('provider secret is write-only: never prefilled, kept when empty, removed only with clear', async () => {
  const saved = vi.fn()
  render(<ProviderForm provider={provider()} t={t} language="en" onClose={() => undefined} onSaved={saved}/>)
  const secret = screen.getByLabelText(t.clientSecretLabel) as HTMLInputElement
  expect(secret.value).toBe('')
  expect(secret.type).toBe('password')
  expect(screen.getByText(new RegExp(t.secretStored))).toBeInTheDocument()
  expect(screen.getByLabelText(t.directoryTenant)).toHaveValue('contoso.example')
  // Kind and code are immutable after creation.
  expect(screen.getByLabelText(t.providerKind)).toBeDisabled()
  expect(within(screen.getByRole('group', { name: t.providerEdit })).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
  await userEvent.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/identity/providers/${providerId}`)
  expect(posts[0].headers['If-Match']).toBe('"5"')
  const body = posts[0].body as Record<string, unknown>
  expect(body).not.toHaveProperty('clientSecret'); expect(body).not.toHaveProperty('clearSecret'); expect(body).not.toHaveProperty('kind')
  expect(body).toMatchObject({ authority: 'https://login.microsoftonline.com/contoso.example/v2.0', directoryTenant: 'contoso.example', clientId: 'synthetic-client' })
  await userEvent.click(screen.getByLabelText(t.clearSecret))
  expect(secret).toBeDisabled()
  await userEvent.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(2))
  expect(posts[1].body).toMatchObject({ clearSecret: true })
  expect(posts[1].body).not.toHaveProperty('clientSecret')
})

it('a new Google provider prefills the authority and sends the typed secret once', async () => {
  render(<ProviderForm provider={null} t={t} language="en" onClose={() => undefined} onSaved={() => undefined}/>)
  expect(screen.getByLabelText(t.authority)).toHaveValue('https://accounts.google.com')
  await userEvent.selectOptions(screen.getByLabelText(t.providerKind), 'Microsoft')
  await userEvent.type(screen.getByLabelText(t.directoryTenant), 'tenant-a')
  expect(screen.getByLabelText(t.authority)).toHaveValue('https://login.microsoftonline.com/tenant-a/v2.0')
  await userEvent.type(screen.getByLabelText(t.code), 'ms')
  await userEvent.type(screen.getByLabelText(t.providerDisplayName), 'Microsoft')
  const clientSecret = syntheticSecret()
  await userEvent.type(screen.getByLabelText(t.clientSecretLabel), clientSecret)
  await userEvent.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe('/api/v1/identity/providers')
  expect(posts[0].body).toMatchObject({ kind: 'Microsoft', code: 'MS', clientSecret, directoryTenant: 'tenant-a' })
  expect(screen.getByLabelText(t.clientSecretLabel)).toHaveValue('')
})

// DEF-GRID-20261215: one grid with New / View / Edit / Deactivate / Delete on every identity definition.
const titleRow = (patch: Record<string, unknown> = {}) => ({ id: groupId, code: 'DPA', name: 'Designated person', status: 'Active', version: 7, ...patch })
const openMenu = async (row: string) => { const line = within(await screen.findByRole('row', { name: row })); await userEvent.click(line.getByRole('button', { name: /^Actions|actions/ })); return line }

it('job titles: the grid offers every command in one order and deletes only after a question that names the title', async () => {
  routes = { 'identity/job-titles': () => json({ items: [titleRow()], canManage: true }) }
  render(<TitlesTab language="en"/>)
  expect(await screen.findByRole('button', { name: 'New' })).toBeEnabled()
  expect(screen.queryByRole('form')).toBeNull()
  // UXF-09: the New form ends with the shared action row, Cancel first and Create last.
  await userEvent.click(screen.getByRole('button', { name: 'New' }))
  expect(within(await screen.findByRole('group', { name: t.titleCreate })).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', t.create])
  await userEvent.click(within(screen.getByRole('group', { name: t.titleCreate })).getByRole('button', { name: 'Cancel' }))
  let line = await openMenu('Designated person')
  expect(line.getAllByRole('listitem').map(i => i.querySelector('button')!.dataset.command)).toEqual(['view', 'edit', 'retire', 'delete'])
  await userEvent.click(line.getByRole('button', { name: 'Delete' }))
  expect(screen.getByRole('alertdialog')).toHaveTextContent('Designated person (DPA)')
  await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' }))
  expect(posts).toHaveLength(0)
  postReply = () => json({ code: 'resource_in_use' }, 409)
  line = await openMenu('Designated person')
  await userEvent.click(line.getByRole('button', { name: 'Delete' }))
  await userEvent.click(within(screen.getByRole('alertdialog')).getAllByRole('button')[0])
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/identity/job-titles/${groupId}`)
  expect(posts[0].body).toEqual({ expectedVersion: 7 })
  // The refusal says why and what to do instead.
  expect(await screen.findByRole('alert')).toHaveTextContent('This record is in use and cannot be deleted. You can deactivate it.')
})

it('job titles: a reader only gets View and the detail has no command', async () => {
  routes = { 'identity/job-titles': () => json({ items: [titleRow({ status: 'Retired' })], canManage: false }) }
  render(<TitlesTab language="en"/>)
  const line = await openMenu('Designated person')
  expect(line.getAllByRole('listitem')).toHaveLength(1)
  expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
  await userEvent.click(line.getByRole('button', { name: 'View' }))
  const detail = screen.getByTestId('title-detail')
  expect(detail).toHaveTextContent('DPA')
  expect(within(detail).queryByRole('button', { name: 'Edit' })).toBeNull()
})

it('groups: a group that still gives access cannot be deleted from the screen and says why', async () => {
  routes = { 'identity/groups': () => json({ ...groupList, items: [{ ...groupList.items[0], memberCount: 2 }] }) }
  render(<GroupsTab language="en" session={session}/>)
  const line = await openMenu('Deck officers')
  expect(line.getByRole('button', { name: 'Delete' })).toBeDisabled()
  expect(line.getByText('This record is in use and cannot be deleted. You can deactivate it.')).toBeVisible()
})
