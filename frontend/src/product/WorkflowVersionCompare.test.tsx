import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { emptyNode, type Content, type Definition, type Edge } from './workflow-api'
import { fieldName, workflowCopyOf } from './workflow-view'
import { ProcessLinks, VersionCompare, compareVersions, diffEmpty } from './WorkflowVersionCompare'

// UAT-WF-02 / design page 023 ("Sürümleri karşılaştır", "Koşul: Risk ≥ Yüksek ise ayrıca DPA") and AUD-11. Synthetic FICTIONAL data only.
const x = workflowCopyOf('en'), owner = '99999999-9999-4999-8999-000000000001', dpa = '99999999-9999-4999-8999-000000000002', at = '2026-12-04T08:00:00Z'
const edge = (from: string, to: string, outcome: Edge['outcome'], extra: Partial<Edge> = {}): Edge => ({ from, to, outcome, priority: null, condition: null, ...extra })
const v1: Content = { name: 'FICTIONAL risk steps', risk: 'STANDARD', ownerId: owner, notes: null,
  nodes: [emptyNode('start', 'START'), emptyNode('check', 'VALIDATE'), emptyNode('step_decision', 'APPROVAL', 'DECISION'), { ...emptyNode('approved', 'END'), result: 'APPROVED' }],
  edges: [edge('start', 'check', 'NEXT'), edge('check', 'step_decision', 'PASS'), edge('step_decision', 'approved', 'APPROVE')] }
// Version 2: a residual rank of at least 2 goes to an additional DPA decision first.
const v2: Content = { ...v1, risk: 'HIGH', nodes: [...v1.nodes, emptyNode('route', 'ROUTE'), { ...emptyNode('dpa', 'APPROVAL'), label: 'DPA', named: [dpa] }],
  edges: [edge('start', 'check', 'NEXT'), edge('check', 'route', 'PASS'), edge('route', 'dpa', 'IF', { priority: 1, condition: { match: 'ALL', tests: [{ field: 'residual_risk_rank', op: 'AT_LEAST', values: ['2'] }] } }),
    edge('route', 'step_decision', 'ELSE'), edge('dpa', 'step_decision', 'APPROVE'), edge('step_decision', 'approved', 'APPROVE')] }
const record = { versionNo: 2, state: 'DRAFT', content: v2, people: [{ id: owner, roles: ['master'] }, { id: dpa, roles: ['dpa'] }], otherVersions: [{ versionNo: 1, state: 'APPROVED', savedAt: at, content: v1 }] } as unknown as Definition

describe('UAT-WF-02 version compare', () => {
  it('lists added, removed and changed steps, ways and general fields', () => {
    const d = compareVersions(v1, v2)
    expect(d.general).toEqual([{ field: 'risk', before: 'STANDARD', after: 'HIGH' }])
    expect(d.nodes.map(n => `${n.change} ${n.id}`)).toEqual(['ADDED route', 'ADDED dpa'])
    expect(d.edges.map(e => `${e.change} ${e.key}`).sort()).toEqual(['ADDED check PASS route', 'ADDED dpa APPROVE step_decision', 'ADDED route ELSE step_decision', 'ADDED route IF dpa', 'REMOVED check PASS step_decision'])
    const reprioritised = { ...v2, edges: v2.edges.map(e => e.outcome === 'IF' ? { ...e, priority: 2 } : e) }
    expect(compareVersions(v2, reprioritised).edges).toEqual([expect.objectContaining({ key: 'route IF dpa', change: 'CHANGED' })])
    expect(diffEmpty(compareVersions(v2, v2))).toBe(true)
  })
  it('shows two chosen versions side by side and names the risk condition in words', async () => {
    render(<VersionCompare record={record} x={x}/>)
    const table = screen.getByRole('table', { name: `${x.w.compare}: 1 / 2` })
    expect(within(table).getAllByRole('row').length).toBe(1 + 1 + 2 + 5)
    expect(table).toHaveTextContent(fieldName('residual_risk_rank', x)); expect(table).toHaveTextContent(x.w.residualRank)
    expect(table.querySelectorAll('[data-change="REMOVED"]').length).toBe(2)
    await userEvent.selectOptions(screen.getByLabelText(x.w.compareBefore), '2')
    expect(screen.getByRole('status')).toHaveTextContent(x.w.diffSame)
  })
  it('says when there is nothing to compare', () => {
    render(<VersionCompare record={{ ...record, otherVersions: [] }} x={x}/>)
    expect(screen.getByRole('status')).toHaveTextContent(x.w.compareNone)
  })
})

describe('AUD-11 source processes', () => {
  it('shows every link as REVIEW REQUIRED and never as approved', () => {
    render(<ProcessLinks processes={[{ processId: 'P-14', title: 'FICTIONAL risk process', sourceStatus: 'SOURCE', state: 'REVIEW_REQUIRED', sourceRef: '13.06 row 106' },
      { processId: 'P-16', title: 'FICTIONAL towage process', sourceStatus: 'PROPOSED', state: 'REVIEW_REQUIRED', sourceRef: '13.06 row 49' }]} x={x}/>)
    const box = screen.getByTestId('workflow-processes')
    expect(within(box).getAllByText(x.w.processReview)).toHaveLength(2); expect(within(box).getByText(x.w.processProposed)).toBeInTheDocument()
    expect(box.querySelector('[data-process="P-14"]')).toHaveAttribute('data-state', 'REVIEW_REQUIRED')
  })
  it('says so when no process is linked', () => {
    render(<ProcessLinks processes={[]} x={x}/>)
    expect(screen.getByText(x.w.processesNone)).toBeInTheDocument()
  })
})
