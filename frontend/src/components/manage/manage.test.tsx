import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../../i18n'
import { AssistantPanel, SuggestionCard } from './assistant-panel'
import { DetailDrawer, DrawerLayout } from './drawer'
import { FlowDiagram } from './flow-diagram'
import { PublishFlow } from './publish-flow'
import { ChoiceTiles, QuickProgress, ReadingState, TabletSwitch, readingState } from './tablet'

// DESIGN-D6-20261206 management and tablet patterns. Synthetic values only.
beforeEach(async () => { await changeAppLanguage('en', false) })

describe('tablet reading state', () => {
  it('never turns a reading green: inside is information, missing and unknown limits stay unknown', () => {
    expect(readingState(20.9, { min: 19.5, max: 23.5 })).toBe('inside')
    expect(readingState(18, { min: 19.5, max: 23.5 })).toBe('outside')
    expect(readingState(2, { min: null, max: 1 })).toBe('outside')
    expect(readingState(null, { min: null, max: 1 })).toBe('missing')
    expect(readingState(0, null)).toBe('limit-unknown')
    expect(readingState('invalid', null)).toBe('invalid')
    const { container } = render(<>{(['inside', 'outside', 'invalid', 'missing', 'limit-unknown'] as const).map(s => <ReadingState key={s} state={s}/>)}</>)
    const tone = (s: string) => container.querySelector(`[data-reading="${s}"]`)!.getAttribute('data-tone')
    expect(tone('inside')).toBe('info'); expect(tone('outside')).toBe('danger'); expect(tone('missing')).toBe('unknown'); expect(tone('limit-unknown')).toBe('unknown')
    expect(container.querySelector('[data-tone="success"]')).toBeNull()
    expect(screen.getByText('Inside the limits')).toBeInTheDocument()
  })
  it('choice tiles are one radio group; a disabled switch says why', async () => {
    const pick = vi.fn(), user = userEvent.setup()
    render(<><ChoiceTiles legend="What happened?" name="t" value={null} onChange={pick} options={[{ value: 'A', label: 'Slip' }, { value: 'B', label: 'Fall' }]}/>
      <TabletSwitch label="Report anonymously" description="Not opened by the company rule." checked={false} disabled/><QuickProgress done={[true, false, true]}/></>)
    const group = screen.getByRole('group', { name: 'What happened?' })
    await user.click(within(group).getByRole('radio', { name: 'Fall' }))
    expect(pick).toHaveBeenCalledWith('B')
    const sw = screen.getByRole('switch', { name: 'Report anonymously' })
    expect(sw).toBeDisabled(); expect(sw).toHaveAttribute('aria-checked', 'false'); expect(sw).toHaveAccessibleDescription('Not opened by the company rule.')
    expect(screen.getByText('Progress: 2 of 3 steps done')).toBeInTheDocument()
  })
})

describe('PublishFlow', () => {
  it('shows the server stage; an unknown stage marks nothing as published', () => {
    const { container, rerender } = render(<PublishFlow stage="published"/>)
    expect(container.querySelectorAll('[data-state="done"]')).toHaveLength(3)
    rerender(<PublishFlow stage="unknown"/>)
    expect(container.querySelectorAll('[data-state="done"]')).toHaveLength(0)
    expect(container.querySelectorAll('[data-state="unknown"]')).toHaveLength(3)
    rerender(<PublishFlow stage="scheduled"/>)
    expect(screen.getByText('Waiting for its start date')).toBeInTheDocument()
  })
})

describe('DetailDrawer', () => {
  // QA-011 (UAT 29.12.2026): the open record is a page of its own (breadcrumb list › record, Back to list); the list stays mounted, hidden.
  it('is a labelled record page with a breadcrumb that Esc and Back to list return from', async () => {
    const close = vi.fn(), user = userEvent.setup()
    const { container } = render(<DrawerLayout listLabel="Synthetic list" list={<p>List</p>} drawer={<DetailDrawer title="Synthetic parameter" onClose={close}><input aria-label="Value"/></DetailDrawer>}/>)
    const panel = screen.getByRole('complementary', { name: 'Synthetic parameter' })
    expect(panel.getAttribute('data-mode')).toBe('page')
    expect(container.querySelector('.drawer-layout__list')?.getAttribute('data-hidden-behind')).toBe('true')
    const trail = within(panel).getByRole('navigation', { name: 'Synthetic list' })
    expect(within(trail).getAllByRole('listitem').map(li => li.textContent)).toEqual(['Synthetic list', 'Synthetic parameter'])
    fireEvent.keyDown(within(panel).getByLabelText('Value'), { key: 'Escape' })
    await user.click(within(panel).getByRole('button', { name: 'Back to list' }))
    expect(close).toHaveBeenCalledTimes(2)
  })
  it('shows the list alone while no record is open', () => {
    const { container } = render(<DrawerLayout listLabel="Synthetic list" list={<p>List</p>} drawer={null}/>)
    expect(container.querySelector('.drawer-layout__list')?.hasAttribute('data-hidden-behind')).toBe(false)
    expect(screen.queryByRole('complementary')).toBeNull()
  })
})

describe('Assistant', () => {
  it('states that the person decides and never invents a confidence', () => {
    render(<AssistantPanel><SuggestionCard data-testid="a" title="Check the flange gasket" confidence={undefined} sources={[]}/>
      <SuggestionCard data-testid="b" title="Synthetic B" confidence={null}/><SuggestionCard data-testid="c" title="Synthetic C" confidence={0.62}
        sources={[{ key: '1', label: 'FICTIONAL RK-1' }]} actions={<button type="button">Create draft</button>}/></AssistantPanel>)
    expect(screen.getByRole('note')).toHaveTextContent('the assistant never approves or signs')
    expect(screen.getByTestId('a').querySelector('[data-confidence]')).toBeNull()
    expect(screen.getByTestId('a')).toHaveTextContent('no source')
    expect(screen.getByTestId('b').querySelector('[data-confidence="unknown"]')).toHaveTextContent('Confidence not calculated')
    expect(screen.getByTestId('c')).toHaveTextContent('confidence 62%')
    expect(within(screen.getByTestId('c')).getByRole('button', { name: 'Create draft' })).toBeInTheDocument()
  })
})

describe('FlowDiagram', () => {
  it('draws steps in declared order with the ways out as words and is read only', () => {
    render(<FlowDiagram label="Flow diagram" nodes={[{ id: 's', title: 'Start', tone: 'start' }, { id: 'a', title: 'Master approval', tone: 'approval' }, { id: 'e', title: 'Approved', tone: 'end' }]}
      edges={[{ from: 's', to: 'a', label: 'Next' }, { from: 'a', to: 'e', label: 'Approve' }, { from: 'a', to: 'x', label: 'Return' }]}/>)
    const figure = screen.getByRole('figure', { name: /Flow diagram/ })
    const items = within(figure).getAllByRole('listitem').filter(li => li.hasAttribute('data-flow-node'))
    expect(items.map(li => li.getAttribute('data-flow-node'))).toEqual(['s', 'a', 'e'])
    expect(items[1]).toHaveTextContent('Approved · Approve'); expect(items[1]).toHaveTextContent('Unknown step · Return')
    expect(items[2]).toHaveTextContent('No way out')
    expect(within(figure).queryByRole('button')).toBeNull()
  })
})

describe('DesignManage copy', () => {
  it('has the same non-empty keys in all 17 locales', () => {
    const catalogs = import.meta.glob<{ default: { copies: Record<string, Record<string, string>> } }>('../../i18n/messages/*.json', { eager: true })
    const copy = (locale: string) => catalogs[`../../i18n/messages/${locale}.json`].default.copies.DesignManage_tsx_copy
    const keys = Object.keys(copy('tr')).sort()
    expect(locales).toHaveLength(17)
    for (const locale of locales) {
      expect(Object.keys(copy(locale)).sort(), locale).toEqual(keys)
      expect(Object.values(copy(locale)).every(v => v.trim().length > 0), locale).toBe(true)
    }
  })
})
