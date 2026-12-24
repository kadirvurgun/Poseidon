import { readFileSync } from 'node:fs'
import { webcrypto } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { runInNewContext } from 'node:vm'
import { describe, expect, it, vi } from 'vitest'
import { versionOfflineShell, type StaticArtifact } from './offline-shell-build'

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): service worker unit test for language-aware caching. The worker precaches the shell
// with TR/EN, caches only the selected language (message from the page, or the saved preference on install of a later build),
// serves language chunks cache-first with the integrity check, and drops them with the obsolete build cache.
const template = readFileSync(fileURLToPath(import.meta.url).replace(/scripts[\\/]offline-shell-locale\.test\.ts$/, 'public/offline-shell.js'), 'utf8')
const shell: StaticArtifact[] = [
  { fileName: 'index.html', bytes: '<!doctype html><div id="root"></div>' },
  { fileName: 'assets/index-a1.js', bytes: 'export const app = 1' },
  { fileName: 'assets/messages-base-b2.js', bytes: 'export const tr = {}, en = {}' },
  { fileName: 'assets/help-tr-c3.js', bytes: 'export default { tr: 1 }' },
]
const languages: StaticArtifact[] = [
  { fileName: 'assets/de-d4.js', bytes: 'export default { de: 1 }', locale: 'de' },
  { fileName: 'assets/help-de-e5.js', bytes: 'export default { helpDe: 1 }', locale: 'de' },
  { fileName: 'assets/fr-f6.js', bytes: 'export default { fr: 1 }', locale: 'fr' },
]
const preference = 'poseidon.offline.preference'
const portableCrypto = { subtle: { digest: (algorithm: string, data: ArrayBuffer) => webcrypto.subtle.digest(algorithm, new Uint8Array(new Uint8Array(data))) } }
type Listener = (event: Record<string, unknown>) => void

function worker(artifacts = [...shell, ...languages], stores = new Map<string, Map<string, Response>>()) {
  const source = versionOfflineShell(template, artifacts)
  const buildCache = `poseidon.offline.static.${JSON.parse(source.match(/const build = ("[a-f0-9]+")/)![1])}`
  const listeners = new Map<string, Listener>()
  const network = new Map(artifacts.map(x => [`/${x.fileName}`, String(x.bytes)]))
  const fetcher = vi.fn(async (input: string | { url: string }) => {
    const path = typeof input === 'string' ? input : new URL(input.url).pathname
    const body = network.get(path)
    if (body === undefined) throw new Error('network_unavailable')
    return new Response(body)
  })
  const open = vi.fn(async (name: string) => {
    if (!stores.has(name)) stores.set(name, new Map())
    const store = stores.get(name)!
    return { put: async (path: string, response: Response) => { store.set(path, response.clone()) },
      match: async (path: string) => store.get(path)?.clone(), delete: async (path: string) => store.delete(path) }
  })
  runInNewContext(source, {
    self: { location: { origin: 'https://poseidon.test' }, addEventListener: (name: string, callback: Listener) => listeners.set(name, callback) },
    caches: { open, keys: async () => [...stores.keys()], delete: async (name: string) => stores.delete(name) },
    fetch: fetcher, URL, crypto: portableCrypto, Uint8Array, Response,
  })
  const lifecycle = (name: string) => { let pending: Promise<unknown> | undefined; listeners.get(name)!({ waitUntil: (p: Promise<unknown>) => { pending = p } }); return pending! }
  async function message(data: unknown, origin = 'https://poseidon.test') {
    let pending: Promise<unknown> | undefined
    const replies: unknown[] = []
    listeners.get('message')!({ data, origin, ports: [{ postMessage: (value: unknown) => replies.push(value) }], waitUntil: (p: Promise<unknown>) => { pending = p } })
    if (pending) await pending
    return { handled: pending !== undefined, replies }
  }
  function request(path: string) {
    let response: Promise<Response> | undefined
    listeners.get('fetch')!({ request: { url: new URL(path, 'https://poseidon.test').href, method: 'GET', mode: 'cors' }, respondWith: (value: Promise<Response>) => { response = value } })
    return response
  }
  const cached = () => [...(stores.get(buildCache)?.keys() ?? [])].filter(key => key.startsWith('/assets/')).sort()
  return { stores, network, fetcher, buildCache, lifecycle, message, request, cached }
}

describe('offline shell worker: only the selected language is cached (OFFLINE-LOCALE-01)', () => {
  it('precaches the shell with TR/EN on first install and no other language', async () => {
    const w = worker(); await w.lifecycle('install')
    expect(w.cached()).toEqual(['/assets/help-tr-c3.js', '/assets/index-a1.js', '/assets/messages-base-b2.js'])
    expect(w.fetcher.mock.calls.map(call => call[0])).not.toContain('/assets/de-d4.js')
  })
  it('caches every chunk of the selected language on a message, integrity-checked, and drops the previous language', async () => {
    const w = worker(); await w.lifecycle('install')
    expect((await w.message({ type: 'poseidon.offline.locale', locale: 'de' })).replies).toEqual([{ type: 'poseidon.offline.locale', locale: 'de', result: 'cached' }])
    expect(w.cached()).toEqual(['/assets/de-d4.js', '/assets/help-de-e5.js', '/assets/help-tr-c3.js', '/assets/index-a1.js', '/assets/messages-base-b2.js'])
    expect(await (await w.stores.get(preference)!.get('/__poseidon_offline_locale__')!.clone()).text()).toBe('de')
    await w.message({ type: 'poseidon.offline.locale', locale: 'fr' })
    expect(w.cached()).toContain('/assets/fr-f6.js'); expect(w.cached()).not.toContain('/assets/de-d4.js'); expect(w.cached()).not.toContain('/assets/help-de-e5.js')
    expect(w.cached()).toContain('/assets/messages-base-b2.js')
  })
  it('handles quick successive changes in order, so only the last language stays cached', async () => {
    const w = worker(); await w.lifecycle('install')
    const [first, second] = await Promise.all([w.message({ type: 'poseidon.offline.locale', locale: 'de' }), w.message({ type: 'poseidon.offline.locale', locale: 'fr' })])
    expect(first.replies).toEqual([{ type: 'poseidon.offline.locale', locale: 'de', result: 'cached' }])
    expect(second.replies).toEqual([{ type: 'poseidon.offline.locale', locale: 'fr', result: 'cached' }])
    expect(w.cached().filter(path => /\/(?:help-)?(?:de|fr)-/.test(path))).toEqual(['/assets/fr-f6.js'])
    expect(await (await w.stores.get(preference)!.get('/__poseidon_offline_locale__')!.clone()).text()).toBe('fr')
  })
  it('serves another language online without keeping it in the cache', async () => {
    const w = worker(); await w.lifecycle('install'); await w.message({ type: 'poseidon.offline.locale', locale: 'de' })
    expect(await (await w.request('/assets/fr-f6.js'))!.text()).toBe('export default { fr: 1 }')
    expect(w.cached()).not.toContain('/assets/fr-f6.js')
    expect(w.cached()).toContain('/assets/de-d4.js')
  })
  it('serves a cached language chunk cache-first while disconnected', async () => {
    const w = worker(); await w.lifecycle('install'); await w.message({ type: 'poseidon.offline.locale', locale: 'de' })
    w.network.clear()
    expect(await (await w.request('/assets/de-d4.js'))!.text()).toBe('export default { de: 1 }')
    await expect(w.request('/assets/fr-f6.js')!).rejects.toThrow('network_unavailable')
  })
  it('reports unavailable (and caches nothing of it) when a language chunk fails the integrity check', async () => {
    const w = worker(); await w.lifecycle('install')
    w.network.set('/assets/help-de-e5.js', '<html>sign-in page</html>')
    expect((await w.message({ type: 'poseidon.offline.locale', locale: 'de' })).replies).toEqual([{ type: 'poseidon.offline.locale', locale: 'de', result: 'unavailable' }])
    expect(w.cached().some(path => path.includes('de-'))).toBe(false)
  })
  it('ignores malformed, foreign-origin and unrelated messages', async () => {
    const w = worker(); await w.lifecycle('install')
    for (const data of [null, 'de', { type: 'other', locale: 'de' }, { type: 'poseidon.offline.locale', locale: '../de' }, { type: 'poseidon.offline.locale', locale: 42 },
      { type: 'poseidon.offline.locale', locale: 'de\n' }]) expect((await w.message(data)).handled).toBe(false)
    expect((await w.message({ type: 'poseidon.offline.locale', locale: 'de' }, 'https://other.test')).handled).toBe(false)
    expect(w.stores.get(preference)?.has('/__poseidon_offline_locale__') ?? false).toBe(false)
  })
  it('precaches the saved language when a later build installs, and the old build cache with its language goes on activation', async () => {
    const first = worker(); await first.lifecycle('install'); await first.message({ type: 'poseidon.offline.locale', locale: 'de' })
    const changed = [{ ...shell[0], bytes: '<!doctype html><div id="root"></div><!-- v2 -->' }, ...shell.slice(1), ...languages]
    const next = worker(changed, first.stores)
    expect(next.buildCache).not.toBe(first.buildCache)
    await next.lifecycle('install')
    expect(next.cached()).toContain('/assets/de-d4.js'); expect(next.cached()).toContain('/assets/help-de-e5.js'); expect(next.cached()).not.toContain('/assets/fr-f6.js')
    await next.lifecycle('activate')
    expect(next.stores.has(first.buildCache)).toBe(false)
    expect(next.stores.has(preference)).toBe(true)
  })
  it('ignores a corrupted saved preference on install', async () => {
    const stores = new Map([[preference, new Map([['/__poseidon_offline_locale__', new Response('<script>')]])]])
    const w = worker(undefined, stores); await w.lifecycle('install')
    expect(w.cached()).toEqual(['/assets/help-tr-c3.js', '/assets/index-a1.js', '/assets/messages-base-b2.js'])
  })
})
