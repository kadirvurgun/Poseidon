import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ControlBarrierFields, ControlMatrix, ResidualPreview, previewRating, pruneEvidence, residualBasis } from './RiskControlMatrix'
import { emptyAssessment, emptyControl, emptyHazard, type RiskControl, type RiskMethod } from './risk-api'
import { riskCopy } from './RiskWorkspaceParts'

// UAT-RISK-02 / UAT-RISK-03 (50.01 Rev3 paragraphs 38, 101-102, 431). Synthetic FICTIONAL data only.
const t = riskCopy.en, vessel = '00000000-0000-4000-8000-00000000a105', evidenceId = '00000000-0000-4000-8000-00000000e111'
const evidence = [{ id: evidenceId, token: `evidence:${evidenceId}@1` }]
const method = { id: '00000000-0000-4000-8000-00000000c111', content: { likelihoods: [{ code: 'L1', label: 'Rare' }], severities: [{ code: 'S2', label: 'Major' }], cells: [{ likelihood: 'L1', severity: 'S2', result: 'R-B', rank: 1 }] } } as unknown as RiskMethod
const control = (patch: Partial<RiskControl> = {}): RiskControl => ({ ...emptyControl(), description: 'FICTIONAL harness', ...patch })
const hazard = (controls: RiskControl[]) => ({ ...emptyHazard(), description: 'FICTIONAL fall', controls, residual: { likelihood: 'L1', severity: 'S2', reason: null } })

beforeEach(() => { vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ code: 'permission_denied' }), { status: 403 }))) })
afterEach(() => { vi.unstubAllGlobals() })

describe('UAT-RISK-02/03 control matrix', () => {
  it('rates only from the published method and never treats a blank effectiveness as effective', () => {
    expect(previewRating(undefined, { likelihood: 'L1', severity: 'S2', reason: null }).state).toBe('METHOD_UNCONFIGURED')
    expect(previewRating(method, { likelihood: 'L9', severity: 'S2', reason: null }).state).toBe('NOT_ASSESSED')
    const rated = previewRating(method, { likelihood: 'L1', severity: 'S2', reason: null })
    expect(rated).toEqual({ state: 'ASSESSED', result: 'R-B', rank: 1 })
    expect(residualBasis(rated, [])).toBe('NO_CONTROLS')
    expect(residualBasis(rated, [control()])).toBe('CONTROL_EFFECTIVENESS_UNKNOWN')
    expect(residualBasis(rated, [control({ effectiveness: 'PASS' }), control({ effectiveness: 'FAIL' })])).toBe('CONTROL_NOT_EFFECTIVE')
    expect(residualBasis(rated, [control({ effectiveness: 'PASS' })])).toBe('CONTROL_EVIDENCE_MISSING')
    expect(residualBasis(rated, [control({ effectiveness: 'PASS', evidenceRefs: [evidenceId] })])).toBe('CONTROLS_EVIDENCED')
    expect(residualBasis({ state: 'METHOD_UNCONFIGURED', result: null, rank: null }, [control({ effectiveness: 'PASS', evidenceRefs: [evidenceId] })])).toBe('METHOD_UNCONFIGURED')
  })

  it('drops evidence that is no longer linked to the assessment', () => {
    const content = { ...emptyAssessment(), hazards: [hazard([control({ evidenceRefs: [evidenceId, '00000000-0000-4000-8000-00000000e999'] })])] }
    expect(pruneEvidence(content, [evidenceId]).hazards[0].controls[0].evidenceRefs).toEqual([evidenceId])
    expect(pruneEvidence(content, []).hazards[0].controls[0].evidenceRefs).toEqual([])
  })

  it('shows UNKNOWN and missing evidence as open states, and the server basis with its review flag', () => {
    const h = hazard([control({ barrierType: 'PREVENTIVE' }), control({ description: 'FICTIONAL tag-out', barrierType: 'MITIGATIVE', effectiveness: 'PASS', evidenceRefs: [evidenceId] })])
    render(<div className="risk-workspace"><ControlMatrix hazard={h} residual={{ state: 'ASSESSED', result: 'R-B', rank: 1 }} basis="CONTROL_EFFECTIVENESS_UNKNOWN" review evidence={evidence} vessel={vessel} t={t}/></div>)
    const table = screen.getByRole('table', { name: `${t.controlMatrix}: FICTIONAL fall` })
    const [unknownRow, passRow] = within(table).getAllByRole('row').slice(1)
    expect(within(unknownRow).getByText(t.ef_UNKNOWN)).toHaveClass('risk-badge-unknown')
    expect(within(unknownRow).getByText(t.noEvidence)).toHaveClass('risk-badge-unknown')
    expect(within(passRow).getByText(t.ef_PASS)).not.toHaveClass('risk-badge-unknown')
    expect(within(passRow).getByText(t.bt_MITIGATIVE)).toBeInTheDocument()
    const basis = screen.getByText(`${t.rb_CONTROL_EFFECTIVENESS_UNKNOWN} · ${t.residualReview}`)
    expect(basis).toHaveAttribute('data-review', 'true'); expect(basis).toHaveClass('risk-badge-unknown')
  })

  it('lets a control name only linked evidence and warns about a PASS without it', async () => {
    function Harness({ links }: { links: typeof evidence }) {
      const [c, setC] = useState(control({ effectiveness: 'PASS' }))
      return <div><ControlBarrierFields control={c} evidence={links} vessel={vessel} t={t} onChange={patch => setC(v => ({ ...v, ...patch }))}/><output data-testid="refs">{JSON.stringify(c.evidenceRefs)}</output><ResidualPreview hazard={hazard([c])} method={method} t={t}/></div>
    }
    const { unmount } = render(<Harness links={[]}/>)
    expect(screen.getByText(t.noEvidenceLinks)).toBeInTheDocument(); expect(screen.getByText(t.passNeedsEvidence)).toHaveAttribute('role', 'status')
    unmount()
    render(<Harness links={evidence}/>)
    expect(screen.getByTestId('risk-residual-preview')).toHaveTextContent(t.rb_CONTROL_EVIDENCE_MISSING)
    await userEvent.click(screen.getByRole('checkbox'))
    expect(screen.getByTestId('refs')).toHaveTextContent(evidenceId)
    expect(screen.getByTestId('risk-residual-preview')).toHaveTextContent(t.rb_CONTROLS_EVIDENCED)
    await userEvent.selectOptions(screen.getByLabelText(t.effectiveness, { exact: false }), '')
    expect(screen.getByTestId('risk-residual-preview')).toHaveTextContent(t.rb_CONTROL_EFFECTIVENESS_UNKNOWN)
  })
})
