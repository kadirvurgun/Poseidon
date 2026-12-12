import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { CompanyListWorkspace } from './CompanyListWorkspace'
import { menuPlace } from './menu-v2'

// MD-03: Tanımlamalar › Limanlar / Tedarikçiler / İş izni iş türleri / Zorunlu sertifikalar. Mocked API only; FICTIONAL codes and names.
const writer = '22222222-2222-4222-8222-222222222222', approver = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const content = (items: { key: string; text: string; area?: string | null }[]) => ({ title: 'FICTIONAL list', basis: 'FICTIONAL example for testing.',
  items: items.map(i => ({ key: i.key, text: i.text, area: i.area ?? null, required: null, allowNotApplicable: null })),
  acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [], chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null })
const rule = (patch: Record<string, unknown>) => ({ id: '55555555-5555-4555-8555-555555555555', kind: 'PORT_LIST', revision: 2, version: 7, state: 'APPROVED',
  content: content([{ key: 'FIC-NORTH', text: 'FICTIONAL North Harbour' }, { key: 'FIC-SOUTH', text: 'FICTIONAL South Harbour' }]), hash: 'a'.repeat(64), missing: [], actorId: writer,
  savedAt: '2026-12-05T10:00:00Z', provenance: 'Manual', approvedBy: approver, approvedAt: '2026-12-05T11:00:00Z', approvalReason: 'FICTIONAL approval reason', endedAt: null, endReason: null,
  canEdit: false, canApprove: false, canWithdraw: false, ...patch })
let items: unknown[] = []
let canDraft = true
let sent: { path: string; body: Record<string, unknown> }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  items = [rule({})]; canDraft = true; sent = []
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const url = String(input)
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: writer, tenantId: writer, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') { sent.push({ path: url.replace(/^.*\/api\/v1\//, ''), body: JSON.parse(String(init.body)) }); return json({ id: writer, revision: 3, version: 1, replayed: false }) }
    if (url.includes('company-rules')) return json({ items, people: [], roles: [], canDraft, canApprove: false, copilot: { provider: null, models: [], defaultModel: null } })
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

describe('company list pages', () => {
  it('sit under Definitions as their own pages', () => {
    for (const key of ['ports', 'suppliers', 'ptw-work-types', 'required-certificates']) expect(menuPlace(key)?.section.key).toBe('definitions')
  })

  it('opens on a grid of the entries in use and says that changes need another person', async () => {
    history.replaceState(null, '', '/app/ports')
    render(<CompanyListWorkspace page="ports"/>)
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText('FIC-NORTH')).toBeInTheDocument()
    expect(within(grid).getByText('FICTIONAL South Harbour')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Liman listesi' })).toBeInTheDocument()
    expect(document.querySelector('[data-state="in-use"]')?.textContent).toContain('2')
    expect(document.querySelector('[data-state="governed"]')?.textContent).toMatch(/başka bir yetkili/)
  })

  it('removes an entry in a new draft version, never in the version in use', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/ports')
    render(<CompanyListWorkspace page="ports"/>)
    const grid = await screen.findByRole('table')
    await user.click(within(grid).getByRole('radio', { name: /FIC-NORTH/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].path).toBe('company-rules')
    expect(sent[0].body).toMatchObject({ kind: 'PORT_LIST', expectedVersion: null, content: { items: [{ key: 'FIC-SOUTH' }] } })
    expect(sent[0].body.id).not.toBe('55555555-5555-4555-8555-555555555555')
  })

  it("does not change another person's waiting draft", async () => {
    const user = userEvent.setup()
    items = [rule({}), rule({ id: '66666666-6666-4666-8666-666666666666', revision: 3, version: 2, state: 'DRAFT', approvedBy: null, approvedAt: null, approvalReason: null, actorId: approver, canEdit: false })]
    history.replaceState(null, '', '/app/ports')
    render(<CompanyListWorkspace page="ports"/>)
    const grid = await screen.findByRole('table')
    expect(document.querySelector('[data-state="draft-waiting"]')).not.toBeNull()
    await user.click(within(grid).getByRole('radio', { name: /FIC-NORTH/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
  })

  it('shows no command to a reader and names a missing approved version', async () => {
    items = []; canDraft = false
    history.replaceState(null, '', '/app/suppliers')
    render(<CompanyListWorkspace page="suppliers"/>)
    expect(await screen.findByRole('heading', { name: 'Tedarikçi listesi' })).toBeInTheDocument()
    expect(document.querySelector('[data-state="not-configured"]')).not.toBeNull()
    expect(screen.queryByRole('button', { name: 'Yeni' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Sil' })).toBeNull()
  })

  it('shows the vessels an entry applies to for required certificates', async () => {
    items = [rule({ kind: 'REQUIRED_CERTIFICATES', content: content([{ key: 'FIC-IOPP', text: 'FICTIONAL oil certificate', area: 'TUGS' }]) })]
    history.replaceState(null, '', '/app/required-certificates')
    render(<CompanyListWorkspace page="required-certificates"/>)
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText('FIC-IOPP')).toBeInTheDocument()
    expect(within(grid).getAllByRole('columnheader').length).toBeGreaterThanOrEqual(3)
  })
})
