import { render, screen } from '@testing-library/react'
import { Ship } from 'lucide-react'
import { describe, expect, it } from 'vitest'
import { ScopeMetric } from './DirectoryOverview'
import { TodayOverview } from './TodayOverview'
import type { Today } from './today-api'

// DESIGN-SHELL-20261205 (Bugün / Panolar KPI card): the tone dot is presentation only; a non-Ready composition is
// UNKNOWN (dashed), items needing a person are warning, and no counter is ever painted success/green.
const today = (viewState: Today['viewState'], priorities: string[]) => ({
  viewState, readAt: '2026-12-05T10:00:00Z', coverage: [{ source: 'MaintenancePlan', status: 'Available' }],
  cards: { items: priorities.map((priority, i) => ({ key: `k${i}`, priority })), offset: 0, limit: 25, hasMore: false },
}) as unknown as Today
const tones = () => [...document.querySelectorAll('.enterprise-metric')].map(card => card.getAttribute('data-tone'))

describe('DESIGN-SHELL KPI card tones', () => {
  it('ScopeMetric shows a status dot instead of the icon only when a tone is given', () => {
    const { container, rerender } = render(<ScopeMetric title="Open permits" value={2} note="Page scope" icon={Ship} />)
    expect(container.querySelector('.enterprise-metric')).not.toHaveAttribute('data-tone')
    expect(container.querySelector('.enterprise-metric-icon')).not.toBeNull()
    rerender(<ScopeMetric title="Open permits" value={2} note="Page scope" icon={Ship} tone="unknown" />)
    expect(container.querySelector('.enterprise-metric')).toHaveAttribute('data-tone', 'unknown')
    expect(container.querySelector('.enterprise-metric-dot')).not.toBeNull()
    expect(container.querySelector('.enterprise-metric-icon')).toBeNull()
    expect(screen.getByText('2')).toBeInTheDocument()
  })

  it('marks counters of a partial composition as UNKNOWN, never as a good state', () => {
    render(<TodayOverview data={today('Partial', [])} language="en" />)
    expect(tones().slice(0, 3)).toEqual(['unknown', 'unknown', 'unknown'])
    expect(tones()).not.toContain('success')
  })

  it('marks attention/review counts as warning when the composition is Ready and leaves zero untoned', () => {
    render(<TodayOverview data={today('Ready', ['Attention', 'Attention'])} language="en" />)
    expect(tones().slice(0, 3)).toEqual([null, 'warning', null])
    expect(tones()).not.toContain('success')
  })
})
