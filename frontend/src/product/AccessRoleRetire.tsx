import { useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DefinitionPanel, FormField, RecordFormActions, fieldProps, useFormAttempt } from '../components/patterns'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { ApiError } from './api'
import { accessRolesApi, type RoleCatalog, type RoleDetail } from './access-roles-api'
import { fill as fillText, type ConfigView } from './ConfigShell'

// UXF-10 custom role retire (54.02 Rev4 paragraphs 70, 167-169, 187-220; TenantRolePolicy.RetireRefusal). The grid row command is offered for every
// company role and disabled with the reason the server would give: a fixed system role, a sample role, an open draft, or a role still bound to people or
// user groups (the counts are shown; nothing is unbound implicitly). Retiring is one-way and asks for a reason and a confirmation. The server decides.
export const retireCopy = localizedCopy('Uxf10BeRoleRetire')
export type RetireCopy = typeof retireCopy['tr']
type Role = RoleCatalog['roles'][number]

/** Why the role cannot be retired now, or null. A retired role has no retire command at all. */
export function retireBlocked(r: RetireCopy, row: { system: string | null; role: Role | null }, offline: boolean): string | null {
  if (row.system || !row.role) return r.blockedSystem
  const role = row.role
  if (role.synthetic) return r.blockedSynthetic
  if (role.draftRevision !== null) return r.blockedDraft
  if (role.assignedCount > 0 || role.groupCount > 0) return fillText(r.blockedInUse, { assigned: role.assignedCount, groups: role.groupCount })
  return offline ? r.blockedOffline : null
}
export function retireProblem(r: RetireCopy, error: unknown): string | null {
  return error instanceof ApiError ? (r as Record<string, string>)['err_' + error.code] ?? null : null
}

export function RetiredBadge({ language }: { language: Locale }) {
  return <Badge tone="neutral" data-state="retired">{retireCopy[language].badge}</Badge>
}

export function RetireRolePanel({ role, view, onDone, onCancel, fallbackProblem }: { role: Role; view: ConfigView; onDone: (detail: RoleDetail, notice: string) => void
  onCancel: () => void; fallbackProblem: (error: unknown) => string }) {
  const { language, user } = view, r = retireCopy[language]
  const [reason, setReason] = useState(''), [confirming, setConfirming] = useState(false), [busy, setBusy] = useState(false), [problem, setProblem] = useState<string | null>(null)
  const key = useRef<string | null>(null)
  const missing = reason.trim().length === 0 ? [{ fieldId: 'role-retire-reason', label: r.reason, message: r.required }] : []
  const attempt = useFormAttempt(missing)
  const run = async () => {
    if (!user.csrfToken) return
    setBusy(true); setProblem(null); setConfirming(false)
    key.current ??= crypto.randomUUID()
    try { onDone(await accessRolesApi.retire(role.id, role.version, reason.trim(), user.csrfToken, key.current), fillText(r.done, { name: role.name })) }
    catch (error) {
      setProblem(retireProblem(r, error) ?? fallbackProblem(error))
      // A refusal is final for this attempt: a new attempt gets a new key (a lost reply alone is retried with the same key).
      if (error instanceof ApiError && error.status >= 400 && error.status < 500) key.current = null
    } finally { setBusy(false) }
  }
  return <DefinitionPanel title={fillText(r.title, { name: role.name })} code={role.code} onClose={onCancel} language={language} testId="role-retire">
    <p className="config-note" role="note">{r.intro}</p>
    <form className="form-sheet config-form" noValidate aria-label={r.retire} onSubmit={e => { e.preventDefault(); if (attempt.pass()) setConfirming(true) }}>
      <div className="form-grid"><FormField id="role-retire-reason" label={r.reason} required hint={r.reasonHint} error={attempt.of('role-retire-reason')} language={language}>
        <textarea {...fieldProps('role-retire-reason', attempt.of('role-retire-reason'), true)} value={reason} maxLength={1000} disabled={busy}
          onChange={e => { setReason(e.target.value); setConfirming(false) }}/>
      </FormField></div>
      {problem && <p className="config-error" role="alert">{problem}</p>}
      {confirming && <div className="confirm-action__dialog" role="alertdialog" aria-label={r.confirmTitle}>
        <p className="confirm-action__title">{r.confirmTitle}</p>
        <p className="confirm-action__body">{fillText(r.confirmBody, { name: role.name })}</p>
        <span className="confirm-action__buttons">
          <Button type="button" variant="outline" size="sm" onClick={() => setConfirming(false)}>{r.cancel}</Button>
          <Button type="button" variant="destructive" size="sm" disabled={busy || view.offline} onClick={() => void run()}>{r.confirm}</Button>
        </span>
      </div>}
      <RecordFormActions label={r.retire} language={language} problems={attempt.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{r.cancel}</Button>}
        submit={<Button type="submit" variant="destructive" disabled={busy || view.offline}>{r.retire}</Button>}/>
    </form>
  </DefinitionPanel>
}
