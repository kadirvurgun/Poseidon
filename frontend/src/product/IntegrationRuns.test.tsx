import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../i18n'
import type { CommandRow } from './command-dashboard-api'
import { factText, rowStateText } from './CommandDashboardWorkspace'
import { IntegrationDefinitionWorkspace, readDefinitionRoute } from './IntegrationDefinitionWorkspace'
import { blockerText, healthText, integrationCopyOf, rowCodeText, runErrorText, runtimeText } from './integration-definition-view'
import { emptyConnector, healthStates, runtimeStates } from './integration-definition-api'
import { activationStates, decodeActivation, decodeRun, decodeRunOptions, errorCodes, fileText, maxFileBytes, runStates, triggers } from './integration-run-api'
import { techActor, techTenant } from './technical-records-test-fixtures'

// 63.02 §9-14 and §18: an approved connector in use and its runs. Synthetic FICTIONAL data only.
const id = (n: number) => `88888888-8888-4888-8888-${String(n).padStart(12, '0')}`
const connectorId = id(1), mappingId = id(2), activationId = id(3), runId = id(4), starter = id(5), reviewer = id(6), at = '2026-12-04T08:00:00Z', vessel = { id: id(7), code: 'FICTIONAL-1', name: 'Synthetic Vessel' }, company = { id: id(8), code: 'FICTIONAL-C1', name: 'Synthetic Company' }
const reasonText = 'FICTIONAL reason for the test'
const head = (over = {}) => ({ id: connectorId, company, code: 'FICTIONAL-FILE-IN', versionNo: 1, revision: 3, version: 4, state: 'APPROVED', contentHash: 'a'.repeat(64), approvedVersionNo: 1, runtimeState: 'READY', healthState: 'UNKNOWN', missing: [], activationBlockers: [],
  history: [], people: [], canEdit: false, canSubmit: false, canDecide: false, canRevise: false, canRetire: false, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '63.02-rev3:s3-s7', ...over })
const content = { ...emptyConnector(), name: 'FICTIONAL file', connectorType: 'FILE_IMPORT', direction: 'INBOUND', protocol: 'CONTROLLED_FILE', domainCodes: ['equipment'] }
const connector = { head: head(), content, endpoint: null, securityFields: 'AVAILABLE', allowList: 'CONFIGURED', otherVersions: [] }
const connectors = { items: [{ id: connectorId, company, code: 'FICTIONAL-FILE-IN', name: 'FICTIONAL file', connectorType: 'FILE_IMPORT', direction: 'INBOUND', versionNo: 1, approvedVersionNo: 1, state: 'APPROVED', runtimeState: 'ACTIVE', healthState: 'HEALTHY', savedAt: at }], offset: 0, limit: 25, hasMore: false, canWrite: false, allowList: 'CONFIGURED' }
const options = (over = {}) => ({ connectorId, versionNo: 1, revision: 3, direction: 'INBOUND', domains: ['equipment'], blockers: [], author: false, canActivate: true, vessels: [vessel], mappings: [{ id: mappingId, code: 'FICTIONAL-FILE-MAP', versionNo: 2, revision: 6, targetSchema: 'equipment' }], ...over })
const activation = (over = {}) => ({ id: activationId, connectorId, connectorCode: 'FICTIONAL-FILE-IN', connectorVersionNo: 1, mappingCode: 'FICTIONAL-FILE-MAP', mappingVersionNo: 2, vessel, category: 'equipment', direction: 'INBOUND', protocol: 'CONTROLLED_FILE', state: 'ACTIVE', healthState: 'UNKNOWN',
  lastRunState: null, lastAttemptAt: null, lastSuccessAt: null, intervalSeconds: null, nextRunAt: null, missing: [], openRunId: null, activatedBy: reviewer, activatedAt: at, reason: reasonText, changedBy: null, changeReason: null, endedAt: null, people: [], version: 1,
  canPause: true, canResume: false, canEnd: true, canStart: false, canUpload: true, sampleFile: true, ...over })
const row = (over = {}) => ({ id: runId, connectorId, connectorCode: 'FICTIONAL-FILE-IN', connectorName: null, vessel, category: 'equipment', direction: 'INBOUND', trigger: 'FILE', dryRun: false, state: 'STAGED', errorCode: null, totalRows: 2, mappedRows: 1, attempts: 1, createdAt: at, savedAt: at, ...over })
const run = (over = {}, rowOver = {}) => ({ run: row(rowOver), connectorVersionNo: 1, mappingCode: 'FICTIONAL-FILE-MAP', mappingVersionNo: 2, protocol: 'CONTROLLED_FILE', sourceHash: 'b'.repeat(64), httpStatus: null, maxAttempts: 4, lastAttemptAt: at, nextAttemptAt: null, endedAt: null, startedBy: starter,
  reviewedBy: null, reviewedAt: null, replayOfId: null, replayedById: null, importBatchId: null, results: [{ number: 1, outcome: 'MAPPED', codes: [] }, { number: 2, outcome: 'REJECT_ROW', codes: ['name:VALUE_NOT_READABLE', 'IDENTITY_REPEATED'] }],
  content: { state: 'AVAILABLE', headers: ['record_key', 'name'], rows: [['FICTIONAL-7', 'Synthetic pump']], document: null }, history: [{ revision: 1, state: 'STAGED', code: null, reason: null, actorId: starter, at }], people: [], version: 2,
  canAccept: true, canReject: true, canCancel: false, canReplay: false, canDownload: false, ...over })
const pageOf = (items: unknown[]) => ({ items, offset: 0, limit: 25, hasMore: false })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(search: string, answers: Record<string, unknown>, write: () => Response = () => json({})) {
  window.history.replaceState(null, '', '/app/connector-catalog' + search)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST') return write()
    return Object.hasOwn(answers, route) ? json(answers[route]) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch); render(<IntegrationDefinitionWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST').map(([url, init]) => ({ path: String(url).replace(/^.*\/api\/v1\//, ''), body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
const openConnector = (o: unknown, activations: unknown[], write?: () => Response) => open(`?id=${connectorId}`, { 'integration/connectors': connectors, [`integration/connectors/${connectorId}`]: connector, [`integration/run-options/${connectorId}`]: o, 'integration/activations': pageOf(activations) }, write)
const openRun = (value: ReturnType<typeof run>, extra = {}) => open(`?run=${runId}`, { 'integration/runs': pageOf([value.run]), [`integration/runs/${runId}`]: value, ...extra })
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('routes, contracts and words', () => {
  it('opens the runs on the catalog only', () => {
    expect(readDefinitionRoute({ pathname: '/app/connector-catalog', search: '?tab=runs' })).toMatchObject({ runs: true, run: null, invalid: false }); expect(readDefinitionRoute({ pathname: '/app/connector-catalog', search: `?run=${runId}` })).toMatchObject({ runs: true, run: runId, invalid: false })
    for (const [screenId, search] of [['integration-mapping', '?tab=runs'], ['integration-mapping', `?run=${runId}`], ['connector-catalog', '?tab=x'], ['connector-catalog', '?run=x'], ['connector-catalog', `?run=${runId}&tab=runs`]]) expect(readDefinitionRoute({ pathname: `/app/${screenId}`, search }).invalid).toBe(true)
  })
  it('refuses a state that a run or a connection cannot have', () => {
    expect(decodeRun(run()).version).toBe(2); expect(decodeActivation(activation()).state).toBe('ACTIVE'); expect(decodeRunOptions(options()).canActivate).toBe(true)
    expect(() => decodeRun(run({ endedAt: at }, { state: 'ACCEPTED' }))).toThrow(); expect(() => decodeRun(run({ endedAt: at, reviewedBy: starter, reviewedAt: at }, { state: 'ACCEPTED' }))).toThrow(); expect(() => decodeRun(run({ endedAt: at }))).toThrow()
    expect(() => decodeRun(run({ content: { state: 'ACCESS_REQUIRED', headers: [], rows: [], document: null } }))).toThrow(); expect(() => decodeRun(run({}, { state: 'DONE' }))).toThrow(); expect(() => decodeRun(run({ secret: 'x' }))).toThrow()
    expect(() => decodeActivation(activation({ healthState: 'HEALTHY' }))).toThrow(); expect(() => decodeActivation(activation({ missing: ['worker'] }))).toThrow(); expect(() => decodeRunOptions(options({ author: true }))).toThrow(); expect(() => decodeRunOptions(options({ blockers: ['worker'] }))).toThrow()
  })
  it.each(locales)('has a word for every state and cause in %s', async language => {
    await changeAppLanguage(language, false)
    const x = integrationCopyOf(language), i = x.i as Readonly<Record<string, string>>
    for (const key of [...runStates.map(s => 'rs_' + s), ...triggers.map(s => 'tr_' + s)]) expect(i[key], key).toBeTruthy()
    for (const code of errorCodes) expect(runErrorText(code, x.i), code).not.toBe(code)
    for (const s of [...runtimeStates, ...activationStates]) expect(runtimeText(s, x)).not.toBe(s)
    for (const s of healthStates) expect(healthText(s, x)).not.toBe(s)
    for (const code of ['approved_version', 'webhook_receiver', 'endpoint_allow_list', 'endpoint_not_listed', 'token_address', 'secret_broker', 'worker', 'approved_mapping', 'connector_domain', 'retired']) expect(blockerText(code, x)).not.toBe(code)
    for (const code of ['IDENTITY_REPEATED', 'SOURCE_TYPE_INVALID', 'FIELD_PARTLY_MISSING']) expect(rowCodeText(`name:${code}`, x)).not.toContain(code)
  })
  it('names a run on the command pages', () => {
    const line: CommandRow = { section: 'connector_events', kind: 'IntegrationRun', sourceId: runId, vesselId: vessel.id, reference: 'FICTIONAL-FILE-IN', title: 'equipment', state: 'DEAD_LETTER', severity: null, dueDate: null, at, reasons: ['INTEGRATION_TIMEOUT'], href: null, facts: [] }
    expect(rowStateText('en', line)).toBe('Failed, no more automatic attempts'); expect(factText('en', 'IntegrationRun', { key: 'attempts', value: '4' })).toEqual({ label: 'Attempts', value: '4' })
  })
  it('sends no empty and no oversized file', async () => {
    expect(await fileText(new File(['{}'], 'a.json'))).toBe(btoa('{}')); expect(await fileText(new File([], 'a.json'))).toBeNull(); expect(await fileText(new File([new Uint8Array(maxFileBytes + 1)], 'a.json'))).toBeNull()
  })
})

describe('a connector in use', () => {
  it('is put into use for a vessel with the approved mapping version and a reason', async () => {
    const writes = openConnector(options(), []), user = userEvent.setup(), form = within(await screen.findByRole('group', { name: 'Put into use' })), act = form.getByRole('button', { name: 'Put into use' })
    await user.selectOptions(form.getByLabelText('Vessel'), vessel.id); await user.selectOptions(form.getByLabelText('Field assignments'), mappingId); expect(act).toBeDisabled(); await user.type(form.getByLabelText(/^Reason/), reasonText); await user.click(act)
    expect(writes()[0]).toMatchObject({ path: 'integration/activations', body: { connectorId, connectorRevision: 3, mappingId, mappingRevision: 6, vesselId: vessel.id, domain: null, reason: reasonText } })
  })
  it('tells an author that another person puts it into use', async () => {
    openConnector(options({ author: true, canActivate: false }), [])
    expect(await screen.findByText(/^A person who wrote the definition or the mapping/)).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Put into use' })).toBeNull()
  })
  it('reads a file as a check first and refuses other file types', async () => {
    const writes = openConnector(options(), [activation()]), user = userEvent.setup({ applyAccept: false }), input = await screen.findByLabelText(/^File/)
    await user.upload(input, new File(['a;b'], 'a.csv')); await user.click(screen.getByRole('button', { name: 'Read the file' })); expect(await screen.findByText(/^Choose a JSON or XLSX file/)).toBeInTheDocument(); expect(writes()).toHaveLength(0)
    await user.upload(input, new File(['{"rows":[]}'], 'a.json')); await user.click(screen.getByRole('button', { name: 'Read the file' })); await waitFor(() => expect(writes()).toHaveLength(1))
    expect(writes()[0]).toMatchObject({ path: `integration/activations/${activationId}/file`, body: { dryRun: true, format: 'JSON', content: btoa('{"rows":[]}') } }); await waitFor(() => expect(window.location.search).toBe(`?run=${String(writes()[0].body.id)}`))
  })
  it('names what is missing, offers no start then, and pauses with a reason', async () => {
    const writes = openConnector(options(), [activation({ missing: ['endpoint_not_listed'], healthState: 'BLOCKED', canUpload: false, sampleFile: false })]), user = userEvent.setup()
    expect(await screen.findByText('The address is not on the list of allowed addresses')).toBeInTheDocument(); expect(screen.getByText('Cannot run now')).toBeInTheDocument(); expect(screen.queryByRole('button', { name: /Read the file|Start a run/ })).toBeNull()
    const use = within(document.querySelector<HTMLElement>('[data-activation]')!); await user.type(use.getByLabelText(/^Reason/), reasonText); await user.click(use.getByRole('button', { name: 'Pause' }))
    expect(writes()[0]).toEqual({ path: `integration/activations/${activationId}/state`, body: { expectedVersion: 1, action: 'PAUSE', reason: reasonText } })
  })
  it('shows the definition to a person without the right to see runs', async () => {
    open(`?id=${connectorId}`, { 'integration/connectors': connectors, [`integration/connectors/${connectorId}`]: connector })
    expect(await screen.findByRole('heading', { name: 'FICTIONAL-FILE-IN' })).toBeInTheDocument(); expect(screen.queryByText('In use for vessels')).toBeNull()
  })
  it('says in words why a command was refused', async () => {
    openConnector(options(), [activation({ canUpload: false, canStart: true })], () => json({ code: 'integration_run_open' }, 409)); await userEvent.setup().click(await screen.findByRole('button', { name: 'Start a run' }))
    expect(await screen.findByText('Another run is still open. Finish it first.')).toBeInTheDocument()
  })
})

describe('a run', () => {
  it('shows the rows and the refused rows and is accepted with a reason', async () => {
    const writes = openRun(run()), user = userEvent.setup(); expect(await screen.findByText('Synthetic pump')).toBeInTheDocument()
    expect(document.querySelector('[data-row="2"]')).toHaveTextContent('The same record is in the content more than once'); expect(document.querySelector('[data-row="1"]')).toBeNull(); expect(screen.getByText(/The records change only when you check and complete this import/)).toBeInTheDocument()
    const accept = screen.getByRole('button', { name: 'Accept' }); expect(accept).toBeDisabled(); await user.type(screen.getByLabelText(/^Reason/), reasonText); await user.click(accept)
    expect(writes()[0]).toEqual({ path: `integration/runs/${runId}/review`, body: { expectedVersion: 2, reason: reasonText, decision: 'ACCEPT', assignmentId: null } })
  })
  it('leads the reviewer to the import', async () => {
    openRun(run({ reviewedBy: reviewer, reviewedAt: at, endedAt: at, importBatchId: id(9), canAccept: false, canReject: false }, { state: 'ACCEPTED' }))
    expect(await screen.findByRole('button', { name: 'Continue with the import' })).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Accept' })).toBeNull()
  })
  it('hides content that the reader may not see', async () => {
    openRun(run({ content: { state: 'ACCESS_REQUIRED', headers: [], rows: [], document: null }, canAccept: false, canReject: false }))
    expect(await screen.findByText('You do not have permission to see this content.')).toBeInTheDocument(); expect(within(screen.getByTestId('integration-run')).queryByRole('table')).toBeNull()
  })
  it('never calls an unknown result delivered and repeats it only on request of a person', async () => {
    const writes = openRun(run({ results: [], content: { state: 'AVAILABLE', headers: [], rows: [], document: '{"schema":"poseidon.export.v1"}' }, reviewedBy: reviewer, reviewedAt: at, mappingCode: null, mappingVersionNo: null, canAccept: false, canReject: false, canCancel: true, canReplay: true },
      { state: 'UNKNOWN', direction: 'OUTBOUND', errorCode: 'RESULT_UNKNOWN' })), user = userEvent.setup()
    expect(await screen.findByText(/^First ask the other system whether the data arrived/)).toBeInTheDocument(); expect(document.querySelector('[data-error]')).toHaveTextContent('The data was sent, but no clear answer came back')
    await user.type(screen.getByLabelText(/^Reason/), reasonText); await user.click(screen.getByRole('button', { name: 'Repeat' })); expect(writes()[0]).toMatchObject({ path: `integration/runs/${runId}/replay`, body: { expectedVersion: 2, reason: reasonText } })
  })
})
