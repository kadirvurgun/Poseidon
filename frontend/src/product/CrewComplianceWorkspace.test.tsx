import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { CrewCompetencePanel, CrewComplianceWorkspace } from './CrewComplianceWorkspace'
import { credentialTone, decodeEligibility, decodeRegister, decodeSafeManning, eligibilityTone } from './crew-compliance-api'

// S7 WP-A DEV-048/049/050 UI and decoder contract. Unknown/unverified never green or positive.
const vessel = '11111111-1111-4111-8111-111111111111', assignment = '22222222-2222-4222-8222-222222222222'
const credential = '33333333-3333-4333-8333-333333333333', position = '44444444-4444-4444-8444-444444444444'
const response = (v: unknown, status = 200) => new Response(JSON.stringify(v), { status, headers: { 'Content-Type': 'application/json' } })
const reason = { code: 'WORK_REST_SOURCE_UNAVAILABLE', dimension: 'WORK_REST', severity: 'REVIEW_REQUIRED', requirementId: null, sourceId: null }
const member = (state = 'REVIEW_REQUIRED', reasons = [reason]) => ({ assignmentId: assignment, positionId: position, state, reasons, gaps: [], qualifications: ['ADVISORY_ONLY'], authority: 'ADVISORY_ONLY_NOT_A_DECISION' })
const manning = (overrides: Record<string, unknown> = {}) => ({
  evaluation: { vesselId: vessel, state: 'REVIEW_REQUIRED', reasons: [{ code: 'MSMD_SOURCE_QUALIFIED_MSMD_REQUIRED', dimension: 'MSMD', severity: 'REVIEW_REQUIRED' }], msmdState: 'SOURCE_QUALIFIED_MSMD_REQUIRED',
    msmdId: null, msmdRevision: null, roles: [], members: [member()], window: { from: '2026-12-01', to: '2026-12-01' }, evaluatedAt: '2026-12-01T00:00:00Z',
    hash: 'a'.repeat(64), qualifications: ['ADVISORY_ONLY'], authority: 'ADVISORY_ONLY_NOT_A_DECISION', ...overrides },
  authorities: [], canDecide: false, sequence: 0, latestDecision: null, decisions: ['MANNING_ACCEPTED', 'MANNING_NOT_ACCEPTED'],
})
const person = { displayName: 'FICTIONAL Person', nameState: 'Visible', positionCode: 'DEMO.MASTER', rank: null, issueDate: '2025-01-01', vesselTypeScope: null, syncState: 'Unknown', assertionDuty: null, assertionAt: null }
const extra = { requirements: [{ id: credential, positionId: position, requirementType: 'COMPETENCE', reference: 'DEMO.PUMP' }], evidenceOptions: [] }
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('crew compliance decoders', () => {
  it('refuses an ELIGIBLE result that still carries a blocking reason', () => {
    expect(() => decodeEligibility(member('ELIGIBLE'))).toThrow()
    expect(decodeEligibility(member('ELIGIBLE', [])).state).toBe('ELIGIBLE')
    expect(() => decodeEligibility({ ...member(), state: 'GO' })).toThrow()
    expect(() => decodeEligibility({ ...member(), authority: 'DECISION' })).toThrow()
  })
  it('refuses a vessel ELIGIBLE without a current MSMD and a malformed hash', () => {
    expect(() => decodeSafeManning(manning({ state: 'ELIGIBLE', reasons: [] }))).toThrow()
    expect(() => decodeSafeManning(manning({ hash: 'x' }))).toThrow()
    expect(decodeSafeManning(manning()).evaluation.state).toBe('REVIEW_REQUIRED')
    // The safe manning table names the assignment; a person record number is refused (identity policy).
    expect(() => decodeSafeManning({ ...manning(), members: [{ assignmentId: assignment, ...person, presence: 'Unknown', personId: assignment }] })).toThrow()
    expect(decodeSafeManning({ ...manning(), members: [{ assignmentId: assignment, ...person, presence: 'Unknown' }] }).members).toHaveLength(1)
  })
  it('refuses VERIFIED_CURRENT without a current human Verified assertion', () => {
    const row = { credentialId: credential, assignmentId: assignment, positionId: null, certificateTypeReference: 'FICTIONAL-COC', expiryDate: '2030-01-01',
      endorsementRequired: false, endorsementExpiry: null, revision: 1, assertionState: null, assertionCurrent: false, status: 'VERIFIED_CURRENT', ...person }
    expect(() => decodeRegister({ vesselId: vessel, referenceDate: '2026-12-01', items: [row], truncated: false, qualifications: [] })).toThrow()
    expect(decodeRegister({ vesselId: vessel, referenceDate: '2026-12-01', items: [{ ...row, status: 'UNVERIFIED' }], truncated: false, qualifications: [] }).items).toHaveLength(1)
    // A name that the server marks as hidden must not be there at all.
    expect(() => decodeRegister({ vesselId: vessel, referenceDate: '2026-12-01', items: [{ ...row, status: 'UNVERIFIED', nameState: 'Restricted' }], truncated: false, qualifications: [] })).toThrow()
  })
  it('never maps any state to a success (green) tone', () => {
    for (const s of ['ELIGIBLE', 'ATTENTION', 'NOT_ELIGIBLE', 'REVIEW_REQUIRED']) expect(['info', 'warning', 'danger']).toContain(eligibilityTone(s))
    expect(credentialTone('UNVERIFIED')).toBe('warning')
    expect(credentialTone('EXPIRED')).toBe('danger')
  })
})

describe('crew compliance screens', () => {
  it('shows Safe Manning as advisory review-required and offers no decision without an appointment', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session')
      ? { authenticated: true, actorId: assignment, tenantId: vessel, csrfToken: 'csrf' } : manning()))))
    render(<CrewComplianceWorkspace view="safe-manning" vessel={vessel}/>)
    expect((await screen.findAllByText('Review required')).length).toBeGreaterThan(0)
    expect(screen.getByText(/never a GO or release/)).toBeVisible()
    expect(screen.getByText('You have no current appointment for this action on this vessel.')).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Record Safe Manning decision' })).not.toBeInTheDocument()
  })
  it('shows an unverified credential as unverified in the register', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session')
      ? { authenticated: true, actorId: assignment, tenantId: vessel, csrfToken: 'csrf' }
      : { vesselId: vessel, referenceDate: '2026-12-01', truncated: false, qualifications: [], items: [{ credentialId: credential, assignmentId: assignment, positionId: null,
        certificateTypeReference: 'FICTIONAL-COC', expiryDate: '2030-01-01', endorsementRequired: false, endorsementExpiry: null, revision: 1, assertionState: null, assertionCurrent: false, status: 'UNVERIFIED', ...person }] }))))
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText('Unverified')).toBeVisible()
    expect(screen.getByText('FICTIONAL-COC')).toBeVisible()
    expect(screen.getByRole('link', { name: 'FICTIONAL Person' })).toHaveAttribute('href', `/app/crew-roster/${vessel}/crew-profile/${assignment}`)
    expect(screen.getByText('Not verified')).toBeVisible()
  })
  it('lists competence gaps with the training-is-not-competence reason', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(response({ vesselId: vessel, assignmentId: assignment, positionId: position, window: { from: '2026-12-01', to: '2026-12-01' }, records: [],
      evaluation: { ...member('NOT_ELIGIBLE', [{ code: 'TRAINING_COMPLETION_IS_NOT_COMPETENCE', dimension: 'COMPETENCE', severity: 'NOT_ELIGIBLE', requirementId: null, sourceId: null }]),
        gaps: [{ requirementId: credential, type: 'COMPETENCE', mandatory: true, state: 'GAP', reason: 'TRAINING_COMPLETION_IS_NOT_COMPETENCE', satisfiedBy: null }] },
      authorities: [], canWrite: false, canSignOff: false, kinds: [], qualifications: [], ...extra }))))
    render(<CrewCompetencePanel vessel={vessel} assignment={assignment} language="en"/>)
    expect((await screen.findAllByText('Not eligible')).length).toBeGreaterThan(0)
    // QA-017: the code is read as words; the technical code stays on the label.
    expect(screen.getAllByText('Training completion is not competence').every(e => e.getAttribute('data-code') === 'TRAINING_COMPLETION_IS_NOT_COMPETENCE')).toBe(true)
    expect(screen.getByText('DEMO.PUMP')).toBeVisible()
  })
  it('shows a denied state instead of data on 403', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(response({ code: 'permission_denied' }, 403))))
    render(<CrewCompetencePanel vessel={vessel} assignment={assignment} language="en"/>)
    expect(await screen.findByText('Not available for your current access.')).toBeVisible()
  })
})

// DEV-050 acceptance rule (SOLAS V/14, IMO A.1047(27), STCW Art. VIII) in the decision form.
describe('safe manning decision form', () => {
  const session = { authenticated: true, actorId: assignment, tenantId: vessel, csrfToken: 'csrf' }
  const decide = (overrides: Record<string, unknown>) => ({ ...manning(), canDecide: true, authorities: [{ id: credential, roleId: position, duty: 'Master' }],
    decisions: ['MANNING_ACCEPTED', 'MANNING_NOT_ACCEPTED', 'MANNING_HOLD'], posts: ['MASTER', 'CHIEF_ENGINEER', 'OFFICER', 'ENGINEER_OFFICER', 'RATING', 'OTHER'], ...overrides })
  it('asks for one onboard acknowledgement per review reason before accepting REVIEW_REQUIRED', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session') ? session
      : decide({ reviewReasonCodes: ['MSMD_SOURCE_QUALIFIED_MSMD_REQUIRED', 'WORK_REST_SOURCE_UNAVAILABLE'], dispensationMembers: [], evidenceOptions: [] })))))
    render(<CrewComplianceWorkspace view="safe-manning" vessel={vessel}/>)
    const select = await screen.findByLabelText('Record Safe Manning decision (required)')
    await userEvent.selectOptions(select, 'MANNING_ACCEPTED')
    expect(screen.getByRole('group', { name: 'Per-reason acknowledgement' })).toBeVisible()
    expect(screen.getByLabelText('Per-reason acknowledgement: WORK_REST_SOURCE_UNAVAILABLE')).toBeRequired()
    expect(screen.getByLabelText('Per-reason acknowledgement: MSMD_SOURCE_QUALIFIED_MSMD_REQUIRED')).toBeRequired()
    // DESIGN-07: an accepting press with open acknowledgements names them (and the other open fields) and sends nothing.
    expect(screen.getByRole('group', { name: 'Record Safe Manning decision: Actions' })).toHaveClass('record-form-actions--sticky')
    await userEvent.click(screen.getByRole('button', { name: 'Record Safe Manning decision' }))
    expect(within(screen.getByRole('group', { name: 'Fix 4 fields' })).getAllByRole('link').map(a => a.textContent?.split(': ').slice(0, -1).join(': '))).toEqual(['Appointment', 'Rationale',
      'Per-reason acknowledgement: MSMD_SOURCE_QUALIFIED_MSMD_REQUIRED', 'Per-reason acknowledgement: WORK_REST_SOURCE_UNAVAILABLE'])
    expect(vi.mocked(fetch).mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(false)
    await userEvent.selectOptions(select, 'MANNING_HOLD')
    expect(screen.queryByRole('group', { name: 'Per-reason acknowledgement' })).not.toBeInTheDocument()
  })
  it('keeps typed decision entries unsaved across Evaluate, so leaving the page still asks (QA PR #80 L4)', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session') ? session
      : decide({ reviewReasonCodes: [], dispensationMembers: [], evidenceOptions: [] })))))
    render(<CrewComplianceWorkspace view="safe-manning" vessel={vessel}/>)
    await userEvent.selectOptions(await screen.findByLabelText('Record Safe Manning decision (required)'), 'MANNING_HOLD')
    const before = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(before); expect(before.defaultPrevented).toBe(true)
    fireEvent.change(screen.getByLabelText('To'), { target: { value: '2099-01-31' } }); await userEvent.click(screen.getByRole('button', { name: 'Evaluate' }))
    // A new window: the evaluation reloads and the form remounts with the same entries; they are still unsaved.
    await waitFor(() => expect(screen.getByLabelText('Record Safe Manning decision (required)')).toHaveValue('MANNING_HOLD'))
    const after = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(after); expect(after.defaultPrevented).toBe(true)
    expect(vi.mocked(fetch).mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(false)
  })
  it('asks for an Administration dispensation per not-eligible member and states the force-majeure rule', async () => {
    const notEligible = { ...manning().evaluation, state: 'NOT_ELIGIBLE', reasons: [], members: [{ ...member('NOT_ELIGIBLE', [{ code: 'CREDENTIAL_EXPIRED', dimension: 'CREDENTIAL', severity: 'NOT_ELIGIBLE', requirementId: null, sourceId: null }]) }] }
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session') ? session
      : decide({ evaluation: notEligible, reviewReasonCodes: [], dispensationMembers: [{ assignmentId: assignment, positionId: position }], evidenceOptions: [] })))))
    render(<CrewComplianceWorkspace view="safe-manning" vessel={vessel}/>)
    await userEvent.selectOptions(await screen.findByLabelText('Record Safe Manning decision (required)'), 'MANNING_ACCEPTED')
    expect(screen.getByRole('group', { name: 'Flag Administration dispensation' })).toBeVisible()
    expect(screen.getByText('No readable evidence or controlled document is available to link.')).toBeVisible()
    expect(screen.getByLabelText('Force majeure declared (required for master or chief engineer)')).not.toBeChecked()
    expect(screen.getByText(/only in force majeure and for the shortest period/)).toBeVisible()
  })
})

describe('competence records and the training matrix', () => {
  const session = { authenticated: true, actorId: assignment, tenantId: vessel, csrfToken: 'csrf' }
  const sent: { url: string; body: Record<string, unknown> }[] = []
  let refuse = false
  const serve = (routes: Record<string, unknown>) => vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { sent.push({ url, body: JSON.parse(String(init.body)) as Record<string, unknown> })
      return Promise.resolve(refuse ? response({ code: 'linked_resource_unavailable', errors: { evidence: ['linked_resource_unavailable'] } }, 422) : response({ id: credential, revision: 2, version: 8, replayed: false })) }
    const key = Object.keys(routes).find(k => url.includes(k))
    return Promise.resolve(url.includes('auth/session') ? response(session) : key ? response(routes[key]) : response({ code: 'resource_not_found' }, 404))
  }))
  beforeEach(() => { sent.length = 0; refuse = false })

  it('edits a saved record with level, method, evidence and development action, and names a refused link', async () => {
    const evidence = { kind: 'EVIDENCE', id: position, revision: 3 }
    const record = { id: credential, requirementId: credential, kind: 'COMPETENCE_ASSESSMENT', completedOn: '2026-11-01', validUntil: null, reference: null, provenance: 'UserDeclaredUnverified', revision: 1, version: 7,
      savedAt: '2026-11-02T08:00:00Z', actorIsRecorder: true, signOff: null, currentLevel: 'DEMO 1', assessmentMethod: null, objectiveEvidence: null, developmentAction: null, notes: null, evidence: null, evidenceLabel: null, assessorName: null }
    serve({ '/competence?': { vesselId: vessel, assignmentId: assignment, positionId: position, window: { from: '2026-12-01', to: '2026-12-01' }, records: [record], evaluation: member(), authorities: [], canWrite: true, canSignOff: true, kinds: [], qualifications: [],
      ...extra, evidenceOptions: [{ ...evidence, label: 'FICTIONAL drill photo · DRAFT r3' }] } })
    const user = userEvent.setup()
    render(<CrewCompetencePanel vessel={vessel} assignment={assignment} language="en"/>)
    await user.click(await screen.findByRole('button', { name: 'Edit' }))
    // The person who recorded never gets the sign-off button.
    expect(screen.queryByRole('button', { name: 'Sign off' })).toBeNull()
    await user.clear(screen.getByLabelText('Present level')); await user.type(screen.getByLabelText('Present level'), 'DEMO 2')
    await user.selectOptions(screen.getByLabelText('Assessment method'), 'ORAL')
    await user.selectOptions(screen.getByLabelText('Linked evidence document'), 'FICTIONAL drill photo · DRAFT r3')
    await user.type(screen.getByLabelText('Development action'), 'DEMO course')
    refuse = true
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect((await screen.findByText('Check these fields')).parentElement!.textContent).toContain('Linked evidence document')
    expect(sent[0].body).toEqual({ id: credential, expectedVersion: 7, requirementId: credential, kind: 'COMPETENCE_ASSESSMENT', completedOn: '2026-11-01', validUntil: null, reference: null, currentLevel: 'DEMO 2', assessmentMethod: 'ORAL', developmentAction: 'DEMO course', evidence })
  })
  it('saves a matrix row with its links chosen by name and leaves empty fields out', async () => {
    const row = (patch: Record<string, unknown>) => ({ id: credential, positionId: position, positionCode: 'DEMO.MASTER', requirementType: 'COMPETENCE', reference: 'DEMO.PUMP', mandatory: true, validityMonths: null, vesselTypeScope: null, cargoScope: null,
      competenceLinkId: null, familiarizationLinkId: null, status: 'ACTIVE', provenance: 'x', revision: 1, version: 5, savedAt: '2026-11-02T08:00:00Z', requiredLevel: null, renewalRule: null, regulatoryReference: null, companyStandardReference: null, owner: null,
      effectiveFrom: null, effectiveTo: null, notes: null, ...patch })
    serve({ '/competence-matrix': { vesselId: vessel, items: [row({ effectiveTo: '2020-01-31' }), row({ id: assignment, requirementType: 'TRAINING', reference: 'DEMO.COURSE', version: 6 })], canWrite: true, requirementTypes: [], qualifications: [] }, '/positions': [{ id: position, code: 'DEMO.MASTER', rank: null, capacity: null, department: null, provenance: 'x' }] })
    const user = userEvent.setup()
    render(<CrewComplianceWorkspace view="matrix" vessel={vessel}/>)
    // A requirement that ended is shown to its owner, not dropped silently.
    expect(await screen.findByText(/No longer in force since 31 Jan 2020/)).toBeVisible()
    await user.click((await screen.findAllByRole('button', { name: 'Edit' }))[1])
    await user.type(screen.getByLabelText('Required level'), 'DEMO 3')
    await user.type(screen.getByLabelText('Owner'), 'DEMO training office')
    await user.selectOptions(screen.getByLabelText('Linked competence requirement'), 'DEMO.PUMP')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await vi.waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toEqual({ id: assignment, expectedVersion: 6, positionId: position, requirementType: 'TRAINING', reference: 'DEMO.COURSE', mandatory: true, status: 'ACTIVE', validityMonths: null, vesselTypeScope: null, cargoScope: null,
      competenceLinkId: credential, familiarizationLinkId: null, requiredLevel: 'DEMO 3', owner: 'DEMO training office' })
  })
  it('MD-03: a training requirement takes its type from the active catalog; a deactivated type stays named on its row only', async () => {
    const row = (patch: Record<string, unknown>) => ({ id: credential, positionId: position, positionCode: 'DEMO.MASTER', requirementType: 'TRAINING', reference: 'FIC-OLD', mandatory: true, validityMonths: null, vesselTypeScope: null, cargoScope: null,
      competenceLinkId: null, familiarizationLinkId: null, status: 'ACTIVE', provenance: 'x', revision: 1, version: 5, savedAt: '2026-11-02T08:00:00Z', requiredLevel: null, renewalRule: null, regulatoryReference: null, companyStandardReference: null, owner: null,
      effectiveFrom: null, effectiveTo: null, notes: null, trainingType: { id: position, code: 'FIC-OLD', name: 'FICTIONAL old course', status: 'Inactive' }, trainingTypeState: 'Linked', ...patch })
    const type = (id: string, code: string, status: string) => ({ id, code, name: `FICTIONAL ${code} course`, category: 'Company', validityMonths: null, notes: null, status,
      statusChangedAt: status === 'Inactive' ? '2026-11-01T00:00:00Z' : null, statusReason: status === 'Inactive' ? 'FICTIONAL retired' : null, revision: 1, version: 2, canManage: false, canDelete: false })
    serve({ '/competence-matrix': { vesselId: vessel, items: [row({}), row({ id: assignment, reference: 'FIC-TYPED', trainingType: null, trainingTypeState: 'ReviewRequired', version: 6 })], canWrite: true, requirementTypes: [], qualifications: [] },
      '/positions': [{ id: position, code: 'DEMO.MASTER', rank: null, capacity: null, department: null, provenance: 'x' }],
      '/training-types': { items: [type(vessel, 'FIC-BST', 'Active'), type(position, 'FIC-OLD', 'Inactive')], offset: 0, limit: 100, total: 2 } })
    const user = userEvent.setup()
    render(<CrewComplianceWorkspace view="matrix" vessel={vessel}/>)
    expect(await screen.findByText('FIC-OLD · FICTIONAL old course (Inactive)')).toBeVisible()
    expect(screen.getByText(/Review required/)).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Add requirement' }))
    await user.selectOptions(screen.getByLabelText('Requirement type'), 'TRAINING')
    expect(screen.queryByLabelText('Reference')).toBeNull()
    const select = screen.getByLabelText('Training type')
    await vi.waitFor(() => expect(select).toBeEnabled())
    // A new choice offers only Active types; the save waits for one.
    expect(within(select).getAllByRole('option').map(o => o.textContent)).toEqual(['Choose a training type', 'FIC-BST · FICTIONAL FIC-BST course'])
    await user.click(screen.getByRole('button', { name: 'Save' })); expect(sent).toHaveLength(0)
    expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
    await user.selectOptions(select, vessel)
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await vi.waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toMatchObject({ requirementType: 'TRAINING', reference: 'FIC-BST', trainingTypeId: vessel })
  })
  it('names positions and people of the safe manning table and shows the document facts', async () => {
    serve({ '/safe-manning/evaluate': { ...manning({ roles: [{ positionId: position, required: 1, qualified: 0, unknown: 1, state: 'REVIEW_REQUIRED' }] }), members: [{ assignmentId: assignment, ...person, presence: 'Unknown' }], positions: [{ id: position, code: 'DEMO.MASTER', rank: 'DEMO rank' }],
      msmd: { id: credential, revision: 2, documentReference: 'DEMO MSMD 1', issuerReference: 'DEMO issuer', watchPattern: null, validFrom: null, validUntil: null } } })
    render(<CrewComplianceWorkspace view="safe-manning" vessel={vessel}/>)
    expect(await screen.findByText('DEMO MSMD 1')).toBeVisible()
    expect(screen.getByText('Watch pattern').nextElementSibling).toHaveTextContent('Not recorded')
    expect(screen.getAllByText('DEMO.MASTER · DEMO rank').length).toBeGreaterThan(1)
    expect(screen.getByRole('link', { name: 'FICTIONAL Person · DEMO.MASTER' })).toBeVisible()
  })
})
