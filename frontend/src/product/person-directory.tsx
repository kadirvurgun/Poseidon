import { useEffect, useSyncExternalStore } from 'react'
import type { Locale } from '../i18n'
import { personLabel } from '../lib/person-label'
import { isGuid } from './identifiers'
import { request } from './api'

// UAT5-SCREENS-20261207 (PO T20/T28/T34): who recorded, decided or reported something, by name. The server
// (GET /people/accounts) labels up to 50 account ids per read under the personnel-link and crew identity rules; a caller
// without those rights receives "Restricted" for every id, so the screen says "Adı gizli kişi". Until a label arrives, or if
// the read fails, the plain "no name" sentence with a short reference is shown. The id itself is never presented as a name.
export type AccountLabel = { displayName: string | null; nameState: string }
const states = new Set(['Visible', 'NotRecorded', 'Restricted', 'Unavailable', 'NotLinked'])
const cache = new Map<string, AccountLabel | 'pending' | 'failed'>()
const listeners = new Set<() => void>()
let version = 0, queued = new Set<string>(), timer: ReturnType<typeof setTimeout> | null = null
const notify = () => { version++; listeners.forEach(l => l()) }

/** Forget every label (used when the signed-in identity changes and by tests). */
export function resetPersonDirectory() { cache.clear(); queued = new Set(); if (timer) clearTimeout(timer); timer = null; notify() }

function decode(value: unknown): Map<string, AccountLabel> | null {
  if (!value || typeof value !== 'object' || !Array.isArray((value as { items?: unknown }).items)) return null
  const out = new Map<string, AccountLabel>()
  for (const item of (value as { items: unknown[] }).items) {
    const x = item as { accountId?: unknown; displayName?: unknown; nameState?: unknown } | null
    if (!x || !isGuid(x.accountId) || typeof x.nameState !== 'string' || !states.has(x.nameState) ||
      (x.nameState === 'Visible' ? typeof x.displayName !== 'string' || !x.displayName : x.displayName !== null)) return null
    out.set((x.accountId as string).toLowerCase(), { displayName: x.displayName as string | null, nameState: x.nameState })
  }
  return out
}

async function flush() {
  timer = null
  const ids = [...queued]; queued = new Set()
  for (let i = 0; i < ids.length; i += 50) {
    const batch = ids.slice(i, i + 50)
    let labels: Map<string, AccountLabel> | null
    try { labels = decode(await request<unknown>(`people/accounts?${batch.map(id => `id=${encodeURIComponent(id)}`).join('&')}`, new AbortController().signal)) }
    catch { labels = null }
    for (const id of batch) cache.set(id, labels?.get(id) ?? 'failed')
    notify()
  }
}

function want(ids: readonly (string | null | undefined)[]) {
  let added = false
  for (const raw of ids) {
    const id = raw?.toLowerCase()
    if (!id || !isGuid(id) || cache.has(id)) continue
    cache.set(id, 'pending'); queued.add(id); added = true
  }
  if (added && !timer) timer = setTimeout(() => void flush(), 0)
}

const subscribe = (listener: () => void) => { listeners.add(listener); return () => { listeners.delete(listener) } }
const snapshot = () => version

/** A labeller for the given account ids: name, "Siz" for `self`, "Adı gizli kişi", or "Adı tanımsız kişi · ref". */
export function usePersonLabels(ids: readonly (string | null | undefined)[], options: { self?: string | null; locale?: Locale } = {}) {
  useSyncExternalStore(subscribe, snapshot, snapshot)
  const key = ids.filter(Boolean).join(',')
  useEffect(() => want(key ? key.split(',') : []), [key])
  return (id: string | null | undefined) => {
    if (!id) return personLabel(null, { locale: options.locale })
    if (!isGuid(id)) return id // free text the record holds (for example a company's own wording), not an account id
    const label = cache.get(id.toLowerCase())
    if (label === undefined) want([id]) // a late id is fetched with the next batch; the store update re-renders
    return personLabel(label && typeof label === 'object' ? { id, ...label } : id, { self: options.self, locale: options.locale })
  }
}

/** One person by account id, as text (drop-in for a raw id or an 8-character reference). */
export function PersonRef({ id, self, locale }: { id: string | null | undefined; self?: string | null; locale?: Locale }) {
  const label = usePersonLabels([id], { self, locale })
  return <bdi data-person={id ?? undefined}>{label(id)}</bdi>
}
