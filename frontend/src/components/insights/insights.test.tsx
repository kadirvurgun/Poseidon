import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../../i18n'
import { BarList, ChartCard } from './chart-card'
import { DecisionGate, GateList, HumanDecisionNote } from './decision-gate'
import { DiffColumns } from './diff-columns'
import { KpiStrip } from './kpi-strip'
import { MatrixGrid } from './matrix-grid'
import { PeriodPicker, periodBefore } from './period-picker'
import { ReportCard, ReportCardGrid, RunPanel } from './report-card'
import { TimeLane, monthTicks } from './time-lane'

// DESIGN-D5-20261206 dashboard / analysis / report / matrix / calendar / decision / compare patterns. Synthetic values only.
beforeEach(async () => { await changeAppLanguage('en', false) })

describe('KpiStrip', () => {
  it('keeps a figure, zero, unknown, no data and withheld apart and never paints a success tone', () => {
    render(<KpiStrip label="Key figures" items={[
      { id: 'a', label: 'Open tasks', state: 'value', value: 0 }, { id: 'b', label: 'Overdue actions', state: 'value', value: 3, tone: 'warning' },
      { id: 'c', label: 'Defects', state: 'unknown' }, { id: 'd', label: 'Drills', state: 'no-data' }, { id: 'e', label: 'Crew', state: 'withheld' }]}/>)
    const strip = screen.getByRole('region', { name: 'Key figures' })
    const cell = (id: string) => strip.querySelector(`[data-kpi="${id}"]`)!
    expect(cell('a')).toHaveTextContent('0'); expect(cell('a')).toHaveAttribute('data-tone', 'neutral')
    expect(cell('b')).toHaveAttribute('data-tone', 'warning'); expect(cell('b')).toHaveTextContent('Needs attention')
    expect(cell('c')).toHaveAttribute('data-tone', 'unknown'); expect(cell('c')).toHaveTextContent('Unknown'); expect(cell('c')).not.toHaveTextContent('0')
    expect(cell('d')).toHaveTextContent('No data'); expect(cell('d')).not.toHaveAttribute('data-tone', 'unknown')
    expect(cell('e')).toHaveTextContent('Not visible (permission)')
    expect(strip.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('opens the source of a figure from a named button', async () => {
    const open = vi.fn()
    render(<KpiStrip label="Key figures" items={[{ id: 'a', label: 'Open tasks', state: 'value', value: 4, onOpen: open }]}/>)
    await userEvent.setup().click(screen.getByRole('button', { name: /Open tasks\s*4/ }))
    expect(open).toHaveBeenCalledOnce()
  })
})

describe('PeriodPicker', () => {
  it('fills the draft from a preset and reads nothing until the person submits', async () => {
    const changed = vi.fn(), submitted = vi.fn(), user = userEvent.setup()
    const view = render(<PeriodPicker legend="Period" fromLabel="From" toLabel="To (exclusive)" submitLabel="Show" value={{ from: '2026-09-01', to: '2026-12-01' }}
      onChange={changed} onSubmit={submitted} max="2026-12-07" valid/>)
    expect(screen.getByRole('radio', { name: 'Custom' })).toHaveAttribute('aria-checked', 'true')
    await user.click(screen.getByRole('radio', { name: 'Last 30 days' }))
    expect(changed).toHaveBeenLastCalledWith({ from: '2026-11-01', to: '2026-12-01' })
    expect(submitted).not.toHaveBeenCalled()
    view.rerender(<PeriodPicker legend="Period" fromLabel="From" toLabel="To (exclusive)" submitLabel="Show" value={{ from: '2026-11-01', to: '2026-12-01' }}
      onChange={changed} onSubmit={submitted} max="2026-12-07" valid/>)
    expect(screen.getByRole('radio', { name: 'Last 30 days' })).toHaveAttribute('aria-checked', 'true')
    await user.click(screen.getByRole('button', { name: 'Show' }))
    expect(submitted).toHaveBeenCalledWith({ from: '2026-11-01', to: '2026-12-01' })
  })
  it('blocks an invalid period and says why', () => {
    render(<PeriodPicker legend="Period" fromLabel="From" toLabel="To" submitLabel="Show" value={{ from: '2026-12-02', to: '2026-12-01' }} onChange={() => {}} onSubmit={() => {}}
      valid={false} invalidText="The end must be after the start."/>)
    expect(screen.getByRole('button', { name: 'Show' })).toBeDisabled()
    expect(screen.getByRole('alert')).toHaveTextContent('The end must be after the start.')
    expect(screen.getByLabelText('From')).toHaveAttribute('aria-invalid', 'true')
    expect(periodBefore('2026-03-01', 1)).toBe('2026-02-28')
  })
})

describe('ChartCard and BarList', () => {
  it('offers the same rows as a table and draws no bar for an unknown value', async () => {
    render(<ChartCard title="Failures per equipment" chart={<BarList label="Failures" items={[
      { id: 'a', label: 'FIC pump', name: 'FIC pump', value: 4, text: '4' }, { id: 'b', label: 'FIC valve', name: 'FIC valve', value: 0, text: '0' },
      { id: 'c', label: 'FIC fan', name: 'FIC fan', value: null, text: 'Unknown' }]}/>} table={<table><tbody><tr><td>FIC pump</td><td>4</td></tr></tbody></table>}/>)
    const rows = within(screen.getByRole('list', { name: 'Failures' })).getAllByRole('listitem')
    expect(rows[0].querySelector('.bar-list-bar')).not.toBeNull()
    expect(rows[1].querySelector('.bar-list-bar')).toBeNull(); expect(rows[1]).toHaveAttribute('data-state', 'value')
    expect(rows[2]).toHaveAttribute('data-state', 'unknown'); expect(rows[2].querySelector('.bar-list-bar')).toBeNull()
    expect(screen.queryByRole('table')).toBeNull()
    await userEvent.setup().click(screen.getByRole('radio', { name: 'Table' }))
    expect(screen.getByRole('table')).toHaveTextContent('FIC pump')
  })
})

describe('Report cards', () => {
  it('lists cards with the server values only and a run panel heading', () => {
    render(<><ReportCardGrid label="Reports"><ReportCard data-report="STD-01" code="STD-01" title="FICTIONAL report" state="DATASET_NOT_ACTIVE" meta="Owner: FIC"/></ReportCardGrid>
      <RunPanel title="Run settings"><p>filters</p></RunPanel></>)
    const card = within(screen.getByRole('region', { name: 'Reports' })).getByRole('listitem')
    expect(card).toHaveAttribute('data-state', 'DATASET_NOT_ACTIVE'); expect(card).toHaveTextContent('FICTIONAL report')
    expect(screen.getByRole('heading', { name: 'Run settings' })).toBeVisible()
  })
})

describe('MatrixGrid', () => {
  it('has sticky header cells, an unknown cell as a dashed word (never ok) and names an openable cell', async () => {
    const open = vi.fn()
    render(<MatrixGrid caption="Coverage" corner="Vessel" rows={[{ id: 'v1', label: 'FIC-1', name: 'FIC-1' }]} columns={[{ id: 'c1', label: 'ISM 1', name: 'ISM 1' }, { id: 'c2', label: 'ISM 2', name: 'ISM 2' }, { id: 'c3', label: 'ISM 3', name: 'ISM 3' }]}
      legend={['ok', 'unknown', 'none']} cell={(_, c) => c.id === 'c1' ? { state: 'ok', onOpen: open } : c.id === 'c2' ? { state: 'unknown' } : { state: 'none' }}/>)
    const table = screen.getByRole('table', { name: 'Coverage' })
    expect(table.querySelector('thead th')).toHaveClass('matrix-corner')
    const unknown = table.querySelector('td[data-cell="unknown"]')!
    expect(unknown).toHaveTextContent('Unknown'); expect(unknown).not.toHaveTextContent('Present')
    expect(table.querySelector('td[data-cell="none"]')).toHaveTextContent('None defined')
    await userEvent.setup().click(within(table).getByRole('button', { name: 'FIC-1 · ISM 1: Present' }))
    expect(open).toHaveBeenCalledOnce()
    expect(screen.getByRole('list', { name: 'Legend' })).toHaveTextContent('Unknown')
  })
})

describe('TimeLane', () => {
  it('draws only recorded dates: unknown start is a chip, a missing end is open-ended, a point is a marker', () => {
    const open = vi.fn()
    render(<TimeLane label="Rotation" rowHeader="Crew" from="2026-12-01" to="2027-02-28" formatDay={d => d} rows={[
      { id: 'a', label: 'FIC person A', bars: [{ id: '1', start: '2026-12-05', end: '2027-01-10', label: 'On board' }] },
      { id: 'b', label: 'FIC person B', bars: [{ id: '2', start: '2026-12-20', end: null, label: 'On board' }] },
      { id: 'c', label: 'FIC person C', bars: [{ id: '3', start: null, end: null, label: 'Relief', onOpen: open }] },
      { id: 'd', label: 'FIC review', bars: [{ id: '4', start: '2027-01-15', end: null, label: 'Due', point: true }] },
      { id: 'e', label: 'FIC old', bars: [{ id: '5', start: '2025-01-01', end: '2025-02-01', label: 'Past' }] }]}/>)
    const lane = screen.getByRole('region', { name: /Rotation/ })
    const rows = within(lane).getAllByRole('listitem')
    expect(rows[0]).toHaveTextContent('On board, 2026-12-05 – 2027-01-10')
    expect(rows[1].querySelector('.time-lane-open')).not.toBeNull(); expect(rows[1]).toHaveTextContent('Open-ended')
    fireEvent.click(within(rows[2]).getByRole('button', { name: 'Relief: Date unknown' })); expect(open).toHaveBeenCalledOnce()
    expect(rows[3].querySelector('.time-lane-point')).not.toBeNull(); expect(rows[3]).toHaveTextContent('Due, 2027-01-15')
    expect(rows[4]).toHaveTextContent('Outside the selected range')
  })
  it('places month ticks only inside the range and thins long ranges', () => {
    expect(monthTicks('2026-12-15', '2027-03-01')).toEqual(['2027-01-01', '2027-02-01', '2027-03-01'])
    expect(monthTicks('2026-01-01', '2028-12-31').length).toBeLessThanOrEqual(12)
    expect(monthTicks('2027-01-01', '2026-01-01')).toEqual([])
  })
})

describe('DecisionGate', () => {
  it('filters check items, counts an unknown item as review and keeps the decision with a person', async () => {
    render(<DecisionGate asideLabel="Master decision" aside={<HumanDecisionNote/>} main={<GateList label="Checks" className="departure-categories" items={[
      { id: 'crew', kind: 'ok', content: 'Crew', attrs: { 'data-category': 'crew' } }, { id: 'emergency', kind: 'review', content: 'Emergency', attrs: { 'data-category': 'emergency' } },
      { id: 'technical', kind: 'block', content: 'Technical', attrs: { 'data-category': 'technical' } }]}/>}/>)
    expect(document.querySelector('.departure-categories [data-category="emergency"]')).toHaveAttribute('data-kind', 'review')
    expect(screen.getByRole('complementary', { name: 'Master decision' })).toHaveTextContent('An authorised person decides')
    await userEvent.setup().click(screen.getByRole('radio', { name: 'Blocking · 1' }))
    expect(within(screen.getByRole('list', { name: 'Checks' })).getAllByRole('listitem').map(li => li.getAttribute('data-category'))).toEqual(['technical'])
  })
})

describe('DiffColumns', () => {
  it('shows each status as a word and a mark, keeps not comparable apart from same and can hide equal rows', async () => {
    render(<DiffColumns label="Metadata" fieldHeader="Field" leftHeader="Rev 6" rightHeader="Rev 7" rows={[
      { id: 'a', label: 'Size', left: '10', right: '10', status: 'same' }, { id: 'b', label: 'State', left: 'In force', right: 'Draft', status: 'changed' },
      { id: 'c', label: 'Hash', left: '—', right: '—', status: 'unknown' }, { id: 'd', label: 'Released', left: '—', right: '2026-12-01', status: 'added' }]}/>)
    const table = screen.getByRole('table', { name: 'Metadata' })
    expect(within(table).getByText('Hash').closest('tr')).toHaveTextContent('Not comparable')
    expect(within(table).getByText('Hash').closest('tr')).not.toHaveTextContent('Same')
    expect(screen.getByRole('status')).toHaveTextContent('Changed: 3')
    await userEvent.setup().click(screen.getByRole('checkbox', { name: 'Show differences only' }))
    expect(within(table).queryByText('Size')).toBeNull(); expect(within(table).getByText('Released')).toBeVisible()
  })
})

describe('DesignInsights copy', () => {
  it('has the same non-empty keys in all 17 locales', () => {
    const catalogs = import.meta.glob<{ default: { copies: Record<string, Record<string, string>> } }>('../../i18n/messages/*.json', { eager: true })
    const copy = (locale: string) => catalogs[`../../i18n/messages/${locale}.json`].default.copies.DesignInsights_tsx_copy
    const keys = Object.keys(copy('tr')).sort()
    expect(locales).toHaveLength(17)
    for (const locale of locales) {
      expect(Object.keys(copy(locale)).sort(), locale).toEqual(keys)
      expect(Object.values(copy(locale)).every(v => v.trim().length > 0), locale).toBe(true)
    }
  })
})
