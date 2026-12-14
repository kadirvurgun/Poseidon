import { useId, useState, type InputHTMLAttributes, type KeyboardEvent } from 'react'
import { Check, Eye, EyeOff, X } from 'lucide-react'
import { ApiError } from '../product/api'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { passwordChecks, type PasswordRules } from './identity-http'
import './identity.css'

// IDENTITY-LOCAL-01 WP-E: small parts shared by the sign-in, account and administration screens.
export const identitySharedCopy = localizedCopy('IdentityShared_tsx_copy')
export type SharedCopy = (typeof identitySharedCopy)[Locale]
/** A copy word by key. A key whose name would read as a credential literal in the shipped bundle (`method_Password`,
 * `code_invalid_password`) is stored with the `_text` suffix (client secret scan, IDENTITY-LOCAL-01). */
export const word = (t: object, key: string): string | undefined =>
  (t as Record<string, string>)[key] ?? (t as Record<string, string>)[key + '_text']

/** One sentence for a failed request; a code the screen knows (`code_<code>` in its own copy) wins over the generic text. */
export function problemMessage(e: unknown, shared: SharedCopy, own?: object): string {
  if (!(e instanceof ApiError)) return shared.network
  const specific = own && word(own, 'code_' + e.code)
  if (specific) return specific
  if (e.status === 0) return shared.network
  if (e.status === 429) return shared.requestLimit
  if (e.status === 403) return shared.forbidden
  if (e.status === 404) return shared.notFound
  if (e.status === 409 || e.status === 412) return shared.conflict
  return shared.error
}

/** The password policy codes of a refusal, as sentences (unknown codes fall back to one generic line). */
export function passwordProblemLines(e: unknown, shared: SharedCopy, rules?: PasswordRules): string[] {
  if (!(e instanceof ApiError)) return []
  const codes = e.code === 'password_policy' ? Object.values(e.errors).flat() : e.code.startsWith('password_') ? [e.code] : []
  return [...new Set(codes)].map(code => passwordCodeText(code, shared, rules))
}
export function passwordCodeText(code: string, shared: SharedCopy, rules?: PasswordRules): string {
  const line = word(shared, code)
  if (!line) return shared.password_other
  return line.replace('{{min}}', String(rules?.minLength ?? 12)).replace('{{max}}', String(rules?.maxLength ?? 128))
}

type PasswordFieldProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'type' | 'onChange' | 'value'> & {
  label: string; value: string; onValueChange: (value: string) => void; shared: SharedCopy; hint?: string
}
/** Password input with show/hide and a Caps Lock hint. The value lives only in the caller's component state. */
export function PasswordField({ label, value, onValueChange, shared, hint, id, ...rest }: PasswordFieldProps) {
  const generated = useId(), inputId = id ?? generated
  const [visible, setVisible] = useState(false), [caps, setCaps] = useState(false)
  const track = (e: KeyboardEvent<HTMLInputElement>) => setCaps(typeof e.getModifierState === 'function' && e.getModifierState('CapsLock'))
  const described = [hint ? `${inputId}-hint` : '', caps ? `${inputId}-caps` : ''].filter(Boolean).join(' ') || undefined
  return <div className="identity-field">
    <label htmlFor={inputId}>{label}</label>
    <div className="identity-password">
      <input id={inputId} type={visible ? 'text' : 'password'} value={value} onChange={e => onValueChange(e.target.value)} onKeyUp={track} onKeyDown={track}
        aria-describedby={described} spellCheck={false} autoCapitalize="none" {...rest}/>
      <button type="button" className="identity-reveal" aria-pressed={visible} aria-controls={inputId} aria-label={visible ? shared.hide : shared.show}
        title={visible ? shared.hide : shared.show} onClick={() => setVisible(v => !v)}>{visible ? <EyeOff aria-hidden="true"/> : <Eye aria-hidden="true"/>}</button>
    </div>
    {hint && <small id={`${inputId}-hint`} className="identity-hint">{hint}</small>}
    {caps && <small id={`${inputId}-caps`} className="identity-caps" role="status">{shared.capsLock}</small>}
  </div>
}

/** Live checklist of the policy rules the browser can preview; the server repeats every check and adds the rest. */
export function PasswordChecklist({ value, rules, shared, refused = [] }: { value: string; rules: PasswordRules; shared: SharedCopy; refused?: readonly string[] }) {
  const checks = passwordChecks(value, rules)
  return <div className="identity-checklist" data-testid="password-checklist">
    <p className="identity-checklist-title">{shared.checklist}</p>
    <ul>
      {checks.map(c => <li key={c.code} data-code={c.code} data-met={c.met}>
        {c.met ? <Check aria-hidden="true"/> : <X aria-hidden="true"/>}
        <span>{passwordCodeText(c.code, shared, rules)}</span><span className="sr-only"> · {c.met ? shared.met : shared.notMet}</span>
      </li>)}
    </ul>
    {refused.length > 0 && <ul role="alert" className="identity-refused">{refused.map(line => <li key={line}>{line}</li>)}</ul>}
    <small className="identity-hint">{shared.serverChecks}</small>
  </div>
}

/** Copies text to the clipboard; reports whether it worked so the caller can show "copied" or the manual fallback. */
export async function copyText(value: string): Promise<boolean> {
  try { await navigator.clipboard.writeText(value); return true } catch { return false }
}
