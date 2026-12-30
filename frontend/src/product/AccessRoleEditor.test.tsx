import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { AccessMatrixWorkspace } from './AccessMatrixWorkspace'
import { hiddenModuleSummary } from './AccessRoleEditor'
import { decodeRoleCatalog, decodeRoleDetail, grantsBody, roleModules } from './access-roles-api'

// UAT5-ACCESS: role × module editor. Synthetic values only; every decision is the server's (mocked here).
const me = '11111111-1111-4111-8111-111111111111', author = '22222222-2222-4222-8222-222222222222', tenant = '33333333-3333-4333-8333-333333333333'
const roleId = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-07T08:00:00Z', hash = 'a'.repeat(64)
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const none = () => Object.fromEntries(roleModules.map(m => [m, 'None']))
const levels = (patch: Record<string, string> = {}) => ({ ...none(), ...patch })
const userCatalog = { bundles: [], permissions: [], canManage: false, canSecuritySuspend: false, grantorTenantWideRead: true, grantorTenantWideManage: false, vessels: [],
  companies: [], delegationReasons: [], trustedIssuer: null, actorId: me }
const summary = (patch: Record<string, unknown> = {}) => ({ id: roleId, code: 'HARBOUR_VIEW', name: 'FICTIONAL harbour view', automated: false, synthetic: false,
  publishedRevision: 1, published: levels({ reports: 'View' }), draftRevision: 2, draftAuthor: author, assignedCount: 0, createdAt: at, groupCount: 0, retiredAt: null, version: 4, ...patch })
const catalog = (patch: Record<string, unknown> = {}) => ({
  modules: roleModules.map(key => ({ key, levels: ['View', 'Create', 'Approve', 'Manage'].map(level => ({ level,
    permissions: key === 'safety-permit' ? level === 'View' ? ['hse.ptw.read'] : level === 'Create' ? ['hse.ptw.write'] : level === 'Approve' ? ['hse.ptw.approve'] : [] : [],
    approvalPermissions: key === 'safety-permit' && level === 'Approve' ? ['hse.ptw.approve'] : [] })) })),
  levels: ['None', 'View', 'Create', 'Approve', 'Manage'], roles: [summary()],
  systemRoles: [{ code: 'master', roleId: tenant, levels: levels({ 'safety-permit': 'Approve', fleet: 'View' }), permissionCount: 40 }],
  canDraft: true, canPublish: true, canAssign: false, actorId: me, authorMaxLevels: levels(Object.fromEntries(roleModules.map(m => [m, 'Manage']))), ...patch })
const revision = (patch: Record<string, unknown> = {}) => ({ revision: 2, state: 'Draft', grants: levels({ reports: 'View', 'safety-permit': 'View' }), permissions: ['hse.ptw.read'],
  contentHash: hash, reason: 'FICTIONAL add permit view', sourceRevision: 1, authorId: author, createdAt: at, savedAt: at, publishedBy: null, publishedAt: null, version: 9, ...patch })
const detail = (patch: Record<string, unknown> = {}) => ({ role: summary(), published: revision({ revision: 1, state: 'Published', grants: levels({ reports: 'View' }), permissions: [],
  sourceRevision: null, publishedBy: me, publishedAt: at, version: 3 }), draft: revision(),
  draftDiff: { added: ['hse.ptw.read'], removed: [], modules: [{ module: 'safety-permit', before: 'None', after: 'View' }] },
  history: [revision()], members: [], canEditDraft: false, publishBlockedReason: null, ...patch })

const fetcher = vi.fn()
let replies: Record<string, (init?: RequestInit) => Response> = {}
beforeEach(async () => {
  await changeAppLanguage('en', false)
  replies = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (input: string, init?: RequestInit) => {
    const path = String(input)
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: me, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const key = Object.keys(replies).sort((a, b) => b.length - a.length).find(k => path.includes(k))
    return key ? replies[key](init) : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/permission-matrix')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('contract', () => {
  it('accepts the closed shapes and refuses unknown levels or extra members', () => {
    expect(decodeRoleCatalog(catalog()).roles[0].code).toBe('HARBOUR_VIEW')
    expect(decodeRoleDetail(detail()).draft?.revision).toBe(2)
    expect(() => decodeRoleCatalog(catalog({ extra: true }))).toThrow()
    expect(() => decodeRoleCatalog(catalog({ authorMaxLevels: levels({ reports: 'Everything' }) }))).toThrow()
    expect(() => decodeRoleCatalog(catalog({ authorMaxLevels: undefined }))).toThrow()
    expect(() => decodeRoleCatalog(catalog({ roles: [summary({ published: levels({ reports: 'Owner' }) })] }))).toThrow()
    expect(() => decodeRoleDetail(detail({ publishBlockedReason: 'because' }))).toThrow()
  })
  it('sends only modules above None, never permissions', () => {
    expect(grantsBody({ ...levels({ reports: 'View', fleet: 'Approve' }) } as never)).toEqual({ fleet: 'Approve', reports: 'View' })
  })
})

/** DEF-GRID-20261215: the screen opens on the grid; the role opens read-only and "Edit" opens the levels of its draft. */
const openRole = async (edit = false) => {
  const grid = await screen.findByTestId('role-access-grid')
  await userEvent.click(grid.querySelector(`tr[data-row-key="${roleId}"] button.definition-grid__open`) as HTMLElement)
  const panel = await screen.findByTestId('role-detail')
  if (!edit) return panel
  await userEvent.click(within(panel).getByRole('button', { name: 'Edit' }))
  return screen.getByTestId('role-detail')
}

describe('role editor', () => {
  it('shows company roles and read-only system roles across the eleven modules', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog()), [`access/roles/${roleId}`]: () => json(detail()) }
    render(<AccessMatrixWorkspace/>)
    const grid = await screen.findByTestId('role-access-grid')
    // QA-027: the name, the first five modules and the row commands fit the page; the other six modules wait in the column chooser.
    expect(within(grid).getAllByRole('columnheader')).toHaveLength(7)
    expect(screen.queryByTestId('role-detail')).toBeNull()
    expect(within(grid).getByRole('columnheader', { name: 'Safety – Permit to work' })).toBeInTheDocument()
    // QA-042: the flags of a role are plain words beside its code, not badges.
    expect(within(grid).getByText(/Draft r2/)).toBeInTheDocument()
    expect(grid.querySelector('tbody [data-slot="badge"]')).toBeNull()
    await userEvent.click(within(grid).getByRole('button', { name: 'Master' }))
    expect(screen.getByText(/System roles are fixed by the product and read-only/)).toBeInTheDocument()
    expect(within(screen.getByTestId('role-menu-preview')).getByText('Safety – Permit to work')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
  })

  // m5 (QA-027 follow-up): the modules in the column chooser are counted in sight, with those holding a level above None, so none is missed.
  it('counts the hidden modules and names those with a level above None, and opens the column chooser', async () => {
    expect(hiddenModuleSummary([{ levels: levels({ reports: 'View' }) as never }, { levels: levels() as never }], ['reports', 'settings', 'not-a-module']))
      .toEqual({ count: 2, high: ['reports'] })
    expect(hiddenModuleSummary([{ levels: levels() as never }], ['reports'])).toEqual({ count: 1, high: [] })
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog()), [`access/roles/${roleId}`]: () => json(detail()) }
    render(<AccessMatrixWorkspace/>)
    const grid = await screen.findByTestId('role-access-grid')
    const shown = within(grid).getAllByRole('columnheader').map(h => h.textContent)
    const note = await screen.findByTestId('role-hidden-modules')
    // The company role holds Reports: View; Reports is not among the columns in sight, so the line names it.
    expect(shown.some(text => text?.includes('Reports'))).toBe(false)
    expect(note).toHaveTextContent(/modules are hidden; 1 of them have a level other than None: Reports\./)
    expect(note).toHaveAttribute('data-high', '1')
    await userEvent.click(within(note).getByRole('button', { name: 'Choose columns' }))
    const chooser = await screen.findByRole('group', { name: 'Columns' })
    expect(within(chooser).getByRole('checkbox', { name: 'Reports' })).not.toBeChecked()
    await userEvent.click(within(chooser).getByRole('checkbox', { name: 'Reports' }))
    expect(within(grid).getByRole('columnheader', { name: 'Reports' })).toBeInTheDocument()
    sessionStorage.clear()
  })

  it('lets another person publish the reviewed draft with its content hash', async () => {
    let sent: unknown = null
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog()), [`access/roles/${roleId}`]: () => json(detail()),
      [`access/roles/${roleId}/publish`]: init => { sent = JSON.parse(String(init?.body)); return json(detail({ draft: null, draftDiff: null, role: summary({ publishedRevision: 2, draftRevision: null }) })) } }
    render(<AccessMatrixWorkspace/>)
    const panel = await openRole()
    expect(within(panel).getByTestId('role-diff')).toHaveTextContent('1 permissions added')
    await userEvent.click(within(panel).getByRole('button', { name: 'Publish' }))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Publish' }))
    expect(await screen.findByText('Published. Assigned members get it on their next request.')).toBeInTheDocument()
    expect(sent).toEqual({ expectedVersion: 9, revision: 2, contentHash: hash })
  })

  it('never offers publication to the author and explains why', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ actorId: author })),
      [`access/roles/${roleId}`]: () => json(detail({ canEditDraft: true, publishBlockedReason: 'publisher_is_author' })) }
    render(<AccessMatrixWorkspace/>)
    const panel = await openRole()
    expect(within(panel).getByTestId('publish-blocked')).toHaveTextContent('Another person must publish it (four eyes).')
    expect(within(panel).queryByRole('button', { name: 'Publish' })).toBeNull()
    await userEvent.click(within(panel).getByRole('button', { name: 'Edit' }))
    expect(within(screen.getByTestId('role-detail')).getByRole('button', { name: 'Save draft' })).toBeDisabled()
  })

  it('is read-only without role rights', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ canDraft: false, canPublish: false })),
      [`access/roles/${roleId}`]: () => json(detail({ publishBlockedReason: 'not_publisher' })) }
    render(<AccessMatrixWorkspace/>)
    expect(await screen.findByText(/Changing them needs the role draft or role publication right/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
    const panel = await openRole()
    expect(within(panel).queryByRole('button', { name: 'Edit' })).toBeNull()
    expect(within(panel).queryByRole('button', { name: 'Publish' })).toBeNull()
    expect(within(panel).queryByRole('button', { name: 'Discard draft' })).toBeNull()
  })

  it('creates a draft with levels only and caps an automated role at Create', async () => {
    let sent: Record<string, unknown> | null = null
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': init => {
      if (init?.method === 'POST') { sent = JSON.parse(String(init.body)); return json(detail()) }
      return json(catalog({ roles: [] }))
    }, [`access/roles/${roleId}`]: () => json(detail()) }
    render(<AccessMatrixWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const form = screen.getByTestId('role-new')
    await userEvent.type(within(form).getByRole('textbox', { name: /Role code/ }), 'bridge_watch')
    await userEvent.type(within(form).getByRole('textbox', { name: /Role name/ }), 'FICTIONAL bridge watch')
    const permit = within(form).getByRole('radiogroup', { name: 'Level in Safety – Permit to work' })
    await userEvent.click(within(permit).getByRole('radio', { name: 'Approve' }))
    await userEvent.click(within(form).getByRole('checkbox', { name: /Automated or AI role/ }))
    expect(within(permit).getByRole('radio', { name: 'Create' })).toBeChecked()
    expect(within(permit).getByRole('radio', { name: 'Approve' })).toBeDisabled()
    expect(within(screen.getByTestId('role-menu-preview')).getByText('Safety – Permit to work')).toBeInTheDocument()
    await userEvent.type(within(form).getByRole('textbox', { name: /Reason for the change/ }), 'FICTIONAL test role')
    await userEvent.click(within(form).getByRole('button', { name: 'Create draft' }))
    await screen.findByTestId('role-detail')
    expect(sent).toEqual({ code: 'BRIDGE_WATCH', name: 'FICTIONAL bridge watch', automated: true, grants: { 'safety-permit': 'Create' }, reason: 'FICTIONAL test role' })
  })

  // QA-059 (UAT 29.12.2026): "Create draft" can be pressed with missing fields; it sends nothing, marks them and focuses the first one.
  it('explains missing fields of a new role instead of a disabled create button', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ roles: [] })) }
    render(<AccessMatrixWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const form = screen.getByTestId('role-new')
    const create = within(form).getByRole('button', { name: 'Create draft' })
    expect(create).toBeEnabled()
    await userEvent.type(within(form).getByRole('textbox', { name: /Role name/ }), 'FICTIONAL bridge watch')
    const calls = fetcher.mock.calls.length
    await userEvent.click(create)
    expect(within(form).getByRole('alert')).toHaveTextContent('fill in the marked required fields')
    expect(within(form).getByRole('textbox', { name: /Role code/ })).toHaveFocus()
    expect(within(form).getByRole('textbox', { name: /Role code/ })).toHaveAttribute('aria-invalid', 'true')
    expect(fetcher.mock.calls.length).toBe(calls)
  })

  // SYSADMIN-01 (PO UAT 13.12.2026 "senden fazla yetki"): levels the author cannot grant in full are disabled with the reason, before saving.
  it('disables the levels above what the author holds and says why', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ roles: [],
      authorMaxLevels: levels({ ...Object.fromEntries(roleModules.map(m => [m, 'Manage'])), 'safety-permit': 'Create', personnel: 'None' }) })),
      [`access/roles/${roleId}`]: () => json(detail()) }
    render(<AccessMatrixWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const form = screen.getByTestId('role-new')
    expect(within(form).getByTestId('author-cap-note')).toHaveTextContent('You can only give a role permissions you hold yourself')
    const permit = within(form).getByRole('radiogroup', { name: 'Level in Safety – Permit to work' })
    expect(within(permit).getByRole('radio', { name: 'Create' })).toBeEnabled()
    expect(within(permit).getByRole('radio', { name: 'Approve' })).toBeDisabled()
    expect(within(permit).getByRole('radio', { name: 'Manage' })).toBeDisabled()
    expect(within(form).getByTestId('author-cap-safety-permit')).toHaveTextContent('Highest level you can grant in this module: Create.')
    const personnel = within(form).getByRole('radiogroup', { name: 'Level in Personnel' })
    expect(within(personnel).getByRole('radio', { name: 'View' })).toBeDisabled()
    expect(within(personnel).getByRole('radio', { name: 'None' })).toBeEnabled()
    const reports = within(form).getByRole('radiogroup', { name: 'Level in Reports' })
    expect(within(reports).getByRole('radio', { name: 'Manage' })).toBeEnabled()
    expect(within(form).queryByTestId('author-cap-reports')).toBeNull()
  })

  it('keeps a level the role already has selectable even above the author cap', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ actorId: author,
      authorMaxLevels: levels({ ...Object.fromEntries(roleModules.map(m => [m, 'Manage'])), reports: 'None' }) })),
      [`access/roles/${roleId}`]: () => json(detail({ canEditDraft: true, publishBlockedReason: 'publisher_is_author' })) }
    render(<AccessMatrixWorkspace/>)
    const panel = await openRole(true)
    const reports = within(panel).getByRole('radiogroup', { name: 'Level in Reports' })
    expect(within(reports).getByRole('radio', { name: 'View' })).toBeChecked()
    expect(within(reports).getByRole('radio', { name: 'View' })).toBeEnabled()
    expect(within(reports).getByRole('radio', { name: 'Create' })).toBeDisabled()
  })

  it('names the module the server refused for exceeding the author authority', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': init => init?.method === 'POST'
      ? json({ code: 'validation_failed', errors: { grants: ['exceeds_grantor_authority'], 'grants.safety-permit': ['exceeds_grantor_authority'] } }, 400)
      : json(catalog({ roles: [] })), [`access/roles/${roleId}`]: () => json(detail()) }
    render(<AccessMatrixWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const form = screen.getByTestId('role-new')
    await userEvent.type(within(form).getByRole('textbox', { name: /Role code/ }), 'bridge_watch')
    await userEvent.type(within(form).getByRole('textbox', { name: /Role name/ }), 'FICTIONAL bridge watch')
    await userEvent.click(within(within(form).getByRole('radiogroup', { name: 'Level in Safety – Permit to work' })).getByRole('radio', { name: 'Approve' }))
    await userEvent.type(within(form).getByRole('textbox', { name: /Reason for the change/ }), 'FICTIONAL test role')
    await userEvent.click(within(form).getByRole('button', { name: 'Create draft' }))
    const permit = await within(form).findByRole('radiogroup', { name: 'Level in Safety – Permit to work' })
    await vi.waitFor(() => expect(permit).toHaveAttribute('aria-invalid', 'true'))
    expect(permit).toHaveTextContent('Includes rights you do not hold yourself.')
  })

  it('shows the refusal sentence, not the raw code', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog()), [`access/roles/${roleId}`]: () => json(detail()),
      [`access/roles/${roleId}/publish`]: () => json({ code: 'self_elevation' }, 403) }
    render(<AccessMatrixWorkspace/>)
    const panel = await openRole()
    await userEvent.click(within(panel).getByRole('button', { name: 'Publish' }))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Publish' }))
    expect(await within(panel).findByRole('alert')).toHaveTextContent('An increase must be published while neither benefits from it.')
  })
})
