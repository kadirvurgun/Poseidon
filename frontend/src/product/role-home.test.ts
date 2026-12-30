import { describe, expect, it } from 'vitest'
import { dashboardKeys, dashboardRedirect, roleHome, withoutOtherDashboards } from './role-home'

// QA-048 (UAT 29.12.2026): one home page per person instead of ~15 dashboards in the Bugün tab row.
const d = (...keys: string[]) => keys.map(key => ({ key, href: '/app/' + key }))
const vessel = '30000000-0000-0000-0000-000000000003'

describe('role home (QA-048)', () => {
  it('knows the dashboards of Bugün and leaves the assistant and the inbox out', () => {
    for (const key of ['today', 'production-home', 'command-center', 'command-bridge', 'decision-center', 'master-dashboard', 'dpa-dashboard', 'admin-dashboard', 'masters-command'])
      expect(dashboardKeys.has(key), key).toBe(true)
    for (const key of ['poseidon-copilot', 'mobile-task-center', 'fleet', 'tug-job-board']) expect(dashboardKeys.has(key), key).toBe(false)
  })

  it('takes the role default page when it is a granted dashboard, else Bugün, else the first granted dashboard', () => {
    expect(roleHome(d('today', 'command-center', 'master-dashboard'), '/app/master-dashboard')?.key).toBe('master-dashboard')
    // A role default page outside Bugün (the tug master's job board) is no dashboard: Bugün stays the home page.
    expect(roleHome(d('today', 'tug-job-board'), '/app/tug-job-board')?.key).toBe('today')
    expect(roleHome(d('today', 'command-center'), '/app/master-dashboard')?.key).toBe('today')
    expect(roleHome(d('command-center', 'fleet'), null)?.key).toBe('command-center')
    expect(roleHome(d('fleet'), null)).toBeNull()
  })

  it('keeps only the home page among the dashboards and every other destination', () => {
    const items = d('today', 'command-center', 'decision-center', 'master-dashboard', 'fleet', 'mobile-task-center', 'poseidon-copilot')
    expect(withoutOtherDashboards(items, { key: 'master-dashboard', href: '/app/master-dashboard' }).map(i => i.key)).toEqual(['master-dashboard', 'fleet', 'mobile-task-center', 'poseidon-copilot'])
    expect(withoutOtherDashboards(items, null)).toEqual(items)
  })

  it('moves old dashboard addresses to the home page and keeps a vessel only where the home page takes one', () => {
    const master = { key: 'master-dashboard', href: '/app/master-dashboard' }, today = { key: 'today', href: '/app/today' }
    expect(dashboardRedirect('/app/command-center', '', master)).toBe('/app/master-dashboard')
    expect(dashboardRedirect('/app/today', `?vessel=${vessel.toUpperCase()}`, master)).toBe(`/app/master-dashboard?vessel=${vessel}`)
    expect(dashboardRedirect('/app/command-bridge', `?vessel=${vessel}`, today)).toBe('/app/today')
    expect(dashboardRedirect('/app/today', '?vessel=not-a-guid', master)).toBe('/app/master-dashboard')
    for (const path of ['/app/master-dashboard', '/app', '/app/audit', '/app/mobile-task-center', '/app/command-center/x'])
      expect(dashboardRedirect(path, '', master), path).toBeNull()
    expect(dashboardRedirect('/app/command-center', '', null)).toBeNull()
  })
})
