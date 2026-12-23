import type { Locale } from '../i18n'
import { formatInstant } from '../lib/datetime'
import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { fill } from './AnalyticsShell'
import { planningCopy } from './crew-planning-shared'
import { EnterpriseField } from './EnterprisePatterns'
import { openField, type useFormRules } from './form-rules'
import { tugLabel } from './tug-labels'
import { towageWork, weatherArea, weatherMetrics, type Answer, type RuleAnswer, type RuleItem, type RuleKind, type RuleRef } from './company-rule-api'
import { seedText } from '../lib/seed-text'

// What every step shows that works with a company rule: the version in use, or which rule is missing and where it is entered.
const own = localizedCopy('CompanyRules_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy'), voyage = localizedCopy('VoyageRecords_tsx_copy'),
  review = localizedCopy('ManagementReview_tsx_copy'), roles = localizedCopy('UserAdmin_tsx_copy'),
  technical = localizedCopy('TechnicalRecords_tsx_copy'), pack = localizedCopy('AuditPack_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy'),
  cargo = localizedCopy('CargoRecords_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), measured = localizedCopy('RuleMeasures_tsx_copy'), analytics = localizedCopy('Analytics_tsx_copy'),
  tugWeather = localizedCopy('TugWeather_tsx_copy'), tugRecord = localizedCopy('TugRecord_tsx_copy'), towage = localizedCopy('Towage_tsx_copy')
// "Harbour towage · Wind · upper limit (kn)": the name of one limit is built from words that the weather screen uses as well.
function weatherAreaWords(language: Locale) {
  const w = tugWeather[language], c = own[language]
  const words: Record<typeof weatherMetrics[number], string> = { WIND_MAX: `${tugRecord[language].wind} · ${c.limitMax} (kn)`, GUST_MAX: `${w.gust} · ${c.limitMax} (kn)`, WAVE_MAX: `${w.wave} · ${c.limitMax} (m)`,
    VISIBILITY_MIN: `${towage[language].visibility} · ${c.limitMin} (NM)`, CURRENT_MAX: `${w.waterCurrent} · ${c.limitMax} (kn)` }
  return Object.fromEntries(towageWork.flatMap(work => weatherMetrics.map(m => ['ar_' + weatherArea(work, m), `${tugLabel(work, language)} · ${words[m]}`])))
}
export const rulesHref = '/app/tenant-configuration/rules'
export const ruleCopyOf = (language: Locale) => {
  const c = own[language], r = risk[language], d = departure[language], v = voyage[language], m = review[language], p = planningCopy(language), k = cargo[language], s = safety[language], q = measured[language]
  // Words that other screens already have keep one translation.
  return { ...c, r, m, p, roles: roles[language], explanation: m.explanation, an_YES: r.yes, an_NO: r.no, an_UNKNOWN: r.unknown, an_NOT_APPLICABLE: p.g_NOT_APPLICABLE, ar_crew: d.cat_crew, ar_technical: d.cat_technical, ar_statutory: d.cat_statutory,
    ar_safety: d.cat_safety, ar_emergency: d.cat_emergency, ar_duty: v.comp_duty, ar_port: v.comp_port, ar_pilotage: v.comp_pilotage, ar_cargo: v.comp_cargo, ar_weather: v.comp_weather, st_DRAFT: r.st_DRAFT, st_APPROVED: r.st_APPROVED,
    st_SUPERSEDED: r.st_SUPERSEDED, st_WITHDRAWN: p.st_WITHDRAWN,
    kind_REQUIRED_CERTIFICATES: dashboard[language].sec_required_certificates, kind_REQUIRED_EVIDENCE: dashboard[language].sec_evidence_set, ar_LOW: s.sev_LOW, ar_MEDIUM: s.sev_MEDIUM, ar_HIGH: s.sev_HIGH, ar_CRITICAL: technical[language].sv_CRITICAL,
    ar_OT_AUTHORISATION: c.ap_CYBER_OT_AUTHORISATION, ar_NO_CONTAINMENT: c.ap_CYBER_NO_CONTAINMENT, ar_CONTROL: pack[language].kind_Control, ar_ALL_VESSELS: analytics[language].allVessels, vessels: analytics[language].vessel,
    ar_CLASSIFICATION: k.d_CLASSIFICATION, ar_SEGREGATION: k.k_SEGREGATION, ar_MARKING: k.k_MARKING, ar_COMPATIBILITY: k.d_COMPATIBILITY, ar_EVIDENCE_COMPLETENESS: k.k_EVIDENCE_COMPLETENESS, ar_CREW_COMPETENCE: k.k_CREW_COMPETENCE, ar_BULK_CONDITION: k.k_BULK_CONDITION,
    ar_GRAIN_PLAN: k.k_GRAIN_PLAN, ar_PACKAGED: k.val_PACKAGED, ar_SOLID_BULK: k.val_SOLID_BULK, ar_LIQUID_BULK: k.val_LIQUID_BULK, ar_GAS_BULK: k.val_GAS_BULK, ar_OTHER: p.v_Other, ar_OBSERVATION: s.cat_OBSERVATION, ar_NEAR_MISS: s.cat_NEAR_MISS, definition: analytics[language].definition, papers: k, ...q, ...weatherAreaWords(language) }
}
export type RuleCopy = ReturnType<typeof ruleCopyOf>
export const ruleWord = (c: RuleCopy, name: string) => { const text = (c as Readonly<Record<string, unknown>>)[name]; return typeof text === 'string' ? text : name.replace(/^[a-z]+_/, '') }
// UAT5 times: the reader's local time with the zone written out (U-04), never a raw UTC string.
const at = (iso: string) => formatInstant(iso)

// "Defined by the company" and never an expert approval. Without an approved rule the step names it and leads to the place where it is entered.
export function RuleLine({ rule, kind, language, go }: { rule: RuleRef | null; kind: RuleKind; language: Locale; go: (href: string) => void }) {
  const c = ruleCopyOf(language)
  if (!rule) return <div className="technical-banner risk-banner" role="status" data-rule-missing={kind}><p>{fill(c.missingRule, { name: ruleWord(c, 'kind_' + kind) })}</p><Button type="button" variant="outline" size="sm" onClick={() => go(rulesHref)}>{c.openRules}</Button></div>
  return <p className="technical-note risk-note" data-rule={rule.kind} data-rule-revision={rule.revision}>{fill(c.definedBy, { title: seedText(rule.title, language), n: rule.revision, date: at(rule.approvedAt) })}{rule.state !== 'APPROVED' && <> · <Badge tone="warning">{ruleWord(c, 'st_' + rule.state)}</Badge></>}</p>
}

export type AnswerDraft = Record<string, { answer: Answer | ''; note: string }>
const explained = (answer: string) => ['NO', 'NOT_APPLICABLE', 'AFFECTED'].includes(answer)
export const draftOf = (answers: readonly RuleAnswer[] = []): AnswerDraft => Object.fromEntries(answers.map(a => [a.key, { answer: a.answer, note: a.note ?? '' }]))
// Every item needs an answer of a person; a "no", an effect and "not applicable" need an explanation.
export const answered = (items: readonly RuleItem[], draft: AnswerDraft) => items.every(i => { const a = draft[i.key]; return !!a?.answer && (!explained(a.answer) || a.note.trim() !== '') })
export const answerBody = (items: readonly RuleItem[], draft: AnswerDraft): RuleAnswer[] => items.map(i => ({ key: i.key, answer: draft[i.key].answer as Answer, note: draft[i.key].note.trim() || null }))

/** The answers that are still open, for the error summary of a form. */
export const openAnswers = (id: string, items: readonly RuleItem[], draft: AnswerDraft, language: Locale) => items.flatMap(i => { const c = ruleCopyOf(language), a = draft[i.key], name = seedText(i.text, language) ?? i.key
  return !a?.answer ? [openField(`${id}-${i.key}`, `${c.answer}: ${name}`, 'required', language)] : explained(a.answer) && a.note.trim() === '' ? [openField(`${id}-${i.key}-note`, `${c.explanation}: ${name}`, 'required', language)] : [] })
export function RuleAnswers({ id, items, options, draft, onChange, language, disabled, check }: { check?: Pick<ReturnType<typeof useFormRules>, 'field' | 'error'>; id: string; items: readonly RuleItem[]; options: readonly Answer[]; draft: AnswerDraft; onChange: (draft: AnswerDraft) => void; language: Locale; disabled?: boolean }) {
  const c = ruleCopyOf(language), set = (key: string, patch: Partial<AnswerDraft[string]>) => onChange({ ...draft, [key]: { ...(draft[key] ?? { answer: '', note: '' }), ...patch } })
  return <>{items.map(i => { const a = draft[i.key] ?? { answer: '', note: '' }, field = `${id}-${i.key}`
    return <fieldset key={i.key} className="risk-rating" data-item={i.key}><legend>{seedText(i.text, language) ?? i.key}</legend>
      <p><small>{i.area && <>{ruleWord(c, 'ar_' + i.area)} · </>}{i.required ? c.r.required : c.optional}</small></p>
      <EnterpriseField label={c.answer} htmlFor={field}><select id={field} {...check?.field(field)} aria-label={`${c.answer}: ${seedText(i.text, language) ?? i.key}`} disabled={disabled} value={a.answer} onChange={e => set(i.key, { answer: e.target.value as Answer | '' })}><option value="">{c.p.choose}</option>
        {options.filter(o => o !== 'NOT_APPLICABLE' || i.allowNotApplicable === true).map(o => <option key={o} value={o}>{ruleWord(c, 'an_' + o)}</option>)}</select>{check?.error(field)}</EnterpriseField>
      <EnterpriseField label={`${c.explanation}${explained(a.answer) ? ' *' : ''}`} htmlFor={field + '-note'}><textarea id={field + '-note'} {...check?.field(field + '-note')} aria-label={`${c.explanation}: ${seedText(i.text, language) ?? i.key}`} rows={2} maxLength={4000} disabled={disabled} value={a.note} onChange={e => set(i.key, { note: e.target.value })}/>{check?.error(field + '-note')}</EnterpriseField>
    </fieldset> })}</>
}
export function RuleAnswerList({ items, answers, language }: { items: readonly RuleItem[]; answers: readonly RuleAnswer[]; language: Locale }) {
  const c = ruleCopyOf(language)
  return <ul>{answers.map(a => { const i = items.find(x => x.key === a.key); return <li key={a.key} data-answer={a.answer}>{seedText(i?.text, language) ?? a.key}: <strong>{ruleWord(c, 'an_' + a.answer)}</strong>{a.note && <> · <bdi>{a.note}</bdi></>}</li> })}</ul>
}
