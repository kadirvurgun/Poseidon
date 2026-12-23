import { ReferenceNames, ReferenceText } from './RecordReferences'
import { riskBarrierTypes, riskLinkField, type RiskAssessmentContent, type RiskControl, type RiskMethod, type RiskRating, type RiskResult } from './risk-api'
import { RiskField, RiskRatingResult, type RiskCopy } from './RiskWorkspaceParts'

// UAT-RISK-02 / UAT-RISK-03 (50.01 Rev3 paragraphs 38, 101-102, 117, 431): the control matrix of a hazard. A control names its barrier type, a stated
// effectiveness (PASS, FAIL or UNKNOWN; blank is UNKNOWN) and evidence from the assessment's own Evidence links. The residual result is a lookup in
// the published method; the server says what it rests on. A stated PASS is a claim, never a green "effective" state.
type Hazard = RiskAssessmentContent['hazards'][number]
export type EvidenceOption = { id: string; token: string }
const word = (t: RiskCopy, prefix: string, code: string) => (t as Readonly<Record<string, string>>)[prefix + code] ?? code
export const effectivenessOf = (c: Pick<RiskControl, 'effectiveness'>) => c.effectiveness ?? 'UNKNOWN'
export const evidenceOf = (c: Pick<RiskControl, 'evidenceRefs'>) => c.evidenceRefs ?? []

// Preview in the editor only, with the same order the server uses (RiskPolicy.Residual); the saved record shows the server's answer.
export function previewRating(method: RiskMethod | undefined, rating: RiskRating): RiskResult {
  if (!method) return { state: 'METHOD_UNCONFIGURED', result: null, rank: null }
  const cell = rating.likelihood && rating.severity ? method.content.cells.find(c => c.likelihood === rating.likelihood && c.severity === rating.severity) : undefined
  return cell ? { state: 'ASSESSED', result: cell.result, rank: cell.rank } : { state: 'NOT_ASSESSED', result: null, rank: null }
}
export function residualBasis(rated: RiskResult, controls: readonly RiskControl[]) {
  if (rated.state !== 'ASSESSED') return rated.state
  if (controls.length === 0) return 'NO_CONTROLS'
  if (controls.some(c => effectivenessOf(c) === 'FAIL')) return 'CONTROL_NOT_EFFECTIVE'
  if (controls.some(c => effectivenessOf(c) === 'UNKNOWN')) return 'CONTROL_EFFECTIVENESS_UNKNOWN'
  if (controls.some(c => evidenceOf(c).length === 0)) return 'CONTROL_EVIDENCE_MISSING'
  return 'CONTROLS_EVIDENCED'
}
// A control may only name evidence that is still an Evidence link of the assessment.
export const pruneEvidence = (content: RiskAssessmentContent, evidence: readonly string[]): RiskAssessmentContent =>
  ({ ...content, hazards: content.hazards.map(h => ({ ...h, controls: h.controls.map(c => ({ ...c, evidenceRefs: evidenceOf(c).filter(id => evidence.includes(id)) })) })) })

export function ResidualBasis({ basis, review, t }: { basis: string; review: boolean; t: RiskCopy }) {
  return <span className={`risk-badge ${review ? 'risk-badge-unknown' : 'risk-badge-recorded'}`} data-basis={basis} data-review={review}>{word(t, 'rb_', basis)}{review ? ` · ${t.residualReview}` : ''}</span>
}
const Effect = ({ value, t }: { value: string; t: RiskCopy }) => <span className={`risk-badge ${value === 'UNKNOWN' ? 'risk-badge-unknown' : value === 'FAIL' ? 'risk-badge-open' : 'risk-badge-recorded'}`} data-effectiveness={value}>{word(t, 'ef_', value)}</span>
const facts = (evidence: readonly EvidenceOption[]) => evidence.map(e => ({ [riskLinkField.Evidence.field]: { state: 'Known', value: e.token } }))
const EvidenceName = ({ id, evidence, t }: { id: string; evidence: readonly EvidenceOption[]; t: RiskCopy }) => {
  const token = evidence.find(e => e.id === id)?.token
  return token ? <ReferenceText field={riskLinkField.Evidence.field} value={token}/> : <span className="risk-badge risk-badge-unknown">{t.linkUnavailable}</span>
}

// Read-only matrix of one saved hazard with the server's residual result.
export function ControlMatrix({ hazard, residual, basis, review, evidence, vessel, t }: { hazard: Hazard; residual: RiskResult | null; basis: string | null; review: boolean; evidence: readonly EvidenceOption[]; vessel: string; t: RiskCopy }) {
  return <ReferenceNames vessel={vessel} kind="Risk" records={facts(evidence)}><div className="risk-control-matrix">
    <table aria-label={`${t.controlMatrix}: ${hazard.description}`}>
      <thead><tr><th scope="col">{t.controls}</th><th scope="col">{t.barrierType}</th><th scope="col">{t.effectiveness}</th><th scope="col">{t.evidenceRefs}</th><th scope="col">{t.controlOwner}</th></tr></thead>
      <tbody>{hazard.controls.map(c => <tr key={c.id} data-control={c.id}><td>{c.description}{c.required ? ` · ${t.required}` : ''}</td><td>{c.barrierType ? word(t, 'bt_', c.barrierType) : <span className="risk-badge risk-badge-unknown">{t.unknown}</span>}</td>
        <td><Effect value={effectivenessOf(c)} t={t}/></td><td>{evidenceOf(c).length === 0 ? <span className="risk-badge risk-badge-unknown">{t.noEvidence}</span> : <ul>{evidenceOf(c).map(id => <li key={id}><EvidenceName id={id} evidence={evidence} t={t}/></li>)}</ul>}</td>
        <td>{c.owner ?? t.unknown}</td></tr>)}</tbody>
    </table>
    <p>{t.residualRisk}: {residual ? <RiskRatingResult result={residual} t={t}/> : t.notAssessed} {basis && <ResidualBasis basis={basis} review={review} t={t}/>}</p>
  </div></ReferenceNames>
}

// The barrier fields of one control in the editor.
export function ControlBarrierFields({ control: c, evidence, vessel, t, onChange }: { control: RiskControl; evidence: readonly EvidenceOption[]; vessel: string; t: RiskCopy; onChange: (patch: Partial<RiskControl>) => void }) {
  const refs = evidenceOf(c)
  return <>
    <RiskField label={t.barrierType}><select value={c.barrierType ?? ''} onChange={e => onChange({ barrierType: e.target.value || null })}><option value="">{t.unknown}</option>{riskBarrierTypes.map(b => <option key={b} value={b}>{word(t, 'bt_', b)}</option>)}</select></RiskField>
    <RiskField label={t.effectiveness} hint={t.effectivenessHint}><select value={c.effectiveness === 'UNKNOWN' ? '' : c.effectiveness ?? ''} onChange={e => onChange({ effectiveness: e.target.value || null })}>
      <option value="">{t.ef_UNKNOWN}</option><option value="PASS">{t.ef_PASS}</option><option value="FAIL">{t.ef_FAIL}</option></select></RiskField>
    <fieldset className="risk-evidence-pick" data-size="full"><legend>{t.evidenceRefs}</legend>
      {evidence.length === 0 ? <p className="risk-note">{t.noEvidenceLinks}</p> : <ReferenceNames vessel={vessel} kind="Risk" records={facts(evidence)}>{evidence.map(e => <label key={e.id} className="risk-check">
        <input type="checkbox" checked={refs.includes(e.id)} disabled={!refs.includes(e.id) && refs.length >= 20} onChange={x => onChange({ evidenceRefs: x.target.checked ? [...refs, e.id] : refs.filter(v => v !== e.id) })}/>
        <ReferenceText field={riskLinkField.Evidence.field} value={e.token}/></label>)}</ReferenceNames>}
      {effectivenessOf(c) === 'PASS' && refs.length === 0 && <p className="risk-note" role="status">{t.passNeedsEvidence}</p>}
    </fieldset>
  </>
}

// Live residual preview of the hazard being edited.
export function ResidualPreview({ hazard, method, t }: { hazard: Hazard; method: RiskMethod | undefined; t: RiskCopy }) {
  const rated = previewRating(method, hazard.residual), basis = residualBasis(rated, hazard.controls)
  return <p className="risk-note" data-testid="risk-residual-preview">{t.residualPreview}: <RiskRatingResult result={rated} t={t}/> <ResidualBasis basis={basis} review={basis !== 'CONTROLS_EVIDENCED'} t={t}/></p>
}
