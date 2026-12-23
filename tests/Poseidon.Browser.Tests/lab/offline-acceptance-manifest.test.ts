import assert from 'node:assert/strict'
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'
import type { Page } from '@playwright/test'

// OFF-10 (RAD-001-AC1 gate). Runs with native Node before any provider/profile/browser: the separate offline
// acceptance manifest imports, stays disjoint from the shared register manifest, and its fixture loader fails closed.
const viewport = (width: number) => ({ viewportSize: () => ({ width, height: 800 }) }) as unknown as Page
const id = (n: number) => `${String(n).padStart(8, '0')}-0000-4000-8000-${String(n).padStart(12, '0')}`
const valid = () => ({ schemaVersion: 'poseidon.offline-acceptance.signed-fixture.v1', runId: id(1), tenantId: id(2), vesselId: id(3), writerActorId: id(4),
  workOrders: { desktop: id(5), narrow: id(6) } })

test('offline acceptance manifest is separate, callable and never part of the shared register manifest', async () => {
  const { offlineAcceptanceCases } = await import('../register-specs/offline-acceptance-cases.ts')
  const { registerCases } = await import('../register-specs/cases.ts')
  assert.equal(offlineAcceptanceCases.length, 1)
  for (const entry of offlineAcceptanceCases) {
    assert.equal(typeof entry.run, 'function')
    assert.equal(entry.restricted, false)
    assert.ok(!('account' in entry), 'the writer persona is the ordinary lab-manager login')
    assert.ok(!registerCases.some(r => r.name === entry.name || r.run === entry.run), 'must not join the shared register manifest')
  }
})

test('offline acceptance fixture loader binds the lane and fails closed', async () => {
  const { requireOfflineAcceptanceFixture, offlineAcceptanceId } = await import('../register-specs/offline-acceptance-fixture.ts')
  const root = mkdtempSync(join(tmpdir(), 'off10-fixture-')), outside = mkdtempSync(join(tmpdir(), 'off10-outside-'))
  const saved = { fixture: process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE, root: process.env.POSEIDON_LAB_PRIVATE }
  const write = (dir: string, value: unknown) => { const path = join(dir, 'fixture.json'); writeFileSync(path, JSON.stringify(value)); return path }
  try {
    delete process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE; process.env.POSEIDON_LAB_PRIVATE = root
    assert.throws(() => requireOfflineAcceptanceFixture(viewport(1280)), /offline_acceptance_fixture_required/)
    process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE = write(root, valid())
    const desktop = requireOfflineAcceptanceFixture(viewport(1280)), narrow = requireOfflineAcceptanceFixture(viewport(390))
    assert.equal(desktop.lane, 'desktop'); assert.equal(narrow.lane, 'narrow')
    assert.notEqual(offlineAcceptanceId(desktop, 'daily-deck'), offlineAcceptanceId(narrow, 'daily-deck'))
    assert.match(offlineAcceptanceId(desktop, 'daily-deck'), /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-8[0-9a-f]{3}-[0-9a-f]{12}$/)
    assert.throws(() => requireOfflineAcceptanceFixture(viewport(200)), /lane_required/)
    for (const bad of [{ ...valid(), extra: true }, { ...valid(), workOrders: { desktop: id(5), narrow: id(5) } }, { ...valid(), vesselId: '00000000-0000-0000-0000-000000000000' },
      { ...valid(), schemaVersion: 'v0' }, { ...valid(), workOrders: { desktop: id(5) } }]) {
      process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE = write(root, bad)
      assert.throws(() => requireOfflineAcceptanceFixture(viewport(1280)), /offline_acceptance_fixture_invalid/)
    }
    process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE = write(outside, valid())
    assert.throws(() => requireOfflineAcceptanceFixture(viewport(1280)), /offline_acceptance_fixture_boundary/)
  } finally {
    if (saved.fixture === undefined) delete process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE; else process.env.POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE = saved.fixture
    if (saved.root === undefined) delete process.env.POSEIDON_LAB_PRIVATE; else process.env.POSEIDON_LAB_PRIVATE = saved.root
    rmSync(root, { recursive: true }); rmSync(outside, { recursive: true })
  }
})
