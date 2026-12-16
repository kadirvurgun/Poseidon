import { describe, expect, it } from 'vitest'
import { matchAppRoute } from '../App'
import { analysisScreens } from './route-catalog'
import { aliasCoverage, aliasRoutes, builtRoutes, missingRoutes } from './route-aliases'
import { resolveAppRoute, routeEntries, settleAppRoute, vesselHref } from './route-registry'
import { tugReadinessRoute } from './TugReadinessWorkspace'
import { towageRoute } from './TowageWorkspace'
import { fieldOpsRoute } from './FieldOpsWorkspace'
import { safetyRoute } from './SafetyEventsWorkspace'
import { readSparesLocation } from './CriticalSparesWorkspace'
import { readAuditReadyLocation } from './audit-ready-api'
import { readCommandRoute } from './command-dashboard-api'
import { vesselContextHref } from './WorkspaceVesselSwitcher'

const v = 'd1a00000-0000-4000-8000-000000000001', V = v.toUpperCase()
const settle = (href: string) => settleAppRoute(href)
const pageOf = (href: string) => matchAppRoute(href.split('?')[0])
// The page a resolved address shows: the component of a screen, the picker, or "not found".
function opens(href: string) {
  const { href: final, result } = settle(href)
  if (result.kind === 'screen') return { final, page: pageOf(final) }
  if (result.kind === 'pick-vessel') return { final, page: 'RouteVesselPicker', target: result.target }
  return { final, page: 'RouteNotFound' }
}

describe('PO-UAT 241 screen IDs (U-01, U-16, U-17)', () => {
  it('lists the 241 analysis screens once each', () => {
    const ids = analysisScreens.map(([id]) => id)
    expect(ids).toHaveLength(241)
    expect(new Set(ids).size).toBe(241)
    // The 45 v6 IDs: still missing, opened by another page (alias), or given a page of their own in wave 10 (PTW 7, IDEAS-RISK 9, CONFIG-REPORTS 9).
    for (const id of Object.keys(builtRoutes)) { expect(routeEntries[id], id).toBeDefined(); expect(Object.hasOwn(missingRoutes, id) || Object.hasOwn(aliasRoutes, id), id).toBe(false) }
    expect(Object.keys(builtRoutes)).toHaveLength(30)
    expect(Object.keys(missingRoutes).length + Object.keys(aliasRoutes).length + Object.keys(builtRoutes).length).toBe(45)
    expect(Object.keys(aliasCoverage).sort()).toEqual(Object.keys(aliasRoutes).sort())
  })

  // Every ID: without a vessel, with the vessel in the path and with the vessel in the query (both URL forms).
  it.each(analysisScreens.map(([id]) => [id] as const))('%s opens one page in every address form', id => {
    const forms = [`/app/${id}`, `/app/${id}/${v}`, `/app/${id}?vessel=${v}`]
    const results = forms.map(opens)
    if (Object.hasOwn(missingRoutes, id)) {
      for (const result of results) expect(result.page).toBe('RouteNotFound')
      return
    }
    for (const result of results) {
      expect(result.page, result.final).not.toBe('RouteNotFound')
      expect(result.page, result.final).not.toBeNull()
      if (result.page === 'RouteVesselPicker') {
        // The picker leads to the page itself once a vessel is chosen.
        const chosen = opens(result.target!.replace('{vessel}', v))
        expect(chosen.page, chosen.final).not.toMatch(/RouteNotFound|RouteVesselPicker/)
        expect(chosen.page).not.toBeNull()
      }
    }
    // Pages that own their address (records, tabs) read no vessel context: a GUID in their path is a record.
    const finalId = /^\/app\/([a-z0-9-]+)/.exec(results[1].final)![1]
    const entry = routeEntries[finalId]
    if (routeEntries[id]?.form === 'none' || entry?.form === 'none') return
    // Both vessel forms reach the same address: the canonical form of the page that reads it.
    expect(results[1].final).toBe(results[2].final)
    expect(results[1].page).toBe(results[2].page)
    if (entry?.form === 'query') expect(results[1].final).toContain(`${entry.param ?? 'vessel'}=${v}`)
    if (entry?.form === 'path') expect(results[1].final).toContain(`/${finalId}/${v}`)
  })

  it('opens every page the menu, the switcher and links can name', () => {
    for (const id of Object.keys(routeEntries)) {
      const { page } = opens(`/app/${id}`)
      expect(page, id).not.toBe('RouteNotFound')
      const href = vesselHref(id, v)
      if (href) expect(opens(href).page, href).not.toMatch(/RouteNotFound|RouteVesselPicker/)
    }
  })
})

describe('workspace root (CI browser smoke regression 05.12.2026)', () => {
  it('opens the home page for the bare /app address, never "not found"', () => {
    for (const path of ['/app', '/app/']) {
      expect(resolveAppRoute(path)).toEqual({ kind: 'screen', id: '' })
      expect(matchAppRoute(path)).toBe('ProductApp')
    }
    expect(resolveAppRoute('/application')).toEqual({ kind: 'not-found', id: null })
  })
})

describe('U-16 address form table of the PO report', () => {
  it('rewrites the path form of query screens and keeps their own heading', () => {
    expect(settle(`/app/tug-command/${v}`).href).toBe(`/app/tug-command?vessel=${v}`)
    expect(settle(`/app/safety-events/${V}`).href).toBe(`/app/safety-events?vessel=${v}`)
    expect(safetyRoute(`http://local${settle(`/app/safety-events/${v}`).href}`)).toMatchObject({ vessel: v, invalid: false })
    for (const id of ['tug-readiness', 'tug-equipment-readiness', 'tug-crew-readiness'] as const) {
      const href = settle(`/app/${id}/${v}`).href
      expect(href).toBe(`/app/${id}?vessel=${v}`)
      expect(tugReadinessRoute(href)).toMatchObject({ screen: id, vessel: v, invalid: false })
      // Even an address the page refuses keeps the page's own heading (was "Atama ve çakışmalar").
      expect(tugReadinessRoute(`/app/${id}/${v}`).screen).toBe(id)
    }
    expect(towageRoute(settle(`/app/towage-risk-briefing/${v}`).href)).toMatchObject({ screen: 'towage-risk-briefing', vessel: v, invalid: false })
    expect(towageRoute(`/app/towage-risk-briefing/${v}`).screen).toBe('towage-risk-briefing')
    expect(fieldOpsRoute(settle(`/app/tug-daily-log/${v}`).href)).toMatchObject({ screen: 'tug-daily-log', vessel: v, invalid: false })
    expect(fieldOpsRoute(`/app/tug-daily-log/${v}`).screen).toBe('tug-daily-log')
  })

  it('rewrites the query form of path screens', () => {
    const spares = settle(`/app/critical-spares?vessel=${v}`).href
    expect(spares).toBe(`/app/critical-spares/${v}`)
    expect(readSparesLocation(spares, '')).toEqual({ vessel: v, tab: 'spares', invalid: false })
    const audit = settle(`/app/audit-ready?vessel=${v}`).href
    expect(audit).toBe(`/app/audit-ready/${v}`)
    expect(readAuditReadyLocation(audit, '').invalid).toBe(false)
  })

  it.each(['production-home', 'command-bridge', 'fleet-dashboard', 'vessel-dashboard', 'master-dashboard', 'chief-engineer-dashboard', 'chief-officer-dashboard',
    'my-vessel', 'tug-workspace', 'colreg-navigation', 'ship-operations', 'environmental-ops', 'voyage-live', 'watch-handover', 'arrival-readiness',
    'dangerous-goods-response', 'safety-digital-twin', 'bwm-compliance', 'loadline-control', 'seafarer-welfare', 'environmental-records', 'bulk-cargo-readiness',
    'imdg-control', 'cargo-applicability', 'psc-readiness-2026', 'statutory-readiness', 'auditor-mode', 'evidence-quality', 'cyber-control', 'cyber-readiness'])(
    '%s opens with the vessel in the path (one of the 30 routes that answered "no access")', id => {
      const { href, result } = settle(`/app/${id}/${v}`)
      expect(result.kind).toBe('screen')
      expect(href).toBe(`/app/${id}?vessel=${v}`)
      expect(readCommandRoute(href)).toMatchObject({ screen: id, vessel: v, invalid: false })
      expect(pageOf(href)).toBe('CommandDashboardWorkspace')
    })

  it('gives the switcher, a link and a typed address the same result', () => {
    for (const id of ['critical-spares', 'safety-events', 'high-risk-work', 'data-trust-center', 'tug-readiness', 'master-dashboard', 'crew-roster']) {
      const switched = vesselContextHref(`/app/${id}`, v, id.startsWith('tug-') ? 'Tug' : 'Ship')
      expect(settle(switched).href, id).toBe(switched)
      expect(settle(`/app/${id}/${v}`).href).toBe(switched)
      expect(settle(`/app/${id}?vessel=${v}`).href).toBe(switched)
    }
  })

  it('drops a vessel from pages that read their whole scope', () => {
    expect(settle(`/app/crew-dashboard/${v}`).href).toBe('/app/crew-dashboard')
    expect(settle(`/app/fleet-learning?vessel=${v}`).href).toBe('/app/fleet-learning')
  })
})

describe('U-17 / U-09 / U-11 / U-26', () => {
  it.each(['training-position-matrix', 'safe-manning', 'excel-migration'])(
    '%s without a vessel asks for the vessel and opens the screen once chosen', id => {
      expect(resolveAppRoute(`/app/${id}`)).toEqual({ kind: 'pick-vessel', id, target: `/app/${id}/{vessel}` })
      expect(opens(`/app/${id}/${v}`).page).not.toMatch(/RouteNotFound|RouteVesselPicker|ProductApp/)
    })

  it('opens the equipment and the maintenance plans on the list of every vessel, and on their vessel page with one', () => {
    for (const id of ['equipment-hierarchy', 'maintenance-plan']) {
      expect(opens(`/app/${id}`).page).toBe('TechnicalScreensWorkspace')
      expect(opens(`/app/${id}/${v}`).page).toBe('TechnicalWorkspace')
    }
  })

  it('opens the crew roster and the crew certificates on the list of every vessel, and on their vessel page with one', () => {
    for (const [id, page] of [['crew-roster', 'CrewWorkspace'], ['crew-certificates', 'CrewComplianceWorkspace']]) {
      expect(opens(`/app/${id}`).page).toBe('CrewFleetWorkspace')
      expect(opens(`/app/${id}/${v}`).page).toBe(page)
    }
  })

  it('says "not found" for an address without a screen and never sends it to the access page', () => {
    expect(resolveAppRoute('/app/nonexistent-xyz')).toEqual({ kind: 'not-found', id: 'nonexistent-xyz' })
    expect(opens('/app/nonexistent-xyz').page).toBe('RouteNotFound')
    // Wave 10 built every v6 ID; system-branding (the last missing example) now opens its own page.
    expect(Object.keys(missingRoutes)).toHaveLength(0)
    expect(opens('/app/system-branding').page).toBe('BrandingWorkspace')
    expect(pageOf('/app/nonexistent-xyz')).toBeNull()
  })

  it('opens the seven PTW screens on one workspace, with the vessel in the query', () => {
    for (const id of ['ptw-center', 'ptw-application', 'ptw-hazard-controls', 'ptw-isolation', 'ptw-gas-check', 'ptw-approval', 'ptw-closeout'])
      expect(opens(`/app/${id}`).page).toBe('PermitToWorkWorkspace')
    expect(opens(`/app/ptw-isolation/${v}`)).toEqual({ final: `/app/ptw-isolation?vessel=${v}`, page: 'PermitToWorkWorkspace' })
  })

  it('opens the detail screen of the seven redirected IDs or a documented equivalent', () => {
    expect(opens('/app/crew-profile')).toMatchObject({ page: 'RouteVesselPicker', target: '/app/crew-roster/{vessel}' })
    expect(opens(`/app/crew-profile/${v}/${v}`)).toEqual({ final: `/app/crew-roster/${v}/crew-profile/${v}`, page: 'CrewWorkspace' })
    expect(opens('/app/vessel-compliance-passport')).toMatchObject({ page: 'RouteVesselPicker', target: '/app/fleet/{vessel}/passport' })
    expect(opens(`/app/vessel-compliance-passport/${v}`)).toEqual({ final: `/app/fleet/${v}/passport`, page: 'ProductApp' })
    expect(opens(`/app/work-order-detail/${v}/${v}`)).toEqual({ final: `/app/work-order-center/${v}?id=${v}`, page: 'WorkOrderWorkspace' })
    expect(opens(`/app/technical-requisition/${v}`)).toEqual({ final: `/app/critical-spares/${v}?tab=requisitions`, page: 'CriticalSparesWorkspace' })
    expect(opens('/app/evidence-graph').page).toBe('RegulatoryScreensWorkspace')
    expect(opens('/app/commercial-packages').page).toBe('CommandDashboardWorkspace')
    expect(opens('/app/seven-minute-demo').page).toBe('ShipDemoJourney')
  })

  it('opens the job board instead of an empty job detail', () => {
    expect(settle(`/app/tug-job-detail?vessel=${v}`).href).toBe(`/app/tug-job-board?vessel=${v}`)
    expect(resolveAppRoute(`/app/tug-job-detail/${v}`, `?vessel=${v}`)).toEqual({ kind: 'screen', id: 'tug-job-detail' })
  })

  it('opens the existing page of the U-01 equivalents with the right record', () => {
    expect(settle(`/app/near-miss-detail/${v}/${v}`).href).toBe(`/app/safety-events?vessel=${v}&event=${v}`)
    expect(settle(`/app/safety-observation?vessel=${v}`).href).toBe(`/app/safety-events?vessel=${v}&new=1`)
    expect(settle(`/app/audit-log/${v}`).href).toBe(`/app/audit?vesselId=${v}`)
    // Employment history is the person card: with a person it opens that person's card.
    expect(settle('/app/employment-history').href).toBe('/app/people-workspace')
    expect(settle(`/app/employment-history/${v}`).href).toBe(`/app/people-workspace/${v}`)
    expect(settle(`/app/employment-history?person=${v}`).href).toBe(`/app/people-workspace/${v}`)
    expect(aliasCoverage['employment-history']).toBe('FULL')
  })

  it('opens reward and incentive on its own page (REWARD-INCENTIVE-20261207)', () => {
    expect(opens('/app/reward-and-incentive').page).toBe('RewardWorkspace')
    expect(Object.hasOwn(aliasRoutes, 'reward-and-incentive')).toBe(false)
    expect(Object.hasOwn(aliasCoverage, 'reward-and-incentive')).toBe(false)
    expect(builtRoutes['reward-and-incentive']).toBe('Takdir')
    expect(opens('/app/reward-and-incentive?tab=ledger')).toMatchObject({ page: 'RewardWorkspace' })
  })

  it('opens the four HR screens built on 07.12.2026 on their own page', () => {
    for (const id of ['position-definitions', 'training-plan', 'crew-qualification-review', 'crew-hr-dashboard']) {
      expect(opens(`/app/${id}`).page, id).toBe('HrTalentWorkspace')
      expect(Object.hasOwn(aliasRoutes, id), id).toBe(false)
      expect(builtRoutes[id], id).toBe('İK')
    }
    // The training plan reads an optional ?vessel= (matrix gaps of that vessel); the vessel in the path is moved there.
    expect(opens(`/app/training-plan/${v}`)).toEqual({ final: `/app/training-plan?vessel=${v}`, page: 'HrTalentWorkspace' })
    expect(settle(`/app/crew-hr-dashboard/${v}`).href).toBe('/app/crew-hr-dashboard')
  })
})
