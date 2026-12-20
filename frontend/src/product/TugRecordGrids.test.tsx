import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { DailyLogGrid, DrydockGrid } from './TugRecordGrids'

// A list that could not read every vessel says so; FICTIONAL data only.
const page = (coverage: string[]) => ({ items: [], truncated: false, canWrite: false, fleet: [], coverage })
afterEach(cleanup)
describe('vessel limit of the tug record lists', () => {
  it.each([['daily logs', DailyLogGrid], ['drydock packages', DrydockGrid]] as const)('%s', (_, Grid) => {
    const { unmount } = render(<Grid page={page(['VesselScopeLimitExceeded'])} language="en" open={vi.fn()} onNew={vi.fn()}/>)
    expect(screen.getByText('More vessels than the list can read; only the records of the first vessels are shown.')).toBeVisible(); unmount()
    render(<Grid page={page([])} language="en" open={vi.fn()} onNew={vi.fn()}/>); expect(document.querySelector('[data-state="vessel-limit"]')).toBeNull()
  })
})
