import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../../i18n'
import { monogram } from './cards-copy'
import { ColumnBoard } from './column-board'
import { EntityCard, EntityInfoList } from './entity-card'
import { FleetList } from './fleet-list'
import { HeroTaskCard } from './hero-task-card'
import { TaskQueue, kindTile } from './task-queue'
import { ShiftHeader, Timeline, shiftDays } from './timeline'

// DESIGN-WAVE3-20261206 card patterns. Synthetic values only.
beforeEach(async () => { await changeAppLanguage('en', false) })

describe('EntityCard', () => {
  it('shows a figure the server did not give as Unknown with the unknown look, never as zero', () => {
    render(<EntityCard monogram="FIC" title="FICTIONAL vessel" meta="FIC-1 · Ship" factsLabel="Key figures"
      facts={[{ id: 'open', label: 'Open permits', value: 2, tone: 'warning' }, { id: 'due', label: 'Due documents', value: null }]}/>)
    expect(screen.getByRole('heading', { level: 2, name: 'FICTIONAL vessel' })).toBeVisible()
    const facts = screen.getByLabelText('Key figures')
    const unknown = within(facts).getByText('Due documents').closest('.entity-card-fact')!
    expect(unknown).toHaveAttribute('data-tone', 'unknown')
    expect(unknown).toHaveTextContent('Unknown')
    expect(unknown).not.toHaveTextContent('0')
    expect(within(facts).getByText('Open permits').closest('.entity-card-fact')).toHaveAttribute('data-tone', 'warning')
  })

  it('moves between in-page tabs with the arrow keys and keeps one tab in the tab order', async () => {
    const user = userEvent.setup(), changed = vi.fn()
    const view = render(<EntityCard monogram="A" title="T" tabs={[{ id: 'a', label: 'All' }, { id: 'b', label: 'Crew', count: 3 }, { id: 'c', label: 'Technical', count: null }]} activeTab="a" onTabChange={changed}>body</EntityCard>)
    const tabs = screen.getAllByRole('tab')
    expect(tabs.map(t => t.tabIndex)).toEqual([0, -1, -1])
    expect(screen.getByRole('tabpanel')).toHaveAccessibleName('All')
    expect(tabs[2]).toHaveTextContent('Unknown')
    tabs[0].focus(); await user.keyboard('{ArrowRight}')
    expect(changed).toHaveBeenLastCalledWith('b')
    view.rerender(<EntityCard monogram="A" title="T" tabs={[{ id: 'a', label: 'All' }, { id: 'b', label: 'Crew' }]} activeTab="b" onTabChange={changed}>body</EntityCard>)
    expect(screen.getByRole('tab', { name: 'Crew' })).toHaveAttribute('aria-selected', 'true')
    await user.keyboard('{End}'); expect(changed).toHaveBeenLastCalledWith('b')
    await user.keyboard('{Home}'); expect(changed).toHaveBeenLastCalledWith('a')
  })

  it('opens route tabs as links with their own address and marks the current page', async () => {
    const user = userEvent.setup(), changed = vi.fn()
    render(<EntityCard monogram="A" title="T" tabMode="route" tabsLabel="Vessel workspaces" activeTab="passport"
      tabs={[{ id: 'overview', label: 'Overview', href: '/app/fleet/x' }, { id: 'passport', label: 'Passport', href: '/app/fleet/x/passport' }]} onTabChange={changed}/>)
    const nav = screen.getByRole('navigation', { name: 'Vessel workspaces' })
    expect(within(nav).getByRole('link', { name: 'Passport' })).toHaveAttribute('aria-current', 'page')
    expect(within(nav).getByRole('link', { name: 'Overview' })).toHaveAttribute('href', '/app/fleet/x')
    await user.click(within(nav).getByRole('link', { name: 'Overview' }))
    expect(changed).toHaveBeenCalledWith('overview')
    expect(screen.queryByRole('tab')).toBeNull()
  })

  it('keeps every section on the page in section mode and jumps to it', async () => {
    const user = userEvent.setup()
    render(<EntityCard monogram="A" title="T" tabMode="sections" tabs={[{ id: 'one', label: 'One' }, { id: 'two', label: 'Two' }]} aside={<EntityInfoList items={[{ id: 'x', label: 'Flag', value: null }]}/>}>
      <section id="one">first</section><section id="two">second</section></EntityCard>)
    expect(screen.getByText('first')).toBeVisible(); expect(screen.getByText('second')).toBeVisible()
    await user.click(screen.getByRole('link', { name: 'Two' }))
    expect(document.getElementById('two')).toHaveFocus()
    expect(screen.getByRole('complementary', { name: 'Information' })).toHaveTextContent('FlagUnknown')
  })
})

describe('HeroTaskCard and TaskQueue', () => {
  it('marks the current step and keeps the actions it was given', () => {
    render(<HeroTaskCard aria-label="Priority item" eyebrow="Priority item" title="FICTIONAL permit" status={{ label: 'Review required', tone: 'warning' }} stepsLabel="Steps"
      steps={[{ id: '1', label: 'Draft', state: 'done' }, { id: '2', label: 'Review', state: 'current' }, { id: '3', label: 'Close', state: 'todo' }]} actions={<a href="/app/x">Open</a>}/>)
    const hero = screen.getByRole('region', { name: 'Priority item' })
    expect(within(hero).getByRole('heading', { name: 'FICTIONAL permit' })).toBeVisible()
    expect(within(hero).getByText('Review')).toHaveAttribute('aria-current', 'step')
    expect(within(hero).getByRole('link', { name: 'Open' })).toHaveAttribute('href', '/app/x')
    expect(hero.querySelector('[data-tone="success"]')).toBeNull()
  })

  it('groups items in tabs, names the kind for assistive technology and says that an empty tab is not "no work"', async () => {
    const user = userEvent.setup(), open = vi.fn()
    render(<TaskQueue title="Up next" tabs={[{ id: 'a', label: 'Attention', items: [{ id: '1', kind: 'MP', kindLabel: 'Maintenance plan', title: 'FICTIONAL pump', meta: 'Due', onOpen: open, href: '/app/m' }] },
      { id: 'b', label: 'Review', items: [] }]}/>)
    const row = screen.getByRole('link', { name: /Maintenance plan FICTIONAL pump/ })
    await user.click(row); expect(open).toHaveBeenCalledOnce()
    screen.getByRole('tab', { name: /Attention/ }).focus(); await user.keyboard('{ArrowRight}')
    expect(screen.getByRole('tab', { name: /Review/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('No records in this tab')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('This does not mean there is no work')
  })

  it('makes short kind tiles and neutral monograms, never from an id', () => {
    expect(kindTile('Maintenance plan')).toBe('MAI')
    expect(kindTile('Regulatory draft review')).toBe('RDR')
    expect(monogram('Mehmet Kaya')).toBe('MK')
    expect(monogram('FICTIONAL ship one', 3)).toBe('FSO')
    expect(monogram(null)).toBe('·')
  })
})

describe('FleetList, Timeline and ShiftHeader', () => {
  it('counts ships and tugs of the returned list and opens a vessel by its name', async () => {
    const user = userEvent.setup(), open = vi.fn()
    render(<FleetList title="My fleet" items={[{ id: '1', kind: 'Ship', name: 'FIC-1 · FICTIONAL ship', onOpen: open }, { id: '2', kind: 'Tug', name: 'FIC-2 · FICTIONAL tug' }]}/>)
    expect(screen.getByRole('region', { name: 'My fleet' })).toHaveTextContent('1 ships · 1 tugs')
    await user.click(screen.getByRole('button', { name: 'FIC-1 · FICTIONAL ship' })); expect(open).toHaveBeenCalled()
  })

  it('shows an empty fleet and an empty time line as empty states', () => {
    render(<><FleetList title="My fleet" items={[]}/><Timeline label="Logs" items={[]}/></>)
    expect(screen.getByText('There is no vessel you can view.')).toBeVisible()
    expect(screen.getByText('No records.')).toBeVisible()
  })

  it('lists records in time order with their badges and counts days only from the shown page', () => {
    const days = shiftDays(['2026-12-06', '2026-12-06', '2026-12-04', null], 'en', { recorded: '{{count}} records', none: 'No records on this page' }, new Date(2026, 11, 6, 10))
    expect(days).toHaveLength(7)
    expect(days[6]).toMatchObject({ id: '2026-12-06', count: 2, today: true })
    expect(days[4]).toMatchObject({ id: '2026-12-04', count: 1 })
    expect(days[5].count).toBe(0)
    render(<><ShiftHeader title="Stored drafts" shift="08–16" days={days} note="page only"/>
      <Timeline label="Logs" items={[{ id: 'a', time: '08:00', title: 'Noon report', badges: <span>Unverified</span>, current: true }]}/></>)
    expect(screen.getByRole('heading', { name: 'Stored drafts' })).toBeVisible()
    expect(screen.getByText('08–16')).toBeVisible()
    const strip = screen.getByRole('list', { name: 'Last 7 days' })
    expect(within(strip).getAllByRole('listitem')[6]).toHaveAttribute('aria-current', 'date')
    expect(within(strip).getAllByRole('listitem')[6]).toHaveAccessibleName(/2 records/)
    expect(within(screen.getByRole('list', { name: 'Logs' })).getByRole('listitem')).toHaveTextContent('Noon report')
  })
})

describe('ColumnBoard', () => {
  type Job = { id: string; name: string }
  const columns = [{ id: 'draft', label: 'Draft', items: [{ id: '1', name: 'Job 1' }, { id: '2', name: 'Job 2' }] }, { id: 'sent', label: 'Submitted', items: [] as Job[] },
    { id: 'done', label: 'Closed', items: [{ id: '3', name: 'Job 3' }] }]
  it('moves focus between cards with the arrow keys, skipping an empty column, and has no drag and drop', async () => {
    const user = userEvent.setup()
    render(<ColumnBoard<Job> label="Board" hint="Arrow keys" columns={columns} itemKey={j => j.id} renderCard={j => <a href={`/app/j/${j.id}`}>{j.name}</a>}/>)
    expect(screen.getByRole('group', { name: 'Board' })).toHaveAccessibleDescription('Arrow keys')
    expect(screen.getByRole('region', { name: /Submitted/ })).toHaveTextContent('No jobs in this column')
    screen.getByRole('link', { name: 'Job 1' }).focus()
    await user.keyboard('{ArrowDown}'); expect(screen.getByRole('link', { name: 'Job 2' })).toHaveFocus()
    await user.keyboard('{ArrowRight}'); expect(screen.getByRole('link', { name: 'Job 3' })).toHaveFocus()
    await user.keyboard('{ArrowLeft}'); expect(screen.getByRole('link', { name: 'Job 1' })).toHaveFocus()
    await user.keyboard('{End}'); expect(screen.getByRole('link', { name: 'Job 2' })).toHaveFocus()
    expect(document.querySelector('[draggable="true"]')).toBeNull()
  })
})
