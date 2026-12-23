import { ApiError, request } from './api'
import { timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { actor } from './hr-api'
import type { Company, Person } from './management-review-api'

// 63.02 §3-7 connector and mapping definitions. Closed wire decoding: a definition in use without an approved version and a healthy definition
// that is not in use are refused instead of being rendered.
export const definitionStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'REJECTED', 'APPROVED', 'RETIRED'] as const
export const connectorTypes = ['PULL_API', 'PUSH_WEBHOOK', 'FILE_IMPORT', 'OUTBOUND_COMMAND'] as const
export const directions = ['INBOUND', 'OUTBOUND', 'BIDIRECTIONAL'] as const
export const protocols = ['HTTPS_JSON', 'CONTROLLED_FILE'] as const
export const authTypes = ['MTLS', 'OAUTH2_CLIENT', 'SIGNED_WEBHOOK', 'NONE'] as const
export const scheduleModes = ['MANUAL', 'INTERVAL', 'WEBHOOK'] as const
export const criticalities = ['STANDARD', 'CRITICAL'] as const
export const targetSchemas = ['vessel', 'crew', 'certificate', 'equipment'] as const
export const sourceTypes = ['STRING', 'BOOLEAN', 'INT64', 'DATE'] as const
export const errorPolicies = ['REJECT_ROW', 'QUARANTINE_ROW', 'STOP_RUN'] as const
export const sampleStates = ['VALUE', 'NULL', 'MISSING'] as const
export const runtimeStates = ['NOT_CONFIGURED', 'READY', 'ACTIVE', 'PAUSED'] as const
export const healthStates = ['UNKNOWN', 'HEALTHY', 'DEGRADED', 'UNAVAILABLE', 'STALE', 'BLOCKED'] as const
export const dateFormats = { ISO_DATE: 'yyyy-MM-dd', BASIC_DATE: 'yyyyMMdd', DMY_DOT: 'dd.MM.yyyy', DMY_SLASH: 'dd/MM/yyyy', MDY_SLASH: 'MM/dd/yyyy' } as const
// The closed list of conversion steps as one choice per step. No expression or code is accepted.
export type Step = { op: string; mode: string | null; locale: string | null; format: string | null }
const plain = { mode: null, locale: null, format: null }
export const stepChoices: Readonly<Record<string, Step>> = { TRIM: { op: 'TRIM', ...plain }, PARSE_INT64: { op: 'PARSE_INT64', ...plain },
  ...Object.fromEntries(['UPPER', 'LOWER'].flatMap(mode => ['en-US', 'tr-TR'].map(locale => [`CASE_${mode}_${locale}`, { op: 'CASE', mode, locale, format: null }]))),
  ...Object.fromEntries(Object.keys(dateFormats).map(format => [`PARSE_DATE_${format}`, { op: 'PARSE_DATE', mode: null, locale: null, format }])) }
export const stepKey = (s: Step) => [s.op, s.mode, s.locale, s.format].filter(v => v !== null).join('_')
export const sourcePath = /^(\/[A-Za-z][A-Za-z0-9_-]{0,63}){1,8}$/
export const definitionCode = /^[A-Z0-9][A-Z0-9_-]{1,49}$/
export const limits = { sourceFields: 200, entries: 100, joined: 10, steps: 5, identity: 3 } as const

export type DefinitionState = typeof definitionStates[number]
export type DefinitionEvent = { revision: number; versionNo: number; state: DefinitionState; reasonCode: string; reason: string | null; savedAt: string; actorId: string }
export type Head = { id: string; company: Company; code: string; versionNo: number; revision: number; version: number; state: DefinitionState; contentHash: string; approvedVersionNo: number | null; runtimeState: typeof runtimeStates[number]; healthState: typeof healthStates[number]
  missing: string[]; activationBlockers: string[]; history: DefinitionEvent[]; people: Person[]; canEdit: boolean; canSubmit: boolean; canDecide: boolean; canRevise: boolean; canRetire: boolean; provenance: string; savedAt: string; sourceVersion: string }
export type ConnectorContent = { name: string | null; connectorType: string | null; direction: string | null; protocol: string | null; authType: string | null; endpointPolicyCode: string | null; secretRef: { secretId: string; versionRef: string } | null
  domainCodes: string[]; schedule: { mode: string; intervalSeconds: number | null } | null; criticality: string | null; ownerId: string | null; notes: string | null }
type OtherVersion<T> = { versionNo: number; state: DefinitionState; savedAt: string; content: T }
export type AllowList = 'CONFIGURED' | 'NOT_CONFIGURED'
export type Connector = { head: Head; content: ConnectorContent; endpoint: { code: string; address: string; state: 'LISTED' | 'NOT_LISTED' } | null; securityFields: 'AVAILABLE' | 'ACCESS_REQUIRED'; allowList: AllowList; otherVersions: OtherVersion<ConnectorContent>[] }
export type ConnectorRow = { id: string; company: Company; code: string; name: string | null; connectorType: string | null; direction: string | null; versionNo: number; approvedVersionNo: number | null; state: DefinitionState; runtimeState: string; healthState: string; savedAt: string }
type Page<T> = { items: T[]; offset: number; limit: number; hasMore: boolean; canWrite: boolean }
export type ConnectorPage = Page<ConnectorRow> & { allowList: AllowList }
export type ConnectorOptions = { companies: Company[]; people: Person[]; endpoints: { companyId: string; code: string; address: string }[] }
export type SourceField = { path: string; type: string; stable: boolean }
export type MappingEntry = { targetField: string; sourcePaths: string[]; literal: string | null; separator: string | null; steps: Step[]; defaultValue: string | null; errorPolicy: string; notes: string | null }
export type MappingContent = { targetSchema: string; sourceFields: SourceField[]; entries: MappingEntry[]; identityPaths: string[] }
export type TargetField = { key: string; type: string; required: boolean; writable: boolean; defaultable: boolean }
export type Target = { code: string; templateVersion: string; fingerprint: string; fields: TargetField[] }
export type ConnectorRef = { id: string; code: string; name: string | null; state: DefinitionState }
export type Mapping = { head: Head; connector: ConnectorRef; content: MappingContent; target: Target; canDryRun: boolean; otherVersions: OtherVersion<MappingContent>[] }
export type MappingRow = { id: string; connector: ConnectorRef; code: string; targetSchema: string; entries: number; versionNo: number; approvedVersionNo: number | null; state: DefinitionState; runtimeState: string; savedAt: string }
export type MappingPage = Page<MappingRow>
export type MappingOptions = { connectors: ConnectorRef[]; targets: Target[] }
export type SampleValue = { path: string; state: typeof sampleStates[number]; value: string | null }
export type DryRun = { outcome: string; codes: string[]; results: { targetField: string; state: string; value: string | null; code: string | null; defaultApplied: boolean }[] }

type Fields = Record<string, (value: unknown) => boolean>
export const text = (v: unknown): v is string => typeof v === 'string'
export const filled = (v: unknown) => text(v) && v.length > 0
export const flag = (v: unknown) => typeof v === 'boolean'
export const whole = (min: number) => (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
export const one = (set: readonly string[]) => (v: unknown) => text(v) && set.includes(v)
export const maybe = (valid: (v: unknown) => boolean) => (v: unknown) => v === null || valid(v)
export const list = (valid: (v: unknown) => boolean) => (v: unknown) => Array.isArray(v) && v.every(item => valid(item))
export const guid = (v: unknown) => isGuid(v)
// Every named field and no other one.
export const shape = (fields: Fields) => (v: unknown) => !!v && typeof v === 'object' && !Array.isArray(v) && Object.keys(v).length === Object.keys(fields).length && Object.entries(fields).every(([key, valid]) => Object.hasOwn(v, key) && valid((v as Record<string, unknown>)[key]))

export const state = one(definitionStates), version = whole(1), company = shape({ id: guid, code: filled, name: filled }), person = shape({ id: guid, roles: list(filled) })
const allowList = one(['CONFIGURED', 'NOT_CONFIGURED'])
export const history = list(shape({ revision: version, versionNo: version, state, reasonCode: filled, reason: maybe(filled), savedAt: timestamp, actorId: actor }))
const head = shape({ id: guid, company, code: filled, versionNo: version, revision: version, version: whole(0), state, contentHash: filled, approvedVersionNo: maybe(version), runtimeState: one(runtimeStates), healthState: one(healthStates), missing: list(filled), activationBlockers: list(filled),
  history, people: list(person),
  canEdit: flag, canSubmit: flag, canDecide: flag, canRevise: flag, canRetire: flag, provenance: filled, savedAt: timestamp, sourceVersion: filled })
const connectorContent = shape({ name: maybe(filled), connectorType: maybe(one(connectorTypes)), direction: maybe(one(directions)), protocol: maybe(one(protocols)), authType: maybe(one(authTypes)), endpointPolicyCode: maybe(filled),
  // Only the name and the version of a store entry exist on the wire. A field with a value is refused.
  secretRef: maybe(shape({ secretId: filled, versionRef: filled })), domainCodes: list(one(targetSchemas)), schedule: maybe(shape({ mode: one(scheduleModes), intervalSeconds: maybe(whole(1)) })), criticality: maybe(one(criticalities)), ownerId: maybe(guid), notes: maybe(filled) })
const others = (content: (v: unknown) => boolean) => list(shape({ versionNo: version, state, savedAt: timestamp, content }))
const connector = shape({ head, content: connectorContent, endpoint: maybe(shape({ code: filled, address: v => text(v) && v.startsWith('https://'), state: one(['LISTED', 'NOT_LISTED']) })), securityFields: one(['AVAILABLE', 'ACCESS_REQUIRED']), allowList, otherVersions: others(connectorContent) })
const connectorRef = shape({ id: guid, code: filled, name: maybe(filled), state })
const mappingContent = shape({ targetSchema: one(targetSchemas), sourceFields: list(shape({ path: v => text(v) && sourcePath.test(v), type: one(sourceTypes), stable: flag })), identityPaths: list(filled),
  entries: list(shape({ targetField: filled, sourcePaths: list(filled), literal: maybe(text), separator: maybe(text), steps: list(v => shape({ op: filled, mode: maybe(text), locale: maybe(text), format: maybe(text) })(v) && Object.hasOwn(stepChoices, stepKey(v as Step))),
    defaultValue: maybe(text), errorPolicy: one(errorPolicies), notes: maybe(filled) })) })
const target = shape({ code: one(targetSchemas), templateVersion: filled, fingerprint: filled, fields: list(shape({ key: filled, type: one(sourceTypes), required: flag, writable: flag, defaultable: flag })) })
const mapping = shape({ head, connector: connectorRef, content: mappingContent, target, canDryRun: flag, otherVersions: others(mappingContent) })
const paged = { offset: whole(0), limit: version, hasMore: flag, canWrite: flag }, row = { id: guid, code: filled, versionNo: version, approvedVersionNo: maybe(version), state, runtimeState: one(runtimeStates), savedAt: timestamp }
const connectorPage = shape({ ...paged, allowList, items: list(shape({ ...row, company, name: maybe(filled), connectorType: maybe(one(connectorTypes)), direction: maybe(one(directions)), healthState: one(healthStates) })) })
const mappingPage = shape({ ...paged, items: list(shape({ ...row, connector: connectorRef, targetSchema: one(targetSchemas), entries: whole(0) })) })
const connectorOptions = shape({ companies: list(company), people: list(person), endpoints: list(shape({ companyId: guid, code: filled, address: filled })) })
const mappingOptions = shape({ connectors: list(connectorRef), targets: list(target) })
const dryRun = shape({ outcome: one(['MAPPED', ...errorPolicies]), codes: list(filled), results: list(shape({ targetField: filled, state: one([...sampleStates, 'ERROR']), value: maybe(text), code: maybe(filled), defaultApplied: flag })) })

function decoded<T>(valid: (v: unknown) => boolean, v: unknown): T { if (!valid(v)) throw new ApiError(502, 'invalid_integration_contract'); return v as T }
type Use = { approvedVersionNo: number | null; runtimeState: string; healthState?: string }
const honest = (v: Use) => (v.approvedVersionNo !== null || v.runtimeState === 'NOT_CONFIGURED') && (v.healthState !== 'HEALTHY' || v.runtimeState === 'ACTIVE' || v.runtimeState === 'PAUSED')
export function decodeConnector(v: unknown, id?: string): Connector {
  const value = decoded<Connector>(connector, v)
  const hidden = value.securityFields === 'ACCESS_REQUIRED' && (value.endpoint !== null || [value.content, ...value.otherVersions.map(o => o.content)].some(c => c.endpointPolicyCode !== null || c.secretRef !== null))
  if (hidden || !honest(value.head) || id !== undefined && value.head.id !== id) throw new ApiError(502, 'invalid_integration_contract')
  return value
}
export function decodeMapping(v: unknown, id?: string): Mapping {
  const value = decoded<Mapping>(mapping, v)
  if (!honest(value.head) || value.target.code !== value.content.targetSchema || id !== undefined && value.head.id !== id) throw new ApiError(502, 'invalid_integration_contract')
  return value
}
function rows<T extends { items: Use[] }>(value: T): T { if (!value.items.every(honest)) throw new ApiError(502, 'invalid_integration_contract'); return value }
export const decodeConnectorPage = (v: unknown) => rows(decoded<ConnectorPage>(connectorPage, v))
export const decodeMappingPage = (v: unknown) => rows(decoded<MappingPage>(mappingPage, v))
export const decodeConnectorOptions = (v: unknown) => decoded<ConnectorOptions>(connectorOptions, v)
export const decodeMappingOptions = (v: unknown) => decoded<MappingOptions>(mappingOptions, v)
export function decodeDryRun(v: unknown): DryRun {
  const value = decoded<DryRun>(dryRun, v)
  // A run with an error is never shown as assigned.
  if (value.outcome === 'MAPPED' && (value.codes.length > 0 || value.results.some(r => r.state === 'ERROR'))) throw new ApiError(502, 'invalid_integration_contract')
  return value
}

export const connectorPath = 'integration/connectors', mappingPath = 'integration/mappings'
const at = (path: string, offset: number) => `${path}?offset=${Math.max(0, Math.trunc(offset))}`
export const integrationApi = {
  connectors: async (offset: number, signal: AbortSignal) => decodeConnectorPage(await request<unknown>(at(connectorPath, offset), signal)),
  connector: async (id: string, signal: AbortSignal) => decodeConnector(await request<unknown>(`${connectorPath}/${id}`, signal), id),
  connectorOptions: async (signal: AbortSignal) => decodeConnectorOptions(await request<unknown>('integration/connector-options', signal)),
  mappings: async (offset: number, signal: AbortSignal) => decodeMappingPage(await request<unknown>(at(mappingPath, offset), signal)),
  mapping: async (id: string, signal: AbortSignal) => decodeMapping(await request<unknown>(`${mappingPath}/${id}`, signal), id),
  mappingOptions: async (signal: AbortSignal) => decodeMappingOptions(await request<unknown>('integration/mapping-options', signal)),
}
// Nothing is preset: every answer comes from a person.
export const emptyConnector = (): ConnectorContent => ({ name: null, connectorType: null, direction: null, protocol: null, authType: null, endpointPolicyCode: null, secretRef: null, domainCodes: [], schedule: null, criticality: null, ownerId: null, notes: null })
export const emptyMapping = (targetSchema: string): MappingContent => ({ targetSchema, sourceFields: [], entries: [], identityPaths: [] })
