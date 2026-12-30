import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { patternText } from '../components/patterns'
import { AppraisalTemplatesWorkspace } from './AppraisalTemplatesWorkspace'
import { CrewAppraisalsWorkspace } from './CrewAppraisalsWorkspace'
import { clearNewRecord } from './new-record-vessel'
import { standardBar } from '../test/form-action-bar'

// NP-11 B. Mocked API only; synthetic ids and FICTIONAL names.
const ship = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222', need = '33333333-3333-4333-8333-333333333333', me = '44444444-4444-4444-8444-444444444444', other = '66666666-6666-4666-8666-666666666666', subject = '77777777-7777-4777-8777-777777777777'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const named = { vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional ship' }, at = '2026-12-14T08:00:00Z', person = { id: subject, displayName: 'Fictional Person', nameState: 'Visible' }
const content = { title: 'FICTIONAL template', basis: 'FICTIONAL basis', scale: [{ value: 1, label: 'FICTIONAL low' }, { value: 3, label: 'FICTIONAL high' }], sections: [{ code: 'S1', title: 'FICTIONAL work' }],
  questions: [{ code: 'Q1', section: 'S1', text: 'FICTIONAL first', required: true }, { code: 'Q2', section: 'S1', text: 'FICTIONAL second', required: true }], allRanks: true, ranks: [], overall: 'AVERAGE' }
const row = (patch = {}) => ({ id, ...named, person, own: false, rank: 'Chief Officer', template: 'FIC · 1', reason: 'PERIODIC', periodFrom: '2026-01-01', periodTo: '2026-06-30', state: 'SHARED', version: 4, acknowledgement: null, canEdit: false, canWithdraw: false, savedAt: at, ...patch })
const item = (patch = {}) => ({ id, ...named, person, own: false, rank: 'Chief Officer', templateId: other, templateCode: 'FIC', templateVersion: 1, template: content, reason: 'PERIODIC', periodFrom: '2026-01-01', periodTo: '2026-06-30', state: 'DRAFT', version: 4, appraiserId: me,
  content: { answers: [{ question: 'Q1', rating: 3, remark: null, notRatedReason: null }], trainingNeeds: [], summary: null }, overall: { state: 'WITHHELD', value: null }, acknowledgement: null, reviewerId: null, closedAt: null, missing: ['answers'], steps: ['SHARE', 'WITHDRAW'],
  canSave: true, canPlan: false, plans: [], history: [], createdAt: at, savedAt: at, statements: [], paper: null, appraisers: [], ...patch })
const template = (patch = {}) => ({ id, code: 'FIC', versionNo: 1, state: 'APPROVED', version: 5, content, createdBy: other, createdAt: at, approvedBy: me, approvedAt: at, savedAt: at, missing: [], steps: ['WITHDRAW'], canSave: false, history: [], ...patch })
const sent: { url: string; method: string; body: Record<string, unknown> }[] = []
let list: unknown, record: unknown, refusal: Response | null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  list = { items: [row()], truncated: false, canWrite: true, fleet: [{ id: ship, code: 'SYN-1', name: 'Fictional ship', kind: 'Ship', canWrite: true, status: 'Active' }], coverage: [] }; record = item(); refusal = null; sent.length = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false, actorId: me, tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method && init.method !== 'GET') { sent.push({ url, method: init.method, body: JSON.parse(String(init.body)) as Record<string, unknown> }); return refusal ?? json(record) }
    if (url.includes('/crew-appraisals/options')) return json({ people: [{ person, rank: 'Chief Officer', from: '2026-01-01', to: null }], templates: [{ id: other, code: 'FIC', versionNo: 1, title: 'FICTIONAL template', allRanks: true, ranks: [] }], truncated: false })
    if (url.includes('/crew-appraisals')) return json(url.includes(`/crew-appraisals/${id}`) ? record : list)
    if (url.includes('/appraisal-templates')) return json(url.includes(`/appraisal-templates/${id}`) ? record
      : { items: [{ id, code: 'FIC', versionNo: 1, title: 'FICTIONAL template', state: 'APPROVED', version: 5, questions: 2, allRanks: true, ranks: [], canEdit: false, canWithdraw: true, savedAt: at }], truncated: false, canWrite: true })
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (address = `?vessel=${ship}&record=${id}`) => { history.replaceState(null, '', '/app/crew-appraisals' + address); return render(<CrewAppraisalsWorkspace/>) }
const templates = (address = '') => { history.replaceState(null, '', '/app/appraisal-templates' + address); return render(<AppraisalTemplatesWorkspace/>) }
const find = (selector: string) => waitFor(() => { const e = document.querySelector<HTMLElement>(selector); if (!e) throw new Error(selector); return e })
const step = async (name: string) => { const form = await find(`[data-step="${name}"]`); await userEvent.click(form.querySelector('summary')!); return form }

describe('crew appraisals', () => {
  it('opens on the list of every vessel and shows the state, not a result', async () => {
    open(''); expect((await screen.findAllByText('Waiting for the person')).length).toBeGreaterThan(0)
    expect(screen.getAllByText('Fictional Person').length).toBeGreaterThan(0); expect(document.querySelector('[data-overall]')).toBeNull()
  })
  it('shows an unrated question as not rated, withholds the overall result and keeps sharing closed', async () => {
    open(); const question = await find('[data-question="Q2"]')
    expect(within(question).getByText('Not rated')).toBeInTheDocument(); expect(question.querySelector('[data-rating]')).toBeNull()
    expect(document.querySelector('[data-overall="WITHHELD"]')).toHaveTextContent('Not shown: a required question is not rated'); expect(document.querySelector('[data-step="SHARE"] button')).toBeDisabled()
    expect(within(screen.getByTestId('appraisal-missing')).getByText(/A rating, or the reason for no rating/)).toBeInTheDocument()
  })
  it('refuses an overall figure beside an unrated required question', async () => {
    record = item({ overall: { state: 'SHOWN', value: 3 } }); open()
    await waitFor(() => expect(document.querySelector('article')).toBeNull()); await screen.findByRole('button', { name: 'Try again' }); expect(document.querySelector('[data-overall]')).toBeNull()
  })
  it('saves a rating with the version that was read, and takes the reason away when a rating comes', async () => {
    const user = userEvent.setup(); record = item({ content: { answers: [{ question: 'Q2', rating: null, remark: null, notRatedReason: 'FICTIONAL not observed' }], trainingNeeds: [], summary: null } }); open(`?vessel=${ship}&record=${id}&mode=edit`)
    const question = await screen.findByRole('group', { name: 'FICTIONAL second' }); expect(within(question).getByLabelText('Why it is not rated')).toHaveValue('FICTIONAL not observed')
    await user.selectOptions(within(question).getByLabelText('Rating'), '1'); expect(within(question).queryByLabelText('Why it is not rated')).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Save' })); await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ method: 'PUT', body: { expectedVersion: 4, content: { answers: [{ question: 'Q2', rating: 1, notRatedReason: null }] } } })
  })
  it('tells the person that the acknowledgement is not agreement and sends the comment', async () => {
    record = item({ own: true, state: 'SHARED', missing: [], steps: ['ACKNOWLEDGE'], canSave: false, appraiserId: other }); const user = userEvent.setup(); open()
    const form = await step('ACKNOWLEDGE'); expect(form).toHaveTextContent('It does not mean agreement.'); await user.type(within(form).getByLabelText('Comment of the person'), 'FICTIONAL comment')
    await user.click(within(form).getByRole('button', { name: 'I have seen this appraisal' })); await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toEqual({ action: 'ACKNOWLEDGE', expectedVersion: 4, reason: null, comment: 'FICTIONAL comment', outcome: null, witness: null, signedOn: null, witnessPersonId: null, appraiserId: null })
  })
  it('gives the recorder of a paper no rating and asks for the witness and the date', async () => {
    record = item({ state: 'SHARED', missing: [], steps: ['RECORD_PAPER'], canSave: false, appraiserId: other, content: null, overall: null }); const user = userEvent.setup(); open()
    const form = await step('RECORD_PAPER'); expect(document.querySelector('[data-state="CONTENT_HIDDEN"]')).not.toBeNull(); expect(document.querySelector('[data-rating]')).toBeNull(); const button = within(form).getByRole('button', { name: 'Record acknowledgement on paper' }); expect(button).toBeDisabled()
    await user.selectOptions(within(form).getByLabelText('What happened'), 'REFUSED'); await user.type(within(form).getByLabelText('Witness'), 'FICTIONAL witness'); fireEvent.change(within(form).getByLabelText('Date on the paper'), { target: { value: '2026-07-01' } }); await user.click(button)
    await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ action: 'RECORD_PAPER', outcome: 'REFUSED', witness: 'FICTIONAL witness', signedOn: '2026-07-01' })
  })
  it('labels a paper as recorded by another person and plans a training need once', async () => {
    record = item({ state: 'CLOSED', missing: [], steps: [], canSave: false, canPlan: true, reviewerId: other, closedAt: at, acknowledgement: { kind: 'PAPER', byAnother: true, recordedBy: other, recordedAt: at, witness: 'FICTIONAL witness', signedOn: '2026-07-01', comment: null },
      content: { answers: [], trainingNeeds: [{ id: need, title: 'FICTIONAL course' }, { id: other, title: 'FICTIONAL planned course' }], summary: null }, plans: [{ needId: other, itemId: me }] }); const user = userEvent.setup(); open()
    expect(await screen.findByText('Signed on paper, recorded by another person')).toBeInTheDocument(); expect(document.querySelector(`[data-need="${other}"] [data-status="PLANNED"]`)).not.toBeNull()
    await user.click(screen.getByRole('button', { name: 'Add to training plan' })); await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].url).toContain(`/training-needs/${need}/plan`)
  })
  it('asks for a reason and a named witness when the person can answer alone', async () => {
    record = item({ state: 'SHARED', missing: [], steps: ['RECORD_PAPER'], canSave: false, appraiserId: other, content: null, overall: null, paper: { sharedOn: '2026-07-01', hasAccount: true, witnesses: [{ id: need, displayName: 'Fictional Witness', nameState: 'Visible' }] } }); const user = userEvent.setup(); open()
    const form = await step('RECORD_PAPER'); expect(form).toHaveTextContent('can answer alone at any time'); const button = within(form).getByRole('button', { name: 'Record acknowledgement on paper' }); expect(within(form).getByLabelText('Date on the paper')).toHaveAttribute('min', '2026-06-30')
    await user.selectOptions(within(form).getByLabelText('What happened'), 'REFUSED'); await user.type(within(form).getByLabelText('Witness'), 'FICTIONAL witness'); fireEvent.change(within(form).getByLabelText('Date on the paper'), { target: { value: '2026-07-01' } })
    await user.type(within(form).getByLabelText('Reason'), 'FICTIONAL reason for paper'); expect(button).toBeDisabled(); await user.selectOptions(within(form).getByLabelText('Person who was present'), need); await user.click(button)
    await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ reason: 'FICTIONAL reason for paper', witnessPersonId: need, outcome: 'REFUSED' })
  })
  it('shows the words of the person beside the paper and lets the person add more after closing', async () => {
    record = item({ own: true, state: 'CLOSED', missing: [], steps: ['ADDENDUM'], canSave: false, appraiserId: other, reviewerId: other, closedAt: at, acknowledgement: { kind: 'REFUSED', byAnother: true, recordedBy: other, recordedAt: at, witness: 'FICTIONAL witness', signedOn: '2026-07-01', comment: null },
      statements: [{ at, afterClosure: false, comment: 'FICTIONAL own word' }] }); const user = userEvent.setup(); open()
    expect(await find('[data-statement="OWN"]')).toHaveTextContent('Added by the person with the own account'); expect(screen.getByText('FICTIONAL own word')).toBeInTheDocument(); expect(screen.getByText(/FICTIONAL witness/)).toBeInTheDocument()
    const form = await step('ADDENDUM'), button = within(form).getByRole('button', { name: 'Add my own acknowledgement or comment' }); expect(button).toBeDisabled(); await user.type(within(form).getByLabelText('Comment of the person'), 'FICTIONAL later'); await user.click(button)
    await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ action: 'ADDENDUM', comment: 'FICTIONAL later', outcome: null })
  })
  it('gives a draft without an appraiser to another one, with a reason', async () => {
    record = item({ missing: [], steps: ['REASSIGN', 'DISCARD'], canSave: false, appraiserId: other, content: null, overall: null, appraisers: [need] }); const user = userEvent.setup(); open()
    const form = await step('REASSIGN'), button = within(form).getByRole('button', { name: 'Give the draft to another appraiser' }); expect(document.querySelector('[data-state="ORPHAN"]')).not.toBeNull(); await user.type(within(form).getByLabelText('Reason'), 'FICTIONAL left the company'); expect(button).toBeDisabled()
    await user.selectOptions(within(form).getByLabelText('New appraiser'), need); await user.click(button); await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ action: 'REASSIGN', reason: 'FICTIONAL left the company', appraiserId: need })
  })
  it('explains an account without a person', async () => {
    refusal = json({ code: 'person_link_required' }, 403); const user = userEvent.setup(); open(`?vessel=${ship}&record=new`)
    await user.selectOptions(await screen.findByLabelText('Person'), subject); await user.selectOptions(screen.getByLabelText('Template'), other); await user.selectOptions(screen.getByLabelText('Reason for the appraisal'), 'PROMOTION')
    fireEvent.change(screen.getByLabelText('Period from'), { target: { value: '2026-01-01' } }); fireEvent.change(screen.getByLabelText('Period to'), { target: { value: '2026-06-30' } }); await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByText(/Your account is not linked to a person/)).toBeInTheDocument(); expect(sent[0].body).toMatchObject({ personId: subject, templateId: other, reason: 'PROMOTION', periodFrom: '2026-01-01', periodTo: '2026-06-30' })
  })
  it('UXF-10: keeps Save open on an empty new appraisal, names the open fields and sends nothing; Cancel stands first', async () => {
    const user = userEvent.setup(); open(`?vessel=${ship}&record=new`); await screen.findByLabelText('Person')
    // PO6-D form action standard: the primary action of the bar is called "Save".
    const save = screen.getByRole('button', { name: 'Save' }), bar = save.closest('.record-form-actions') as HTMLElement
    expect(save).toBeEnabled(); expect(within(bar).getAllByRole('button')[0]).toHaveTextContent(patternText('entity.cancel', undefined, 'en')); expect(within(bar).getAllByRole('button').at(-1)).toBe(save)
    await user.click(save)
    const summary = await find('.form-error-summary'); expect(summary).toHaveTextContent('Person'); expect(summary).toHaveTextContent('Period to'); expect(screen.getByLabelText('Person')).toHaveAttribute('aria-invalid', 'true')
    expect(sent).toHaveLength(0)
  })
  it('QA-007: New of the grid opens the new appraisal with the vessel as its first field; an open appraisal has none', async () => {
    const user = userEvent.setup(); open('')
    await user.click(await find('[data-command="new"]'))
    const vessel = await screen.findByTestId('new-record-vessel')
    expect(vessel).toHaveTextContent('SYN-1'); expect(window.location.search).toContain('record=new')
    expect(vessel.compareDocumentPosition(await screen.findByLabelText('Person')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    clearNewRecord(); cleanup(); open(); await screen.findAllByText('Fictional Person')
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
  })
})

describe('appraisal templates', () => {
  it('opens on a grid and prepares a change of an approved version as a new version of the same code', async () => {
    record = template(); const user = userEvent.setup(); templates(); await user.click(await screen.findByRole('button', { name: 'FICTIONAL template' }))
    await user.click(await screen.findByRole('button', { name: 'Prepare a new version' })); expect(await screen.findByLabelText('Code')).toBeDisabled(); expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Save' })); await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0]).toMatchObject({ method: 'POST', body: { code: 'FIC', content: { title: 'FICTIONAL template' } } }); expect(sent[0].url).toMatch(/\/appraisal-templates$/)
  })
  it('refuses a template that its author approved', async () => {
    record = template({ approvedBy: other }); templates('?record=' + id); expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument(); expect(screen.queryByText('FICTIONAL basis')).toBeNull()
  })
  it('builds the scale, a section and a question', async () => {
    record = template({ state: 'DRAFT', approvedBy: null, approvedAt: null, steps: [], canSave: true }); const user = userEvent.setup(); templates('?record=new'); await user.type(await screen.findByLabelText('Code'), 'FIC-2')
    await user.click(within(screen.getByTestId('template-scale')).getByRole('button', { name: 'Add' })); await user.type(screen.getByLabelText('Meaning'), 'FICTIONAL low'); await user.click(screen.getByRole('button', { name: 'Add section' })); await user.click(screen.getByRole('button', { name: 'Add question' }))
    await user.type(screen.getByRole('textbox', { name: 'Question' }), 'FICTIONAL question'); await user.click(screen.getByRole('button', { name: 'Save' })); await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toMatchObject({ code: 'FIC-2', content: { scale: [{ value: 1, label: 'FICTIONAL low' }], sections: [{ code: 'S1', title: null }], questions: [{ code: 'Q1', section: 'S1', text: 'FICTIONAL question', required: true }], overall: 'NONE' } })
  })
  it('refuses a foreign address', async () => { templates('?record=nothing'); expect(await screen.findByText('The record was not found or is not visible to you.')).toBeInTheDocument() })
})

describe('PO6-D form action standard', () => {
  it('ends the new appraisal form with Cancel · Save fixed to the bottom, and Cancel goes back to the list without saving', async () => {
    const user = userEvent.setup(); open(`?vessel=${ship}&record=new`)
    await screen.findByLabelText('Period from')
    const shown = standardBar(); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
    await user.click(within(shown.bar).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(window.location.search).not.toContain('record=new')); expect(sent).toHaveLength(0)
  })
  it('ends the rating form with Cancel · Save, and Cancel opens the appraisal again without saving', async () => {
    const user = userEvent.setup(); open(`?vessel=${ship}&record=${id}&mode=edit`)
    await screen.findByRole('group', { name: 'FICTIONAL second' })
    const shown = standardBar(); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
    await user.click(within(shown.bar).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(window.location.search).not.toContain('mode=edit')); expect(window.location.search).toContain(`record=${id}`); expect(sent).toHaveLength(0)
  })
  it('ends the template form with Cancel · Save and keeps "Add section" out of the bar', async () => {
    const user = userEvent.setup(); templates('?record=new')
    await screen.findByRole('button', { name: 'Add section' })
    const shown = standardBar(); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
    expect(within(shown.bar).queryByRole('button', { name: 'Add section' })).toBeNull()
    await user.click(within(shown.bar).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(window.location.search).toBe('')); expect(sent).toHaveLength(0)
  })
})
