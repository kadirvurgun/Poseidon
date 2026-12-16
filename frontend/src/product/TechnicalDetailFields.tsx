import { useId, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { formatMaybeDate } from '../lib/datetime'
import type { Locale } from '../i18n'
import { fill } from './AnalyticsShell'
import { factValue, RecordReferenceSelect, ReferenceNames, ReferenceText } from './RecordReferences'
import type { ReferenceKind } from './record-reference-api'
import { assetStates, calendarUnits, codeName, consequences, detailsCopy, emptyAssetDetails, hours, jobTypes, meterUnits, redundancies, strategies, triggers, type AssetDetails, type JobDetails } from './technical-details'
import { copyOf } from './technical-screens-view'

export type DetailRow = readonly [string, ReactNode]
export const linkFacts = (links: readonly (readonly [field: string, pins: readonly string[] | string | null])[]) =>
  links.flatMap(([field, pins]) => (typeof pins === 'string' ? [pins] : pins ?? []).map(value => ({ [field]: { state: 'Known', value } })))

// A choice from a closed list. An empty choice stays unknown.
export function CodeSelect({ label, prefix, codes, value, language, disabled, onChange }: { label: string; prefix: string; codes: readonly string[]; value: string | null; language: Locale; disabled?: boolean; onChange: (value: string | null) => void }) {
  return <label className="pms-field"><span>{label}</span><select value={value ?? ''} disabled={disabled} onChange={e => onChange(e.target.value || null)}><option value="">{copyOf(language).t.unknown}</option>
    {codes.map(code => <option key={code} value={code}>{codeName(prefix, code, language)}</option>)}</select></label>
}
// Several chosen entries with their names; each one can be taken out again.
export function ChosenList({ values, name, text, language, disabled, onRemove }: { values: readonly string[]; name: (value: string) => ReactNode; text: string; language: Locale; disabled: boolean; onRemove: (value: string) => void }) {
  return values.length === 0 ? null : <ul aria-label={text}>{values.map((value, n) => <li key={value}>{name(value)} <Button type="button" variant="outline" size="sm" disabled={disabled}
    aria-label={fill(detailsCopy[language].remove, { name: `${text} ${n + 1}` })} onClick={() => onRemove(value)}>{copyOf(language).t.remove}</Button></li>)}</ul>
}
export function ReferenceField({ vessel, kind, field, label, value, language, disabled, onChange }: { vessel: string; kind: ReferenceKind; field: string; label: string; value: string | null; language: Locale; disabled: boolean; onChange: (value: string | null) => void }) {
  const id = useId()
  return <div className="pms-field" lang={language}><label htmlFor={id}>{label}</label><RecordReferenceSelect id={id} vessel={vessel} kind={kind} field={field} label={label} value={value} disabled={disabled} onChange={v => onChange(v || null)}/></div>
}
function ReferenceList({ vessel, field, label, values, max, language, disabled, onChange }: { vessel: string; field: string; label: string; values: string[] | null; max: number; language: Locale; disabled: boolean; onChange: (value: string[] | null) => void }) {
  const id = useId(), list = values ?? []
  return <div className="pms-field"><label htmlFor={id}>{label}</label>
    <ChosenList values={list} name={v => <ReferenceText field={field} value={v}/>} text={label} language={language} disabled={disabled} onRemove={v => { const next = list.filter(x => x !== v); onChange(next.length ? next : null) }}/>
    <RecordReferenceSelect id={id} vessel={vessel} kind="Job" field={field} label={label} value={null} disabled={disabled || list.length >= max} onChange={v => { if (v && !list.includes(v)) onChange([...list, v]) }}/></div>
}
const YesNo = ({ label, value, language, disabled, onChange }: { label: string; value: boolean | null; language: Locale; disabled: boolean; onChange: (value: boolean | null) => void }) =>
  <CodeSelect label={label} prefix="yn_" codes={['YES', 'NO']} value={value === null ? null : value ? 'YES' : 'NO'} language={language} disabled={disabled} onChange={v => onChange(v === null ? null : v === 'YES')}/>

export function AssetDetailsFields({ vessel, value, language, disabled, onChange }: { vessel: string; value: AssetDetails | null; language: Locale; disabled: boolean; onChange: (value: AssetDetails) => void }) {
  const x = copyOf(language), d = detailsCopy[language], v = value ?? emptyAssetDetails, set = (patch: Partial<AssetDetails>) => onChange({ ...v, ...patch }), chosen = v.failureConsequences ?? []
  return <ReferenceNames vessel={vessel} kind="Asset" records={linkFacts([['drawing_ref', v.drawingRef], ['manual_ref', v.manualRef]])}>
    <CodeSelect label={x.status} prefix="st_" codes={assetStates} value={v.status} language={language} disabled={disabled} onChange={status => set({ status: status as AssetDetails['status'] })}/>
    <label className="pms-field"><span>{x.s.f_PART_NUMBER}</span><input maxLength={120} value={v.partNumber ?? ''} disabled={disabled} onChange={e => set({ partNumber: e.target.value || null })}/></label>
    <fieldset className="pms-field" disabled={disabled}><legend>{x.s.f_CONSEQUENCE}</legend>{consequences.map(code => <label key={code}><input type="checkbox" checked={chosen.includes(code)} onChange={e => {
      const next = consequences.filter(c => c === code ? e.target.checked : chosen.includes(c)); set({ failureConsequences: next.length ? next : null }) }}/> {codeName('fc_', code, language)}</label>)}</fieldset>
    <CodeSelect label={x.s.f_REDUNDANCY} prefix="rd_" codes={redundancies} value={v.redundancy} language={language} disabled={disabled} onChange={redundancy => set({ redundancy: redundancy as AssetDetails['redundancy'] })}/>
    <CodeSelect label={x.s.f_STRATEGY} prefix="ms_" codes={strategies} value={v.maintenanceStrategy} language={language} disabled={disabled} onChange={s => set({ maintenanceStrategy: s as AssetDetails['maintenanceStrategy'] })}/>
    <label className="pms-field"><span>{d.warrantyExpiry}</span><input type="date" value={v.warrantyExpiry ?? ''} disabled={disabled} onChange={e => set({ warrantyExpiry: e.target.value || null })}/></label>
    <label className="pms-field"><span>{d.spareGroup}</span><input maxLength={120} value={v.sparePartGroup ?? ''} disabled={disabled} onChange={e => set({ sparePartGroup: e.target.value || null })}/></label>
    <ReferenceField vessel={vessel} kind="Asset" field="drawing_ref" label={d.drawing} value={v.drawingRef} language={language} disabled={disabled} onChange={drawingRef => set({ drawingRef })}/>
    <ReferenceField vessel={vessel} kind="Asset" field="manual_ref" label={d.manual} value={v.manualRef} language={language} disabled={disabled} onChange={manualRef => set({ manualRef })}/>
  </ReferenceNames>
}
// The same facts for reading. The caller wraps them in ReferenceNames, so one list loads its names once.
export function assetDetailRows(v: AssetDetails | null | undefined, language: Locale): DetailRow[] {
  const x = copyOf(language), d = detailsCopy[language]
  return [[x.status, codeName('st_', v?.status ?? null, language)], [x.s.f_PART_NUMBER, v?.partNumber], [x.s.f_CONSEQUENCE, v?.failureConsequences?.map(c => codeName('fc_', c, language)).join(', ')],
    [x.s.f_REDUNDANCY, codeName('rd_', v?.redundancy ?? null, language)], [x.s.f_STRATEGY, codeName('ms_', v?.maintenanceStrategy ?? null, language)], [d.warrantyExpiry, v?.warrantyExpiry && formatMaybeDate(v.warrantyExpiry, { locale: language })], [d.spareGroup, v?.sparePartGroup],
    [d.drawing, v?.drawingRef && factValue('drawing_ref', v.drawingRef)], [d.manual, v?.manualRef && factValue('manual_ref', v.manualRef)]]
}
export const assetLinks = (details: readonly (AssetDetails | null | undefined)[]) => details.flatMap(v => linkFacts([['drawing_ref', v?.drawingRef ?? null], ['manual_ref', v?.manualRef ?? null]]))

export const assetLinkLabel = (language: Locale) => (field: string) => ({ drawing_ref: detailsCopy[language].drawing, manual_ref: detailsCopy[language].manual } as Record<string, string | undefined>)[field]
export const jobLinkLabel = (language: Locale) => (field: string) => { const d = detailsCopy[language]; return ({ checklist_ref: d.checklist, equipment_scope: d.equipmentScope, required_rank: d.ranks, required_competence: d.competences, required_spares: d.spares } as Record<string, string | undefined>)[field] }
export const jobLinks = (v: JobDetails) => linkFacts([['checklist_ref', v.checklistRef], ['equipment_scope', v.equipmentScope], ['required_rank', v.requiredRanks], ['required_competence', v.requiredCompetences], ['required_spares', v.requiredSpares]])
export type JobDraft = { details: JobDetails; hours: string; tools: string }
export function JobDetailsFields({ vessel, value, language, disabled, onChange }: { vessel: string; value: JobDraft; language: Locale; disabled: boolean; onChange: (value: JobDraft) => void }) {
  const x = copyOf(language), d = detailsCopy[language], v = value.details, set = (patch: Partial<JobDetails>) => onChange({ ...value, details: { ...v, ...patch } })
  const common = { vessel, language, disabled }, calendar = v.triggerType === 'CALENDAR' || v.triggerType === 'HYBRID', meter = v.triggerType === 'METER' || v.triggerType === 'HYBRID'
  return <ReferenceNames vessel={vessel} kind="Job" records={jobLinks(v)}>
    <CodeSelect label={d.jobType} prefix="jt_" codes={jobTypes} value={v.jobType} language={language} disabled={disabled} onChange={t => set({ jobType: t as JobDetails['jobType'] })}/>
    <CodeSelect label={x.s.f_STRATEGY} prefix="ms_" codes={strategies} value={v.maintenanceStrategy} language={language} disabled={disabled} onChange={s => set({ maintenanceStrategy: s as JobDetails['maintenanceStrategy'] })}/>
    <CodeSelect label={x.trigger} prefix="tr_" codes={triggers} value={v.triggerType} language={language} disabled={disabled} onChange={t => {
      // An interval that does not belong to the trigger is not kept in the background.
      const byCalendar = t === 'CALENDAR' || t === 'HYBRID', byMeter = t === 'METER' || t === 'HYBRID'
      set({ triggerType: t as JobDetails['triggerType'], ...(byCalendar ? {} : { calendarInterval: null, calendarUnit: null }), ...(byMeter ? {} : { meterInterval: null, meterUnit: null }) }) }}/>
    {calendar && <><label className="pms-field"><span>{d.calendarInterval}</span><input type="number" min={1} max={1200} step={1} value={v.calendarInterval ?? ''} disabled={disabled} onChange={e => set({ calendarInterval: e.target.value ? Math.trunc(Number(e.target.value)) : null })}/></label>
      <CodeSelect label={d.calendarUnit} prefix="un_" codes={calendarUnits} value={v.calendarUnit} language={language} disabled={disabled} onChange={u => set({ calendarUnit: u as JobDetails['calendarUnit'] })}/></>}
    {meter && <><label className="pms-field"><span>{d.meterInterval}</span><input inputMode="decimal" maxLength={18} value={v.meterInterval ?? ''} disabled={disabled} onChange={e => set({ meterInterval: e.target.value.trim() || null })}/></label>
      <CodeSelect label={d.meterUnit} prefix="un_" codes={meterUnits} value={v.meterUnit} language={language} disabled={disabled} onChange={u => set({ meterUnit: u as JobDetails['meterUnit'] })}/></>}
    <label className="pms-field"><span>{d.hours}</span><input inputMode="decimal" maxLength={10} value={value.hours} disabled={disabled} onChange={e => onChange({ ...value, hours: e.target.value })}/></label>
    <YesNo label={d.permitRequired} value={v.permitRequired} language={language} disabled={disabled} onChange={permitRequired => set({ permitRequired })}/>
    <YesNo label={d.riskRequired} value={v.riskAssessmentRequired} language={language} disabled={disabled} onChange={riskAssessmentRequired => set({ riskAssessmentRequired })}/>
    <YesNo label={d.criticalJob} value={v.criticalJob} language={language} disabled={disabled} onChange={criticalJob => set({ criticalJob })}/>
    <ReferenceList {...common} field="equipment_scope" label={d.equipmentScope} max={100} values={v.equipmentScope} onChange={equipmentScope => set({ equipmentScope })}/>
    <ReferenceList {...common} field="required_rank" label={d.ranks} max={20} values={v.requiredRanks} onChange={requiredRanks => set({ requiredRanks })}/>
    <ReferenceList {...common} field="required_competence" label={d.competences} max={20} values={v.requiredCompetences} onChange={requiredCompetences => set({ requiredCompetences })}/>
    <ReferenceList {...common} field="required_spares" label={d.spares} max={100} values={v.requiredSpares} onChange={requiredSpares => set({ requiredSpares })}/>
    <ReferenceField vessel={vessel} kind="Job" field="checklist_ref" label={d.checklist} value={v.checklistRef} language={language} disabled={disabled} onChange={checklistRef => set({ checklistRef })}/>
    <label className="pms-field"><span>{d.tools}</span><textarea rows={3} value={value.tools} disabled={disabled} onChange={e => onChange({ ...value, tools: e.target.value })}/></label>
    <label className="pms-field"><span>{d.instructions}</span><textarea rows={4} maxLength={4000} value={v.instructions ?? ''} disabled={disabled} onChange={e => set({ instructions: e.target.value || null })}/></label>
  </ReferenceNames>
}
// What the server still misses, with the words of the form.
export function missingAnswer(code: string, language: Locale) {
  const x = copyOf(language), d = detailsCopy[language], names: Readonly<Record<string, string>> = { job_type: d.jobType, maintenance_strategy: x.s.f_STRATEGY, trigger_type: x.trigger, calendar_interval: d.calendarInterval, meter_interval: d.meterInterval,
    estimated_duration: d.hours, permit_required: d.permitRequired, risk_assessment_required: d.riskRequired, critical_job: d.criticalJob }
  return Object.hasOwn(names, code) ? names[code] : code
}
export function jobDetailRows(v: JobDetails, language: Locale): DetailRow[] {
  const x = copyOf(language), d = detailsCopy[language], answer = (b: boolean | null) => codeName('yn_', b === null ? null : b ? 'YES' : 'NO', language)
  const links = (field: string, pins: string[] | null) => pins && <ul>{pins.map(p => <li key={p}><ReferenceText field={field} value={p}/></li>)}</ul>
  return [[d.jobType, codeName('jt_', v.jobType, language)], [x.s.f_STRATEGY, codeName('ms_', v.maintenanceStrategy, language)], [x.trigger, codeName('tr_', v.triggerType, language)],
    [x.s.interval, [v.calendarInterval && `${v.calendarInterval} ${codeName('un_', v.calendarUnit, language) ?? ''}`, v.meterInterval && `${v.meterInterval} ${codeName('un_', v.meterUnit, language) ?? ''}`].filter(Boolean).join(' · ')],
    [d.hours, hours(v.estimatedMinutes)], [d.permitRequired, answer(v.permitRequired)], [d.riskRequired, answer(v.riskAssessmentRequired)], [d.criticalJob, answer(v.criticalJob)], [d.equipmentScope, links('equipment_scope', v.equipmentScope)],
    [d.ranks, links('required_rank', v.requiredRanks)], [d.competences, links('required_competence', v.requiredCompetences)], [d.spares, links('required_spares', v.requiredSpares)],
    [d.checklist, v.checklistRef && <ReferenceText field="checklist_ref" value={v.checklistRef}/>], [d.tools, v.requiredTools?.join(', ')], [d.instructions, v.instructions]]
}
