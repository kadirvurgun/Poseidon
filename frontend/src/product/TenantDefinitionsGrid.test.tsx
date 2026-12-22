import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { TenantDefinitionsWorkspace, isPassive, withAllActive } from './TenantDefinitionsWorkspace'

// UXF-07 (PO 21.12.2026 "tüm ekranlarda grid, detay, işlem butonları"): code lists and added fields get "Retire" / "Activate" on the grid row,
// and the added fields get "New field". Every change is a new draft revision that another person publishes. Synthetic values only.
const me = '11111111-1111-4111-8111-111111111111', tenant = '22222222-2222-4222-8222-222222222222', def = '55555555-5555-4555-8555-555555555555'
const at = '2026-12-05T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const item = (code: string, active = true) => ({ code, label: 'FICTIONAL ' + code.toLowerCase(), active, order: 1 })
const definition = (patch: Record<string, unknown> = {}) => ({ id: def, kind: 'LOOKUP_LIST', code: 'FIC_PRIORITY', revision: 1, version: 7, state: 'PUBLISHED',
  content: { name: 'FICTIONAL priority', items: [item('LOW'), item('HIGH')], fields: [] },
  hash: 'a'.repeat(64), missing: [], savedAt: at, provenance: 'UserDeclaredUnverified', approvedAt: at, effectiveFrom: at, effectiveTo: null, inForce: true, inUse: ['HIGH'],
  canEdit: false, canPublish: false, canWithdraw: false, ...patch })
const lists = (items: unknown[], patch: Record<string, unknown> = {}) => ({ kind: 'LOOKUP_LIST', items, systemLists: [{ code: 'SYS_MOC_TYPES', codes: ['EQUIPMENT', 'SOFTWARE'] }],
  recordTypes: ['MOC'], fieldTypes: ['TEXT', 'NUMBER', 'DATE', 'LOOKUP', 'BOOLEAN'], canDraft: true, canApprove: true, ...patch })
const field = (key: string, active = true) => ({ key, label: 'FICTIONAL ' + key, type: 'TEXT' as const, required: false, listCode: null, order: 1, active, help: null, visibleWhen: null, requiredWhen: null })

let replies: Record<string, (init?: RequestInit) => Response> = {}
let sent: Record<string, unknown>[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  replies = {}; sent = []
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input)
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: me, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST' && path.includes('tenant-definitions')) { sent.push(JSON.parse(String(init.body))); return json(definition()) }
    const key = Object.keys(replies).sort((a, b) => b.length - a.length).find(k => path.includes(k))
    return key ? replies[key](init) : json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

const rowOf = (key: string) => waitFor(() => { const found = document.querySelector(`tr[data-row-key="${key}"]`); if (!found) throw new Error('row not yet rendered'); return found as HTMLElement })
const openMenu = async (key: string) => userEvent.click(within(await rowOf(key)).getByRole('button', { name: /action/i }))

describe('passive lists and forms', () => {
  it('knows a passive list: values kept, none active', () => {
    expect(isPassive('LOOKUP_LIST', { name: 'x', items: [item('A', false)], fields: [] })).toBe(true)
    expect(isPassive('LOOKUP_LIST', { name: 'x', items: [], fields: [] })).toBe(false)
    expect(isPassive('LOOKUP_LIST', { name: 'x', items: [item('A', false), item('B')], fields: [] })).toBe(false)
    expect(isPassive('FIELD_SET', { name: null, items: [], fields: [field('a', false)] })).toBe(true)
    expect(withAllActive('LOOKUP_LIST', { name: 'x', items: [item('A'), item('B', false)], fields: [] }, false).items.map(i => i.active)).toEqual([false, false])
  })
})

describe('system-lookups grid commands', () => {
  it('retires a published list after a confirmation, as a new draft that keeps every value', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/system-lookups')
    replies = { 'tenant-definitions': () => json(lists([definition()])) }
    render(<TenantDefinitionsWorkspace/>)
    await openMenu('FIC_PRIORITY')
    expect(screen.queryByRole('button', { name: 'Activate' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Retire' }))
    expect(screen.getByRole('alertdialog')).toHaveTextContent('Make the list FICTIONAL priority inactive?')
    expect(sent).toHaveLength(0)
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Confirm' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ kind: 'LOOKUP_LIST', code: 'FIC_PRIORITY', expectedVersion: null,
      content: { name: 'FICTIONAL priority', items: [{ code: 'LOW', active: false }, { code: 'HIGH', active: false }] } })
    expect(sent[0].id).not.toBe(def)
    expect(await screen.findByText(/The draft that makes it inactive is saved/)).toBeInTheDocument()
  }, 20000)

  it('shows a passive list as inactive and offers Activate instead of Retire', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/system-lookups')
    replies = { 'tenant-definitions': () => json(lists([definition({ content: { name: 'FICTIONAL priority', items: [item('LOW', false), item('HIGH', false)], fields: [] } })])) }
    render(<TenantDefinitionsWorkspace/>)
    expect(within(await rowOf('FIC_PRIORITY')).getByText('Inactive')).toBeInTheDocument()
    await openMenu('FIC_PRIORITY')
    expect(screen.queryByRole('button', { name: 'Retire' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Activate' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Confirm' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ content: { items: [{ code: 'LOW', active: true }, { code: 'HIGH', active: true }] } })
  }, 20000)

  it('does not retire while a draft is open, and names the reason', async () => {
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ id: '66666666-6666-4666-8666-666666666666', revision: 2, version: 9, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null, canEdit: true })
    replies = { 'tenant-definitions': () => json(lists([definition(), draft])) }
    render(<TenantDefinitionsWorkspace/>)
    await openMenu('FIC_PRIORITY')
    const retire = screen.getByRole('button', { name: 'Retire' })
    expect(retire).toBeDisabled()
    expect(retire.closest('[title]')?.getAttribute('title') ?? retire.getAttribute('title') ?? document.body.textContent).toMatch(/A draft is open/)
  })

  it('names a form field that still uses a list made passive', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/system-lookups')
    const draft = definition({ id: '66666666-6666-4666-8666-666666666666', revision: 2, version: 9, state: 'DRAFT', inForce: false, approvedAt: null, effectiveFrom: null,
      canEdit: false, canPublish: true, missing: ['field:MOC.fic_priority'] })
    replies = { 'tenant-definitions': () => json(lists([definition(), draft])) }
    render(<TenantDefinitionsWorkspace/>)
    await user.click((await rowOf('FIC_PRIORITY')).querySelector('button.definition-grid__open') as HTMLElement)
    expect(await screen.findByText(/"fic_priority" of the .* form uses this list/)).toBeInTheDocument()
  })
})

describe('dynamic-fields grid commands', () => {
  it('"New field" opens the form draft with one empty field ready to fill and sends it with the other fields', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/dynamic-fields')
    const fieldSet = definition({ kind: 'FIELD_SET', code: 'MOC', inUse: [], content: { name: null, items: [], fields: [field('fic_cost')] } })
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([definition()])),
      'tenant-definitions?kind=FIELD_SET': () => json(lists([fieldSet], { kind: 'FIELD_SET' })) }
    render(<TenantDefinitionsWorkspace/>)
    await rowOf('MOC')
    await user.click(screen.getByRole('button', { name: 'New field' }))
    const blank = await waitFor(() => { const found = document.querySelector('tr[data-key=""]'); if (!found) throw new Error('no empty field'); return found as HTMLElement })
    const [keyInput, labelInput] = within(blank).getAllByRole('textbox')
    await user.type(keyInput, 'fic_note')
    await user.type(labelInput, 'FICTIONAL note')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ kind: 'FIELD_SET', code: 'MOC', content: { fields: [{ key: 'fic_cost' }, { key: 'fic_note', label: 'FICTIONAL note', type: 'TEXT', active: true }] } })
  }, 20000)

  it('retires all added fields of a form in one draft', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/dynamic-fields')
    const fieldSet = definition({ kind: 'FIELD_SET', code: 'MOC', inUse: [], content: { name: null, items: [], fields: [field('fic_cost'), field('fic_note')] } })
    replies = { 'tenant-definitions?kind=LOOKUP_LIST': () => json(lists([definition()])),
      'tenant-definitions?kind=FIELD_SET': () => json(lists([fieldSet], { kind: 'FIELD_SET' })) }
    render(<TenantDefinitionsWorkspace/>)
    await openMenu('MOC')
    await user.click(screen.getByRole('button', { name: 'Retire' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Confirm' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ kind: 'FIELD_SET', content: { fields: [{ key: 'fic_cost', active: false }, { key: 'fic_note', active: false }] } })
  }, 20000)
})

// UXF-09: the draft editor and the new-list form end in the shared action bar: Cancel first, then Save draft / Continue.
describe('form action bars', () => {
  it('puts Cancel first in the new-list form and the draft editor', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/system-lookups')
    replies = { 'tenant-definitions': () => json(lists([definition()])) }
    render(<TenantDefinitionsWorkspace/>)
    await rowOf('FIC_PRIORITY')
    await user.click(screen.getByRole('button', { name: 'New' }))
    const panel = await screen.findByTestId('definition-new')
    const bar = panel.querySelector('.record-form-actions') as HTMLElement
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Continue'])
    await user.type(within(panel).getByRole('textbox'), 'FIC_NEW')
    await user.click(within(bar).getByRole('button', { name: 'Continue' }))
    const editor = await waitFor(() => { const found = document.querySelector('.record-form-actions--sticky'); if (!found) throw new Error('editor not open'); return found as HTMLElement })
    expect(within(editor).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save draft'])
    expect(sent).toHaveLength(0)
  }, 20000)
})
