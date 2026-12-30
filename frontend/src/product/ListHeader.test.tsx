import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Button } from '../components/ui/button'
import { localizedCopy } from '../i18n/messages'
import { ListHeader, type ListNote } from './ListHeader'

// PO 16.12.2026: at most three rows above a grid. The short safety statement stays visible; the explanation is behind the info button.
const copy = localizedCopy('ListHeader_tsx_copy')
afterEach(cleanup)
describe('ListHeader', () => {
  it('keeps Refresh in the title row and the short statement in the closed About note', async () => {
    const refresh = vi.fn()
    const { container } = render(<ListHeader language="en" title="Tug jobs" description="The full explanation." note="tug" onRefresh={refresh} context={<Button variant="link">Back</Button>}/>)
    const row = container.querySelector<HTMLElement>('.enterprise-page-header')!
    expect(within(row).getByRole('heading', { level: 1, name: 'Tug jobs' })).toBeVisible()
    await userEvent.click(within(row).getByRole('button', { name: 'Refresh' })); expect(refresh).toHaveBeenCalledOnce()
    // UAT-QA-031: the statement is reachable in the About note, never in a visible note or a warning box.
    const about = container.querySelector<HTMLDetailsElement>('.list-header__context [data-slot="about-note"]')!
    expect(about.open).toBe(false); expect(about).toHaveTextContent('Request data only. This list does not show that a job is ready.')
    expect(screen.queryByRole('note')).toBeNull(); expect(screen.queryByRole('alert')).toBeNull()
    expect(container.querySelector('.list-header')!.children).toHaveLength(2)
  })
  it('keeps an input instruction visible', () => {
    const { container } = render(<ListHeader language="en" title="Voice" note="voice"/>)
    expect(screen.getByRole('note')).toHaveTextContent('Audio is not stored. Do not enter names or health details.')
    expect(container.querySelector('[data-slot="about-note"]')).toBeNull()
  })
  it('has no Refresh and no empty line on a record', () => {
    const { container } = render(<ListHeader language="en" title="Record"/>)
    expect(screen.queryByRole('button', { name: 'Refresh' })).toBeNull(); expect(container.querySelector('.list-header')!.children).toHaveLength(1)
  })
  it('says every statement in Turkish as well', () => {
    for (const note of Object.keys(copy.en) as (ListNote | 'refresh')[]) { expect(copy.tr[note].trim()).not.toBe(''); expect(copy.tr[note]).not.toBe(copy.en[note]) }
  })
})
