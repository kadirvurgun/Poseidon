import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import type { CommandRow } from './command-dashboard-api'
import { factText, rowStateText } from './CommandDashboardWorkspace'
import { IntegrationDefinitionWorkspace, readDefinitionRoute } from './IntegrationDefinitionWorkspace'
import { decodeConnector, decodeConnectorPage, decodeDryRun, decodeMapping, emptyConnector, emptyMapping, stepChoices, stepKey } from './integration-definition-api'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// connector-catalog and integration-mapping; 63.02 §3-7. Synthetic FICTIONAL data and .invalid addresses only.
const id = (n: number) => `77777777-7777-4777-8777-${String(n).padStart(12, '0')}`
const connectorId = id(1), mappingId = id(2), owner = id(3), at = '2026-12-04T08:00:00Z', company = { id: id(4), code: 'FICTIONAL-C1', name: 'Synthetic Company' }, hash = 'a'.repeat(64)
const head = (over = {}) => ({ id: connectorId, company, code: 'FICTIONAL-ERP', versionNo: 2, revision: 5, version: 9, state: 'DRAFT', contentHash: hash, approvedVersionNo: 1, runtimeState: 'NOT_CONFIGURED', healthState: 'UNKNOWN', missing: ['endpoint', 'secret_ref'],
  activationBlockers: ['endpoint_allow_list', 'secret_broker', 'worker'], history: [{ revision: 1, versionNo: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at, actorId: owner }], people: [{ id: owner, roles: ['master'] }],
  canEdit: true, canSubmit: false, canDecide: false, canRevise: false, canRetire: false, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '63.02-rev3:s3-s7', ...over })
const content = { ...emptyConnector(), name: 'FICTIONAL ERP feed', connectorType: 'PULL_API', direction: 'INBOUND', protocol: 'HTTPS_JSON', domainCodes: ['vessel'], ownerId: owner }
const connector = (over = {}, headOver = {}) => ({ head: head(headOver), content, endpoint: null, securityFields: 'AVAILABLE', allowList: 'NOT_CONFIGURED', otherVersions: [{ versionNo: 1, state: 'APPROVED', savedAt: at, content }], ...over })
const row = { id: connectorId, company, code: 'FICTIONAL-ERP', name: 'FICTIONAL ERP feed', connectorType: 'PULL_API', direction: 'INBOUND', versionNo: 2, approvedVersionNo: 1, state: 'DRAFT', runtimeState: 'NOT_CONFIGURED', healthState: 'UNKNOWN', savedAt: at }
const page = (over = {}) => ({ items: [row], offset: 0, limit: 25, hasMore: false, canWrite: true, allowList: 'NOT_CONFIGURED', ...over })
const options = { companies: [company], people: [{ id: owner, roles: ['master'] }], endpoints: [] as unknown[] }
const target = { code: 'vessel', templateVersion: 'v1', fingerprint: 'b'.repeat(64), fields: [{ key: 'record_key', type: 'STRING', required: true, writable: true, defaultable: false }, { key: 'notes', type: 'STRING', required: false, writable: true, defaultable: true },
  { key: 'base_version', type: 'INT64', required: false, writable: false, defaultable: false }] }
const entry = { targetField: 'record_key', sourcePaths: ['/vessel/id'], literal: null, separator: null, steps: [stepChoices.TRIM], defaultValue: null, errorPolicy: 'REJECT_ROW', notes: null }
const mapped = { ...emptyMapping('vessel'), sourceFields: [{ path: '/vessel/id', type: 'STRING', stable: true }], entries: [entry], identityPaths: ['/vessel/id'] }
const ref = { id: connectorId, code: 'FICTIONAL-ERP', name: null, state: 'APPROVED' }
const mapping = (over = {}, headOver = {}) => ({ head: head({ id: mappingId, code: 'FICTIONAL-MAP', missing: [], canSubmit: true, ...headOver }), connector: ref, content: mapped, target, canDryRun: true, otherVersions: [], ...over })
const mappingPage = { items: [{ id: mappingId, connector: ref, code: 'FICTIONAL-MAP', targetSchema: 'vessel', entries: 1, versionNo: 2, approvedVersionNo: 1, state: 'DRAFT', runtimeState: 'NOT_CONFIGURED', savedAt: at }], offset: 0, limit: 25, hasMore: false, canWrite: true }
const result = (over = {}) => ({ outcome: 'MAPPED', codes: [], results: [{ targetField: 'record_key', state: 'VALUE', value: 'FICTIONAL-1', code: null, defaultApplied: false }], ...over })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(screenId: 'connector-catalog' | 'integration-mapping', value: unknown, { write = () => json(value), canWrite = true, offered = options }: { write?: () => Response; canWrite?: boolean; offered?: typeof options } = {}) {
  const catalog = screenId === 'connector-catalog', record = catalog ? connectorId : mappingId, base = catalog ? 'integration/connectors' : 'integration/mappings'
  window.history.replaceState(null, '', `/app/${screenId}?id=${record}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write()
    if (route === base) return json(catalog ? page({ canWrite, allowList: offered.endpoints.length ? 'CONFIGURED' : 'NOT_CONFIGURED' }) : { ...mappingPage, canWrite })
    if (route === `${base}/${record}`) return json(value)
    return canWrite && route === 'integration/connector-options' ? json(offered) : canWrite && route === 'integration/mapping-options' ? json({ connectors: [ref], targets: [target] }) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<IntegrationDefinitionWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), init: init!, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('routes and contracts', () => {
  it('accepts both screens with one definition and refuses everything else', () => {
    expect(readDefinitionRoute({ pathname: '/app/integration-mapping', search: `?id=${mappingId}` })).toEqual({ screen: 'integration-mapping', id: mappingId, run: null, runs: false, invalid: false })
    expect(readDefinitionRoute({ pathname: '/app/connector-catalog/', search: '' })).toEqual({ screen: 'connector-catalog', id: null, run: null, runs: false, invalid: false })
    for (const [pathname, search] of [['/app/connector-catalog', '?id=x'], ['/app/connector-catalog', '?vessel=' + techVessel], [`/app/connector-catalog/${connectorId}`, ''], ['/app/integration-mapping', `?id=${mappingId}&id=${mappingId}`]])
      expect(readDefinitionRoute({ pathname, search }).invalid).toBe(true)
  })
  it('refuses a definition in use without an approved version and a healthy one that is not in use', () => {
    expect(decodeConnector(connector(), connectorId).head.code).toBe('FICTIONAL-ERP'); expect(decodeConnectorPage(page()).items).toHaveLength(1)
    for (const over of [{ runtimeState: 'ACTIVE', approvedVersionNo: null }, { runtimeState: 'RUNNING' }, { healthState: 'HEALTHY' }, { healthState: 'GOOD' }, { state: 'ACTIVE' }]) { expect(() => decodeConnector(connector({}, over))).toThrow(); expect(() => decodeMapping(mapping({}, over))).toThrow() }
    expect(() => decodeConnectorPage(page({ items: [{ ...row, healthState: 'HEALTHY' }] }))).toThrow()
  })
  it('refuses a secret value and security fields that the reader may not see', () => {
    const secretRef = { secretId: 'erp/feed-key', versionRef: '1' }
    expect(decodeConnector(connector({ content: { ...content, secretRef } })).content.secretRef).toEqual(secretRef)
    expect(() => decodeConnector(connector({ content: { ...content, secretRef: { ...secretRef, value: 'FICTIONAL' } } }))).toThrow()
    expect(decodeConnector(connector({ securityFields: 'ACCESS_REQUIRED' })).endpoint).toBeNull()
    expect(() => decodeConnector(connector({ securityFields: 'ACCESS_REQUIRED', content: { ...content, secretRef } }))).toThrow()
    expect(() => decodeConnector(connector({ securityFields: 'ACCESS_REQUIRED', otherVersions: [{ versionNo: 1, state: 'APPROVED', savedAt: at, content: { ...content, endpointPolicyCode: 'ERP' } }] }))).toThrow()
  })
  it('accepts only the closed conversion steps and an honest check result', () => {
    for (const step of Object.values(stepChoices)) expect(decodeMapping(mapping({ content: { ...mapped, entries: [{ ...entry, steps: [step] }] } })).content.entries[0].steps.map(stepKey)).toEqual([stepKey(step)])
    expect(() => decodeMapping(mapping({ content: { ...mapped, entries: [{ ...entry, steps: [{ op: 'EVAL', mode: null, locale: null, format: null }] }] } }))).toThrow()
    expect(decodeDryRun(result()).outcome).toBe('MAPPED'); expect(() => decodeDryRun(result({ codes: ['IDENTITY_MISSING'] }))).toThrow()
    expect(() => decodeDryRun(result({ results: [{ targetField: 'record_key', state: 'ERROR', value: null, code: 'VALUE_NOT_READABLE', defaultApplied: false }] }))).toThrow()
  })
})

describe('connector definitions', () => {
  it('says what blocks activation and offers no control of a connection before it is in use', async () => {
    open('connector-catalog', connector({}, { state: 'APPROVED', missing: [], canEdit: false, canRevise: true, canRetire: true }))
    expect(await screen.findByText(/An address cannot be chosen and activation is blocked/)).toBeInTheDocument()
    const detail = within(screen.getByRole('complementary', { name: 'FICTIONAL-ERP' })); expect(detail.getByText('Text approved')).toBeInTheDocument(); expect(detail.getByText('Health').nextSibling).toHaveTextContent('Unknown')
    expect([...document.querySelectorAll('[data-blocker]')].map(e => e.getAttribute('data-blocker'))).toEqual(['endpoint_allow_list', 'secret_broker', 'worker'])
    expect(screen.queryByRole('button', { name: /activate|connect$|test|pause|start the connection/i })).toBeNull()
  })
  it('saves a draft with the name of a store entry and the listed address of the company only', async () => {
    const offered = { ...options, endpoints: [{ companyId: company.id, code: 'ERP-FEED', address: 'https://erp.example.invalid/v1' }, { companyId: id(9), code: 'OTHER', address: 'https://other.example.invalid' }] }
    const writes = open('connector-catalog', connector(), { offered }), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft' })); const address = screen.getByLabelText('Allowed address'); expect(within(address).queryByRole('option', { name: /OTHER/ })).toBeNull()
    await user.selectOptions(address, 'ERP-FEED'); await user.type(screen.getByLabelText('Name of the secret store entry'), 'erp/feed-key'); expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
    await user.type(screen.getByLabelText('Version of the entry'), '1'); await user.selectOptions(screen.getByLabelText('Start of a run'), 'INTERVAL'); expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
    await user.type(screen.getByLabelText(/^Interval in seconds/), '300'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const [sent] = writes(); expect(sent.url).toMatch(new RegExp(`integration/connectors/${connectorId}/draft$`)); expect(sent.init.method).toBe('PUT')
    expect(sent.body).toEqual({ expectedVersion: 9, content: { ...content, endpointPolicyCode: 'ERP-FEED', secretRef: { secretId: 'erp/feed-key', versionRef: '1' }, schedule: { mode: 'INTERVAL', intervalSeconds: 300 } } })
    expect((sent.init.headers as Record<string, string>)['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })
  it('says in words that a secret was refused', async () => {
    open('connector-catalog', connector(), { write: () => json({ code: 'secret_material_not_allowed' }, 422) }); const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft' })); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('The text looks like a password, a key or a token. Nothing was saved.')).toBeInTheDocument()
  })
  it('offers a decision only when the server allows it, with a reason and the reviewed text', async () => {
    const writes = open('connector-catalog', connector({}, { state: 'IN_REVIEW', missing: [], canEdit: false, canDecide: true })), user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve the text' }); expect(approve).toBeDisabled(); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review done'); await user.click(approve)
    // UAT2-DEFS: an approval is irreversible, so it is confirmed in place first.
    expect(writes()).toHaveLength(0); await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Approve the text' }))
    expect(writes()[0].body).toEqual({ expectedVersion: 9, contentHash: hash, decision: 'APPROVE', reason: 'FICTIONAL review done' })
  })
  it('shows a reader the definition without the address, the store entry and any action', async () => {
    open('connector-catalog', connector({ securityFields: 'ACCESS_REQUIRED' }, { state: 'IN_REVIEW', missing: [], canEdit: false }), { canWrite: false })
    expect(await screen.findByText('You do not have permission to see the address and the name of the secret store entry.')).toBeInTheDocument(); expect(screen.queryByText('Allowed address')).toBeNull()
    expect(screen.getByText('A person who wrote any version cannot decide.')).toBeInTheDocument()
    for (const label of ['Edit draft', 'New', 'Approve the text', 'Retire', 'Submit for review']) expect(screen.queryByRole('button', { name: label })).toBeNull()
  })
  it('creates an empty draft', async () => {
    const writes = open('connector-catalog', connector()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New' })); const save = screen.getByRole('button', { name: 'Save draft' }); await user.type(screen.getByLabelText(/^Short code/), 'fictional'); expect(save).toBeDisabled()
    // UAT5: the form opens in the side panel next to the list instead of replacing the page body.
    expect(screen.getByTestId('definition-form')).toContainElement(save); expect(document.querySelector('[data-grid-id="definitions-connector-catalog"]')).not.toBeNull()
    await user.clear(screen.getByLabelText(/^Short code/)); await user.type(screen.getByLabelText(/^Short code/), 'FICTIONAL-2'); await user.click(save)
    expect(writes()[0].body).toMatchObject({ companyId: company.id, code: 'FICTIONAL-2', content: emptyConnector() })
  })
})

describe('field mappings', () => {
  it('checks made-up values and says what is missing instead of calling the row good', async () => {
    const writes = open('integration-mapping', mapping(), { write: () => json(result({ outcome: 'REJECT_ROW', codes: ['IDENTITY_MISSING'], results: [{ targetField: 'record_key', state: 'ERROR', value: null, code: 'TARGET_REQUIRED', defaultApplied: false }] })) }), user = userEvent.setup()
    expect(await screen.findByText(/^Use only made-up values\./)).toBeInTheDocument(); await user.click(screen.getByRole('button', { name: 'Check' }))
    expect(writes()[0].url).toMatch(new RegExp(`integration/mappings/${mappingId}/dry-run$`)); expect(writes()[0].body).toEqual({ expectedRevision: 5, values: [{ path: '/vessel/id', state: 'MISSING', value: null }] })
    expect(await screen.findByText('The identifying field has no value')).toBeInTheDocument(); expect(document.querySelector('[data-outcome="REJECT_ROW"]')).toHaveTextContent('Refuse the row'); expect(screen.queryByText('All sample values could be assigned')).toBeNull()
  })
  it('keeps an explicitly empty value apart from a missing one', async () => {
    const writes = open('integration-mapping', mapping(), { write: () => json(result()) }), user = userEvent.setup()
    await user.selectOptions(await screen.findByLabelText('Status'), 'NULL'); await user.click(screen.getByRole('button', { name: 'Check' })); expect(await screen.findByText('FICTIONAL-1')).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Status'), 'VALUE'); await user.type(screen.getByLabelText('Value'), 'FICTIONAL-7'); await user.click(screen.getByRole('button', { name: 'Check' }))
    expect(writes().map(w => w.body.values)).toEqual([[{ path: '/vessel/id', state: 'NULL', value: null }], [{ path: '/vessel/id', state: 'VALUE', value: 'FICTIONAL-7' }]])
  })
  it('builds an assignment from the closed lists and never offers a field that only POSEIDON sets', async () => {
    const writes = open('integration-mapping', mapping()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft' })); const add = screen.getByLabelText('Add target field'); expect([...add.querySelectorAll('option')].map(o => o.value)).toEqual(['', 'notes'])
    await user.type(screen.getByLabelText(/^Path/), 'vessel name'); await user.selectOptions(screen.getByLabelText('Type'), 'STRING'); expect(screen.getByRole('button', { name: 'Add source field' })).toBeDisabled()
    await user.clear(screen.getByLabelText(/^Path/)); await user.type(screen.getByLabelText(/^Path/), '/vessel/remark'); await user.click(screen.getByRole('button', { name: 'Add source field' }))
    await user.selectOptions(add, 'notes'); const save = screen.getByRole('button', { name: 'Save draft' }); expect(save).toBeDisabled(); const notes = within(screen.getByRole('group', { name: /\(notes\)/ }))
    await user.selectOptions(notes.getByLabelText('Source field'), '/vessel/remark'); await user.selectOptions(notes.getByLabelText('Conversion step'), 'CASE_UPPER_tr-TR'); await user.selectOptions(notes.getByLabelText('If a value cannot be read'), 'QUARANTINE_ROW'); await user.click(save)
    expect(writes()[0].body).toEqual({ expectedVersion: 9, content: { ...mapped, sourceFields: [...mapped.sourceFields, { path: '/vessel/remark', type: 'STRING', stable: false }],
      entries: [entry, { targetField: 'notes', sourcePaths: ['/vessel/remark'], literal: null, separator: null, steps: [{ op: 'CASE', mode: 'UPPER', locale: 'tr-TR', format: null }], defaultValue: null, errorPolicy: 'QUARANTINE_ROW', notes: null }] } })
  })
  it('names the target field in the list of open points', async () => {
    open('integration-mapping', mapping({}, { missing: ['target_required:record_key', 'connector_direction'], canSubmit: false }))
    expect(await screen.findByText('The connector does not receive data')).toBeInTheDocument(); expect(document.querySelector('[data-missing="target_required:record_key"]')).toHaveTextContent(/^Required field without an assignment: .+\(record_key\)$/)
  })
})

describe('stored exchange records on the command pages', () => {
  const line = (kind: string, state: string): CommandRow => ({ section: 'import_batches', kind, sourceId: id(1), vesselId: null, reference: null, title: null, state, severity: null, dueDate: null, at: null, reasons: [], href: null, facts: [] })
  it('names states and facts with words and never as a connection state', () => {
    expect(rowStateText('en', line('IntegrationDefinition', 'APPROVED'))).toBe('Text approved'); expect(rowStateText('en', line('IntegrationDefinition', 'DRAFT'))).toBe('Draft')
    expect(rowStateText('en', line('ImportBatch', 'PREVIEWED'))).toBe('Checked, not imported'); expect(rowStateText('en', line('OfflineReceipt', 'MATERIAL_CONFLICT'))).toBe('Conflict, a decision is needed')
    expect(factText('en', 'ImportBatch', { key: 'row_count', value: '3' })).toEqual({ label: 'Number of rows', value: '3' })
  })
})

// PO6-D (PO UAT 23.12.2026 "Filtre düğmesi yok"): the definition columns carry filters, so both screens show the grid's Filter button.
describe('PO6-D definition filters', () => {
  it.each(['connector-catalog', 'integration-mapping'] as const)('shows the Filter button on %s', async screenId => {
    open(screenId, screenId === 'connector-catalog' ? connector() : mapping())
    await screen.findByTestId(screenId)
    const toggle = await screen.findByRole('button', { name: /^Filter/ })
    expect(toggle.classList.contains('entity-grid__filter-toggle')).toBe(true)
    await userEvent.setup().click(toggle)
    expect(screen.getByRole('combobox', { name: 'Status filter' })).toBeInTheDocument()
  })
})
