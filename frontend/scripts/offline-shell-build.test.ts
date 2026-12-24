import { readFileSync } from 'node:fs'
import { webcrypto } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { runInNewContext } from 'node:vm'
import { describe, expect, it, vi } from 'vitest'
import { localeOfChunk, offlineShellTotalBudget, versionOfflineShell, type StaticArtifact } from './offline-shell-build'

const template = readFileSync(fileURLToPath(import.meta.url).replace(/scripts[\\/]offline-shell-build\.test\.ts$/, 'public/offline-shell.js'), 'utf8')
const fixtures: StaticArtifact[] = [
  { fileName: 'index.html', bytes: '<!doctype html><div id="root"></div><script src="/assets/app-a1.js"></script>' },
  { fileName: 'assets/app-a1.js', bytes: 'export const publicBuild = 1' },
  { fileName: 'assets/style-b2.css', bytes: 'body { color: black }' },
]
const source = (artifacts = fixtures) => versionOfflineShell(template, artifacts)
const cacheName = (worker: string) => `poseidon.offline.static.${JSON.parse(worker.match(/const build = ("[a-f0-9]+")/)![1])}`
type WorkerEvent = { request?: { url: string; method: string; mode: string }; waitUntil: (value: Promise<unknown>) => void; respondWith: (value: Promise<Response>) => void }

// Node 22's webcrypto rejects an ArrayBuffer from another realm; copying the same bytes keeps the
// integrity check identical on Node 22 (local) and Node 26 (CI).
const portableCrypto = { subtle: { digest: (algorithm: string, data: ArrayBuffer) => webcrypto.subtle.digest(algorithm, new Uint8Array(new Uint8Array(data))) } }
function harness(worker = source(), stores = new Map<string, Map<string, Response>>()) {
  const listeners = new Map<string, (event: WorkerEvent) => void>()
  const network = new Map(fixtures.map(x => [`/${x.fileName}`, new Response(typeof x.bytes === 'string' ? x.bytes : Uint8Array.from(x.bytes).buffer)]))
  const fetcher = vi.fn(async (input: string | { url: string }, options?: unknown) => {
    void options
    const path = typeof input === 'string' ? input : new URL(input.url).pathname
    const response = network.get(path)
    if (!response) throw new Error('network_unavailable')
    return response.clone()
  })
  const cacheStorage = {
    open: vi.fn(async (name: string) => {
      if (!stores.has(name)) stores.set(name, new Map())
      const store = stores.get(name)!
      return { put: async (path: string, response: Response) => { store.set(path, response.clone()) },
        match: async (path: string) => store.get(path)?.clone() }
    }),
    keys: vi.fn(async () => [...stores.keys()]),
    delete: vi.fn(async (name: string) => stores.delete(name)),
  }
  const skipWaiting = vi.fn(), claim = vi.fn(), reload = vi.fn()
  runInNewContext(worker, {
    self: { location: { origin: 'https://poseidon.test' }, skipWaiting, clients: { claim, reload },
      addEventListener: (name: string, callback: (event: WorkerEvent) => void) => listeners.set(name, callback) },
    caches: cacheStorage, fetch: fetcher, URL, crypto: portableCrypto, Uint8Array, Response,
  })
  function lifecycle(name: string) {
    let pending: Promise<unknown> | undefined
    listeners.get(name)!({ waitUntil: value => { pending = value }, respondWith: () => { throw new Error('unexpected_response') } })
    if (!pending) throw new Error('missing_lifecycle_promise')
    return pending
  }
  function request(path: string, method = 'GET', mode = 'navigate') {
    let response: Promise<Response> | undefined
    listeners.get('fetch')!({ request: { url: new URL(path, 'https://poseidon.test').href, method, mode },
      respondWith: value => { response = value }, waitUntil: () => { throw new Error('unexpected_wait') } })
    return response
  }
  return { stores, network, fetcher, cacheStorage, lifecycle, request, skipWaiting, claim, reload }
}

describe('public offline shell build and safe update lifecycle', () => {
  it('preserves the first-paint appearance script offline and binds updates to its exact bytes', async () => {
    const appearance = { fileName: 'appearance-init.js', bytes: '/* public cosmetic bootstrap */' }
    const worker = source([...fixtures, appearance])
    const h = harness(worker)
    h.network.set('/appearance-init.js', new Response(appearance.bytes))
    await h.lifecycle('install')
    h.network.delete('/appearance-init.js')
    expect(await (await h.request('/appearance-init.js', 'GET', 'cors'))!.text()).toBe(appearance.bytes)
    expect(cacheName(source([...fixtures, { ...appearance, bytes: '/* new bootstrap */' }]))).not.toBe(cacheName(worker))
    expect(h.request('/appearance-init.js?actor=private')).toBeUndefined()
    expect(h.request('/other-preferences.js')).toBeUndefined()
  })
  // DEV-097/098/099 + DEV-033: source-authored only, NOT RUN in authoring.
  it.each(['noon-report', 'deck-daily-log', 'engine-daily-log'])('boots %s only from public shell bytes with closed resource context', async screen => {
    const h = harness(); await h.lifecycle('install')
    const id = '11111111-1111-4111-8111-111111111111', path = `/app/${screen}/${id}`
    for (const query of ['', `?id=${id}`, `?draft=${id}`]) {
      expect(await (await h.request(path + query))!.text()).toBe(fixtures[0].bytes)
      expect(h.stores.get(cacheName(source()))!.has(path + query)).toBe(false)
    }
    h.network.set(path, new Response('signed private daily navigation'))
    expect(await (await h.request(`${path}?draft=${id}`))!.text()).toBe('signed private daily navigation')
    expect(await h.stores.get(cacheName(source()))!.get('/index.html')!.clone().text()).toBe(fixtures[0].bytes)
    expect([...h.stores.get(cacheName(source()))!.keys()].some(key => key.includes(id) || key.includes('?'))).toBe(false)
    expect(h.skipWaiting).not.toHaveBeenCalled(); expect(h.claim).not.toHaveBeenCalled(); expect(h.reload).not.toHaveBeenCalled()
  })
  it.each(['noon-report', 'deck-daily-log', 'engine-daily-log'])('refuses private, duplicate and malformed %s route contexts', screen => {
    const h = harness(), id = '11111111-1111-4111-8111-111111111111', path = `/app/${screen}/${id}`
    for (const query of [`?draft=${id}&draft=${id}`, `?id=${id}&draft=${id}`, '?draft=invalid', `?draft=${id}&offset=0`,
      `?actor=${id}`, `?draft=${id}&token=private`, `?id=${id}&policy=private`]) expect(h.request(path + query)).toBeUndefined()
    for (const target of [`/app/${screen}?draft=${id}`, `/app/${screen}/bad?draft=${id}`, `/api/v1/${screen}?draft=${id}`,
      `https://other.test${path}?draft=${id}`]) expect(h.request(target)).toBeUndefined()
    expect(h.request(`${path}?draft=${id}`, 'POST')).toBeUndefined()
    expect(h.request(`${path}?draft=${id}`, 'GET', 'cors')).toBeUndefined()
    expect(h.fetcher).not.toHaveBeenCalled(); expect(h.cacheStorage.open).not.toHaveBeenCalled()
  })
  it('falls back to public bytes for exact Tug job/vessel navigation while never caching its API or query context', async () => {
    const h = harness(); await h.lifecycle('install')
    const id = '11111111-1111-4111-8111-111111111111'
    const response = await h.request(`/app/tug-job-detail/${id}?vessel=${id}`)
    expect(await response!.text()).toContain('<!doctype html>')
    for (const path of [`/api/v1/tug-jobs/${id}/plan`, `/app/tug-job-detail/${id}?vessel=${id}&vessel=${id}`,
      `/app/tug-job-detail/${id}?vessel=${id}&actor=forged`, `/app/tug-job-detail/${id}?vessel=invalid`]) expect(h.request(path)).toBeUndefined()
    expect([...h.stores.get(cacheName(source()))!.keys()].some(k => k.includes('tug') || k.includes('?'))).toBe(false)
  })
  // OFF-02 (RAD-001 AC1/AC4/AC7): record screens boot the public shell offline with closed GUID context only.
  const off02Id = '11111111-1111-4111-8111-111111111111', off02Other = '22222222-2222-4222-8222-222222222222'
  const off02Accepted = [
    `/app/work-order-center/${off02Id}`, `/app/work-order-center/${off02Id}?id=${off02Other}`,
    `/app/certificate-command-center/${off02Id}`, `/app/certificate-command-center/${off02Id}?id=${off02Other}`,
    `/app/renewal-workflow/${off02Id}?certificateId=${off02Other}`, `/app/crew-certificates/${off02Id}`,
    `/app/risk-assessment/${off02Id}?id=${off02Other}`, `/app/safety-events?vessel=${off02Id}`, `/app/safety-events?vessel=${off02Id}&event=${off02Other}`,
    `/app/tug-operations-offline?vessel=${off02Id}&job=${off02Other}`, `/app/tug-operation-history?vessel=${off02Id}`,
    `/app/ptw-center?vessel=${off02Id}`, `/app/ptw-gas-check?vessel=${off02Id}&permit=${off02Other}`]
  it.each(off02Accepted)('OFF-02 boots %s from public shell bytes when disconnected and never caches it', async path => {
    const h = harness(); await h.lifecycle('install')
    expect(await (await h.request(path))!.text()).toBe(fixtures[0].bytes)
    h.network.set(new URL(path, 'https://poseidon.test').pathname, new Response('signed private record navigation'))
    expect(await (await h.request(path))!.text()).toBe('signed private record navigation')
    const keys = [...h.stores.get(cacheName(source()))!.keys()]
    expect(keys.some(key => key.includes(off02Id) || key.includes(off02Other) || key.includes('?'))).toBe(false)
    expect(await h.stores.get(cacheName(source()))!.get('/index.html')!.clone().text()).toBe(fixtures[0].bytes)
  })
  it('OFF-02 refuses paging, filters, plan selectors, duplicates, malformed IDs and non-navigation for record screens', () => {
    const h = harness()
    for (const path of [
      `/app/work-order-center/${off02Id}?offset=50`, `/app/work-order-center/${off02Id}?planId=${off02Other}&planRevision=2`,
      `/app/work-order-center/${off02Id}?id=${off02Other}&id=${off02Other}`, `/app/work-order-center/${off02Id}?id=bad`, `/app/work-order-center?id=${off02Other}`,
      `/app/certificate-command-center/${off02Id}?scope=Crew`, `/app/renewal-workflow/${off02Id}?id=${off02Other}&certificateId=${off02Other}`,
      `/app/crew-certificates/${off02Id}?id=${off02Other}`, `/app/risk-assessment/${off02Id}?new=1`, `/app/risk-assessment/NOT-A-GUID`,
      `/app/safety-events?event=${off02Other}`, `/app/safety-events?vessel=${off02Id}&group=HSE`, `/app/safety-events?vessel=${off02Id}&id=${off02Other}`,
      `/app/tug-operations-offline?job=${off02Other}`, `/app/tug-demo-journey?vessel=${off02Id}`, `/app/ptw-center?vessel=${off02Id}&workType=HOT_WORK`,
      `/app/ptw-other?vessel=${off02Id}`, `/app/ptw-center?vessel=AAAAAAAA-AAAA-4AAA-8AAA-AAAAAAAAAAAA`, `/app/ptw-center?vessel=${off02Id}&actor=${off02Other}`,
      `/api/v1/work-orders/${off02Id}`, `https://other.test/app/work-order-center/${off02Id}`]) expect(h.request(path), path).toBeUndefined()
    expect(h.request(`/app/work-order-center/${off02Id}`, 'POST')).toBeUndefined()
    expect(h.request(`/app/safety-events?vessel=${off02Id}`, 'GET', 'cors')).toBeUndefined()
    expect(h.fetcher).not.toHaveBeenCalled(); expect(h.cacheStorage.open).not.toHaveBeenCalled()
  })
  // OFF-04 (RAD-001 AC7): the vessel's controlled-document screen (offline copy shelf) boots from public bytes only.
  it.each([`/app/document-compare/${off02Id}`, `/app/document-compare/${off02Id}/`, `/app/document-compare/${off02Id}?document=${off02Other}`])(
    'OFF-04 boots %s from public shell bytes when disconnected and never caches it', async path => {
      const h = harness(); await h.lifecycle('install')
      expect(await (await h.request(path))!.text()).toBe(fixtures[0].bytes)
      const keys = [...h.stores.get(cacheName(source()))!.keys()]
      expect(keys.some(key => key.includes(off02Id) || key.includes(off02Other) || key.includes('?') || key.includes('document-compare'))).toBe(false)
    })
  it('OFF-04 refuses the fleet picker, extra or duplicate keys, malformed IDs, API paths and non-navigation for the document screen', () => {
    const h = harness()
    for (const path of [`/app/document-compare`, `/app/document-compare?vessel=${off02Id}`, `/app/document-compare/NOT-A-GUID`,
      `/app/document-compare/${off02Id}?document=bad`, `/app/document-compare/${off02Id}?document=${off02Other}&document=${off02Other}`,
      `/app/document-compare/${off02Id}?revision=${off02Other}`, `/app/document-compare/${off02Id}?document=${off02Other}&actor=${off02Id}`,
      `/app/document-compare/${off02Id}/${off02Other}`, `/api/v1/vessels/${off02Id}/controlled-documents/offline-snapshot`,
      `/api/v1/vessels/${off02Id}/files/${off02Other}/bytes`, `https://other.test/app/document-compare/${off02Id}`]) expect(h.request(path), path).toBeUndefined()
    expect(h.request(`/app/document-compare/${off02Id}`, 'POST')).toBeUndefined()
    expect(h.request(`/app/document-compare/${off02Id}`, 'GET', 'cors')).toBeUndefined()
    expect(h.fetcher).not.toHaveBeenCalled(); expect(h.cacheStorage.open).not.toHaveBeenCalled()
  })
  it('versions the actual public bytes deterministically, independent of bundle enumeration', () => {
    expect(source([...fixtures].reverse())).toBe(source())
    expect(cacheName(source([{ ...fixtures[0], bytes: '<!doctype html>new shell' }, ...fixtures.slice(1)]))).not.toBe(cacheName(source()))
    expect(cacheName(source([fixtures[0], { ...fixtures[1], bytes: 'changed code' }, fixtures[2]]))).not.toBe(cacheName(source()))
    expect(source()).not.toContain('__POSEIDON_STATIC_')
  })
  it('excludes source maps, API/private artifacts, malformed paths and unrelated public files', () => {
    expect(source([...fixtures, { fileName: 'assets/app.js.map', bytes: 'private source' },
      { fileName: 'api/profile.json', bytes: 'private user' }, { fileName: 'assets/../auth.js', bytes: 'bad' }])).toBe(source())
    expect(() => source([fixtures[0], fixtures[0], fixtures[1]])).toThrow('offline_shell_inventory_invalid')
    expect(() => source([fixtures[0]])).toThrow('offline_shell_inventory_invalid')
    expect(() => versionOfflineShell(template.replace("'__POSEIDON_STATIC_BUILD__'", "'bad'"), fixtures)).toThrow('offline_shell_template_invalid')
    expect(() => source([fixtures[0], { fileName: 'assets/large.js', bytes: new Uint8Array(8 * 1024 * 1024 + 1) }])).toThrow('offline_shell_inventory_invalid')
    // REST-FRONTEND-20261224: back to 32 MiB for the precached shell (only the selected language is cached); per file stays 8 MiB.
    expect(offlineShellTotalBudget).toBe(32 * 1024 * 1024)
    const chunk = (n: number) => ({ fileName: `assets/part-${n}.js`, bytes: new Uint8Array(7 * 1024 * 1024) })
    expect(() => source([...fixtures, chunk(1), chunk(2), chunk(3), chunk(4)])).not.toThrow()
    expect(() => source([...fixtures, chunk(1), chunk(2), chunk(3), chunk(4), chunk(5)])).toThrow('offline_shell_inventory_invalid')
  })
  it('precaches only integrity-checked public bytes without credentials or forcing current tabs', async () => {
    const h = harness(); await h.lifecycle('install')
    expect([...h.stores.get(cacheName(source()))!.keys()].sort()).toEqual([...fixtures.map(x => `/${x.fileName}`), '/__poseidon_offline_public_builds__'].sort())
    for (const call of h.fetcher.mock.calls) expect(call[1]).toEqual({ credentials: 'omit', cache: 'no-cache', redirect: 'error' })
    expect(h.skipWaiting).not.toHaveBeenCalled(); expect(h.claim).not.toHaveBeenCalled(); expect(h.reload).not.toHaveBeenCalled()
  })
  it('rejects deployment races and sign-in HTML before replacing an existing valid shell', async () => {
    const h = harness(); h.stores.set('poseidon.offline.static.v1', new Map([['/index.html', new Response('old public shell')]]))
    h.network.set('/assets/app-a1.js', new Response('<html>private sign-in response</html>'))
    await expect(h.lifecycle('install')).rejects.toThrow('static_shell_integrity')
    // OFFLINE-LOCALE-01: install may read the language preference cache, but never opens (writes) a build cache.
    expect(h.cacheStorage.open.mock.calls.flat().filter(name => name !== 'poseidon.offline.preference')).toEqual([])
    expect(await h.stores.get('poseidon.offline.static.v1')!.get('/index.html')!.text()).toBe('old public shell')
  })
  it('cleans only obsolete owned public versions on natural activation, retaining unrelated caches', async () => {
    const h = harness()
    const old = `poseidon.offline.static.${'a'.repeat(64)}`
    for (const name of [old, 'poseidon.offline.static.v1', 'another-app', 'poseidon.offline.static.private-records']) h.stores.set(name, new Map())
    await h.lifecycle('install')
    const future = `poseidon.offline.static.${'b'.repeat(64)}`
    h.stores.set(future, new Map()) // A later install completed while this worker waited.
    const restarted = harness(source(), h.stores) // Waiting worker process was terminated.
    await restarted.lifecycle('activate')
    expect(restarted.cacheStorage.delete.mock.calls.flat().sort()).toEqual([old, 'poseidon.offline.static.v1'].sort())
    expect(h.stores.has(future)).toBe(true)
    expect(h.stores.has(cacheName(source()))).toBe(true)
    expect(h.stores.has('another-app')).toBe(true); expect(h.stores.has('poseidon.offline.static.private-records')).toBe(true)
    expect(h.claim).not.toHaveBeenCalled(); expect(h.reload).not.toHaveBeenCalled()
  })
  it('does not intercept API, evidence, auth, query, cross-origin, malformed context or mutation requests', () => {
    const h = harness()
    for (const path of ['/api/session', '/api/private/file', '/auth/callback', '/assets/app-a1.js?token=private',
      'https://other.test/assets/app-a1.js', '/app/crew-roster/------------------------------------', '/index.html', '/assets/unknown.js'])
      expect(h.request(path)).toBeUndefined()
    expect(h.request('/assets/app-a1.js', 'POST', 'cors')).toBeUndefined()
    expect(h.fetcher).not.toHaveBeenCalled(); expect(h.cacheStorage.open).not.toHaveBeenCalled()
  })
  it('boots only the cached public shell disconnected and never stores a signed navigation response', async () => {
    const h = harness(); await h.lifecycle('install')
    const path = '/app/crew-roster/30000000-0000-0000-0000-000000000001'
    expect(await (await h.request(path))!.text()).toBe(fixtures[0].bytes)
    h.network.set(path, new Response('signed personal navigation'))
    expect(await (await h.request(path))!.text()).toBe('signed personal navigation')
    expect(await h.stores.get(cacheName(source()))!.get('/index.html')!.clone().text()).toBe(fixtures[0].bytes)
    expect(h.stores.get(cacheName(source()))!.has(path)).toBe(false)
  })
  it('refuses modified assets on cache miss rather than persisting unexpected bytes', async () => {
    const h = harness(); await h.lifecycle('install')
    const cache = h.stores.get(cacheName(source()))!; cache.delete('/assets/app-a1.js')
    h.network.set('/assets/app-a1.js', new Response('unexpected payload'))
    await expect(h.request('/assets/app-a1.js', 'GET', 'cors')).rejects.toThrow('static_shell_integrity')
    expect(cache.has('/assets/app-a1.js')).toBe(false); expect(cache.has('/index.html')).toBe(true)
  })

  // REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): only TR/EN and the selected language are cached.
  it('recognises per-language catalog and help chunks, and never a base, mixed or shared chunk', () => {
    expect(localeOfChunk(['/r/frontend/src/i18n/messages/de.json', '/r/frontend/src/i18n/labels/de.json', '/r/frontend/src/i18n/presentation/de.json'])).toBe('de')
    expect(localeOfChunk(['C:\\r\\frontend\\src\\help\\content\\zh-Hans\\help-zh-Hans.ts'])).toBe('zh-Hans')
    expect(localeOfChunk(['/r/frontend/src/i18n/messages/pt-BR.json?import'])).toBe('pt-BR')
    expect(localeOfChunk(['/r/frontend/src/i18n/messages/en-GB.json'])).toBe('en-GB')
    for (const ids of [['/r/frontend/src/i18n/messages/tr.json'], ['/r/frontend/src/i18n/messages/en.json', '/r/frontend/src/help/content/en/help-en.ts'],
      ['/r/frontend/src/i18n/messages/de.json', '/r/frontend/src/i18n/messages/fr.json'], ['/r/frontend/src/i18n/messages/de.json', '/r/frontend/src/App.tsx'],
      ['/r/node_modules/i18next/dist/esm/i18next.js'], [], ['/r/frontend/src/i18n/messages/xx.json'], ['/r/frontend/src/help/content/xx/help-xx.ts'], ['/r/frontend/src/i18n/messages/../../secret.json']]) expect(localeOfChunk(ids), ids.join()).toBeNull()
  })
  it('keeps language chunks in the integrity manifest but out of the precache budget, and refuses base or oversized languages', () => {
    const big = (locale: string, n: number) => ({ fileName: `assets/${locale}-${n}.js`, bytes: new Uint8Array(7 * 1024 * 1024), locale })
    const worker = source([...fixtures, big('de', 1), big('fr', 1), big('ru', 1), big('hi', 1), big('ar', 1), big('es', 1)])
    const manifest = JSON.parse(worker.match(/const manifest = (\[.*\])\n/)![1]) as { path: string; locale?: string }[]
    expect(manifest.filter(x => x.locale).map(x => x.locale).sort()).toEqual(['ar', 'de', 'es', 'fr', 'hi', 'ru'])
    expect(manifest.find(x => x.path === '/index.html')!.locale).toBeUndefined()
    expect(() => source([...fixtures, { ...big('de', 1), locale: 'tr' }])).toThrow('offline_shell_inventory_invalid')
    expect(() => source([...fixtures, { ...big('de', 1), locale: 'not a locale' }])).toThrow('offline_shell_inventory_invalid')
    expect(() => source([...fixtures, big('de', 1), big('de', 2)])).toThrow('offline_shell_inventory_invalid')
    // The language tag is part of the versioned manifest: moving a chunk into or out of the shell changes the cache version.
    expect(cacheName(source([...fixtures, { fileName: 'assets/de-1.js', bytes: 'x' }]))).not.toBe(cacheName(source([...fixtures, { fileName: 'assets/de-1.js', bytes: 'x', locale: 'de' }])))
  })

  it('precaches the lazily loaded per-locale help guide chunks with the shell (USER-GUIDE-01 D1, UG-DOC-04)', () => {
    const help = [{ fileName: 'assets/help-tr-c3.js', bytes: 'export default {}' }, { fileName: 'assets/help-en-d4.js', bytes: 'export default {}' }]
    const worker = source([...fixtures, ...help])
    for (const path of ['/assets/help-tr-c3.js', '/assets/help-en-d4.js']) {
      expect(worker).toContain(JSON.stringify(path))
    }
    // Adding guide content changes the help chunk bytes and therefore the cache version.
    expect(cacheName(source([...fixtures, help[0], { ...help[1], bytes: 'export default { changed: 1 }' }]))).not.toBe(cacheName(worker))
  })
})
