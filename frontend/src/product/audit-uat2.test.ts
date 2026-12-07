import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, expect, it, vi } from 'vitest'
import { auditPage, decodeAuditRecord, knownAuditCapabilities } from './audit-api'

// UAT2 T37 (07.12.2026): GET /api/v1/audit answered 200 with 62 records, yet "İşlem geçmişi" said "Geçmişe ulaşılamıyor".
// Both UAT users hold "Tüm menüler (UAT)", so every record carries every server permission code in capabilityContext; 23
// codes the server added later were missing from the client list, and one unknown code failed the whole page.
const backend = (file: string) => readFileSync(resolve(process.cwd(), '../backend', file), 'utf8') // vitest runs from frontend/
const serverPermissions = () => {
  const source = backend('Poseidon.Api/FoundationIdentity.cs')
  const start = source.indexOf('KnownPermissions ='), end = source.indexOf('];', start)
  return [...source.slice(start, end).matchAll(/"([a-z][a-z0-9_.]+)"/g)].map(m => m[1])
}

it('knows every permission code the server can record for an actor', () => {
  const server = serverPermissions()
  expect(server.length).toBeGreaterThan(300)
  expect(server.filter(code => !knownAuditCapabilities.has(code))).toEqual([])
})

const id = (n: number) => `20000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const actor = id(900), vessel = id(901)
const fullRole = () => serverPermissions().sort().join(',')
// The shapes AuditMetadata.From writes for the newly listed record types (closed codes, withheld text).
const record = (n: number, entityType: string, entityCode: string, fields: unknown[]) => ({ id: id(n), occurredAt: '2026-12-06T14:30:00Z', actorReference: actor,
  actorType: 'User', action: 'Added', entityType, resourceId: id(n + 100), vesselId: vessel, capabilityContext: fullRole(), roleContext: id(902),
  changeSummary: JSON.stringify(fields), beforeVersion: null, afterVersion: null, beforeRevision: null, afterRevision: 3, reasonStatus: 'NotRequiredForCommand',
  correlationId: 'b'.repeat(32), metadataStatus: 'Recorded', revisionHref: null, entityCode, actorDisplay: 'TenantUser' })
const f = (field: string, after: string | null, evidence = 'Allowlisted', before: string | null = null) => ({ field, before, after, evidence })
const rows = [
  record(1, 'DefectLifecycle', 'defect_lifecycle', [f('Revision', '3', 'Allowlisted', '2'), f('Stage', 'CLOSED', 'Allowlisted', 'EFFECTIVENESS'), f('Binding', 'OwnerReference'), f('ScopeKind', 'Vessel')]),
  record(2, 'DefectLifecycleRecord', 'defect_lifecycle_record', [f('Kind', 'CLOSE'), f('StageAfter', 'CLOSED'), f('Revision', '7'), f('DefectRevision', '2'),
    f('Outcome', 'RETURNED_TO_SERVICE'), f('Text', null, 'ValuesWithheld'), f('ScopeKind', 'Vessel')]),
  record(3, 'SafetyInvestigationDecision', 'safety_investigation_decision', [f('Decision', 'RETURN'), f('Revision', '2'), f('Reason', null, 'ValuesWithheld'), f('ScopeKind', 'Vessel')]),
  record(4, 'SafetyEventIdentityAccess', 'safety_identity_access', [f('Purpose', 'INVESTIGATION_FOLLOW_UP'), f('Revision', '2'), f('Reason', null, 'ValuesWithheld'),
    f('Binding', 'ProtectedStorage'), f('ScopeKind', 'Vessel')]),
  record(5, 'WorkflowTask', 'workflow_task', [f('State', 'DONE', 'Allowlisted', 'OPEN'), f('Outcome', 'RETURN'), f('Reason', null, 'ValuesWithheld'), f('ScopeKind', 'Tenant')]),
  record(6, 'IntegrationDefinitionDecision', 'integration_definition_decision', [f('Decision', 'APPROVE'), f('Revision', '1'), f('Reason', null, 'ValuesWithheld'), f('ScopeKind', 'Tenant')]),
]
afterEach(() => { vi.unstubAllGlobals() })

it('reads defect lifecycle, review decision, identity read and approval rows recorded for the full UAT role', () => {
  for (const row of rows) expect(decodeAuditRecord(row)).toBe(row)
})

it('withholds one unreadable record and still lists the rest of the history', async () => {
  const forged = { ...rows[0], id: id(50), changeSummary: JSON.stringify([f('Text', 'free text that must never be shown')]) }
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, status: 200, json: async () => ({ items: [...rows, forged], total: 7, limit: 25, nextCursor: null }) } as Response))
  const page = await auditPage('', new AbortController().signal)
  expect(page.items.map(r => r.id)).toEqual(rows.map(r => r.id))
  expect(page.withheld).toBe(1)
})
