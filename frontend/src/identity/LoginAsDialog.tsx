import { useEffect, useId, useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { identityAdminApi, impersonationReasons, type ImpersonationReason } from './identity-admin-api'
import { CommandNotice, identityAdminCopy, useCommand } from './admin/admin-shared'
import { identitySharedCopy, word } from './identity-ui'

// IDENTITY-LOCAL-01 IDN-06: "Login as" a user. Off by default (policy), needs identity.impersonate, a reason code and a time box
// within the policy maximum; the session it opens is READ-ONLY and fully audited. The server decides every refusal.
export const loginAs = { go: (href: string) => window.location.assign(href) }

export function LoginAsDialog({ accountId, targetName, language, maxMinutes = 30, enabled, onClose }: {
  accountId: string; targetName: string; language: Locale; maxMinutes?: number; enabled?: boolean; onClose: () => void
}) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language], id = useId()
  const [reason, setReason] = useState<ImpersonationReason | ''>(''), [reference, setReference] = useState('')
  const [minutes, setMinutes] = useState(String(Math.min(30, maxMinutes)))
  const cmd = useCommand(), first = useRef<HTMLSelectElement>(null)
  useEffect(() => { first.current?.focus() }, [])
  const value = Number(minutes), minutesOk = Number.isInteger(value) && value >= 1 && value <= maxMinutes
  const submit = async () => {
    if (!reason || !minutesOk) return
    const started = await cmd.run(signal => identityAdminApi.impersonate({ targetAccountId: accountId, reasonCode: reason, reference: reference.trim() || null, minutes: value }, signal), 'impersonation')
    if (started !== undefined) loginAs.go('/app')
  }
  return <div role="dialog" aria-modal="true" aria-labelledby={`${id}-title`} aria-describedby={`${id}-notice`} className="identity-dialog" data-testid="login-as-dialog"
    onKeyDown={e => { if (e.key === 'Escape') { e.stopPropagation(); onClose() } }}>
    <h2 id={`${id}-title`}>{t.loginAsTitle.replace('{{name}}', targetName)}</h2>
    <p id={`${id}-notice`} className="identity-note">{t.loginAsNotice.replace('{{max}}', String(maxMinutes))}</p>
    {enabled === false && <p className="identity-alert" data-state="disabled">{t.code_impersonation_disabled}</p>}
    <form className="form-sheet identity-form" onSubmit={e => { e.preventDefault(); void submit() }}>
      <div className="form-grid"><div className="form-field identity-field">
        <label htmlFor={`${id}-reason`}>{t.loginAsReason}</label>
        <select id={`${id}-reason`} ref={first} required value={reason} onChange={e => setReason(e.target.value as ImpersonationReason | '')}>
          <option value="">{t.choose}</option>
          {impersonationReasons.map(r => <option key={r} value={r}>{word(t, 'reason_' + r) ?? r}</option>)}
        </select>
      </div>
      <div className="form-field identity-field">
        <label htmlFor={`${id}-ref`}>{t.loginAsReference}</label>
        <input id={`${id}-ref`} value={reference} maxLength={120} onChange={e => setReference(e.target.value)} aria-describedby={`${id}-ref-hint`}/>
        <small id={`${id}-ref-hint`} className="identity-hint">{t.loginAsReferenceHint}</small>
      </div>
      <div className="form-field identity-field">
        <label htmlFor={`${id}-minutes`}>{t.loginAsMinutes}</label>
        <input id={`${id}-minutes`} type="number" min={1} max={maxMinutes} step={1} required value={minutes} onChange={e => setMinutes(e.target.value)}
          aria-invalid={!minutesOk} aria-describedby={`${id}-minutes-hint`}/>
        <small id={`${id}-minutes-hint`} className="identity-hint">{t.loginAsMinutesHint.replace('{{max}}', String(maxMinutes))}</small>
      </div></div>
      <CommandNotice state={cmd} language={language} t={t}/>
      <div className="identity-actions">
        <Button type="button" variant="outline" onClick={onClose} disabled={cmd.busy}>{shared.cancel}</Button>
        <Button type="submit" disabled={cmd.busy || !reason || !minutesOk || enabled === false}>{cmd.busy ? t.loginAsStarting : t.loginAsStart}</Button>
      </div>
    </form>
  </div>
}
