import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'
import { conditionMatches, conditionOperators, type FieldCondition, type FieldState, type RecordAttribute } from './dynamic-field-conditions'

// v6 system-lookups, dynamic-fields, report-builder/saved-reports/scheduled-reports and system-branding client contract.
// Closed server shapes: an unknown enum value or a missing member is a contract failure (502), never coerced.
export const definitionKinds = ['LOOKUP_LIST', 'FIELD_SET', 'SEVERITY_POLICY'] as const
export type DefinitionKind = typeof definitionKinds[number]
export const definitionStates = ['DRAFT', 'PUBLISHED', 'SUPERSEDED', 'WITHDRAWN'] as const
export const fieldTypes = ['TEXT', 'NUMBER', 'DATE', 'LOOKUP', 'BOOLEAN'] as const
// UAT4-SEVERITY-POLICY-20261207: a tenant's safety-event severity → outcome mapping (UNASSESSED is not configurable: always review).
export const policySeverities = ['LOW', 'MEDIUM', 'HIGH', 'CRITICAL'] as const
export const severityOutcomes = ['NOT_BLOCKING', 'REVIEW_REQUIRED', 'BLOCKING'] as const
export type SeverityRule = { severity: typeof policySeverities[number]; outcome: typeof severityOutcomes[number] }
export type FieldType = typeof fieldTypes[number]
export const cadences = ['DAILY', 'WEEKLY', 'MONTHLY'] as const
export type Cadence = typeof cadences[number]
export const palettes = ['harbor', 'emerald', 'ocean', 'graphite'] as const
export const modes = ['system', 'light', 'dark'] as const

// UXF-08: labelEn / helpEn / nameEn are the optional English wordings; the server leaves them out when not recorded.
export type LookupItem = { code: string; label: string; active: boolean; order: number; labelEn?: string | null }
export type FieldDefinition = { key: string; label: string; type: FieldType; required: boolean; listCode: string | null; order: number; active: boolean; help: string | null
  visibleWhen: FieldCondition | null; requiredWhen: FieldCondition | null; labelEn?: string | null; helpEn?: string | null }
export type DefinitionContent = { name: string | null; items: LookupItem[]; fields: FieldDefinition[]; severities?: SeverityRule[] | null; nameEn?: string | null }
export type Definition = { id: string; kind: DefinitionKind; code: string; revision: number; version: number; state: typeof definitionStates[number]; content: DefinitionContent
  hash: string; missing: string[]; savedAt: string; provenance: string; approvedAt: string | null; effectiveFrom: string | null; effectiveTo: string | null; inForce: boolean
  inUse: string[]; canEdit: boolean; canPublish: boolean; canWithdraw: boolean }
export type DefinitionList = { kind: DefinitionKind; items: Definition[]; systemLists: { code: string; codes: string[] }[]; recordTypes: string[]; fieldTypes: FieldType[]
  canDraft: boolean; canApprove: boolean; recordAttributes: Record<string, RecordAttribute[]> }
export type FieldOption = { code: string; label: string | null; active: boolean; labelEn?: string | null }
export type DynamicField = { key: string; label: string; type: FieldType; required: boolean; active: boolean; help: string | null; order: number; listCode: string | null
  systemList: boolean; options: FieldOption[]; visibleWhen: FieldCondition | null; requiredWhen: FieldCondition | null; state: FieldState; labelEn?: string | null; helpEn?: string | null }
export type DynamicValues = { recordType: string; recordId: string; vesselId: string; fieldSetRevision: number | null; fields: DynamicField[]; values: Record<string, string | null>
  missing: string[]; version: number | null; revision: number; editable: boolean; attributes: Record<string, { type: string; value: string | null }> }

export type ReportDesign = { columns: string[]; vesselId: string | null; periodDays: number | null; groupBy: string | null }
export type ReportSchedule = { id: string; cadence: Cadence; minuteOfDay: number; weekday: number | null; monthDay: number | null; active: boolean; nextRunAt: string
  lastRunAt: string | null; revision: number; version: number; emailDelivery: boolean
  // NP-10: why the server paused the schedule (null: not paused), failures in a row and the earliest next attempt after an error.
  pausedReason: PauseReason | null; pausedAt: string | null; consecutiveFailures: number; retryAt: string | null }
export const pauseReasons = ['owner_unavailable', 'owner_permission_lost', 'owner_email_unverified', 'repeated_failures'] as const
export type PauseReason = typeof pauseReasons[number]
// A paused schedule the reader may start again: an own one, or (config.approve) another person's.
export type PausedSchedule = { scheduleId: string; definitionId: string; definitionName: string; ownerName: string | null; mine: boolean; pausedReason: PauseReason; pausedAt: string
  consecutiveFailures: number; revision: number; version: number }
// NP-10: EMAIL = this server sends the report e-mail; IN_APP_ONLY = only the ready-reports box is filled.
export const deliveries = ['EMAIL', 'IN_APP_ONLY'] as const
export type Delivery = typeof deliveries[number]
export const deliveryStates = ['PENDING', 'SENT', 'FAILED', 'NOT_CONFIGURED'] as const
export type DeliveryState = typeof deliveryStates[number]
export type ReportDefinition = { id: string; name: string; sourceReportId: string; design: ReportDesign; sharedRoles: string[]; mine: boolean; state: 'ACTIVE' | 'ARCHIVED'
  revision: number; version: number; savedAt: string; sourceAvailable: boolean; schedule: ReportSchedule | null }
export type ReportSource = { id: string; columns: string[]; periodField: string | null }
export type ReportCenter = { sources: ReportSource[]; definitions: ReportDefinition[]; vessels: { id: string; code: string; name: string; kind: string }[]; roles: string[]
  canShare: boolean; canExport: boolean; dueRuns: number; delivery: Delivery; emailAddressVerified: boolean; canResumeOthers: boolean; pausedSchedules: PausedSchedule[] }
export type ReportRow = { cells: (string | null)[]; withheld: string[] }
export type ReportResult = { definitionId: string; asOf: string; from: string | null; to: string | null; columns: string[]; grouped: boolean; rows: ReportRow[]; total: number
  offset: number; limit: number; hasMore: boolean; coverage: { vessels: number; read: number; notCollected: number; unreadable: number; partial: boolean }; basis: string }
export type ReportRun = { id: string; definitionId: string; definitionName: string | null; trigger: 'MANUAL' | 'SCHEDULED'; dueAt: string | null; producedAt: string
  state: 'READY' | 'REFUSED'; failureCode: string | null; rowCount: number; deliveryState: DeliveryState | null; deliveryFailureCode: string | null }
export type ReportInbox = { items: ReportRun[]; dueRuns: number; delivery: Delivery }
export type Branding = { configured: boolean; displayName: string | null; shortName: string | null; palette: typeof palettes[number]; mode: typeof modes[number]; revision: number
  version: number | null; savedAt: string | null; palettes: string[]; modes: string[]; canEdit: boolean; logoState: 'NONE' | 'PRESENT'; logo: TenantLogo | null; logoLimits: LogoLimits }
// UXF-04: the tenant logo (served by the API, typed by its own bytes) and the limits the server checks.
export type TenantLogo = { url: string; type: string; width: number; height: number; bytes: number }
export type LogoLimits = { types: string[]; maxBytes: number; minPixels: number; maxWidth: number; maxHeight: number; wideWidth: number; wideHeight: number; square: number }

function fail(): never { throw new ApiError(502, 'invalid_config_contract') }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const has = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && keys.every(k => Object.hasOwn(v, k))
const str = (v: unknown, max = 4000): v is string => typeof v === 'string' && v.length <= max
const nstr = (v: unknown, max = 4000) => v === null || str(v, max)
// UXF-08: a member that older servers leave out.
const optional = (v: unknown, max = 4000) => v === undefined || nstr(v, max)
const int = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const bool = (v: unknown): v is boolean => typeof v === 'boolean'
const time = (v: unknown) => typeof v === 'string' && timestamp(v)
const ntime = (v: unknown) => v === null || time(v)
const oneOf = <T extends readonly string[]>(v: unknown, values: T): v is T[number] => typeof v === 'string' && values.includes(v)
const strings = (v: unknown, max = 500): string[] => { if (!Array.isArray(v) || v.length > max || v.some(x => !str(x, 200))) fail(); return v as string[] }
const list = <T,>(v: unknown, item: (x: unknown) => T, max = 2000): T[] => { if (!Array.isArray(v) || v.length > max) fail(); return v.map(item) }

// UAT3-DYNFIELD-CONDITIONS-20261207: a closed condition; revisions stored before conditions existed carry no member (read as none).
function condition(v: unknown): FieldCondition | null {
  if (v === undefined || v === null) return null
  if (!has(v, ['match', 'clauses']) || !oneOf(v.match, conditionMatches)) fail()
  return { match: v.match, clauses: list(v.clauses, c => {
    if (!has(c, ['field', 'operator']) || !str(c.field, 40) || !oneOf(c.operator, conditionOperators)) fail()
    return { field: c.field, operator: c.operator, values: c.values === undefined || c.values === null ? null : strings(c.values, 50) }
  }, 10) }
}
function state(v: unknown): FieldState {
  if (!has(v, ['visible', 'required', 'review', 'hiddenValue']) || !bool(v.visible) || !bool(v.required) || !bool(v.review) || !bool(v.hiddenValue)) fail()
  return { visible: v.visible, required: v.required, review: v.review, hiddenValue: v.hiddenValue }
}

function content(v: unknown): DefinitionContent {
  if (!has(v, ['name', 'items', 'fields']) || !nstr(v.name, 200) || !optional(v.nameEn, 200)) fail()
  return { name: v.name as string | null, ...(typeof v.nameEn === 'string' ? { nameEn: v.nameEn } : {}),
    items: list(v.items, i => { if (!has(i, ['code', 'label', 'active', 'order']) || !str(i.code, 40) || !str(i.label, 200) || !bool(i.active) || !int(i.order) || !optional(i.labelEn, 200)) fail(); return i as unknown as LookupItem }),
    fields: list(v.fields, f => { if (!has(f, ['key', 'label', 'type', 'required', 'listCode', 'order', 'active', 'help']) || !str(f.key, 40) || !str(f.label, 200) || !oneOf(f.type, fieldTypes) ||
      !bool(f.required) || !nstr(f.listCode, 40) || !int(f.order) || !bool(f.active) || !nstr(f.help, 400) || !optional(f.labelEn, 200) || !optional(f.helpEn, 400)) fail()
      return { ...(f as unknown as FieldDefinition), visibleWhen: condition(f.visibleWhen), requiredWhen: condition(f.requiredWhen) } }),
    severities: v.severities === undefined || v.severities === null ? null : list(v.severities, r => {
      if (!has(r, ['severity', 'outcome']) || !oneOf(r.severity, policySeverities) || !oneOf(r.outcome, severityOutcomes)) fail()
      return { severity: r.severity, outcome: r.outcome } }, 10) }
}
// UAT4-FIELDS-ATTR-20261207: the per-host attribute registry; absent from older servers (read as none).
function recordAttributes(v: unknown): Record<string, RecordAttribute[]> {
  if (v === undefined || v === null) return {}
  if (!object(v)) fail()
  return Object.fromEntries(Object.entries(v).map(([type, attributes]) => [type, list(attributes, a => {
    if (!has(a, ['key', 'type', 'listCode']) || !str(a.key, 40) || !oneOf(a.type, fieldTypes) || !nstr(a.listCode, 40)) fail()
    return { key: a.key, type: a.type, listCode: a.listCode as string | null } }, 20)]))
}
export function decodeDefinition(v: unknown): Definition {
  if (!has(v, ['id', 'kind', 'code', 'revision', 'version', 'state', 'content', 'hash', 'missing', 'savedAt', 'provenance', 'approvedAt', 'effectiveFrom', 'effectiveTo', 'inForce', 'inUse',
    'canEdit', 'canPublish', 'canWithdraw']) || !isGuid(v.id) || !oneOf(v.kind, definitionKinds) || !str(v.code, 40) || !int(v.revision, 1) || !int(v.version) ||
    !oneOf(v.state, definitionStates) || !str(v.hash, 64) || !time(v.savedAt) || !str(v.provenance, 40) || !ntime(v.approvedAt) || !ntime(v.effectiveFrom) || !ntime(v.effectiveTo) ||
    !bool(v.inForce) || !bool(v.canEdit) || !bool(v.canPublish) || !bool(v.canWithdraw)) fail()
  // A draft is never in force; a published revision always has its start.
  if (v.state === 'DRAFT' && (v.inForce || v.approvedAt !== null) || v.state === 'PUBLISHED' && v.effectiveFrom === null) fail()
  return { ...(v as unknown as Definition), content: content(v.content), missing: strings(v.missing), inUse: strings(v.inUse, 2000) }
}
export function decodeDefinitionList(v: unknown): DefinitionList {
  if (!has(v, ['kind', 'items', 'systemLists', 'recordTypes', 'fieldTypes', 'canDraft', 'canApprove']) || !oneOf(v.kind, definitionKinds) || !bool(v.canDraft) || !bool(v.canApprove)) fail()
  return { kind: v.kind, items: list(v.items, decodeDefinition, 300),
    systemLists: list(v.systemLists, s => { if (!has(s, ['code', 'codes']) || !str(s.code, 40)) fail(); return { code: s.code, codes: strings(s.codes) } }, 20),
    recordTypes: strings(v.recordTypes, 20), fieldTypes: strings(v.fieldTypes, 10).map(t => oneOf(t, fieldTypes) ? t : fail()), canDraft: v.canDraft, canApprove: v.canApprove,
    recordAttributes: recordAttributes(v.recordAttributes) }
}
export function decodeValues(v: unknown): DynamicValues {
  if (!has(v, ['recordType', 'recordId', 'vesselId', 'fieldSetRevision', 'fields', 'values', 'missing', 'version', 'revision', 'editable']) || !str(v.recordType, 40) || !isGuid(v.recordId) ||
    !isGuid(v.vesselId) || !(v.fieldSetRevision === null || int(v.fieldSetRevision, 1)) || !object(v.values) || !(v.version === null || int(v.version)) || !int(v.revision) || !bool(v.editable)) fail()
  const fields = list(v.fields, f => {
    if (!has(f, ['key', 'label', 'type', 'required', 'active', 'help', 'order', 'listCode', 'systemList', 'options']) || !str(f.key, 40) || !str(f.label, 200) || !oneOf(f.type, fieldTypes) ||
      !bool(f.required) || !bool(f.active) || !nstr(f.help, 400) || !int(f.order) || !nstr(f.listCode, 40) || !bool(f.systemList)) fail()
    return { ...(f as unknown as DynamicField), options: list(f.options, o => { if (!has(o, ['code', 'label', 'active']) || !str(o.code, 40) || !nstr(o.label, 200) || !bool(o.active)) fail(); return o as unknown as FieldOption }, 500),
      visibleWhen: condition(f.visibleWhen), requiredWhen: condition(f.requiredWhen), state: state(f.state) }
  }, 40)
  const values: Record<string, string | null> = {}
  for (const [key, value] of Object.entries(v.values)) { if (!nstr(value, 1000) || !fields.some(f => f.key === key)) fail(); values[key] = value as string | null }
  return { recordType: v.recordType, recordId: v.recordId, vesselId: v.vesselId, fieldSetRevision: v.fieldSetRevision as number | null, fields, values, missing: strings(v.missing),
    version: v.version as number | null, revision: v.revision, editable: v.editable, attributes: attributeValues(v.attributes) }
}
function attributeValues(v: unknown): Record<string, { type: string; value: string | null }> {
  if (v === undefined || v === null) return {}
  if (!object(v)) fail()
  return Object.fromEntries(Object.entries(v).map(([key, a]) => {
    if (!has(a, ['type', 'value']) || !oneOf(a.type, fieldTypes) || !nstr(a.value, 1000)) fail()
    return [key, { type: a.type, value: a.value as string | null }] }))
}
export function decodeSchedule(v: unknown): ReportSchedule {
  if (!has(v, ['id', 'cadence', 'minuteOfDay', 'weekday', 'monthDay', 'active', 'nextRunAt', 'lastRunAt', 'revision', 'version', 'pausedReason', 'pausedAt', 'consecutiveFailures', 'retryAt']) ||
    !isGuid(v.id) || !oneOf(v.cadence, cadences) ||
    !int(v.minuteOfDay) || !(v.weekday === null || int(v.weekday, 1)) || !(v.monthDay === null || int(v.monthDay, 1)) || !bool(v.active) || !time(v.nextRunAt) || !ntime(v.lastRunAt) ||
    !int(v.revision, 1) || !int(v.version) || !bool(v.emailDelivery) || !(v.pausedReason === null || oneOf(v.pausedReason, pauseReasons)) || !ntime(v.pausedAt) ||
    (v.pausedReason === null) !== (v.pausedAt === null) || v.pausedReason !== null && v.active || !int(v.consecutiveFailures) || !ntime(v.retryAt)) fail()
  return v as unknown as ReportSchedule
}
function paused(v: unknown): PausedSchedule {
  if (!has(v, ['scheduleId', 'definitionId', 'definitionName', 'ownerName', 'mine', 'pausedReason', 'pausedAt', 'consecutiveFailures', 'revision', 'version']) || !isGuid(v.scheduleId) ||
    !isGuid(v.definitionId) || !str(v.definitionName, 200) || !nstr(v.ownerName, 400) || !bool(v.mine) || !oneOf(v.pausedReason, pauseReasons) || !time(v.pausedAt) ||
    !int(v.consecutiveFailures) || !int(v.revision, 1) || !int(v.version)) fail()
  return v as unknown as PausedSchedule
}
export function decodeReportDefinition(v: unknown): ReportDefinition {
  if (!has(v, ['id', 'name', 'sourceReportId', 'design', 'sharedRoles', 'mine', 'state', 'revision', 'version', 'savedAt', 'sourceAvailable', 'schedule']) || !isGuid(v.id) || !str(v.name, 200) ||
    !str(v.sourceReportId, 16) || !has(v.design, ['columns', 'vesselId', 'periodDays', 'groupBy']) || !bool(v.mine) || !oneOf(v.state, ['ACTIVE', 'ARCHIVED'] as const) || !int(v.revision, 1) ||
    !int(v.version) || !time(v.savedAt) || !bool(v.sourceAvailable)) fail()
  const d = v.design
  if (!(d.vesselId === null || isGuid(d.vesselId)) || !(d.periodDays === null || int(d.periodDays, 1)) || !nstr(d.groupBy, 40)) fail()
  return { ...(v as unknown as ReportDefinition), design: { columns: strings(d.columns, 40), vesselId: d.vesselId as string | null, periodDays: d.periodDays as number | null, groupBy: d.groupBy as string | null },
    sharedRoles: strings(v.sharedRoles, 9), schedule: v.schedule === null ? null : decodeSchedule(v.schedule) }
}
export function decodeCenter(v: unknown): ReportCenter {
  if (!has(v, ['sources', 'definitions', 'vessels', 'roles', 'canShare', 'canExport', 'dueRuns', 'delivery', 'emailAddressVerified', 'canResumeOthers', 'pausedSchedules']) || !bool(v.canShare) ||
    !bool(v.canExport) || !int(v.dueRuns) || !oneOf(v.delivery, deliveries) || !bool(v.emailAddressVerified) || !bool(v.canResumeOthers)) fail()
  return { sources: list(v.sources, s => { if (!has(s, ['id', 'columns', 'periodField']) || !str(s.id, 16) || !nstr(s.periodField, 40)) fail(); return { id: s.id, columns: strings(s.columns, 40), periodField: s.periodField as string | null } }, 20),
    definitions: list(v.definitions, decodeReportDefinition, 500),
    vessels: list(v.vessels, x => { if (!has(x, ['id', 'code', 'name', 'kind']) || !isGuid(x.id) || !str(x.code, 200) || !str(x.name, 400) || !str(x.kind, 10)) fail(); return x as unknown as ReportCenter['vessels'][number] }, 1000),
    roles: strings(v.roles, 20), canShare: v.canShare, canExport: v.canExport, dueRuns: v.dueRuns, delivery: v.delivery, emailAddressVerified: v.emailAddressVerified,
    canResumeOthers: v.canResumeOthers, pausedSchedules: list(v.pausedSchedules, paused, 100) }
}
export function decodeResult(v: unknown): ReportResult {
  if (!has(v, ['definitionId', 'asOf', 'from', 'to', 'columns', 'grouped', 'rows', 'total', 'offset', 'limit', 'hasMore', 'coverage', 'basis']) || !isGuid(v.definitionId) || !time(v.asOf) ||
    !nstr(v.from, 10) || !nstr(v.to, 10) || !bool(v.grouped) || !int(v.total) || !int(v.offset) || !int(v.limit) || !bool(v.hasMore) || !str(v.basis, 40) ||
    !has(v.coverage, ['vessels', 'read', 'notCollected', 'unreadable', 'partial'])) fail()
  const columns = strings(v.columns, 40)
  const rows = list(v.rows, r => { if (!has(r, ['cells', 'withheld']) || !Array.isArray(r.cells) || r.cells.length !== columns.length || r.cells.some(c => !nstr(c, 4000))) fail()
    return { cells: r.cells as (string | null)[], withheld: strings(r.withheld, 40) } }, 2000)
  return { ...(v as unknown as ReportResult), columns, rows }
}
function run(v: unknown): ReportRun {
  if (!has(v, ['id', 'definitionId', 'definitionName', 'trigger', 'dueAt', 'producedAt', 'state', 'failureCode', 'rowCount']) || !isGuid(v.id) || !isGuid(v.definitionId) ||
    !nstr(v.definitionName, 200) || !oneOf(v.trigger, ['MANUAL', 'SCHEDULED'] as const) || !ntime(v.dueAt) || !time(v.producedAt) || !oneOf(v.state, ['READY', 'REFUSED'] as const) ||
    !nstr(v.failureCode, 64) || !int(v.rowCount) || (v.state === 'REFUSED') !== (v.failureCode !== null) ||
    !(v.deliveryState === null || oneOf(v.deliveryState, deliveryStates)) || !nstr(v.deliveryFailureCode, 64) || v.deliveryState === null && v.deliveryFailureCode !== null) fail()
  return v as unknown as ReportRun
}
export function decodeInbox(v: unknown): ReportInbox {
  if (!has(v, ['items', 'dueRuns', 'delivery']) || !int(v.dueRuns) || !oneOf(v.delivery, deliveries)) fail()
  return { items: list(v.items, run, 50), dueRuns: v.dueRuns, delivery: v.delivery }
}
export function decodeRunDetail(v: unknown): { run: ReportRun; result: ReportResult | null } {
  if (!has(v, ['run', 'result'])) fail()
  return { run: run(v.run), result: v.result === null ? null : decodeResult(v.result) }
}
export function decodeBranding(v: unknown): Branding {
  if (!has(v, ['configured', 'displayName', 'shortName', 'palette', 'mode', 'revision', 'version', 'savedAt', 'palettes', 'modes', 'canEdit', 'logoState']) || !bool(v.configured) ||
    !nstr(v.displayName, 80) || !nstr(v.shortName, 4) || !oneOf(v.palette, palettes) || !oneOf(v.mode, modes) || !int(v.revision) || !(v.version === null || int(v.version)) ||
    !ntime(v.savedAt) || !bool(v.canEdit) || !oneOf(v.logoState, ['NONE', 'PRESENT'] as const) || v.configured !== (v.displayName !== null)) fail()
  return { ...(v as unknown as Branding), palettes: strings(v.palettes, 10), modes: strings(v.modes, 10), logo: logoOf(v.logo, v.logoState === 'PRESENT'), logoLimits: limitsOf(v.logoLimits) }
}
function logoOf(v: unknown, present: boolean): TenantLogo | null {
  if (!present) { if (v !== null && v !== undefined) fail(); return null }
  if (!has(v, ['url', 'type', 'width', 'height', 'bytes']) || !str(v.url, 200) || !v.url.startsWith('/api/v1/tenant-branding/logo') || !oneOf(v.type, ['image/png', 'image/jpeg'] as const) ||
    !int(v.width, 1) || !int(v.height, 1) || !int(v.bytes, 1)) fail()
  return { url: v.url, type: v.type, width: v.width, height: v.height, bytes: v.bytes }
}
function limitsOf(v: unknown): LogoLimits {
  const keys = ['maxBytes', 'minPixels', 'maxWidth', 'maxHeight', 'wideWidth', 'wideHeight', 'square'] as const
  if (!has(v, ['types', ...keys]) || keys.some(k => !int(v[k], 1))) fail()
  return { ...(v as unknown as LogoLimits), types: strings(v.types, 10) }
}

/** A refusal keeps its field errors (validation_failed) and the missing list of a 422 as `errors[path]`. */
export async function command<T>(path: string, method: 'POST' | 'PUT', body: unknown, csrf: string, key: string, decode: (v: unknown) => T, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`/api/v1/${path}`, { credentials: 'same-origin', signal, method,
    headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) })
  let parsed: unknown = null
  try { parsed = await response.json() } catch { /* Proxy errors need not be JSON. */ }
  if (!response.ok) {
    const f = object(parsed) ? parsed : {}
    const errors: Record<string, string[]> = {}
    if (object(f.errors)) for (const [k, val] of Object.entries(f.errors)) if (Array.isArray(val)) errors[k] = val.filter((x): x is string => typeof x === 'string')
    if (Array.isArray(f.missing)) for (const m of f.missing) if (typeof m === 'string') errors[m] = [typeof f.code === 'string' ? f.code : 'required']
    throw new ApiError(response.status, typeof f.code === 'string' ? f.code : 'request_failed', errors, typeof f.correlationId === 'string' ? f.correlationId : undefined)
  }
  return decode(parsed)
}

const guid = (id: string) => { if (!isGuid(id)) throw new ApiError(400, 'invalid_context'); return id }
export const configApi = {
  definitions: async (kind: DefinitionKind, signal: AbortSignal) => decodeDefinitionList(await request<unknown>(`tenant-definitions?kind=${kind}`, signal)),
  values: async (recordType: string, id: string, vessel: string, signal: AbortSignal) =>
    decodeValues(await request<unknown>(`dynamic-field-values/${encodeURIComponent(recordType)}/${guid(id)}?vesselId=${guid(vessel)}`, signal)),
  saveDefinition: (body: { id: string; kind: DefinitionKind; code: string; expectedVersion: number | null; content: DefinitionContent }, csrf: string, key: string) =>
    command('tenant-definitions', 'POST', body, csrf, key, decodeDefinition),
  decide: (id: string, body: { expectedVersion: number; contentHash: string; decision: 'PUBLISH' | 'WITHDRAW'; reason: string; effectiveFrom: string | null }, csrf: string, key: string) =>
    command(`tenant-definitions/${guid(id)}/decision`, 'POST', body, csrf, key, decodeDefinition),
  saveValues: (recordType: string, id: string, vessel: string, body: { expectedVersion: number | null; values: Record<string, string | null> }, csrf: string, key: string) =>
    command(`dynamic-field-values/${encodeURIComponent(recordType)}/${guid(id)}?vesselId=${guid(vessel)}`, 'PUT', body, csrf, key, decodeValues),
  center: async (signal: AbortSignal) => decodeCenter(await request<unknown>('reporting/definitions', signal)),
  result: async (id: string, offset: number, signal: AbortSignal) => decodeResult(await request<unknown>(`reporting/definitions/${guid(id)}/result${offset ? `?offset=${offset}` : ''}`, signal)),
  inbox: async (signal: AbortSignal) => decodeInbox(await request<unknown>('reporting/inbox', signal)),
  run: async (id: string, signal: AbortSignal) => decodeRunDetail(await request<unknown>(`reporting/inbox/${guid(id)}`, signal)),
  saveReport: (body: { id: string; expectedVersion: number | null; name: string; sourceReportId: string; design: ReportDesign; sharedRoles: string[] }, csrf: string, key: string) =>
    command('reporting/definitions', 'POST', body, csrf, key, decodeReportDefinition),
  archiveReport: (id: string, expectedVersion: number, csrf: string, key: string) => command(`reporting/definitions/${guid(id)}/archive`, 'POST', { expectedVersion }, csrf, key, decodeReportDefinition),
  saveSchedule: (body: { id: string; definitionId: string; expectedVersion: number | null; cadence: Cadence; minuteOfDay: number; weekday: number | null; monthDay: number | null; active: boolean
    emailDelivery: boolean },
    csrf: string, key: string) => command('reporting/definitions/schedules', 'POST', body, csrf, key, decodeReportDefinition),
  // NP-10: starts a schedule the server paused (own, or another person's with config.approve). The next occurrence is after now.
  resumeSchedule: (id: string, expectedVersion: number, csrf: string, key: string) => command(`reporting/definitions/schedules/${guid(id)}/resume`, 'POST', { expectedVersion }, csrf, key, decodeSchedule),
  produce: (id: string, csrf: string, key: string) => command(`reporting/definitions/${guid(id)}/runs`, 'POST', { id: crypto.randomUUID() }, csrf, key, decodeRunDetail),
  produceDue: (csrf: string, key: string) => command('reporting/inbox/due', 'POST', { id: crypto.randomUUID() }, csrf, key, decodeInbox),
  // UAT4-XLSX-HEADERS-20261207: the server writes the XLSX header row in the request language (TR or EN; other locales read English).
  exportHref: (id: string, format: 'csv' | 'xlsx', language?: string) =>
    `/api/v1/reporting/definitions/${guid(id)}/export?format=${format}${language ? `&lang=${language === 'tr' ? 'tr' : 'en'}` : ''}`,
  branding: async (signal: AbortSignal) => decodeBranding(await request<unknown>('tenant-branding', signal)),
  saveBranding: (body: { expectedVersion: number | null; displayName: string; shortName: string; palette: string; mode: string }, csrf: string, key: string) =>
    command('tenant-branding', 'POST', body, csrf, key, decodeBranding),
  // UXF-04: data is the base64 image, or null to remove the logo.
  saveLogo: (body: { expectedVersion: number; data: string | null }, csrf: string, key: string) => command('tenant-branding/logo', 'POST', body, csrf, key, decodeBranding),
}

/** `<input type="time">` value of a minute of the UTC day, and back. */
export const minuteToTime = (minute: number) => `${String(Math.floor(minute / 60)).padStart(2, '0')}:${String(minute % 60).padStart(2, '0')}`
export const timeToMinute = (value: string) => { const m = /^(\d{2}):(\d{2})$/.exec(value); return m ? Number(m[1]) * 60 + Number(m[2]) : null }
