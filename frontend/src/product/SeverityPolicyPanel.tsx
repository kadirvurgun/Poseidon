import { useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ConfirmAction, DefinitionFacts, DefinitionGrid, DefinitionPanel, FourEyesNote, patternText, type GridCommand } from '../components/patterns'
import { EnterpriseActions } from './EnterprisePatterns'
import { ApiError } from './api'
import { configApi, policySeverities, severityOutcomes, type DefinitionList, type SeverityRule } from './config-reports-api'
import { failureText, fieldError, fill, when, word, type ConfigView } from './ConfigShell'
import { groupDefinitions } from './TenantDefinitionsWorkspace'

// UAT4-SEVERITY-POLICY-20261207: the tenant's safety-event severity policy (which triaged severity blocks, needs review or does not block).
// A tenant definition (kind SEVERITY_POLICY, code SAFETY_EVENT): one person saves a draft, another person publishes it (four eyes). Without a
// published policy the server keeps HIGH/CRITICAL blocking and lists every other severity for review; nothing is treated as low by default.
const code = 'SAFETY_EVENT'
type Rules = Partial<Record<SeverityRule['severity'], SeverityRule['outcome']>>
const rulesOf = (list: SeverityRule[] | null | undefined): Rules => Object.fromEntries((list ?? []).map(r => [r.severity, r.outcome]))

export function SeverityPolicyPanel({ policy, view, notify }: { policy: DefinitionList | ApiError; view: ConfigView; notify: (message: string) => void }) {
  const { t, language, user } = view
  if (policy instanceof ApiError) return policy.status === 403 ? null : <section className="config-panel" aria-labelledby="severity-policy-title" data-testid="severity-policy">
    <h2 id="severity-policy-title">{t.severityTitle}</h2><p role="alert">{failureText(t, policy)}</p></section>
  return <SeverityPolicyEditor key={groupKey(policy)} policy={policy} view={view} notify={notify} csrf={user.csrfToken ?? null} t={t} language={language}/>
}
const groupKey = (policy: DefinitionList) => { const g = groupDefinitions(policy.items).find(x => x.code === code); return `${g?.draft?.version ?? 0}:${g?.published?.id ?? ''}` }

function SeverityPolicyEditor({ policy, view, notify, csrf, t, language }: { policy: DefinitionList; view: ConfigView; notify: (message: string) => void; csrf: string | null
  t: ConfigView['t']; language: ConfigView['language'] }) {
  const group = groupDefinitions(policy.items).find(g => g.code === code) ?? null
  const draft = group?.draft ?? null, inForce = group?.inForce ?? null
  const [rules, setRules] = useState<Rules>(() => rulesOf((draft ?? group?.published)?.content.severities))
  const [name, setName] = useState(() => (draft ?? group?.published)?.content.name ?? '')
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false), [reason, setReason] = useState(''), [open, setOpen] = useState<string | null>(null), [editing, setEditing] = useState(false)
  const editable = policy.canDraft && (!draft || draft.canEdit) && !view.offline && !!csrf
  // DEF-GRID-20261215: the four levels are fixed, so there is no "New" and no "Delete"; one draft holds all of them.
  const show = (level: string) => { setEditing(false); setOpen(level) }, edit = (level: string) => { setProblem(null); setErrors({}); setEditing(true); setOpen(level) }
  const commands: GridCommand<(typeof policySeverities)[number]>[] = policy.canDraft ? [{ key: 'edit', kind: 'edit', run: rows => edit(rows[0]),
    disabledReason: () => editable ? null : view.offline ? t.offline : patternText('entity.draftLocked', undefined, language) }] : []
  const run = async (action: () => Promise<unknown>, done: string) => {
    if (!csrf) return
    setBusy(true); setErrors({}); setProblem(null)
    try { await action(); notify(done); view.reload() }
    catch (error) { setErrors((error as { errors?: Record<string, string[]> }).errors ?? {}); setProblem(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const severities = policySeverities.filter(s => rules[s]).map(s => ({ severity: s, outcome: rules[s]! }))
  const save = () => run(() => configApi.saveDefinition({ id: draft?.id ?? crypto.randomUUID(), kind: 'SEVERITY_POLICY', code, expectedVersion: draft?.version ?? null,
    content: { name: name.trim() || null, items: [], fields: [], severities } }, csrf!, crypto.randomUUID()), t.savedDraft)
  const decide = (decision: 'PUBLISH' | 'WITHDRAW') => draft && run(() => configApi.decide(draft.id, { expectedVersion: draft.version, contentHash: draft.hash, decision, reason: reason.trim(),
    effectiveFrom: null }, csrf!, crypto.randomUUID()), decision === 'PUBLISH' ? t.published : t.withdrawn)
  const shown = inForce ? rulesOf(inForce.content.severities) : null, saved = rulesOf(draft?.content.severities)
  return <section className="config-panel" aria-labelledby="severity-policy-title" data-testid="severity-policy">
    <h2 id="severity-policy-title">{t.severityTitle}</h2>
    <p className="config-hint">{t.severityDescription}</p>
    {inForce ? <p className="config-meta" data-state="CONFIGURED"><Badge tone="success">{fill(t.stateInForce, { revision: inForce.revision })}</Badge> {fill(t.inForceSince, { revision: inForce.revision, date: when(inForce.effectiveFrom, language)! })}
        {' · '}{policySeverities.map(s => `${word(t, 'sevp_', s)}: ${shown?.[s] ? word(t, 'outcome_', shown[s]!) : t.outcomeUnset}`).join(' · ')}</p>
      : <p role="status" className="config-meta" data-state="UNCONFIGURED"><Badge tone="unknown">{t.stateNotPublished}</Badge> {t.severityNone}</p>}
    {draft && <p className="config-meta">{fill(t.draftRevision, { revision: draft.revision, date: when(draft.savedAt, language)! })}
      {draft.provenance === 'SyntheticUnverified' && <> · <Badge tone="unknown">{t.fictional}</Badge></>}</p>}
    {/* UAT5 (PO 030 "Ayar ve tanım"): the levels as a definition grid; a level opens the editor of the whole draft in the side panel. */}
    <DefinitionGrid id="severity-policy-levels" label={t.severityTitle} language={language} rows={policySeverities} rowKey={s => s} selected={open} onSelect={show} commands={commands}
      titleHeader={t.severityLevel} rowTitle={s => word(t, 'sevp_', s)}
      columns={[{ key: 'inForce', header: t.severityInForceColumn, cell: s => shown?.[s] ? word(t, 'outcome_', shown[s]!) : t.outcomeUnset },
        { key: 'draft', header: t.severityDraftColumn, cell: s => saved[s] ? word(t, 'outcome_', saved[s]!) : t.outcomeUnset }]}
      panel={open && !editing ? <DefinitionPanel title={word(t, 'sevp_', open)} eyebrow={t.severityTitle} code={code} stage={draft ? 'draft' : inForce ? 'published' : 'unknown'}
          onClose={() => setOpen(null)} language={language} testId="severity-policy-view" actions={editable ? <Button type="button" variant="outline" onClick={() => edit(open)}>{patternText('entity.command.edit', undefined, language)}</Button> : undefined}>
          <DefinitionFacts items={[{ key: 'inForce', label: t.severityInForceColumn, value: shown?.[open as SeverityRule['severity']] ? word(t, 'outcome_', shown[open as SeverityRule['severity']]!) : t.outcomeUnset },
            { key: 'draft', label: t.severityDraftColumn, value: saved[open as SeverityRule['severity']] ? word(t, 'outcome_', saved[open as SeverityRule['severity']]!) : t.outcomeUnset }]}/>
        </DefinitionPanel> : open && <DefinitionPanel title={draft ? t.editDraft : t.newRevision} eyebrow={t.severityTitle} code={code} stage={draft ? 'draft' : inForce ? 'published' : 'unknown'}
          onClose={() => setOpen(null)} language={language} testId="severity-policy-editor">
        {problem && <p role="alert" className="config-error">{problem}</p>}
        <fieldset className="config-form" disabled={!editable || busy}>
          <legend>{draft ? t.editDraft : t.newRevision}</legend>
          <label htmlFor="severity-policy-name">{t.listName}</label>
          <input id="severity-policy-name" value={name} maxLength={120} onChange={e => setName(e.target.value)}/>
          <table className="config-table config-rows"><thead><tr><th scope="col">{t.severityLevel}</th><th scope="col">{t.severityOutcome}</th></tr></thead>
            <tbody>{policySeverities.map((s, i) => <tr key={s} data-severity={s} aria-current={s === open ? 'true' : undefined}><th scope="row">{word(t, 'sevp_', s)}</th>
              <td><select aria-label={`${t.severityOutcome}: ${word(t, 'sevp_', s)}`} value={rules[s] ?? ''} aria-invalid={!!fieldError(t, errors, `severities[${i}].outcome`) || undefined}
                onChange={e => setRules(r => ({ ...r, [s]: e.target.value ? e.target.value as SeverityRule['outcome'] : undefined }))}>
                <option value="">{t.outcomeUnset}</option>{severityOutcomes.map(o => <option key={o} value={o}>{word(t, 'outcome_', o)}</option>)}</select></td></tr>)}</tbody></table>
          {fieldError(t, errors, 'severities') && <p className="config-error">{fieldError(t, errors, 'severities')}</p>}
          <p className="config-hint">{t.severityUnassessed}</p>
          <EnterpriseActions><Button type="button" variant="outline" onClick={() => setEditing(false)}>{t.cancel}</Button><Button type="button" onClick={() => void save()}>{t.saveDraft}</Button></EnterpriseActions>
        </fieldset>
      </DefinitionPanel>}/>
    {problem && !open && <p role="alert" className="config-error">{problem}</p>}
    {draft && draft.missing.length > 0 && <><h3>{t.missingTitle}</h3><ul>{draft.missing.map(m => <li key={m} data-missing={m}>
      {m.startsWith('severity:') ? fill(t.missingSeverity, { severity: word(t, 'sevp_', m.slice(9)) }) : word(t, 'missing_', m)}</li>)}</ul></>}
    {draft && (draft.canPublish || draft.canWithdraw) && <fieldset className="config-form config-decision" disabled={busy || view.offline}>
      <legend>{t.decision}</legend>
      <label htmlFor="severity-decision-reason">{t.reason}</label>
      <textarea id="severity-decision-reason" rows={2} value={reason} maxLength={2000} onChange={e => setReason(e.target.value)}/>
      <p className="config-hint">{t.reasonHint}</p>
      <EnterpriseActions>{draft.canWithdraw && <ConfirmAction variant="outline" label={t.withdraw} language={language} disabled={reason.trim().length < 10} onConfirm={() => void decide('WITHDRAW')}/>}
        {draft.canPublish && <ConfirmAction label={t.publish} language={language} disabled={reason.trim().length < 10} onConfirm={() => void decide('PUBLISH')}/>}</EnterpriseActions>
    </fieldset>}
    {draft && !draft.canPublish && policy.canApprove && draft.missing.length === 0 && <FourEyesNote language={language}>{t.ownDraftHint}</FourEyesNote>}
  </section>
}
