import { isGuid } from './identifiers'

// SCREENS-REMAINING-A: 13.05 Screen IDs whose screen is an existing page with another address. The address is rewritten to
// that page, so there is one page, one read and one write path. The page itself refuses a wrong parameter.
const same: Record<string, string> = {
  'poseidon-today': '/app/today', 'fleet-vessels': '/app/fleet', 'departure-readiness': '/app/departure-signoff', 'events-learning': '/app/safety-events',
  // 58.02 CK-T16: the evidence graph is opened on the regulatory trace; there is no second graph.
  'evidence-graph': '/app/regulatory-trace',
  // SCREENS-REMAINING-B: no package or price is approved, so the measured value page names the missing catalogue; the demo is the existing synthetic journey.
  'commercial-packages': '/app/customer-value', 'seven-minute-demo': '/app/ship-demo',
}
// Detail screens (13.05 "Menüde: Hayır"). Without a record the list that holds the record is opened.
export function screenIdTarget(pathname: string, search = ''): string | null {
  const [, id, rest = ''] = /^\/app\/([a-z-]+)((?:\/[^/]+)*)\/?$/.exec(pathname) ?? []
  if (!id) return null
  if (Object.hasOwn(same, id)) return same[id] + rest + search
  const parts = rest.split('/').slice(1), [vessel, record] = parts, valid = parts.length <= 2 && parts.every(isGuid)
  if (id === 'vessel-compliance-passport') return '/app/fleet' + (vessel ? `${rest}/passport` : '') + search
  if (id === 'crew-profile') return vessel ? valid && record ? `/app/crew-roster/${vessel}/crew-profile/${record}${search}` : `/app/crew-roster${rest}${search}` : '/app/fleet' + search
  if (id === 'work-order-detail') return valid && record && !search ? `/app/work-order-center/${vessel}?id=${record}` : `/app/work-order-center${rest}${search}`
  if (id === 'technical-requisition') return `/app/critical-spares${rest}${search || '?tab=requisitions'}`
  return null
}
