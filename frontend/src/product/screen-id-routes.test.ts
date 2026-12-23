import { describe, expect, it } from 'vitest'
import { readSparesLocation } from './CriticalSparesWorkspace'
import { readDepartureRoute } from './DepartureReadinessWorkspace'
import { safetyRoute } from './SafetyEventsWorkspace'
import { readRegulatoryRoute } from './regulatory-screens-api'
import { screenIdTarget } from './screen-id-routes'
import { readWorkOrderLocation } from './work-order-location'

const v = 'd1a00000-0000-4000-8000-000000000001', r = 'd1a00000-0000-4000-8000-000000000002'
const go = (path: string) => { const [pathname, search = ''] = path.split('?'); return screenIdTarget(pathname, search && '?' + search)! }

describe('13.05 Screen IDs that open an existing page', () => {
  it('opens the page, vessel or record that already delivers the screen', () => {
    expect(go('/app/poseidon-today')).toBe('/app/today')
    expect(go(`/app/poseidon-today/${v}`)).toBe(`/app/today/${v}`)
    expect(go(`/app/fleet-vessels/${v}/profile`)).toBe(`/app/fleet/${v}/profile`)
    expect(go(`/app/vessel-compliance-passport/${v}`)).toBe(`/app/fleet/${v}/passport`)
    expect(go('/app/vessel-compliance-passport')).toBe('/app/fleet')
    expect(go(`/app/crew-profile/${v}/${r}`)).toBe(`/app/crew-roster/${v}/crew-profile/${r}`)
    expect(go(`/app/crew-profile/${v}`)).toBe(`/app/crew-roster/${v}`)
    expect(go('/app/crew-profile')).toBe('/app/fleet')
  })

  it('hands every parameter to the strict reader of the target page', () => {
    expect(readWorkOrderLocation(go(`/app/work-order-detail/${v}/${r}`))).toMatchObject({ vessel: v, id: r })
    expect(readWorkOrderLocation(go('/app/work-order-detail'))).toMatchObject({ vessel: null, id: null })
    expect(readWorkOrderLocation(go('/app/work-order-detail/x/y')).invalid).toBe(true)
    expect(readDepartureRoute(go(`/app/departure-readiness/${v}?from=2026-12-01&to=2026-12-02`))).toMatchObject({ vessel: v, invalid: false })
    expect(readDepartureRoute(go(`/app/departure-readiness/${v}?from=x`)).invalid).toBe(true)
    expect(safetyRoute(go(`/app/events-learning?vessel=${v}&event=${r}`))).toMatchObject({ vessel: v, event: r, invalid: false })
    expect(safetyRoute(go('/app/events-learning?cause=x')).invalid).toBe(true)
    const trace = new URL(go(`/app/evidence-graph?vessel=${v}`), 'http://local')
    expect(trace.search).toBe(`?vessel=${v}`); expect(readRegulatoryRoute(trace.pathname).screen).toBe('regulatory-trace')
    const spares = new URL(go(`/app/technical-requisition/${v}`), 'http://local')
    expect(readSparesLocation(spares.pathname, spares.search)).toEqual({ vessel: v, tab: 'requisitions', invalid: false })
  })

  it('opens the measured value page for packages and the synthetic ship journey for the demo', () => {
    expect(go('/app/commercial-packages')).toBe('/app/customer-value'); expect(go('/app/seven-minute-demo')).toBe('/app/ship-demo')
  })

  it('leaves every other address alone', () => {
    for (const path of ['/app/today', '/app/crew-competence', '/app', '/agents', '/app/toString']) expect(screenIdTarget(path)).toBeNull()
  })
})
