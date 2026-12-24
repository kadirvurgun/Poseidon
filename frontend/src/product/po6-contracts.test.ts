import { afterEach, describe, expect, it, vi } from 'vitest'
import voyages from './__fixtures__/po6/voyages.json' with { type: 'json' }
import voyage from './__fixtures__/po6/voyage-0.json' with { type: 'json' }
import handover from './__fixtures__/po6/handover-0.json' with { type: 'json' }
import arrival from './__fixtures__/po6/arrival.json' with { type: 'json' }
import riskStarters from './__fixtures__/po6/risk-starters.json' with { type: 'json' }
import reward from './__fixtures__/po6/reward.json' with { type: 'json' }
import connector from './__fixtures__/po6/connector-0.json' with { type: 'json' }
import mapping from './__fixtures__/po6/mapping-0.json' with { type: 'json' }
import { voyageApi } from './voyage-records-api'
import { riskStarterApi } from './risk-starter-api'
import { rewardApi } from './reward-api'
import { integrationApi } from './integration-definition-api'
import { SYSTEM_ACTOR, actor } from './hr-api'

// PO6-A (PO UAT 23.12.2026, items 1, 2 and 6): real responses of the API over the synthetic demo seed (captured from the
// PostgreSQL integration host, 23.12.2026). The seeded records were written by the administrative import, whose account is
// the empty id; the strict decoders refused them, so the pages said "the server's answer is not in the expected form".
const vessel = '30000000-0000-0000-0000-000000000001', signal = new AbortController().signal
const serve = (body: unknown) => vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })))
afterEach(() => vi.unstubAllGlobals())

describe('PO6-A seeded records decode', () => {
  it('reads the system account of a seeded step and still refuses another malformed id', () => {
    expect(actor(SYSTEM_ACTOR)).toBe(true)
    expect(actor('11111111-1111-4111-8111-111111111111')).toBe(true)
    expect(actor('00000000-0000-0000-0000-00000000000')).toBe(false)
    expect(actor('not-an-id')).toBe(false)
  })
  it('opens the seeded voyage, its list, the watch handover and arrival readiness (item 1)', async () => {
    serve(voyages); await expect(voyageApi.voyages(vessel, signal)).resolves.toBeTruthy()
    serve(voyage); await expect(voyageApi.voyage(vessel, voyage.voyage.id, signal)).resolves.toBeTruthy()
    serve(handover); await expect(voyageApi.handover(vessel, handover.handover.id, signal)).resolves.toBeTruthy()
    serve(arrival); await expect(voyageApi.arrival(vessel, signal)).resolves.toBeTruthy()
  })
  it('loads the risk starters, whose method templates have no work type (item 2)', async () => {
    serve(riskStarters); await expect(riskStarterApi.list(signal)).resolves.toBeTruthy()
  })
  it('loads reward and incentive with seeded definitions (item 2)', async () => {
    serve(reward); await expect(rewardApi.workspace(signal)).resolves.toBeTruthy()
  })
  it('opens a seeded connector and mapping, so Edit can open their form (item 6)', async () => {
    serve(connector); const c = await integrationApi.connector(connector.head.id, signal); expect(c.head.canEdit).toBe(true)
    serve(mapping); const m = await integrationApi.mapping(mapping.head.id, signal); expect(m.head.history[0].actorId).toBe(SYSTEM_ACTOR)
  })
})
