import { useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DefinitionFacts, DefinitionGrid, DefinitionPanel } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import type { ConfigView } from './ConfigShell'
import type { MfaRow, SecondFactor } from './sign-in-security-api'

// UXF-07 (PO 21.12.2026 "tüm ekranlarda grid, detay"): users-mfa opens on a grid of the active users with their sign-in method and second
// factor. Read only: resetting a second factor or unlocking an account stays on the person's record in user administration (own checks).
// A person who signs in through the company's provider shows "managed by the provider", never "off": POSEIDON does not see that factor.
const copy = localizedCopy('UsersMfaGrid_copy')
const factorTone: Record<SecondFactor, 'success' | 'warning' | 'neutral'> = { APP_AND_EMAIL: 'success', APP: 'success', EMAIL: 'success', NONE: 'warning', EXTERNAL: 'neutral' }
const factors: readonly SecondFactor[] = ['APP_AND_EMAIL', 'APP', 'EMAIL', 'NONE', 'EXTERNAL']

export function UsersMfaGrid({ rows, view, onNavigate }: { rows: readonly MfaRow[] | ApiError; view: ConfigView; onNavigate: (href: string) => void }) {
  const { language } = view, c = copy[language]
  const [selected, setSelected] = useState<string | null>(null)
  if (rows instanceof ApiError) return <StateMessage kind={rows.status === 403 ? 'info' : 'error'} title={rows.status === 403 ? c.denied : c.loadError}/>
  const name = (r: MfaRow) => r.member.displayName ?? r.member.loginEmail ?? c.unnamed
  const factorText = (f: SecondFactor) => c[`factor_${f}`]
  const method = (r: MfaRow) => r.security ? c.methodLocal : c.methodExternal
  const account = (r: MfaRow) => !r.security ? '—' : r.security.locked ? c.accountLocked : r.security.status === 'Active' ? c.accountActive : c.accountDisabled
  const open = rows.find(r => r.member.id === selected) ?? null
  return <section className="config-panel" aria-labelledby="mfa-grid-title">
    <h2 id="mfa-grid-title">{c.title}</h2>
    <p className="config-hint">{c.intro}</p>
    <DefinitionGrid id="users-mfa" label={c.title} language={language} rows={rows} rowKey={r => r.member.id} rowTitle={name} titleHeader={c.person}
      rowMeta={r => r.member.displayName && r.member.loginEmail ? r.member.loginEmail : undefined} selected={selected} onSelect={setSelected} exportName="kullanici-mfa"
      empty={c.empty}
      columns={[
        { key: 'method', header: c.method, cell: method, value: method },
        { key: 'factor', header: c.factor, value: r => r.factor, cell: r => <Badge tone={factorTone[r.factor]} data-factor={r.factor}>{factorText(r.factor)}</Badge>,
          filter: { kind: 'select', options: factors.map(f => ({ value: f, label: factorText(f) })) } },
        { key: 'account', header: c.account, cell: account, value: account },
        { key: 'last', header: c.lastSignIn, value: r => r.security?.lastSignInAt ?? null, cell: r => r.security?.lastSignInAt ? <DateTimeText value={r.security.lastSignInAt}/> : '—' },
      ]}
      panel={open && <DefinitionPanel key={open.member.id} title={name(open)} eyebrow={c.title} onClose={() => setSelected(null)} language={language} testId="users-mfa-detail"
        actions={<Button variant="outline" onClick={() => onNavigate(`/app/user-admin/${encodeURIComponent(open.member.id)}`)}>{c.openUser}</Button>}>
        <DefinitionFacts items={[{ key: 'method', label: c.method, value: method(open) }, { key: 'factor', label: c.factor, value: <Badge tone={factorTone[open.factor]}>{factorText(open.factor)}</Badge> },
          { key: 'account', label: c.account, value: account(open) }, { key: 'last', label: c.lastSignIn, value: open.security?.lastSignInAt ? <DateTimeText value={open.security.lastSignInAt}/> : '—' }]}/>
        <p className="config-hint">{open.security ? open.factor === 'NONE' ? c.noneHint : c.localHint : c.externalHint}</p>
      </DefinitionPanel>}/>
  </section>
}
