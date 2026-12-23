import { render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { PlannerView, SurveyWorkspace, checklistHref, readSurveyLocation } from './SurveyWorkspace'
import { surveyCopy } from './PreSurveyChecklistPanel'
import { ApiError } from './api'
import { surveyApi, type Planner } from './survey-api'
import { checklistFixture, surveyCertificateId, surveyChecklistId, surveyVessel } from './survey-test-fixtures'
import * as api from './api'
import { changeAppLanguage } from '../i18n'
import userEvent from '@testing-library/user-event'
import { rowCommands } from './grid-test-helpers'
import { certificatesApi } from './certificates-api'

const row = (id: string, window: Planner['items'][number]['window'], fit: Planner['items'][number]['fit'], checklist: Planner['items'][number]['checklist'] = null): Planner['items'][number] => ({
  vesselId: surveyVessel, vesselCode: 'FICT-1', vesselName: 'Fictional One', vesselKind: 'Ship', certificateId: id, certificateRevision: 1, certificateVersion: 3, certificateType: 'SYNTHETIC-CERT',
  certificateNumber: null, issuer: 'Fictional issuer', declaredFlag: 'FICTIONAL', regulatoryBasis: null, expiryDate: '2027-06-01', window, fit, checklist, coordination: 'EXTERNAL_NOT_SIMULATED',
  href: `/app/certificate-command-center/${surveyVessel}?id=${id}` })
const planner = (): Planner => ({
  from: '2026-10-21', to: '2027-11-20', referenceDate: '2026-11-20', truncated: true, vesselsTruncated: false,
  items: [
    row(surveyCertificateId, { state: 'OPEN', start: '2026-11-01', end: '2027-02-01', daysToOpen: 0, daysToClose: 73, daysOverdue: null, qualifiers: ['DECLARED_WINDOW_NOT_SOURCE_POLICY'] },
      { state: 'CONDITIONAL', reasons: ['VOYAGE_UNKNOWN', 'AUTHORITY_COORDINATION_EXTERNAL'], basis: [] },
      { id: surveyChecklistId, revision: 3, readiness: 'PREPARED_PENDING_HUMAN_CONFIRMATION', criticalUnresolved: 0, requiredUnresolved: 0, plannedStart: '2026-12-01', plannedEnd: '2026-12-02', portCallReference: 'CURRENT', href: `/app/pre-survey-checklist/${surveyVessel}?id=${surveyChecklistId}` }),
    row('99999999-9999-4999-8999-999999999999', { state: 'UNKNOWN', start: null, end: null, daysToOpen: null, daysToClose: null, daysOverdue: null, qualifiers: ['WINDOW_NOT_DECLARED'] },
      { state: 'UNKNOWN', reasons: ['WINDOW_UNKNOWN', 'NO_PREPARATION_PLAN'], basis: [] }),
  ],
  counts: { windowUnknown: 1, windowUpcoming: 0, windowOpen: 1, windowOverdue: 0, fitConditional: 1, fitNotFit: 0, fitUnknown: 1, checklistBlocked: 0, checklistMissing: 1 },
  qualification: 'ADVISORY_PLANNING_NOT_AUTHORITY_SCHEDULE', fitStates: ['CONDITIONAL', 'NOT_FIT', 'UNKNOWN'], sourceVersion: 'synthetic',
})

describe('DEV-104/DEV-112 survey routes', () => {
  it('reads canonical planner and checklist locations and rejects malformed ones', () => {
    expect(readSurveyLocation('/app/survey-planner', '')).toMatchObject({ page: 'planner', invalid: false })
    expect(readSurveyLocation('/app/survey-planner', '?x=1').invalid).toBe(true)
    expect(readSurveyLocation('/app/survey-planner', '?view=list&q=cert')).toMatchObject({ asList: true, invalid: false })
    // PO UAT 23.12.2026: the planner opens on the grid; the calendar has its own address.
    expect(readSurveyLocation('/app/survey-planner', '')).toMatchObject({ asList: true, invalid: false })
    expect(readSurveyLocation('/app/survey-planner', '?view=calendar')).toEqual({ page: 'planner', vessel: null, id: null, certificateId: null, invalid: false })
    expect(readSurveyLocation('/app/survey-planner', '?view=board').invalid).toBe(true)
    expect(readSurveyLocation(`/app/pre-survey-checklist/${surveyVessel}`, '?id=new&mode=edit').invalid).toBe(true)
    expect(readSurveyLocation(`/app/pre-survey-checklist/${surveyVessel}`, `?id=${surveyChecklistId}`)).toMatchObject({ page: 'checklist', vessel: surveyVessel, id: surveyChecklistId, invalid: false })
    expect(readSurveyLocation('/app/pre-survey-checklist', `?id=${surveyChecklistId}`).invalid).toBe(true)
    expect(readSurveyLocation(`/app/pre-survey-checklist/${surveyVessel}`, '?id=not-a-guid').invalid).toBe(true)
    expect(checklistHref(surveyVessel, null, surveyCertificateId)).toBe(`/app/pre-survey-checklist/${surveyVessel}?certificateId=${surveyCertificateId}`)
  })
})

describe('DEV-112 planner view', () => {
  beforeEach(() => changeAppLanguage('en', false))
  afterEach(() => vi.restoreAllMocks())
  it('groups declared windows by month, keeps undeclared windows UNKNOWN and never shows FIT or a ready state', async () => {
    vi.spyOn(surveyApi, 'planner').mockResolvedValue(planner())
    render(<PlannerView online t={surveyCopy.en} onOpen={() => undefined}/>)
    const open = await screen.findByRole('region', { name: '2026-11' })
    expect(within(open).getByText('Window open')).toBeVisible()
    expect(within(open).getByText('Conditional')).toBeVisible()
    expect(within(open).getByText('Prepared, pending human confirmation')).toBeVisible()
    expect(within(open).getByText('Unknown: voyage')).toBeVisible()
    const unknown = screen.getByRole('region', { name: 'Window not declared' })
    expect(within(unknown).getByText('Window unknown')).toBeVisible()
    expect(within(unknown).getByRole('button', { name: 'Start checklist' })).toBeVisible()
    expect(screen.getByText(/Only part of the fleet is shown/)).toBeVisible()
    expect(screen.queryByText(/^Fit$/)).not.toBeInTheDocument()
  })
  it('offers the same rows as a list; an undeclared window stays unknown', async () => {
    vi.spyOn(surveyApi, 'planner').mockResolvedValue(planner()); const opened = vi.fn()
    const { container } = render(<PlannerView online asList t={surveyCopy.en} onOpen={opened}/>)
    const table = await screen.findByRole('table'); expect(within(table).getByText('Window unknown')).toBeVisible()
    expect(container.querySelectorAll('tr[data-row-key]')).toHaveLength(2)
    expect((await Promise.all([rowCommands(container, 'FICT-1')]))[0]).toEqual(['View', 'Open checklist'])
    expect(screen.getByText(/1 open · 0 upcoming/)).toBeVisible()
  })
  it('keeps Refresh, the view switch and the planning statement above the list and the period in the grid', async () => {
    history.replaceState(null, '', '/app/survey-planner?view=list')
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    vi.spyOn(api, 'session').mockResolvedValue({ authenticated: true, canRead: true, tenantId: surveyCertificateId, actorId: surveyChecklistId, csrfToken: 'csrf' } as api.Session)
    const read = vi.spyOn(surveyApi, 'planner').mockResolvedValue(planner())
    const { container } = render(<SurveyWorkspace/>); await screen.findByRole('table')
    expect(screen.getByRole('note')).toHaveTextContent(/coordination is external/)
    expect(screen.getByRole('button', { name: 'List' })).toHaveAttribute('aria-pressed', 'true')
    expect(container.querySelector('.data-table__toolbar form[aria-label="Calendar range"]')).not.toBeNull()
    await userEvent.click(screen.getByRole('button', { name: 'Refresh' })); await waitFor(() => expect(read).toHaveBeenCalledTimes(2))
    await userEvent.click(await screen.findByRole('button', { name: 'Calendar' })); expect(await screen.findByTestId('survey-lane')).toBeInTheDocument()
    history.replaceState(null, '', '/')
  })
  it('reports denial without rendering stale rows', async () => {
    vi.spyOn(surveyApi, 'planner').mockRejectedValue(new ApiError(403, 'permission_denied'))
    render(<PlannerView online t={surveyCopy.en} onOpen={() => undefined}/>)
    expect(await screen.findByRole('alert')).toHaveTextContent('You do not have access to this view.')
    expect(screen.queryByText('Fictional One')).not.toBeInTheDocument()
  })
})

// DESIGN-D5-20261206 (Takvim.dc.html): the declared windows on one axis; an undeclared window has no bar and is never green.
describe('DESIGN-D5 survey window lane', () => {
  afterEach(() => vi.restoreAllMocks())
  it('draws declared windows with their server state and lists an undeclared window as date unknown', async () => {
    vi.spyOn(surveyApi, 'planner').mockResolvedValue(planner())
    render(<PlannerView online t={surveyCopy.en} onOpen={() => undefined}/>)
    const lane = await screen.findByTestId('survey-lane')
    expect(lane.querySelector('.time-lane-bar[data-tone="info"]')).not.toBeNull()
    expect(lane.querySelector('.time-lane-chip[data-tone="unknown"]')).not.toBeNull()
    expect(lane.querySelector('[data-tone="success"]')).toBeNull()
  })
})

describe('all vessels (OP-04)', () => {
  beforeEach(() => changeAppLanguage('en', false))
  afterEach(() => { vi.restoreAllMocks(); history.replaceState(null, '', '/') })
  it('opens the checklists of every vessel in scope; a row opens that checklist on its vessel', async () => {
    history.replaceState(null, '', '/app/pre-survey-checklist')
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    vi.spyOn(api, 'session').mockResolvedValue({ authenticated: true, canRead: true, tenantId: surveyCertificateId, actorId: surveyChecklistId, csrfToken: 'csrf' } as api.Session)
    vi.spyOn(api, 'vessels').mockResolvedValue({ items: [], offset: 0, limit: 25, hasMore: false })
    vi.spyOn(surveyApi, 'listAll').mockResolvedValue({ items: [{ ...checklistFixture(), vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }], offset: 0, limit: 25, hasMore: false,
      vessels: [{ id: surveyVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
    render(<SurveyWorkspace/>)
    const grid = await screen.findByRole('table')
    await userEvent.setup().dblClick(within(grid).getByText('FICTIONAL-V1 · Synthetic Tug'))
    expect(location.pathname).toBe(`/app/pre-survey-checklist/${surveyVessel}`)
    expect(location.search).toBe(`?id=${checklistFixture().id}&list=all`)
  })
  it('shows the same grid for the chosen vessel; View opens without the form and Edit has its own address', async () => {
    history.replaceState(null, '', `/app/pre-survey-checklist/${surveyVessel}`)
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    vi.spyOn(api, 'session').mockResolvedValue({ authenticated: true, canRead: true, tenantId: surveyCertificateId, actorId: surveyChecklistId, csrfToken: 'csrf' } as api.Session)
    vi.spyOn(api, 'vessels').mockResolvedValue({ items: [], offset: 0, limit: 25, hasMore: false })
    const record = { ...checklistFixture(), vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }
    const list = vi.spyOn(surveyApi, 'listAll').mockResolvedValue({ items: [record, { ...record, id: surveyCertificateId, templateCode: 'LOCKED', canEdit: false }], offset: 0, limit: 25, hasMore: false,
      vessels: [{ id: surveyVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
    vi.spyOn(surveyApi, 'read').mockResolvedValue(checklistFixture())
    vi.spyOn(surveyApi, 'capabilities').mockResolvedValue({ vesselId: surveyVessel, canWrite: true, canVerify: false, ownerOptions: [], templates: [], canReadPortCalls: false } as unknown as Awaited<ReturnType<typeof surveyApi.capabilities>>)
    const { container } = render(<SurveyWorkspace/>); await screen.findByRole('table')
    expect(list).toHaveBeenCalledWith(0, expect.anything(), surveyVessel)
    expect(await rowCommands(container, 'LOCKED')).toEqual(['View'])
    expect(await rowCommands(container, record.templateCode)).toEqual(['View', 'Edit'])
    await userEvent.setup().dblClick(within(screen.getByRole('table')).getAllByRole('row')[record.canEdit ? 2 : 1])
    await waitFor(() => expect(location.search).toContain('id='))
    const save = surveyCopy.en.save
    await screen.findByText(surveyCopy.en.qualification); expect(screen.queryByRole('button', { name: save })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    expect(location.search).toContain('mode=edit'); expect(await screen.findByRole('button', { name: save })).toBeInTheDocument()
  })
})

describe('PO UAT 23.12.2026 form action standard', () => {
  beforeEach(() => changeAppLanguage('en', false))
  afterEach(() => { vi.restoreAllMocks(); history.replaceState(null, '', '/') })
  it('the new checklist form ends with "Cancel · Save", not "Create checklist"', async () => {
    history.replaceState(null, '', `/app/pre-survey-checklist/${surveyVessel}?id=new`)
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    vi.spyOn(api, 'session').mockResolvedValue({ authenticated: true, canRead: true, tenantId: surveyCertificateId, actorId: surveyChecklistId, csrfToken: 'csrf' } as api.Session)
    vi.spyOn(surveyApi, 'capabilities').mockResolvedValue({ vesselId: surveyVessel, canWrite: true, canVerify: false, ownerOptions: [], templates: [{ code: 'FICTIONAL-T', surveyType: 'ANNUAL' }], canReadPortCalls: false } as unknown as Awaited<ReturnType<typeof surveyApi.capabilities>>)
    vi.spyOn(certificatesApi, 'center').mockResolvedValue({ items: [] } as unknown as Awaited<ReturnType<typeof certificatesApi.center>>)
    render(<SurveyWorkspace/>)
    const save = await screen.findByRole('button', { name: 'Save' }), bar = save.closest('.record-form-actions') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
    expect(screen.queryByRole('button', { name: surveyCopy.en.startCreate })).toBeNull()
  })
})
