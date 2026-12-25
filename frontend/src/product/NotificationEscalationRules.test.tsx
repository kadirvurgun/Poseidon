import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { NotificationEscalationRules, draftProblems, escalationCopy } from './NotificationEscalationRules'
import { decodeEscalationOptions, decodeEscalationRule, emptyEscalationDraft, escalationBody, escalationRulesPath } from './notification-escalation-rules-api'
import { gridRow, rowMenu } from './list-grid.test-helper'

// UXF-10 notification escalation rules; FINAL-CLEANUP-20261223: the engine reads in-force maintenance-family rules (engineReadsRules true). Synthetic values only; the server is mocked.
const ruleId = '77777777-7777-4777-8777-777777777777', roleId = '88888888-8888-4888-8888-888888888888', person = '99999999-9999-4999-8999-999999999999'
const at = '2026-12-23T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const rule = (patch: Record<string, unknown> = {}) => ({ id: ruleId, name: 'FICTIONAL overdue certificate to master', sourceKind: 'VESSEL_CERTIFICATE', minSeverity: 'WARNING',
  waitMinutes: 60, targetKind: 'ROLE', targetRoleId: roleId, targetMembershipId: null, targetCode: 'master', targetName: null, targetAvailable: true, active: false, notes: null,
  revision: 1, version: 3, provenance: 'Operator', createdAt: at, updatedAt: at, canManage: true, ...patch })
const page = (patch: Record<string, unknown> = {}) => ({ items: [rule()], offset: 0, limit: 25, total: 1, canManage: true, engineReadsRules: true, ...patch })
const options = (patch: Record<string, unknown> = {}) => ({ sourceKinds: ['MAINTENANCE_DUE', 'MAINTENANCE_REVIEW_REQUIRED', 'VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL',
  'TRAINING_PLAN_ITEM', 'TEMPORARY_MOC', 'ANY'], severities: ['INFO', 'WARNING', 'CRITICAL'], targetKinds: ['ROLE', 'PERSON'], minimumWaitMinutes: 5, maximumWaitMinutes: 43200,
  roles: [{ id: roleId, code: 'master', name: null, system: true }], people: [{ membershipId: person, displayName: 'FICTIONAL Deniz Kaptan' }], canManage: true, engineReadsRules: true, ...patch })
const session = { authenticated: true, canRead: true, csrfToken: 'synthetic-only' } as never

const fetcher = vi.fn()
let replies: Record<string, (init?: RequestInit) => Response> = {}
beforeEach(async () => {
  await changeAppLanguage('en', false)
  replies = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (input: string, init?: RequestInit) => {
    const path = String(input)
    const key = Object.keys(replies).sort((a, b) => b.length - a.length).find(k => path.includes(k))
    return key ? replies[key](init) : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
const writes = () => fetcher.mock.calls.filter(([, init]) => ['POST', 'PUT', 'DELETE'].includes(String((init as RequestInit | undefined)?.method)))

describe('escalation rule contract', () => {
  it('accepts the closed shapes and refuses unknown codes, a mismatched target or extra members', () => {
    expect(decodeEscalationRule(rule()).targetCode).toBe('master')
    expect(() => decodeEscalationRule(rule({ sourceKind: 'EVERYTHING' }))).toThrow()
    expect(() => decodeEscalationRule(rule({ targetKind: 'PERSON' }))).toThrow()
    // QA-UXF-10: a reader gets a person rule without the person; a manager's answer must name the membership.
    const withheld = { targetKind: 'PERSON', targetRoleId: null, targetMembershipId: null, targetCode: null, targetName: null }
    expect(decodeEscalationRule(rule({ ...withheld, canManage: false })).targetMembershipId).toBeNull()
    expect(() => decodeEscalationRule(rule({ ...withheld, canManage: true }))).toThrow()
    expect(() => decodeEscalationRule(rule({ ...withheld, canManage: false, targetName: 'FICTIONAL Deniz Kaptan' }))).toThrow()
    expect(() => decodeEscalationRule({ ...rule(), engineReadsRules: true })).toThrow()
    expect(decodeEscalationOptions(options()).people[0].membershipId).toBe(person)
    expect(() => decodeEscalationOptions(options({ severities: ['URGENT'] }))).toThrow()
  })
  it('sends only known filters and sort keys, and empty fields as null', () => {
    expect(escalationRulesPath({ ...defaultGridQuery, q: ' cert ', sort: 'waitMinutes', dir: 'desc', filters: { active: 'true', sourceKind: 'DRILL' } }))
      .toBe('notification-escalation-rules?q=cert&active=true&sourceKind=DRILL&sort=waitMinutes&dir=desc&offset=0&limit=25')
    expect(escalationRulesPath({ ...defaultGridQuery, sort: 'secret', filters: { active: 'maybe', sourceKind: 'X' } })).toBe('notification-escalation-rules?offset=0&limit=25')
    expect(escalationBody(emptyEscalationDraft(), null)).toEqual({ name: null, sourceKind: null, minSeverity: null, waitMinutes: null, targetKind: 'ROLE', targetRoleId: null,
      targetMembershipId: null, active: false, notes: null, expectedVersion: null })
  })
  it('names what is missing or out of range before anything is sent', () => {
    const c = escalationCopy.en
    expect(draftProblems(c, emptyEscalationDraft(), 5, 43200)).toEqual({ name: c.required, sourceKind: c.required, minSeverity: c.required, waitMinutes: c.required, targetRoleId: c.required })
    expect(draftProblems(c, { ...emptyEscalationDraft(), name: 'x', waitMinutes: '2' }, 5, 43200)).toMatchObject({ name: c.nameLength, waitMinutes: 'Must be between 5 and 43200.' })
  })
})

describe('escalation rule grid and form', () => {
  it('lists the rules on the grid and says which notices the engine escalates from them', async () => {
    replies = { 'notification-escalation-rules?': () => json(page()) }
    render(<NotificationEscalationRules session={session} language="en"/>)
    const row = await gridRow('FICTIONAL overdue certificate to master')
    expect(row).toHaveTextContent('Vessel certificate')
    expect(row).toHaveTextContent('Inactive')
    expect(screen.getByTestId('escalation-engine-note')).toHaveTextContent('In-force rules are applied to every kind of notice')
    // REST-BACKEND-20261224: no kind is a definition only any more.
    expect(screen.getByTestId('escalation-engine-note')).not.toHaveTextContent('definitions only')
    expect(screen.getByRole('button', { name: 'New' })).toBeInTheDocument()
  })

  it('keeps Save open, names the missing fields, then creates the rule with the chosen role', async () => {
    let sent: Record<string, unknown> | null = null
    replies = { 'notification-escalation-rules?': () => json(page({ items: [] , total: 0 })), 'notification-escalation-rules/options': () => json(options()),
      'notification-escalation-rules': init => { sent = JSON.parse(String(init?.body)); return json(rule({ name: 'FICTIONAL drill to master', sourceKind: 'DRILL' })) } }
    render(<NotificationEscalationRules session={session} language="en"/>)
    await userEvent.click(await screen.findByRole('button', { name: 'New' }))
    const form = await screen.findByRole('form', { name: 'New rule' })
    const save = within(form).getByRole('button', { name: 'Save' })
    expect(save).toBeEnabled()
    await userEvent.click(save)
    expect((await within(form).findAllByText(/Required field\./)).length).toBeGreaterThan(0)
    expect(writes()).toHaveLength(0)
    await userEvent.type(within(form).getByLabelText(/^Name/), 'FICTIONAL drill to master')
    await waitFor(() => expect(within(form).getByLabelText(/^Notice kind/).querySelectorAll('option').length).toBeGreaterThan(2))
    await userEvent.selectOptions(within(form).getByLabelText(/^Notice kind/), 'DRILL')
    await userEvent.selectOptions(within(form).getByLabelText(/^Minimum severity/), 'CRITICAL')
    await userEvent.type(within(form).getByLabelText(/^Wait \(minutes\)/), '30')
    await userEvent.selectOptions(within(form).getByLabelText(/^Role/), roleId)
    await userEvent.click(save)
    expect(await screen.findByText('FICTIONAL drill to master was saved.')).toBeInTheDocument()
    expect(sent).toEqual({ name: 'FICTIONAL drill to master', sourceKind: 'DRILL', minSeverity: 'CRITICAL', waitMinutes: 30, targetKind: 'ROLE', targetRoleId: roleId,
      targetMembershipId: null, active: false, notes: null, expectedVersion: null })
  })

  it('shows a server refusal at the field and in words', async () => {
    replies = { 'notification-escalation-rules?': () => json(page()), 'notification-escalation-rules/options': () => json(options()),
      [`notification-escalation-rules/${ruleId}`]: init => init?.method === 'PUT' ? json({ code: 'duplicate_name', errors: {} }, 409) : json(rule()) }
    render(<NotificationEscalationRules session={session} language="en"/>)
    await userEvent.click(within(await rowMenu(await gridRow('FICTIONAL overdue certificate to master'))).getByRole('button', { name: 'Edit' }))
    const form = await screen.findByRole('form', { name: 'Edit rule' })
    await waitFor(() => expect(within(form).getByLabelText(/^Role/).querySelectorAll('option').length).toBeGreaterThan(1))
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))
    expect((await within(form).findAllByText(/A rule with this name already exists\./)).length).toBeGreaterThan(0)
    const put = writes().find(([, init]) => (init as RequestInit).method === 'PUT')!
    expect(JSON.parse(String((put[1] as RequestInit).body))).toMatchObject({ expectedVersion: 3, targetRoleId: roleId })
  })

  it('deletes a rule after confirmation with its version', async () => {
    let body: unknown = null
    replies = { 'notification-escalation-rules?': () => json(page()),
      [`notification-escalation-rules/${ruleId}`]: init => { body = JSON.parse(String(init?.body)); return new Response(null, { status: 204 }) } }
    render(<NotificationEscalationRules session={session} language="en"/>)
    await userEvent.click(within(await rowMenu(await gridRow('FICTIONAL overdue certificate to master'))).getByRole('button', { name: 'Delete' }))
    const confirm = await screen.findByRole('alertdialog', { name: 'Delete' })
    await userEvent.click(within(confirm).getByRole('button', { name: 'Confirm' }))
    expect(await screen.findByText('FICTIONAL overdue certificate to master was deleted.')).toBeInTheDocument()
    expect(body).toEqual({ expectedVersion: 3 })
  })

  it('offers no write command without the right to manage', async () => {
    replies = { 'notification-escalation-rules?': () => json(page({ canManage: false, items: [rule({ canManage: false })] })) }
    render(<NotificationEscalationRules session={session} language="en"/>)
    const menu = within(await rowMenu(await gridRow('FICTIONAL overdue certificate to master')))
    expect(menu.queryByRole('button', { name: 'Edit' })).toBeNull()
    expect(menu.queryByRole('button', { name: 'Delete' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
  })

  it('shows a reader only that a rule targets a person, and never exports the named target', async () => {
    const reader = rule({ canManage: false, targetKind: 'PERSON', targetRoleId: null, targetMembershipId: null, targetCode: null, targetName: null })
    const named = rule({ id: '66666666-6666-4666-8666-666666666666', name: 'FICTIONAL drill to person', targetKind: 'PERSON', targetRoleId: null, targetMembershipId: person,
      targetCode: null, targetName: 'FICTIONAL Deniz Kaptan' })
    replies = { 'notification-escalation-rules?': () => json(page({ canManage: false, items: [reader] })) }
    const view = render(<NotificationEscalationRules session={session} language="en"/>)
    const row = await gridRow('FICTIONAL overdue certificate to master')
    expect(row).toHaveTextContent('Person')
    expect(row).not.toHaveTextContent('Target not found')
    view.unmount()
    // A manager sees the person's name on screen, but the CSV export carries the target kind only.
    replies = { 'notification-escalation-rules?': () => json(page({ items: [named] })) }
    render(<NotificationEscalationRules session={session} language="en"/>)
    expect(await gridRow('FICTIONAL drill to person')).toHaveTextContent('FICTIONAL Deniz Kaptan')
    let csv = ''
    Object.assign(URL, { createObjectURL: vi.fn((blob: Blob) => { void blob.text().then(text => { csv = text }); return 'blob:escalation' }), revokeObjectURL: vi.fn() })
    await userEvent.click(screen.getByRole('button', { name: /Export/ }))
    await vi.waitFor(() => expect(csv).toContain('FICTIONAL drill to person'))
    expect(csv).toContain('Person')
    expect(csv).not.toContain('FICTIONAL Deniz Kaptan')
    expect(csv).not.toContain(person)
  })
})
