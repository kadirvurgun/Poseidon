import { createHash } from 'node:crypto'
import { readFile, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import type { Plugin, ResolvedConfig } from 'vite'
import { locales } from '../src/i18n/locales.ts'

// locale: a lazily loaded language chunk (catalogs and help guide) of one non-base language. It stays in the
// manifest (integrity-checked, served cache-first) but is not precached on install: the worker caches only the
// language the person selected (REST-FRONTEND-20261224 / OFFLINE-LOCALE-01). TR and EN are always precached.
export type StaticArtifact = { fileName: string; bytes: string | Uint8Array; locale?: string }
const manifestMarker = "'__POSEIDON_STATIC_MANIFEST__'"
const versionMarker = "'__POSEIDON_STATIC_BUILD__'"
const ownedAsset = /^assets\/[a-zA-Z0-9_.-]+\.(?:js|css|woff2)$/
const digest = (bytes: string | Uint8Array) => createHash('sha256').update(bytes).digest('hex')

// Only public bundler output enters this manifest. Never inspect environment,
// source maps, API data, auth state, generated credentials or runtime storage.
// REST-FRONTEND-20261224: the precached shell (everything but the non-base language chunks) is back within 32 MiB; the UAT 24.12
// raise to 40 MiB is undone because only the selected language is cached now. Per file stays 8 MiB, one language at most 8 MiB.
export const offlineShellTotalBudget = 32 * 1024 * 1024
export const offlineLocaleBudget = 8 * 1024 * 1024
export const baseLocales = ['tr', 'en'] as const
// Only the offered UI languages (src/i18n/locales.ts) count; an unknown folder name never becomes a language chunk.
const knownLocale = (code: string) => (locales as readonly string[]).includes(code)
const localeCode = { test: (code: string) => knownLocale(code) }
// A chunk belongs to one language when every module in it is a per-language catalog file (src/i18n/<namespace>/<locale>.json)
// or a per-language help guide file (src/help/content/<locale>/...). Mixed or shared chunks stay in the precached shell.
export function localeOfChunk(moduleIds: readonly string[]): string | null {
  let found: string | null = null
  for (const raw of moduleIds) {
    const id = raw.replace(/\\/g, '/').replace(/\?.*$/, '')
    const match = /\/src\/i18n\/[a-z-]+\/([A-Za-z-]+)\.json$/.exec(id) ?? /\/src\/help\/content\/([A-Za-z-]+)\/[^/]+$/.exec(id)
    if (!match || !localeCode.test(match[1]) || found !== null && found !== match[1]) return null
    found = match[1]
  }
  return found !== null && !(baseLocales as readonly string[]).includes(found) ? found : null
}
export function versionOfflineShell(template: string, artifacts: StaticArtifact[]): string {
  if (template.split(manifestMarker).length !== 2 || template.split(versionMarker).length !== 2)
    throw new Error('offline_shell_template_invalid')
  const entries = artifacts.filter(x => x.fileName === 'index.html' || x.fileName === 'appearance-init.js' || ownedAsset.test(x.fileName))
    .map(x => ({ path: `/${x.fileName}`, sha256: digest(x.bytes), size: Buffer.byteLength(x.bytes),
      ...(x.locale !== undefined && x.fileName.endsWith('.js') ? { locale: x.locale } : {}) }))
    .sort((a, b) => a.path < b.path ? -1 : a.path > b.path ? 1 : 0)
  const shell = entries.filter(x => x.locale === undefined)
  const perLocale = new Map<string, number>()
  for (const x of entries) if (x.locale !== undefined) perLocale.set(x.locale, (perLocale.get(x.locale) ?? 0) + x.size)
  if (!shell.some(x => x.path === '/index.html') || !shell.some(x => x.path.endsWith('.js')) ||
      entries.length > 128 || new Set(entries.map(x => x.path)).size !== entries.length ||
      entries.some(x => x.size > 8 * 1024 * 1024) || shell.reduce((sum, x) => sum + x.size, 0) > offlineShellTotalBudget ||
      entries.some(x => x.locale !== undefined && (!localeCode.test(x.locale) || (baseLocales as readonly string[]).includes(x.locale))) ||
      [...perLocale.values()].some(total => total > offlineLocaleBudget))
    throw new Error('offline_shell_inventory_invalid')
  const manifest = JSON.stringify(entries)
  const version = digest(template + '\n' + manifest)
  return template.replace(manifestMarker, manifest).replace(versionMarker, JSON.stringify(version))
}

export function offlineShellBuild(): Plugin {
  let config: ResolvedConfig
  return {
    name: 'poseidon-public-offline-shell', apply: 'build', enforce: 'post',
    configResolved(value) { config = value },
    async writeBundle(options, bundle) {
      if (!options.dir) throw new Error('offline_shell_output_directory_required')
      const artifacts: StaticArtifact[] = Object.values(bundle).map(item => {
        const locale = item.type === 'chunk' ? localeOfChunk(item.moduleIds) : null
        return { fileName: item.fileName, bytes: item.type === 'chunk' ? item.code : item.source, ...(locale ? { locale } : {}) }
      })
      // Guard: the lazily loaded language chunks must be recognised, or every language would silently fall back into the shell budget.
      if (!artifacts.some(x => x.locale !== undefined)) throw new Error('offline_shell_locale_chunks_missing')
      const template = await readFile(resolve(config.root, 'public/offline-shell.js'), 'utf8')
      // The synchronous first-paint preference script is public shell code too.
      artifacts.push({ fileName: 'appearance-init.js', bytes: await readFile(resolve(config.root, 'public/appearance-init.js')) })
      // Public copy and all bundle emission have finished before writeBundle.
      // The fixed worker URL changes bytes with every actual public build.
      await writeFile(resolve(config.root, options.dir, 'offline-shell.js'), versionOfflineShell(template, artifacts), 'utf8')
    },
  }
}
