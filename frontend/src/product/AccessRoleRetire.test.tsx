import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { AccessMatrixWorkspace } from './AccessMatrixWorkspace'
import { decodeRoleCatalog, roleModules } from './access-roles-api'
import { gridRow, rowMenu } from './list-grid.test-helper'

// UXF-10 custom role retire on the role grid. Synthetic values only; every decision is the server's (mocked here).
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

const unbound = () => summary({ draftRevision: null, draftAuthor: null })
const posts = () => fetcher.mock.calls.filter(([, init]) => (init as RequestInit | undefined)?.method === 'POST')

describe('role retire contract', () => {
  it('needs the group count, retire time and version of every role', () => {
    expect(decodeRoleCatalog(catalog({ roles: [summary({ retiredAt: at })] })).roles[0].retiredAt).toBe(at)
    expect(() => decodeRoleCatalog(catalog({ roles: [{ ...summary(), groupCount: undefined }] }))).toThrow()
    expect(() => decodeRoleCatalog(catalog({ roles: [summary({ version: -1 })] }))).toThrow()
  })
})

describe('role retire', () => {
  it('is offered disabled, with the reason, while the role is still bound or is a system role', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ roles: [unbound(), { ...unbound(), assignedCount: 2, groupCount: 1,
      id: '55555555-5555-4555-8555-555555555555', code: 'DECK_VIEW', name: 'FICTIONAL deck view' }] })) }
    render(<AccessMatrixWorkspace/>)
    const bound = within(await rowMenu(await gridRow('FICTIONAL deck view')))
    expect(bound.getByRole('button', { name: 'Retire' })).toBeDisabled()
    expect(bound.getByText('The role is still in use: assigned to 2 people and linked to 1 user groups. Remove these bindings one by one first.')).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    const system = within(await rowMenu(await gridRow('Master')))
    expect(system.getByRole('button', { name: 'Retire' })).toBeDisabled()
    expect(system.getByText('Fixed system roles cannot be retired.')).toBeInTheDocument()
    expect(posts()).toHaveLength(0)
  })

  it('needs the role publication right: a drafter sees the command disabled with the reason, a publisher without the drafting right can retire', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ canPublish: false, roles: [unbound()] })) }
    const view = render(<AccessMatrixWorkspace/>)
    const drafter = within(await rowMenu(await gridRow('FICTIONAL harbour view')))
    expect(drafter.getByRole('button', { name: 'Retire' })).toBeDisabled()
    expect(drafter.getByText('Retiring cannot be undone; it needs the role publication right (role.publish).')).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    view.unmount()
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ canDraft: false, canPublish: true, roles: [unbound()] })) }
    render(<AccessMatrixWorkspace/>)
    const publisher = within(await rowMenu(await gridRow('FICTIONAL harbour view')))
    expect(publisher.getByRole('button', { name: 'Retire' })).toBeEnabled()
    expect(publisher.queryByRole('button', { name: 'Edit' })).toBeNull()
    expect(posts()).toHaveLength(0)
  })

  it('asks for a reason and a confirmation, then retires the unbound role with its version', async () => {
    let sent: unknown = null
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ roles: [sent ? summary({ draftRevision: null, retiredAt: at }) : unbound()] })),
      [`access/roles/${roleId}`]: () => json(detail({ role: summary({ draftRevision: null, retiredAt: at }), draft: null, draftDiff: null })),
      [`access/roles/${roleId}/retire`]: init => { sent = JSON.parse(String(init?.body)); return json(detail({ role: summary({ draftRevision: null, retiredAt: at }), draft: null, draftDiff: null })) } }
    render(<AccessMatrixWorkspace/>)
    await userEvent.click(within(await rowMenu(await gridRow('FICTIONAL harbour view'))).getByRole('button', { name: 'Retire' }))
    const panel = await screen.findByTestId('role-retire')
    expect(within(panel).getByText(/This cannot be undone/)).toBeInTheDocument()
    // Save stays open: pressing it without a reason names the field and sends nothing.
    await userEvent.click(within(panel).getByRole('button', { name: 'Retire' }))
    expect((await within(panel).findAllByText(/Enter a reason\./)).length).toBeGreaterThan(0)
    expect(posts()).toHaveLength(0)
    await userEvent.type(within(panel).getByRole('textbox', { name: /Reason/ }), 'FICTIONAL no longer used')
    await userEvent.click(within(panel).getByRole('button', { name: 'Retire' }))
    const confirm = within(within(panel).getByRole('alertdialog', { name: 'Confirm retirement' }))
    await userEvent.click(confirm.getByRole('button', { name: 'Yes, retire' }))
    expect(await screen.findByText('FICTIONAL harbour view was retired.')).toBeInTheDocument()
    expect(sent).toEqual({ expectedVersion: 4, reason: 'FICTIONAL no longer used' })
    const detailPanel = await screen.findByTestId('role-detail')
    expect(within(detailPanel).getByTestId('role-retired')).toHaveTextContent('It grants nothing, cannot be assigned')
    expect(within(detailPanel).queryByRole('button', { name: 'Start a new revision' })).toBeNull()
  })

  it('shows the server refusal in words and offers no command for a retired role', async () => {
    replies = { 'memberships/catalog': () => json(userCatalog), 'access/roles': () => json(catalog({ roles: [unbound(), { ...summary({ retiredAt: at, draftRevision: null }),
      id: '66666666-6666-4666-8666-666666666666', code: 'OLD_VIEW', name: 'FICTIONAL old view' }] })),
      [`access/roles/${roleId}/retire`]: () => json({ code: 'role_in_use', errors: {} }, 409) }
    render(<AccessMatrixWorkspace/>)
    const old = await gridRow('FICTIONAL old view')
    expect(within(old).getByText('Retired')).toBeInTheDocument()
    expect(within(await rowMenu(old)).queryByRole('button', { name: 'Retire' })).toBeNull()
    await userEvent.keyboard('{Escape}')
    await userEvent.click(within(await rowMenu(await gridRow('FICTIONAL harbour view'))).getByRole('button', { name: 'Retire' }))
    const panel = await screen.findByTestId('role-retire')
    await userEvent.type(within(panel).getByRole('textbox', { name: /Reason/ }), 'FICTIONAL cleanup')
    await userEvent.click(within(panel).getByRole('button', { name: 'Retire' }))
    await userEvent.click(within(panel).getByRole('button', { name: 'Yes, retire' }))
    await waitFor(() => expect(within(panel).getByRole('alert')).toHaveTextContent('The role is still bound to a person or a user group; remove the bindings first.'))
  })
})
