import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { AccessMatrixWorkspace, accessTab, moduleLevel } from './AccessMatrixWorkspace'
import { BrandingWorkspace } from './BrandingWorkspace'
import { command, decodeBranding, decodeDefinition, decodeValues } from './config-reports-api'
import { DynamicFieldsSection } from './DynamicFieldsSection'
import { ReportCenterWorkspace, reportRoute } from './ReportCenterWorkspace'
import { TenantDefinitionsWorkspace, definitionRoute, groupDefinitions } from './TenantDefinitionsWorkspace'
import type { Catalog } from './user-admin-api'

// v6 system-lookups, dynamic-fields, report-builder/saved/scheduled reports, system-branding and the access views. Synthetic values only.
const me = '11111111-1111-4111-8111-111111111111', tenant = '22222222-2222-4222-8222-222222222222', vessel = '33333333-3333-4333-8333-333333333333'
const record = '44444444-4444-4444-8444-444444444444', def = '55555555-5555-4555-8555-555555555555', report = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-05T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const definition = (patch: Record<string, unknown> = {}) => ({ id: def, kind: 'LOOKUP_LIST', code: 'FIC_PRIORITY', revision: 1, version: 7, state: 'PUBLISHED',
  content: { name: 'FICTIONAL priority', items: [{ code: 'LOW', label: 'FICTIONAL low', active: true, order: 1 }, { code: 'HIGH', label: 'FICTIONAL high', active: true, order: 2 }], fields: [] },
  hash: 'a'.repeat(64), missing: [], savedAt: at, provenance: 'UserDeclaredUnverified', approvedAt: at, effectiveFrom: at, effectiveTo: null, inForce: true, inUse: ['HIGH'],
  canEdit: false, canPublish: false, canWithdraw: false, ...patch })
const lists = (items: unknown[], patch: Record<string, unknown> = {}) => ({ kind: 'LOOKUP_LIST', items, systemLists: [{ code: 'SYS_MOC_TYPES', codes: ['EQUIPMENT', 'SOFTWARE'] }],
  recordTypes: ['MOC'], fieldTypes: ['TEXT', 'NUMBER', 'DATE', 'LOOKUP', 'BOOLEAN'], canDraft: true, canApprove: true, ...patch })
const shownState = (required: boolean) => ({ visibleWhen: null, requiredWhen: null, state: { visible: true, required, review: false, hiddenValue: false } })
const values = (patch: Record<string, unknown> = {}) => ({ recordType: 'MOC', recordId: record, vesselId: vessel, fieldSetRevision: 2,
  fields: [{ key: 'fic_cost', label: 'FICTIONAL cost', type: 'NUMBER', required: true, active: true, help: null, order: 1, listCode: null, systemList: false, options: [], ...shownState(true) },
    { key: 'fic_priority', label: 'FICTIONAL priority', type: 'LOOKUP', required: false, active: true, help: null, order: 2, listCode: 'FIC_PRIORITY', systemList: false,
      options: [{ code: 'LOW', label: 'FICTIONAL low', active: true }, { code: 'OLD', label: 'FICTIONAL old', active: false }], ...shownState(false) },
    { key: 'fic_ok', label: 'FICTIONAL checked', type: 'BOOLEAN', required: false, active: true, help: null, order: 3, listCode: null, systemList: false, options: [], ...shownState(false) }],
  values: { fic_priority: 'OLD' }, missing: ['extra_field:fic_cost'], version: 3, revision: 1, editable: true, ...patch })
const center = (patch: Record<string, unknown> = {}) => ({ sources: [{ id: 'STD-02', columns: ['vesselCode', 'expiryDate', 'dateState'], periodField: 'expiryDate' }],
  definitions: [{ id: report, name: 'FICTIONAL expiry', sourceReportId: 'STD-02', design: { columns: ['vesselCode', 'expiryDate'], vesselId: null, periodDays: 30, groupBy: null },
    sharedRoles: ['master'], mine: true, state: 'ACTIVE', revision: 1, version: 4, savedAt: at, sourceAvailable: true, schedule: null }],
  vessels: [{ id: vessel, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }], roles: ['master', 'dpa-hseq'], canShare: false, canExport: true, dueRuns: 2, delivery: 'IN_APP_ONLY', emailAddressVerified: false, canResumeOthers: false, pausedSchedules: [], ...patch })
const branding = (patch: Record<string, unknown> = {}) => ({ configured: false, displayName: null, shortName: null, palette: 'harbor', mode: 'system', revision: 0, version: null, savedAt: null,
  palettes: ['harbor', 'emerald', 'ocean', 'graphite'], modes: ['system', 'light', 'dark'], canEdit: true, logoState: 'NONE', logo: null,
  logoLimits: { types: ['image/png', 'image/jpeg'], maxBytes: 131072, minPixels: 16, maxWidth: 1024, maxHeight: 512, wideWidth: 240, wideHeight: 64, square: 64 }, ...patch })
const catalog: Catalog = { bundles: [{ code: 'master', roleId: me, locator: 'x', permissions: ['directory.read', 'hse.moc.read', 'hse.moc.approve'], grantable: true },
  { code: 'read-only', roleId: tenant, locator: 'x', permissions: ['directory.read'], grantable: true }],
  permissions: [{ code: 'directory.read', module: 'directory', decisionAuthority: false, delegable: false, grantable: true },
    { code: 'hse.moc.read', module: 'hse', decisionAuthority: false, delegable: false, grantable: true }, { code: 'hse.moc.approve', module: 'hse', decisionAuthority: true, delegable: false, grantable: true }],
  canManage: false, canSecuritySuspend: false, grantorTenantWideRead: true, grantorTenantWideManage: false, vessels: [], companies: [], delegationReasons: [], trustedIssuer: 'https://idp.invalid/realms/fic', actorId: me }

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
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('contract', () => {
  it('fails closed on impossible shapes', () => {
    expect(decodeDefinition(definition()).inUse).toEqual(['HIGH'])
    expect(() => decodeDefinition(definition({ state: 'DRAFT', inForce: true, approvedAt: null }))).toThrow()
    expect(() => decodeDefinition(definition({ state: 'PUBLISHED', effectiveFrom: null }))).toThrow()
    expect(() => decodeValues(values({ values: { other: 'x' } }))).toThrow()
    expect(() => decodeBranding(branding({ logoState: 'URL' }))).toThrow()
    expect(() => decodeBranding(branding({ configured: true }))).toThrow()
    // UXF-04: a logo is only one served by the API, and only when the server says it is there.
    expect(() => decodeBranding(branding({ logoState: 'NONE', logo: { url: '/api/v1/tenant-branding/logo?v=1', type: 'image/png', width: 240, height: 64, bytes: 10 } }))).toThrow()
    expect(() => decodeBranding(branding({ logoState: 'PRESENT', logo: { url: 'https://evil.invalid/x.png', type: 'image/png', width: 240, height: 64, bytes: 10 } }))).toThrow()
    expect(() => decodeBranding(branding({ logoState: 'PRESENT', logo: { url: '/api/v1/tenant-branding/logo?v=1', type: 'image/svg+xml', width: 240, height: 64, bytes: 10 } }))).toThrow()
  })
  it('keeps field errors and the missing list of a refusal', async () => {
    replies = { 'tenant-definitions': () => json({ code: 'validation_failed', errors: { 'items[0].code': ['invalid_code'] } }, 400),
      'dynamic-field-values': () => json({ code: 'moc_incomplete', missing: ['extra_field:fic_cost'] }, 422) }
    await expect(command('tenant-definitions', 'POST', {}, 'c', 'k', decodeDefinition)).rejects.toMatchObject({ status: 400, errors: { 'items[0].code': ['invalid_code'] } })
    await expect(command('dynamic-field-values/MOC/x', 'PUT', {}, 'c', 'k', decodeValues)).rejects.toMatchObject({ errors: { 'extra_field:fic_cost': ['moc_incomplete'] } })
  })
  it('reads only the addresses of its screens', () => {
    expect(definitionRoute('/app/dynamic-fields')).toEqual({ kind: 'FIELD_SET' })
    expect(reportRoute(`/app/saved-reports?id=${report}`)).toEqual({ tab: 'saved', id: report })
    expect(reportRoute('/app/saved-reports?id=nope')).toBeNull()
    expect(accessTab('/app/users-mfa')).toBe('mfa')
  })
})

/** DEF-GRID-20261215: the screen opens on the grid; a row opens its read-only view, "Edit" the editor. */
const openRow = async (key: string, edit = false) => {
  const row = await waitFor(() => { const found = document.querySelector(`tr[data-row-key="${key}"]`); if (!found) throw new Error('row not yet rendered'); return found as HTMLElement })
  await userEvent.click(row.querySelector('button.definition-grid__open') as HTMLElement)
  if (edit) await userEvent.click(within(await screen.findByTestId('definition-editor')).getByRole('button', { name: 'Edit' }))
  return row
}

describe('system-lookups', () => {
  it('shows the list in force, keeps a used code from removal and reads the product lists as read-only', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ id: report, revision: 2, version: 9, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, canPublish: false, missing: [] })
    replies = { 'tenant-definitions': () => json(lists([definition(), draft])) }
    render(<TenantDefinitionsWorkspace/>)
    // UAT2-DEFS: one grid row per list (name + mono code); nothing is open until a row is chosen.
    await screen.findByRole('button', { name: 'New' })
    expect(screen.queryByTestId('definition-editor')).toBeNull()
    const row = await openRow('FIC_PRIORITY')
    expect(await screen.findByRole('heading', { name: 'FICTIONAL priority' })).toBeInTheDocument()
    // The view shows the values and no input.
    expect(within(screen.getByTestId('definition-view')).getByText('HIGH')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
    expect(within(row).getByText('In force · version 1')).toBeInTheDocument()
    expect(within(row).getByText('Draft open')).toBeInTheDocument()
    expect(within(row).getByText('FIC_PRIORITY')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Draft open/ })).toHaveAttribute('aria-pressed', 'false')
    // The author of the draft sees why there is no publish button.
    expect(screen.getByRole('note')).toHaveTextContent('You prepared this draft; another authorised person must publish it.')
    expect(screen.queryByRole('button', { name: 'Publish' })).toBeNull()
    await userEvent.click(within(screen.getByTestId('definition-editor')).getByRole('button', { name: 'Edit' }))
    // HIGH is used: no remove button on its row, only the in-use mark.
    const high = document.querySelector('tr[data-code="HIGH"]') as HTMLElement
    expect(within(high).queryByRole('button', { name: 'Remove' })).toBeNull()
    expect(within(high).getByText('In use')).toBeInTheDocument()
    expect(within(document.querySelector('tr[data-code="LOW"]') as HTMLElement).getByRole('button', { name: 'Remove' })).toBeInTheDocument()
    // A list that comes with the product is a read-only row of the same grid.
    const system = await openRow('SYS_MOC_TYPES')
    expect(within(system).getByText('Read only')).toBeInTheDocument()
    expect(within(system).getByText('Change types')).toBeInTheDocument()
    const view = screen.getByTestId('definition-system')
    // QA-011: the record page has a breadcrumb (list › record); the list values are the items outside it.
    expect(within(view).getAllByRole('listitem').filter(i => !i.closest('.detail-drawer__crumbs')).map(i => i.textContent)).toEqual(['Equipment', 'Software'])
    expect(within(view).queryByRole('button', { name: 'Edit' })).toBeNull()
    expect(document.body.textContent).not.toContain('SYS_MOC_TYPES')
  })

  it('shows the server field errors next to the field', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, inUse: [] })
    replies = { 'tenant-definitions': init => init?.method === 'POST' ? json({ code: 'validation_failed', errors: { 'items[0].label': ['invalid_text'] } }, 400) : json(lists([draft])) }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('FIC_PRIORITY', true)
    await userEvent.click(await screen.findByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('Text is empty or too long')).toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'Display name 1' })).toHaveAttribute('aria-invalid', 'true')
  })

  it('explains a rejected list code next to the field before anything is sent', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    replies = { 'tenant-definitions': () => json(lists([definition()])) }
    render(<TenantDefinitionsWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const input = screen.getByRole('textbox', { name: /List code/ })
    await userEvent.type(input, 'fic_priority')
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(document.getElementById('new-list-code-error')).toHaveTextContent('The same code is used twice')
    await userEvent.clear(input); await userEvent.type(input, '1x')
    expect(document.getElementById('new-list-code-error')).toHaveTextContent('Capital letters, digits and underscore')
    expect(screen.getByRole('button', { name: 'Continue' })).toBeDisabled()
  })

  it('asks for confirmation before publishing and confirms success with a message', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ id: report, revision: 2, version: 9, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canPublish: true, canWithdraw: true })
    let posted = 0
    replies = { 'tenant-definitions': init => { if (init?.method === 'POST') { posted++; return json(definition()) } return json(lists([definition(), draft])) } }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('FIC_PRIORITY')
    await userEvent.type(await screen.findByLabelText('Reason (required, at least 10 characters)'), 'FICTIONAL reviewed list')
    await userEvent.click(screen.getByRole('button', { name: 'Publish' }))
    expect(screen.getByRole('alertdialog')).toBeInTheDocument()
    expect(posted).toBe(0)
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Publish' }))
    expect(await screen.findByText('Published.')).toBeInTheDocument()
    expect(posted).toBe(1)
  })

  // UAT3 B-05 (PO UAT 07.12.2026): with two lists in review, "Publish" must send the decision of the list open in the panel.
  it('publishes the record shown in the open panel, also after switching rows', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draftA = '77777777-7777-4777-8777-777777777777', draftB = '88888888-8888-4888-8888-888888888888'
    const a = definition({ id: draftA, code: 'FIC_ALPHA', revision: 1, version: 3, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canPublish: true, hash: 'a'.repeat(64),
      content: { name: 'FICTIONAL alpha', items: [{ code: 'A1', label: 'FICTIONAL a1', active: true, order: 1 }], fields: [] }, inUse: [] })
    const b = definition({ id: draftB, code: 'FIC_BRAVO', revision: 1, version: 5, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canPublish: true, hash: 'b'.repeat(64),
      content: { name: 'FICTIONAL bravo', items: [{ code: 'B1', label: 'FICTIONAL b1', active: true, order: 1 }], fields: [] }, inUse: [] })
    const decisions: { url: string; body: { expectedVersion: number; contentHash: string } }[] = []
    fetcher.mockImplementation(async (input: string, init?: RequestInit) => {
      const path = String(input)
      if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: me, tenantId: tenant, csrfToken: 'synthetic-only' })
      if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
      if (path.includes('/decision')) { decisions.push({ url: path, body: JSON.parse(String(init!.body)) }); return json(definition({ id: path.includes(draftA) ? draftA : draftB })) }
      if (path.includes('tenant-definitions')) return json(lists([a, b]))
      return json({}, 404)
    })
    const publish = async () => {
      const panel = await screen.findByTestId('definition-editor')
      await userEvent.type(within(panel).getByLabelText('Reason (required, at least 10 characters)'), 'FICTIONAL reviewed list')
      await userEvent.click(within(panel).getByRole('button', { name: 'Publish' }))
      await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Publish' }))
    }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('FIC_ALPHA')
    await userEvent.click(document.querySelector('tr[data-row-key="FIC_BRAVO"] button') as HTMLElement)
    expect(await screen.findByRole('heading', { name: 'FICTIONAL bravo' })).toBeInTheDocument()
    await publish()
    await waitFor(() => expect(decisions).toHaveLength(1))
    expect(decisions[0].url).toContain(draftB); expect(decisions[0].body).toMatchObject({ expectedVersion: 5, contentHash: 'b'.repeat(64) })
    await userEvent.click(document.querySelector('tr[data-row-key="FIC_ALPHA"] button') as HTMLElement)
    expect(await screen.findByRole('heading', { name: 'FICTIONAL alpha' })).toBeInTheDocument()
    await publish()
    await waitFor(() => expect(decisions).toHaveLength(2))
    expect(decisions[1].url).toContain(draftA); expect(decisions[1].body).toMatchObject({ expectedVersion: 3, contentHash: 'a'.repeat(64) })
  })

  it('groups revisions by code: in force, scheduled and draft', () => {
    const later = definition({ id: report, revision: 2, inForce: false, effectiveFrom: '2027-01-01T00:00:00Z' })
    const [group] = groupDefinitions([definition({ state: 'SUPERSEDED', effectiveTo: '2027-01-01T00:00:00Z' }), later].map(decodeDefinition))
    expect(group.inForce?.revision).toBe(1)
    expect(group.published?.revision).toBe(2)
  })
})

describe('dynamic-fields on the change form', () => {
  it('marks a missing required field, keeps unknown apart from no and saves the values', async () => {
    let body: unknown = null
    replies = { 'dynamic-field-values': init => { if (init?.method === 'PUT') { body = JSON.parse(String(init.body)); return json(values({ values: { fic_cost: '12.5', fic_priority: 'OLD' }, missing: [], version: 4 })) } return json(values()) } }
    const saved = vi.fn()
    render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="synthetic-only" language="en" offline={false} onSaved={saved}/>)
    const cost = await screen.findByRole('textbox', { name: /FICTIONAL cost/ })
    expect(cost).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('Must be filled in before submission.')).toBeInTheDocument()
    // The inactive code stays on the record that holds it; it is not offered for a new choice elsewhere.
    expect(screen.getByRole('option', { name: 'FICTIONAL old (inactive)' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Not answered' })).toBeChecked()
    await userEvent.type(cost, '12.5')
    await userEvent.click(screen.getByRole('button', { name: 'Save added fields' }))
    await waitFor(() => expect(saved).toHaveBeenCalled())
    expect(body).toEqual({ expectedVersion: 3, values: { fic_priority: 'OLD', fic_cost: '12.5' } })
    expect(screen.getByRole('status')).toHaveTextContent('Added fields saved.')
  })

  it('drops typed added-field values back to the saved ones in place, and the page no longer counts them as unsaved (QA PR #80 L5)', async () => {
    replies = { 'dynamic-field-values': init => { if (init?.method === 'PUT') throw new Error('nothing is saved'); return json(values()) } }
    const dirty = vi.fn()
    render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false} onDirty={dirty}/>)
    const cost = await screen.findByRole('textbox', { name: /FICTIONAL cost/ })
    expect(screen.queryByRole('button', { name: 'Discard changes' })).toBeNull()
    await userEvent.type(cost, '12.5')
    await waitFor(() => expect(dirty).toHaveBeenLastCalledWith(true))
    await userEvent.click(screen.getByRole('button', { name: 'Discard changes' }))
    expect(cost).toHaveValue(''); expect(screen.queryByRole('button', { name: 'Discard changes' })).toBeNull()
    await waitFor(() => expect(dirty).toHaveBeenLastCalledWith(false))
  })

  // UAT3-DYNFIELD-CONDITIONS-20261207: the shared evaluator drives show/hide and the required mark live (cases in contracts/dynamic-field-conditions.cases.v1.json).
  it('shows a conditional field live, keeps it required while its condition is unknown and keeps a hidden value', async () => {
    const reasonField = { key: 'fic_reason', label: 'FICTIONAL reason', type: 'TEXT', required: true, active: true, help: null, order: 4, listCode: null, systemList: false, options: [],
      visibleWhen: { match: 'ALL', clauses: [{ field: 'fic_ok', operator: 'EQUALS', values: ['true'] }] }, requiredWhen: null,
      state: { visible: true, required: true, review: true, hiddenValue: false } }
    const base = values()
    replies = { 'dynamic-field-values': () => json({ ...base, fields: [...base.fields, reasonField], values: { fic_cost: '1' }, missing: ['extra_field:fic_reason'] }) }
    render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false}/>)
    // Yes/no unanswered: UNKNOWN, never "no" - the field stays visible, required and marked for review.
    const reason = await screen.findByRole('textbox', { name: /FICTIONAL reason/ })
    expect(reason).toBeRequired()
    expect(screen.getByText('Review required')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('radio', { name: 'No' }))
    expect(screen.queryByRole('textbox', { name: /FICTIONAL reason/ })).toBeNull()
    await userEvent.click(screen.getByRole('radio', { name: 'Yes' }))
    const shown = screen.getByRole('textbox', { name: /FICTIONAL reason/ })
    expect(shown).toBeRequired(); expect(screen.queryByText('Review required')).toBeNull()
    await userEvent.type(shown, 'why')
    // Hidden again: the typed value is kept (read-only, flagged), not silently dropped.
    await userEvent.click(screen.getByRole('radio', { name: 'No' }))
    expect(screen.getByRole('textbox', { name: /FICTIONAL reason/ })).toBeDisabled()
    expect(screen.getByText('Hidden by condition')).toBeInTheDocument()
  })

  it('renders nothing without a published field set and stays read-only after submission', async () => {
    replies = { 'dynamic-field-values': () => json(values({ fields: [], values: {}, missing: [], fieldSetRevision: null })) }
    const { container, unmount } = render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false}/>)
    await waitFor(() => expect(fetcher).toHaveBeenCalled())
    await waitFor(() => expect(container.querySelector('[data-testid="dynamic-fields"]')).toBeNull())
    unmount()
    replies = { 'dynamic-field-values': () => json(values({ editable: false, missing: [] })) }
    render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false}/>)
    expect(await screen.findByText('The record was submitted, so the added fields can no longer change.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save added fields' })).toBeNull()
  })
})

describe('dynamic-fields condition builder', () => {
  it('builds a condition from the other fields of the form and sends it with the draft', async () => {
    history.replaceState(null, '', '/app/dynamic-fields')
    const fieldSet = definition({ kind: 'FIELD_SET', code: 'MOC', state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, inUse: [],
      content: { name: null, items: [], fields: [
        { key: 'fic_priority', label: 'FICTIONAL priority', type: 'LOOKUP', required: false, listCode: 'SYS_MOC_TYPES', order: 1, active: true, help: null },
        { key: 'fic_reason', label: 'FICTIONAL reason', type: 'TEXT', required: true, listCode: null, order: 2, active: true, help: null, visibleWhen: null, requiredWhen: null }] } })
    let sent: { content: { fields: { visibleWhen: unknown; requiredWhen: unknown }[] } } | null = null
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([definition()])),
      'tenant-definitions?kind=FIELD_SET': () => json(lists([fieldSet], { kind: 'FIELD_SET' })),
      'tenant-definitions': init => { sent = JSON.parse(String(init?.body)); return json(fieldSet) } }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('MOC', true)
    const row = await waitFor(() => { const found = document.querySelector('tr[data-key="fic_reason"]'); if (!found) throw new Error('row not yet rendered'); return found as HTMLElement })
    await userEvent.click(within(row).getByRole('button', { name: 'Conditions' }))
    const editor = screen.getByTestId('conditions-1')
    // An always required field takes no requirement condition; only the other field is offered.
    expect(within(editor).getByText('A field that is always required needs no requirement condition.')).toBeInTheDocument()
    await userEvent.click(within(editor).getByRole('checkbox', { name: 'Show only when' }))
    expect(within(editor).getByRole('combobox', { name: 'Field 1' })).toHaveDisplayValue('FICTIONAL priority')
    await userEvent.selectOptions(within(editor).getByRole('combobox', { name: 'Comparison 1' }), 'EQUALS')
    await userEvent.selectOptions(within(editor).getByRole('combobox', { name: 'Value 1' }), 'SOFTWARE')
    expect(within(row).getByRole('button', { name: 'Conditions (1)' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(sent).not.toBeNull())
    expect(sent!.content.fields[1].visibleWhen).toEqual({ match: 'ALL', clauses: [{ field: 'fic_priority', operator: 'EQUALS', values: ['SOFTWARE'] }] })
    expect(sent!.content.fields[1].requiredWhen).toBeNull()
  })

  it('shows server condition errors next to the condition', async () => {
    history.replaceState(null, '', '/app/dynamic-fields')
    const fieldSet = definition({ kind: 'FIELD_SET', code: 'MOC', state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, inUse: [],
      content: { name: null, items: [], fields: [
        { key: 'fic_a', label: 'FICTIONAL a', type: 'TEXT', required: false, listCode: null, order: 1, active: true, help: null, visibleWhen: null, requiredWhen: null },
        { key: 'fic_b', label: 'FICTIONAL b', type: 'TEXT', required: false, listCode: null, order: 2, active: true, help: null,
          visibleWhen: { match: 'ALL', clauses: [{ field: 'fic_a', operator: 'IN', values: [] }] }, requiredWhen: null }] } })
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([])),
      'tenant-definitions?kind=FIELD_SET': () => json(lists([fieldSet], { kind: 'FIELD_SET' })),
      'tenant-definitions': () => json({ code: 'validation_failed', errors: { 'fields[1].visibleWhen.clauses[0].values': ['invalid_count'] } }, 400) }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('MOC', true)
    await userEvent.click(await screen.findByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('Wrong number of values for this comparison')).toBeInTheDocument()
  })
})

describe('report center', () => {
  it('builds from the columns of the chosen source and says sharing gives no data', async () => {
    history.replaceState(null, '', '/app/report-builder')
    replies = { 'reporting/definitions': () => json(center()) }
    render(<ReportCenterWorkspace/>)
    expect(await screen.findByRole('checkbox', { name: 'Vessel code' })).toBeInTheDocument()
    expect(screen.getAllByRole('checkbox', { name: /./ }).filter(x => (x as HTMLInputElement).closest('fieldset')?.querySelector('legend')?.textContent === 'Columns')).toHaveLength(3)
    expect(screen.getByText(/every recipient sees only what their own rights allow/)).toBeInTheDocument()
    // Without the configuration right the role list is disabled and says why.
    expect(screen.getByText('Sharing needs the right to prepare company settings.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
  })

  it('says e-mail delivery is off and produces the due runs on request', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    let produced = false
    replies = { 'reporting/definitions': () => json(center()), 'reporting/inbox/due': () => { produced = true; return json({ items: [], dueRuns: 0, delivery: 'IN_APP_ONLY' }) },
      'reporting/inbox': () => json({ items: [{ id: def, definitionId: report, definitionName: null, trigger: 'SCHEDULED', dueAt: at, producedAt: at, state: 'REFUSED', failureCode: 'report_source_unavailable', rowCount: 0, deliveryState: null, deliveryFailureCode: null }], dueRuns: 2, delivery: 'IN_APP_ONLY' }) }
    render(<ReportCenterWorkspace/>)
    expect(await screen.findByText('E-mail delivery is off')).toBeInTheDocument()
    expect(screen.getByText('Report no longer visible')).toBeInTheDocument()
    expect(screen.getByText('You may not read the data source')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Produce 2 due runs' }))
    await waitFor(() => expect(produced).toBe(true))
  })
})

describe('DEF-GRID-20261215 saved reports and schedules', () => {
  it('lists saved reports in the grid and sets the schedule up in the side panel', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    replies = { 'reporting/definitions': () => json(center()), 'reporting/inbox': () => json({ items: [], dueRuns: 0, delivery: 'IN_APP_ONLY' }) }
    render(<ReportCenterWorkspace/>)
    await openGridRow(report)
    const panel = screen.getByTestId('report-schedule')
    expect(within(panel).queryByRole('combobox')).toBeNull()
    await userEvent.click(within(panel).getByRole('button', { name: 'Edit' }))
    expect(within(screen.getByTestId('report-schedule')).getByRole('form')).toBeInTheDocument()
  })
})
const openGridRow = async (key: string) => { const row = await waitFor(() => { const found = document.querySelector(`tr[data-row-key="${key}"]`); if (!found) throw new Error('row not yet rendered'); return found })
  await userEvent.click(row.querySelector('button.definition-grid__open') as HTMLElement) }

describe('UAT2 T20 ready reports', () => {
  it('says where a stored report appears and opens the ready reports list', async () => {
    history.replaceState(null, '', `/app/saved-reports?id=${report}`)
    replies = { 'reporting/definitions': () => json(center()), [`reporting/definitions/${report}/result`]: () => json({}, 503),
      [`reporting/definitions/${report}/runs`]: () => json({ run: { id: def, definitionId: report, definitionName: 'FICTIONAL expiry', trigger: 'MANUAL', dueAt: null, producedAt: at, state: 'READY',
        failureCode: null, rowCount: 0, deliveryState: null, deliveryFailureCode: null }, result: null }),
      'reporting/inbox': () => json({ items: [], dueRuns: 0, delivery: 'IN_APP_ONLY' }) }
    render(<ReportCenterWorkspace/>)
    const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Save to ready reports' }))
    expect(await screen.findByText(/appears in the ready reports list on the Schedules and ready reports tab/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Open ready reports' }))
    await waitFor(() => expect(window.location.pathname).toBe('/app/scheduled-reports'))
  })
})

describe('UAT3 B-12 CSV export', () => {
  it('exports the CSV with the column names shown on screen', async () => {
    history.replaceState(null, '', `/app/saved-reports?id=${report}`)
    replies = { 'reporting/definitions': () => json(center()), [`reporting/definitions/${report}/result`]: () => json({}, 503),
      [`reporting/definitions/${report}/export`]: () => new Response(String.fromCharCode(0xfeff) + '"vesselCode","expiryDate"' + String.fromCharCode(13, 10) + '"FIC-1","2026-12-31"' + String.fromCharCode(13, 10), { status: 200, headers: { 'Content-Type': 'text/csv; charset=utf-8' } }) }
    let saved: Blob | null = null
    const create = vi.fn((blob: Blob) => { saved = blob; return 'blob:synthetic' })
    Object.assign(URL, { createObjectURL: create, revokeObjectURL: vi.fn() })
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    render(<ReportCenterWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Download CSV' }))
    await waitFor(() => expect(click).toHaveBeenCalled())
    const text = await saved!.text()
    expect(text).toContain('"Vessel code"')
    expect(text).not.toContain('"vesselCode"')
    expect(text).toContain('"FIC-1","2026-12-31"')
    expect(fetcher.mock.calls.some(([url]) => String(url).includes(`reporting/definitions/${report}/export?format=csv`))).toBe(true)
  })
})

// UAT4-FIELDS-SEVERITY-XLSX-20261207: record-attribute conditions, the tenant severity policy and localized XLSX headers. Synthetic values only.
describe('UAT4 record attributes, severity policy and XLSX headers', () => {
  const mocAttributes = { MOC: [{ key: 'type', type: 'LOOKUP', listCode: 'SYS_MOC_TYPES' }, { key: 'temporary', type: 'BOOLEAN', listCode: null }] }
  it('offers the record attributes of the host in the condition builder and sends a record.<key> clause', async () => {
    history.replaceState(null, '', '/app/dynamic-fields')
    const fieldSet = definition({ kind: 'FIELD_SET', code: 'MOC', state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, inUse: [],
      content: { name: null, items: [], fields: [{ key: 'fic_version', label: 'FICTIONAL version', type: 'TEXT', required: false, listCode: null, order: 1, active: true, help: null, visibleWhen: null, requiredWhen: null }] } })
    let sent: { content: { fields: { visibleWhen: unknown }[] } } | null = null
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([])),
      'tenant-definitions?kind=FIELD_SET': () => json(lists([fieldSet], { kind: 'FIELD_SET', recordAttributes: mocAttributes })),
      'tenant-definitions': init => { sent = JSON.parse(String(init?.body)); return json(fieldSet) } }
    render(<TenantDefinitionsWorkspace/>)
    await openRow('MOC', true)
    const row = await waitFor(() => { const found = document.querySelector('tr[data-key="fic_version"]'); if (!found) throw new Error('row not yet rendered'); return found as HTMLElement })
    await userEvent.click(within(row).getByRole('button', { name: 'Conditions' }))
    const editor = screen.getByTestId('conditions-0')
    expect(within(editor).queryByText('Add another active field first: a condition refers to another field of this form.')).toBeNull()
    await userEvent.click(within(editor).getByRole('checkbox', { name: 'Show only when' }))
    const field = within(editor).getByRole('combobox', { name: 'Field 1' })
    expect(within(field).getByRole('group', { name: 'Record attributes' })).toBeInTheDocument()
    expect(field).toHaveDisplayValue('Change type')
    await userEvent.selectOptions(within(editor).getByRole('combobox', { name: 'Comparison 1' }), 'EQUALS')
    await userEvent.selectOptions(within(editor).getByRole('combobox', { name: 'Value 1' }), 'SOFTWARE')
    await userEvent.click(screen.getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(sent).not.toBeNull())
    expect(sent!.content.fields[0].visibleWhen).toEqual({ match: 'ALL', clauses: [{ field: 'record.type', operator: 'EQUALS', values: ['SOFTWARE'] }] })
  })

  it('follows the live record attribute on the form and keeps an unanswered one under review', async () => {
    const versionField = { key: 'fic_version', label: 'FICTIONAL version', type: 'TEXT', required: true, active: true, help: null, order: 4, listCode: null, systemList: false, options: [],
      visibleWhen: { match: 'ALL', clauses: [{ field: 'record.type', operator: 'EQUALS', values: ['SOFTWARE'] }] }, requiredWhen: null,
      state: { visible: false, required: false, review: false, hiddenValue: false } }
    const base = values()
    replies = { 'dynamic-field-values': () => json({ ...base, fields: [...base.fields, versionField], values: {}, missing: [],
      attributes: { type: { type: 'LOOKUP', value: 'EQUIPMENT' }, temporary: { type: 'BOOLEAN', value: null } } }) }
    const { rerender } = render(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false} attributes={{ type: 'EQUIPMENT', temporary: null }}/>)
    await screen.findByRole('textbox', { name: /FICTIONAL cost/ })
    expect(screen.queryByRole('textbox', { name: /FICTIONAL version/ })).toBeNull()
    rerender(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false} attributes={{ type: 'SOFTWARE', temporary: null }}/>)
    expect(screen.getByRole('textbox', { name: /FICTIONAL version/ })).toBeRequired()
    rerender(<DynamicFieldsSection recordType="MOC" recordId={record} vessel={vessel} csrf="c" language="en" offline={false} attributes={{ type: null, temporary: null }}/>)
    expect(screen.getByRole('textbox', { name: /FICTIONAL version/ })).toBeRequired()
    expect(screen.getByText('Review required')).toBeInTheDocument()
    expect(document.body.textContent).toContain('Change type')
  })

  it('says that no severity policy is published and saves a draft with every severity', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    let sent: { kind: string; code: string; content: { severities: unknown } } | null = null
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([])),
      'tenant-definitions?kind=SEVERITY_POLICY': () => json(lists([], { kind: 'SEVERITY_POLICY', recordTypes: ['SAFETY_EVENT'] })),
      'tenant-definitions': init => { sent = JSON.parse(String(init?.body)); return json({}, 500) } }
    render(<TenantDefinitionsWorkspace/>)
    const panel = await screen.findByTestId('severity-policy')
    expect(panel.querySelector('[data-state="UNCONFIGURED"]')).toHaveTextContent('Nothing is treated as low by default.')
    expect(panel.querySelector('[data-state="UNCONFIGURED"]')).not.toBeNull()
    // UAT5: the levels are a definition grid; a level opens the editor of the whole draft in the side panel.
    await userEvent.click(within(panel).getByRole('button', { name: 'Low' }))
    expect(within(panel).queryByRole('combobox', { name: /Outcome/ })).toBeNull()
    await userEvent.click(within(within(panel).getByTestId('severity-policy-view')).getByRole('button', { name: 'Edit' }))
    expect(within(panel).getByTestId('severity-policy-editor')).toBeInTheDocument()
    for (const [label, outcome] of [['Low', 'NOT_BLOCKING'], ['Medium', 'REVIEW_REQUIRED'], ['High', 'BLOCKING'], ['Critical', 'BLOCKING']] as const)
      await userEvent.selectOptions(within(panel).getByRole('combobox', { name: `Outcome: ${label}` }), outcome)
    await userEvent.click(within(panel).getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(sent).not.toBeNull())
    expect(sent!.kind).toBe('SEVERITY_POLICY'); expect(sent!.code).toBe('SAFETY_EVENT')
    expect(sent!.content.severities).toEqual([{ severity: 'LOW', outcome: 'NOT_BLOCKING' }, { severity: 'MEDIUM', outcome: 'REVIEW_REQUIRED' },
      { severity: 'HIGH', outcome: 'BLOCKING' }, { severity: 'CRITICAL', outcome: 'BLOCKING' }])
  })

  it('lists the missing severities of a draft and shows the server ordering error', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ kind: 'SEVERITY_POLICY', code: 'SAFETY_EVENT', state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true, inUse: [],
      provenance: 'SyntheticUnverified', missing: ['severity:LOW'], content: { name: 'FICTIONAL policy', items: [], fields: [], severities: [{ severity: 'HIGH', outcome: 'BLOCKING' }] } })
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([])),
      'tenant-definitions?kind=SEVERITY_POLICY': () => json(lists([draft], { kind: 'SEVERITY_POLICY' })),
      'tenant-definitions': () => json({ code: 'validation_failed', errors: { severities: ['not_monotonic'] } }, 400) }
    render(<TenantDefinitionsWorkspace/>)
    const panel = await screen.findByTestId('severity-policy')
    expect(within(panel).getByText('No outcome for: Low')).toBeInTheDocument()
    expect(within(panel).getByText('FICTIONAL', { exact: false })).toBeInTheDocument()
    expect(panel.querySelector('[data-row-key="HIGH"]')).toHaveTextContent('Blocks')
    await userEvent.click(within(panel).getByRole('button', { name: 'High' }))
    expect(within(panel).getByTestId('severity-policy-view')).toHaveTextContent('Blocks')
    await userEvent.click(within(within(panel).getByTestId('severity-policy-view')).getByRole('button', { name: 'Edit' }))
    expect(within(panel).getByRole('combobox', { name: 'Outcome: High' })).toHaveValue('BLOCKING')
    await userEvent.click(within(panel).getByRole('button', { name: 'Save draft' }))
    expect(await within(panel).findByText('A higher severity cannot have a weaker outcome than a lower one.')).toBeInTheDocument()
  })

  it('asks the server for XLSX headers in the screen language', async () => {
    history.replaceState(null, '', `/app/saved-reports?id=${report}`)
    replies = { 'reporting/definitions': () => json(center()), [`reporting/definitions/${report}/result`]: () => json({}, 503) }
    render(<ReportCenterWorkspace/>)
    await screen.findByRole('button', { name: 'Download CSV' })
    expect(document.querySelector('a[href*="format=xlsx"]')?.getAttribute('href')).toBe(`/api/v1/reporting/definitions/${report}/export?format=xlsx&lang=en`)
  })
})

describe('access views', () => {
  it('derives one access level per bundle and module', () => {
    expect(moduleLevel(catalog, 'master', 'hse')).toBe('decide')
    expect(moduleLevel(catalog, 'read-only', 'directory')).toBe('read')
    expect(moduleLevel(catalog, 'read-only', 'hse')).toBe('none')
  })
  it('says that sign-in security is managed in POSEIDON, never as on or off', async () => {
    history.replaceState(null, '', '/app/users-mfa')
    replies = { 'memberships/catalog': () => json(catalog) }
    render(<AccessMatrixWorkspace/>)
    expect(await screen.findByText('Managed in POSEIDON')).toBeInTheDocument()
    expect(screen.queryByText(/^(Enabled|Disabled|On|Off)$/)).toBeNull(); expect(screen.queryByText(/identity provider/i)).toBeNull()
    expect(screen.getByRole('link', { name: 'Identity administration' })).toHaveAttribute('href', '/app/identity-admin')
    expect(screen.getByRole('link', { name: 'Open the security of your own account' })).toHaveAttribute('href', '/app/account')
  })
  // UXF-09: the fixed role groups stay read-only; the groups a company edits itself are one link away, in identity administration.
  it('links the user-groups screen to identity administration for editable groups', async () => {
    history.replaceState(null, '', '/app/user-groups')
    replies = { 'memberships/catalog': () => json(catalog), 'memberships/access?': () => json({ items: [], offset: 0, limit: 25, hasMore: false, total: 0 }) }
    render(<AccessMatrixWorkspace/>)
    const note = await screen.findByTestId('editable-groups')
    const link = within(note).getByRole('link', { name: 'Identity administration' })
    expect(link).toHaveAttribute('href', '/app/identity-admin')
    expect(screen.queryByRole('button', { name: 'New' })).toBeNull() // the fixed role groups themselves stay read-only
  })
  // UAT5-ACCESS: the permission-matrix tab is the role × module editor (AccessRoleEditor.test.tsx covers its behaviour).
  it('renders the role editor with plain module names and keeps codes as support detail', async () => {
    history.replaceState(null, '', '/app/permission-matrix')
    const modules = ['today', 'fleet', 'operations', 'safety-permit', 'safety-risk', 'technical', 'personnel', 'compliance', 'dashboards', 'reports', 'settings']
    replies = { 'memberships/catalog': () => json(catalog), 'access/roles': () => json({ modules: modules.map(key => ({ key, levels: [] })), levels: ['None', 'View', 'Create', 'Approve', 'Manage'],
      roles: [], systemRoles: [{ code: 'master', roleId: me, levels: Object.fromEntries(modules.map(m => [m, m === 'safety-risk' ? 'Approve' : 'None'])), permissionCount: 3 }],
      canDraft: false, canPublish: false, canAssign: false, actorId: me, authorMaxLevels: Object.fromEntries(modules.map(m => [m, 'Manage'])) }) }
    render(<AccessMatrixWorkspace/>)
    const table = await screen.findByTestId('role-access-grid')
    expect(within(table).getByRole('columnheader', { name: 'Safety – Risk and incidents' })).toBeInTheDocument()
    expect(within(table).getByText('Approve')).toBeInTheDocument()
    expect(table.textContent).not.toContain('hse.moc')
  })
})

describe('system-branding', () => {
  it('offers only closed palettes and a text mark, and keeps the logo upload folded', async () => {
    history.replaceState(null, '', '/app/system-branding')
    replies = { 'tenant-branding': () => json(branding()) }
    render(<BrandingWorkspace/>)
    expect(await screen.findByText('Upload logo')).toBeInTheDocument()
    expect(screen.getAllByRole('radio', { name: /Harbor blue|Emerald|Ocean|Graphite/ })).toHaveLength(4)
    expect(screen.getByTestId('logo-panel')).not.toHaveAttribute('open')
    expect(screen.getByRole('textbox', { name: 'Short mark' })).toHaveAttribute('maxlength', '4')
  })
})

// UXF-09: the report result is the standard grid: search and sort (CSV only from the server export); withheld and unknown cells keep their state and sort last.
describe('UXF-09 report result grid', () => {
  it('shows the result in the grid with search and sort, no browser CSV, and never shows a withheld cell as a value', async () => {
    history.replaceState(null, '', `/app/saved-reports?id=${report}`)
    replies = { 'reporting/definitions': () => json(center()), [`reporting/definitions/${report}/result`]: () => json({ definitionId: report, asOf: at, from: null, to: null,
      columns: ['vesselCode', 'expiryDate'], grouped: false, total: 3, offset: 0, limit: 100, hasMore: false, basis: 'LIVE',
      coverage: { vessels: 1, read: 1, notCollected: 0, unreadable: 0, partial: true },
      rows: [{ cells: ['FIC-2', null], withheld: [] }, { cells: ['FIC-1', '2026-12-31'], withheld: [] }, { cells: ['FIC-3', null], withheld: ['expiryDate'] }] }) }
    const user = userEvent.setup()
    render(<ReportCenterWorkspace/>)
    const result = await screen.findByTestId('report-result')
    expect(result.querySelector('[data-slot=entity-grid]')).not.toBeNull()
    expect(result.querySelector('[data-state=ACCESS_REQUIRED]')).toBeInTheDocument()
    expect(result.querySelector('[data-state=UNKNOWN]')).toBeInTheDocument()
    // QA-UXF-09: export only through the server's audited export, never a CSV built in the browser.
    expect(within(result).queryByRole('button', { name: 'Export' })).toBeNull()
    await user.click(within(result).getByRole('button', { name: /Vessel code/ }))
    expect([...result.querySelectorAll('tbody tr[data-row-key]')].map(r => r.querySelector('td')!.textContent)).toEqual(['FIC-1', 'FIC-2', 'FIC-3'])
    await user.type(within(result).getByRole('searchbox'), 'FIC-3')
    expect(result.querySelectorAll('tbody tr[data-row-key]')).toHaveLength(1)
  })
})

describe('NP-10 scheduled e-mail delivery and grouped chart', () => {
  it('saves the e-mail switch with the schedule and names only the verified address as recipient', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    let body: Record<string, unknown> | null = null
    replies = { 'reporting/definitions': () => json(center({ delivery: 'EMAIL', emailAddressVerified: true })), 'reporting/inbox': () => json({ items: [], dueRuns: 0, delivery: 'EMAIL' }),
      'reporting/definitions/schedules': (init?: RequestInit) => { body = JSON.parse(String(init?.body)); return json({}, 503) } }
    render(<ReportCenterWorkspace/>)
    expect(await screen.findByText('E-mail delivery is available')).toBeInTheDocument()
    await openGridRow(report)
    await userEvent.click(within(screen.getByTestId('report-schedule')).getByRole('button', { name: 'Edit' }))
    const form = within(screen.getByTestId('report-schedule'))
    expect(form.getByTestId('email-hint')).toHaveTextContent('Only your own verified sign-in e-mail receives it')
    // No address can be typed: the only recipient is the owner's own verified sign-in e-mail.
    expect(form.queryByRole('textbox', { name: /e-mail/i })).toBeNull()
    await userEvent.click(form.getByRole('checkbox', { name: 'E-mail me when it is ready' }))
    await userEvent.click(form.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(body).toMatchObject({ definitionId: report, emailDelivery: true }))
  })

  it('names why the server paused a schedule and lets the owner and an approver start it again with its version', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    const own = '77777777-7777-4777-8777-777777777777', other = '88888888-8888-4888-8888-888888888888', otherDef = '99999999-9999-4999-8999-999999999999'
    const schedule = { id: own, cadence: 'DAILY', minuteOfDay: 0, weekday: null, monthDay: null, active: false, nextRunAt: at, lastRunAt: at, revision: 3, version: 11, emailDelivery: true,
      pausedReason: 'owner_email_unverified', pausedAt: at, consecutiveFailures: 0, retryAt: null }
    const base = center({ definitions: [{ ...center().definitions[0], schedule }], canResumeOthers: true, pausedSchedules: [
      { scheduleId: own, definitionId: report, definitionName: 'FICTIONAL expiry', ownerName: 'FICTIONAL Me', mine: true, pausedReason: 'owner_email_unverified', pausedAt: at, consecutiveFailures: 0, revision: 3, version: 11 },
      { scheduleId: other, definitionId: otherDef, definitionName: 'FICTIONAL fleet list', ownerName: 'FICTIONAL Left', mine: false, pausedReason: 'repeated_failures', pausedAt: at, consecutiveFailures: 5, revision: 9, version: 21 }] })
    const bodies: Array<[string, unknown]> = []
    const resumed = (id: string) => (init?: RequestInit) => { bodies.push([id, JSON.parse(String(init?.body))]); return json({ ...schedule, id, active: true, pausedReason: null, pausedAt: null }) }
    replies = { 'reporting/definitions': () => json(base), 'reporting/inbox': () => json({ items: [], dueRuns: 0, delivery: 'EMAIL' }),
      [`reporting/definitions/schedules/${own}/resume`]: resumed(own), [`reporting/definitions/schedules/${other}/resume`]: resumed(other) }
    render(<ReportCenterWorkspace/>)
    expect(await screen.findByText('The owner has no verified e-mail')).toBeInTheDocument()
    await openGridRow(report)
    const panel = within(screen.getByTestId('report-schedule'))
    expect(panel.getByTestId('pause-reason').getAttribute('data-reason')).toBe('owner_email_unverified')
    await userEvent.click(panel.getByTestId('resume-own'))
    await waitFor(() => expect(bodies).toContainEqual([own, { expectedVersion: 11 }]))
    // Another person's paused schedule is listed only for an approver, with the owner and the reason; the own one is not listed twice.
    expect(screen.getByText('Schedules the server paused')).toBeInTheDocument()
    expect(document.querySelector(`tr[data-row-key="${own}"]`)).toBeNull()
    await openGridRow(other)
    await userEvent.click(within(screen.getByTestId('paused-schedule')).getByTestId('resume-other'))
    await waitFor(() => expect(bodies).toContainEqual([other, { expectedVersion: 21 }]))
  })

  it('keeps the paused list away from a reader who may not start other schedules', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    replies = { 'reporting/definitions': () => json(center({ canResumeOthers: false, pausedSchedules: [] })), 'reporting/inbox': () => json({ items: [], dueRuns: 0, delivery: 'IN_APP_ONLY' }) }
    render(<ReportCenterWorkspace/>)
    expect(await screen.findByText('E-mail delivery is off')).toBeInTheDocument()
    expect(screen.queryByText('Schedules the server paused')).toBeNull()
  })

  it('shows the recorded delivery state of each ready report and why it was not sent', async () => {
    history.replaceState(null, '', '/app/scheduled-reports')
    const run = (id: string, deliveryState: string | null, deliveryFailureCode: string | null) => ({ id, definitionId: report, definitionName: 'FICTIONAL expiry', trigger: 'SCHEDULED',
      dueAt: at, producedAt: at, state: 'READY', failureCode: null, rowCount: 3, deliveryState, deliveryFailureCode })
    replies = { 'reporting/definitions': () => json(center({ emailAddressVerified: false })), 'reporting/inbox': () => json({ items: [
      run('31c26eb5-cf16-4553-981d-1c275358c531', 'SENT', null), run('31c26eb5-cf16-4553-981d-1c275358c532', 'FAILED', 'address_unavailable'),
      run('31c26eb5-cf16-4553-981d-1c275358c533', 'NOT_CONFIGURED', null), run('31c26eb5-cf16-4553-981d-1c275358c534', null, null)], dueRuns: 0, delivery: 'IN_APP_ONLY' }) }
    render(<ReportCenterWorkspace/>)
    await waitFor(() => expect(document.querySelectorAll('[data-testid=run-delivery]')).toHaveLength(3))
    const states = [...document.querySelectorAll('[data-testid=run-delivery]')].map(e => e.getAttribute('data-state')).sort()
    expect(states).toEqual(['FAILED', 'NOT_CONFIGURED', 'SENT'])
    expect(screen.getByText(/no verified e-mail/)).toBeInTheDocument()
    expect(screen.getByText('E-mail not configured')).toBeInTheDocument()
  })

  it('draws a grouped result as bars and keeps unknown and access-required groups as their own bars, never zero', async () => {
    history.replaceState(null, '', `/app/saved-reports?id=${report}`)
    replies = { 'reporting/definitions': () => json(center()), [`reporting/definitions/${report}/result`]: () => json({ definitionId: report, asOf: at, from: null, to: null,
      columns: ['dueState', 'count'], grouped: true, total: 3, offset: 0, limit: 100, hasMore: false, basis: 'LIVE',
      coverage: { vessels: 1, read: 1, notCollected: 0, unreadable: 0, partial: true },
      rows: [{ cells: ['EXPIRED', '4'], withheld: [] }, { cells: [null, '2'], withheld: [] }, { cells: [null, '1'], withheld: ['dueState'] }] }) }
    const user = userEvent.setup()
    render(<ReportCenterWorkspace/>)
    const chart = await screen.findByTestId('report-chart')
    const bars = [...chart.querySelectorAll('.bar-list-row')]
    expect(bars).toHaveLength(3)
    expect(bars.map(b => b.querySelector('.bar-list-value')!.textContent)).toEqual(['4', '2', '1'])
    expect(chart.querySelector('.bar-list-label [data-state=UNKNOWN]')).toBeInTheDocument()
    expect(chart.querySelector('.bar-list-label [data-state=ACCESS_REQUIRED]')).toBeInTheDocument()
    await user.click(within(chart).getByRole('radio', { name: /Table/ }))
    expect(within(screen.getByTestId('report-chart')).getByTestId('report-result')).toBeInTheDocument()
  })
})
