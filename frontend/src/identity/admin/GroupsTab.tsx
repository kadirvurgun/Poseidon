import { useMemo, useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import { ConfirmAction, DefinitionGrid, DefinitionPanel, DeleteRecord } from '../../components/patterns/DefinitionGrid'
import type { GridCommand } from '../../components/patterns/EntityGrid'
import { usePatternText } from '../../components/patterns/text'
import { RecordFormActions } from '../../components/patterns/RecordForm'
import type { Locale } from '../../i18n'
import { userAdminApi, type PermissionOption } from '../../product/user-admin-api'
import { accessRolesApi } from '../../product/access-roles-api'
import { identityAdminApi, type GroupDetail, type GroupSummary } from '../identity-admin-api'
import type { IdentitySession } from '../identity-http'
import { identitySharedCopy } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead, type AdminCopy } from './admin-shared'

// IDENTITY-LOCAL-01 IDN-08 "Gruplar": a user group gives its members published tenant roles and individual permissions.
// Every link is bounded by the editor's own authority; decision-authority permissions never come from a group (they are
// appointments). The server refuses and names the reason; the picker only previews what it will refuse.
// DEF-GRID-20261215: the standard definition grid with New / View / Edit / Deactivate or Activate / Delete. Only an empty group is
// deleted, so a delete never takes access away; a group with members, roles or permissions is retired or emptied first.
export function GroupsTab({ language, session }: { language: Locale; session: IdentitySession | null }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language], pt = usePatternText(language)
  const list = useRead(signal => identityAdminApi.groups(signal), [])
  const [selected, setSelected] = useState<string | null>(null), [mode, setMode] = useState<'view' | 'edit' | 'new'>('view')
  const cmd = useCommand()
  const [code, setCode] = useState(''), [name, setName] = useState(''), [description, setDescription] = useState('')
  const codeOk = /^[A-Z][A-Z0-9_-]{1,39}$/.test(code), manage = !!list.value?.canManage
  const open = (id: string, next: 'view' | 'edit') => { cmd.clear(); setSelected(id); setMode(next) }
  const close = () => { setSelected(null); setMode('view') }
  const create = async () => {
    if (!codeOk || !name.trim()) return
    const created = await cmd.run(signal => identityAdminApi.createGroup({ code, name: name.trim(), description: description.trim() || null }, signal), 'created')
    if (created !== undefined) {
      list.reload()
      const id = created && typeof created === 'object' && 'group' in created && created.group && typeof created.group === 'object' && 'id' in created.group ? String(created.group.id)
        : created && typeof created === 'object' && 'id' in created ? String(created.id) : null
      // The new group opens in edit mode: its members, roles and permissions are added there.
      if (id) { setSelected(id); setMode('edit') } else close()
    }
  }
  const setStatus = async (g: GroupSummary, status: 'Active' | 'Retired') => {
    if (await cmd.run(signal => identityAdminApi.updateGroup(g.id, { name: g.name, description: g.description, status, expectedVersion: g.version }, signal)) !== undefined) list.reload()
  }
  const remove = async (g: GroupSummary) => {
    if (await cmd.run(signal => identityAdminApi.deleteGroup(g.id, g.version, signal), 'deleted', pt('entity.deleted', { name: g.name })) !== undefined) { close(); list.reload() }
  }
  const named = (g: GroupSummary | undefined) => ({ name: g ? `${g.name} (${g.code})` : '' })
  const used = (g: GroupSummary) => g.memberCount + g.roleCount + g.permissionCount > 0 ? pt('entity.inUse') : null
  const commands: GridCommand<GroupSummary>[] = manage ? [
    { key: 'new', kind: 'new', run: () => { cmd.clear(); setCode(''); setName(''); setDescription(''); setSelected(null); setMode('new') } },
    { key: 'edit', kind: 'edit', run: rows => open(rows[0].id, 'edit') },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: g => g.status !== 'Active', confirm: rows => pt('entity.retireConfirm', named(rows[0])), run: rows => setStatus(rows[0], 'Retired') },
    { key: 'activate', kind: 'activate', hidden: g => g.status === 'Active', confirm: rows => pt('entity.activateConfirm', named(rows[0])), run: rows => setStatus(rows[0], 'Active') },
    { key: 'delete', kind: 'delete', selection: 'one', disabledReason: rows => rows[0] ? used(rows[0]) : null, confirm: rows => pt('entity.deleteConfirm', named(rows[0])), run: rows => remove(rows[0]) },
  ] : []
  const row = list.value?.items.find(g => g.id === selected) ?? null
  const panel = mode === 'new' && manage ? <DefinitionPanel title={t.groupCreate} eyebrow={t.tab_groups} language={language} onClose={close}>
      <form className="form-sheet identity-form" aria-label={t.groupCreate} onSubmit={e => { e.preventDefault(); void create() }}>
        <div className="form-grid"><div className="form-field identity-field"><label htmlFor="group-code">{t.code}</label>
          <input id="group-code" value={code} maxLength={40} onChange={e => setCode(e.target.value.toUpperCase())} aria-invalid={code !== '' && !codeOk} aria-describedby="group-code-hint"/>
          <small id="group-code-hint" className="identity-hint">{t.codeHint}</small></div>
        <div className="form-field identity-field"><label htmlFor="group-name">{t.name}</label><input id="group-name" value={name} maxLength={200} onChange={e => setName(e.target.value)}/></div>
        <div className="form-field identity-field"><label htmlFor="group-desc">{t.description}</label><textarea id="group-desc" value={description} maxLength={1000} onChange={e => setDescription(e.target.value)}/></div></div>
        <RecordFormActions label={t.groupCreate} start={<Button type="button" variant="outline" onClick={close}>{shared.cancel}</Button>}
          submit={<Button type="submit" disabled={cmd.busy || !codeOk || !name.trim()}>{t.create}</Button>}/>
      </form></DefinitionPanel>
    : selected ? <DefinitionPanel key={selected} title={row?.name ?? t.groupDetail} eyebrow={t.tab_groups} code={row?.code} language={language} onClose={close} testId="group-detail"
        actions={manage && row ? mode === 'edit' ? <Button type="button" variant="outline" onClick={() => setMode('view')}>{shared.close}</Button> : <>
          <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => open(row.id, 'edit')}>{pt('entity.command.edit')}</Button>
          {row.status === 'Active'
            ? <ConfirmAction variant="outline" language={language} disabled={cmd.busy} label={pt('entity.command.retire')} title={pt('entity.command.retire')} description={pt('entity.retireConfirm', named(row))} onConfirm={() => void setStatus(row, 'Retired')}/>
            : <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => void setStatus(row, 'Active')}>{pt('entity.command.activate')}</Button>}
          <DeleteRecord confirm={pt('entity.deleteConfirm', named(row))} blocked={used(row)} busy={cmd.busy} onDelete={() => void remove(row)} language={language}/>
        </> : undefined}>
        <GroupEditor key={mode + (row?.status ?? '')} id={selected} language={language} t={t} edit={mode === 'edit'} groupable={list.value?.groupablePermissions ?? []} onChanged={list.reload} actorId={session?.actorId ?? null}/>
      </DefinitionPanel>
    : undefined
  return <div className="identity-section identity-section--grid" data-testid="identity-groups">
    <p>{t.groupsIntro}</p>
    <CommandNotice state={cmd} language={language} t={t} onReload={list.reload}/>
    <ReadState loading={list.loading && !list.value} error={list.error} language={language} onRetry={list.reload}/>
    {list.value && <DefinitionGrid id="identity-groups" label={t.tab_groups} language={language} rows={list.value.items} rowKey={g => g.id} rowTitle={g => g.name} rowMeta={g => g.code} titleHeader={t.name}
      columns={[
        { key: 'status', header: t.status, value: g => g.status, cell: g => <Badge tone={g.status === 'Active' ? 'success' : 'neutral'}>{g.status === 'Active' ? t.status_Active : t.retired}</Badge>,
          filter: { kind: 'select', options: [{ value: 'Active', label: t.status_Active }, { value: 'Retired', label: t.retired }] } },
        { key: 'members', header: t.groupMembers, value: g => g.memberCount, cell: g => g.memberCount, align: 'end' },
        { key: 'roles', header: t.groupRoles, value: g => g.roleCount, cell: g => g.roleCount, align: 'end' },
        { key: 'permissions', header: t.groupPermissions, value: g => g.permissionCount, cell: g => g.permissionCount, align: 'end' }]}
      selected={selected} onSelect={id => open(id, 'view')} commands={commands} empty={t.groupsEmpty} exportName="gruplar" panel={panel}/>}
  </div>
}

function GroupEditor({ id, language, t, groupable, edit, onChanged }: {
  id: string; language: Locale; t: AdminCopy; groupable: string[]; edit: boolean; onChanged: () => void; actorId: string | null
}) {
  const detail = useRead(signal => identityAdminApi.group(id, signal), [id])
  const cmd = useCommand()
  const reload = () => { detail.reload(); onChanged() }
  const link = async (kind: 'members' | 'roles' | 'permissions', value: string, add: boolean) => {
    if (await cmd.run(signal => identityAdminApi.groupLink(id, kind, value, add, signal), add ? 'linked' : 'unlinkedRow') !== undefined) reload()
  }
  return <section aria-label={t.groupDetail} className="identity-section">
    <CommandNotice state={cmd} language={language} t={t} onReload={reload}/>
    <ReadState loading={detail.loading && !detail.value} error={detail.error} language={language} onRetry={detail.reload}/>
    {/* View is read-only whatever the reader may do; Edit shows the forms the server allows. */}
    {detail.value && <GroupBody g={edit ? detail.value : { ...detail.value, canManage: false }} t={t} language={language} groupable={groupable} busy={cmd.busy} link={link}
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
  const roles = useRead(signal => manage ? accessRolesApi.catalog(signal).then(c => c.roles.filter(r => r.publishedRevision !== null && r.retiredAt === null)) : Promise.resolve([]), [manage])
  const catalog = useRead(signal => manage ? userAdminApi.catalog(signal).then(c => c.permissions) : Promise.resolve([] as PermissionOption[]), [manage])
  const [member, setMember] = useState(''), [role, setRole] = useState('')
  const disabled = busy || !manage
  return <>
    {g.editorMissing.length > 0 && <p className="identity-note" data-state="editor-missing">{t.editorMissing} {g.editorMissing.join(', ')}</p>}
    <form className="form-sheet identity-form" aria-label={t.groupEdit} onSubmit={e => { e.preventDefault(); if (name.trim()) void save({ name: name.trim(), description: description.trim() || null, status: g.group.status, expectedVersion: g.group.version }) }}>
      <div className="form-grid"><div className="form-field identity-field"><label htmlFor={`g-name-${g.group.id}`}>{t.name}</label><input id={`g-name-${g.group.id}`} value={name} maxLength={200} disabled={!manage} onChange={e => setName(e.target.value)}/></div>
      <div className="form-field identity-field"><label htmlFor={`g-desc-${g.group.id}`}>{t.description}</label><textarea id={`g-desc-${g.group.id}`} value={description} maxLength={1000} disabled={!manage} onChange={e => setDescription(e.target.value)}/></div></div>
      {manage && <RecordFormActions label={t.groupEdit} submit={<Button type="submit" disabled={disabled || !name.trim()}>{shared.save}</Button>}/>}
    </form>

    <h4>{t.groupMembers}</h4>
    {g.members.length === 0 ? <p data-state="empty">{t.groupMembersEmpty}</p> : <ul>{g.members.map(m => <li key={m.membershipId} data-member={m.membershipId}>
      {m.displayName ?? <bdi dir="ltr">{m.accountId.slice(0, 8)}</bdi>} · {m.status}
      {manage && <> <ConfirmAction size="sm" variant="outline" language={language} disabled={disabled} label={t.remove} description={t.removeMemberConfirm} onConfirm={() => void link('members', m.membershipId, false)}/></>}</li>)}</ul>}
    {manage && <form className="form-sheet" aria-label={t.addMember} onSubmit={e => { e.preventDefault(); if (member) void link('members', member, true).then(() => setMember('')) }}>
      <div className="form-grid"><div className="form-field"><label htmlFor={`g-member-${g.group.id}`}>{t.addMember}</label>
      <select id={`g-member-${g.group.id}`} value={member} onChange={e => setMember(e.target.value)}><option value="">{t.choose}</option>
        {(members.value ?? []).filter(m => !g.members.some(x => x.membershipId === m.id)).map(m => <option key={m.id} value={m.id}>{m.displayName ?? m.accountId.slice(0, 8)}</option>)}</select></div></div>
      <Button type="submit" size="sm" disabled={disabled || !member}>{t.add}</Button></form>}

    <h4>{t.groupRoles}</h4>
    {g.roles.length === 0 ? <p data-state="empty">{t.groupRolesEmpty}</p> : <ul>{g.roles.map(r => <li key={r.roleId} data-role={r.roleId}>{r.name} · {r.permissions.length}
      {manage && <> <ConfirmAction size="sm" variant="outline" language={language} disabled={disabled} label={t.remove} description={t.removeRoleConfirm} onConfirm={() => void link('roles', r.roleId, false)}/></>}</li>)}</ul>}
    {manage && <form className="form-sheet" aria-label={t.addRole} onSubmit={e => { e.preventDefault(); if (role) void link('roles', role, true).then(() => setRole('')) }}>
      <div className="form-grid"><div className="form-field"><label htmlFor={`g-role-${g.group.id}`}>{t.addRole}</label>
      <select id={`g-role-${g.group.id}`} value={role} onChange={e => setRole(e.target.value)}><option value="">{t.choose}</option>
        {(roles.value ?? []).filter(r => !g.roles.some(x => x.roleId === r.id)).map(r => <option key={r.id} value={r.id}>{r.name}</option>)}</select></div></div>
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
