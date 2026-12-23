import { ApiError, request } from './api'
import { command } from './config-reports-api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

// UAT5-ACCESS: tenant role editor contract (PO design 021; 54.02 Rev4 paragraphs 43-70, 153-169, 187-220, 259-271). The server decides every
// permission: the page shows module levels and the exact permissions each level maps to, and sends level choices only. Closed shapes: an unknown
// level, module, state or extra member is a contract failure (502), never coerced. Nothing here widens the caller's access.
export const roleModules = ['today', 'fleet', 'operations', 'safety-permit', 'safety-risk', 'technical', 'personnel', 'compliance', 'dashboards', 'reports', 'settings'] as const
export type RoleModule = typeof roleModules[number]
export const accessLevels = ['None', 'View', 'Create', 'Approve', 'Manage'] as const
export type AccessLevel = typeof accessLevels[number]
export const revisionStates = ['Draft', 'Published', 'Superseded', 'Discarded'] as const
export const publishBlockedReasons = ['not_publisher', 'role_draft_missing', 'role_synthetic', 'role_grants_empty', 'publisher_not_human', 'publisher_is_author',
  'self_elevation', 'exceeds_grantor_authority'] as const
export type PublishBlockedReason = typeof publishBlockedReasons[number]
export const assignBlockedReasons = ['not_manager', 'self_modification', 'configuration_managed', 'revoked'] as const
export type Levels = Record<RoleModule, AccessLevel>

export type ModuleLevel = { level: Exclude<AccessLevel, 'None'>; permissions: string[]; approvalPermissions: string[] }
export type RoleModuleInfo = { key: RoleModule; levels: ModuleLevel[] }
export type RoleSummary = { id: string; code: string; name: string; automated: boolean; synthetic: boolean; publishedRevision: number | null; published: Levels
  draftRevision: number | null; draftAuthor: string | null; assignedCount: number; createdAt: string
  // UXF-10: user-group links, the retire time (a retired role grants nothing and is never assigned again) and the role's version (retire fence).
  groupCount: number; retiredAt: string | null; version: number }
export type SystemRole = { code: string; roleId: string; levels: Levels; permissionCount: number }
// authorMaxLevels (SYSADMIN-01): per module, the highest level the caller can put into a role in full; the editor disables higher levels.
export type RoleCatalog = { modules: RoleModuleInfo[]; levels: AccessLevel[]; roles: RoleSummary[]; systemRoles: SystemRole[]; canDraft: boolean; canPublish: boolean
  canAssign: boolean; actorId: string; authorMaxLevels: Levels }
export type RoleRevision = { revision: number; state: typeof revisionStates[number]; grants: Levels; permissions: string[]; contentHash: string; reason: string
  sourceRevision: number | null; authorId: string; createdAt: string; savedAt: string; publishedBy: string | null; publishedAt: string | null; version: number }
export type RoleDiff = { added: string[]; removed: string[]; modules: { module: RoleModule; before: AccessLevel; after: AccessLevel }[] }
export type RoleMember = { assignmentId: string; membershipId: string; accountId: string; assignedAt: string; assignedBy: string; version: number }
export type RoleDetail = { role: RoleSummary; published: RoleRevision | null; draft: RoleRevision | null; draftDiff: RoleDiff | null; history: RoleRevision[]
  members: RoleMember[]; canEditDraft: boolean; publishBlockedReason: PublishBlockedReason | null }
export type MemberRoles = { membershipId: string; roles: { assignmentId: string; roleId: string; code: string; name: string; publishedRevision: number | null; version: number }[]
  rolePermissions: string[]; editable: boolean; editBlockedReason: typeof assignBlockedReasons[number] | null }

function fail(): never { throw new ApiError(502, 'invalid_access_role_contract') }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> =>
  object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const text = (v: unknown, max = 1000): v is string => typeof v === 'string' && v.length > 0 && v.length <= max
const int = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const bool = (v: unknown): v is boolean => typeof v === 'boolean'
const oneOf = <T extends readonly string[]>(v: unknown, values: T): v is T[number] => typeof v === 'string' && values.includes(v)
const time = (v: unknown): v is string => typeof v === 'string' && timestamp(v)
const permission = (v: unknown): v is string => typeof v === 'string' && /^[a-z][a-z0-9_]*(?:\.[a-z0-9_]+)+$/.test(v) && v.length <= 64
const list = <T,>(v: unknown, item: (x: unknown) => T, max = 2000): T[] => { if (!Array.isArray(v) || v.length > max) fail(); return v.map(item) }
const permissions = (v: unknown) => list(v, x => { if (!permission(x)) fail(); return x as string })
// A system-authored synthetic draft has no person id; the server sends the nil id, never a guessed person.
const NIL = '00000000-0000-0000-0000-000000000000'
const actor = (v: unknown): v is string => isGuid(v) || v === NIL
const nullable = <T,>(v: unknown, ok: (x: unknown) => x is T): T | null => v === null ? null : ok(v) ? v : fail()

function levels(v: unknown): Levels {
  if (!exact(v, roleModules)) fail()
  return Object.fromEntries(roleModules.map(m => { if (!oneOf(v[m], accessLevels)) fail(); return [m, v[m]] })) as Levels
}

function summary(v: unknown): RoleSummary {
  if (!exact(v, ['id', 'code', 'name', 'automated', 'synthetic', 'publishedRevision', 'published', 'draftRevision', 'draftAuthor', 'assignedCount', 'createdAt',
    'groupCount', 'retiredAt', 'version']) ||
    !isGuid(v.id) || !text(v.code, 64) || !/^[A-Z][A-Z0-9_]{2,63}$/.test(v.code) || !text(v.name, 120) || !bool(v.automated) || !bool(v.synthetic) ||
    !int(v.assignedCount) || !time(v.createdAt) || !int(v.groupCount) || !int(v.version)) fail()
  return { id: v.id, code: v.code, name: v.name, automated: v.automated, synthetic: v.synthetic, publishedRevision: nullable(v.publishedRevision, (x): x is number => int(x, 1)),
    published: levels(v.published), draftRevision: nullable(v.draftRevision, (x): x is number => int(x, 1)), draftAuthor: nullable(v.draftAuthor, actor),
    assignedCount: v.assignedCount, createdAt: v.createdAt, groupCount: v.groupCount, retiredAt: nullable(v.retiredAt, time), version: v.version }
}

export function decodeRoleCatalog(v: unknown): RoleCatalog {
  if (!exact(v, ['modules', 'levels', 'roles', 'systemRoles', 'canDraft', 'canPublish', 'canAssign', 'actorId', 'authorMaxLevels']) || !bool(v.canDraft) || !bool(v.canPublish) ||
    !bool(v.canAssign) || !isGuid(v.actorId)) fail()
  const modules = list(v.modules, m => {
    if (!exact(m, ['key', 'levels']) || !oneOf(m.key, roleModules)) fail()
    return { key: m.key, levels: list(m.levels, l => {
      if (!exact(l, ['level', 'permissions', 'approvalPermissions']) || !oneOf(l.level, accessLevels) || l.level === 'None') fail()
      return { level: l.level, permissions: permissions(l.permissions), approvalPermissions: permissions(l.approvalPermissions) }
    }, 4) }
  }, roleModules.length)
  if (modules.map(m => m.key).join() !== roleModules.join()) fail()
  return { modules, levels: list(v.levels, l => { if (!oneOf(l, accessLevels)) fail(); return l }, 5), roles: list(v.roles, summary, 100),
    systemRoles: list(v.systemRoles, s => {
      if (!exact(s, ['code', 'roleId', 'levels', 'permissionCount']) || !text(s.code, 40) || !isGuid(s.roleId) || !int(s.permissionCount)) fail()
      return { code: s.code, roleId: s.roleId, levels: levels(s.levels), permissionCount: s.permissionCount }
    }, 32), canDraft: v.canDraft, canPublish: v.canPublish, canAssign: v.canAssign, actorId: v.actorId, authorMaxLevels: levels(v.authorMaxLevels) }
}

function revision(v: unknown): RoleRevision {
  if (!exact(v, ['revision', 'state', 'grants', 'permissions', 'contentHash', 'reason', 'sourceRevision', 'authorId', 'createdAt', 'savedAt', 'publishedBy', 'publishedAt',
    'version']) || !int(v.revision, 1) || !oneOf(v.state, revisionStates) || typeof v.contentHash !== 'string' || !/^[0-9a-f]{64}$/.test(v.contentHash) ||
    !text(v.reason) || !actor(v.authorId) || !time(v.createdAt) || !time(v.savedAt) || !int(v.version)) fail()
  return { revision: v.revision, state: v.state, grants: levels(v.grants), permissions: permissions(v.permissions), contentHash: v.contentHash, reason: v.reason,
    sourceRevision: nullable(v.sourceRevision, (x): x is number => int(x, 1)), authorId: v.authorId as string, createdAt: v.createdAt, savedAt: v.savedAt,
    publishedBy: nullable(v.publishedBy, isGuid), publishedAt: nullable(v.publishedAt, time), version: v.version }
}

export function decodeRoleDetail(v: unknown): RoleDetail {
  if (!exact(v, ['role', 'published', 'draft', 'draftDiff', 'history', 'members', 'canEditDraft', 'publishBlockedReason']) || !bool(v.canEditDraft)) fail()
  const diff = v.draftDiff === null ? null : (() => {
    const d = v.draftDiff
    if (!exact(d, ['added', 'removed', 'modules'])) fail()
    return { added: permissions(d.added), removed: permissions(d.removed), modules: list(d.modules, m => {
      if (!exact(m, ['module', 'before', 'after']) || !oneOf(m.module, roleModules) || !oneOf(m.before, accessLevels) || !oneOf(m.after, accessLevels)) fail()
      return { module: m.module, before: m.before, after: m.after }
    }, roleModules.length) }
  })()
  return { role: summary(v.role), published: v.published === null ? null : revision(v.published), draft: v.draft === null ? null : revision(v.draft), draftDiff: diff,
    history: list(v.history, revision, 100), members: list(v.members, m => {
      if (!exact(m, ['assignmentId', 'membershipId', 'accountId', 'assignedAt', 'assignedBy', 'version']) || !isGuid(m.assignmentId) || !isGuid(m.membershipId) ||
        !isGuid(m.accountId) || !time(m.assignedAt) || !isGuid(m.assignedBy) || !int(m.version)) fail()
      return { assignmentId: m.assignmentId, membershipId: m.membershipId, accountId: m.accountId, assignedAt: m.assignedAt, assignedBy: m.assignedBy, version: m.version }
    }, 500), canEditDraft: v.canEditDraft, publishBlockedReason: nullable(v.publishBlockedReason, (x): x is PublishBlockedReason => oneOf(x, publishBlockedReasons)) }
}

export function decodeMemberRoles(v: unknown): MemberRoles {
  if (!exact(v, ['membershipId', 'roles', 'rolePermissions', 'editable', 'editBlockedReason']) || !isGuid(v.membershipId) || !bool(v.editable)) fail()
  return { membershipId: v.membershipId, roles: list(v.roles, r => {
    if (!exact(r, ['assignmentId', 'roleId', 'code', 'name', 'publishedRevision', 'version']) || !isGuid(r.assignmentId) || !isGuid(r.roleId) || !text(r.code, 64) ||
      !text(r.name, 120) || !int(r.version)) fail()
    return { assignmentId: r.assignmentId, roleId: r.roleId, code: r.code, name: r.name, publishedRevision: nullable(r.publishedRevision, (x): x is number => int(x, 1)), version: r.version }
  }, 100), rolePermissions: permissions(v.rolePermissions), editable: v.editable,
  editBlockedReason: nullable(v.editBlockedReason, (x): x is typeof assignBlockedReasons[number] => oneOf(x, assignBlockedReasons)) }
}

/** Only modules above None are sent; the server fills the rest with None. */
export const grantsBody = (l: Levels) => Object.fromEntries(roleModules.filter(m => l[m] !== 'None').map(m => [m, l[m]]))
export const emptyLevels = (): Levels => Object.fromEntries(roleModules.map(m => [m, 'None'])) as Levels

const id = (value: string) => { if (!isGuid(value)) throw new ApiError(400, 'invalid_context'); return value }
export const accessRolesApi = {
  catalog: async (signal: AbortSignal) => decodeRoleCatalog(await request<unknown>('access/roles', signal)),
  detail: async (role: string, signal: AbortSignal) => decodeRoleDetail(await request<unknown>(`access/roles/${id(role)}`, signal)),
  memberRoles: async (membership: string, signal: AbortSignal) => decodeMemberRoles(await request<unknown>(`memberships/${id(membership)}/tenant-roles`, signal)),
  create: (body: { code: string; name: string; automated: boolean; levels: Levels; reason: string }, csrf: string, key: string) =>
    command('access/roles', 'POST', { code: body.code, name: body.name, automated: body.automated, grants: grantsBody(body.levels), reason: body.reason }, csrf, key, decodeRoleDetail),
  saveDraft: (role: string, expectedVersion: number, l: Levels, reason: string, csrf: string, key: string) =>
    command(`access/roles/${id(role)}/draft`, 'PUT', { expectedVersion, grants: grantsBody(l), reason }, csrf, key, decodeRoleDetail),
  revise: (role: string, sourceRevision: number, reason: string, csrf: string, key: string) =>
    command(`access/roles/${id(role)}/revisions`, 'POST', { sourceRevision, reason }, csrf, key, decodeRoleDetail),
  publish: (role: string, draft: RoleRevision, csrf: string, key: string) =>
    command(`access/roles/${id(role)}/publish`, 'POST', { expectedVersion: draft.version, revision: draft.revision, contentHash: draft.contentHash }, csrf, key, decodeRoleDetail),
  discard: (role: string, draft: RoleRevision, csrf: string, key: string) =>
    command(`access/roles/${id(role)}/discard`, 'POST', { expectedVersion: draft.version, revision: draft.revision }, csrf, key, decodeRoleDetail),
  /** UXF-10: retires an unbound custom role (409 role_in_use carries assignedCount/groupCount; nothing is unbound implicitly). */
  retire: (role: string, expectedVersion: number, reason: string, csrf: string, key: string) =>
    command(`access/roles/${id(role)}/retire`, 'POST', { expectedVersion, reason }, csrf, key, decodeRoleDetail),
  assign: (membership: string, role: string, csrf: string, key: string) =>
    command(`memberships/${id(membership)}/tenant-roles`, 'POST', { roleId: id(role) }, csrf, key, decodeMemberRoles),
  unassign: (membership: string, assignment: string, expectedVersion: number, csrf: string, key: string) =>
    command(`memberships/${id(membership)}/tenant-roles/${id(assignment)}/remove`, 'POST', { expectedVersion }, csrf, key, decodeMemberRoles),
}
