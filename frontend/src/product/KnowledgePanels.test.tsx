import { gridRow } from './list-grid.test-helper'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CopilotPanel, CustomerValuePanel, SafetyCulturePanel } from './KnowledgePanels'

// OPEN-KNOWLEDGE UI. Synthetic values only.
const tenant = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', ruleId = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-04T08:00:00+00:00', go = vi.fn()
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const rule = (kind: string, patch: object = {}) => ({ id: ruleId, kind, revision: 2, state: 'APPROVED', title: 'FICTIONAL method', basis: 'FICTIONAL basis', acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at, items: [], ...patch })
const defined = (area: string) => ({ key: area, text: 'FICTIONAL definition', area, required: null, allowNotApplicable: null })
const snapshot = (patch: object = {}) => ({ id: record, periodStart: '2026-11-01', periodEnd: '2026-12-01', state: 'AVAILABLE', submissions: 14, published: 2, followUpPercent: 75, ruleRevision: 2, ruleTitle: 'FICTIONAL method', savedAt: at, ...patch })
const pulse = (patch: object = {}) => ({ method: { rule: rule('SAFETY_CULTURE_METHOD'), minimumReporters: 10, periodMonths: 1 }, nextStart: '2026-11-01', nextEnd: '2026-12-01', snapshots: [], canRefresh: true, blocker: null, ...patch })
const card = (patch: object = {}) => ({ id: record, version: 5, revision: 2, state: 'SUBMITTED', content: { title: 'FICTIONAL card', lesson: 'FICTIONAL lesson text', change: null }, publishedAt: null, followUpText: null, followUpDue: null, followUpResult: null, contentReviewed: true,
  privacyReviewed: false, steps: ['APPROVE_PRIVACY', 'RETURN'], history: [], ...patch })
const measured = (patch: object = {}) => ({ id: record, version: 3, measure: 'TASK_SUCCESS', mode: 'SHIP', phase: 'CURRENT', periodStart: '2026-11-01', periodEnd: '2026-12-01', raw: { part: 9, total: 10, samples: null }, unit: 'PERCENT', value: 90, sample: 10, reference: 'FICTIONAL list', note: null,
  ruleRevision: 2, currentRule: true, state: 'RECORDED', actorId: actor, actorIsYou: false, savedAt: at, reviewedBy: null, reviewedAt: null, reviewReason: null, canReview: true, replaces: null, replaceReason: null, ...patch })
const compared = (patch: object = {}) => ({ measure: 'TASK_SUCCESS', definition: 'FICTIONAL definition', mode: 'SHIP', unit: 'PERCENT', baselineId: null, baseline: null, baselineSample: null, currentId: record, current: 90, currentSample: 10, state: 'NOT_MEASURED', delta: null, baselineReplaced: null, currentReplaced: null, ...patch })
const value = (patch: object = {}) => ({ method: { rule: rule('CUSTOMER_VALUE_METHOD', { items: [defined('TASK_SUCCESS'), defined('EVIDENCE_SEARCH_TIME')] }), minimumSample: 5, periodMonths: 1 }, results: [compared()], measurements: [measured()], truncated: false, modes: ['SHIP'], canMeasure: true, canReview: true, ...patch })
const status = (patch: object = {}) => ({ rule: rule('COPILOT_USE_RULE', { acceptableAreas: ['DOCUMENTS'] }), groups: ['DOCUMENTS'], provider: 'ANTHROPIC', model: 'claude-opus-5-5', missingSetting: null, blocker: null, questionsPerHour: 30, maxQuestion: 2000,
  modelSource: 'SERVER_DEFAULT', ruleModel: null, models: ['claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5'], ...patch })
const answer = (patch: object = {}) => ({ status: 'ANSWER', provider: 'ANTHROPIC', model: 'claude-opus-5-5', modelSource: 'SERVER_DEFAULT', claims: [{ text: '<b>FICTIONAL</b> answer', quotes: [{ source: 0, text: 'FICTIONAL recorded words' }] }], sources: [{ group: 'DOCUMENTS', kind: 'ControlledDocument', title: 'FICTIONAL procedure', vesselId: null, recordedAt: at, href: '/app/document-compare/x?document=y' }],
  recordsUsed: 3, recordsLimited: true, omitted: false, ruleRevision: 2, answeredAt: at, ...patch })

let replies: Record<string, unknown>, posts: Record<string, () => Response>, sent: { path: string; body: Record<string, unknown> }[]
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; replies = {}; posts = {}; go.mockClear()
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return posts[path]?.() ?? json({ id: record }) }
    return Object.hasOwn(replies, path) ? json(replies[path]) : json({ code: 'permission_denied' }, 403)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
const form = (name: string | RegExp) => screen.findByRole('form', { name, hidden: true })
const put = (root: HTMLElement, label: RegExp, text: string) => fireEvent.change(within(root).getByLabelText(label), { target: { value: text } })
const submit = async (root: HTMLElement) => { await waitFor(() => expect(root.querySelector<HTMLButtonElement>('button[type=submit]')?.disabled).toBe(false)); fireEvent.submit(root) }

it('names the missing method and never shows a number that the server does not give', async () => {
  replies = { 'safety-culture-pulse': pulse({ method: null, nextStart: null, nextEnd: null, canRefresh: false, blocker: 'rule_not_approved' }), 'learning-cards': { items: [], truncated: false, canWrite: false } }
  const shown = render(<SafetyCulturePanel language="en" onNavigate={go}/>)
  await waitFor(() => expect(shown.container.querySelector('[data-rule-missing=SAFETY_CULTURE_METHOD]')).not.toBeNull()); expect(screen.queryByRole('button', { name: /^Calculate/ })).toBeNull(); expect(screen.queryByText('Write a learning card')).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'Open company rules' })); expect(go).toHaveBeenCalledWith('/app/tenant-configuration/rules')
})

it('shows the three culture values together or not at all and calculates the last period with the pinned method', async () => {
  replies = { 'safety-culture-pulse': pulse({ snapshots: [snapshot(), snapshot({ id: actor, periodStart: '2026-10-01', periodEnd: '2026-11-01', state: 'UNAVAILABLE', submissions: null, published: null, followUpPercent: null })] }), 'learning-cards': { items: [], truncated: false, canWrite: false } }
  const shown = render(<SafetyCulturePanel language="en" onNavigate={go}/>); await waitFor(() => expect(shown.container.querySelector('tr[data-state=AVAILABLE]')).toHaveTextContent('11/01/2026 – 11/30/2026142'))
  const hidden = shown.container.querySelector('tr[data-state=UNAVAILABLE]')!; expect(hidden.querySelectorAll('[data-state=unavailable]')).toHaveLength(3)
  const run = screen.getByRole('button', { name: 'Calculate 11/01/2026 – 11/30/2026' }); await waitFor(() => expect(run).toBeEnabled()); fireEvent.click(run)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: 'safety-culture-pulse/refresh', body: { ruleId } }))
})

it('refuses a part of the three culture values as a broken contract', async () => {
  replies = { 'safety-culture-pulse': pulse({ snapshots: [snapshot({ published: null })] }), 'learning-cards': { items: [], truncated: false, canWrite: false } }
  render(<SafetyCulturePanel language="en" onNavigate={go}/>); expect(await screen.findByRole('alert')).toHaveAttribute('data-state', 'error')
})

it('offers only the card steps the server allows and sends the version that was read', async () => {
  replies = { 'safety-culture-pulse': pulse(), 'learning-cards': { items: [card()], truncated: false, canWrite: true } }; render(<SafetyCulturePanel language="en" onNavigate={go}/>)
  fireEvent.click(await gridRow('FICTIONAL card')); expect(screen.queryByRole('form', { name: 'Publish', hidden: true })).toBeNull(); expect(screen.queryByRole('form', { name: 'Approve the content', hidden: true })).toBeNull()
  const privacy = await form('Confirm that nobody can be recognised'); put(privacy, /^Reason/, 'FICTIONAL recorded reason'); await submit(privacy)
  await waitFor(() => expect(sent[0]).toEqual({ path: `learning-cards/${record}/steps`, body: { expectedVersion: 5, action: 'APPROVE_PRIVACY', reason: 'FICTIONAL recorded reason', followUpDue: null, result: null } }))
})

it('offers no step on the saved card while its form is open', async () => {
  replies = { 'safety-culture-pulse': pulse(), 'learning-cards': { items: [card({ state: 'DRAFT', steps: ['SAVE', 'SUBMIT'] })], truncated: false, canWrite: true } }; render(<SafetyCulturePanel language="en" onNavigate={go}/>)
  fireEvent.click(await gridRow('FICTIONAL card')); const steps = () => screen.queryAllByRole('button', { name: /^Submit/ }); await waitFor(() => expect(steps()).toHaveLength(1))
  fireEvent.click(screen.getByRole('button', { name: 'Edit' })); expect(await screen.findByRole('form', { name: 'Edit' })).toBeVisible(); expect(steps()).toHaveLength(0)
})
it('keeps the planned day of every check in the history of a card', async () => {
  const past = { revision: 5, action: 'PLAN_FOLLOW_UP', state: 'PUBLISHED', reason: 'FICTIONAL check', followUpDue: '2026-11-10', result: null, actorId: actor, actorIsYou: false, savedAt: at }
  replies = { 'safety-culture-pulse': pulse(), 'learning-cards': { items: [card({ state: 'PUBLISHED', steps: [], history: [past] })], truncated: false, canWrite: true } }; render(<SafetyCulturePanel language="en" onNavigate={go}/>)
  fireEvent.click(await gridRow('FICTIONAL card')); expect(screen.getByText('11/10/2026', { selector: 'time' }).closest('li')).toHaveTextContent('Check on 11/10/2026')
})

it('shows a missing starting value as missing, without a difference, and records raw numbers', async () => {
  replies = { 'customer-value': value() }; const shown = render(<CustomerValuePanel language="en" onNavigate={go}/>); await waitFor(() => expect(shown.container.querySelector('tr[data-state=NOT_MEASURED] [data-state=missing]')).toHaveTextContent('Not recorded'))
  expect(shown.container.querySelector('tr[data-state=NOT_MEASURED]')).toHaveTextContent('–Not measured yet')
  fireEvent.change(screen.getByLabelText('Measure (required)'), { target: { value: 'TASK_SUCCESS' } }); const enter = await form('Tasks completed successfully')
  put(enter, /^Operation mode/, 'SHIP'); put(enter, /^Type/, 'BASELINE'); put(enter, /^First day/, '2026-09-01'); put(enter, /^Number counted/, '11'); put(enter, /^Out of/, '10'); put(enter, /^Reference/, 'FICTIONAL list'); await submit(enter)
  expect(await screen.findByText('Some fields are not valid.')).toBeInTheDocument(); expect(sent).toHaveLength(0); put(enter, /^Number counted/, '6'); await submit(enter)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: 'customer-value/measurements', body: { ruleId, measure: 'TASK_SUCCESS', mode: 'SHIP', phase: 'BASELINE', periodStart: '2026-09-01', raw: { part: 6, total: 10, samples: null }, note: null, replaces: null, replaceReason: null } }))
})

it('replaces a confirmed value only with a reason and shows the old value in the comparison', async () => {
  const old = { id: actor, value: 60, sample: 10, periodStart: '2026-08-01', periodEnd: '2026-09-01', reason: 'FICTIONAL wrong list was counted', replacedAt: at }
  replies = { 'customer-value': value({ results: [compared({ baselineId: ruleId, baseline: 40, baselineSample: 10, baselineReplaced: old, state: 'COMPARABLE', delta: 50 })], measurements: [measured({ state: 'CONFIRMED', reviewedBy: tenant, reviewedAt: at, reviewReason: 'FICTIONAL reason', canReview: false }),
    measured({ id: actor, phase: 'BASELINE', state: 'REPLACED', reviewedBy: tenant, reviewedAt: at, reviewReason: 'FICTIONAL reason', canReview: false })] }) }
  const shown = render(<CustomerValuePanel language="en" onNavigate={go}/>); await waitFor(() => expect(shown.container.querySelector(`[data-replaced="${actor}"]`)).toHaveTextContent(/^Replaced: 60 %.*FICTIONAL wrong list was counted$/))
  // One form for the confirmed value, none for the one that was already replaced. The place of the value stays the same.
  const root = await form('Replace this value'); expect(screen.getAllByRole('form', { name: 'Replace this value', hidden: true })).toHaveLength(1); expect(within(root).queryByLabelText(/^First day/)).toBeNull(); expect(within(root).queryByLabelText(/^Operation mode/)).toBeNull()
  put(root, /^Number counted/, '5'); put(root, /^Out of/, '10'); put(root, /^Reference/, 'FICTIONAL list'); await submit(root); expect(sent).toHaveLength(0); put(root, /^Why the confirmed value is wrong/, 'FICTIONAL recorded reason'); await submit(root)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: 'customer-value/measurements', body: { measure: 'TASK_SUCCESS', mode: 'SHIP', phase: 'CURRENT', periodStart: '2026-11-01', raw: { part: 5, total: 10, samples: null }, replaces: record, replaceReason: 'FICTIONAL recorded reason' } }))
})

it('lets only another person review a measurement and cannot confirm one without a value', async () => {
  replies = { 'customer-value': value({ measurements: [measured({ value: null, sample: 0, raw: { part: 0, total: 0, samples: null } })] }) }; const first = render(<CustomerValuePanel language="en" onNavigate={go}/>)
  expect(await form('Reject the numbers')).toBeInTheDocument(); expect(screen.queryByRole('form', { name: 'Confirm the numbers', hidden: true })).toBeNull(); expect(screen.getByText('No value: nothing was observed')).toBeInTheDocument(); first.unmount()
  replies = { 'customer-value': value({ measurements: [measured({ actorIsYou: true, canReview: false })] }) }; render(<CustomerValuePanel language="en" onNavigate={go}/>)
  expect(await screen.findByText(/another person has to decide/)).toBeInTheDocument(); expect(screen.queryByRole('form', { name: 'Reject the numbers', hidden: true })).toBeNull()
})

it('names the server setting that is missing and keeps the question closed', async () => {
  replies = { copilot: status({ provider: null, model: null, modelSource: null, missingSetting: 'Copilot:Enabled', blocker: 'copilot_not_configured' }) }; const first = render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByText(/This server setting is missing: Copilot__Enabled/)).toBeInTheDocument(); expect(screen.queryByLabelText('Question')).toBeNull(); first.unmount()
  replies = { copilot: status({ missingSetting: 'Copilot:ApiKeyReference:VALUE', blocker: 'copilot_not_configured' }) }; render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByText(/Copilot__ApiKeyReference is there, but/)).toBeInTheDocument()
})

it('says who opens closed answers and where, and never offers to approve a model itself', async () => {
  replies = { copilot: status({ rule: null, provider: null, model: null, modelSource: null, blocker: 'rule_not_approved' }) }; const first = render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  const closed = await screen.findByText(/Answers are closed: the company has no approved rule for the assistant/); expect(closed.closest('[data-blocker]')).toHaveAttribute('data-blocker', 'rule_not_approved')
  expect(closed).toHaveTextContent(/another person with the approval right approves it/); expect(screen.queryByLabelText('Question')).toBeNull(); expect(screen.queryByRole('button', { name: /approve/i })).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'Open company rules' })); expect(go).toHaveBeenCalledWith('/app/tenant-configuration/rules'); first.unmount()
  replies = { copilot: status({ provider: null, model: null, modelSource: null, missingSetting: 'Copilot:Enabled', blocker: 'copilot_not_configured' }) }; render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  // The server setting name is a technical detail behind a summary, not the message.
  expect(await screen.findByText(/is set up on this server. The system administrator/)).toBeInTheDocument(); expect(screen.getByText('Technical detail').tagName).toBe('SUMMARY')
})

it('labels an AI answer, shows it as text and opens the source by the link of the server', async () => {
  replies = { copilot: status() }; posts['copilot/answers'] = () => json(answer()); const shown = render(<CopilotPanel ask vessel={tenant} language="en" onNavigate={go}/>)
  expect(await screen.findByText(/go to an external AI service/)).toBeInTheDocument(); fireEvent.change(screen.getByLabelText('Question'), { target: { value: ' FICTIONAL question ' } }); const ask = screen.getByRole('button', { name: 'Ask' }); await waitFor(() => expect(ask).toBeEnabled()); fireEvent.click(ask)
  expect(await screen.findByText('AI answer from claude-opus-5-5')).toBeInTheDocument(); expect(sent).toEqual([{ path: 'copilot/answers', body: { question: 'FICTIONAL question', ruleId, vesselId: tenant } }])
  expect(screen.getByText('<b>FICTIONAL</b> answer')).toBeInTheDocument(); expect(shown.container.querySelector('b')).toBeNull(); expect(screen.getByText(/not evidence, a decision or an approval/)).toBeInTheDocument(); expect(screen.queryByText(/^The answer is not shown/)).toBeNull()
  expect(shown.container.querySelector('[data-claim] li')).toHaveTextContent('From the record [1]: FICTIONAL recorded words')
  fireEvent.click(screen.getByRole('button', { name: 'FICTIONAL procedure' })); expect(go).toHaveBeenCalledWith('/app/document-compare/x?document=y')
})

it('says that there is no answer, labels the test service and refuses an answer without a source', async () => {
  replies = { copilot: status({ provider: 'TEST_EXTRACT', model: null, modelSource: null }) }; posts['copilot/answers'] = () => json(answer({ status: 'ABSTAIN', provider: 'TEST_EXTRACT', model: null, modelSource: null, claims: [], sources: [] })); render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  fireEvent.change(await screen.findByLabelText('Question'), { target: { value: 'FICTIONAL question' } }); const ask = screen.getByRole('button', { name: 'Ask' }); await waitFor(() => expect(ask).toBeEnabled()); fireEvent.click(ask)
  expect(await screen.findByText('No answer with a source was found in your records.')).toBeInTheDocument(); expect(screen.getByText(/Test service, no AI/)).toBeInTheDocument(); expect(screen.queryByText(/external AI service/)).toBeNull()
  // An answer that was taken away has its own reason, and a page never shows a part of it.
  const gone = answer({ status: 'ABSTAIN', provider: 'TEST_EXTRACT', model: null, modelSource: null, claims: [], sources: [], omitted: true }); posts['copilot/answers'] = () => json(gone); fireEvent.click(ask)
  expect(await screen.findByText(/^The answer is not shown, because a part of it had no source/)).toBeInTheDocument(); expect(screen.queryByText('No answer with a source was found in your records.')).toBeNull()
  posts['copilot/answers'] = () => json(answer({ omitted: true })); fireEvent.click(ask); expect(await screen.findByRole('alert')).toBeInTheDocument(); expect(screen.queryByText('<b>FICTIONAL</b> answer')).toBeNull()
  posts['copilot/answers'] = () => json(gone); fireEvent.click(ask); expect(await screen.findByText(/^The answer is not shown/)).toBeInTheDocument(); expect(screen.queryByRole('alert')).toBeNull()
  posts['copilot/answers'] = () => json(answer({ claims: [{ text: 'FICTIONAL', quotes: [] }] })); fireEvent.click(ask); expect(await screen.findByRole('alert')).toBeInTheDocument(); expect(screen.queryByText('FICTIONAL')).toBeNull()
  posts['copilot/answers'] = () => json({ code: 'request_limit' }, 429); fireEvent.click(ask); expect(await screen.findByText(/The limit is 30 per hour/)).toBeInTheDocument()
  posts['copilot/answers'] = () => json({ code: 'copilot_busy' }, 429); fireEvent.click(ask); expect(await screen.findByText(/already answering other questions/)).toBeInTheDocument()
  posts['copilot/answers'] = () => json({ code: 'copilot_company_limit' }, 429); fireEvent.click(ask); expect(await screen.findByText(/Your company has reached its limit/)).toBeInTheDocument()
})

// UAT5-COPILOT-MODEL: the page names the service, the model in effect and why; a model the server no longer offers is named with the server default that answers instead.
it('shows the model in use and whether the company rule or the server default chose it', async () => {
  replies = { copilot: status({ model: 'claude-sonnet-5-5', modelSource: 'RULE', ruleModel: 'claude-sonnet-5-5' }) }; const first = render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  const chosen = await screen.findByText('claude-sonnet-5-5'); expect(chosen.closest('[data-model-source]')).toHaveAttribute('data-model-source', 'RULE'); expect(screen.getByText(/chosen by the company rule/)).toBeInTheDocument()
  expect(screen.getByText('Model in use')).toBeInTheDocument(); expect(screen.getByText('Claude from Anthropic (external AI service)')).toBeInTheDocument(); first.unmount()
  replies = { copilot: status({ model: 'claude-opus-5-5', modelSource: 'RULE_MODEL_UNAVAILABLE', ruleModel: 'claude-haiku-5-5', models: ['claude-opus-5-5'] }) }; const second = render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByText('server default: the server no longer offers the model claude-haiku-5-5 of the company rule')).toBeInTheDocument(); expect(screen.getByText('claude-opus-5-5')).toBeInTheDocument(); second.unmount()
  replies = { copilot: status() }; const third = render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByText(/server default: the company rule chooses no model/)).toBeInTheDocument(); third.unmount()
  // The built-in test service has no model: no model line at all.
  replies = { copilot: status({ provider: 'TEST_EXTRACT', model: null, modelSource: null, models: [] }) }; render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByText(/Answer service/)).toBeInTheDocument(); expect(screen.queryByText('Model in use')).toBeNull()
})
it('refuses a status that names a model without its reason', async () => {
  replies = { copilot: status({ modelSource: null }) }; render(<CopilotPanel ask vessel={null} language="en" onNavigate={go}/>)
  expect(await screen.findByRole('alert')).toBeInTheDocument(); expect(screen.queryByText('Model in use')).toBeNull()
})
