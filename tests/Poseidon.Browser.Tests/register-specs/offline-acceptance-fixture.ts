import { createHash } from 'node:crypto'
import { readFileSync, realpathSync, statSync } from 'node:fs'
import { isAbsolute, relative, sep } from 'node:path'
import { expect, type Page } from '@playwright/test'

// OFF-10 (RAD-001-AC1 gate) signed disposable-lab fixture. This metadata grants NOTHING: every precondition is
// proven again over real HTTP by the journey (session actor/tenant, offline policy availability per module, work
// order state). The later lab preparation must provide, through ordinary audited commands and explicit synthetic
// operator configuration only (docs/examples/offline-acceptance.synthetic.json), per viewport lane:
//   - one IN_PROGRESS synthetic work order on the fixture vessel (released/started by a separate authorized lab
//     actor; no verified evidence, no signed decision),
//   - the DailyOffline (Deck), PermitToWorkOffline, RiskAssessmentOffline and WorkOrderOffline
//     (AllowCompletionRequest) operator policies scoped to the writer on the fixture vessel.
// Missing fixture or policy FAILS the journey; it never skips. Never copy credentials, cookies, provider claims,
// DOM or outcomes into this file or the fixture.
export type OfflineAcceptanceLane = 'desktop' | 'narrow'
export type OfflineAcceptanceFixture = {
  schemaVersion: 'poseidon.offline-acceptance.signed-fixture.v1'; runId: string; tenantId: string; vesselId: string; writerActorId: string
  workOrders: Readonly<Record<OfflineAcceptanceLane, string>>; lane: OfflineAcceptanceLane
}
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/
const validId = (value: unknown): value is string => typeof value === 'string' && uuid.test(value) && value !== '00000000-0000-0000-0000-000000000000'
const exact = (value: unknown, keys: readonly string[]): value is Record<string, unknown> => !!value && typeof value === 'object' && !Array.isArray(value) &&
  Object.keys(value).length === keys.length && keys.every(key => Object.hasOwn(value, key))

export function requireOfflineAcceptanceFixture(page: Page): OfflineAcceptanceFixture {
  const name = process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE, privateRoot = process.env.POSEIDON_LAB_PRIVATE
  if (!name || !privateRoot) throw new Error('offline_acceptance_fixture_required')
  const root = realpathSync(privateRoot), path = realpathSync(name), child = relative(root, path)
  if (!child || isAbsolute(child) || child === '..' || child.startsWith('..' + sep) || !statSync(path).isFile() || statSync(path).size > 8192) throw new Error('offline_acceptance_fixture_boundary')
  let value: unknown
  try { value = JSON.parse(readFileSync(path, 'utf8')) } catch { throw new Error('offline_acceptance_fixture_invalid') }
  const ids = ['runId', 'tenantId', 'vesselId', 'writerActorId'] as const
  if (!exact(value, ['schemaVersion', ...ids, 'workOrders']) || value.schemaVersion !== 'poseidon.offline-acceptance.signed-fixture.v1' || !ids.every(key => validId(value[key])) ||
      !exact(value.workOrders, ['desktop', 'narrow']) || !validId(value.workOrders.desktop) || !validId(value.workOrders.narrow) || value.workOrders.desktop === value.workOrders.narrow)
    throw new Error('offline_acceptance_fixture_invalid')
  const viewport = page.viewportSize()
  if (!viewport || viewport.width < 320) throw new Error('offline_acceptance_fixture_lane_required')
  return { ...(value as Omit<OfflineAcceptanceFixture, 'lane'>), lane: viewport.width <= 420 ? 'narrow' : 'desktop' }
}

// Deterministic per run/lane/purpose identifiers (no randomness hidden in fixture state; distinct across lanes).
export function offlineAcceptanceId(fixture: OfflineAcceptanceFixture, purpose: string) {
  const h = createHash('sha256').update(`${fixture.schemaVersion}:${fixture.runId}:${fixture.lane}:${purpose}`).digest('hex')
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-4${h.slice(13, 16)}-8${h.slice(17, 20)}-${h.slice(20, 32)}`
}
// Short human-readable synthetic record numbers (permit/assessment numbers are 50 chars max).
export const offlineAcceptanceNumber = (fixture: OfflineAcceptanceFixture, prefix: string) =>
  `${prefix}-${fixture.lane === 'narrow' ? 'N' : 'D'}-${fixture.runId.slice(0, 8).toUpperCase()}`

export async function offlineAcceptanceSession(page: Page, fixture: OfflineAcceptanceFixture) {
  const response = await page.request.get('/api/v1/auth/session'); expect(response.status()).toBe(200)
  const user = await response.json()
  expect(user.authenticated === true && user.setupRequired === false).toBe(true)
  expect(user.actorId === fixture.writerActorId && user.tenantId === fixture.tenantId).toBe(true)
  expect(typeof user.csrfToken === 'string' && user.csrfToken.length > 16).toBe(true)
  return user as { actorId: string; tenantId: string; csrfToken: string }
}
