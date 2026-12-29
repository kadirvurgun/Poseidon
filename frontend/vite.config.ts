import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { fileURLToPath, URL } from 'node:url'
import { offlineShellBuild } from './scripts/offline-shell-build.ts'

function port(name: string, fallback: number): number {
  const value = process.env[name]
  if (value === undefined) return fallback
  if (!/^[0-9]+$/.test(value) || Number(value) < 1024 || Number(value) > 65535) {
    throw new Error(`Invalid ${name}`)
  }
  return Number(value)
}
const apiPort = port('POSEIDON_API_PORT', 5080)
const uiPort = port('POSEIDON_UI_PORT', 4173)
if (apiPort === uiPort) throw new Error('API and UI ports must differ')
const proxy = { '/api': `http://127.0.0.1:${apiPort}`, '/ops': { target: 'http://127.0.0.1:8765', changeOrigin: true } }

export default defineConfig({
  plugins: [react(), tailwindcss(), offlineShellBuild()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  // UAT 23.12 bundle: the merged application outgrew the 8 MiB per-file limit of the offline shell inventory (offline-shell-build.ts).
  // Third-party code and the two built-in catalogues (TR/EN, imported statically) are emitted as their own static chunks; every one is still loaded at start
  // and listed in the offline manifest. The other languages stay lazy chunks of their own.
  // NP-15: Leaflet stays out of the vendor chunk so the AIS map (React.lazy) is a chunk of its own, loaded only on /app/ais-map.
  // Hardening FE-10: no source maps in the production bundle (explicit, so a later default change cannot ship them).
  build: { sourcemap: false, rolldownOptions: { output: { codeSplitting: { groups: [{ name: 'vendor', test: /[\\/]node_modules[\\/](?!leaflet[\\/])/ },
    { name: 'messages-base', test: /[\\/]src[\\/]i18n[\\/]messages[\\/](?:en|tr)\.json$/ }] } } } },
  server: { port: 5173, strictPort: true, proxy },
  preview: { host: '127.0.0.1', port: uiPort, strictPort: true, proxy },
  test: { environment: 'jsdom', setupFiles: ['./src/test-setup.ts'], clearMocks: true, maxWorkers: 2,
    reporters: ['default', './scripts/strict-test-reporter.ts'],
    // USER-GUIDE-01 QA N1: the on-disk module cache (vitest 5 top-level `fsModuleCache`) can keep a stale import.meta.glob result, so a new
    // guide file would not reach help-coverage.test.ts. Coverage guards must see the real tree.
    fsModuleCache: false },
})
