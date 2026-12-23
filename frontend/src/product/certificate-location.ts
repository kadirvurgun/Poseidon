import { useCallback, useEffect, useRef, useState } from 'react'
import { isGuid } from './identifiers'
import { temporalStates, type CertificateScope, type CertificateTemporalState } from './certificates-api'
import { isListKey, readListState, writeListState, type ListState } from './operation-record-route'
// UX-SAFETY-GRID: `id` opens the read-only record (`new`: the empty certificate form), `mode` its edit form or the cancel step of a renewal. The
// grid keeps its query in the same address, and `list=all` says that the record was opened from the list of every vessel.
export type CertificateLocation = { page: 'center' | 'renewal'; vessel: string | null; id: string | null; mode?: 'edit' | 'remove'; certificateId?: string; scope?: CertificateScope; temporal?: CertificateTemporalState; offset: number; list?: ListState; invalid?: boolean }
export function readCertificateLocation(path = window.location.pathname + window.location.search): CertificateLocation {
  const invalid: CertificateLocation = { page: 'center', vessel: null, id: null, offset: 0, invalid: true }, [pathname, query = '', extra] = path.split('?')
  const match = /^\/app\/(certificate-command-center|renewal-workflow)(?:\/([0-9a-f-]{36}))?\/?$/.exec(pathname)
  if (!match || extra !== undefined) return invalid
  const page = match[1] === 'renewal-workflow' ? 'renewal' : 'center', vessel = match[2] ?? null, params = new URLSearchParams(query), id = params.get('id'), certificateId = params.get('certificateId'), scope = params.get('scope'), temporal = params.get('temporalState'), offset = params.get('offset') ?? '0', mode = params.get('mode'), list = params.get('list')
  if (vessel !== null && !isGuid(vessel) || (id !== null || certificateId !== null) && !vessel || id !== null && !isGuid(id) && (id !== 'new' || page !== 'center') || certificateId !== null && (!isGuid(certificateId) || page !== 'renewal' || id !== null) || scope !== null && (page !== 'center' || id !== null || !['Vessel', 'Crew', 'All'].includes(scope)) || temporal !== null && (page !== 'center' || id !== null || !temporalStates.some(state => state === temporal)) || !/^(?:0|[1-9][0-9]*)$/.test(offset) || Number(offset) > 100000 || (id !== null || certificateId !== null) && Number(offset) !== 0 ||
    mode !== null && (id === null || id === 'new' || mode !== 'edit' && (mode !== 'remove' || page !== 'renewal')) || list !== null && (list !== 'all' || id === null && certificateId === null) ||
    [...params.keys()].some(key => !['id', 'certificateId', 'scope', 'temporalState', 'offset', 'mode'].includes(key) && !isListKey(key) || params.getAll(key).length !== 1)) return invalid
  const kept = readListState(params)
  return { page, vessel, id, offset: Number(offset), ...(mode ? { mode: mode as 'edit' | 'remove' } : {}), ...(certificateId ? { certificateId } : {}), ...(scope ? { scope: scope as CertificateScope } : {}), ...(temporal ? { temporal: temporal as CertificateTemporalState } : {}), ...(kept.grid || kept.all ? { list: kept } : {}) }
}
export function certificateLocationPath(route: CertificateLocation): string {
  const params = new URLSearchParams()
  if (route.id) params.set('id', route.id)
  if (route.mode) params.set('mode', route.mode)
  if (route.certificateId) params.set('certificateId', route.certificateId)
  if (route.scope) params.set('scope', route.scope)
  if (route.temporal) params.set('temporalState', route.temporal)
  if (route.offset) params.set('offset', String(route.offset))
  if (route.list) writeListState(params, route.list)
  return `/app/${route.page === 'center' ? 'certificate-command-center' : 'renewal-workflow'}${route.vessel ? `/${route.vessel}` : ''}${params.size ? `?${params}` : ''}`
}
/** The list a record was opened from: of every vessel, or of its own vessel, with the query of the grid. */
export const certificateListPath = (route: CertificateLocation) => certificateLocationPath({ page: route.page, vessel: route.list?.all ? null : route.vessel, id: null, offset: 0, ...(route.list?.grid ? { list: { grid: route.list.grid } } : {}) })
// An older link names the calendar state by itself; the grid holds it as its column filter.
function startLocation(): CertificateLocation {
  const route = readCertificateLocation()
  if (!route.temporal || route.scope && route.scope !== 'Vessel') return route
  const grid = new URLSearchParams(route.list?.grid); grid.set('f.calendar', route.temporal)
  const next = { ...route, temporal: undefined, scope: undefined, offset: 0, list: { ...route.list, grid: grid.toString() } }
  window.history.replaceState(window.history.state, '', certificateLocationPath(next))
  return next
}
// Entries carry only an index, never tenant/account data or form contents. Nothing is persisted in storage.
export function useCertificateLocation(guard: (action: () => void) => void, onMove: () => void) {
  const [route, setRoute] = useState(startLocation)
  const current = useRef({ index: Number(window.history.state?.poseidonIndex ?? 0) })
  const callbacks = useRef({ guard, onMove })
  useEffect(() => { callbacks.current = { guard, onMove } })
  useEffect(() => {
    window.history.replaceState({ poseidonIndex: current.current.index }, '', window.location.href)
    let restoring = false
    let committed = false
    let pending: { delta: number } | null = null
    const pop = () => {
      if (restoring) {
        // The grid rewrites the query of its own entry, so an entry is known by its index.
        if (Number(window.history.state?.poseidonIndex ?? -1) !== current.current.index) return
        restoring = false
        const target = pending
        pending = null
        if (target) callbacks.current.guard(() => { committed = true; window.history.go(target.delta) })
        return
      }
      const index = Number(window.history.state?.poseidonIndex ?? current.current.index - 1)
      const delta = index - current.current.index
      if (committed) {
        committed = false
        current.current = { index }
        callbacks.current.onMove(); setRoute(readCertificateLocation(window.location.pathname + window.location.search)); return
      }
      if (!delta) return
      pending = { delta }
      restoring = true
      window.history.go(-delta)
    }
    window.addEventListener('popstate', pop)
    return () => window.removeEventListener('popstate', pop)
  }, [])
  const move = useCallback((next: CertificateLocation, replace = false) => {
    const url = certificateLocationPath(next)
    if (window.location.pathname + window.location.search !== url) {
      const index = current.current.index + (replace ? 0 : 1)
      window.history[replace ? 'replaceState' : 'pushState']({ poseidonIndex: index }, '', url)
      current.current = { index }
    }
    setRoute(next)
  }, [])
  return { route, move }
}
