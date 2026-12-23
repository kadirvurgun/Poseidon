import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { cargoSection, CargoRecordsPanel, cargoWord } from './CargoRecordsPanel'
import { ScreenGrid } from './OperationRecordGrids'
import type { RecordNav } from './operation-record-route'
import { checkAnswers } from './company-rule-api'
import { bulkPurposes, causes, controlKinds, forms, outcomes, packingGroups, purposes, qualities, temperatureKinds } from './cargo-records-api'
import { rowStateText } from './CommandDashboardWorkspace'
import type { CommandRow } from './command-dashboard-api'

// SCREENS-CARGO UI. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', seen = '44444444-4444-4444-8444-444444444444', file = '55555555-5555-4555-8555-555555555555', trip = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-04T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const paper = (patch: object = {}) => ({ purpose: 'SDS', reference: 'FICTIONAL-SDS', edition: null, issuer: 'FICTIONAL issuer', issuedOn: null, validUntil: null, documentId: file, lot: null, method: null, sampledAt: null, measure: null, measureUnit: null, noExpiry: null, ...patch })
const details = (patch: object = {}) => ({ unNumber: null, properShippingName: null, classCode: null, subsidiaryRisks: [], packingGroup: 'UNKNOWN', marinePollutant: 'UNKNOWN', hazardCategory: null, pollutionCategory: null, bulkSchedule: null, grainProfile: null,
  responsibleRole: null, remarks: null, temperatures: [{ kind: 'FLASH_POINT', value: null, unit: 'CELSIUS', quality: 'MISSING' }], amounts: [], packages: [], documents: [paper()], ...patch })
const logistics = { voyageId: trip, reportedStowage: null, units: [] }
const content = (patch: object = {}) => ({ code: 'FICTIONAL-C1', cargoName: 'FICTIONAL cargo', form: 'PACKAGED', declaredBy: 'FICTIONAL shipper', declaredAt: null, details: details(), logistics, ...patch })
const ruleId = '88888888-8888-4888-8888-888888888888'
const rule = (patch: object = {}) => ({ id: ruleId, kind: 'CARGO_RULE_SET', revision: 2, state: 'APPROVED', title: 'FICTIONAL cargo rules', basis: 'FICTIONAL basis', acceptableAreas: ['PACKAGED'], validityMinutes: 1440, requireDeparture: null, approvedAt: at,
  items: [{ key: 'CLASS', text: 'FICTIONAL class question', area: 'CLASSIFICATION', required: true, allowNotApplicable: false }, { key: 'SEG', text: 'FICTIONAL segregation question', area: 'SEGREGATION', required: true, allowNotApplicable: true }], ...patch })
const item = (patch: object = {}) => ({ id: record, state: 'SUBMITTED', retractionCause: null, versionNo: 1, revision: 2, version: 7, content: content(), missingFields: ['unNumber', 'DOCUMENT_MANIFEST'], result: 'UNKNOWN', reasons: ['DECLARATION_INCOMPLETE', 'CARGO_RULE_SET_MISSING'],
  applicability: 'UNRESOLVED', validUntil: null, classification: null, linksWithheld: false, authoredByYou: false, observedByYou: false, canEdit: true, savedAt: at, ...patch })
const rights = (patch: object = {}) => ({ details: true, logistics: true, write: true, submit: true, observe: true, verifyClassification: true, reviewObservation: true, verifyRetraction: true, confirmClassification: false, acceptPass: false, acceptNotApplicable: false, ...patch })
const decider = { confirmClassification: true, acceptPass: true, acceptNotApplicable: true }
const list = (items: object[], patch: object = {}) => ({ vesselId: ship, items, truncated: false, voyages: [{ id: trip, label: 'FICTIONAL-V1' }], documents: [{ id: file, label: 'FICTIONAL document' }], rights: rights(), missingSources: ['SEGREGATION_SOURCE_MISSING'], rule: null, requiredPapers: [],
  outcomes: controlKinds.map(kind => ({ kind, outcomes: ['SEGREGATION', 'MARKING', 'COMPATIBILITY'].includes(kind) ? outcomes(kind).filter(o => o !== 'NOT_APPLICABLE') : ['UNKNOWN'] })), ...patch })
const observation = (patch: object = {}) => ({ id: seen, versionNo: 1, kind: 'SEGREGATION', outcome: 'PASS', description: 'FICTIONAL observation', observedAt: at, supersedes: null, correctedBy: null, actorId: actor, actorIsYou: false, savedAt: at, review: null, earlierReviews: [], ...patch })
const view = (head: object = item(), patch: object = {}) => ({ case: head, history: [{ revision: 2, versionNo: 1, state: 'SUBMITTED', action: 'SUBMIT', cause: null, reason: null, actorId: actor, actorIsYou: false, savedAt: at, content: null }], historyTruncated: false,
  observations: [observation()], classificationReviews: [], rights: rights(), ...patch })
const response = (items: object[], patch: object = {}) => ({ vesselId: ship, items, truncated: false, documents: [{ id: file, code: 'FICTIONAL-D1', title: 'FICTIONAL plan', currentRevision: 1, href: `/app/document-compare/${ship}?document=${file}` }],
  detailAccess: true, logisticsAccess: true, documentAccess: true, missingSources: ['EMS_CONTENT_MISSING', 'MFAG_CONTENT_MISSING'], humanCoordinationRequired: true, ...patch })

let replies: Record<string, unknown>, sent: { path: string; body: Record<string, unknown> }[]
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; replies = {}
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: ship, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return json({ id: record, revision: 3, version: 8, replayed: false }) }
    return Object.hasOwn(replies, path) ? json(replies[path]) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
const base = `vessels/${ship}/`, go = vi.fn()
// The panel shows one file by its address; the list of the files is the grid of the page.
const nav = (id: string, mode: RecordNav['mode'] = 'view'): RecordNav => ({ record: id, mode, back: '/app/back', go, href: (next, as) => `/app/x?record=${next}${as ? '&mode=' + as : ''}` })
const show = (id: string, at = record, mode: RecordNav['mode'] = 'view') => render(id === 'dangerous-goods-response' ? <CargoRecordsPanel screen={id} vessel={ship} language="en" onNavigate={go}/> : <CargoRecordsPanel screen={id} vessel={ship} language="en" onNavigate={go} nav={nav(at, mode)}/>)
const serve = (head: object = item(), patch: object = {}, listPatch: object = {}) => { replies[base + 'cargo-cases'] = list([head], listPatch); replies[`${base}cargo-cases/${record}`] = view(head, patch) }
const open = () => waitFor(() => expect(document.querySelector('[data-record]')).not.toBeNull())
const form = (name: string | RegExp) => screen.findByRole('form', { name, hidden: true })
const put = (root: HTMLElement, label: RegExp, value: string) => fireEvent.change(within(root).getByLabelText(label), { target: { value } })
const ready = (root: HTMLElement) => waitFor(() => expect(root.querySelector<HTMLButtonElement>('button[type=submit]')?.disabled).toBe(false))

it('keeps the result unknown without a rule set, leads to the company rules and offers no positive review', async () => {
  serve(); const shown = show('imdg-control'); await open()
  expect(shown.container.querySelector('[data-result]')?.textContent).toBe('Unknown'); expect(screen.getAllByText('No approved cargo rule set of the company').length).toBeGreaterThan(0); expect(screen.getByText('No segregation table')).toBeTruthy()
  expect(shown.container.querySelector('[data-field=MANIFEST], [data-field=DOCUMENT_MANIFEST]')?.textContent).toBe('Manifest')
  const review = await form('Review the observation'), options = [...review.querySelectorAll('option')].map(o => o.value); expect(options).toContain('FAIL'); expect(options).not.toContain('PASS'); expect(options).not.toContain('NOT_APPLICABLE')
  const classification = await form('Review the classification'); expect([...classification.querySelectorAll('option')].map(o => o.value)).not.toContain('VERIFIED')
  expect(screen.queryByRole('form', { name: 'Confirm the classification', hidden: true })).toBeNull(); fireEvent.click(screen.getByRole('button', { name: 'Open company rules' })); expect(go).toHaveBeenCalledWith('/app/tenant-configuration/rules')
  // Seen as correct is what a person saw, not a passed check.
  expect(screen.getAllByText(/Seen as correct/).length).toBeGreaterThan(0)
  await ready(classification); put(classification, /Result/, 'REJECTED'); put(classification, /Reason/, 'FICTIONAL review reason'); fireEvent.submit(classification)
  await waitFor(() => expect(sent).toEqual([{ path: `${base}cargo-cases/${record}/classification-review`, body: { expectedVersion: 7, result: 'REJECTED', reason: 'FICTIONAL review reason', ruleId: null, answers: null } }]))
})

it('hides the decisions from a person who wrote or observed for the file', async () => {
  serve(item({ authoredByYou: true })); const first = show('imdg-control'); await open(); await screen.findByText(/FICTIONAL observation/, { selector: 'bdi' })
  expect(screen.queryByRole('form', { name: 'Review the classification', hidden: true })).toBeNull(); expect(screen.getAllByText(/another person has to decide/).length).toBe(2); first.unmount()
  serve(item({ observedByYou: true })); show('imdg-control'); await open(); expect(await screen.findByText(/You wrote an observation for this file/)).toBeTruthy(); expect(screen.queryByRole('form', { name: 'Review the observation', hidden: true })).toBeNull()
})

it('says that parts are withheld instead of showing them empty', async () => {
  const closed = item({ content: content({ details: null, logistics: null }), missingFields: [], canEdit: false, linksWithheld: true, state: 'DRAFT', versionNo: 0 })
  serve(closed, { observations: null, classificationReviews: null }, { rights: rights({ details: false, logistics: false }) }); show('cargo-applicability'); await open()
  expect(screen.getByText(/You may not see the cargo details/)).toBeTruthy(); expect(screen.getByText(/You may not see the voyage/)).toBeTruthy(); expect(screen.getByText(/so you cannot edit it/)).toBeTruthy()
  expect(await screen.findByText('You may not see the observations and reviews.')).toBeTruthy()
})

it('sends a new file with empty cells as unknown and without zero', async () => {
  replies[base + 'cargo-cases'] = list([]); show('bulk-cargo-readiness', 'new'); const root = await form('New cargo file'); await ready(root)
  put(root, /^Code/, 'FICTIONAL-B1'); put(root, /Name of the cargo/, 'FICTIONAL ore'); put(root, /Declared by/, 'FICTIONAL shipper')
  fireEvent.click(within(root).getByRole('button', { name: 'Add a row: Packages', hidden: true })); put(root, /^Type/, 'FICTIONAL bag')
  fireEvent.click(within(root).getByRole('button', { name: 'Add a row: Papers and references', hidden: true })); const line = root.querySelector<HTMLElement>('[data-lines^=papers]')!
  expect(within(line).queryByLabelText(/Lot/)).toBeNull(); put(line, /^Type/, 'LAB_RESULT'); put(line, /Reference/, 'FICTIONAL-LAB'); put(line, /Lot/, 'FICTIONAL-L1'); put(line, /Sampled at/, '2026-12-01T10:30'); put(line, /Value on the paper/, '1.5'); put(line, /Unit/, '%')
  fireEvent.click(within(root).getByRole('button', { name: 'Add a row: Cargo units', hidden: true })); fireEvent.submit(root); expect(sent).toEqual([]); expect(within(root).getByLabelText(/Identifier/, { selector: 'input' }).getAttribute('aria-invalid')).toBe('true')
  fireEvent.click(within(root).getByRole('button', { name: 'Remove: Cargo units 1', hidden: true }))
  fireEvent.submit(root); await waitFor(() => expect(sent.length).toBe(1)); const body = sent[0].body as { expectedVersion: null; content: ReturnType<typeof content> & { form: string } }
  expect(sent[0].path).toBe(base + 'cargo-cases'); expect(body.expectedVersion).toBeNull()
  expect(body.content).toEqual({ code: 'FICTIONAL-B1', cargoName: 'FICTIONAL ore', form: 'SOLID_BULK', declaredBy: 'FICTIONAL shipper', declaredAt: null, logistics: { voyageId: null, reportedStowage: null, units: [] },
    details: details({ temperatures: [], packages: [{ type: 'FICTIONAL bag', count: null }], documents: [paper({ purpose: 'LAB_RESULT', reference: 'FICTIONAL-LAB', issuer: null, documentId: null, lot: 'FICTIONAL-L1', sampledAt: '2026-12-01T10:30:00.000Z', measure: '1.5', measureUnit: '%' })] }) })
})

it('keeps every recorded value and link when a draft is saved again', async () => {
  const hiddenVoyage = '77777777-7777-4777-8777-777777777777', stored = content({ logistics: { voyageId: hiddenVoyage, reportedStowage: 'FICTIONAL hold 1', units: [{ identifierKind: 'OTHER', identifier: 'FICTIONAL-U', seal: null, position: null }] },
    details: details({ documents: [paper({ purpose: 'SAMPLING', sampledAt: '2026-12-01T10:30:15+00:00', documentId: hiddenVoyage })] }) })
  serve(item({ state: 'DRAFT', content: stored })); show('imdg-control', record, 'edit'); const root = await form('Edit'); await ready(root); expect(screen.queryAllByRole('button', { name: /^Submit/, hidden: true })).toHaveLength(0); fireEvent.submit(root)
  await waitFor(() => expect(sent).toEqual([{ path: base + 'cargo-cases', body: { id: record, expectedVersion: 7, content: stored } }]))
})

it('records an observation and asks for a withdrawal with a cause', async () => {
  serve(item(), { observations: [] }); show('imdg-control'); await open(); const root = await form('Record an observation: Segregation'); await ready(root)
  put(root, /Outcome/, 'ATTENTION'); put(root, /Observed at/, '2026-12-04T07:00'); put(root, /Description/, 'FICTIONAL description'); fireEvent.submit(root)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ expectedVersion: 7, kind: 'SEGREGATION', outcome: 'ATTENTION', description: 'FICTIONAL description', supersedes: null }))
  expect(sent[0].path).toBe(`${base}cargo-cases/${record}/observations`); cleanup(); show('imdg-control', record, 'remove'); const draw = await form('Request withdrawal'); await ready(draw); put(draw, /Reason for withdrawal/, 'DUPLICATE'); put(draw, /^Reason(?! for)/, 'FICTIONAL duplicate'); fireEvent.submit(draw)
  await waitFor(() => expect(sent[1]).toEqual({ path: `${base}cargo-cases/${record}/state`, body: { expectedVersion: 7, action: 'REQUEST_RETRACTION', cause: 'DUPLICATE', reason: 'FICTIONAL duplicate' } }))
})

it('shows recorded emergency papers only, with the missing texts and no form', async () => {
  replies[base + 'dangerous-goods-response'] = response([item()]); const shown = show('dangerous-goods-response')
  expect(screen.getByTestId('cargo-emergency').textContent).toMatch(/it gives no advice, and people decide/); expect(await screen.findByText('The product holds no EmS texts')).toBeTruthy(); fireEvent.click(await screen.findByRole('button', { name: /FICTIONAL-C1/ }))
  expect([...shown.container.querySelectorAll('[data-state=missing-papers] [data-field]')].map(x => x.getAttribute('data-field'))).toEqual(['EMS', 'MFAG', 'RESPONSE_PLAN']); expect(shown.container.querySelector('form')).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: /FICTIONAL-D1/ })); expect(go).toHaveBeenCalledWith(`/app/document-compare/${ship}?document=${file}`); shown.unmount()
  replies[base + 'dangerous-goods-response'] = response([], { documents: [], documentAccess: false }); show('dangerous-goods-response'); expect(await screen.findByText(/A linked voyage or document may exist/)).toBeTruthy()
})

it('confirms a classification and accepts a check only with an answer to every question of the rule', async () => {
  serve(item(), { rights: rights(decider) }, { rule: rule(), rights: rights(decider) }); show('imdg-control'); await open(); expect(await screen.findByText(/Defined by the company: FICTIONAL cargo rules, version 2/)).toBeTruthy()
  const confirm = await form('Confirm the classification'); await ready(confirm); put(confirm, /^Reason/, 'FICTIONAL review reason'); fireEvent.submit(confirm); await waitFor(() => expect(within(confirm).getByLabelText(/Answer: FICTIONAL class question/)).toHaveAttribute('aria-invalid', 'true')); expect(within(confirm).getByRole('link', { name: /FICTIONAL class question: This field is required/, hidden: true })).toBeTruthy(); expect(sent).toEqual([])
  expect([...confirm.querySelectorAll('option')].map(o => o.value)).not.toContain('NOT_APPLICABLE'); expect(within(confirm).queryByText('FICTIONAL segregation question')).toBeNull(); put(confirm, /Answer: FICTIONAL class question/, 'YES'); fireEvent.submit(confirm)
  await waitFor(() => expect(sent).toEqual([{ path: `${base}cargo-cases/${record}/classification-review`, body: { expectedVersion: 7, result: 'VERIFIED', reason: 'FICTIONAL review reason', ruleId, answers: [{ key: 'CLASS', answer: 'YES', note: null }] } }]))
  const accept = await form('Accept the check as passed'); await ready(accept); put(accept, /^Reason/, 'FICTIONAL review reason'); put(accept, /Answer: FICTIONAL segregation question/, 'YES'); fireEvent.submit(accept)
  await waitFor(() => expect(sent[1]?.body).toMatchObject({ result: 'PASS', ruleId, answers: [{ key: 'SEG', answer: 'YES' }] })); expect(checkAnswers).toContain('UNKNOWN')
})
it('names the reason when the rule does not cover the cargo or the person', async () => {
  serve(item(), {}, { rule: rule() }); const first = show('imdg-control'); await open(); expect((await screen.findAllByText('The cargo rule set does not name you for this step.')).length).toBe(2); first.unmount()
  serve(item({ content: content({ form: 'UNKNOWN' }) }), { rights: rights(decider), observations: [observation({ outcome: 'FAIL' })] }, { rule: rule(), rights: rights(decider) }); show('imdg-control'); await open()
  expect((await screen.findAllByText('The cargo rule set does not cover this form of cargo')).length).toBe(1); expect(screen.queryByRole('form', { name: 'Accept the check as passed', hidden: true })).toBeNull()
})
it('shows a ready file with its end of validity and without a release', async () => {
  const answers = [{ key: 'CLASS', answer: 'YES', note: null }], verified = { versionNo: 1, result: 'VERIFIED', reason: 'FICTIONAL reason', actorId: actor, actorIsYou: false, savedAt: at, rule: rule(), answers }
  serve(item({ result: 'READY', reasons: [], validUntil: at, classification: 'VERIFIED', applicability: 'APPLICABLE', missingFields: [] }), { classificationReviews: [verified] }, { rule: rule() }); const shown = show('imdg-control'); await open()
  expect(shown.container.querySelector('[data-result=READY]')?.textContent).toBe('Ready'); expect(screen.getByText(/This releases no cargo operation/)).toBeTruthy(); expect(screen.getByText('Result valid until')).toBeTruthy()
  // A confirmation can still be followed by a rejection, never by a second confirmation while it is valid.
  expect([...(await form('Review the classification')).querySelectorAll('option')].map(o => o.value)).toEqual(['', 'REJECTED']); expect(screen.queryByRole('form', { name: 'Confirm the classification', hidden: true })).toBeNull()
})

it('says that a paper has no end date only when a person chose it, and never together with an end date', async () => {
  serve(item({ state: 'DRAFT', content: content({ details: details({ documents: [paper({ noExpiry: true }), paper({ purpose: 'MANIFEST', validUntil: '2027-01-01' })] }) }) })); show('imdg-control'); await open(); expect((await screen.findAllByText(/Has no end date/)).length).toBeGreaterThan(0); cleanup(); show('imdg-control', record, 'edit')
  const root = await form('Edit'); await ready(root); const lines = root.querySelectorAll<HTMLElement>('[data-lines^=papers]'); expect(within(lines[1]).queryByLabelText(/Has no end date/)).toBeNull(); put(lines[0], /Valid until|Validity/, '2027-02-01'); expect(within(lines[0]).queryByLabelText(/Has no end date/)).toBeNull()
  fireEvent.submit(root); await waitFor(() => expect((sent[0].body.content as ReturnType<typeof content>).details.documents).toMatchObject([{ validUntil: '2027-02-01', noExpiry: null }, { validUntil: '2027-01-01', noExpiry: null }]))
})
it('lets a reviewer take an acceptance back and keeps the earlier decision visible', async () => {
  const pass = { versionNo: 1, result: 'PASS', reason: 'FICTIONAL accepted', actorId: actor, actorIsYou: false, savedAt: at, rule: rule(), answers: [{ key: 'SEG', answer: 'YES', note: null }] }, fail = { ...pass, result: 'FAIL', reason: 'FICTIONAL was wrong', rule: null, answers: null }
  serve(item(), { observations: [observation({ review: pass })], rights: rights(decider) }, { rule: rule(), rights: rights(decider) }); const first = show('imdg-control'); await open(); const back = await form('Take back the acceptance'); await ready(back)
  expect([...back.querySelectorAll('option')].map(o => o.value)).toEqual(['', 'UNKNOWN', 'FAIL']); expect(screen.queryByRole('form', { name: 'Accept the check as passed', hidden: true })).toBeNull(); put(back, /Result/, 'FAIL'); put(back, /^Reason/, 'FICTIONAL was wrong'); fireEvent.submit(back)
  await waitFor(() => expect(sent).toEqual([{ path: `${base}cargo-cases/${record}/observations/${seen}/review`, body: { expectedVersion: 7, result: 'FAIL', reason: 'FICTIONAL was wrong', ruleId: null, answers: null } }])); first.unmount()
  serve(item(), { observations: [observation({ review: fail, earlierReviews: [pass] })], rights: rights(decider) }, { rule: rule(), rights: rights(decider) }); const next = show('imdg-control'); await open(); await screen.findByText('FICTIONAL was wrong')
  expect(next.container.querySelector('[data-earlier]')).toHaveTextContent('FICTIONAL accepted'); for (const name of ['Take back the acceptance', 'Review the observation']) expect(screen.queryByRole('form', { name, hidden: true })).toBeNull()
})

it.each([['a ready result with a reason', { result: 'READY', validUntil: at, classification: 'VERIFIED', applicability: 'APPLICABLE' }], ['a ready result without a rule', { result: 'READY', reasons: [], validUntil: at, classification: 'VERIFIED', applicability: 'APPLICABLE' }], ['no reason', { reasons: [] }], ['a resolved rule', { applicability: 'NOT_APPLICABLE' }]])('refuses an answer with %s', async (_, patch) => {
  serve(item(patch)); const shown = show('imdg-control'); await waitFor(() => expect(shown.container.querySelector('[role=alert]')).toBeTruthy()); expect(screen.queryByText(/FICTIONAL-C1/)).toBeNull()
})
it('refuses an answer for another ship and a passed review without a rule', async () => {
  replies[base + 'cargo-cases'] = { ...list([item()]), vesselId: actor }; const shown = show('imdg-control'); await waitFor(() => expect(shown.container.querySelector('[role=alert]')).toBeTruthy()); shown.unmount()
  serve(item(), { observations: [observation({ review: { versionNo: 1, result: 'PASS', reason: 'FICTIONAL reason', actorId: actor, actorIsYou: false, savedAt: at, rule: null, answers: null } })] }); const next = show('imdg-control')
  await waitFor(() => expect(next.container.querySelector('[role=alert]')).toBeTruthy()); expect(screen.queryByText(/FICTIONAL observation/)).toBeNull()
})

it('has a word for every code and lists each form on its own screen', async () => {
  const keys = [...['UNKNOWN', 'NOT_READY', 'READY', 'UNRESOLVED', 'APPLICABLE', 'VERIFIED', 'PASS', 'NOT_APPLICABLE', 'REJECTED', 'INCONCLUSIVE', 'FAIL', 'YES', 'NO', 'GROSS', 'NET', 'ISO6346', 'CELSIUS', 'KELVIN', ...forms, ...packingGroups, ...temperatureKinds, ...qualities, ...causes].map(x => 'val_' + x), ...purposes.map(x => 'd_' + x), ...controlKinds.map(x => 'k_' + x),
    ...controlKinds.flatMap(outcomes).map(x => 'o_' + x), ...['DRAFT', 'SUBMITTED', 'CLOSED', 'RETRACTION_REQUESTED', 'RETRACTED'].map(x => 'st_' + x),
    ...['SAVE', 'SUBMIT', 'CORRECT', 'CLOSE', 'REOPEN', 'REQUEST_RETRACTION', 'ACCEPT_RETRACTION', 'REJECT_RETRACTION', 'REVIEW_CLASSIFICATION', 'OBSERVE', 'REVIEW_OBSERVATION', 'CONFIRM', 'ACCEPT_PASS', 'ACCEPT_NA'].map(x => 'a_' + x),
    ...['CONTROL_FAILED', 'CLASSIFICATION_REJECTED', 'DECLARATION_NOT_SUBMITTED', 'RETRACTION_OPEN', 'DECLARATION_INCOMPLETE', 'CLASSIFICATION_NOT_CONFIRMED', 'CARGO_RULE_SET_MISSING', 'CLASSIFICATION_SOURCE_MISSING', 'MANIFEST_SERVICE_MISSING', 'SEGREGATION_SOURCE_MISSING',
      'CARGO_FORM_NOT_COVERED', 'CARGO_RULE_CHANGED', 'REQUIRED_PAPER_MISSING', 'REQUIRED_PAPER_DATE_UNKNOWN', 'REQUIRED_PAPER_NOT_CURRENT', 'CONTROL_NOT_ACCEPTED', 'RESULT_EXPIRED', 'VOYAGE_NOT_CONFIRMED', 'DECLARATION_CLOSED', 'EMS_CONTENT_MISSING', 'MFAG_CONTENT_MISSING', 'APPROVED_RESPONSE_PLAN_MISSING'].map(x => 'why_' + x),
    ...['code', 'cargoName', 'form', 'declaredBy', 'declaredAt', ...Object.keys(details()), 'voyageId', 'reportedStowage', 'units', 'kind', 'value', 'unit', 'quality', 'basis', 'type', 'count', 'identifierKind', 'identifier', 'seal', 'position', ...Object.keys(paper()), 'outcome', 'observedAt', 'description', 'result', 'reason', 'cause'].map(x => 'f_' + x)]
  expect(keys.filter(k => !cargoWord('en', k) || !cargoWord('tr', k))).toEqual([]); expect(bulkPurposes.every(p => purposes.includes(p))).toBe(true)
  expect(['cargo-applicability', 'imdg-control', 'bulk-cargo-readiness', 'dangerous-goods-response', 'fleet'].map(cargoSection)).toEqual(['cargo_cases', 'cargo_packaged', 'cargo_bulk', 'cargo_response', undefined])
  expect(rowStateText('en', { kind: 'CargoCase', state: 'RETRACTION_REQUESTED' } as CommandRow)).toBe('Withdrawal requested')
  // The grid of a form lists its own files and those of unknown form; a file that this reader may not edit gets no Edit.
  const row = (id: string, code: string, form: string, canEdit = true) => ({ id, vesselId: ship, vesselCode: 'FIC-1', vesselName: 'FICTIONAL ship', code, cargoName: 'FICTIONAL cargo', form, state: 'DRAFT', version: 1, result: 'UNKNOWN', missingCount: 2, canEdit, canRetract: canEdit, savedAt: at })
  replies['cargo-cases'] = { items: [row(record, 'FICTIONAL-C1', 'PACKAGED'), row(seen, 'FICTIONAL-B2', 'SOLID_BULK'), row(file, 'FICTIONAL-U3', 'UNKNOWN', false)], truncated: false, canWrite: true, fleet: [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship', canWrite: true, status: 'Active' }], coverage: [] }
  replies[`cargo-cases?vesselId=${ship}`] = { ...(replies['cargo-cases'] as object), items: [] }
  const empty = render(<ScreenGrid kind={null} screen="imdg-control" path="/app/imdg-control" vessel={ship} language="en" go={go}/>)
  expect(await screen.findByText(/This does not prove that there is nothing on board/)).toBeTruthy(); empty.unmount()
  render(<ScreenGrid kind={null} screen="bulk-cargo-readiness" path="/app/bulk-cargo-readiness" vessel={null} language="en" go={go}/>); expect(await screen.findByText(/FICTIONAL-B2/)).toBeTruthy(); expect(screen.getByText(/FICTIONAL-U3/)).toBeTruthy(); expect(screen.queryByText(/FICTIONAL-C1/)).toBeNull()
})
