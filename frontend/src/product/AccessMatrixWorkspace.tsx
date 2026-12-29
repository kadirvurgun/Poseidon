import { useCallback, useMemo, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DefinitionGrid, DefinitionPanel } from '../components/patterns'
import { localizedCopy, localizedText } from '../i18n/messages'
import type { Locale } from '../i18n'
import { userAdminApi, type Catalog } from './user-admin-api'
import { ConfigShell, fill, word, useConfigLocation, type ConfigCopy, type ConfigView } from './ConfigShell'
import { AccessRoleEditor, type RoleEditorData } from './AccessRoleEditor'
import { accessRolesApi } from './access-roles-api'
import { ApiError } from './api'
import { loadMfaRows, type MfaRow } from './sign-in-security-api'
import { UsersMfaGrid } from './UsersMfaGrid'

// UAT5-ACCESS: the permission-matrix tab is the governed role × module editor (AccessRoleEditor, PO design 021). The fixed system bundles stay
// read-only rows there; company roles are drafted, reviewed and published by another person, all checked by the server.
// v6 permission-matrix, user-groups and users-mfa (Kullanicilar design, Matris pattern). Read-only: the role bundles of the server catalog against
// the modules of the closed permission list, the people in each bundle, and where sign-in security is managed. Groups come from the catalog; this
// product creates no group and changes no grant here (that stays on the user administration page with its own checks).
const paths = ['/app/permission-matrix', '/app/user-groups', '/app/users-mfa'] as const
type Tab = 'matrix' | 'groups' | 'mfa'
export const accessTab = (pathname: string): Tab | null => {
  const m = /^\/app\/(permission-matrix|user-groups|users-mfa)\/?$/.exec(pathname)
  return m ? m[1] === 'permission-matrix' ? 'matrix' : m[1] === 'user-groups' ? 'groups' : 'mfa' : null
}
const admin = localizedCopy('UserAdmin_tsx_copy')
// UXF-09: the groups a company edits itself are managed in identity administration (the fixed role groups here stay read-only).
const uxf09 = localizedCopy('AccessMatrixWorkspaceUxf09_copy')
type Loaded = { catalog: Catalog; counts?: Record<string, number>; roles?: RoleEditorData; mfa?: MfaRow[] | ApiError }
export type Level = 'none' | 'read' | 'write' | 'decide'

/** Highest access a bundle has in one module: a decision authority, any other write, read-only, or none. */
export function moduleLevel(catalog: Catalog, bundle: string, module: string): Level {
  const granted = new Set(catalog.bundles.find(b => b.code === bundle)?.permissions ?? [])
  const inModule = catalog.permissions.filter(p => p.module === module && granted.has(p.code))
  if (!inModule.length) return 'none'
  if (inModule.some(p => p.decisionAuthority)) return 'decide'
  return inModule.some(p => !/\.read$/.test(p.code)) ? 'write' : 'read'
}

export function AccessMatrixWorkspace() {
  const [href, navigate] = useConfigLocation(paths)
  const tab = accessTab(href.split('?')[0]) ?? 'matrix'
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const catalog = await userAdminApi.catalog(signal)
    if (tab === 'matrix') {
      const roles = await accessRolesApi.catalog(signal)
      // Assignment candidates (first page of active members) only for an administrator who may assign; the server re-checks each one.
      const members = roles.canAssign ? (await userAdminApi.list({ status: 'Active', bundle: '', q: '', offset: 0 }, signal)).items : null
      return { catalog, roles: { roles, members } }
    }
    // UXF-07: users-mfa opens on the grid of active users and their second factor; a refused read keeps the page with its note.
    if (tab === 'mfa') return { catalog, mfa: await loadMfaRows(signal).catch((error: unknown) => { if (signal.aborted) throw error; return error instanceof ApiError ? error : new ApiError(0, 'network') }) }
    if (tab !== 'groups') return { catalog }
    const totals = await Promise.all(catalog.bundles.map(b => userAdminApi.list({ status: 'Active', bundle: b.code, q: '', offset: 0 }, signal).then(p => [b.code, p.total] as const)))
    return { catalog, counts: Object.fromEntries(totals) }
  }, [tab])
  return <ConfigShell titleKey="pairs.m_c0f1a2b3c4d5e604" description={t => t.accessDescription} load={load} onNavigate={navigate}
    tabs={t => [{ href: '/app/permission-matrix', label: t.tabMatrix, current: tab === 'matrix' }, { href: '/app/user-groups', label: t.tabGroups, current: tab === 'groups' },
      { href: '/app/users-mfa', label: t.tabMfa, current: tab === 'mfa' }]}>
    {(data, view) => tab === 'matrix' ? data.roles ? <AccessRoleEditor data={data.roles} view={view}/> : <Matrix catalog={data.catalog} view={view}/> : tab === 'groups' ? <Groups catalog={data.catalog} counts={data.counts!} view={view} onNavigate={navigate}/>
      : <>{data.mfa && <UsersMfaGrid rows={data.mfa} view={view} onNavigate={navigate}/>}<SignInSecurity view={view}/></>}
  </ConfigShell>
}

const bundleName = (language: Locale, code: string) => word(admin[language] as unknown as ConfigCopy, 'bundle_', code)
const levelTone = { none: 'unknown', read: 'neutral', write: 'info', decide: 'warning' } as const

function Matrix({ catalog, view }: { catalog: Catalog; view: ConfigView }) {
  const { t, language } = view
  const modules = useMemo(() => [...new Set(catalog.permissions.map(p => p.module))].sort((a, b) => word(t, 'mod_', a).localeCompare(word(t, 'mod_', b), language)), [catalog, t, language])
  const [open, setOpen] = useState<{ bundle: string; module: string } | null>(null)
  if (!catalog.bundles.length) return <StateMessage kind="empty" title={t.noBundles}/>
  return <section className="config-panel" aria-labelledby="matrix-title">
    <h2 id="matrix-title">{t.matrixTitle}</h2>
    <p className="config-hint">{t.matrixHint}</p>
    <ul className="config-legend" aria-label={t.legend}>{(['read', 'write', 'decide', 'none'] as const).map(l => <li key={l}><Badge tone={levelTone[l]}>{word(t, 'level_', l)}</Badge> {word(t, 'levelHint_', l)}</li>)}</ul>
    <div className="config-scroll" tabIndex={0} role="region" aria-label={t.matrixTitle}><table className="config-table config-matrix" data-testid="permission-matrix">
      <thead><tr><th scope="col">{t.module}</th>{catalog.bundles.map(b => <th key={b.code} scope="col">{bundleName(language, b.code)}</th>)}</tr></thead>
      <tbody>{modules.map(m => <tr key={m}><th scope="row">{word(t, 'mod_', m)}</th>{catalog.bundles.map(b => { const level = moduleLevel(catalog, b.code, m)
        return <td key={b.code} data-level={level}>{level === 'none' ? <span className="config-secondary" aria-label={word(t, 'level_', level)}>—</span>
          : <Button variant="link" aria-label={`${bundleName(language, b.code)} · ${word(t, 'mod_', m)}: ${word(t, 'level_', level)}`} onClick={() => setOpen({ bundle: b.code, module: m })}>
              {/* QA-042: plain words in the matrix (a badge in every cell made up to 12 badges a row). */}{word(t, 'level_', level)}</Button>}</td> })}</tr>)}</tbody>
    </table></div>
    {open && <Detail catalog={catalog} bundle={open.bundle} module={open.module} view={view} onClose={() => setOpen(null)}/>}
  </section>
}

// The individual permissions of one cell. Codes are support detail only, under their plain-language access kind.
function Detail({ catalog, bundle, module, view, onClose }: { catalog: Catalog; bundle: string; module: string; view: ConfigView; onClose: () => void }) {
  const { t, language } = view
  const granted = new Set(catalog.bundles.find(b => b.code === bundle)?.permissions ?? [])
  const rows = catalog.permissions.filter(p => p.module === module && granted.has(p.code))
  return <section className="config-panel" aria-live="polite" aria-labelledby="matrix-detail">
    <h3 id="matrix-detail">{bundleName(language, bundle)} · {word(t, 'mod_', module)}</h3>
    <ul>{rows.map(p => <li key={p.code}>{p.decisionAuthority ? t.kindDecision : /\.read$/.test(p.code) ? t.kindRead : t.kindWrite}
      <details className="config-support"><summary>{t.supportDetail}</summary><code>{p.code}</code></details></li>)}</ul>
    <Button variant="outline" onClick={onClose}>{t.close}</Button>
  </section>
}

function Groups({ catalog, counts, view, onNavigate }: { catalog: Catalog; counts: Record<string, number>; view: ConfigView; onNavigate: (href: string) => void }) {
  const { t, language } = view
  // DEF-GRID-20261215: the product's fixed role groups, read-only: no New, Edit or Delete (company roles are on the matrix tab).
  const [selected, setSelected] = useState<string | null>(null), open = catalog.bundles.find(b => b.code === selected) ?? null
  const decides = (b: Catalog['bundles'][number]) => b.permissions.some(p => catalog.permissions.find(x => x.code === p)?.decisionAuthority)
  const modules = [...new Set(catalog.permissions.map(p => p.module))].sort((a, b) => word(t, 'mod_', a).localeCompare(word(t, 'mod_', b), language))
  return <section className="config-panel" aria-labelledby="groups-title">
    <h2 id="groups-title">{t.groupsTitle}</h2>
    <p className="config-hint">{t.groupsHint}</p>
    <DefinitionGrid id="user-groups" label={t.groupsTitle} language={language} rows={catalog.bundles} rowKey={b => b.code} rowTitle={b => bundleName(language, b.code)} titleHeader={t.group}
      selected={selected} onSelect={setSelected} exportName="sistem-gruplari"
      columns={[{ key: 'members', header: t.activeMembers, value: b => counts[b.code] ?? null, cell: b => counts[b.code] ?? t.unknown, align: 'end' }, { key: 'permissions', header: t.permissionTotal, value: b => b.permissions.length, cell: b => b.permissions.length, align: 'end' },
        { key: 'decision', header: t.decisionRights, cell: b => decides(b) ? <Badge tone="warning">{t.hasDecisionRights}</Badge> : t.noDecisionRights }]}
      panel={open && <DefinitionPanel title={bundleName(language, open.code)} eyebrow={t.group} onClose={() => setSelected(null)} language={language} testId="user-group-detail"
        actions={<Button variant="outline" onClick={() => onNavigate(`/app/user-admin?bundle=${encodeURIComponent(open.code)}`)}>{t.activeMembers}: {counts[open.code] ?? t.unknown}</Button>}>
        <dl className="config-facts">{modules.map(m => ({ m, level: moduleLevel(catalog, open.code, m) })).filter(x => x.level !== 'none').map(({ m, level }) => <div key={m} style={{ display: 'contents' }}><dt>{word(t, 'mod_', m)}</dt><dd><Badge tone={levelTone[level]}>{word(t, 'level_', level)}</Badge></dd></div>)}</dl>
      </DefinitionPanel>}/>
    <p className="config-hint">{fill(t.groupsSource, { count: catalog.bundles.length })}</p>
    <p className="config-hint" data-testid="editable-groups">{uxf09[language]?.editableGroupsHint}{uxf09[language]?.editableGroupsHint && ' '}
      <a href="/app/identity-admin" onClick={e => { e.preventDefault(); onNavigate('/app/identity-admin') }}>{localizedText(language, 'pairs.m_1d0c1a0000000002')}</a></p>
  </section>
}

// users-mfa (IDENTITY-LOCAL-01): POSEIDON's own sign-in holds password hashes and second factors; the rules are in the identity policy. The per-person state is the
// UsersMfaGrid above (UXF-07); this panel says where the rules are managed.
function SignInSecurity({ view }: { view: ConfigView }) {
  const { t } = view
  return <section className="config-panel" aria-labelledby="mfa-title">
    <h2 id="mfa-title">{t.mfaTitle}</h2>
    <StateMessage kind="info" title={t.mfaManagedByIdp}>{t.mfaNote}</StateMessage>
    <p><a href="/app/identity-admin">{localizedText(view.language, 'pairs.m_1d0c1a0000000002')}</a> · <a href="/app/account">{t.mfaOwnAccount}</a></p>
    <p className="config-hint">{t.mfaDecision}</p>
  </section>
}
