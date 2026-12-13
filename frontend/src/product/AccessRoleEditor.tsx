import { useEffect, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { ConfirmAction, FormField, fieldProps } from '../components/patterns'
import { ApiError } from './api'
import { EnterpriseActions } from './EnterprisePatterns'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { accessLevels, accessRolesApi, emptyLevels, roleModules, type AccessLevel, type Levels, type RoleCatalog, type RoleDetail, type RoleModule,
  type RoleRevision } from './access-roles-api'
import type { MemberSummary } from './user-admin-api'
import { failureText, fill, word, type ConfigCopy, type ConfigView } from './ConfigShell'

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

type Selection = { kind: 'system'; code: string } | { kind: 'role'; id: string } | { kind: 'new' } | null
export type RoleEditorData = { roles: RoleCatalog; members: MemberSummary[] | null }

export function AccessRoleEditor({ data, view }: { data: RoleEditorData; view: ConfigView }) {
  const { t, language } = view
  // The grid refreshes in place after a command, so the open panel and its confirmation stay visible (no full page reload).
  const [roles, setRoles] = useState(data.roles)
  const refresh = () => { accessRolesApi.catalog(new AbortController().signal).then(setRoles).catch(() => view.reload()) }
  const [selected, setSelected] = useState<Selection>(() => roles.roles[0] ? { kind: 'role', id: roles.roles[0].id } : null)
  const editable = roles.canDraft || roles.canPublish || roles.canAssign
  return <div className="config-layout access-roles">
    <section className="config-panel" aria-labelledby="roles-title">
      <div className="access-roles__head"><h2 id="roles-title">{t.arTitle}</h2>
        {roles.canDraft && <Button onClick={() => setSelected({ kind: 'new' })} disabled={view.offline}>{t.arNewRole}</Button>}</div>
      <p className="config-hint">{t.arHint}</p>
      {!editable && <p className="config-note" role="note">{t.arReadOnly}</p>}
      <ul className="config-legend" aria-label={t.legend}>{accessLevels.map(l => <li key={l}><Badge tone={levelTone[l]}>{levelName(t, l)}</Badge> {word(t, 'arLevelHint_', l)}</li>)}</ul>
      <div className="config-scroll" tabIndex={0} role="region" aria-label={t.arTitle}><table className="config-table config-matrix" data-testid="role-access-grid">
        <thead><tr><th scope="col">{t.arRole}</th>{roleModules.map(m => <th key={m} scope="col">{moduleName(t, m)}</th>)}</tr></thead>
        <tbody>
          {roles.roles.map(r => <tr key={r.id} aria-selected={selected?.kind === 'role' && selected.id === r.id} data-role={r.code}>
            <th scope="row"><Button variant="link" onClick={() => setSelected({ kind: 'role', id: r.id })}>{r.name}</Button>
              <span className="config-secondary">{r.code}</span>
              {r.synthetic && <Badge tone="unknown">{t.arSynthetic}</Badge>}
              {r.draftRevision !== null && <Badge tone="info">{fill(t.arDraftBadge, { revision: r.draftRevision })}</Badge>}
              {r.publishedRevision === null && <Badge tone="unknown">{t.arNotPublished}</Badge>}</th>
            {roleModules.map(m => <LevelCell key={m} t={t} level={r.publishedRevision === null ? 'None' : r.published[m]}/>)}</tr>)}
          {roles.systemRoles.map(s => <tr key={s.code} aria-selected={selected?.kind === 'system' && selected.code === s.code} data-system-role={s.code}>
            <th scope="row"><Button variant="link" onClick={() => setSelected({ kind: 'system', code: s.code })}>{bundleName(language, s.code)}</Button>
              <Badge tone="neutral">{t.arSystemRole}</Badge></th>
            {roleModules.map(m => <LevelCell key={m} t={t} level={s.levels[m]}/>)}</tr>)}
        </tbody></table></div>
    </section>
    <div className="config-stack">
      {selected?.kind === 'new' ? <NewRole catalog={roles} view={view} onDone={id => { setSelected({ kind: 'role', id }); refresh() }} onCancel={() => setSelected(null)}/>
        : selected?.kind === 'system' ? <SystemRolePanel catalog={roles} code={selected.code} view={view}/>
        : selected?.kind === 'role' ? <RolePanel key={selected.id} catalog={roles} id={selected.id} members={data.members} view={view} onCatalogChanged={refresh}/>
        : <p className="config-hint">{t.arSelectRole}</p>}
    </div>
  </div>
}

function LevelCell({ t, level }: { t: ConfigCopy; level: AccessLevel }) {
  return <td data-level={level}>{level === 'None' ? <span className="config-secondary" aria-label={levelName(t, level)}>—</span> : <Badge tone={levelTone[level]}>{levelName(t, level)}</Badge>}</td>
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

function SystemRolePanel({ catalog, code, view }: { catalog: RoleCatalog; code: string; view: ConfigView }) {
  const { t, language } = view
  const role = catalog.systemRoles.find(s => s.code === code)
  if (!role) return null
  return <section className="config-panel" aria-labelledby="system-role-title">
    <h3 id="system-role-title">{bundleName(language, code)} <Badge tone="neutral">{t.arSystemRole}</Badge></h3>
    <p className="config-note" role="note">{t.arSystemReadOnly}</p>
    <Scope t={t}/>
    <MenuPreview t={t} levels={role.levels}/>
  </section>
}

function NewRole({ catalog, view, onDone, onCancel }: { catalog: RoleCatalog; view: ConfigView; onDone: (id: string) => void; onCancel: () => void }) {
  const { t, language, user } = view
  const [code, setCode] = useState(''), [name, setName] = useState(''), [automated, setAutomated] = useState(false), [reason, setReason] = useState('')
  const [levels, setLevels] = useState<Levels>(emptyLevels), [errors, setErrors] = useState<Record<string, string[]>>({})
  const [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false), [key] = useState(() => crypto.randomUUID())
  const codeOk = /^[A-Z][A-Z0-9_]{2,63}$/.test(code), nameOk = name.trim().length > 0 && name.length <= 120
  const submit = async () => {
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
  return <section className="config-panel" aria-labelledby="new-role-title" data-testid="role-new">
    <h3 id="new-role-title">{t.arNewRole}</h3>
    <form className="config-form" onSubmit={e => { e.preventDefault(); void submit() }}>
      <FormField id="role-code" label={t.arCode} required hint={t.arCodeHint} error={fieldText(t, errors, 'code')} language={language}>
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
      </FormField>
      <MenuPreview t={t} levels={levels}/>
      {problem && <p className="config-error" role="alert">{problem}</p>}
      <EnterpriseActions><Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>
        <Button type="submit" disabled={busy || view.offline || !codeOk || !nameOk || !reasonOk(reason)}>{t.arCreate}</Button></EnterpriseActions>
    </form>
  </section>
}

function RolePanel({ catalog, id, members, view, onCatalogChanged }: { catalog: RoleCatalog; id: string; members: MemberSummary[] | null; view: ConfigView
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
    members={members} view={view} notice={notice} onNotice={setNotice} onChanged={refresh} onReload={() => { setAttempt(n => n + 1); onCatalogChanged() }}/>
}

function RoleDetailPanel({ catalog, detail, members, view, notice, onNotice, onChanged, onReload }: { catalog: RoleCatalog; detail: RoleDetail; members: MemberSummary[] | null
  view: ConfigView; notice: string | null; onNotice: (n: string | null) => void; onChanged: (d: RoleDetail, done: string) => void; onReload: () => void }) {
  const { t, user } = view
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
    try { onChanged(await run(user.csrfToken, keyFor(intent)), done) }
    catch (error) {
      setProblem(roleProblem(t, error)); if (error instanceof ApiError) setErrors(error.errors ?? {})
      if (error instanceof ApiError && error.status === 409) keys.current.delete(intent)
    } finally { setBusy(false) }
  }
  const editing = detail.canEditDraft && !!draft && !view.offline
  const dirty = !!draft && (roleModules.some(m => levels[m] !== draft.grants[m]) || reason !== draft.reason)
  const superseded = detail.history.filter(h => h.state === 'Superseded')
  const shown = draft ? (editing ? levels : draft.grants) : published?.grants ?? emptyLevels()
  return <section className="config-panel" aria-labelledby="role-detail-title" data-testid="role-detail">
    <h3 id="role-detail-title">{role.name} <span className="config-secondary">{role.code}</span></h3>
    <p>{role.publishedRevision !== null ? <Badge tone="info">{fill(t.arPublishedBadge, { revision: role.publishedRevision })}</Badge> : <Badge tone="unknown">{t.arNotPublished}</Badge>}
      {draft && <Badge tone="info">{fill(t.arDraftBadge, { revision: draft.revision })}</Badge>}
      {role.automated && <Badge tone="neutral">{t.arAutomated}</Badge>}{role.synthetic && <Badge tone="unknown">{t.arSynthetic}</Badge>}</p>
    <Scope t={t}/>
    {draft && <>
      <LevelEditor catalog={catalog} levels={editing ? levels : draft.grants} automated={role.automated} disabled={!editing || busy} onChange={setLevels} t={t} errors={errors}/>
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
      {editing && <Button disabled={busy || !dirty || !reasonOk(reason)} onClick={() => void act(`save:${draft.version}:${JSON.stringify(levels)}:${reason}`,
        (csrf, key) => accessRolesApi.saveDraft(role.id, draft.version, levels, reason, csrf, key), t.arSaved)}>{t.arSaveDraft}</Button>}
      {draft && catalog.canDraft && !role.synthetic && <ConfirmAction variant="outline" label={t.arDiscard} title={t.arDiscard} description={t.arDiscardConfirm}
        disabled={busy || view.offline} onConfirm={() => void act(`discard:${draft.revision}`, (csrf, key) => accessRolesApi.discard(role.id, draft, csrf, key), t.arDiscarded)}/>}
      {draft && !dirty && detail.publishBlockedReason === null && <ConfirmAction label={t.arPublish} title={t.arPublish} description={t.arPublishConfirm}
        disabled={busy || view.offline} onConfirm={() => void act(`publish:${draft.revision}:${draft.contentHash}`, (csrf, key) => accessRolesApi.publish(role.id, draft, csrf, key), t.arPublishedOk)}/>}
      {!draft && published && catalog.canDraft && <Revise t={t} label={t.arRevise} busy={busy || view.offline}
        onRevise={r => void act(`revise:${published.revision}`, (csrf, key) => accessRolesApi.revise(role.id, published.revision, r, csrf, key), t.arCreated)}/>}
    </EnterpriseActions>
    {draft && detail.publishBlockedReason !== null && <p className="config-note" role="note" data-testid="publish-blocked">{own(t, 'arPublishBlocked_', detail.publishBlockedReason)}</p>}
    {!draft && catalog.canDraft && superseded.map(s => <Revise key={s.revision} t={t} label={fill(t.arRollback, { revision: s.revision })} busy={busy || view.offline}
      onRevise={r => void act(`rollback:${s.revision}`, (csrf, key) => accessRolesApi.revise(role.id, s.revision, r, csrf, key), t.arCreated)}/>)}
    <Members t={t} detail={detail} members={members} catalog={catalog} view={view} onChanged={onReload}/>
    <History t={t} history={detail.history}/>
  </section>
}

function Revise({ t, label, busy, onRevise }: { t: ConfigCopy; label: string; busy: boolean; onRevise: (reason: string) => void }) {
  const [open, setOpen] = useState(false), [reason, setReason] = useState('')
  if (!open) return <Button variant="outline" disabled={busy} onClick={() => setOpen(true)}>{label}</Button>
  return <form className="config-form" onSubmit={e => { e.preventDefault(); onRevise(reason) }} aria-label={label}>
    <label>{t.arReason}<textarea value={reason} maxLength={1000} onChange={e => setReason(e.target.value)}/></label>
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
    {catalog.canAssign && detail.role.publishedRevision !== null && members && <form className="config-form" onSubmit={e => { e.preventDefault(); if (target) void run(csrf => accessRolesApi.assign(target, detail.role.id, csrf, crypto.randomUUID())) }}>
      <label htmlFor="role-assign-member">{t.arMember}</label>
      <select id="role-assign-member" value={target} onChange={e => setTarget(e.target.value)}>
        <option value="">—</option>{choices.map(m => <option key={m.id} value={m.id}>{m.accountId.slice(0, 8)}</option>)}</select>
      <p className="config-hint">{t.arAssignHint}</p>
      <EnterpriseActions><Button type="submit" disabled={busy || view.offline || !target}>{t.arAssign}</Button></EnterpriseActions>
    </form>}
    {problem && <p className="config-error" role="alert">{problem}</p>}
  </section>
}
