import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PeopleWorkspace, readPeopleRoute } from './PeopleWorkspace'
import { contractCopy } from './HrContractScreens'
import { decodeHr } from './hr-api'
import { contractShape, contractTypeShape, exitPlanShape, transferShape } from './hr-contract-api'
import { placementApi } from './hr-placement-api'
import { changeAppLanguage } from '../i18n'

// SCREENS-HR-CONTRACT: contracts, leaving and company transfer in people-workspace. Fictional people and companies only.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555'
const id = '11111111-1111-4111-8111-111111111111', companyId = '22222222-2222-4222-8222-222222222222', otherCompany = '88888888-8888-4888-8888-888888888888'
const employmentId = '33333333-3333-4333-8333-333333333333', targetId = '99999999-9999-4999-8999-999999999999'
const typeId = '66666666-6666-4666-8666-666666666666', personId = '77777777-7777-4777-8777-777777777777', leaveId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'
const at = '2027-02-01T05:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const person = { id: personId, displayName: 'FICTIONAL Person', nameState: 'Visible' }
const contract = (patch: object = {}) => ({ id, employmentId, personId, legalEntityId: companyId, contractTypeId: typeId, contractTypeCode: 'SYN', contractTypeName: 'FICTIONAL type', previousContractId: null,
  replacedById: null, kind: 'Initial', code: 'CT-1', rank: 'Primary', validFrom: '2027-01-01', lastDay: '2027-12-31', effectiveLastDay: '2027-12-31', zoneId: 'Europe/Istanbul', sourceKind: 'Document', sourceRef: 'REG-1',
  evidenceState: 'Verified', state: 'Active', phase: 'Running', attention: 'NoticeNotConfigured', endLastDay: null, endSourceRef: null, endReasonCode: null, submittedAt: at, activatedAt: at, documentFileId: null, revision: 4, version: 9,
  allowedActions: ['Renew', 'Correct', 'RequestEnd'], person, stateChanges: [], ...patch })
const impact = (patch: object = {}) => ({ items: [{ kind: 'LeaveRequest', recordId: leaveId, state: 'Submitted', from: at, to: '2027-02-09T05:00:00Z', blocks: false }], hidden: 0, blocked: false, changedSinceSubmission: false, ...patch })
const exit = (patch: object = {}) => ({ id, employmentId, personId, legalEntityId: companyId, endAt: at, reasonCode: 'PersonDecision', handoverRef: null, state: 'InReview', submittedAt: at, approvedAt: null, appliedAt: null,
  revision: 2, version: 7, allowedActions: ['Approve', 'Return', 'Cancel'], impact: impact(), person, stateChanges: [], ...patch })
const transfer = (patch: object = {}) => ({ id, personId, sourceEmploymentId: employmentId, sourceLegalEntityId: companyId, targetEmploymentId: targetId, targetLegalEntityId: otherCompany, boundaryAt: at, reasonCode: 'AgreedByParties',
  checklistRef: 'CHK-1', state: 'PartlyApproved', submittedAt: at, sourceApprovedAt: at, targetApprovedAt: null, appliedAt: null, revision: 3, version: 5, allowedActions: ['ApproveTarget', 'Return', 'Cancel'],
  impact: impact({ items: [] }), person, stateChanges: [], ...patch })
const contractType = (patch: object = {}) => ({ id: typeId, legalEntityId: companyId, code: 'SYN', name: 'FICTIONAL type', noticeDays: null, state: 'Active', approvedAt: at, revision: 2, version: 5, allowedActions: ['Retired'], stateChanges: [], ...patch })
const employment = (patch: object = {}) => ({ id: employmentId, personId, legalEntityId: companyId, employeeNo: 'SYN-1', employmentType: 'Employee', startAt: '2026-01-01T00:00:00Z', endAt: null, state: 'Active', activatedAt: at,
  revision: 2, version: 3, canApprove: false, stateChanges: null, person, ...patch })
const caps = { legalEntityRead: false, legalEntityWrite: false, personRead: true, personWrite: false, personVerify: false, identityWrite: false, employmentRead: true, employmentWrite: true,
  employmentApprove: true, organizationRead: false, organizationWrite: false, organizationApprove: false, assignmentRead: false, assignmentWrite: false, assignmentApprove: false, actualRecord: false, credentialRead: false }
const noLeave = { read: false, write: false, approve: false, cancelApprove: false, typeWrite: false, balanceWrite: false, balanceApprove: false, calendarRead: false, absenceRead: false, absenceCapture: false, absenceVerify: false }
const all = { read: true, write: true, verify: true, activate: true, typeWrite: true, transferRead: true, transferWrite: true, transferApprove: true }
const none = Object.fromEntries(Object.keys(all).map(k => [k, false])) as typeof all

const noFiles = { items: [] as object[], canUpload: false, canOpen: false, available: true, maxBytes: 1048576, allowedTypes: ['application/pdf', 'image/jpeg', 'image/png'] }
let files = noFiles
const departmentId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb', ruleRef = { id: typeId, code: 'SYN-CL', name: 'FICTIONAL checklist', revisionNo: 2 }
const place = (patch: object = {}) => ({ id, employmentId, personId, legalEntityId: companyId, employeeNo: 'SYN-1', departmentId, departmentName: 'FICTIONAL Operations', positionTitle: 'FICTIONAL planner', departmentRole: 'Head',
  managerEmploymentId: targetId, managerEmployeeNo: 'SYN-9', manager: person, managerLeft: false, effectiveFrom: '2027-01-01', effectiveTo: null, phase: 'Current', sourceRef: null, state: 'Approved', submittedAt: at, approvedAt: at,
  revision: 3, version: 6, allowedActions: [] as string[], person, stateChanges: [], ...patch })
const item = (number: number, patch: object = {}) => ({ number, title: 'FICTIONAL item ' + number, category: 'Handover', required: true, state: 'Open', reference: null, at: null, allowedActions: ['Complete'], ...patch })
const checklist = (patch: object = {}) => ({ rule: ruleRef, allowedActions: [], checklist: { id: leaveId, process: 'Exit', subjectId: id, rule: ruleRef, settled: false, createdAt: at, revision: 1, version: 4,
  steps: [item(1), item(2, { required: false, allowedActions: ['Complete', 'NotApplicable'] })], ...patch } })
const unconfigured = { rule: null as object | null, checklist: null as object | null, allowedActions: [] as string[] }
let places: object[] = [], steps: object = unconfigured, due: object[] = []
const fetcher = vi.fn()
let capabilities = caps, contracts = all, row = contract(), plan = exit(), move = transfer(), job = employment(), reply = () => json({ id })
let writes: { url: string; init: RequestInit }[] = []
const body = (i = 0) => JSON.parse(String(writes[i].init.body)) as Record<string, unknown>
const reads = (part: string) => fetcher.mock.calls.map(([url]) => String(url)).filter(url => url.includes(part))
const open = (path: string) => { history.replaceState(null, '', '/app/people-workspace/' + path); render(<PeopleWorkspace/>) }
const form = async (name: string) => within(await screen.findByRole('form', { name, hidden: true }))
const list = (item: { stateChanges: unknown }, patch: object = {}) => json({ items: [{ ...item, stateChanges: null, ...patch }], truncated: false })
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  capabilities = caps; contracts = all; row = contract(); plan = exit(); move = transfer(); job = employment(); reply = () => json({ id }); writes = []; files = noFiles; places = []; steps = unconfigured; due = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST' || init?.method === 'PUT') { writes.push({ url, init }); return reply() }
    if (url.endsWith('hr/workspace')) return json({ capabilities, legalEntities: [{ id: companyId, code: 'DEMO', name: 'FICTIONAL company', status: 'Active', hrTimeZone: 'Europe/Istanbul' },
      { id: otherCompany, code: 'OTHER', name: 'FICTIONAL other', status: 'Active', hrTimeZone: 'Europe/Istanbul' }], vessels: [], positions: [], truncated: false, leave: noLeave, contracts,
      shifts: { templateRead: false, templateWrite: false, templateApprove: false, rosterRead: false, rosterWrite: false, rosterApprove: false, attendanceRead: false, attendanceCapture: false, attendanceVerify: false, self: false, accountWrite: false, accountApprove: false }, rules: { read: false, write: false, approve: false } })
    if (url.includes('hr/contract-types')) return json({ items: [contractType()], truncated: false })
    if (url.includes('hr/placements?')) return json({ items: places, truncated: false })
    if (url.includes('hr/checklists?')) return json(steps)
    if (url.includes('hr/contract-attention')) return json({ items: due, truncated: false })
    if (url.includes('hr/departments?')) return json({ items: [{ id: departmentId, legalEntityId: companyId, code: 'OPS', name: 'FICTIONAL Operations', parentId: null, state: 'Active', effectiveFrom: at, effectiveTo: null,
      approvedAt: at, revision: 2, version: 2, canApprove: false, stateChanges: null }], truncated: false })
    if (/hr\/contracts(?:\?|$)/.test(url)) return list(row, { allowedActions: [] })
    if (/hr\/contracts\/[^/]+\/files$/.test(url)) return json(files)
    if (url.includes('hr/contracts/')) return json(row)
    if (/hr\/exit-plans(?:\?|$)/.test(url)) return list(plan, { allowedActions: [], impact: null })
    if (url.includes('hr/exit-plans/')) return json(plan)
    if (/hr\/transfers(?:\?|$)/.test(url)) return list(move, { allowedActions: [], impact: null })
    if (url.includes('hr/transfers/')) return json(move)
    if (url.endsWith(`hr/employments/${employmentId}`)) return json(job)
    if (url.includes('hr/employments?')) return json({ items: [job, employment({ id: targetId, legalEntityId: otherCompany, employeeNo: 'SYN-2', state: 'Draft', startAt: at, activatedAt: null })], truncated: false })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('accepts only closed shapes without pay or personal numbers', () => {
  expect(decodeHr(contractShape, contract()).lastDay).toBe('2027-12-31')
  for (const bad of [{ state: 'Expired' }, { salary: 1 }, { validFrom: '2027-02-30' }, { validFrom: at }, { allowedActions: ['Delete'] }]) expect(() => decodeHr(contractShape, contract(bad))).toThrow()
  expect(decodeHr(contractTypeShape, contractType()).noticeDays).toBeNull()
  expect(() => decodeHr(contractTypeShape, contractType({ noticeDays: '30' }))).toThrow()
  expect(decodeHr(exitPlanShape, exit()).impact?.items).toHaveLength(1)
  expect(() => decodeHr(exitPlanShape, exit({ impact: { items: [] } }))).toThrow()
  expect(() => decodeHr(exitPlanShape, exit({ severance: 0 }))).toThrow()
  expect(decodeHr(transferShape, transfer()).state).toBe('PartlyApproved')
  expect(() => decodeHr(transferShape, transfer({ state: 'Active' }))).toThrow()
})

it('reads closed routes without any query', () => {
  const read = (path: string) => readPeopleRoute('/app/people-workspace/contracts' + path)
  const expected: [string, object][] = [['', { page: 'contracts' }], ['/types', { page: 'types' }], ['/leaving', { page: 'leaving' }], ['/transfers', { page: 'transfers' }], ['/new', { page: 'new-contract', id: '' }],
    [`/new/${employmentId}`, { page: 'new-contract', id: employmentId }], [`/${id}`, { page: 'contract', id }], [`/leaving/new/${employmentId}`, { page: 'new-exit', id: employmentId }], [`/leaving/${id}`, { page: 'exit', id }],
    ['/transfers/new', { page: 'new-transfer', id: '' }], [`/transfers/${id}`, { page: 'transfer', id }]]
  for (const [path, contractsRoute] of expected) expect(read(path)).toEqual({ view: 'contracts', contracts: contractsRoute })
  for (const path of ['?state=Draft', '/x', '/new/x', `/types/${id}`, `/${id}/x`, '/leaving/types', '/transfers/new/x']) expect(read(path).view).toBe('invalid')
})

it('shows no contract without a contract permission and requests none', async () => {
  contracts = none; open('contracts')
  expect(await screen.findByText('You are not authorized to see this section.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Company transfers' })).toBeNull()
  expect(screen.getByRole('button', { name: 'Leaving' })).toBeTruthy() // exit plans belong to employment
  expect(reads('hr/contract')).toHaveLength(0)
})

it('saves a draft contract with calendar days and without a document', async () => {
  const user = userEvent.setup(); open(`contracts/new/${employmentId}`)
  const f = await form('New contract')
  await user.selectOptions(f.getByLabelText(/^Contract type/), typeId); await user.type(f.getByLabelText(/^Code/), 'CT-9'); await user.selectOptions(f.getByLabelText(/^Main or additional/), 'Primary')
  await user.type(f.getByLabelText(/^First day/), '2027-03-01')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body()).toEqual({ employmentId, previousContractId: null, kind: 'Initial', contractTypeId: typeId, code: 'CT-9', rank: 'Primary', validFrom: '2027-03-01', lastDay: null, sourceKind: null, sourceRef: null })
  await waitFor(() => expect(window.location.pathname).toBe(`/app/people-workspace/contracts/${id}`))
})

it('never edits an approved contract: a correction is a new version with its own document', async () => {
  const user = userEvent.setup(); open(`contracts/${id}`)
  const f = await form('Prepare correction')
  expect(screen.queryByRole('form', { name: 'Edit draft', hidden: true })).toBeNull()
  expect(screen.getByText('No reminder: notice days are not configured for this type.')).toBeTruthy()
  expect((f.getByLabelText(/^First day/) as HTMLInputElement).value).toBe('2027-01-01')
  expect((f.getByLabelText(/^Source reference/) as HTMLInputElement).value).toBe('') // the old document is not evidence for the new version
  await user.type(f.getByLabelText(/^Code/), 'CT-1'); await user.clear(f.getByLabelText(/^Last day/)); await user.type(f.getByLabelText(/^Last day/), '2027-11-30')
  await user.click(f.getByRole('button', { name: 'Save draft', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body()).toMatchObject({ previousContractId: id, kind: 'Correction', code: 'CT-1', validFrom: '2027-01-01', lastDay: '2027-11-30', sourceRef: null })
})

it('explains why an author may not approve and sends the approval of somebody else', async () => {
  row = contract({ state: 'InReview', phase: null, attention: null, activatedAt: null, allowedActions: [] }); open(`contracts/${id}`)
  expect(await screen.findByText(/Anyone who wrote or changed any version of this content cannot approve it/)).toBeTruthy()
  row = contract({ state: 'InReview', phase: null, attention: null, activatedAt: null, allowedActions: ['Activate', 'Return', 'Reject'] })
  const user = userEvent.setup(); await user.click(screen.getByRole('button', { name: 'Refresh' }))
  await user.click((await form('Approve contract')).getByRole('button', { name: 'Approve contract', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/contracts\/[^/]+\/decision$/)
  expect(body()).toEqual({ expectedVersion: 9, action: 'Activate', reasonCode: null })
})

it('replaces the one-person end on the employment card by a plan', async () => {
  const user = userEvent.setup(); open(`employment/${employmentId}`)
  await screen.findByRole('heading', { name: 'Contracts and changes' })
  expect(screen.queryByText('End record')).toBeNull()
  await screen.findAllByText('FICTIONAL Person')
  await user.click(screen.getByRole('button', { name: 'Plan end of employment' }))
  const f = await form('Plan end of employment')
  await user.type(f.getByLabelText(/^End/), '2027-02-01T08:00'); await user.selectOptions(f.getByLabelText(/^Reason/), 'PersonDecision')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body()).toEqual({ employmentId, endAt: '2027-02-01T05:00:00.000Z', reasonCode: 'PersonDecision', handoverRef: null })
})

it('lists open leave beside the exit plan and offers no way to close it there', async () => {
  plan = exit({ impact: impact({ hidden: 2, blocked: true, changedSinceSubmission: true }), allowedActions: ['Return', 'Cancel'] }); open(`contracts/leaving/${id}`)
  const section = within(await screen.findByRole('region', { name: 'Records that still depend on this employment' }))
  expect(section.getByText('This step closes none of these records. Follow each of them up on its own page.')).toBeTruthy()
  expect(section.getByText('Waiting for approval')).toBeTruthy()
  expect(section.getByText(/Records you are not authorized to see: 2/)).toBeTruthy()
  expect(section.getByText(/Ending an account link does not close the account/)).toBeTruthy()
  expect(section.getAllByRole('alert')).toHaveLength(2)
  expect(section.getAllByRole('button')).toHaveLength(1) // only the link to the leave request
  expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
})

it('links published shifts and unverified attendance to their plan', async () => {
  const row = (kind: string, state: string) => ({ kind, recordId: leaveId, state, from: at, to: null, blocks: false })
  plan = exit({ impact: impact({ items: [row('ShiftRoster', 'Published'), row('ShiftAttendance', 'Recorded')] }) }); open(`contracts/leaving/${id}`)
  const section = within(await screen.findByRole('region', { name: 'Records that still depend on this employment' }))
  expect(section.getByText('Published')).toBeTruthy(); expect(section.getByRole('button', { name: 'Shift plans' })).toBeTruthy()
  await userEvent.click(section.getByRole('button', { name: 'Attendance' }))
  expect(location.pathname).toBe(`/app/people-workspace/shifts/${leaveId}/attendance`)
})

it('never reads a missing dependency list as "nothing depends on it"', async () => {
  plan = { ...exit(), impact: null } as unknown as typeof plan; open(`contracts/leaving/${id}`)
  // U-19: an answer the page cannot read says that retrying does not help, unlike a plain load failure.
  expect(await screen.findByText(/^The answer of the server is not in the form this page expects/)).toBeTruthy()
  expect(screen.queryByText('No dependent record was found.')).toBeNull()
})

it('offers only a draft employment in another company as transfer target and shows a refusal as text', async () => {
  reply = () => json({ code: 'hr_transfer_reserved' }, 409)
  const user = userEvent.setup(); open(`contracts/transfers/new/${employmentId}`)
  const f = await form('New company transfer'), target = f.getByLabelText(/^Employment in receiving company/) as HTMLSelectElement
  expect([...target.options].map(o => o.value)).toEqual(['', targetId])
  await user.selectOptions(target, targetId); await user.selectOptions(f.getByLabelText(/^Reason/), 'AgreedByParties'); await user.type(f.getByLabelText(/^Checklist reference/), 'CHK-1')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  expect(await screen.findByText(/This employment is part of an open company transfer/)).toBeTruthy()
  expect(body()).toEqual({ sourceEmploymentId: employmentId, targetEmploymentId: targetId, reasonCode: 'AgreedByParties', checklistRef: 'CHK-1' })
})

it('approves the open side of a transfer only', async () => {
  const user = userEvent.setup(); open(`contracts/transfers/${id}`)
  const f = await form('Approve for receiving company')
  expect(screen.queryByRole('form', { name: 'Approve for leaving company', hidden: true })).toBeNull()
  expect(screen.getByText('No dependent record was found.')).toBeTruthy()
  await user.click(f.getByRole('button', { name: 'Approve for receiving company', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body()).toEqual({ expectedVersion: 5, action: 'ApproveTarget', reasonCode: null })
})

it('keeps an empty notice setting empty', async () => {
  const user = userEvent.setup(); open('contracts/types')
  expect(await screen.findByText('Notice days not configured')).toBeTruthy()
  const f = await form('Add contract type')
  await user.selectOptions(f.getByLabelText(/^Company/), companyId); await user.type(f.getByLabelText(/^Code/), 'NEW'); await user.type(f.getByLabelText(/^Name(?! –)/), 'FICTIONAL')
  await user.click(f.getByRole('button', { name: 'Save draft', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body()).toEqual({ legalEntityId: companyId, code: 'NEW', name: 'FICTIONAL', noticeDays: null })
})

it('is readable in Turkish', async () => {
  await changeAppLanguage('tr', false); open('contracts')
  expect(contractCopy.tr.v_EndRequested).toBe('Bitiş istendi')
  expect(await screen.findByRole('heading', { name: 'Sözleşmeler' })).toBeTruthy()
  expect(await screen.findByText(/bildirim günü yapılandırılmadı/)).toBeTruthy()
})

it('shows the document of a draft, sends exactly the chosen bytes and keeps no file name', async () => {
  const fileId = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc', stored = { id: fileId, contractId: id, name: 'contract.pdf', mime: 'application/pdf', length: 4, state: 'CleanTransport', current: true, createdAt: at, version: 1 }
  row = contract({ state: 'Draft', phase: null, attention: null, activatedAt: null, submittedAt: null, evidenceState: 'PendingVerification', allowedActions: ['Edit', 'Submit'] })
  files = { ...files, canUpload: true }
  reply = () => json({ ...stored, state: writes.at(-1)!.init.method === 'PUT' ? 'CleanTransport' : 'Pending', current: false })
  open(`contracts/${id}`)
  const form = await screen.findByRole('form', { name: 'Add document' }), input = within(form).getByLabelText('Choose a PDF, PNG or JPEG file')
  const chosen = new File(['%PDF'], 'FICTIONAL private name.pdf', { type: 'application/pdf' })
  Object.defineProperty(chosen, 'arrayBuffer', { value: async () => new Uint8Array([37, 80, 68, 70]).buffer }) // jsdom has no File.arrayBuffer
  vi.spyOn(crypto.subtle, 'digest').mockResolvedValue(new Uint8Array(32).buffer) // jsdom buffers belong to another realm
  await userEvent.upload(input, chosen)
  await userEvent.click(within(form).getByRole('button', { name: 'Add document' }))
  await waitFor(() => expect(writes).toHaveLength(2))
  expect(body()).toEqual({ mime: 'application/pdf', length: 4, checksum: expect.stringMatching(/^[A-F0-9]{64}$/) })
  expect(writes[1].url).toContain(`contracts/${id}/files/${fileId}/bytes`)
  expect(JSON.stringify(writes.map(w => [w.url, w.init.headers]))).not.toContain('private name')
})
it('never offers a document the reader may not open and says when files are not set up', async () => {
  files = { ...files, items: [{ id: leaveId, contractId: id, name: 'contract.pdf', mime: 'application/pdf', length: 4, state: 'CleanTransport', current: true, createdAt: at, version: 1 }] }
  open(`contracts/${id}`)
  expect(await screen.findByText(contractCopy.en.documentNoOpen)).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Open document' })).toBeNull(); expect(screen.queryByRole('form', { name: 'Add document' })).toBeNull()
})
it('states that file storage is not configured instead of showing an empty upload', async () => {
  files = { ...files, available: false, maxBytes: 0 }
  open(`contracts/${id}`)
  expect(await screen.findByText(contractCopy.en.documentUnavailable)).toBeInTheDocument()
})

it('plans a new department, position and manager and shows a manager who has left', async () => {
  capabilities = { ...caps, organizationRead: true }; places = [place({ managerLeft: true })]
  const user = userEvent.setup(); open(`employment/${employmentId}`)
  const section = within(await screen.findByRole('region', { name: 'Department, position and manager' }))
  expect(await section.findByText('FICTIONAL Operations')).toBeTruthy(); expect(section.getByText(/no longer active/)).toBeTruthy()
  const f = await form('Plan a change')
  await user.selectOptions(f.getByLabelText(/^Department \(required\)/), departmentId); await user.type(f.getByLabelText(/^Position/), 'FICTIONAL lead'); await user.type(f.getByLabelText(/^Valid from/), '2027-03-01')
  expect(f.queryByRole('option', { name: /SYN-1/, hidden: true })).toBeNull() // nobody is the own manager
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/placements$/)
  expect(body(0)).toEqual({ employmentId, departmentId, positionTitle: 'FICTIONAL lead', departmentRole: 'Member', managerEmploymentId: null, effectiveFrom: '2027-03-01', sourceRef: null })
})

it('offers the approval of a place only to the person the server names and hides a department without permission', async () => {
  places = [place({ state: 'InReview', phase: null, approvedAt: null, departmentName: null, allowedActions: ['Approve', 'Return', 'Cancel'] })]
  const user = userEvent.setup(); open(`employment/${employmentId}`)
  expect(await screen.findByText('Department not visible with your permissions')).toBeTruthy()
  expect(screen.getByText(/An active department is needed/)).toBeTruthy(); expect(reads('hr/departments')).toHaveLength(0)
  await user.click((await form('Approve')).getByRole('button', { name: 'Approve' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/placements/${id}/decision$`)); expect(body(0)).toEqual({ expectedVersion: 6, action: 'Approve', reasonCode: null })
})

it('follows the company checklist of an end and never calls an unconfigured one settled', async () => {
  const user = userEvent.setup(); open(`contracts/leaving/${id}`)
  expect(await screen.findByText(/This does not mean that everything is settled/)).toBeTruthy(); expect(screen.getByText('A person with settings permission can enter it.')).toBeTruthy()
  expect(document.querySelector('[data-state="settled"]')).toBeNull()
  steps = checklist(); await user.click(screen.getByRole('button', { name: 'Refresh' }))
  expect(await screen.findByText('Required items are still open.')).toBeTruthy(); expect(screen.getByText(/SYN-CL · FICTIONAL checklist/)).toBeTruthy()
  expect(document.querySelectorAll('[data-step="1"] form')).toHaveLength(1)
  const f = within(document.querySelector<HTMLElement>('[data-step="1"]')!)
  await user.type(f.getByLabelText('Reference'), 'HND-1'); await user.click(f.getByRole('button', { name: 'Mark as done', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/checklists/${leaveId}/steps$`)); expect(body(0)).toEqual({ expectedVersion: 4, number: 1, action: 'Complete', reference: 'HND-1' })
})

it('refuses a checklist that claims to be settled with an open required item', async () => {
  steps = checklist({ settled: true })
  await expect(placementApi.checklist('Exit', id, new AbortController().signal)).rejects.toThrow()
})

it('links the follow-up of an end to the place where a person settles it', async () => {
  plan = exit({ impact: impact({ items: ['AccountLink', 'DepartmentHead', 'ReportingPerson'].map(kind => ({ kind, recordId: kind === 'ReportingPerson' ? targetId : id, state: 'Open', from: null, to: null, blocks: false })) }) })
  const user = userEvent.setup(); open(`contracts/leaving/${id}`)
  expect(await screen.findByRole('button', { name: /^Head of department, no successor/ })).toBeTruthy(); expect(screen.getByRole('button', { name: 'User account link' })).toBeTruthy()
  await user.click(screen.getByRole('button', { name: 'Person who needs a new manager' }))
  expect(window.location.pathname).toBe(`/app/people-workspace/employment/${targetId}`)
})

it('names the contracts that need action on the contract page', async () => {
  due = [contract({ attention: 'EndingSoon', allowedActions: [] })]; open('contracts')
  const section = within(await screen.findByRole('region', { name: 'Contracts that need action' }))
  expect(await section.findByText('The contract ends soon.')).toBeTruthy(); expect(reads('hr/contract-attention')).toHaveLength(1)
})

it('points to those contracts from the people page and stays silent when nothing is due', async () => {
  open('')
  await waitFor(() => expect(reads('hr/contract-attention')).toHaveLength(1))
  expect(screen.queryByRole('button', { name: /Contracts that need action/ })).toBeNull()
  due = [contract({ attention: 'Expired', allowedActions: [] })]; await userEvent.click(screen.getByRole('button', { name: 'Refresh' }))
  await userEvent.click(await screen.findByRole('button', { name: 'Contracts that need action: 1' }))
  expect(window.location.pathname).toBe('/app/people-workspace/contracts')
})

it('UAT2-DEFS lists contract types in a grid and opens only the allowed state changes in the side panel', async () => {
  const user = userEvent.setup(); open('contracts/types')
  await user.click(await screen.findByRole('button', { name: 'FICTIONAL type' }))
  const panel = within(screen.getByTestId('contract-type-detail'))
  expect(panel.getByText('SYN')).toBeTruthy()
  // allowedActions: ['Retired'] only; no approve form is rendered for an active type.
  expect(panel.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
  expect(panel.getAllByRole('form', { hidden: true })).toHaveLength(1)
})
