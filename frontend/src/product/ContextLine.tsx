import { type ReactNode } from 'react'
import { RefreshButton } from './EnterprisePatterns'
import { patternText } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { analyticsCopy, fill } from './AnalyticsShell'
import { ruleCopyOf, RuleLine, rulesHref, ruleWord } from './CompanyRuleParts'
import type { RuleKind, RuleRef } from './company-rule-api'
import { operationCopy } from './OperationGrid'
import { VesselPicker } from './VesselPicker'
import './operation-grid.css'
import './context-line.css'

// PO 15.12.2026 ("what needs one line takes seven"): above a list stand the title row and this one line. The full wording is one press away
// and stays in the page for assistive technology and for print.
// UAT-QA-031 (30.12.2026): what a page does not decide or prove is a standing explanation, not a warning. It is no longer in the visible
// line: callers put it in the details, which open as the "About" note of the page. The line keeps facts and real states only.
export function ContextLine({ children, details, language }: { children: ReactNode; details?: ReactNode; language: Locale }) {
  return <div className="context-line" data-slot="context-line"><div className="context-line__facts">{children}</div>
    {details && <details className="context-line__details"><summary>{patternText('aboutNote', undefined, language)}</summary><div>{details}</div></details>}</div>
}
export const shortNotice = (kind: 'readOnly' | 'declared', language: Locale) => patternText('context.' + kind, undefined, language)
// The first sentence of a notice and what follows it (UAT-QA-031); shared with the grids, so they live with the patterns.
export { firstSentence, afterFirstSentence } from '../components/patterns/sentence'

/** The vessel of a page as a filter of its list: every vessel, or one. */
// QA-008: the same searchable vessel picker as every list (VesselPicker.tsx).
export function VesselFilter({ id, language, vessels, value, onChange }: { id: string; language: Locale; vessels: readonly { id: string; code: string; name: string; kind?: string }[]; value: string | null; onChange: (vessel: string | null) => void }) {
  return <VesselPicker id={id} language={language} vessels={vessels} value={value} onChange={onChange}/>
}

/** The company rules a page needs. Those that are not approved are named in one line with the way to enter them; nothing else replaces them. */
export function MissingRules({ rules, language, go }: { rules: readonly (readonly [RuleKind, RuleRef | null])[]; language: Locale; go: (href: string) => void }) {
  const c = ruleCopyOf(language), missing = rules.filter(([, rule]) => !rule).map(([kind]) => kind)
  if (!missing.length) return null
  return <div className="context-line context-line--warning" role="status">{missing.map(kind => <span key={kind} data-rule-missing={kind} hidden/>)}
    <span>{fill(c.missingRule, { name: missing.map(kind => ruleWord(c, 'kind_' + kind)).join(', ') })}</span><Button type="button" variant="outline" size="sm" onClick={() => go(rulesHref)}>{c.openRules}</Button></div>
}
export const DefinedRules = ({ rules, language, go }: { rules: readonly (readonly [RuleKind, RuleRef | null])[]; language: Locale; go: (href: string) => void }) =>
  <>{rules.map(([kind, rule]) => rule && <RuleLine key={kind} rule={rule} kind={kind} language={language} go={go}/>)}</>
/** What a page gives to the panel that owns its list: the shared part of the context line and the vessel filter. */
export type PageContext = { line: ReactNode; full: ReactNode; filter?: ReactNode }

/** Title row of a page that is the list of one vessel: back to every vessel, the page's own actions, Refresh last. */
export function PageActions({ language, onAll, onRefresh, disabled, children }: { language: Locale; onAll?: () => void; onRefresh?: () => void; disabled?: boolean; children?: ReactNode }) {
  return <>{onAll && <Button type="button" variant="link" onClick={onAll}>{operationCopy(language).backToAll}</Button>}{children}
    {onRefresh && <RefreshButton disabled={disabled} onClick={onRefresh} label={analyticsCopy[language].refresh}/>}</>
}
