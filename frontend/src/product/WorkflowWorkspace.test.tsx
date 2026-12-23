import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../i18n'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'
import { decodeDefinition, decodePage, decodeRun, decodeSteps, emptyNode, nextId, settingKeys, subjectTypes, waysOf, type Content, type ModuleStep } from './workflow-api'
import { readWorkflowRoute, WorkflowWorkspace } from './WorkflowWorkspace'
import { fieldName, missingText, stepName, subjectName, valueName, waitingState, workflowCopyOf } from './workflow-view'

// workflow-engine; 13.02 paragraph:111 and 54.03 Rev4. Synthetic FICTIONAL data only.
const id = (n: number) => `88888888-8888-4888-8888-${String(n).padStart(12, '0')}`
const definitionId = id(1), owner = id(2), second = id(3), at = '2026-12-04T08:00:00Z', company = { id: id(4), code: 'FICTIONAL-C1', name: 'Synthetic Company' }, hash = 'a'.repeat(64)
const decision: ModuleStep = { code: 'DECISION', permission: 'hse.risk.approve', appointment: false, humanOnly: true, excluded: ['AUTHOR', 'SUBMITTER'], after: [], outcomes: ['APPROVE', 'RETURN'], held: false }
const edge = (from: string, to: string, outcome: Content['edges'][number]['outcome']) => ({ from, to, outcome, priority: null, condition: null })
const content: Content = { name: 'FICTIONAL risk steps', risk: 'HIGH', ownerId: owner, notes: null,
  nodes: [emptyNode('start', 'START'), emptyNode('check', 'VALIDATE'), emptyNode('step_decision', 'APPROVAL', 'DECISION'), { ...emptyNode('approved', 'END'), result: 'APPROVED' }, emptyNode('back', 'RETURN')],
  edges: [edge('start', 'check', 'NEXT'), edge('check', 'back', 'FAIL'), edge('check', 'step_decision', 'PASS'), edge('step_decision', 'back', 'RETURN'), edge('step_decision', 'approved', 'APPROVE')] }
const fields = [{ key: 'work_type', type: 'ENUM', values: ['HOT_WORK', 'OTHER'] }, { key: 'stop_work_required', type: 'BOOLEAN', values: [] }]
const blockers = ['business_calendar', 'approver_mapping']
const definition = (over = {}) => ({ id: definitionId, company, subjectType: 'RISK_ASSESSMENT', code: 'FICTIONAL_RISK', versionNo: 2, revision: 5, version: 9, state: 'DRAFT', contentHash: hash, approvedVersionNo: 1, publishedVersionNo: null, runtimeState: 'NOT_PUBLISHED', openRuns: 0, missing: [],
  activationBlockers: blockers, content, moduleSteps: [decision], fields, processes, history: [{ revision: 1, versionNo: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at, actorId: owner }], people: [{ id: owner, roles: ['master'] }],
  otherVersions: [{ versionNo: 1, state: 'APPROVED', savedAt: at, content }], canEdit: true, canSubmit: false, canDecide: false, canApprove: false, canRevise: false, canRetire: false, canSimulate: true, canPublish: false, canUnpublish: false, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '54.03-rev4:s2-s11', ...over })
const row = { id: definitionId, company, subjectType: 'RISK_ASSESSMENT', code: 'FICTIONAL_RISK', name: 'FICTIONAL risk steps', risk: 'HIGH', versionNo: 2, approvedVersionNo: 1, publishedVersionNo: null, state: 'APPROVED', runtimeState: 'NOT_PUBLISHED', savedAt: at }
const page = (over = {}) => ({ items: [row], offset: 0, limit: 25, hasMore: false, canWrite: true, ...over })
const none = (state: string) => ({ state, total: null, partial: false, rows: [] as unknown[] })
const processes = [{ processId: 'P-14', title: 'Risk / değişiklik / MOC', sourceStatus: 'SOURCE', state: 'REVIEW_REQUIRED', sourceRef: '13.06 Modül - Ekran - Veri row 106' }]
const subject = (code: string, waiting: unknown, over = {}) => ({ code, group: 'SAFETY', href: '/app/risk-assessment', waitingStates: ['IN_REVIEW'], steps: [decision], waiting, processes, ...over })
const steps = (over = {}) => ({ asOf: at, subjects: [subject('RISK_ASSESSMENT', { state: 'AVAILABLE', total: 12, partial: true, rows: [{ id: id(7), reference: 'FICTIONAL-RA-1', title: null, state: 'IN_REVIEW', at, href: `/app/risk-assessment/${techVessel}?id=${id(7)}`, vesselId: techVessel, vesselName: 'FICTIONAL Tug One' }] }, { steps: [{ ...decision, held: true }] }),
  subject('RISK_TEMPLATE', none('UNAVAILABLE')), subject('MANAGEMENT_OF_CHANGE', none('NOT_COLLECTED')), subject('TUG_DAILY_LOG', none('OWNER_SCREEN'), { group: 'OPERATIONS', steps: [{ ...decision, permission: null, appointment: true }] }),
  subject('PARAMETER_CHANGE', { state: 'AVAILABLE', total: 0, partial: false, rows: [] }, { group: 'ADMINISTRATION', steps: [{ ...decision, humanOnly: false }] })],
  settings: [{ key: 'delegation', state: 'OTHER_SCREEN', href: '/app/user-admin' }, { key: 'deadline', state: 'THIS_SCREEN', href: null }, { key: 'reminder', state: 'THIS_SCREEN', href: null }, { key: 'escalation', state: 'THIS_SCREEN', href: null }],
  canReadDefinitions: true, sourceVersion: '54.03-rev4:s2-s11', ...over })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open({ record = null as unknown, view = steps(), write = () => json(record), canWrite = true, search = '' } = {}) {
  window.history.replaceState(null, '', `/app/workflow-engine${record ? `?id=${definitionId}` : search}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write()
    if (route === 'workflows/steps') return json(view)
    if (route === 'workflows/definitions') return json(page({ canWrite }))
    if (route === `workflows/definitions/${definitionId}`) return json(record)
    return canWrite && route === 'workflows/definition-options' ? json({ companies: [company], people: [{ id: owner, roles: ['master'] }, { id: second, roles: ['dpa'] }], subjectTypes: ['RISK_ASSESSMENT', 'TOWAGE_PLAN'] }) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<WorkflowWorkspace/>)
  return { fetch, writes: () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), method: init!.method, headers: init!.headers as Record<string, string>, body: JSON.parse(String(init!.body)) as { content: Content } & Record<string, unknown> })) }
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('route and contract', () => {
  it('accepts the page with one definition and refuses everything else', () => {
    expect(readWorkflowRoute({ pathname: '/app/workflow-engine', search: `?id=${definitionId}` })).toEqual({ tab: null, id: definitionId, invalid: false })
    expect(readWorkflowRoute({ pathname: '/app/workflow-engine', search: '?tab=tasks' })).toEqual({ tab: 'tasks', id: null, invalid: false }); expect(readWorkflowRoute({ pathname: '/app/workflow-engine', search: '?tab=definitions' })).toEqual({ tab: 'definitions', id: null, invalid: false }); expect(readWorkflowRoute({ pathname: '/app/workflow-engine', search: `?run=${definitionId}` })).toEqual({ tab: 'runs', id: definitionId, invalid: false })
    for (const [pathname, search] of [['/app/workflow-engine', '?id=x'], ['/app/workflow-engine', '?tab=other'], ['/app/workflow-engine', `?tab=runs&run=${definitionId}`], ['/app/workflow-engine', '?vessel=' + techVessel], [`/app/workflow-engine/${definitionId}`, ''], ['/app/workflow-engine', `?id=${definitionId}&id=${definitionId}`]]) expect(readWorkflowRoute({ pathname, search }).invalid).toBe(true)
  })
  it('refuses an unknown use and a publication without its version', () => {
    expect(decodeDefinition(definition(), definitionId).code).toBe('FICTIONAL_RISK')
    for (const over of [{ runtimeState: 'ACTIVE' }, { runtimeState: 'PUBLISHED' }, { publishedVersionNo: 1 }, { canPublish: true, activationBlockers: blockers }, { state: 'PUBLISHED' }, { instances: 1 }]) expect(() => decodeDefinition(definition(over))).toThrow()
    expect(() => decodeDefinition(definition(), second)).toThrow(); expect(() => decodePage(page({ items: [{ ...row, runtimeState: 'ACTIVE' }] }))).toThrow()
    expect(() => decodeDefinition(definition({ content: { ...content, nodes: [{ ...content.nodes[0], kind: 'COMMAND' }] } }))).toThrow()
  })
  it('refuses a number for a list that was not read, a foreign link and a record type outside the list', () => {
    expect(decodeSteps(steps()).subjects).toHaveLength(5)
    for (const bad of [subject('RISK_ASSESSMENT', { ...none('UNAVAILABLE'), total: 0 }), subject('RISK_ASSESSMENT', { ...none('AVAILABLE') }), subject('CONFIDENTIAL_REPORT', none('NOT_COLLECTED')), subject('RISK_ASSESSMENT', none('NOT_COLLECTED'), { href: 'https://other.example.invalid' })])
      expect(() => decodeSteps(steps({ subjects: [bad] }))).toThrow()
    expect(() => decodeSteps(steps({ subjects: [subject('RISK_ASSESSMENT', none('NOT_COLLECTED'), { steps: [{ ...decision, excluded: [] }] })] }))).toThrow()
  })
  it('accepts a blocked sample run only with its reason', () => {
    expect(decodeRun({ outcome: 'BLOCKED', code: 'SEPARATION_OF_DUTIES', trace: [] }).code).toBe('SEPARATION_OF_DUTIES')
    expect(() => decodeRun({ outcome: 'BLOCKED', code: null, trace: [] })).toThrow(); expect(() => decodeRun({ outcome: 'APPROVED', code: 'CONDITION_UNRESOLVED', trace: [] })).toThrow()
  })
  it('offers for a step of the module only the results of the module', () => {
    expect(waysOf(content.nodes[2], [decision])).toEqual(['APPROVE', 'RETURN']); expect(waysOf(emptyNode('x', 'APPROVAL'), [decision])).toEqual(['APPROVE', 'REJECT', 'RETURN']); expect(nextId('END', [emptyNode('end_1', 'END')])).toBe('end_2')
  })
  it('has a word in every language for every code of the closed lists', async () => {
    for (const language of locales) {
      await changeAppLanguage(language, false); const x = workflowCopyOf(language)
      for (const code of subjectTypes) expect(subjectName(code, x)).not.toBe(code)
      for (const code of ['DECISION', 'TECHNICAL', 'SAFETY', 'OPERATIONS', 'VERIFY', 'EFFECTIVENESS', 'CLOSE', 'COMPLETE', 'EVIDENCE', 'SOURCE_SIDE', 'TARGET_SIDE']) expect(stepName(code, x)).not.toBe(code)
      for (const key of ['work_type', 'stop_work_required', 'change_type', 'temporary', 'criticality', 'extension_days', 'likelihood', 'exposure', 'safety_impact', 'declared_minutes', 'direction', 'target_schema']) expect(fieldName(key, x)).not.toBe(key)
      for (const [field, value] of [['work_type', 'NAVIGATION'], ['change_type', 'PROCEDURE'], ['criticality', 'IMPORTANT'], ['likelihood', 'MEDIUM'], ['exposure', 'CONFIRMED'], ['safety_impact', 'ACTUAL']]) expect(valueName(field, value, x)).not.toBe(value)
      for (const state of ['IN_REVIEW', 'REVIEW_NOT_RECORDED', 'ISSUED_UNVERIFIED', 'VERIFIED', 'PartlyApproved']) expect(waitingState(state, x)).not.toBe(state)
      for (const code of ['start_count', 'no_approved_end', 'no_human_approval', 'outcomes:x', 'start_incoming:x', 'end_result:x', 'route:x', 'votes:x', 'votes_all:x', 'named_people:x', 'edge_target:x', 'unreachable:x', 'cycle:x', 'fork:x', 'step_late:x', 'step_missing:DECISION',
        'step_bypassed:DECISION', 'step_repeated:DECISION', 'step_order:DECISION', 'named_account:x', 'name', 'risk', 'owner', 'owner_account']) expect(missingText(code, [], x).split(':')[0]).not.toBe(code.split(':')[0])
      for (const key of settingKeys) expect(x.settings[key]).toBeTruthy()
    }
  }, 20_000)
})

describe('steps that exist today', () => {
  it('shows the rule of the module and a number only for a list that was read', async () => {
    open(); const region = await screen.findByRole('region', { name: 'Approval steps today' }), one = (code: string) => region.querySelector<HTMLElement>(`[data-subject="${code}"]`)!
    expect(one('RISK_ASSESSMENT').querySelector('summary')).toHaveTextContent('Waiting: At least 12'); expect(one('RISK_ASSESSMENT')).toHaveTextContent('Permission: hse.risk.approve'); expect(one('RISK_ASSESSMENT')).toHaveTextContent('Cannot decide: the author, the person who submitted')
    expect(one('RISK_ASSESSMENT')).toHaveTextContent('You have this permission'); expect(one('RISK_ASSESSMENT')).toHaveTextContent('FICTIONAL-RA-1'); expect(one('RISK_TEMPLATE').querySelector('summary')).toHaveTextContent('The source could not be read. The state is unknown.')
    expect(one('RISK_TEMPLATE').querySelector('summary')).not.toHaveTextContent('0'); expect(one('MANAGEMENT_OF_CHANGE')).toHaveTextContent('No such record exists'); expect(one('TUG_DAILY_LOG')).toHaveTextContent('A duty appointment on the vessel is needed')
    expect(one('PARAMETER_CHANGE')).toHaveTextContent('Waiting: 0'); expect(one('PARAMETER_CHANGE')).toHaveTextContent('The module does not refuse an automation account'); expect(region).toHaveTextContent('Confidential safety reports and their investigation are left out on purpose.')
  })
  it('links every setting to the place where it is entered', async () => {
    open(); const region = await screen.findByRole('region', { name: 'Deadlines, reminders and delegation' })
    expect([...region.querySelectorAll('[data-setting]')].map(e => [e.getAttribute('data-setting'), e.textContent])).toEqual([['delegation', 'Managed on its owner page'], ['deadline', 'Working calendar and approvers'], ['reminder', 'Working calendar and approvers'], ['escalation', 'Working calendar and approvers']])
    expect(within(region).queryByRole('textbox')).toBeNull()
  })
  it('does not ask for definitions when the reader may not see them', async () => {
    const { fetch } = open({ view: steps({ canReadDefinitions: false, subjects: [] }) }); expect(await screen.findByText('You have no permission to read a record type of this list.')).toBeInTheDocument()
    expect(screen.getByText('No record is waiting for an approval right now.')).toBeInTheDocument()
    expect(fetch.mock.calls.some(([url]) => String(url).includes('workflows/definition'))).toBe(false); expect(screen.queryByRole('region', { name: 'Workflow definitions' })).toBeNull(); expect(screen.queryByRole('button', { name: 'New workflow definition' })).toBeNull()
  })
})

describe('workflow definitions', () => {
  it('never shows an approved definition as published and says what is missing', async () => {
    open({ record: definition({ state: 'APPROVED', canEdit: false, canRevise: true, canRetire: true, canSimulate: false }) }); const detail = within(await screen.findByRole('complementary', { name: 'FICTIONAL_RISK' }))
    expect(screen.getByText(/^A workflow definition never changes a module's own rules/)).toBeInTheDocument(); expect(detail.getByText('Text approved')).toHaveClass('risk-badge-open'); expect(detail.getByText('Use').nextSibling).toHaveTextContent('Not published')
    expect([...document.querySelectorAll('[data-blocker]')].map(e => e.getAttribute('data-blocker'))).toEqual(blockers); expect(screen.queryByRole('button', { name: /^publish/i })).toBeNull(); expect(document.querySelector('[data-blocker="business_calendar"]')).toHaveTextContent('No approved working calendar')
  })
  it('DESIGN-D6 draws the definition as a read-only diagram in its declared order', async () => {
    open({ record: definition({ state: 'APPROVED', canEdit: false, canRevise: true, canRetire: true, canSimulate: false }) }); await screen.findByRole('complementary', { name: 'FICTIONAL_RISK' })
    const diagram = screen.getAllByTestId('workflow-diagram')[0]
    expect([...diagram.querySelectorAll('[data-flow-node]')].map(e => e.getAttribute('data-flow-node'))).toEqual(content.nodes.map(n => n.id))
    expect(within(diagram).queryByRole('button')).toBeNull(); expect(within(diagram).queryByRole('textbox')).toBeNull()
  })
  it('publishes an approved version only with a reason and shows the version in use', async () => {
    const { writes } = open({ record: definition({ state: 'APPROVED', canEdit: false, canSimulate: false, activationBlockers: [], canPublish: true, canUnpublish: true, publishedVersionNo: 1, runtimeState: 'PUBLISHED', openRuns: 3 }) }), user = userEvent.setup(), publish = await screen.findByRole('button', { name: 'Publish the approved version' })
    expect(publish).toBeDisabled(); const panel = within(screen.getByTestId('workflow-detail')); expect(panel.getByText('Use').nextSibling).toHaveTextContent('Published: Version 1'); expect(screen.getByText('Open runs').nextSibling).toHaveTextContent('3'); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL put into use'); await user.click(publish)
    expect(writes()).toHaveLength(0); await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Publish the approved version' }))
    expect(writes()[0].url).toMatch(/\/publish$/); expect(writes()[0].body).toEqual({ expectedVersion: 9, reason: 'FICTIONAL put into use' })
  })
  it('creates a definition with the closed code form and lets the server fill the steps', async () => {
    const { writes } = open({ write: () => json(definition()), search: '?tab=definitions' }), user = userEvent.setup(); await user.click(await screen.findByRole('button', { name: 'New' })); const save = screen.getByRole('button', { name: 'Save draft' })
    // UAT5: the form opens in the side panel next to the list instead of replacing the page body.
    expect(screen.getByTestId('workflow-form')).toContainElement(save); expect(document.querySelector('[data-grid-id="workflow-definitions"]')).not.toBeNull()
    await user.selectOptions(screen.getByLabelText('Record type'), 'TOWAGE_PLAN'); await user.type(screen.getByLabelText(/^Short code/), 'fictional-1'); expect(save).toBeDisabled(); await user.clear(screen.getByLabelText(/^Short code/)); await user.type(screen.getByLabelText(/^Short code/), 'FICTIONAL_TOW'); await user.click(save)
    expect(writes()[0]).toMatchObject({ method: 'POST', body: { companyId: company.id, code: 'FICTIONAL_TOW', subjectType: 'TOWAGE_PLAN', name: null } }); expect(writes()[0].body).not.toHaveProperty('content')
  })
  it('adds a decision by two named people and keeps the step of the module as it is', async () => {
    const { writes } = open({ record: definition() }), user = userEvent.setup(); await user.click(await screen.findByRole('button', { name: 'Edit draft' }))
    expect(screen.getByTestId('workflow-form')).toContainElement(screen.getByLabelText('Type of step'))
    const own = within(screen.getByRole('group', { name: 'Decision (step_decision)' })); expect(own.queryByLabelText(/^Number of people/)).toBeNull(); expect(own.getByText(/The module decides who may take this step/)).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Type of step'), 'APPROVAL'); await user.click(screen.getByRole('button', { name: 'Add step' })); const added = within(screen.getByRole('group', { name: 'Additional decision (approval_1)' }))
    const people = added.getByLabelText(/^Number of people/); await user.clear(people); await user.type(people, '17'); expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled(); await user.clear(people); await user.type(people, '2')
    for (const box of within(added.getByRole('group', { name: 'Named people' })).getAllByRole('checkbox')) await user.click(box)
    await user.selectOptions(added.getByLabelText('Way out'), 'APPROVE'); await user.selectOptions(added.getByLabelText('Leads to'), 'step_decision'); await user.click(added.getByRole('button', { name: 'Add way out' }))
    const check = within(screen.getByRole('group', { name: 'Check of the record (check)' })); await user.selectOptions(check.getByLabelText('Passed → Leads to'), 'approval_1'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const [sent] = writes(); expect(sent.url).toMatch(new RegExp(`workflows/definitions/${definitionId}/draft$`)); expect(sent.method).toBe('PUT'); expect(sent.headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/); expect(sent.body.expectedVersion).toBe(9)
    expect(sent.body.content.nodes).toEqual([...content.nodes, { ...emptyNode('approval_1', 'APPROVAL'), people: 2, named: [owner, second] }]); expect(sent.body.content.edges).toContainEqual(edge('check', 'approval_1', 'PASS')); expect(sent.body.content.edges).toContainEqual(edge('approval_1', 'step_decision', 'APPROVE'))
  }, 20_000)
  it('builds a condition from the fields of the record type only', async () => {
    const route = emptyNode('route_1', 'ROUTE'), { writes } = open({ record: definition({ content: { ...content, nodes: [...content.nodes, route], edges: [...content.edges, edge('route_1', 'approved', 'IF')] } }) }), user = userEvent.setup(); await user.click(await screen.findByRole('button', { name: 'Edit draft' }))
    const group = within(screen.getByRole('group', { name: 'Choice by condition (route_1)' })), add = group.getByLabelText('Add field'), save = screen.getByRole('button', { name: 'Save draft' }); expect([...add.querySelectorAll('option')].map(o => o.value)).toEqual(['', 'work_type', 'stop_work_required'])
    await user.selectOptions(add, 'work_type'); expect(save).toBeDisabled(); await user.click(group.getByRole('checkbox', { name: 'Hot work' })); await user.type(group.getByLabelText(/^Priority/), '1'); await user.selectOptions(group.getByLabelText('Add field'), 'stop_work_required'); await user.selectOptions(group.getByLabelText('Conditions together'), 'ANY'); await user.click(save)
    expect(writes()[0].body.content.edges.at(-1)).toEqual({ from: 'route_1', to: 'approved', outcome: 'IF', priority: 1, condition: { match: 'ANY', tests: [{ field: 'work_type', op: 'IN', values: ['HOT_WORK'] }, { field: 'stop_work_required', op: 'IS_TRUE', values: [] }] } })
  })
  it('says in words which control of the module is missing', async () => {
    open({ record: definition({ missing: ['step_bypassed:DECISION', 'named_people:check', 'risk'] }) }); await screen.findByRole('complementary', { name: 'FICTIONAL_RISK' })
    expect(document.querySelector('[data-missing="step_bypassed:DECISION"]')).toHaveTextContent('A way to approval goes past a step of the module: Decision'); expect(document.querySelector('[data-missing="named_people:check"]')).toHaveTextContent('Too few named people: Check of the record (check)')
  })
  it('sends a decision with a reason and the reviewed text, and only when the server offers it', async () => {
    const { writes } = open({ record: definition({ state: 'IN_REVIEW', canEdit: false, canDecide: true, canApprove: true, canSimulate: false }) }), user = userEvent.setup(), approve = await screen.findByRole('button', { name: 'Approve the text' }); expect(approve).toBeDisabled()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review done'); await user.click(approve)
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Approve the text' })); expect(writes()[0].body).toEqual({ expectedVersion: 9, contentHash: hash, decision: 'APPROVE', reason: 'FICTIONAL review done' })
  })
  it('shows a reader no action and says that an author cannot decide', async () => {
    open({ record: definition({ state: 'IN_REVIEW', canEdit: false, canSimulate: false }), canWrite: false }); expect(await screen.findByText('A person who wrote any version cannot decide.')).toBeInTheDocument()
    for (const label of ['Edit draft', 'New workflow definition', 'Approve the text', 'Retire', 'Submit for review', 'Check']) expect(screen.queryByRole('button', { name: label })).toBeNull()
  })
  // UAT5 T26: a person named in the text may return or reject it but is never offered the approval.
  it('offers a named person no approval of the text that names them, only return and reject', async () => {
    open({ record: definition({ state: 'IN_REVIEW', canEdit: false, canDecide: true, canApprove: false, canSimulate: false }) })
    expect(await screen.findByText(/You are named in this text, so you cannot approve it/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Approve the text' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Return' })).toBeInTheDocument()
  })
  it('says in words that the text holds a step that is not supported', async () => {
    open({ record: definition(), write: () => json({ code: 'workflow_node_unsupported' }, 422) }); const user = userEvent.setup(); await user.click(await screen.findByRole('button', { name: 'Edit draft' })); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('The text holds a type of step that the product does not support.')).toBeInTheDocument()
  })
  it('tries a sample with made-up people and shows why it stopped', async () => {
    const { writes } = open({ record: definition(), write: () => json({ outcome: 'BLOCKED', code: 'SEPARATION_OF_DUTIES', trace: [{ nodeId: 'check', kind: 'VALIDATE', result: 'PASS' }, { nodeId: 'step_decision', kind: 'APPROVAL', result: 'SEPARATION_OF_DUTIES' }] }) }), user = userEvent.setup()
    const region = within(await screen.findByRole('region', { name: 'Try with sample input' })); await user.selectOptions(region.getByLabelText('Check of the record (check)'), 'true'); await user.selectOptions(region.getByLabelText('Person'), '0'); await user.selectOptions(region.getByLabelText('Decision'), 'APPROVE'); await user.click(region.getByRole('button', { name: 'Check' }))
    expect(writes()[0].url).toMatch(/\/simulate$/); expect(writes()[0].body).toEqual({ expectedRevision: 5, sample: { values: [], checks: [{ nodeId: 'check', passed: true }], votes: [{ nodeId: 'step_decision', person: 0, vote: 'APPROVE' }] } })
    expect(await region.findByText(/^Result of the sample: Stopped: one person would decide twice/)).toBeInTheDocument(); expect(document.querySelector('[data-outcome="BLOCKED"]')).toHaveTextContent('Check of the record (check): Passed')
  })
  it('sends a value that nobody typed as empty', async () => {
    const condition = { match: 'ALL' as const, tests: [{ field: 'stop_work_required', op: 'IS_TRUE', values: [] }] }, used = { ...content, nodes: [...content.nodes, emptyNode('route_1', 'ROUTE')], edges: [...content.edges, { ...edge('route_1', 'approved', 'IF'), priority: 1, condition }] }
    const { writes } = open({ record: definition({ content: used }), write: () => json({ outcome: 'BLOCKED', code: 'CONDITION_UNRESOLVED', trace: [] }) }), user = userEvent.setup(), region = within(await screen.findByRole('region', { name: 'Try with sample input' })); await user.click(region.getByRole('button', { name: 'Check' }))
    expect(writes()[0].body).toEqual({ expectedRevision: 5, sample: { values: [{ field: 'stop_work_required', state: 'NULL', value: null }], checks: [], votes: [] } }); expect(await region.findByText(/a value for a condition is empty or cannot be read/)).toBeInTheDocument()
  })
})

// UXF-06 (PO UAT 21.12.2026): the page opens on the grid of pending approvals; definitions are a grid with New / View / Edit / Delete or Deactivate.
describe('grid first', () => {
  it('lists waiting records with module, vessel, decision, waiting time and who is responsible, and opens the record', async () => {
    open(); const grid = await screen.findByTestId('workflow-pending'), row = within(grid).getByText('FICTIONAL-RA-1').closest('tr')!
    expect(row).toHaveTextContent(subjectName('RISK_ASSESSMENT', workflowCopyOf('en'))); expect(row).toHaveTextContent('0 hours'); expect(row).toHaveTextContent('FICTIONAL Tug One'); expect(row).toHaveTextContent('You (you hold this right)')
    expect(within(grid).getAllByRole('columnheader').map(h => h.textContent)).toEqual(expect.arrayContaining(['Record', 'Module', 'Vessel', 'Pending decision', 'Waiting for', 'Responsible']))
    // A list that was not read is named; it never reads as "nothing waits".
    expect(grid.querySelector('[data-state="unreadable"]')).toHaveTextContent(subjectName('RISK_TEMPLATE', workflowCopyOf('en'))); expect(grid.querySelector('[data-state="partial"]')).not.toBeNull()
    expect(screen.queryByText(/^This page shows which decisions/)).toBeNull()
    expect(screen.getByRole('button', { name: 'Pending approvals' })).toHaveAttribute('aria-current', 'page')
  })
  it('says plainly that nothing waits', async () => {
    open({ view: steps({ subjects: [subject('PARAMETER_CHANGE', { state: 'AVAILABLE', total: 0, partial: false, rows: [] })] }) })
    expect(await screen.findByText('No record is waiting for an approval right now.')).toBeInTheDocument()
  })
  it('opens the definitions grid with New, deletes a first draft and deactivates any other definition, both after a confirmation', async () => {
    const draft = { ...row, id: second, code: 'FICTIONAL_DRAFT', name: 'FICTIONAL draft', state: 'DRAFT', versionNo: 1, approvedVersionNo: null }
    const records: Record<string, unknown> = { [definitionId]: definition({ state: 'APPROVED', version: 9 }), [second]: definition({ id: second, code: 'FICTIONAL_DRAFT', versionNo: 1, version: 3 }) }
    window.history.replaceState(null, '', '/app/workflow-engine?tab=definitions')
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
      const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
      if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
      const target = route.match(/^workflows\/definitions\/([0-9a-f-]{36})/)?.[1]
      if (init?.method === 'POST') return json(records[target!])
      if (route === 'workflows/steps') return json(steps())
      if (route === 'workflows/definitions') return json(page({ items: [row, draft, { ...row, id: id(9), code: 'FICTIONAL_OLD', name: 'FICTIONAL old', state: 'RETIRED' }] }))
      if (target) return json(records[target])
      return json({ companies: [company], people: [{ id: owner, roles: ['master'] }], subjectTypes: ['RISK_ASSESSMENT'] })
    })
    vi.stubGlobal('fetch', fetch); render(<WorkflowWorkspace/>); const user = userEvent.setup()
    const grid = await screen.findByRole('button', { name: 'New' }).then(() => document.querySelector('[data-grid-id="workflow-definitions"]') as HTMLElement)
    expect(within(grid).queryByText('FICTIONAL old')).toBeNull()
    await user.click(screen.getByLabelText('Show inactive definitions')); expect(within(grid).getByText('FICTIONAL old')).toBeInTheDocument()
    const posts = () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST').map(([url, init]) => ({ url: String(url), body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
    // A first draft: Delete (kept in history), no Deactivate.
    const menu = async (label: string) => { const tr = within(grid).getByText(label).closest('tr')!; await user.click(within(tr).getAllByRole('button').at(-1)!) }
    await menu('FICTIONAL draft')
    expect(document.querySelector('[data-command="retire"]')).toBeNull()
    await user.click(document.querySelector<HTMLElement>('[data-command="delete"]')!); expect(posts()).toHaveLength(0)
    const dialog = screen.getByRole('alertdialog'); expect(dialog).toHaveTextContent('The draft is removed from the list. Its history is kept for the audit trail.')
    await user.click(within(dialog).getAllByRole('button')[0])
    await vi.waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].url).toMatch(new RegExp(`workflows/definitions/${second}/retire$`)); expect(posts()[0].body).toEqual({ expectedVersion: 3, reason: 'Draft deleted by the user from the list.' })
    // Any other definition: Deactivate after a confirmation, never Delete.
    await menu('FICTIONAL risk steps'); expect(document.querySelector('[data-command="delete"]')).toBeNull()
    await user.click(document.querySelector<HTMLElement>('[data-command="retire"]')!); const retireDialog = screen.getByRole('alertdialog'); expect(retireDialog).toHaveTextContent('no new run starts with it')
    await user.click(within(retireDialog).getAllByRole('button')[0]); await vi.waitFor(() => expect(posts()).toHaveLength(2))
    expect(posts()[1].url).toMatch(new RegExp(`workflows/definitions/${definitionId}/retire$`)); expect(posts()[1].body).toEqual({ expectedVersion: 9, reason: 'Definition deactivated by the user from the list.' })
  }, 20_000)
})
