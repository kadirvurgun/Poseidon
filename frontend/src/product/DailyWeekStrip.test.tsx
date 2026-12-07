import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { DailyWeekStrip, weekDays } from './DailyWeekStrip'

// UAT5 (PO 009): the seven-day strip states come only from the records read; a day not read is UNKNOWN. Synthetic records only.
const now = new Date(2026, 11, 7, 10)
const row = (day: string | null, reviewState: 'PENDING' | 'RECORDED_UNASSESSED', state: 'Known' | 'Unknown' = 'Known') =>
  ({ fields: { log_date: { state, value: day } }, reviewState }) as never
beforeEach(async () => { await changeAppLanguage('en', false) })

describe('weekDays', () => {
  it('derives reviewed, pending and none from a complete first page', () => {
    const days = weekDays({ items: [row('2026-12-07', 'PENDING'), row('2026-12-06', 'RECORDED_UNASSESSED'), row('2026-12-06', 'PENDING'), row('2026-12-05', 'RECORDED_UNASSESSED')], hasMore: false, offset: 0 }, 'en', now)
    expect(days.map(d => d.id)).toEqual(['2026-12-01', '2026-12-02', '2026-12-03', '2026-12-04', '2026-12-05', '2026-12-06', '2026-12-07'])
    expect(days.map(d => d.state)).toEqual(['none', 'none', 'none', 'none', 'reviewed', 'pending', 'pending'])
    expect(days[6].today).toBe(true)
  })
  it('never turns a day outside a partial read, or an unknown record date, into "no record"', () => {
    const days = weekDays({ items: [row('2026-12-07', 'RECORDED_UNASSESSED'), row(null, 'PENDING', 'Unknown')], hasMore: true, offset: 0 }, 'en', now)
    expect(days.map(d => d.state)).toEqual(['unknown', 'unknown', 'unknown', 'unknown', 'unknown', 'unknown', 'reviewed'])
    expect(weekDays({ items: [], hasMore: false, offset: 25 }, 'en', now).every(d => d.state === 'unknown')).toBe(true)
  })
})

describe('DailyWeekStrip', () => {
  it('shows every day UNKNOWN when the list could not be read', () => {
    render(<DailyWeekStrip page={null} language="en" now={now}/>)
    const items = screen.getByTestId('daily-week-strip').querySelectorAll('li')
    expect(items).toHaveLength(7)
    expect([...items].every(li => li.getAttribute('data-state') === 'unknown')).toBe(true)
    expect(items[0]).toHaveAttribute('aria-label', expect.stringContaining('UNKNOWN: the records could not be read'))
  })
  it('labels each day with its state in Turkish', async () => {
    await changeAppLanguage('tr', false)
    render(<DailyWeekStrip page={{ items: [row('2026-12-07', 'PENDING')], hasMore: false, offset: 0 }} language="tr" now={now}/>)
    expect(screen.getByRole('list', { name: 'Son 7 günün kayıt durumu' }).querySelector('[aria-current="date"]')).toHaveAttribute('aria-label', expect.stringContaining('1 kayıt · inceleme bekliyor'))
  })
})
