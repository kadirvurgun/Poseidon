import { useMemo, useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import { ConfirmAction } from '../../components/patterns/DefinitionGrid'
import type { Locale } from '../../i18n'
import { userAdminApi, type PermissionOption } from '../../product/user-admin-api'
import { accessRolesApi } from '../../product/access-roles-api'
import { identityAdminApi, type GroupDetail } from '../identity-admin-api'
import type { IdentitySession } from '../identity-http'
import { identitySharedCopy } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead, type AdminCopy } from './admin-shared'

// IDENTITY-LOCAL-01 IDN-08 "Gruplar": a user group gives its members published tenant roles and individual permissions.
// Every link is bounded by the editor's own authority; decision-authority permissions never come from a group (they are
// appointments). The server refuses and names the reason; the picker only previews what it will refuse.
export function GroupsTab({ language, session }: { language: Locale; session: IdentitySession | null }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language]
  const list = useRead(signal => identityAdminApi.groups(signal), [])
  const [selected, setSelected] = useState<string | null>(null)
  const cmd = useCommand()
  const [code, setCode] = useState(''), [name, setName] = useState(''), [description, setDescription] = useState('')
  const codeOk = /^[A-Z][A-Z0-9_-]{1,39}$/.test(code)
  const create = async () => {
    if (!codeOk || !name.trim()) return
    const created = await cmd.run(signal => identityAdminApi.createGroup({ code, name: name.trim(), description: description.trim() || null }, signal), 'created')
    if (created !== undefined) {
      setCode(''); setName(''); setDescription(''); list.reload()
      const id = created && typeof created === 'object' && 'group' in created && created.group && typeof created.group === 'object' && 'id' in created.group ? String(created.group.id)
        : created && typeof created === 'object' && 'id' in created ? String(created.id) : null
      if (id) setSelected(id)
    }
  }
  return <div className="identity-section" data-testid="identity-groups">
    <p>{t.groupsIntro}</p>
    <CommandNotice state={cmd} language={language} t={t} onReload={list.reload}/>
    <ReadState loading={list.loading} error={list.error} language={language} onRetry={list.reload}/>
    {list.value && <>
      {list.value.items.length === 0 ? <p data-state="empty">{t.groupsEmpty}</p> : <table className="identity-table">
        <thead><tr><th scope="col">{t.name}</th><th scope="col">{t.status}</th><th scope="col">{t.groupMembers}</th><th scope="col">{t.groupRoles}</th><th scope="col">{t.groupPermissions}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></tr></thead>
        <tbody>{list.value.items.map(g => <tr key={g.id} data-group={g.id} aria-selected={selected === g.id}>
          <th scope="row">{g.name} <code>{g.code}</code></th>
          <td><Badge tone={g.status === 'Active' ? 'success' : 'neutral'}>{g.status === 'Active' ? t.status_Active : t.retired}</Badge></td>
          <td>{g.memberCount}</td><td>{g.roleCount}</td><td>{g.permissionCount}</td>
          <td><Button type="button" size="sm" variant="outline" onClick={() => setSelected(g.id)}>{t.open}</Button></td>
        </tr>)}</tbody></table>}
      {list.value.canManage && <form className="identity-form" aria-label={t.groupCreate} onSubmit={e => { e.preventDefault(); void create() }}>
        <h3>{t.groupCreate}</h3>
        <div className="identity-field"><label htmlFor="group-code">{t.code}</label>
          <input id="group-code" value={code} maxLength={40} onChange={e => setCode(e.target.value.toUpperCase())} aria-invalid={code !== '' && !codeOk} aria-describedby="group-code-hint"/>
          <small id="group-code-hint" className="identity-hint">{t.codeHint}</small></div>
        <div className="identity-field"><label htmlFor="group-name">{t.name}</label><input id="group-name" value={name} maxLength={200} onChange={e => setName(e.target.value)}/></div>
        <div className="identity-field"><label htmlFor="group-desc">{t.description}</label><textarea id="group-desc" value={description} maxLength={1000} onChange={e => setDescription(e.target.value)}/></div>
        <div className="identity-actions"><Button type="submit" disabled={cmd.busy || !codeOk || !name.trim()}>{t.create}</Button></div>
      </form>}
    </>}
    {selected && <GroupEditor key={selected} id={selected} language={language} t={t} groupable={list.value?.groupablePermissions ?? []} onChanged={list.reload}
      onClose={() => setSelected(null)} closeLabel={shared.close} actorId={session?.actorId ?? null}/>}
  </div>
}

function GroupEditor({ id, language, t, groupable, onChanged, onClose, closeLabel }: {
  id: string; language: Locale; t: AdminCopy; groupable: string[]; onChanged: () => void; onClose: () => void; closeLabel: string; actorId: string | null
}) {
  const detail = useRead(signal => identityAdminApi.group(id, signal), [id])
  const cmd = useCommand()
  const reload = () => { detail.reload(); onChanged() }
  const link = async (kind: 'members' | 'roles' | 'permissions', value: string, add: boolean) => {
    if (await cmd.run(signal => identityAdminApi.groupLink(id, kind, value, add, signal), add ? 'linked' : 'unlinkedRow') !== undefined) reload()
  }
  return <section aria-label={t.groupDetail} className="identity-section" data-testid="group-detail">
    <div className="identity-actions"><h3>{detail.value?.group.name ?? t.groupDetail}</h3><Button type="button" size="sm" variant="outline" onClick={onClose}>{closeLabel}</Button></div>
    <CommandNotice state={cmd} language={language} t={t} onReload={reload}/>
    <ReadState loading={detail.loading} error={detail.error} language={language} onRetry={detail.reload}/>
    {detail.value && <GroupBody g={detail.value} t={t} language={language} groupable={groupable} busy={cmd.busy} link={link}
      save={async body => { if (await cmd.run(signal => identityAdminApi.updateGroup(id, body, signal)) !== undefined) reload() }}/>}
  </section>
}

function GroupBody({ g, t, language, groupable, busy, link, save }: {
  g: GroupDetail; t: AdminCopy; language: Locale; groupable: string[]; busy: boolean
  link: (kind: 'members' | 'roles' | 'permissions', value: string, add: boolean) => Promise<void>
  save: (body: { name: string; description: string | null; status: string; expectedVersion: number }) => Promise<void>
}) {
  const shared = identitySharedCopy[language]
  const [name, setName] = useState(g.group.name), [description, setDescription] = useState(g.group.description ?? '')
  const manage = g.canManage
  const members = useRead(signal => manage ? userAdminApi.list({ status: 'Active', bundle: '', q: '', offset: 0 }, signal).then(p => p.items) : Promise.resolve([]), [manage])
  const roles = useRead(signal => manage ? accessRolesApi.catalog(signal).then(c => c.roles.filter(r => r.publishedRevision !== null)) : Promise.resolve([]), [manage])
  const catalog = useRead(signal => manage ? userAdminApi.catalog(signal).then(c => c.permissions) : Promise.resolve([] as PermissionOption[]), [manage])
  const [member, setMember] = useState(''), [role, setRole] = useState('')
  const disabled = busy || !manage
  return <>
    {g.editorMissing.length > 0 && <p className="identity-note" data-state="editor-missing">{t.editorMissing} {g.editorMissing.join(', ')}</p>}
    <form className="identity-form" aria-label={t.groupEdit} onSubmit={e => { e.preventDefault(); if (name.trim()) void save({ name: name.trim(), description: description.trim() || null, status: g.group.status, expectedVersion: g.group.version }) }}>
      <div className="identity-field"><label htmlFor={`g-name-${g.group.id}`}>{t.name}</label><input id={`g-name-${g.group.id}`} value={name} maxLength={200} disabled={!manage} onChange={e => setName(e.target.value)}/></div>
      <div className="identity-field"><label htmlFor={`g-desc-${g.group.id}`}>{t.description}</label><textarea id={`g-desc-${g.group.id}`} value={description} maxLength={1000} disabled={!manage} onChange={e => setDescription(e.target.value)}/></div>
      {manage && <div className="identity-actions"><Button type="submit" disabled={disabled || !name.trim()}>{shared.save}</Button>
        <Button type="button" variant="outline" disabled={disabled} onClick={() => void save({ name: g.group.name, description: g.group.description, status: g.group.status === 'Active' ? 'Retired' : 'Active', expectedVersion: g.group.version })}>
          {g.group.status === 'Active' ? t.retire : t.reactivate}</Button></div>}
    </form>

    <h4>{t.groupMembers}</h4>
    {g.members.length === 0 ? <p data-state="empty">{t.groupMembersEmpty}</p> : <ul>{g.members.map(m => <li key={m.membershipId} data-member={m.membershipId}>
      {m.displayName ?? <bdi dir="ltr">{m.accountId.slice(0, 8)}</bdi>} · {m.status}
      {manage && <> <ConfirmAction size="sm" variant="outline" language={language} disabled={disabled} label={t.remove} description={t.removeMemberConfirm} onConfirm={() => void link('members', m.membershipId, false)}/></>}</li>)}</ul>}
    {manage && <form className="identity-actions" aria-label={t.addMember} onSubmit={e => { e.preventDefault(); if (member) void link('members', member, true).then(() => setMember('')) }}>
      <label htmlFor={`g-member-${g.group.id}`}>{t.addMember}</label>
      <select id={`g-member-${g.group.id}`} value={member} onChange={e => setMember(e.target.value)}><option value="">{t.choose}</option>
        {(members.value ?? []).filter(m => !g.members.some(x => x.membershipId === m.id)).map(m => <option key={m.id} value={m.id}>{m.displayName ?? m.accountId.slice(0, 8)}</option>)}</select>
      <Button type="submit" size="sm" disabled={disabled || !member}>{t.add}</Button></form>}

    <h4>{t.groupRoles}</h4>
    {g.roles.length === 0 ? <p data-state="empty">{t.groupRolesEmpty}</p> : <ul>{g.roles.map(r => <li key={r.roleId} data-role={r.roleId}>{r.name} · {r.permissions.length}
      {manage && <> <ConfirmAction size="sm" variant="outline" language={language} disabled={disabled} label={t.remove} description={t.removeRoleConfirm} onConfirm={() => void link('roles', r.roleId, false)}/></>}</li>)}</ul>}
    {manage && <form className="identity-actions" aria-label={t.addRole} onSubmit={e => { e.preventDefault(); if (role) void link('roles', role, true).then(() => setRole('')) }}>
      <label htmlFor={`g-role-${g.group.id}`}>{t.addRole}</label>
      <select id={`g-role-${g.group.id}`} value={role} onChange={e => setRole(e.target.value)}><option value="">{t.choose}</option>
        {(roles.value ?? []).filter(r => !g.roles.some(x => x.roleId === r.id)).map(r => <option key={r.id} value={r.id}>{r.name}</option>)}</select>
      <Button type="submit" size="sm" disabled={disabled || !role}>{t.add}</Button>
      <small className="identity-hint">{t.rolePublishedOnly}</small></form>}

    <h4>{t.groupPermissions}</h4>
    {g.permissions.length === 0 ? <p data-state="empty">{t.groupPermissionsEmpty}</p> : <ul>{g.permissions.map(p => <li key={p} data-permission={p}><code>{p}</code>
      {manage && <> <ConfirmAction size="sm" variant="outline" language={language} disabled={disabled} label={t.remove} description={t.removePermissionConfirm} onConfirm={() => void link('permissions', p, false)}/></>}</li>)}</ul>}
    {manage && <PermissionPicker t={t} options={catalog.value ?? []} loading={catalog.loading} unavailable={!!catalog.error} groupable={groupable} linked={g.permissions}
      disabled={disabled} add={p => void link('permissions', p, true)} groupId={g.group.id}/>}
    {g.grants.length > 0 && <><h4>{t.groupGrants} ({g.grants.length})</h4><p className="identity-hint">{t.groupGrantsHint}</p>
      <ul className="identity-codes">{g.grants.map(p => <li key={p}><code>{p}</code></li>)}</ul></>}
  </>
}

/** Searchable permission picker. Decision-authority permissions are shown disabled with the reason (never groupable). */
export function PermissionPicker({ t, options, loading, unavailable, groupable, linked, disabled, add, groupId }: {
  t: AdminCopy; options: PermissionOption[]; loading: boolean; unavailable: boolean; groupable: string[]; linked: string[]; disabled: boolean; add: (p: string) => void; groupId: string
}) {
  const [query, setQuery] = useState('')
  const visible = useMemo(() => { const q = query.trim().toLowerCase()
    return options.filter(o => !linked.includes(o.code) && (!q || o.code.toLowerCase().includes(q) || o.module.toLowerCase().includes(q))).slice(0, 50) }, [options, linked, query])
  return <div className="identity-section" data-testid="permission-picker">
    <div className="identity-field"><label htmlFor={`perm-search-${groupId}`}>{t.permissionSearch}</label>
      <input id={`perm-search-${groupId}`} type="search" value={query} onChange={e => setQuery(e.target.value)} aria-describedby={`perm-search-hint-${groupId}`}/>
      <small id={`perm-search-hint-${groupId}`} className="identity-hint">{t.permissionSearchHint}</small></div>
    {loading && <p role="status">{t.loadingPermissions}</p>}
    {unavailable && <p className="identity-note">{t.permissionsUnavailable}</p>}
    {!loading && !unavailable && (visible.length === 0 ? <p data-state="empty">{t.permissionNoMatch}</p> : <ul className="identity-table" aria-label={t.permissionResults}>
      {visible.map(o => { const decision = o.decisionAuthority, notGroupable = !decision && groupable.length > 0 && !groupable.includes(o.code)
        return <li key={o.code} data-permission={o.code} data-decision={decision}>
          <code>{o.code}</code> <small>{o.module}</small>{' '}
          <Button type="button" size="sm" variant="outline" disabled={disabled || decision || notGroupable} onClick={() => add(o.code)}
            aria-describedby={decision || notGroupable ? `perm-why-${o.code}` : undefined}>{t.add}</Button>
          {decision && <small id={`perm-why-${o.code}`} className="identity-hint"> {t.code_decision_authority_not_groupable}</small>}
          {notGroupable && <small id={`perm-why-${o.code}`} className="identity-hint"> {t.notGroupable}</small>}
        </li> })}</ul>)}
  </div>
}
