import { useEffect, useMemo, useRef, useState } from 'react'
import qrcode from 'qrcode-generator'
import { Button } from '../components/ui/button'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { accountApi, type TotpSetup } from './account-api'
import { copyText, identitySharedCopy, problemMessage } from './identity-ui'

// IDENTITY-LOCAL-01 WP-E: authenticator-app enrolment (RFC 6238). Used on the account page and in the sign-in
// "mfa_enroll" step (flow="sign-in": the pending sign-in cookie authorizes auth/mfa/enroll/totp[/confirm]). The secret and the recovery codes live
// only in this component's state: never in storage, the URL or a log. Recovery codes are shown once.
export const totpCopy = localizedCopy('TotpEnrollment_tsx_copy')

/** The QR code of an otpauth:// URI as an inline SVG (no HTML injection, no external image host). */
export function QrCode({ value, label }: { value: string; label: string }) {
  const cells = useMemo(() => {
    const qr = qrcode(0, 'M')
    qr.addData(value)
    qr.make()
    const count = qr.getModuleCount(), parts: string[] = []
    for (let r = 0; r < count; r++) for (let c = 0; c < count; c++) if (qr.isDark(r, c)) parts.push(`M${c + 4} ${r + 4}h1v1h-1z`)
    return { size: count + 8, path: parts.join('') }
  }, [value])
  return <svg className="identity-qr" role="img" aria-label={label} viewBox={`0 0 ${cells.size} ${cells.size}`} width="200" height="200" shapeRendering="crispEdges" data-testid="totp-qr">
    <rect width={cells.size} height={cells.size} style={{ fill: 'var(--qr-light)' }}/>
    <path d={cells.path} style={{ fill: 'var(--qr-dark)' }}/>
  </svg>
}

export const groupSecret = (secret: string) => secret.replace(/\s+/g, '').match(/.{1,4}/g)?.join(' ') ?? secret

/** Recovery codes shown once with copy and a .txt download. */
export function RecoveryCodes({ codes, language, onDone }: { codes: readonly string[]; language: Locale; onDone: () => void }) {
  const t = totpCopy[language], shared = identitySharedCopy[language]
  const [copied, setCopied] = useState<'' | 'ok' | 'failed'>('')
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => { heading.current?.focus() }, [])
  const download = () => {
    const url = URL.createObjectURL(new Blob([`POSEIDON\n${t.codesFileHeader}\n\n${codes.join('\n')}\n`], { type: 'text/plain' }))
    const a = document.createElement('a')
    a.href = url; a.download = 'poseidon-recovery-codes.txt'; document.body.append(a); a.click(); a.remove()
    setTimeout(() => URL.revokeObjectURL(url), 0)
  }
  return <section className="identity-section" aria-labelledby="recovery-codes-title" data-testid="recovery-codes">
    <h3 id="recovery-codes-title" ref={heading} tabIndex={-1}>{t.codesTitle}</h3>
    <p className="identity-note">{t.codesOnce}</p>
    <ul className="identity-codes">{codes.map(code => <li key={code}><bdi dir="ltr">{code}</bdi></li>)}</ul>
    <div className="identity-actions">
      <Button type="button" variant="outline" onClick={() => void copyText(codes.join('\n')).then(ok => setCopied(ok ? 'ok' : 'failed'))}>{shared.copy}</Button>
      <Button type="button" variant="outline" onClick={download}>{shared.download}</Button>
      <Button type="button" onClick={onDone}>{t.codesSaved}</Button>
    </div>
    {copied && <p role="status" className="identity-hint">{copied === 'ok' ? shared.copied : shared.copyFailed}</p>}
  </section>
}

type Step = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'scan'; setup: TotpSetup } | { kind: 'codes'; codes: string[] }

export function TotpEnrollment({ language, onDone, onCancel, flow = 'account' }: { language: Locale; onDone: () => void; onCancel?: () => void; flow?: 'account' | 'sign-in' }) {
  const setupCall = flow === 'sign-in' ? accountApi.signInTotpSetup : accountApi.totpSetup
  const confirmCall = flow === 'sign-in' ? accountApi.signInTotpConfirm : accountApi.totpConfirm
  const t = totpCopy[language], shared = identitySharedCopy[language]
  const [step, setStep] = useState<Step>({ kind: 'loading' }), [attempt, setAttempt] = useState(0)
  const [code, setCode] = useState(''), [busy, setBusy] = useState(false), [problem, setProblem] = useState(''), [copied, setCopied] = useState<'' | 'ok' | 'failed'>('')
  useEffect(() => {
    const c = new AbortController()
    setupCall(c.signal).then(setup => setStep({ kind: 'scan', setup }))
      .catch(e => { if (!c.signal.aborted) setStep({ kind: 'error', message: problemMessage(e, shared, t) }) })
    return () => c.abort()
  }, [attempt, shared, t, setupCall])
  const confirm = async () => {
    if (busy || step.kind !== 'scan') return
    const value = code.replace(/\s+/g, '')
    if (!/^\d{6}$/.test(value)) { setProblem(t.codeFormat); return }
    setBusy(true); setProblem('')
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    try {
      const codes = await confirmCall(value, c.signal)
      setCode(''); setStep({ kind: 'codes', codes })
    } catch (e) { setProblem(problemMessage(e, shared, t)) } finally { clearTimeout(timer); setBusy(false) }
  }
  if (step.kind === 'loading') return <p role="status">{shared.loading}</p>
  if (step.kind === 'error') return <div role="alert" className="identity-section"><p className="identity-alert">{step.message}</p>
    <div className="identity-actions"><Button type="button" variant="outline" onClick={() => { setStep({ kind: 'loading' }); setAttempt(x => x + 1) }}>{shared.retry}</Button>
      {onCancel && <Button type="button" variant="outline" onClick={onCancel}>{shared.cancel}</Button>}</div></div>
  // The secret leaves state as soon as the codes are shown; after "saved" the parent unmounts this component.
  if (step.kind === 'codes') return <RecoveryCodes codes={step.codes} language={language} onDone={() => { setStep({ kind: 'loading' }); onDone() }}/>
  const secret = groupSecret(step.setup.secret)
  return <section className="identity-section" aria-labelledby="totp-title" data-testid="totp-enrollment">
    <h3 id="totp-title">{t.title}</h3>
    <ol className="identity-steps">
      <li>{t.stepInstall}</li>
      <li>{t.stepScan}</li>
      <li>{t.stepCode}</li>
    </ol>
    <QrCode value={step.setup.otpauthUri} label={t.qrLabel}/>
    <div className="identity-field">
      <span className="identity-label" id="totp-secret-label">{t.manual}</span>
      <code aria-labelledby="totp-secret-label" data-testid="totp-secret"><bdi dir="ltr">{secret}</bdi></code>
      <div className="identity-actions"><Button type="button" variant="outline" size="sm" onClick={() => void copyText(step.setup.secret).then(ok => setCopied(ok ? 'ok' : 'failed'))}>{t.copySecret}</Button></div>
      {copied && <small role="status" className="identity-hint">{copied === 'ok' ? shared.copied : shared.copyFailed}</small>}
    </div>
    <form className="form-sheet identity-form" onSubmit={e => { e.preventDefault(); void confirm() }}>
      <div className="form-grid"><div className="form-field identity-field">
        <label htmlFor="totp-code">{t.code}</label>
        <input id="totp-code" inputMode="numeric" autoComplete="one-time-code" maxLength={7} value={code} onChange={e => setCode(e.target.value)}
          aria-invalid={!!problem} aria-describedby={problem ? 'totp-problem' : undefined}/>
      </div></div>
      {problem && <p id="totp-problem" role="alert" className="identity-alert">{problem}</p>}
      <div className="identity-actions">
        {onCancel && <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{shared.cancel}</Button>}
        <Button type="submit" disabled={busy}>{busy ? t.confirming : t.confirm}</Button>
      </div>
    </form>
  </section>
}
