import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { CrewSuitabilityPanel } from './CrewSuitabilityPanel'
import { decodeSuitability, suitabilityFactors } from './crew-suitability-api'

const vessel = '11111111-1111-4111-8111-111111111111', assignment = '22222222-2222-4222-8222-222222222222'
const requirement = '33333333-3333-4333-8333-333333333333', record = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-13T08:00:00+00:00'
const response = (v: unknown, status = 200) => new Response(JSON.stringify(v), { status, headers: { 'Content-Type': 'application/json' } })
const view = (states: string[], result: string, extra: Record<string, unknown> = {}) => ({
  vesselId: vessel, assignmentId: assignment, positionId: null, vesselTypeCode: 'FICTIONAL-TUG', window: { from: '2026-12-13', to: '2026-12-20' },
  result, reasons: [], evaluatedAt: at, decisionRequired: true, authority: 'ELIGIBILITY_IS_NOT_THE_ASSIGNMENT_DECISION', qualifications: ['ADVISORY_ONLY', 'UNKNOWN_NEVER_POSITIVE'], enforcement: 'ENFORCED',
  factors: suitabilityFactors.map((code, i) => ({ code, state: states[i], asOf: at,
    reasons: states[i] === 'PASS' ? [] : code === 'REST_HOURS' ? ['WORK_REST_RULE_NOT_APPROVED'] : ['REQUIREMENT_NOT_CONFIGURED_FOR_POSITION'],
    sources: code === 'STCW_COMPETENCY' ? [{ requirementId: requirement, requirementType: 'CERTIFICATE', state: states[i], reason: 'CREDENTIAL_VERIFIED_BY_HUMAN_ASSERTION', recordId: record, recordKind: 'CREDENTIAL' }] : [] })),
  ...extra,
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('shows six factors, blocks with "Uygun değil" while any factor is unknown and never paints unknown green', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(view(['PASS', 'PASS', 'PASS', 'PASS', 'UNKNOWN', 'MISSING'], 'REVIEW_REQUIRED'))))
  render(<CrewSuitabilityPanel vessel={vessel} assignment={assignment} language="tr"/>)
  const result = await screen.findByTestId('crew-suitability-result')
  expect(result).toHaveTextContent('Uygun değil')
  expect(result).toHaveAttribute('data-tone', 'warning')
  expect(screen.getByText(/atama tamamlanamaz/)).toBeVisible()
  expect(screen.getByText(/atama kararının yerine geçmez/)).toBeVisible()
  const rows = screen.getAllByRole('row').slice(1)
  expect(rows).toHaveLength(6)
  const rest = rows.find(r => r.getAttribute('data-factor') === 'REST_HOURS')!
  expect(within(rest).getByText('Bilinmiyor')).toHaveAttribute('data-tone', 'unknown')
  expect(within(rest).getByRole('link')).toHaveAttribute('href', `/app/watchkeeping/${vessel}`)
  const position = rows.find(r => r.getAttribute('data-factor') === 'POSITION_COMPETENCE')!
  expect(within(position).getByText('Eksik')).toHaveAttribute('data-tone', 'warning')
  // A factor without a configured requirement links to the matrix where it is configured.
  expect(within(position).getByRole('link')).toHaveAttribute('href', `/app/training-position-matrix/${vessel}`)
  for (const row of [rest, position]) expect(row.querySelector('[data-tone="success"]')).toBeNull()
})

it('shows eligible with the decision note and the source record of a factor', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(view(Array(6).fill('PASS'), 'ELIGIBLE'))))
  render(<CrewSuitabilityPanel vessel={vessel} assignment={assignment} language="en"/>)
  const result = await screen.findByTestId('crew-suitability-result')
  expect(result).toHaveTextContent('Eligible'); expect(result).toHaveAttribute('data-tone', 'success')
  expect(screen.getByText(/does not replace the assignment decision/)).toBeVisible()
  expect(screen.queryByText(/cannot be completed/)).not.toBeInTheDocument()
  const stcw = screen.getAllByRole('row').find(r => r.getAttribute('data-factor') === 'STCW_COMPETENCY')!
  await userEvent.click(within(stcw).getByText('1 requirements'))
  expect(within(stcw).getByText('44444444')).toBeVisible()
  expect(within(stcw).getByRole('link')).toHaveAttribute('href', `/app/crew-certificates/${vessel}`)
})

it('withdraws the answer on denial and refuses a forged eligible result', async () => {
  const fetcher = vi.fn().mockResolvedValue(response(view(Array(6).fill('PASS'), 'ELIGIBLE'))); vi.stubGlobal('fetch', fetcher)
  render(<CrewSuitabilityPanel vessel={vessel} assignment={assignment} language="en"/>)
  expect(await screen.findByTestId('crew-suitability-result')).toHaveTextContent('Eligible')
  fetcher.mockResolvedValue(response({}, 403)); await userEvent.click(screen.getByRole('button', { name: 'Refresh eligibility' }))
  expect(await screen.findByText('Assignment eligibility is not available with your access.')).toBeVisible()
  expect(screen.queryByTestId('crew-suitability-result')).not.toBeInTheDocument()
  expect(() => decodeSuitability(view(['PASS', 'PASS', 'PASS', 'PASS', 'UNKNOWN', 'PASS'], 'ELIGIBLE'), vessel, assignment)).toThrow()
  expect(() => decodeSuitability(view(['PASS', 'FAIL', 'PASS', 'PASS', 'UNKNOWN', 'PASS'], 'REVIEW_REQUIRED'), vessel, assignment)).toThrow()
  expect(() => decodeSuitability(view(Array(6).fill('PASS'), 'ELIGIBLE', { assignmentId: vessel }), vessel, assignment)).toThrow()
  expect(() => decodeSuitability(view(Array(6).fill('PASS'), 'ELIGIBLE', { factors: [] }), vessel, assignment)).toThrow()
  expect(decodeSuitability(view(['FAIL', 'UNKNOWN', 'PASS', 'PASS', 'PASS', 'PASS'], 'NOT_ELIGIBLE'), vessel, assignment).result).toBe('NOT_ELIGIBLE')
})

it('ADVISORY gate: warns that the assignment is not blocked, never claims it cannot be completed and never shows eligible', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(view(['PASS', 'PASS', 'PASS', 'PASS', 'UNKNOWN', 'PASS'], 'REVIEW_REQUIRED', { enforcement: 'ADVISORY' }))))
  render(<CrewSuitabilityPanel vessel={vessel} assignment={assignment} language="tr"/>)
  const result = await screen.findByTestId('crew-suitability-result')
  expect(result).toHaveTextContent('Uygun değil'); expect(result).not.toHaveAttribute('data-tone', 'success')
  expect(screen.getByTestId('crew-suitability-advisory')).toHaveTextContent(/yalnız uyarı modunda; atama engellenmez/)
  expect(screen.queryByText(/atama tamamlanamaz/)).not.toBeInTheDocument()
})

it('404 is denied and a contract the decoder refuses is an error, never a result', async () => {
  const fetcher = vi.fn().mockResolvedValue(response({ code: 'resource_not_found' }, 404)); vi.stubGlobal('fetch', fetcher)
  render(<CrewSuitabilityPanel vessel={vessel} assignment={assignment} language="en"/>)
  expect(await screen.findByText('Assignment eligibility is not available with your access.')).toBeVisible()
  fetcher.mockResolvedValue(response(view(Array(6).fill('PASS'), 'ELIGIBLE', { authority: 'ASSIGNMENT_APPROVED' })))
  await userEvent.click(screen.getByRole('button', { name: 'Refresh eligibility' }))
  expect(await screen.findByText('Assignment eligibility could not be read. Try again.')).toBeVisible()
  expect(screen.queryByTestId('crew-suitability-result')).not.toBeInTheDocument()
})

it('decoder checks the authority constant, qualifications, enforcement and a bounded vessel type code', () => {
  const ok = view(Array(6).fill('PASS'), 'ELIGIBLE')
  expect(decodeSuitability(ok, vessel, assignment).enforcement).toBe('ENFORCED')
  for (const extra of [{ authority: 'ANYTHING' }, { qualifications: ['ADVISORY_ONLY', 'not a code'] }, { qualifications: ['ADVISORY_ONLY'] },
    { qualifications: 'ADVISORY_ONLY' }, { enforcement: 'OFF' }, { enforcement: undefined }, { vesselTypeCode: 'X'.repeat(41) }, { vesselTypeCode: ' ' }, { vesselTypeCode: 7 }])
    expect(() => decodeSuitability(view(Array(6).fill('PASS'), 'ELIGIBLE', extra), vessel, assignment)).toThrow()
  expect(decodeSuitability(view(Array(6).fill('PASS'), 'ELIGIBLE', { vesselTypeCode: 'X'.repeat(40) }), vessel, assignment).vesselTypeCode).toHaveLength(40)
  expect(decodeSuitability(view(Array(6).fill('PASS'), 'ELIGIBLE', { vesselTypeCode: null }), vessel, assignment).vesselTypeCode).toBeNull()
})
