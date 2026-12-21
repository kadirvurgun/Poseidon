import { useCallback, useEffect, useState } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { EntityGrid, SegmentedControl, type GridColumn } from '../components/patterns'
import { personLabel } from '../lib/person-label'
import { ApiError } from './api'
import { usageHealthApi, userStatuses, type UsageHealth, type UsageModule, type UsageUser } from './usage-health-api'

// UXF-06 (PO UAT 21.12.2026): "Kullanım sağlığı" shows real use of the product: KPI tiles and two grids (modules, users) counted on the
// server from recorded sign-ins and the audited change history. No number is invented; without data the page says so in plain words.
const copy = localizedCopy('UsageHealth_tsx_copy')
type Words = (typeof copy)['tr']
const word = (w: Words, key: string) => (w as Record<string, string>)[key] ?? key
const moduleState = (m: UsageModule) => m.changes30 > 0 ? 'USED' : m.everUsed ? 'IDLE' : 'NEVER'

export function UsageHealthPanel({ language, offline = false }: { language: Locale; offline?: boolean }) {
  const t = copy[language]
  const [data, setData] = useState<UsageHealth | null>(null), [failure, setFailure] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [view, setView] = useState<'modules' | 'users'>('modules')
  const retry = useCallback(() => { setFailure(null); setAttempt(n => n + 1) }, [])
  useEffect(() => {
    const controller = new AbortController()
    usageHealthApi.read(controller.signal).then(value => { if (!controller.signal.aborted) setData(value) })
      .catch(error => { if (!controller.signal.aborted) setFailure(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [attempt])
  const when = (value: string | null) => value ? new Intl.DateTimeFormat(language === 'tr' ? 'tr-TR' : language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) : t.never
  const moduleName = (m: string) => word(t, 'mod_' + m)

  const moduleColumns: GridColumn<UsageModule>[] = [
    { key: 'module', header: t.col_module, value: m => moduleName(m.module), sortable: true, keep: true },
    { key: 'created', header: t.col_created, value: m => m.created30, sortable: true, align: 'end' },
    { key: 'changes', header: t.col_changes, value: m => m.changes30, sortable: true, align: 'end' },
    { key: 'users', header: t.col_activeUsers, value: m => m.activeUsers30, cell: m => m.activeUsers30 ?? <small>{t.private}</small>, text: m => m.activeUsers30 === null ? t.private : String(m.activeUsers30), sortable: true, align: 'end' },
    { key: 'last', header: t.col_lastActivity, value: m => m.lastActivityAt ? new Date(m.lastActivityAt) : null, cell: m => when(m.lastActivityAt), text: m => when(m.lastActivityAt), sortable: true },
    { key: 'state', header: t.col_state, value: m => moduleState(m), cell: m => <span data-module-state={moduleState(m)}>{word(t, 'ms_' + moduleState(m))}</span>, text: m => word(t, 'ms_' + moduleState(m)), sortable: true,
      filter: { kind: 'select', options: ['USED', 'IDLE', 'NEVER'].map(v => ({ value: v, label: word(t, 'ms_' + v) })) } },
  ]
  const userName = (u: UsageUser) => u.login ?? personLabel(u.accountId, { locale: language })
  const userColumns: GridColumn<UsageUser>[] = [
    { key: 'user', header: t.col_user, value: userName, sortable: true, keep: true },
    { key: 'status', header: t.col_status, value: u => u.status, cell: u => <span data-user-status={u.status}>{word(t, 'us_' + u.status)}</span>, text: u => word(t, 'us_' + u.status), sortable: true,
      filter: { kind: 'select', options: userStatuses.map(v => ({ value: v, label: word(t, 'us_' + v) })) } },
    { key: 'lastSignIn', header: t.col_lastSignIn, value: u => u.lastSignInAt ? new Date(u.lastSignInAt) : null, cell: u => when(u.lastSignInAt), text: u => when(u.lastSignInAt), sortable: true },
    { key: 'signIns', header: t.col_signIns, value: u => u.signIns30, sortable: true, align: 'end' },
    { key: 'changes', header: t.col_userChanges, value: u => u.changes30, sortable: true, align: 'end' },
    { key: 'modules', header: t.col_modules, value: u => u.modules30.length ? u.modules30.map(moduleName).join(', ') : t.noModules },
  ]

  return <section aria-label={t.title} data-testid="usage-health">
    <h2>{t.title}</h2>
    <p>{t.intro}</p>
    {offline && !data && <p role="status">{t.error}</p>}
    {failure ? <div role="alert" data-state={failure.status === 403 ? 'forbidden' : 'error'}><p>{failure.status === 403 ? t.forbidden : t.error}</p>
        {failure.status !== 403 && <Button type="button" variant="outline" onClick={retry}>{t.retry}</Button>}</div>
      : !data ? <p role="status">{t.loading}</p>
      : <>
        <dl className="usage-health__kpis" aria-label={t.kpis} data-testid="usage-kpis" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(11rem, 1fr))', gap: '0.75rem', margin: '1rem 0' }}>
          {([['accounts', data.accounts], ['active7', data.activeUsers7], ['active30', data.activeUsers30], ['signIns30', data.signIns30], ['created30', data.created30],
            ['modulesNeverUsed', data.modulesNeverUsed], ['neverSignedIn', data.neverSignedIn]] as const).map(([key, value]) =>
            <div key={key} data-kpi={key} style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', padding: '0.75rem' }}>
              <dt><small>{word(t, 'kpi_' + key)}</small></dt><dd style={{ margin: 0, fontSize: '1.5rem', fontWeight: 600 }}>{value}</dd></div>)}
        </dl>
        {!data.hasData && <p role="status" data-state="empty">{t.empty}</p>}
        <SegmentedControl label={t.viewLabel} value={view} onChange={setView} options={[{ value: 'modules', label: t.view_modules }, { value: 'users', label: t.view_users }]}/>
        {view === 'modules'
          ? <EntityGrid id="usage-modules" label={t.view_modules} language={language} columns={moduleColumns} rows={data.modules} rowKey={m => m.module} rowLabel={m => moduleName(m.module)}
              selection="none" exportName="usage-modules" emptyText={t.empty}/>
          : <EntityGrid id="usage-users" label={t.view_users} language={language} columns={userColumns} rows={data.users} rowKey={u => u.accountId} rowLabel={userName}
              selection="none" exportName="usage-users" emptyText={t.empty}/>}
        <p><small>{t.privacy} · {t.asOf}: {when(data.asOf)}</small></p>
      </>}
  </section>
}
