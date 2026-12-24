import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { MasterSmsReviewWorkspace } from './MasterSmsReviewWorkspace'
import { standardBar } from '../test/form-action-bar'

// NP-11 A, ISM Code 5.1.5. Mocked API only; synthetic ids and FICTIONAL names.
const ship = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222', rec = '33333333-3333-4333-8333-333333333333', me = '44444444-4444-4444-8444-444444444444', owner = '66666666-6666-4666-8666-666666666666'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const named = { vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional ship' }, at = '2026-12-14T08:00:00Z'
const fleet = (items: unknown[], canWrite = false) => ({ items, truncated: false, canWrite, fleet: [{ id: ship, code: 'SYN-1', name: 'Fictional ship', kind: 'Ship', canWrite, status: 'Active' }], coverage: [] })
const row = (patch = {}) => ({ id, ...named, state: 'SUBMITTED', version: 4, edition: 1, periodFrom: '2026-01-01', periodTo: '2026-11-30', reviewedOn: '2026-12-01', deficiencies: 2, recommendations: 3, awaitingAnswer: 1, openActions: 1, overdueActions: 1, canEdit: false, canWithdraw: false, savedAt: at, contentHidden: false, ...patch })
const due = (patch = {}) => ({ id: ship, ...named, dueState: 'NO_INTERVAL', lastReviewedOn: '2026-12-01', dueOn: null, intervalDays: null, ruleRevision: null, ...patch })
const content = { periodFrom: '2026-01-01', periodTo: '2026-11-30', sections: [{ code: 'ISM_8', result: 'DEFICIENT', companyReference: null, remarks: 'FICTIONAL remark' }], findings: [], conclusion: null, evidence: [{ kind: 'DRILL', id: rec, section: null, revision: 2 }],
  recommendations: [{ id: rec, section: 'ISM_8', text: 'FICTIONAL recommendation', findingId: null, documentId: null }] }
const review = (patch = {}) => ({ id, ...named, state: 'DRAFT', version: 4, edition: 1, hash: 'a'.repeat(64), content, reviewedOn: null, createdBy: me, createdAt: at, savedAt: at, missing: ['conclusion', 'sections'], steps: ['SUBMIT', 'WITHDRAW'], canSave: true,
  evidence: [{ kind: 'DRILL', id: rec, label: null, state: 'UNAVAILABLE', revision: 2, href: null }], documents: [], actions: [], editions: [], history: [], contentHidden: false, ...patch })
const answer = (patch = {}) => ({ id: rec, state: 'AWAITING', version: 7, ownerId: null, dueOn: null, overdue: false, steps: ['ACCEPT', 'DECLINE'], history: [], ...patch })
const sent: { url: string; method: string; body: Record<string, unknown> }[] = []
let list: unknown, dues: unknown, record: unknown, refusal: Response | null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  list = fleet([row()]); dues = fleet([due()]); record = review(); refusal = null; sent.length = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false, actorId: me, tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes('/sms-reviews')) {
      if (init?.method && init.method !== 'GET') { sent.push({ url, method: init.method, body: JSON.parse(String(init.body)) as Record<string, unknown> }); return refusal ?? json(record) }
      if (url.includes('/due')) return json(dues)
      if (url.includes('/options')) return json({ evidence: [{ kind: 'INSPECTION', id: owner, label: 'FICTIONAL inspection', state: 'OPEN', revision: 1, href: null }], documents: [], truncated: false, people: [{ id: owner, roles: ['master'], canOwn: true }] })
      return json(url.includes(`/sms-reviews/${id}`) ? record : list)
    }
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (address: string) => { history.replaceState(null, '', address); return render(<MasterSmsReviewWorkspace/>) }
const recordAddress = `/app/master-sms-review?vessel=${ship}&record=${id}`

describe('the Master\'s SMS review', () => {
  it('opens on the list of every vessel and never calls a review in time without an interval of the company', async () => {
    open('/app/master-sms-review')
    const status = await screen.findByTestId('sms-review-due')
    expect(within(status).getByText('No interval set')).toBeInTheDocument()
    // At most three rows stand above a grid: the status table comes after it.
    expect(document.querySelector('[data-record-grid]')!.compareDocumentPosition(status) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(status.querySelector('[data-state="NO_INTERVAL"]')).toHaveTextContent('nobody can say whether a review is due')
    expect(status.querySelector('[data-status="NOT_DUE"]')).toBeNull()
    expect((await screen.findAllByText('Submitted to the DPA')).length).toBeGreaterThan(0)
    expect(document.querySelector('[data-record-grid="master-sms-review"] [data-status="OVERDUE"]')).not.toBeNull()
  })
  it('refuses a due date that has no interval behind it', async () => {
    dues = fleet([due({ dueState: 'NOT_DUE', dueOn: '2027-12-01' })]); open('/app/master-sms-review')
    await screen.findAllByText('Submitted to the DPA')
    expect(screen.queryByTestId('sms-review-due')).toBeNull()
  })
  it('names what is missing, keeps Submit closed and shows an unanswered section as unanswered', async () => {
    open(recordAddress)
    const missing = await screen.findByTestId('sms-review-missing')
    expect(within(missing).getByText('The conclusion of the Master')).toBeInTheDocument()
    expect(document.querySelector('[data-step="SUBMIT"] button')).toBeDisabled()
    expect(document.querySelector('[data-section="ISM_1"] [data-status="UNANSWERED"]')).toHaveTextContent('Not answered yet')
    expect(document.querySelector('[data-evidence="UNAVAILABLE"]')).toHaveTextContent('Not visible to you or no longer available')
  })
  it('saves the draft with the version that was read and keeps a linked record that the writer cannot see', async () => {
    const user = userEvent.setup(); open(recordAddress + '&mode=edit')
    await user.type(await screen.findByLabelText('Conclusion of the Master'), 'FICTIONAL conclusion')
    await user.click(await screen.findByRole('checkbox', { name: 'Inspection: FICTIONAL inspection' }))
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ method: 'PUT', body: { expectedVersion: 4, content: { conclusion: 'FICTIONAL conclusion', evidence: [{ kind: 'DRILL', id: rec }, { kind: 'INSPECTION', id: owner }] } } })
  })
  it('gives the office no field for the text of the Master, and accepts only with an owner and a date', async () => {
    record = review({ state: 'ACKNOWLEDGED', missing: [], steps: [], canSave: false, actions: [answer()] })
    const user = userEvent.setup(); open(recordAddress + '&mode=edit')
    const form = await screen.findByRole('form', { name: 'Accept' , hidden: true })
    expect(screen.queryByRole('button', { name: 'Save' })).toBeNull(); expect(screen.queryByLabelText('Conclusion of the Master')).toBeNull()
    await user.click(form.closest('details')!.querySelector('summary')!)
    await user.type(within(form).getByLabelText('Reason'), 'FICTIONAL reason of the office')
    expect(within(form).getByRole('button', { name: 'Accept' })).toBeDisabled()
    await waitFor(() => expect(within(form).getByLabelText('Responsible person').querySelectorAll('option')).toHaveLength(2))
    await user.selectOptions(within(form).getByLabelText('Responsible person'), owner)
    fireEvent.change(within(form).getByLabelText('Due date'), { target: { value: '2027-01-31' } }); expect(within(form).getByRole('button', { name: 'Accept' })).toBeEnabled()
    await user.click(within(form).getByRole('button', { name: 'Accept' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].url).toContain(`/recommendations/${rec}/steps`)
    expect(sent[0].body).toEqual({ action: 'ACCEPT', expectedVersion: 7, reason: 'FICTIONAL reason of the office', ownerId: owner, dueOn: '2027-01-31', documentId: null, evidenceKind: null, evidenceId: null })
  })
  it('reports work only with a document or a record that proves it', async () => {
    record = review({ state: 'ACKNOWLEDGED', missing: [], steps: [], canSave: false, actions: [answer({ state: 'ACCEPTED', ownerId: me, dueOn: '2027-01-31', steps: ['REPORT'] })] }); const user = userEvent.setup(); open(recordAddress)
    const form = (await waitFor(() => { const e = document.querySelector<HTMLElement>('[data-step="REPORT"]'); if (!e) throw new Error('REPORT'); return e })); await user.click(form.querySelector('summary')!); const button = form.querySelector<HTMLButtonElement>('button[type="submit"]')!
    await user.type(within(form).getByLabelText('What was done and where the proof is'), 'FICTIONAL work done'); expect(button).toBeDisabled(); await waitFor(() => expect(within(form).getByLabelText('Record that proves it').querySelectorAll('option')).toHaveLength(2))
    await user.selectOptions(within(form).getByLabelText('Record that proves it'), 'INSPECTION' + owner); await user.click(button); await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ action: 'REPORT', documentId: null, evidenceKind: 'INSPECTION', evidenceId: owner })
  })
  it('says that the Master has an unsent draft and shows nothing of it', async () => {
    record = review({ contentHidden: true, hash: null, missing: [], steps: [], canSave: false, evidence: [], content: { periodFrom: null, periodTo: null, sections: [], findings: [], conclusion: null, evidence: [], recommendations: [] } }); open(recordAddress)
    expect(await screen.findByText(/The Master has not sent this text yet/)).toBeInTheDocument(); expect(document.querySelector('[data-section]')).toBeNull(); expect(screen.queryByTestId('sms-review-missing')).toBeNull()
  })
  it('refuses a list row that carries the period of a hidden draft', async () => {
    list = fleet([row({ state: 'DRAFT', contentHidden: true, deficiencies: null, recommendations: null })]); open('/app/master-sms-review'); expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument()
  })
  it('explains that only the appointed Master can write', async () => {
    refusal = json({ code: 'master_appointment_required' }, 403); const user = userEvent.setup(); open(recordAddress + '&mode=edit')
    await user.click(await screen.findByRole('button', { name: 'Save' }))
    expect(await screen.findByText(/Only the person who is currently appointed as Master/)).toBeInTheDocument()
  })
  it('refuses a foreign address', async () => {
    open('/app/master-sms-review?vessel=nothing'); expect(await screen.findByText('The record was not found or is not visible to you.')).toBeInTheDocument()
  })
})

describe('PO6-D form action standard', () => {
  it('ends the review form with Cancel · Save fixed to the bottom, and Cancel drops the text and opens the review again', async () => {
    const user = userEvent.setup(); open(recordAddress + '&mode=edit')
    await user.type(await screen.findByLabelText('Conclusion of the Master'), 'FICTIONAL unsaved')
    const shown = standardBar(); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
    await user.click(within(shown.bar).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(window.location.search).not.toContain('mode=edit')); expect(window.location.search).toContain(`record=${id}`); expect(sent).toHaveLength(0)
  })
})
