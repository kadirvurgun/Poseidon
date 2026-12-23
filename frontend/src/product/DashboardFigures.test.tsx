import { beforeEach, describe, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { analyticsCopy } from './AnalyticsShell'
import type { CommandDashboard, CommandSection } from './command-dashboard-api'
import { dashboardFigures } from './CommandDashboardWorkspace'

// DESIGN-D5-20261206 (Panolar.dc.html KPI strip): every figure is a server total; unknown, no data and zero stay apart. Synthetic values only.
beforeEach(async () => { await changeAppLanguage('en', false) })
const section = (key: string, patch: Partial<CommandSection>): CommandSection => ({ key, group: 'OPERATIONS', kind: 'TASK', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1,
  total: 0, partial: false, rows: [], coverage: null, ...patch })
const board = (patch: Partial<CommandDashboard>): CommandDashboard => ({ screenId: 'command-center', asOf: '2026-12-06T08:00:00Z', vesselId: null, vessels: [], context: [], openTasks: { value: 5, partial: true },
  indicators: [], sections: [], queue: [], links: [], canSearch: false, ...patch })

describe('dashboard KPI strip figures', () => {
  it('shows open tasks first, zero as 0, an unreadable list as unknown, a module without records as no data and skips record lists', () => {
    const c = localizedCopy('CommandDashboard_tsx_copy').en, t = analyticsCopy.en
    const items = dashboardFigures(board({ sections: [
      section('open_defects', { total: 0 }), section('overdue_actions', { kind: 'EXCEPTION', total: 2 }), section('unread', { state: 'UNAVAILABLE', total: null }),
      section('not_collected', { state: 'NOT_COLLECTED', total: null }), section('records', { kind: 'RECORD', total: 9 }), section('needs_vessel', { state: 'VESSEL_REQUIRED', total: null })] }), t, c, 'en')
    expect(items.map(i => [i.id, i.state, i.value, i.tone])).toEqual([
      ['open-tasks', 'value', 'At least 5', undefined], ['open_defects', 'value', 0, 'neutral'], ['overdue_actions', 'value', 2, 'warning'],
      ['unread', 'unknown', undefined, undefined], ['not_collected', 'no-data', undefined, undefined]])
  })
  it('keeps an unknown open-task count unknown and shows no open-task figure on a non-queue dashboard', () => {
    const c = localizedCopy('CommandDashboard_tsx_copy').en, t = analyticsCopy.en
    expect(dashboardFigures(board({ openTasks: { value: null, partial: false } }), t, c, 'en')).toEqual([expect.objectContaining({ id: 'open-tasks', state: 'unknown' })])
    expect(dashboardFigures(board({ screenId: 'master-dashboard', sections: [section('a', { total: 1 })] }), t, c, 'en').map(i => i.id)).toEqual(['a'])
  })
})
