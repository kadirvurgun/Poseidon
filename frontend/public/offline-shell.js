/* global self, caches, fetch, URL, crypto, Response */
/* Public build artifacts only. No API/auth/user/evidence response is cached. */
const build = '__POSEIDON_STATIC_BUILD__'
const manifest = '__POSEIDON_STATIC_MANIFEST__'
const shellCache = `poseidon.offline.static.${build}`
const publicMetadata = '/__poseidon_offline_public_builds__'
const ownedCache = name => /^poseidon\.offline\.static\.(?:v1|[a-f0-9]{64})$/.test(name)
const inventory = Array.isArray(manifest) ? new Map(manifest.map(x => [x.path, x])) : new Map()
// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): non-base language chunks carry a locale. Install precaches the shell (with TR + EN)
// and only the language the person selected; that choice is a public UI preference (a locale code, nothing else) kept in its own
// cache so a later build can precache the same language. Language chunks live in the versioned build cache and go with it on update.
const preferenceCache = 'poseidon.offline.preference'
const localeKey = '/__poseidon_offline_locale__'
const localeCode = /^[a-z]{2}(?:-[A-Z][A-Za-z]{1,3})?$/
const shellEntries = () => [...inventory.values()].filter(entry => !entry.locale)
const localeEntries = locale => [...inventory.values()].filter(entry => entry.locale === locale)
async function selectedLocale() {
  try {
    const response = await (await caches.open(preferenceCache)).match(localeKey)
    const value = response ? (await response.text()).trim() : ''
    return localeCode.test(value) ? value : null
  } catch { return null }
}
const uuid = '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'
const crewPath = new RegExp(`^/app/crew-roster/${uuid}(?:/crew-profile/${uuid})?$`)
const tugPath = new RegExp(`^/app/tug-job-detail/${uuid}$`)
const dailyPath = new RegExp(`^/app/(?:noon-report|deck-daily-log|engine-daily-log)/${uuid}/?$`)
const vesselId = new RegExp(`^${uuid}$`)
// OFF-02 (RAD-001 AC1/AC4/AC7): record screens whose closed context is GUIDs only. Each entry is
// [path pattern, keys that MUST appear, keys that MAY appear]; every value must be exactly one GUID.
// Paging, filters, plan selectors and any other key are refused (the online app still serves them).
const scopedRoutes = [
  [new RegExp(`^/app/work-order-center/${uuid}/?$`), [], ['id']],
  [new RegExp(`^/app/certificate-command-center/${uuid}/?$`), [], ['id']],
  [new RegExp(`^/app/renewal-workflow/${uuid}/?$`), [], ['id', 'certificateId']],
  [new RegExp(`^/app/crew-certificates/${uuid}/?$`), [], []],
  [new RegExp(`^/app/risk-assessment/${uuid}/?$`), [], ['id']],
  [/^\/app\/safety-events\/?$/, ['vessel'], ['event']],
  [/^\/app\/(?:tug-operation-history|tug-operations-offline)\/?$/, ['vessel'], ['job']],
  [/^\/app\/ptw-(?:center|application|hazard-controls|isolation|gas-check|approval|closeout)\/?$/, ['vessel'], ['permit']],
  // OFF-04 (RAD-001 AC7): controlled documents in force for one vessel (offline copy shelf + optional document).
  [new RegExp(`^/app/document-compare/${uuid}/?$`), [], ['document']],
]
function scopedNavigation(url) {
  const keys = [...url.searchParams.keys()]
  return scopedRoutes.some(([path, required, optional]) => path.test(url.pathname) &&
    required.every(key => url.searchParams.has(key)) &&
    keys.every(key => (required.includes(key) || optional.includes(key)) && url.searchParams.getAll(key).length === 1 && vesselId.test(url.searchParams.get(key))) &&
    // At most one record key besides the required context (renewal: id OR certificateId, never both).
    keys.filter(key => optional.includes(key)).length <= 1)
}
async function publicArtifact(entry) {
  const response = await fetch(entry.path, { credentials: 'omit', cache: 'no-cache', redirect: 'error' })
  if (!response.ok || response.redirected) throw new Error('static_shell_unavailable')
  const bytes = await response.clone().arrayBuffer()
  if (bytes.byteLength !== entry.size) throw new Error('static_shell_integrity')
  const sha = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), x => x.toString(16).padStart(2, '0')).join('')
  if (sha !== entry.sha256) throw new Error('static_shell_integrity')
  return response
}
self.addEventListener('install', event => event.waitUntil((async () => {
  if (!/^[a-f0-9]{64}$/.test(build) || inventory.size < 2 || inventory.size > 128 || !inventory.has('/index.html'))
    throw new Error('static_shell_build_required')
  // Snapshot predecessors before this install. A newer concurrently installing
  // build must not be mistaken for an obsolete cache during later activation.
  const predecessors = (await caches.keys()).filter(name => name !== shellCache && ownedCache(name))
  if (predecessors.length > 256) throw new Error('static_shell_cache_inventory_unavailable')
  // Validate the entire exact public build before writing any cache entry.
  // A deployment race or sign-in fallback must never replace a valid shell.
  const locale = await selectedLocale()
  const wanted = [...shellEntries(), ...(locale ? localeEntries(locale) : [])]
  const responses = await Promise.all(wanted.map(async entry => [entry.path, await publicArtifact(entry)]))
  const cache = await caches.open(shellCache)
  await Promise.all(responses.map(([path, response]) => cache.put(path, response)))
  // Public cache names only; persist across worker termination while waiting.
  await cache.put(publicMetadata, new Response(JSON.stringify(predecessors), { headers: { 'Content-Type': 'application/json' } }))
  // Default browser lifecycle waits for old controlled tabs to close. Do not
  // skipWaiting, claim existing tabs, post a reload, or touch IndexedDB/keys.
})()))
self.addEventListener('activate', event => event.waitUntil((async () => {
  // Browser activation follows old controlled clients closing naturally.
  // Delete this application's obsolete public builds only, never other caches.
  const cache = await caches.open(shellCache)
  const metadata = await cache.match(publicMetadata)
  let predecessors
  try { predecessors = metadata ? await metadata.json() : [] } catch { return }
  if (!Array.isArray(predecessors) || predecessors.length > 256 || predecessors.some(name => typeof name !== 'string' || name === shellCache || !ownedCache(name))) return
  // Cache collection is optional maintenance and cannot break a valid upgrade.
  await Promise.all(predecessors.map(name => caches.delete(name).catch(() => false)))
})()))
// The page reports the selected language (on start and on every change). The chunks of that language are fetched with the same
// integrity check and cached cache-first in this build's cache; other languages' chunks leave the cache. Only a locale code is kept.
// Messages are handled one at a time (two quick changes or two tabs), and the saved preference is read again before writing and
// before cleaning, so the language that stays cached is always the last one reported.
let localeQueue = Promise.resolve()
async function cacheLocale(locale) {
  const prefs = await caches.open(preferenceCache)
  await prefs.put(localeKey, new Response(locale, { headers: { 'Content-Type': 'text/plain' } }))
  const cache = await caches.open(shellCache)
  const missing = []
  for (const entry of localeEntries(locale)) if (!await cache.match(entry.path)) missing.push(entry)
  const responses = await Promise.all(missing.map(async entry => [entry.path, await publicArtifact(entry)]))
  const current = await selectedLocale()
  if (current === locale) await Promise.all(responses.map(([path, response]) => cache.put(path, response)))
  await Promise.all([...inventory.values()].filter(entry => entry.locale && entry.locale !== current)
    .map(entry => cache.delete(entry.path).catch(() => false)))
  return current === locale ? 'cached' : 'superseded'
}
self.addEventListener('message', event => {
  const data = event.data
  if (!data || data.type !== 'poseidon.offline.locale' || typeof data.locale !== 'string' || !localeCode.test(data.locale)) return
  if (event.origin && event.origin !== self.location.origin) return
  const port = event.ports && event.ports[0]
  const work = localeQueue.then(() => cacheLocale(data.locale)).then(result => result, () => 'unavailable')
  localeQueue = work.then(() => undefined)
  event.waitUntil(work.then(result => { if (port) port.postMessage({ type: 'poseidon.offline.locale', locale: data.locale, result }) }))
})
self.addEventListener('fetch', event => {
  const url = new URL(event.request.url)
  if (event.request.method !== 'GET' || url.origin !== self.location.origin) return
  // Scoped navigation may carry only its closed, noncredential context IDs.
  // Query values never become cache keys; the fallback is the public index only.
  const tug = event.request.mode === 'navigate' && tugPath.test(url.pathname) &&
    [...url.searchParams.keys()].length === 1 && url.searchParams.has('vessel') && vesselId.test(url.searchParams.get('vessel'))
  const dailyKeys = [...url.searchParams.keys()]
  const daily = event.request.mode === 'navigate' && dailyPath.test(url.pathname) &&
    (dailyKeys.length === 0 || dailyKeys.length === 1 && ['id', 'draft'].includes(dailyKeys[0]) &&
      vesselId.test(url.searchParams.get(dailyKeys[0])))
  const scoped = event.request.mode === 'navigate' && scopedNavigation(url)
  if (url.search && !tug && !daily && !scoped) return
  const crew = event.request.mode === 'navigate' && crewPath.test(url.pathname)
  const entry = inventory.get(url.pathname)
  if (!crew && !tug && !daily && !scoped && (!entry || url.pathname === '/index.html')) return
  event.respondWith((async () => {
    const cache = await caches.open(shellCache)
    if (crew || tug || daily || scoped) {
      try { return await fetch(event.request) }
      catch { const response = await cache.match('/index.html'); if (response) return response; throw new Error('static_shell_unavailable') }
    }
    const existing = await cache.match(url.pathname)
    if (existing) return existing
    const response = await publicArtifact(entry)
    // A language chunk is kept only for the selected language; any other language is served once without caching.
    if (!entry.locale || entry.locale === await selectedLocale()) await cache.put(url.pathname, response.clone())
    return response
  })())
})
// NP-07 web push. The message carries only its kind; the notification says "open POSEIDON" and opens the person's inbox. Nothing is cached,
// stored or synchronised here, and no record, person or decision is named.
const pushKinds = ['INBOX', 'DUE_NOTICE']
const pushInbox = '/app/approval-inbox'
const pushWords = {
  tr: { INBOX: 'Gelen kutunuzda yeni bir iş var. Görmek için POSEIDON\'u açın.', DUE_NOTICE: 'Süresi yaklaşan bir kayıt var. Görmek için POSEIDON\'u açın.' },
  en: { INBOX: 'There is something new in your inbox. Open POSEIDON to see it.', DUE_NOTICE: 'A record falls due. Open POSEIDON to see it.' },
}
function pushKind(event) {
  try { const data = event.data ? event.data.json() : null; return data && data.v === 1 && pushKinds.includes(data.kind) ? data.kind : 'INBOX' } catch { return 'INBOX' }
}
self.addEventListener('push', event => {
  const kind = pushKind(event)
  const words = /^tr\b/i.test(self.navigator.language || '') ? pushWords.tr : pushWords.en
  event.waitUntil(self.registration.showNotification('POSEIDON', { body: words[kind], tag: `poseidon-${kind.toLowerCase()}`, icon: '/icons/icon-192.png', badge: '/icons/icon-192.png', data: { url: pushInbox } }))
})
self.addEventListener('notificationclick', event => {
  event.notification.close()
  event.waitUntil((async () => {
    const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true })
    const open = windows.find(client => new URL(client.url).origin === self.location.origin)
    if (open) { await open.focus(); if ('navigate' in open) await open.navigate(pushInbox).catch(() => undefined); return }
    await self.clients.openWindow(pushInbox)
  })())
})
