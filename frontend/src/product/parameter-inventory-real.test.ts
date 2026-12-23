import { expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { decodeInventory } from './parameter-api'

// UAT2 T04 (07.12.2026): GET /api/v1/parameter-inventory answered 200 with all 354 definitions, yet all six tabs of the
// parameter workspace said "İstek tamamlanamadı". This rebuilds the server projection (ParameterEndpoints.InventoryList)
// from the real source inventory (contracts/parameters.v1.json, the embedded Poseidon.ParameterInventory resource) for an
// actor with every UAT menu permission, so the decoder is tested against the payload the server actually sends.
type Row = { ordinal: number; key: string; classification: string; ownerDomain: string; ownerDocument: string | null; sourceLocator: string; risk: string | null
  valueType: string | null; unit: string | null; minimum: string | null; maximum: string | null; allowedScopes: string[]; requiredSelectors: string[]; fallback: string
  sourceDefault: string | null }
const contract = readFileSync(resolve(process.cwd(), '../contracts/parameters.v1.json'), 'utf8') // vitest runs from frontend/
const rows = (JSON.parse(contract) as { inventory: Row[] }).inventory

// ParameterRegistry.Definitions (backend/Poseidon.Domain/ParameterRegistry.cs): key -> [classification, scopes, selectors, resolver outcome without any approved value].
const unconfigured = (reasons: string[]) => ({ status: 'UNCONFIGURED', value: null, sourceScope: null, sourceVersion: null, selectedFrom: null, fallbackUsed: false,
  positiveUseAllowed: false, reasonCodes: reasons })
const registry: Record<string, { writable: boolean; state: string; effective: unknown }> = {
  'ops.source.freshness_policy_ref': { writable: true, state: 'SELECTOR_REQUIRED', effective: null },
  'regulatory.source.freshness_policy_ref': { writable: true, state: 'SELECTOR_REQUIRED', effective: null },
  'pms.measurement.freshness_minutes': { writable: true, state: 'SELECTOR_REQUIRED', effective: null },
  'rpt.freshness.online_min': { writable: true, state: 'SELECTOR_REQUIRED', effective: null },
  'rpt.export.rows': { writable: true, state: 'EVALUATED', effective: unconfigured(['NO_APPROVED_VALUE_AT_SCOPE', 'PRODUCT_DEFAULT_NOT_DEPLOYMENT_ACCEPTED']) },
  'regulatory.cache.max_age_seconds': { writable: true, state: 'EVALUATED', effective: unconfigured(['NO_APPROVED_VALUE_AT_SCOPE', 'PRODUCT_DEFAULT_NOT_DEPLOYMENT_ACCEPTED']) },
  'control.assurance.maxAgeSeconds': { writable: true, state: 'SCOPE_REQUIRED', effective: null },
  'mobile.offline.idleLockSeconds': { writable: true, state: 'SCOPE_REQUIRED', effective: null },
  'safety.deferral.max_count': { writable: false, state: 'EVALUATED', effective: { ...unconfigured(['OWNER_FIELD_RESOLVED_BY_OWNER_RECORD']), status: 'BLOCKED' } },
  'common.list.default_limit': { writable: false, state: 'EVALUATED', effective: { status: 'RESOLVED', value: 25, sourceScope: 'GLOBAL', sourceVersion: null, selectedFrom: null,
    fallbackUsed: false, positiveUseAllowed: true, reasonCodes: ['PRODUCT_INVARIANT'] } },
  'tug.history.export.max_rows': { writable: false, state: 'EVALUATED', effective: { ...unconfigured(['ALIAS_READ_THROUGH_CANONICAL']), status: 'BLOCKED' } },
  'eligibility.rule_version': { writable: false, state: 'EVALUATED', effective: { ...unconfigured(['FAMILY_OWNER_PURPOSE_CONTEXT_REQUIRED']), status: 'UNKNOWN' } },
}
// ParameterEndpoints.ManagedAt for the "Tüm menüler (UAT)" role (user administration and hr.contract.read granted).
const managed: Record<string, string> = {
  'account.invite_hours': '/app/user-admin',
  'governance.review.policy_ref': '/app/tenant-configuration/rules', 'governance.mandate.policy_ref': '/app/tenant-configuration/rules',
  'governance.independence.policy_ref': '/app/tenant-configuration/rules', 'ops.voyage.closure_policy_ref': '/app/tenant-configuration/rules',
  'hr.contract.notice_days': '/app/people-workspace/contracts/types',
}
const serverPayload = (managedAt = managed) => ({
  items: rows.map(r => {
    const known = registry[r.key], owner = managedAt[r.key] ?? null
    const status = known ? 'IMPLEMENTED' : owner ? 'OWNER_SCREEN' : 'NOT_IMPLEMENTED'
    return { ordinal: r.ordinal, key: r.key, classification: r.classification, ownerDomain: r.ownerDomain, ownerDocument: r.ownerDocument, sourceLocator: r.sourceLocator,
      risk: r.risk, valueType: r.valueType, unit: r.unit, minimum: r.minimum, maximum: r.maximum, allowedScopes: r.allowedScopes, requiredSelectors: r.requiredSelectors,
      fallback: r.fallback, sourceDefault: r.sourceDefault, status, writable: known?.writable ?? false, managedAt: owner, effectiveState: known?.state ?? status,
      effective: known?.effective ?? null }
  }),
  source: { path: 'analiz/POSEIDON GUNCEL 30.10.2026/son analizler 15.11.26/54.01_POSEIDON_Islev_Parametreleri_ve_Kontrollu_Politika_Sicili_Tam_Analiz_Rev4(1).docx',
    sha256: '73fcde366550ff1eb23aaebb33c8d246f4173b03b5c416a1b74736078a36c892' },
  canResolve: true, canDraft: true, canApprove: true, canReject: true,
})

it('reads all 354 real definitions for the full UAT role, including the contract-type owner screen', () => {
  expect(rows).toHaveLength(354)
  const decoded = decodeInventory(serverPayload())
  expect(decoded.items).toHaveLength(354)
  expect(decoded.unreadable).toEqual([])
  expect(decoded.items.find(i => i.key === 'hr.contract.notice_days')).toMatchObject({ status: 'OWNER_SCREEN', managedAt: '/app/people-workspace/contracts/types' })
  expect(new Set(decoded.items.map(i => i.classification))).toEqual(new Set(['PARAMETER', 'POLICY_REF', 'TECHNICAL_PARAMETER', 'OWNER_FIELD', 'INVARIANT', 'ALIAS', 'FAMILY_REFERENCE']))
})

it('sets one broken definition aside for review instead of failing the whole page', () => {
  const payload = serverPayload()
  payload.items[3] = { ...payload.items[3], classification: 'NEW_KIND_FROM_A_LATER_SERVER' }
  payload.items[7] = { ...payload.items[7], managedAt: 'https://attacker.example/app/user-admin' }
  const decoded = decodeInventory(payload)
  expect(decoded.items).toHaveLength(352)
  expect(decoded.unreadable).toEqual([payload.items[3].key, payload.items[7].key])
  // An owner screen is only ever an in-app address.
  expect(decoded.items.every(i => i.managedAt === null || /^\/app\//.test(i.managedAt))).toBe(true)
})

// PO6-B (PO UAT 23.12.2026, "Okunamayan tanım sayısı: 1"): account.invite_hours joined the registered tenant settings (UXF-03) while
// its owner screen (user administration) stayed. The server then sent IMPLEMENTED together with managedAt, a combination the client
// contract rejects, and the definition was set aside. The server now keeps the value with its one owner (OWNER_SCREEN).
it('reproduces the one unreadable definition of the UAT and reads every definition with the corrected projection', () => {
  const registered = { writable: true, state: 'EVALUATED', effective: unconfigured(['NO_APPROVED_VALUE_AT_SCOPE', 'APPROVED_PRODUCT_DEFAULT']) }
  const before = serverPayload()
  before.items = before.items.map(i => i.key === 'account.invite_hours' ? { ...i, status: 'IMPLEMENTED', writable: registered.writable, effectiveState: registered.state,
    effective: { ...registered.effective, status: 'RESOLVED', value: 24, sourceScope: 'GLOBAL', fallbackUsed: true } as never } : i)
  expect(decodeInventory(before).unreadable).toEqual(['account.invite_hours'])
  const after = decodeInventory(serverPayload())
  expect(after.unreadable).toEqual([])
  expect(after.items.find(i => i.key === 'account.invite_hours')).toMatchObject({ status: 'OWNER_SCREEN', writable: false, managedAt: '/app/user-admin' })
})

it('still refuses a payload in which nothing is readable or keys repeat', () => {
  const payload = serverPayload()
  expect(() => decodeInventory({ ...payload, items: payload.items.map(i => ({ ...i, status: 'SOMETHING_ELSE' })) })).toThrow()
  expect(() => decodeInventory({ ...payload, items: [...payload.items, payload.items[0]] })).toThrow()
  expect(() => decodeInventory({ ...payload, extra: true })).toThrow()
})
