import { useEffect, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { AboutNote, afterFirstSentence, ConfirmAction, DefinitionGrid, firstSentence, DefinitionPanel, FormField, fieldProps, patternText, type GridCommand } from '../components/patterns'
import { ApiError } from './api'
import { EnterpriseActions } from './EnterprisePatterns'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { accessLevels, accessRolesApi, emptyLevels, roleModules, type AccessLevel, type Levels, type RoleCatalog, type RoleDetail, type RoleModule,
  type RoleRevision } from './access-roles-api'
import type { MemberSummary } from './user-admin-api'
import { failureText, fill, when, word, type ConfigCopy, type ConfigView } from './ConfigShell'
import { RetireRolePanel, RetiredBadge, retireBlocked, retireCopy } from './AccessRoleRetire'

// UAT5-ACCESS: PO design 021 "Kullanıcılar ve erişim" role × module editor. Rows are roles (fixed system bundles read-only, company roles editable as
// drafts), columns the eleven modules, each cell one level None/View/Create/Approve/Manage. A draft grants nothing; another person publishes it
// (four eyes) and the server refuses an author, a beneficiary or a publisher who lacks the added rights. The menu preview and the level colours are
// display only: every request is still authorised by the server from the member's effective permissions.
const admin = localizedCopy('UserAdmin_tsx_copy')
const levelTone = { None: 'unknown', View: 'neutral', Create: 'info', Approve: 'warning', Manage: 'warning' } as const
const moduleName = (t: ConfigCopy, m: RoleModule) => word(t, 'arModule_', m)
const levelName = (t: ConfigCopy, l: AccessLevel) => word(t, 'arLevel_', l)
const bundleName = (language: Locale, code: string) => word(admin[language] as unknown as ConfigCopy, 'bundle_', code)
const own = (t: ConfigCopy, prefix: string, code: string) => (t as Record<string, string>)[prefix + code]
export function roleProblem(t: ConfigCopy, error: unknown): string {
  if (error instanceof ApiError && error.code) return own(t, 'arPublishBlocked_', error.code) ?? own(t, 'arErr_', error.code) ?? failureText(t, error)
  return failureText(t, error)
}
const fieldText = (t: ConfigCopy, errors: Record<string, string[]>, ...paths: string[]) => {
  const codes = paths.flatMap(p => errors[p] ?? [])
  return codes.length ? codes.map(c => own(t, 'arField_', c) ?? own(t, 'arErr_', c) ?? t.error).join(' · ') : null
}
const reasonOk = (r: string) => r.trim().length > 0 && r.length <= 1000

type Selection = { kind: 'system'; code: string } | { kind: 'role'; id: string; editing?: boolean } | { kind: 'retire'; id: string } | { kind: 'new' } | null
type Row = { key: string; name: string; system: string | null; role: RoleCatalog['roles'][number] | null; levels: Levels }
export type RoleEditorData = { roles: RoleCatalog; members: MemberSummary[] | null }

/** The hidden modules of the matrix: how many, and which of them hold a level other than None in at least one listed role. */
export function hiddenModuleSummary(rows: readonly { levels: Levels }[], hidden: readonly string[]) {
  const modules = roleModules.filter(m => hidden.includes(m))
  return { count: modules.length, high: modules.filter(m => rows.some(r => r.levels[m] !== 'None')) }
}
function HiddenModules({ t, rows, hidden, openChooser }: { t: ConfigCopy; rows: readonly Row[]; hidden: readonly string[]; openChooser: () => void }) {
  const { count, high } = hiddenModuleSummary(rows, hidden)
  if (count === 0) return null
  return <p className="config-note" role="note" data-testid="role-hidden-modules" data-high={high.length || undefined}>
    {high.length ? fill(t.arHiddenModulesHigh, { count, high: high.length, names: high.map(m => moduleName(t, m)).join(', ') }) : fill(t.arHiddenModulesNone, { count })}
    {' '}<Button type="button" variant="link" size="sm" onClick={openChooser}>{t.arShowModules}</Button>
  </p>
}

export function AccessRoleEditor({ data, view }: { data: RoleEditorData; view: ConfigView }) {
  const { t, language } = view
  // The grid refreshes in place after a command, so the open panel and its confirmation stay visible (no full page reload).
  const [roles, setRoles] = useState(data.roles)
  const refresh = () => { accessRolesApi.catalog(new AbortController().signal).then(setRoles).catch(() => view.reload()) }
  // DEF-GRID-20261215: opens on the grid. A role opens read-only; "Edit" opens the levels of its draft. A published revision is never edited (a new
  // revision starts in the record, with a reason) and a role is never deleted, because assignments and the history refer to it; its draft can be discarded.
  const [selected, setSelected] = useState<Selection>(null), [retired, setRetired] = useState<string | null>(null)
  const editable = roles.canDraft || roles.canPublish || roles.canAssign, locked = (key: string) => patternText('entity.' + key, undefined, language)
  const rows: Row[] = [...roles.roles.map(r => ({ key: r.id, name: r.name, system: null, role: r, levels: r.publishedRevision === null ? emptyLevels() : r.published })),
    ...roles.systemRoles.map(s => ({ key: 'system:' + s.code, name: bundleName(language, s.code), system: s.code, role: null, levels: s.levels }))]
  const commands: GridCommand<Row>[] = [...(roles.canDraft ? [
    { key: 'new', kind: 'new', disabledReason: () => view.offline ? t.offline : null, run: () => setSelected({ kind: 'new' }) },
    { key: 'edit', kind: 'edit', disabledReason: picked => !picked[0] ? null : picked[0].system ? locked('systemLocked') : view.offline ? t.offline : picked[0].role!.draftRevision === null ? locked('versionLocked') : null,
      run: picked => setSelected({ kind: 'role', id: picked[0].key, editing: true }) },
  ] satisfies GridCommand<Row>[] : []),
    // UXF-10: retiring is irreversible, so it needs the publication right (role.publish). A retired role has no command; every other row shows it,
    // disabled with the reason the server would give (a role drafter without the publication right is told so).
    ...(roles.canDraft || roles.canPublish ? [{ key: 'retire', kind: 'retire', label: retireCopy[language].retire, selection: 'one', hidden: (row: Row) => !!row.role?.retiredAt,
      disabledReason: (picked: readonly Row[]) => !picked[0] ? null : !roles.canPublish ? retireCopy[language].blockedPublisher : retireBlocked(retireCopy[language], picked[0], view.offline),
      run: (picked: readonly Row[]) => setSelected({ kind: 'retire', id: picked[0].key }) }] satisfies GridCommand<Row>[] : [])]
  const retiring = selected?.kind === 'retire' ? roles.roles.find(r => r.id === selected.id) ?? null : null
  const open = (key: string) => setSelected(key.startsWith('system:') ? { kind: 'system', code: key.slice(7) } : { kind: 'role', id: key }), close = () => setSelected(null)
  return <section className="config-panel access-roles" aria-labelledby="roles-title">
    <h2 id="roles-title">{t.arTitle}</h2>
    {/* UAT-QA-031: how to read the grid stays in sight; what a level maps to and that this page grants nothing is in the About note. */}
    <p className="config-hint">{firstSentence(t.arHint)}</p><AboutNote language={language}>{afterFirstSentence(t.arHint)}</AboutNote>
    {!editable && <p className="config-note" role="note">{t.arReadOnly}</p>}
    {retired && <p className="config-note" role="status" data-testid="role-retired-notice">{retired}</p>}
    <ul className="config-legend" aria-label={t.legend}>{accessLevels.map(l => <li key={l}><Badge tone={levelTone[l]}>{levelName(t, l)}</Badge> {word(t, 'arLevelHint_', l)}</li>)}</ul>
    <div data-testid="role-access-grid"><DefinitionGrid id="access-roles" label={t.arTitle} language={language} rows={rows} rowKey={r => r.key} rowTitle={r => r.name} titleHeader={t.arRole} exportName="yetki-matrisi"
      // QA-042: the matrix is plain words (no badge per cell or flag); the role panel keeps its badges.
      rowMeta={r => r.role ? <>{[r.role.code, r.role.synthetic && t.arSynthetic, r.role.draftRevision !== null && fill(t.arDraftBadge, { revision: r.role.draftRevision }),
        r.role.publishedRevision === null && t.arNotPublished].filter(Boolean).join(' · ')}{r.role.retiredAt && <> <RetiredBadge language={language}/></>}</> : t.arSystemRole}
      selected={selected?.kind === 'role' || selected?.kind === 'retire' ? selected.id : selected?.kind === 'system' ? 'system:' + selected.code : null} onSelect={open} commands={commands}
      // QA-027 (UAT 29.12.2026: "Yetki matrisi 1323 px'te 572 px taşıyor"): the standard grid rule, the first modules in sight and the rest
      // in the column chooser, so the matrix needs no sideways scroll at 1323 or 1024 px. Every module stays one choice away and in the export.
      columns={roleModules.map(m => ({ key: m, header: moduleName(t, m), value: (r: Row) => levelName(t, r.levels[m]), cell: (r: Row) => <LevelCell t={t} level={r.levels[m]}/> }))}
      // m5 (QA-027 follow-up): the modules waiting in the column chooser are counted in sight, with how many of them hold a level above None
      // in any role, so a high level is never missed; the button opens the column chooser.
      columnsNote={(hidden, openChooser) => <HiddenModules t={t} rows={rows} hidden={hidden} openChooser={openChooser}/>}
      panel={selected?.kind === 'new' ? <NewRole catalog={roles} view={view} onDone={id => { setSelected({ kind: 'role', id }); refresh() }} onCancel={close}/>
        : retiring ? <RetireRolePanel key={retiring.id} role={retiring} view={view} fallbackProblem={error => roleProblem(t, error)} onCancel={close}
            onDone={(_, notice) => { setSelected({ kind: 'role', id: retiring.id }); setRetired(notice); refresh() }}/>
        : selected?.kind === 'system' ? <SystemRolePanel catalog={roles} code={selected.code} view={view} onClose={close}/>
        : selected?.kind === 'role' ? <RolePanel key={selected.id} catalog={roles} id={selected.id} members={data.members} view={view} onCatalogChanged={refresh} onClose={close}
            editing={selected.editing === true} onEditing={on => setSelected({ kind: 'role', id: selected.id, editing: on })}/>
        : undefined}/></div>
  </section>
}

function LevelCell({ t, level }: { t: ConfigCopy; level: AccessLevel }) {
  return <span data-level={level}>{level === 'None' ? <span className="config-secondary" aria-label={levelName(t, level)}>—</span> : levelName(t, level)}</span>
}

/** One radio group per module; the exact server permissions of the chosen level are support detail. A level above what the author holds in full
 * (catalog.authorMaxLevels, SYSADMIN-01) is disabled with the reason, so the author never walks into exceeds_grantor_authority; the level the
 * role already has stays selectable (keeping it adds nothing). The server still decides on save. */
function LevelEditor({ catalog, levels, automated, disabled, onChange, t, errors }: { catalog: RoleCatalog; levels: Levels; automated: boolean; disabled: boolean
  onChange: (l: Levels) => void; t: ConfigCopy; errors: Record<string, string[]> }) {
  const capped = roleModules.filter(m => catalog.authorMaxLevels[m] !== 'Manage')
  return <fieldset className="access-roles__levels" disabled={disabled}><legend>{t.arLevels}</legend>
    {capped.length > 0 && <p className="config-note" role="note" data-testid="author-cap-note">{t.arAuthorCapHint}</p>}
    {catalog.modules.map(m => {
      const problem = fieldText(t, errors, `grants.${m.key}`)
      const max = catalog.authorMaxLevels[m.key]
      const permissions = m.levels.filter(l => accessLevels.indexOf(l.level) <= accessLevels.indexOf(levels[m.key])).flatMap(l => l.permissions)
      return <div key={m.key} role="radiogroup" aria-label={fill(t.arChange, { module: moduleName(t, m.key) })} className="access-roles__level" data-module={m.key}
        aria-invalid={problem ? true : undefined}>
        <span className="access-roles__module">{moduleName(t, m.key)}</span>
        <span className="access-roles__choices">{accessLevels.map(l => {
          const automatedCap = automated && (l === 'Approve' || l === 'Manage')
          const authorCap = accessLevels.indexOf(l) > accessLevels.indexOf(max) && levels[m.key] !== l
          return <label key={l} className="config-check" data-author-cap={authorCap || undefined}
            title={authorCap ? fill(t.arAuthorCap, { level: levelName(t, max) }) : undefined}>
            <input type="radio" name={`level-${m.key}`} value={l} checked={levels[m.key] === l} disabled={automatedCap || authorCap}
              onChange={() => onChange({ ...levels, [m.key]: l })}/>{levelName(t, l)}</label>
        })}</span>
        {max !== 'Manage' && <span className="config-hint" data-testid={`author-cap-${m.key}`}>{fill(t.arAuthorCap, { level: levelName(t, max) })}</span>}
        {problem && <span className="config-error">{problem}</span>}
        {permissions.length > 0 && <details className="config-support"><summary>{fill(t.arPermissionCount, { count: permissions.length })}</summary>
          <ul>{permissions.map(p => <li key={p}><code>{p}</code></li>)}</ul></details>}
      </div>
    })}
  </fieldset>
}

function MenuPreview({ t, levels }: { t: ConfigCopy; levels: Levels }) {
  const items = roleModules.filter(m => levels[m] !== 'None')
  return <section className="access-roles__menu" aria-labelledby="role-menu-title" data-testid="role-menu-preview">
    <h3 id="role-menu-title">{t.arMenuPreview}</h3>
    {items.length ? <ul>{items.map(m => <li key={m}>{moduleName(t, m)} <Badge tone={levelTone[levels[m]]}>{levelName(t, levels[m])}</Badge></li>)}</ul>
      : <p className="config-hint">{t.arMenuEmpty}</p>}
    <p className="config-hint">{t.arMenuHint}</p>
  </section>
}

function Scope({ t }: { t: ConfigCopy }) {
  return <dl className="config-facts"><dt>{t.arScope}</dt><dd>{t.arScopeValue}<span className="config-hint">{t.arScopeOpen}</span></dd></dl>
}

function SystemRolePanel({ catalog, code, view, onClose }: { catalog: RoleCatalog; code: string; view: ConfigView; onClose: () => void }) {
  const { t, language } = view
  const role = catalog.systemRoles.find(s => s.code === code)
  if (!role) return null
  return <DefinitionPanel title={bundleName(language, code)} eyebrow={t.arSystemRole} onClose={onClose} language={language} testId="system-role-detail">
    <p className="config-note" role="note">{t.arSystemReadOnly}</p>
    <Scope t={t}/>
    <MenuPreview t={t} levels={role.levels}/>
  </DefinitionPanel>
}

function NewRole({ catalog, view, onDone, onCancel }: { catalog: RoleCatalog; view: ConfigView; onDone: (id: string) => void; onCancel: () => void }) {
  const { t, language, user } = view
  const [code, setCode] = useState(''), [name, setName] = useState(''), [automated, setAutomated] = useState(false), [reason, setReason] = useState('')
  const [levels, setLevels] = useState<Levels>(emptyLevels), [errors, setErrors] = useState<Record<string, string[]>>({})
  const [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false), [key] = useState(() => crypto.randomUUID())
  const codeOk = /^[A-Z][A-Z0-9_]{2,63}$/.test(code), nameOk = name.trim().length > 0 && name.length <= 120
  // QA-059 (UAT 29.12.2026): "Create draft" is always pressable (except while busy or offline). Pressing it with a missing or invalid field
  // marks every such field, says so and moves the focus to the first one, instead of a disabled button that never explains itself.
  const submit = async () => {
    const local: Record<string, string[]> = {}
    if (!codeOk) local.code = [code.trim() ? 'invalid' : 'required']
    if (!nameOk) local.name = [name.trim() ? 'invalid' : 'required']
    if (!reasonOk(reason)) local.reason = [reason.trim() ? 'invalid' : 'required']
    const first = (['code', 'name', 'reason'] as const).find(f => local[f])
    if (first) { setErrors(local); setProblem(t.arMissing); document.getElementById(`role-${first}`)?.focus(); return }
    if (!user.csrfToken) return
    setBusy(true); setProblem(null); setErrors({})
    try { onDone((await accessRolesApi.create({ code, name: name.trim(), automated, levels, reason }, user.csrfToken, key)).role.id) }
    catch (error) { setProblem(roleProblem(t, error)); if (error instanceof ApiError) setErrors(error.errors ?? {}) }
    finally { setBusy(false) }
  }
  const changeAutomated = (on: boolean) => {
    setAutomated(on)
    if (on) setLevels(l => Object.fromEntries(roleModules.map(m => [m, l[m] === 'Approve' || l[m] === 'Manage' ? 'Create' : l[m]])) as Levels)
  }
  return <DefinitionPanel title={t.arNewRole} stage="draft" onClose={onCancel} language={language} testId="role-new">
    <form className="form-sheet config-form" onSubmit={e => { e.preventDefault(); void submit() }}>
      <div className="form-grid"><FormField id="role-code" label={t.arCode} required hint={t.arCodeHint} error={fieldText(t, errors, 'code')} language={language}>
        <input {...fieldProps('role-code', fieldText(t, errors, 'code'), true)} value={code} maxLength={64} onChange={e => setCode(e.target.value.toUpperCase())}/>
      </FormField>
      <FormField id="role-name" label={t.arName} required error={fieldText(t, errors, 'name')} language={language}>
        <input {...fieldProps('role-name', fieldText(t, errors, 'name'))} value={name} maxLength={120} onChange={e => setName(e.target.value)}/>
      </FormField>
      <label className="config-check"><input type="checkbox" checked={automated} onChange={e => changeAutomated(e.target.checked)}/>{t.arAutomated}</label>
      <Scope t={t}/>
      <LevelEditor catalog={catalog} levels={levels} automated={automated} disabled={busy} onChange={setLevels} t={t} errors={errors}/>
      {fieldText(t, errors, 'grants') && <p className="config-error">{fieldText(t, errors, 'grants')}</p>}
      <FormField id="role-reason" label={t.arReason} required hint={t.arReasonHint} error={fieldText(t, errors, 'reason')} language={language}>
        <textarea {...fieldProps('role-reason', fieldText(t, errors, 'reason'), true)} value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/>
      </FormField></div>
      <MenuPreview t={t} levels={levels}/>
      {problem && <p className="config-error" role="alert">{problem}</p>}
      <EnterpriseActions><Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>
        <Button type="submit" disabled={busy || view.offline}>{t.arCreate}</Button></EnterpriseActions>
    </form>
  </DefinitionPanel>
}

type Editing = { editing: boolean; onEditing: (on: boolean) => void; onClose: () => void }
function RolePanel({ catalog, id, members, view, onCatalogChanged, ...mode }: Editing & { catalog: RoleCatalog; id: string; members: MemberSummary[] | null; view: ConfigView
  onCatalogChanged: () => void }) {
  const { t } = view
  const [detail, setDetail] = useState<RoleDetail | null>(null), [failure, setFailure] = useState<unknown>(null), [attempt, setAttempt] = useState(0)
  // Kept above the detail panel, which remounts with each new revision, so the confirmation survives the change it reports.
  const [notice, setNotice] = useState<string | null>(null)
  useEffect(() => {
    const controller = new AbortController()
    accessRolesApi.detail(id, controller.signal).then(d => { if (!controller.signal.aborted) { setDetail(d); setFailure(null) } })
      .catch((error: unknown) => { if (!controller.signal.aborted) setFailure(error) })
    return () => controller.abort()
  }, [id, attempt])
  if (failure) return <StateMessage kind="error" title={roleProblem(t, failure)} actions={<Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{t.retry}</Button>}/>
  if (!detail) return <StateMessage kind="loading" title={t.loading}/>
  const refresh = (next: RoleDetail, done: string) => { setDetail(next); setNotice(done); onCatalogChanged() }
  return <RoleDetailPanel key={`${detail.draft?.revision ?? 0}:${detail.draft?.version ?? 0}:${detail.role.publishedRevision ?? 0}`} catalog={catalog} detail={detail}
    {...mode} members={members} view={view} notice={notice} onNotice={setNotice} onChanged={refresh} onReload={() => { setAttempt(n => n + 1); onCatalogChanged() }}/>
}

function RoleDetailPanel({ catalog, detail, members, view, notice, onNotice, onChanged, onReload, editing: wanted, onEditing, onClose }: Editing & { catalog: RoleCatalog; detail: RoleDetail; members: MemberSummary[] | null
  view: ConfigView; notice: string | null; onNotice: (n: string | null) => void; onChanged: (d: RoleDetail, done: string) => void; onReload: () => void }) {
  const { t, user, language } = view
  const { role, draft, published } = detail
  const [levels, setLevels] = useState<Levels>(() => draft?.grants ?? published?.grants ?? emptyLevels())
  const [reason, setReason] = useState(() => draft?.reason ?? ''), [errors, setErrors] = useState<Record<string, string[]>>({})
  const [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const keys = useRef(new Map<string, string>())
  // One idempotency key per intended command and content, so a retried lost reply replays instead of acting twice.
  const keyFor = (intent: string) => { let k = keys.current.get(intent); if (!k) { k = crypto.randomUUID(); keys.current.set(intent, k) } return k }
  const act = async (intent: string, run: (csrf: string, key: string) => Promise<RoleDetail>, done: string) => {
    if (!user.csrfToken) return
    setBusy(true); setProblem(null); setErrors({}); onNotice(null)
    try { onChanged(await run(user.csrfToken, keyFor(intent)), done); onEditing(false) }
    catch (error) {
      setProblem(roleProblem(t, error)); if (error instanceof ApiError) setErrors(error.errors ?? {})
      if (error instanceof ApiError && error.status === 409) keys.current.delete(intent)
    } finally { setBusy(false) }
  }
  const mayEdit = detail.canEditDraft && !!draft && !view.offline, editing = mayEdit && wanted
  const dirty = !!draft && (roleModules.some(m => levels[m] !== draft.grants[m]) || reason !== draft.reason)
  const superseded = detail.history.filter(h => h.state === 'Superseded')
  const shown = draft ? (editing ? levels : draft.grants) : published?.grants ?? emptyLevels()
  return <DefinitionPanel title={role.name} code={role.code} stage={draft ? 'draft' : role.publishedRevision !== null ? 'published' : 'unknown'} onClose={onClose} language={language} testId="role-detail">
    <p>{role.publishedRevision !== null ? <Badge tone="info">{fill(t.arPublishedBadge, { revision: role.publishedRevision })}</Badge> : <Badge tone="unknown">{t.arNotPublished}</Badge>}
      {draft && <Badge tone="info">{fill(t.arDraftBadge, { revision: draft.revision })}</Badge>}
      {role.automated && <Badge tone="neutral">{t.arAutomated}</Badge>}{role.synthetic && <Badge tone="unknown">{t.arSynthetic}</Badge>}{role.retiredAt && <RetiredBadge language={language}/>}</p>
    {role.retiredAt && <p className="config-note" role="note" data-testid="role-retired">{fill(retireCopy[language].note, { date: when(role.retiredAt, language) ?? '' })}</p>}
    <Scope t={t}/>
    {draft && <>
      {editing && <LevelEditor catalog={catalog} levels={levels} automated={role.automated} disabled={busy} onChange={setLevels} t={t} errors={errors}/>}
      {editing ? <FormField id="draft-reason" label={t.arReason} required hint={t.arReasonHint} error={fieldText(t, errors, 'reason')}>
          <textarea {...fieldProps('draft-reason', fieldText(t, errors, 'reason'), true)} value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/>
        </FormField>
        : <dl className="config-facts"><dt>{t.arReason}</dt><dd>{draft.reason}</dd></dl>}
      {fieldText(t, errors, 'grants') && <p className="config-error">{fieldText(t, errors, 'grants')}</p>}
      <Diff t={t} detail={detail}/>
      {dirty && <p className="config-note" role="note">{t.arUnsaved}</p>}
    </>}
    {!draft && published && <dl className="config-facts"><dt>{t.arReason}</dt><dd>{published.reason}</dd></dl>}
    <MenuPreview t={t} levels={shown}/>
    {problem && <p className="config-error" role="alert">{problem}</p>}
    {notice && <p className="config-note" role="status">{notice}</p>}
    <EnterpriseActions>
      {mayEdit && !editing && <Button variant="outline" disabled={busy} onClick={() => { onNotice(null); onEditing(true) }}>{patternText('entity.command.edit', undefined, language)}</Button>}
      {editing && <Button variant="outline" disabled={busy} onClick={() => { setLevels(draft!.grants); setReason(draft!.reason); setErrors({}); setProblem(null); onEditing(false) }}>{t.cancel}</Button>}
      {editing && <Button disabled={busy || !dirty || !reasonOk(reason)} onClick={() => void act(`save:${draft.version}:${JSON.stringify(levels)}:${reason}`,
        (csrf, key) => accessRolesApi.saveDraft(role.id, draft.version, levels, reason, csrf, key), t.arSaved)}>{t.arSaveDraft}</Button>}
      {draft && catalog.canDraft && !role.synthetic && <ConfirmAction variant="outline" label={t.arDiscard} title={t.arDiscard} description={t.arDiscardConfirm}
        disabled={busy || view.offline} onConfirm={() => void act(`discard:${draft.revision}`, (csrf, key) => accessRolesApi.discard(role.id, draft, csrf, key), t.arDiscarded)}/>}
      {draft && !dirty && detail.publishBlockedReason === null && <ConfirmAction label={t.arPublish} title={t.arPublish} description={t.arPublishConfirm}
        disabled={busy || view.offline} onConfirm={() => void act(`publish:${draft.revision}:${draft.contentHash}`, (csrf, key) => accessRolesApi.publish(role.id, draft, csrf, key), t.arPublishedOk)}/>}
      {!draft && published && catalog.canDraft && !role.retiredAt && <Revise t={t} label={t.arRevise} busy={busy || view.offline}
        onRevise={r => void act(`revise:${published.revision}`, (csrf, key) => accessRolesApi.revise(role.id, published.revision, r, csrf, key), t.arCreated)}/>}
    </EnterpriseActions>
    {draft && detail.publishBlockedReason !== null && <p className="config-note" role="note" data-testid="publish-blocked">{own(t, 'arPublishBlocked_', detail.publishBlockedReason)}</p>}
    {!draft && catalog.canDraft && !role.retiredAt && superseded.map(s => <Revise key={s.revision} t={t} label={fill(t.arRollback, { revision: s.revision })} busy={busy || view.offline}
      onRevise={r => void act(`rollback:${s.revision}`, (csrf, key) => accessRolesApi.revise(role.id, s.revision, r, csrf, key), t.arCreated)}/>)}
    <Members t={t} detail={detail} members={members} catalog={catalog} view={view} onChanged={onReload}/>
    <History t={t} history={detail.history}/>
  </DefinitionPanel>
}

function Revise({ t, label, busy, onRevise }: { t: ConfigCopy; label: string; busy: boolean; onRevise: (reason: string) => void }) {
  const [open, setOpen] = useState(false), [reason, setReason] = useState('')
  if (!open) return <Button variant="outline" disabled={busy} onClick={() => setOpen(true)}>{label}</Button>
  return <form className="form-sheet config-form" onSubmit={e => { e.preventDefault(); onRevise(reason) }} aria-label={label}>
    <div className="form-grid"><label>{t.arReason}<textarea value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></label></div>
    <EnterpriseActions><Button type="button" variant="outline" onClick={() => setOpen(false)}>{t.cancel}</Button>
      <Button type="submit" disabled={busy || !reasonOk(reason)}>{label}</Button></EnterpriseActions>
  </form>
}

function Diff({ t, detail }: { t: ConfigCopy; detail: RoleDetail }) {
  const diff = detail.draftDiff
  if (!diff) return null
  return <section aria-labelledby="role-diff-title" data-testid="role-diff">
    <h4 id="role-diff-title">{t.arDiff}</h4>
    {diff.modules.length === 0 ? <p className="config-hint">{t.arDiffNone}</p>
      : <table className="config-table"><thead><tr><th scope="col">{t.module}</th><th scope="col">{t.arBefore}</th><th scope="col">{t.arAfter}</th></tr></thead>
        <tbody>{diff.modules.map(m => <tr key={m.module} data-module={m.module}><th scope="row">{moduleName(t, m.module)}</th>
          <td>{levelName(t, m.before)}</td><td><Badge tone={levelTone[m.after]}>{levelName(t, m.after)}</Badge></td></tr>)}</tbody></table>}
    <p className="config-hint">{fill(t.arAdded, { count: diff.added.length })} · {fill(t.arRemoved, { count: diff.removed.length })}</p>
    {(diff.added.length > 0 || diff.removed.length > 0) && <details className="config-support"><summary>{t.arPermissions}</summary>
      <ul>{diff.added.map(p => <li key={`+${p}`}><code>+ {p}</code></li>)}{diff.removed.map(p => <li key={`-${p}`}><code>− {p}</code></li>)}</ul></details>}
  </section>
}

function History({ t, history }: { t: ConfigCopy; history: RoleRevision[] }) {
  if (!history.length) return null
  return <details className="config-support"><summary>{t.arHistory}</summary>
    <table className="config-table"><tbody>{history.map(h => <tr key={h.revision} data-state={h.state}><th scope="row">r{h.revision}</th>
      <td>{word(t, 'arState_', h.state)}</td><td>{h.sourceRevision !== null ? fill(t.arFrom, { revision: h.sourceRevision }) : ''}</td><td>{h.reason}</td></tr>)}</tbody></table>
  </details>
}

// Assignment uses the membership administration authority. Only members managed in this product can be chosen; the server re-checks everything.
function Members({ t, detail, members, catalog, view, onChanged }: { t: ConfigCopy; detail: RoleDetail; members: MemberSummary[] | null; catalog: RoleCatalog
  view: ConfigView; onChanged: () => void }) {
  const { user } = view
  const [target, setTarget] = useState(''), [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const assigned = new Set(detail.members.map(m => m.membershipId))
  const choices = (members ?? []).filter(m => m.source === 'AdminProvisioned' && m.status === 'Active' && !m.self && !assigned.has(m.id))
  const run = async (call: (csrf: string) => Promise<unknown>) => {
    if (!user.csrfToken) return
    setBusy(true); setProblem(null)
    try { await call(user.csrfToken); setTarget(''); onChanged() } catch (error) { setProblem(roleProblem(t, error)) } finally { setBusy(false) }
  }
  const label = (membership: string, account: string) => members?.find(m => m.id === membership)?.accountId.slice(0, 8) ?? account.slice(0, 8)
  return <section aria-labelledby="role-members-title" data-testid="role-members">
    <h4 id="role-members-title">{t.arMembers}</h4>
    {detail.members.length === 0 ? <p className="config-hint">{t.arNoMembers}</p>
      : <ul>{detail.members.map(m => <li key={m.assignmentId}><span className="config-secondary">{label(m.membershipId, m.accountId)}</span>
        {catalog.canAssign && <Button variant="outline" size="sm" disabled={busy || view.offline}
          onClick={() => void run(csrf => accessRolesApi.unassign(m.membershipId, m.assignmentId, m.version, csrf, crypto.randomUUID()))}>{t.arRemove}</Button>}</li>)}</ul>}
    {catalog.canAssign && detail.role.publishedRevision !== null && detail.role.retiredAt === null && members && <form className="form-sheet config-form" onSubmit={e => { e.preventDefault(); if (target) void run(csrf => accessRolesApi.assign(target, detail.role.id, csrf, crypto.randomUUID())) }}>
      <div className="form-grid"><div className="form-field"><label htmlFor="role-assign-member">{t.arMember}</label>
      <select id="role-assign-member" value={target} onChange={e => setTarget(e.target.value)}>
        <option value="">—</option>{choices.map(m => <option key={m.id} value={m.id}>{m.accountId.slice(0, 8)}</option>)}</select></div></div>
      <p className="config-hint">{t.arAssignHint}</p>
      <EnterpriseActions><Button type="submit" disabled={busy || view.offline || !target}>{t.arAssign}</Button></EnterpriseActions>
    </form>}
    {problem && <p className="config-error" role="alert">{problem}</p>}
  </section>
}
