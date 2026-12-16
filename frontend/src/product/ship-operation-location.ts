import { useCallback, useEffect, useRef, useState } from 'react'
import { isGuid } from './identifiers'
import { shipOpsScreen, type ShipOpsKind } from './ship-operation-fields'
import type { ShipOpsOriginSelector } from './ship-operation-origin'
import { isListKey, readListState, writeListState, type ListState } from './operation-record-route'
// UX-OPS-GRID: ?id= opens the record to read, &edit=1 its form, &remove=1 its cancel form; the grid query and list=all lead back to the list it was opened from.
export type ShipOpsLocation = { kind: ShipOpsKind; vessel: string | null; id: string | null; offset: number; origin?: ShipOpsOriginSelector; create?: boolean; edit?: boolean; remove?: boolean; invalid?: boolean } & ListState
export function readShipOpsLocation(path = window.location.pathname + window.location.search): ShipOpsLocation {
  const invalid: ShipOpsLocation = { kind: 'Fuel', vessel: null, id: null, offset: 0, invalid: true }
  const [pathname, query = '', extra] = path.split('?'), match = /^\/app\/(fuel-bunker-log|port-activity-sof)(?:\/([0-9a-f-]{36}))?\/?$/.exec(pathname)
  if (!match || extra !== undefined) return invalid
  const kind = match[1] === 'fuel-bunker-log' ? 'Fuel' : 'Port', vessel = match[2] ?? null, params = new URLSearchParams(query), id = params.get('id'), offset = params.get('offset') ?? '0'
  const originKind = params.get('originKind'), originId = params.get('originId'), revision = params.get('originRevision'), hasOrigin = originKind !== null || originId !== null || revision !== null
  if (vessel !== null && !isGuid(vessel) || id !== null && (!vessel || !isGuid(id)) || !/^(?:0|[1-9][0-9]*)$/.test(offset) || Number(offset) > 100000 || id !== null && Number(offset) !== 0 || [...params.keys()].some(key => !['id', 'offset', 'originKind', 'originId', 'originRevision', 'new', 'edit', 'remove'].includes(key) && !isListKey(key) || params.getAll(key).length !== 1)) return invalid
  if (hasOrigin && (!vessel || id !== null || Number(offset) !== 0 || !(originKind === 'Noon' || kind === 'Fuel' && originKind === 'Engine') || !isGuid(originId) || revision === null || !/^[1-9][0-9]*$/.test(revision) || !Number.isSafeInteger(Number(revision)))) return invalid
  // OP-05: ?new=1 on one Ship opens its empty form (the all-vessel grid asks for the Ship first).
  const create = params.get('new'), edit = params.get('edit'), remove = params.get('remove'), list = params.get('list')
  if (edit !== null && (edit !== '1' || id === null) || remove !== null && (remove !== '1' || id === null || edit !== null) || list !== null && (list !== 'all' || id === null && create === null)) return invalid
  if (create !== null && (create !== '1' || !vessel || id !== null || hasOrigin || Number(offset) !== 0)) return invalid
  return { kind, vessel, id, offset: Number(offset), ...(create ? { create: true } : {}), ...(edit ? { edit: true } : {}), ...(remove ? { remove: true } : {}), ...readListState(params), ...(hasOrigin ? { origin: { kind: originKind as 'Noon' | 'Engine', id: originId!, revision: Number(revision) } } : {}) }
}
export function shipOpsLocationPath(route: ShipOpsLocation) {
  const params = new URLSearchParams()
  if (route.id) params.set('id', route.id)
  if (route.offset) params.set('offset', String(route.offset))
  if (route.create) params.set('new', '1')
  if (route.id && route.edit) params.set('edit', '1'); else if (route.id && route.remove) params.set('remove', '1')
  writeListState(params, route)
  if (route.origin) { params.set('originKind', route.origin.kind); params.set('originId', route.origin.id); params.set('originRevision', String(route.origin.revision)) }
  return '/app/' + shipOpsScreen(route.kind) + (route.vessel ? '/' + route.vessel : '') + (params.size ? '?' + params : '')
}
// History entries contain an index only, never form values, identity or grants.
export function useShipOpsLocation(guard: (action: () => void) => void, onMove: () => void) {
  const [route, setRoute] = useState(() => readShipOpsLocation())
  const current = useRef({ index: Number(window.history.state?.poseidonIndex ?? 0), url: window.location.href }), callbacks = useRef({ guard, onMove })
  useEffect(() => { callbacks.current = { guard, onMove } })
  useEffect(() => {
    window.history.replaceState({ poseidonIndex: current.current.index }, '', window.location.href)
    let restoring = false, committed = false, pending: { delta: number } | null = null
    const pop = () => {
      if (restoring) { if (window.location.href !== current.current.url) return; restoring = false; const target = pending; pending = null; if (target) callbacks.current.guard(() => { committed = true; window.history.go(target.delta) }); return }
      const index = Number(window.history.state?.poseidonIndex ?? current.current.index - 1), delta = index - current.current.index
      if (committed) { committed = false; current.current = { index, url: window.location.href }; callbacks.current.onMove(); setRoute(readShipOpsLocation()); return }
      if (!delta) return
      pending = { delta }; restoring = true; window.history.go(-delta)
    }
    window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop)
  }, [])
  const move = useCallback((next: ShipOpsLocation, replace = false) => {
    const path = shipOpsLocationPath(next)
    if (window.location.pathname + window.location.search !== path) { const index = current.current.index + (replace ? 0 : 1); window.history[replace ? 'replaceState' : 'pushState']({ poseidonIndex: index }, '', path); current.current = { index, url: window.location.href } }
    setRoute(next)
  }, [])
  return { route, move }
}
