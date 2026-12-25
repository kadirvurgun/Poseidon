import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

// SCREENS-HR / 52.01 Rev6 client contract. Closed server shapes only: an unknown enum value, an extra member or a missing
// member is a contract failure (502), never coerced. Field visibility is decided by the server: a hidden section is null.
export const sourceKinds = ['UserDeclared', 'RegistryExtract', 'Document', 'Import'] as const
const anySource = [...sourceKinds, 'Synthetic'] as const
export const personTypes = ['Unknown', 'Seafarer', 'Shore', 'Contractor'] as const
export const masterStates = ['Draft', 'Verified'] as const
export const employmentTypes = ['Employee', 'Contractor', 'Agency'] as const
const employmentStates = ['Draft', 'Active', 'Ended', 'Cancelled'] as const
export const identifierTypes = ['TradeRegistry', 'TaxId', 'Mersis', 'ImoCompanyNumber', 'Lei', 'Other'] as const
export const companyRoles = ['Employer', 'RegisteredOwner', 'Operator', 'TechnicalManager', 'CrewManager', 'CommercialManager', 'DocCompany'] as const
const companyStates = ['Draft', 'Active', 'Inactive'] as const
export const baseLocales = ['tr-TR', 'en-GB'] as const
export const assignmentKinds = ['Vessel', 'Shore'] as const
export const eventKinds = ['CheckIn', 'CheckOut'] as const
const nameStates = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable'] as const

export type Check<T> = (v: unknown) => v is T
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
export const text: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 1024
export const int: Check<number> = (v): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
export const bool: Check<boolean> = (v): v is boolean => typeof v === 'boolean'
export const guid: Check<string> = (v): v is string => isGuid(v)
// PO6-A: the account of a step. The administrative import (seed, demo fixtures, migrations) writes as the empty id, as in
// ApplicabilityFixtures, RewardFixtures and the voyage fixtures; such a step is shown as the system, never as a person.
export const SYSTEM_ACTOR = '00000000-0000-0000-0000-000000000000'
export const actor: Check<string> = (v): v is string => v === SYSTEM_ACTOR || isGuid(v)
export const isSystemActor = (id: string | null | undefined) => id === SYSTEM_ACTOR
export const time: Check<string> = (v): v is string => timestamp(v)
export const nul = <T,>(c: Check<T>): Check<T | null> => (v): v is T | null => v === null || c(v)
// UXF-08: a member a newer server adds (the English wording of a name): checked when present; an answer without it stays valid.
export const optionalMember = <T extends object, K extends string, V>(core: Check<T>, key: K, check: Check<V>): Check<T & { [P in K]?: V }> =>
  (v): v is T & { [P in K]?: V } => {
    if (!object(v) || !Object.hasOwn(v, key)) return core(v)
    const { [key]: member, ...rest } = v as Record<string, unknown>
    return check(member) && core(rest)
  }
export const one = <const T extends readonly string[]>(values: T): Check<T[number]> => (v): v is T[number] => typeof v === 'string' && values.includes(v)
export const arr = <T,>(c: Check<T>, max = 2000): Check<T[]> => (v): v is T[] => Array.isArray(v) && v.length <= max && v.every(c)
export const rec = <T extends object>(spec: { [K in keyof T]-?: Check<T[K]> }): Check<T> => (v): v is T => {
  const keys = Object.keys(spec) as (keyof T & string)[]
  return object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k) && spec[k](v[k]))
}
export function decodeHr<T>(check: Check<T>, v: unknown, valid: (x: T) => boolean = () => true): T {
  if (!check(v) || !valid(v)) throw new ApiError(502, 'invalid_hr_contract')
  return v
}

export type PersonLabel = { id: string; displayName: string | null; nameState: typeof nameStates[number] }
// A name is present only when the server says it is visible; nothing else may carry one.
const named = (v: { displayName: string | null; nameState: string | null }) => (v.nameState === 'Visible') === (v.displayName !== null)
const label0 = rec<PersonLabel>({ id: guid, displayName: nul(text), nameState: one(nameStates) })
export const labelShape: Check<PersonLabel> = (v): v is PersonLabel => label0(v) && named(v)

export type StateChange = { subjectKind: string; subjectId: string; fromState: string; toState: string; reason: string; actorId: string; recordedAt: string }
export const changeShape = rec<StateChange>({ subjectKind: text, subjectId: guid, fromState: text, toState: text, reason: text, actorId: text, recordedAt: time })
export type FieldRevision = { revision: number; field: string; value: string | null; sourceKind: typeof anySource[number]; sourceRef: string | null; reason: string | null; actorId: string; recordedAt: string }
const fieldRevision = rec<FieldRevision>({ revision: int, field: text, value: nul(text), sourceKind: one(anySource), sourceRef: nul(text), reason: nul(text), actorId: text, recordedAt: time })

export type Capabilities = { legalEntityRead: boolean; legalEntityWrite: boolean; personRead: boolean; personWrite: boolean; personVerify: boolean; identityWrite: boolean
  employmentRead: boolean; employmentWrite: boolean; employmentApprove: boolean; organizationRead: boolean; organizationWrite: boolean; organizationApprove: boolean
  assignmentRead: boolean; assignmentWrite: boolean; assignmentApprove: boolean; actualRecord: boolean; credentialRead: boolean }
export type CompanyOption = { id: string; code: string; name: string; status: typeof companyStates[number]; hrTimeZone: string | null }
export type VesselOption = { id: string; code: string; name: string }
export type PositionOption = { id: string; vesselId: string; code: string; rank: string | null; capacity: string | null; department: string | null; provenance: string }
export type LeaveCapabilities = { read: boolean; write: boolean; approve: boolean; cancelApprove: boolean; typeWrite: boolean; balanceWrite: boolean; balanceApprove: boolean
  calendarRead: boolean; absenceRead: boolean; absenceCapture: boolean; absenceVerify: boolean }
export type ContractCapabilities = { read: boolean; write: boolean; verify: boolean; activate: boolean; typeWrite: boolean; transferRead: boolean; transferWrite: boolean; transferApprove: boolean }
export type ShiftCapabilities = { templateRead: boolean; templateWrite: boolean; templateApprove: boolean; rosterRead: boolean; rosterWrite: boolean; rosterApprove: boolean
  attendanceRead: boolean; attendanceCapture: boolean; attendanceVerify: boolean; self: boolean; accountWrite: boolean; accountApprove: boolean }
export type RuleCapabilities = { read: boolean; write: boolean; approve: boolean }
export type HrWorkspace = { capabilities: Capabilities; legalEntities: CompanyOption[]; vessels: VesselOption[]; positions: PositionOption[]; truncated: boolean; leave: LeaveCapabilities
  contracts: ContractCapabilities; shifts: ShiftCapabilities; rules: RuleCapabilities }
export const workspaceShape = rec<HrWorkspace>({
  capabilities: rec<Capabilities>({ legalEntityRead: bool, legalEntityWrite: bool, personRead: bool, personWrite: bool, personVerify: bool, identityWrite: bool,
    employmentRead: bool, employmentWrite: bool, employmentApprove: bool, organizationRead: bool, organizationWrite: bool, organizationApprove: bool,
    assignmentRead: bool, assignmentWrite: bool, assignmentApprove: bool, actualRecord: bool, credentialRead: bool }),
  legalEntities: arr(rec<CompanyOption>({ id: guid, code: text, name: text, status: one(companyStates), hrTimeZone: nul(text) }), 500),
  vessels: arr(rec<VesselOption>({ id: guid, code: text, name: text }), 500),
  positions: arr(rec<PositionOption>({ id: guid, vesselId: guid, code: text, rank: nul(text), capacity: nul(text), department: nul(text), provenance: text })),
  truncated: bool,
  contracts: rec<ContractCapabilities>({ read: bool, write: bool, verify: bool, activate: bool, typeWrite: bool, transferRead: bool, transferWrite: bool, transferApprove: bool }),
  leave: rec<LeaveCapabilities>({ read: bool, write: bool, approve: bool, cancelApprove: bool, typeWrite: bool, balanceWrite: bool, balanceApprove: bool, calendarRead: bool, absenceRead: bool,
    absenceCapture: bool, absenceVerify: bool }),
  shifts: rec<ShiftCapabilities>({ templateRead: bool, templateWrite: bool, templateApprove: bool, rosterRead: bool, rosterWrite: bool, rosterApprove: bool,
    attendanceRead: bool, attendanceCapture: bool, attendanceVerify: bool, self: bool, accountWrite: bool, accountApprove: bool }),
  rules: rec<RuleCapabilities>({ read: bool, write: bool, approve: bool }),
})

export type PersonItem = PersonLabel & { personType: typeof personTypes[number]; masterState: typeof masterStates[number]
  employments: { id: string; legalEntityId: string; employeeNo: string; employmentType: typeof employmentTypes[number]; state: typeof employmentStates[number] }[] | null
  currentPlans: { assignmentId: string; kind: typeof assignmentKinds[number]; vesselId: string | null; positionId: string | null; plannedFrom: string; plannedTo: string }[] | null }
export type PersonPage = { items: PersonItem[]; offset: number; hasMore: boolean; windowTruncated: boolean; searchAvailable: boolean }
export const personPageShape = rec<PersonPage>({ items: arr(rec<PersonItem>({ id: guid, displayName: nul(text), nameState: one(nameStates), personType: one(personTypes), masterState: one(masterStates),
  employments: nul(arr(rec<NonNullable<PersonItem['employments']>[number]>({ id: guid, legalEntityId: guid, employeeNo: text, employmentType: one(employmentTypes), state: one(employmentStates) }), 10)),
  currentPlans: nul(arr(rec<NonNullable<PersonItem['currentPlans']>[number]>({ assignmentId: guid, kind: one(assignmentKinds), vesselId: nul(guid), positionId: nul(guid), plannedFrom: time, plannedTo: time }))) }), 25),
  offset: int, hasMore: bool, windowTruncated: bool, searchAvailable: bool })

export type CrewRecord = { assignmentId: string; vesselId: string; status: string }
export type PersonDetail = { id: string; personType: typeof personTypes[number]; masterState: typeof masterStates[number]; revision: number; version: number; canEdit: boolean; canVerify: boolean
  displayName: string | null; nameState: typeof nameStates[number] | null; crewRecords: CrewRecord[] | null }
export const personShape = rec<PersonDetail>({ id: guid, personType: one(personTypes), masterState: one(masterStates), revision: int, version: int, canEdit: bool, canVerify: bool,
  displayName: nul(text), nameState: nul(one(nameStates)), crewRecords: nul(arr(rec<CrewRecord>({ assignmentId: guid, vesselId: guid, status: text }), 50)) })

export type Employment = { id: string; personId: string; legalEntityId: string; employeeNo: string; employmentType: typeof employmentTypes[number]; startAt: string; endAt: string | null
  state: typeof employmentStates[number]; activatedAt: string | null; revision: number; version: number; canApprove: boolean; stateChanges: StateChange[] | null; person: PersonLabel | null }
export const employmentShape = rec<Employment>({ id: guid, personId: guid, legalEntityId: guid, employeeNo: text, employmentType: one(employmentTypes), startAt: time, endAt: nul(time),
  state: one(employmentStates), activatedAt: nul(time), revision: int, version: int, canApprove: bool, stateChanges: nul(arr(changeShape)), person: nul(labelShape) })

export type ActualEvent = { id: string; kind: typeof eventKinds[number]; occurredAt: string; originZoneId: string; origin: 'Self' | 'SupervisorReported'; quality: 'Valid' | 'Suspect'
  disposition: 'Accepted' | 'PendingReconciliation'; recordedAt: string }
export type Assignment = { id: string; employmentId: string; personId: string; legalEntityId: string; kind: typeof assignmentKinds[number]; vesselId: string | null; positionId: string | null
  plan: { plannedFrom: string; plannedTo: string; plannedZoneId: string; state: 'Planned' | 'Approved' | 'Cancelled'; plannedAt: string; approvedAt: string | null }
  actual: { status: 'NotStarted' | 'InProgress' | 'Completed'; actualFrom: string | null; actualTo: string | null; pendingReconciliation: number
    sessions: { actualFrom: string; actualTo: string | null }[]; events: ActualEvent[] }
  revision: number; version: number; canApprove: boolean; stateChanges: StateChange[] | null; person: PersonLabel | null }
export const assignmentShape = rec<Assignment>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, kind: one(assignmentKinds), vesselId: nul(guid), positionId: nul(guid),
  plan: rec<Assignment['plan']>({ plannedFrom: time, plannedTo: time, plannedZoneId: text, state: one(['Planned', 'Approved', 'Cancelled']), plannedAt: time, approvedAt: nul(time) }),
  actual: rec<Assignment['actual']>({ status: one(['NotStarted', 'InProgress', 'Completed']), actualFrom: nul(time), actualTo: nul(time), pendingReconciliation: int,
    sessions: arr(rec<Assignment['actual']['sessions'][number]>({ actualFrom: time, actualTo: nul(time) })),
    events: arr(rec<ActualEvent>({ id: guid, kind: one(eventKinds), occurredAt: time, originZoneId: text, origin: one(['Self', 'SupervisorReported']), quality: one(['Valid', 'Suspect']),
      disposition: one(['Accepted', 'PendingReconciliation']), recordedAt: time })) }),
  revision: int, version: int, canApprove: bool, stateChanges: nul(arr(changeShape)), person: nul(labelShape) })

export type Identifier = { id: string; type: typeof identifierTypes[number]; issuer: string; value: string | null; maskedValue: string; sourceKind: typeof anySource[number]; createdAt: string
  retiredAt: string | null; version: number }
export type CompanyRole = { id: string; role: typeof companyRoles[number]; vesselId: string | null; effectiveFrom: string; effectiveTo: string | null; verificationState: string
  state: 'Recorded' | 'Cancelled'; sourceKind: typeof anySource[number]; version: number }
export type LegalEntity = { id: string; code: string; name: string; legalName: string | null; countryCode: string | null; hrTimeZone: string | null; baseLocale: string | null
  status: typeof companyStates[number]; effectiveFrom: string | null; effectiveTo: string | null; revision: number; version: number; missingForActivation: string[]
  identifiers: Identifier[]; roles: CompanyRole[]; canEdit: boolean; stateChanges: StateChange[] | null }
export const legalEntityShape = rec<LegalEntity>({ id: guid, code: text, name: text, legalName: nul(text), countryCode: nul(text), hrTimeZone: nul(text), baseLocale: nul(text),
  status: one(companyStates), effectiveFrom: nul(time), effectiveTo: nul(time), revision: int, version: int, missingForActivation: arr(text, 16),
  identifiers: arr(rec<Identifier>({ id: guid, type: one(identifierTypes), issuer: text, value: nul(text), maskedValue: text, sourceKind: one(anySource), createdAt: time, retiredAt: nul(time), version: int })),
  roles: arr(rec<CompanyRole>({ id: guid, role: one(companyRoles), vesselId: nul(guid), effectiveFrom: time, effectiveTo: nul(time), verificationState: text, state: one(['Recorded', 'Cancelled']),
    sourceKind: one(anySource), version: int })),
  canEdit: bool, stateChanges: nul(arr(changeShape)) })

export type Department = { id: string; legalEntityId: string; code: string; name: string; parentId: string | null; state: 'Draft' | 'Active' | 'Retired' | 'Cancelled'; effectiveFrom: string | null
  effectiveTo: string | null; approvedAt: string | null; revision: number; version: number; canApprove: boolean; stateChanges: StateChange[] | null }
export const departmentShape = rec<Department>({ id: guid, legalEntityId: guid, code: text, name: text, parentId: nul(guid), state: one(['Draft', 'Active', 'Retired', 'Cancelled']),
  effectiveFrom: nul(time), effectiveTo: nul(time), approvedAt: nul(time), revision: int, version: int, canApprove: bool, stateChanges: nul(arr(changeShape)) })

export type Listed<T> = { items: T[]; truncated: boolean }
export const listed = <T,>(c: Check<T>) => rec<Listed<T>>({ items: arr(c, 500), truncated: bool })
const revisions = async (path: string, signal: AbortSignal): Promise<FieldRevision[]> => decodeHr(listed(fieldRevision), await request<unknown>(path, signal)).items
const same = (id: string) => (x: { id: string }) => x.id.toLowerCase() === id.toLowerCase()

export type PeopleQuery = { q: string; personType: string; masterState: string; legalEntityId: string; offset: number }
export function peoplePath(query: PeopleQuery) {
  const p = new URLSearchParams()
  if (query.q.trim()) p.set('q', query.q.trim())
  for (const k of ['personType', 'masterState', 'legalEntityId'] as const) if (query[k]) p.set(k, query[k])
  p.set('offset', String(query.offset))
  return `hr/people?${p.toString()}`
}

export const hrApi = {
  workspace: async (signal: AbortSignal) => decodeHr(workspaceShape, await request<unknown>('hr/workspace', signal)),
  people: async (query: PeopleQuery, signal: AbortSignal) => decodeHr(personPageShape, await request<unknown>(peoplePath(query), signal), x => x.items.every(named)),
  person: async (id: string, signal: AbortSignal) => decodeHr(personShape, await request<unknown>(`hr/people/${id}`, signal), x => same(id)(x) && x.nameState !== null && named(x)),
  personRevisions: (id: string, signal: AbortSignal) => revisions(`hr/people/${id}/field-revisions`, signal),
  employments: async (filter: 'personId' | 'legalEntityId', id: string, signal: AbortSignal) => decodeHr(listed(employmentShape), await request<unknown>(`hr/employments?${filter}=${id}`, signal)),
  employment: async (id: string, signal: AbortSignal) => decodeHr(employmentShape, await request<unknown>(`hr/employments/${id}`, signal), same(id)),
  assignments: async (filter: 'personId' | 'employmentId' | 'vesselId', id: string, signal: AbortSignal) =>
    decodeHr(listed(assignmentShape), await request<unknown>(`hr/assignments?${filter}=${id}`, signal)),
  // OP-03: every assignment in the reader's scope (shore and visible vessels), capped by the server with its truncated flag.
  allAssignments: async (signal: AbortSignal) => decodeHr(listed(assignmentShape), await request<unknown>('hr/assignments', signal)),
  assignment: async (id: string, signal: AbortSignal) => decodeHr(assignmentShape, await request<unknown>(`hr/assignments/${id}`, signal), same(id)),
  legalEntity: async (id: string, signal: AbortSignal) => decodeHr(legalEntityShape, await request<unknown>(`hr/legal-entities/${id}`, signal), same(id)),
  legalEntityRevisions: (id: string, signal: AbortSignal) => revisions(`hr/legal-entities/${id}/field-revisions`, signal),
  departments: async (company: string, signal: AbortSignal) => decodeHr(listed(departmentShape), await request<unknown>(`hr/departments?legalEntityId=${company}`, signal)),
  department: async (id: string, signal: AbortSignal) => decodeHr(departmentShape, await request<unknown>(`hr/departments/${id}`, signal), same(id)),
}

// One command keeps one Idempotency-Key, so a retry after an unknown outcome can never record the action twice.
export type HrCommand = { key: string; method: 'POST' | 'PUT'; path: string; body: Record<string, unknown> }
export const hrCommand = (method: HrCommand['method'], path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method, path: `hr/${path}`, body })
export async function sendHr(command: HrCommand, csrf: string, signal: AbortSignal): Promise<{ id: string }> {
  const body = await request<unknown>(command.path, signal, { method: command.method,
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': command.key }, body: JSON.stringify(command.body) })
  if (!object(body) || !isGuid(body.id)) throw new ApiError(502, 'invalid_hr_contract')
  return { id: body.id }
}

const wall = (instant: number, zone: string) => {
  const p = Object.fromEntries(new Intl.DateTimeFormat('en-GB', { timeZone: zone, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' })
    .formatToParts(instant).map(x => [x.type, x.value]))
  return `${p.year}-${p.month}-${p.day}T${p.hour}:${p.minute}`
}
export function validZone(zone: string) {
  if (zone !== 'UTC' && !/^[A-Za-z][A-Za-z_]*(?:\/[A-Za-z0-9_+-]+){1,2}$/.test(zone)) return false
  try { new Intl.DateTimeFormat('en-GB', { timeZone: zone }); return true } catch { return false }
}
// datetime-local wall time in a named IANA zone → UTC. A skipped or repeated hour has no single instant: null, never a guess.
export function zonedToIso(value: string, zone: string): string | null {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value) || !validZone(zone)) return null
  const naive = Date.parse(value + ':00Z')
  if (Number.isNaN(naive)) return null
  const hour = 3600000, found = new Set<number>()
  for (const probe of [naive - 26 * hour, naive, naive + 26 * hour]) {
    const candidate = naive - (Date.parse(wall(probe, zone) + ':00Z') - Math.floor(probe / 60000) * 60000)
    if (wall(candidate, zone) === value) found.add(candidate)
  }
  return found.size === 1 ? new Date([...found][0]).toISOString() : null
}
export const isoToZoned = (iso: string | null, zone: string) => iso && validZone(zone) ? wall(Date.parse(iso), zone) : ''
