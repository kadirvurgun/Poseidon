import { useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import { DateTimeText } from '../../components/DateTimeText'
import { ConfirmAction } from '../../components/patterns/DefinitionGrid'
import { RecordForm, RecordFormActions, RecordFormSection } from '../../components/patterns/RecordForm'
import type { Locale } from '../../i18n'
import { booleanSettings, identityAdminApi, mfaModes, numberSettings, settingRanges, validatePolicy, type MfaMode, type PolicySettings, type PolicyView } from '../identity-admin-api'
import type { IdentitySession } from '../identity-http'
import { word } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, sameId, useCommand, useRead, type AdminCopy } from './admin-shared'

// IDENTITY-LOCAL-01 "Kimlik politikası": the tenant's password, lockout, token, MFA, session and login-as rules. A change is a
// draft with a reason; another identity administrator approves or rejects it (maker-checker: the author never approves).
// Until a revision is approved the secure defaults (NIST SP 800-63B rev4) apply.
type Group = { key: string; numbers: (typeof numberSettings[number])[]; flags: (typeof booleanSettings[number])[]; mfa?: boolean }
const groups: Group[] = [
  { key: 'strength', numbers: ['passwordMinLength', 'passwordMaxLength'], flags: ['requireUppercase', 'requireLowercase', 'requireDigit', 'requireSymbol'] },
  { key: 'history', numbers: ['passwordHistory', 'passwordMaxAgeDays'], flags: [] },
  { key: 'lockout', numbers: ['lockoutThreshold', 'lockoutMinutes'], flags: [] },
  { key: 'tokens', numbers: ['resetTokenMinutes', 'verificationTokenHours'], flags: ['requireVerifiedEmail'] },
  { key: 'mfa', numbers: [], flags: ['allowTotp', 'allowEmailOtp'], mfa: true },
  { key: 'session', numbers: ['sessionMinutes'], flags: ['allowPasswordSignIn'] },
  { key: 'impersonation', numbers: ['impersonationMaxMinutes'], flags: ['impersonationEnabled'] },
  // SYSADMIN-02 (PO 13.12.2026): off by default; when on, the system administrator approves its own configuration (recorded as such).
  { key: 'administration', numbers: [], flags: ['systemAdministratorSelfApproval'] },
]
const allKeys = [...numberSettings, ...booleanSettings, 'mfaMode'] as const
const changed = (a: PolicySettings, b: PolicySettings) => allKeys.filter(k => a[k] !== b[k])
const show = (t: AdminCopy, k: string, v: unknown) => typeof v === 'boolean' ? (v ? t.on : t.off) : k === 'mfaMode' ? word(t, 'mfa_' + v) ?? String(v) : String(v)

export function PolicyTab({ language, session }: { language: Locale; session: IdentitySession | null }) {
  const t = identityAdminCopy[language]
  const view = useRead(signal => identityAdminApi.policy(signal), [])
  return <div className="identity-section" data-testid="identity-policy">
    <p>{t.policyIntro}</p>
    <ReadState loading={view.loading} error={view.error} language={language} onRetry={view.reload}/>
    {view.value && <PolicyBody key={`${view.value.draft?.version ?? 0}-${view.value.effectiveRevision ?? 0}`} v={view.value} t={t} language={language}
      actorId={session?.actorId ?? null} reload={view.reload}/>}
  </div>
}

function PolicyBody({ v, t, language, actorId, reload }: { v: PolicyView; t: AdminCopy; language: Locale; actorId: string | null; reload: () => void }) {
  const cmd = useCommand()
  const draft = v.draft
  const editable = draft ? v.canEditDraft : v.canDraft
  const [form, setForm] = useState<PolicySettings>(() => ({ ...(draft && v.canEditDraft ? draft.settings : v.effective) }))
  const [reason, setReason] = useState(draft && v.canEditDraft ? draft.reason : '')
  const invalid = validatePolicy(form)
  const ownDraft = !!draft && sameId(draft.authorId, actorId)
  // SYSADMIN-02: the server allows deciding an own draft only for a system administrator of a tenant that enabled self-approval.
  const selfApproval = ownDraft && v.canDecide
  const set = <K extends keyof PolicySettings>(k: K, value: PolicySettings[K]) => setForm(f => ({ ...f, [k]: value }))
  const save = async () => {
    if (invalid.length || !reason.trim()) return
    if (await cmd.run(signal => identityAdminApi.saveDraft({ settings: form, reason: reason.trim(), ...(draft ? { expectedVersion: draft.version } : {}) }, signal), 'draftSaved') !== undefined) reload()
  }
  const decide = async (approve: boolean) => {
    if (!draft) return
    if (await cmd.run(signal => identityAdminApi.decideDraft(approve, { revision: draft.revision, expectedVersion: draft.version }, signal), approve ? 'approved' : 'rejected') !== undefined) reload()
  }
  return <>
    <CommandNotice state={cmd} language={language} t={t} onReload={reload}/>
    <div className="identity-note" data-source={v.source}>
      <p><strong>{t.policyEffective}:</strong> {v.source === 'approved' ? t.policySourceApproved.replace('{{revision}}', String(v.effectiveRevision ?? '')) : t.policySourceDefault}</p>
    </div>
    {draft && <section aria-label={t.policyDraft} className="identity-section" data-testid="policy-draft" data-own={ownDraft}>
      <h3>{t.policyDraft} · {t.revision} {draft.revision}</h3>
      <p>{t.policyAuthor}: {ownDraft ? t.you : <bdi dir="ltr">{draft.authorId.slice(0, 8)}</bdi>} · <DateTimeText value={draft.createdAt}/></p>
      <p>{t.policyReason}: {draft.reason}</p>
      {(() => { const diff = changed(v.effective, draft.settings)
        return diff.length === 0 ? <p>{t.policyNoChanges}</p> : <table className="identity-table"><thead><tr><th scope="col">{t.policySetting}</th><th scope="col">{t.policyNow}</th><th scope="col">{t.policyProposed}</th></tr></thead>
          <tbody>{diff.map(k => <tr key={k} data-setting={k}><td>{word(t, 'f_' + k) ?? k}</td><td>{show(t, k, v.effective[k])}</td><td><strong>{show(t, k, draft.settings[k])}</strong></td></tr>)}</tbody></table> })()}
      <p className="identity-note" data-testid="maker-checker">{t.makerChecker}</p>
      {ownDraft && !selfApproval && <p className="identity-alert" data-state="own-draft">{t.ownDraftBlocked}</p>}
      {selfApproval && <p className="identity-note" data-state="self-approval">{t.ownDraftSelfApproval}</p>}
      {!ownDraft && !v.canDecide && <p className="identity-hint" data-state="no-decide">{word(t, 'blocked_' + v.decisionBlockedReason) ?? t.cannotDecide}</p>}
      <RecordFormActions label={t.policyDraft}
        start={<ConfirmAction variant="destructive" language={language} disabled={cmd.busy || ownDraft && !selfApproval || !v.canDecide} label={t.reject} description={t.rejectConfirm} onConfirm={() => void decide(false)}/>}
        submit={<Button type="button" disabled={cmd.busy || ownDraft && !selfApproval || !v.canDecide} onClick={() => void decide(true)}>{t.approve}</Button>}/>
    </section>}
    {editable ? <RecordForm columns label={t.policyForm} title={draft ? t.policyEditDraft : t.policyNewDraft}><form className="form-sheet identity-form" aria-label={t.policyForm} onSubmit={e => { e.preventDefault(); void save() }}>
      {groups.map(g => <RecordFormSection key={g.key} fieldset columns title={word(t, 'g_' + g.key)} description={word(t, 'gh_' + g.key)}>
        {g.mfa && <div className="form-field identity-field"><label htmlFor="pol-mfaMode">{t.f_mfaMode}</label>
          <select id="pol-mfaMode" value={form.mfaMode} onChange={e => set('mfaMode', e.target.value as MfaMode)} aria-describedby="pol-mfaMode-hint">
            {mfaModes.map(m => <option key={m} value={m}>{word(t, 'mfa_' + m)}</option>)}</select>
          <small id="pol-mfaMode-hint" className="identity-hint">{word(t, 'mfah_' + form.mfaMode)}</small></div>}
        {g.numbers.map(k => <div key={k} className="form-field identity-field"><label htmlFor={`pol-${k}`}>{word(t, 'f_' + k)}</label>
          <input id={`pol-${k}`} type="number" step={1} min={settingRanges[k][0]} max={settingRanges[k][1]} value={Number.isNaN(form[k]) ? '' : form[k]}
            onChange={e => set(k, e.target.value === '' ? Number.NaN : Number(e.target.value))} aria-describedby={`pol-${k}-hint`}/>
          <small id={`pol-${k}-hint`} className="identity-hint">{word(t, 'h_' + k)} {t.range.replace('{{min}}', String(settingRanges[k][0])).replace('{{max}}', String(settingRanges[k][1]))}</small></div>)}
        {g.flags.map(k => <div key={k} className="form-field identity-field"><label><input type="checkbox" checked={form[k]} onChange={e => set(k, e.target.checked)} aria-describedby={`pol-${k}-hint`}/> {word(t, 'f_' + k)}</label>
          <small id={`pol-${k}-hint`} className="identity-hint">{word(t, 'h_' + k)}</small></div>)}
      </RecordFormSection>)}
      <RecordFormSection columns><div className="form-field identity-field"><label htmlFor="pol-reason">{t.policyReason}</label>
        <textarea id="pol-reason" required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} aria-describedby="pol-reason-hint"/>
        <small id="pol-reason-hint" className="identity-hint">{t.policyReasonHint}</small></div></RecordFormSection>
      {invalid.length > 0 && <ul role="alert" className="identity-alert">{invalid.map(code => <li key={code} data-code={code}>{word(t, 'err_' + code) ?? code}</li>)}</ul>}
      <RecordFormActions sticky label={t.policyForm} draft={<Button type="submit" disabled={cmd.busy || invalid.length > 0 || !reason.trim()}>{t.saveDraft}</Button>}/>
    </form></RecordForm> : !draft && <p className="identity-hint" data-state="read-only">{t.policyReadOnly}</p>}
    <section aria-label={t.policyHistory} className="identity-section">
      <h3>{t.policyHistory}</h3>
      {v.history.length === 0 ? <p data-state="empty">{t.policyHistoryEmpty}</p> : <ol reversed>{v.history.map(h => <li key={h.revision} data-revision={h.revision}>
        {t.revision} {h.revision} · <Badge tone={h.state === 'Approved' ? 'success' : h.state === 'Rejected' ? 'danger' : 'neutral'}>{word(t, 'state_' + h.state) ?? h.state}</Badge> · <DateTimeText value={h.createdAt}/>
        {h.decidedAt && <> · {t.decidedAt} <DateTimeText value={h.decidedAt}/></>} · {h.reason}</li>)}</ol>}
    </section>
  </>
}
