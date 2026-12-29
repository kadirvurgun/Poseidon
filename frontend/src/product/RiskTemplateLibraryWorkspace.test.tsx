import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { RiskTemplateLibraryWorkspace, TemplateEditor, methodForm, parseMethod } from './RiskTemplateLibraryWorkspace'
import { emptyTemplate } from './risk-api'
import { riskCopy } from './RiskWorkspaceParts'

// UAT2-DEFS-20261207 (PO E2E T02): a risk method draft opens in the side panel; its preparer edits it, another person publishes it.
const me = '11111111-1111-4111-8111-111111111111', other = '22222222-2222-4222-8222-222222222222', methodId = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
const content = { code: 'FICTIONAL-RM-3X3', title: 'FICTIONAL matrix', likelihoods: [{ code: 'L1', label: 'Rare' }, { code: 'L2', label: 'Likely' }],
  severities: [{ code: 'S1', label: 'Minor' }, { code: 'S2', label: 'Major' }],
  cells: [{ likelihood: 'L1', severity: 'S1', result: 'A', rank: 0 }, { likelihood: 'L1', severity: 'S2', result: 'B', rank: 1 }, { likelihood: 'L2', severity: 'S1', result: 'B', rank: 1 }, { likelihood: 'L2', severity: 'S2', result: 'C', rank: 2 }],
  sourceRefs: ['FICTIONAL-SMS-1'], changeReason: 'FICTIONAL configuration for test only' }
const method = (patch: Record<string, unknown> = {}) => ({ id: methodId, code: content.code, revision: 1, version: 4, status: 'DRAFT', content, hash: 'h'.repeat(64), actorId: me,
  savedAt: '2026-12-06T09:00:00Z', publishedBy: null, publishedAt: null, canPublish: false, canEdit: true, ...patch })
let calls: { method: string; path: string; body: unknown }[] = []
function transport(item: ReturnType<typeof method>) {
  calls = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const path = new URL(url, 'https://synthetic.invalid').pathname
    if (init?.method) calls.push({ method: init.method, path, body: JSON.parse(String(init.body)) })
    if (path === '/api/v1/auth/session') return json({ authenticated: true, canRead: true, actorId: me, tenantId: other, csrfToken: 'synthetic-only' })
    if (path === '/api/v1/hse/risk-templates') return json({ items: [], offset: 0, limit: 25, hasMore: false, canWrite: false, canPublish: false, workTypes: [] })
    if (path === '/api/v1/hse/risk-methods' && !init?.method) return json({ items: [item], canWrite: true, canPublish: item.canPublish })
    if (path.startsWith('/api/v1/hse/risk-methods')) return json(method({ ...item, version: item.version + 1 }))
    return json({ destinations: [], canSearch: false })
  }))
}
beforeEach(async () => { await changeAppLanguage('en', false); history.replaceState(null, '', '/app/risk-template-library'); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('risk methods (T02)', () => {
  it('opens the preparer\'s draft with its matrix and an edit action, without a publish action', async () => {
    transport(method())
    render(<RiskTemplateLibraryWorkspace/>); const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'FICTIONAL matrix' }))
    const panel = screen.getByTestId('risk-method-detail')
    expect(within(panel).getByRole('table')).toHaveTextContent('Likely')
    expect(within(panel).getByRole('note')).toBeInTheDocument()
    expect(within(panel).queryByRole('button', { name: /Publish/ })).toBeNull()
    await user.click(within(panel).getByRole('button', { name: 'Edit draft' }))
    const title = within(panel).getByDisplayValue('FICTIONAL matrix')
    await user.clear(title); await user.type(title, 'FICTIONAL corrected')
    // PO6-D form action standard: Cancel · Save side by side in a bar fixed to the window.
    const bar = within(panel).getByRole('button', { name: 'Save' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
    await user.click(within(panel).getByRole('button', { name: 'Save' }))
    await vi.waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', path: '/api/v1/hse/risk-methods/' + methodId, body: { expectedVersion: 4, contentHash: 'h'.repeat(64), content: { code: content.code, title: 'FICTIONAL corrected' } } })
  })
  it('lets another person publish only after a reason and an explicit confirmation', async () => {
    transport(method({ actorId: other, canEdit: false, canPublish: true }))
    render(<RiskTemplateLibraryWorkspace/>); const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'FICTIONAL matrix' }))
    const panel = screen.getByTestId('risk-method-detail')
    expect(within(panel).queryByRole('button', { name: 'Edit draft' })).toBeNull()
    const publish = within(panel).getByRole('button', { name: /Publish/ })
    expect(publish).toBeDisabled()
    await user.type(within(panel).getByRole('textbox', { name: /Reason|Gerekçe/ }), 'FICTIONAL HSEQ review done')
    await user.click(publish)
    expect(calls).toHaveLength(0)
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: /Publish/ }))
    await vi.waitFor(() => expect(calls[0]?.path).toBe(`/api/v1/hse/risk-methods/${methodId}/publish`))
  })
  it('turns a saved method back into the editor text without loss', () => {
    const form = methodForm(content)
    expect(parseMethod(form.code, form.title, form.likelihoods, form.severities, form.cells, form.sources, form.reason)).toEqual(content)
  })
})

// UAT-QA-061: hazards are added as rows, never typed as "hazard | consequence | control" lines.
describe('risk template hazards (QA-061)', () => {
  it('adds, fills and removes hazard rows and saves them as structured hazards', async () => {
    const onSave = vi.fn(), user = userEvent.setup()
    render(<TemplateEditor draft={{ id: methodId, code: 'FICTIONAL-T1', revision: null, version: null, content: emptyTemplate() }} t={riskCopy.en} busy={false} onCancel={() => {}} onSave={onSave}/>)
    expect(screen.queryByText(/hazard \| consequence/)).toBeNull()
    expect(screen.getByText('No hazard added yet.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Add hazard' }))
    await user.click(screen.getByRole('button', { name: 'Add hazard' }))
    const first = screen.getByRole('group', { name: 'Hazard 1' })
    await user.type(within(first).getByRole('textbox', { name: /^Hazard 1/ }), 'FICTIONAL fall from height')
    await user.type(within(first).getByRole('textbox', { name: /Possible consequences/ }), 'FICTIONAL injury')
    await user.type(within(first).getByRole('textbox', { name: /Default controls/ }), 'FICTIONAL harness{Enter}FICTIONAL guard rail')
    await user.tab()
    await user.click(screen.getByRole('button', { name: 'Remove: Hazard 2' }))
    expect(screen.queryByRole('group', { name: 'Hazard 2' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Save' }))
    const saved = onSave.mock.calls[0][0].content.hazards
    expect(saved).toHaveLength(1)
    expect(saved[0]).toMatchObject({ description: 'FICTIONAL fall from height', consequences: ['FICTIONAL injury'], defaultControls: [{ description: 'FICTIONAL harness', kind: 'EXISTING' }, { description: 'FICTIONAL guard rail' }] })
  })
})
