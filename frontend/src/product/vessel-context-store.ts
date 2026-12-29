import { useSyncExternalStore } from 'react'
import { isGuid } from './identifiers'

// QA-006 (UAT 29.12.2026): the vessel chosen in the top bar stays the working vessel of this tab while the session lasts, also on
// pages whose address carries no vessel (every menu link). It is only a preference of this tab (sessionStorage): every page and
// the context bar still ask the server, and a stored vessel the server no longer grants (403/404) is forgotten, never shown.
// One entry only, bound to its tenant and actor: another person in this tab never sees the previous person's vessel.
const KEY = 'poseidon.vessel-context.v1'
const EVENT = 'poseidon:vessel-context'
export type VesselKindValue = 'Ship' | 'Tug' | null
export type RememberedVessel = Readonly<{ vessel: string; kind: VesselKindValue }>
type Stored = { owner: string; vessel: string; kind: VesselKindValue }
let activeOwner: string | null = null

const ownerOf = (tenant: string | null | undefined, actor: string | null | undefined) => tenant && actor ? `${tenant}:${actor}` : null
function read(): Stored | null {
  try {
    const raw = window.sessionStorage.getItem(KEY)
    if (!raw) return null
    const value = JSON.parse(raw) as Partial<Stored>
    if (typeof value.owner !== 'string' || typeof value.vessel !== 'string' || !isGuid(value.vessel)) return null
    return { owner: value.owner, vessel: value.vessel.toLowerCase(), kind: value.kind === 'Ship' || value.kind === 'Tug' ? value.kind : null }
  } catch { return null }
}
let cache: { raw: string | null; value: Stored | null } = { raw: null, value: null }
function snapshot(): Stored | null {
  let raw: string | null
  try { raw = window.sessionStorage.getItem(KEY) } catch { raw = null }
  if (raw !== cache.raw) cache = { raw, value: read() }
  return cache.value
}
const changed = () => window.dispatchEvent(new CustomEvent(EVENT))

/** The working vessel of this tab for this tenant and actor, or null. */
export function rememberedVessel(tenant: string | null | undefined, actor: string | null | undefined): RememberedVessel | null {
  const owner = ownerOf(tenant, actor), stored = snapshot()
  return owner && stored?.owner === owner ? { vessel: stored.vessel, kind: stored.kind } : null
}
/** Called only with a vessel the server has just granted to this reader (the context bar's verified answer). */
export function rememberVessel(tenant: string, actor: string, vessel: string, kind: VesselKindValue) {
  const owner = ownerOf(tenant, actor)
  if (!owner || !isGuid(vessel)) return
  const current = snapshot()
  if (current?.owner === owner && current.vessel === vessel.toLowerCase() && current.kind === kind) return
  try { window.sessionStorage.setItem(KEY, JSON.stringify({ owner, vessel: vessel.toLowerCase(), kind })) } catch { return }
  changed()
}
/** Forgets the stored vessel (all of it, or only when it is the given one). */
export function forgetVessel(vessel?: string) {
  const current = snapshot()
  if (!current || vessel && current.vessel !== vessel.toLowerCase()) return
  try { window.sessionStorage.removeItem(KEY) } catch { /* storage unavailable: nothing was kept */ }
  changed()
}
/** The signed-in reader of the chrome; a stored vessel of anybody else is dropped. */
export function setVesselOwner(tenant: string | null | undefined, actor: string | null | undefined) {
  activeOwner = ownerOf(tenant, actor)
  const current = snapshot()
  if (current && current.owner !== activeOwner) forgetVessel()
}
/** The working vessel of the signed-in reader, for components that have no session of their own (New of a grid). */
export function activeVessel(): RememberedVessel | null {
  const stored = snapshot()
  return activeOwner && stored?.owner === activeOwner ? { vessel: stored.vessel, kind: stored.kind } : null
}
function subscribe(listener: () => void) {
  const storage = (event: StorageEvent) => { if (event.key === null || event.key === KEY) listener() }
  window.addEventListener(EVENT, listener); window.addEventListener('storage', storage)
  return () => { window.removeEventListener(EVENT, listener); window.removeEventListener('storage', storage) }
}
/** The working vessel of this reader, re-rendering when it changes. */
export function useRememberedVessel(tenant: string | null | undefined, actor: string | null | undefined): RememberedVessel | null {
  const stored = useSyncExternalStore(subscribe, snapshot, () => null)
  const owner = ownerOf(tenant, actor)
  return owner && stored?.owner === owner ? stored : null
}
