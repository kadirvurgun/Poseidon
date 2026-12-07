import { useState } from 'react'
import { Button } from '../components/ui/button'
import type { FieldDefinition } from './config-reports-api'
import { fieldError, fill, word, type ConfigCopy } from './ConfigShell'
import { attributePrefix, conditionOperators, isAttribute, referableFields, type ConditionClause, type ConditionOperator, type FieldCondition, type RecordAttribute } from './dynamic-field-conditions'

// UAT3-DYNFIELD-CONDITIONS-20261207 (PO UAT-DYN-02 / AUD-04): a closed condition builder for one added field: pick another field of the same form,
// a comparison and value(s), combined with "all"/"any". No expression text (54.04: no formula or executable code). The server validates again
// (unknown/self/cyclic reference, type, list values) and the condition is published with the field-set revision (four-eyes).
type Rule = 'visibleWhen' | 'requiredWhen'
export type ListOption = { code: string; label: string }

// UAT4-FIELDS-ATTR-20261207: besides other added fields, a clause may test a built-in attribute of the host record ("record.<key>", e.g. the change type),
// from the per-host registry the server sends. Its label is product copy (attr_<recordType>_<key>).
export function DynamicFieldConditionEditor({ t, index, fields, recordType, attributes = [], optionsOf, errors, onChange }: {
  t: ConfigCopy; index: number; fields: FieldDefinition[]; recordType?: string; attributes?: readonly RecordAttribute[]; optionsOf: (listCode: string | null) => ListOption[]
  errors: Record<string, string[]>; onChange: (patch: Partial<FieldDefinition>) => void
}) {
  const field = fields[index]
  const fieldCandidates = referableFields(fields, field.key)
  const attributeLabel = (key: string) => word(t, 'attr_', `${recordType ?? ''}_${key}`)
  const candidates = [...fieldCandidates.map(f => ({ key: f.key, label: f.label || f.key, type: f.type as string, listCode: f.listCode })),
    ...attributes.map(a => ({ key: attributePrefix + a.key, label: attributeLabel(a.key), type: a.type, listCode: a.listCode }))]
  const targetOf = (key: string) => candidates.find(c => c.key === key) ?? (isAttribute(key) ? undefined : fields.find(f => f.key === key))
  const err = (path: string) => fieldError(t, errors, `fields[${index}].${path}`)
  const start = (): FieldCondition => ({ match: 'ALL', clauses: [{ field: candidates[0]?.key ?? '', operator: 'FILLED', values: null }] })
  const rule = (name: Rule, label: string, blocked: string | null) => {
    const condition = field[name], id = `cond-${index}-${name}`
    const set = (next: FieldCondition | null) => onChange({ [name]: next } as Partial<FieldDefinition>)
    const setClause = (j: number, patch: Partial<ConditionClause>) => condition && set({ ...condition, clauses: condition.clauses.map((c, k) => k === j ? { ...c, ...patch } : c) })
    return <fieldset className="config-condition" data-rule={name}>
      <legend><label><input type="checkbox" checked={!!condition} disabled={!condition && (!!blocked || !candidates.length)} onChange={e => set(e.target.checked ? start() : null)}/> {label}</label></legend>
      {!condition && blocked && <p className="config-hint">{blocked}</p>}
      {err(name) && <p className="config-error">{err(name)}</p>}
      {condition && <>
        <label htmlFor={`${id}-match`} className="sr-only">{label}</label>
        <select id={`${id}-match`} aria-label={`${label}: ${t.conditions}`} value={condition.match} onChange={e => set({ ...condition, match: e.target.value as FieldCondition['match'] })}>
          <option value="ALL">{t.matchAll}</option><option value="ANY">{t.matchAny}</option></select>
        {err(`${name}.match`) && <span className="config-error">{err(`${name}.match`)}</span>}
        {err(`${name}.clauses`) && <p className="config-error">{err(`${name}.clauses`)}</p>}
        <ul className="config-clauses">{condition.clauses.map((clause, j) => {
          const target = targetOf(clause.field), at = `${name}.clauses[${j}]`
          return <li key={j} data-clause={j}>
            <select aria-label={`${t.conditionField} ${j + 1}`} value={clause.field} aria-invalid={!!err(`${at}.field`) || undefined}
              onChange={e => setClause(j, { field: e.target.value, values: clause.operator === 'FILLED' || clause.operator === 'EMPTY' ? null : [] })}>
              {!candidates.some(c => c.key === clause.field) && <option value={clause.field}>{target?.label || clause.field || t.choose}</option>}
              {fieldCandidates.length > 0 && <optgroup label={t.conditionGroupFields}>{fieldCandidates.map(c => <option key={c.key} value={c.key}>{c.label || c.key}</option>)}</optgroup>}
              {attributes.length > 0 && <optgroup label={t.conditionGroupRecord}>{attributes.map(a => <option key={a.key} value={attributePrefix + a.key}>{attributeLabel(a.key)}</option>)}</optgroup>}</select>
            <select aria-label={`${t.conditionOperator} ${j + 1}`} value={clause.operator} aria-invalid={!!err(`${at}.operator`) || undefined}
              onChange={e => { const operator = e.target.value as ConditionOperator
                setClause(j, { operator, values: operator === 'FILLED' || operator === 'EMPTY' ? null : operator === 'IN' ? clause.values ?? [] : (clause.values ?? []).slice(0, 1) }) }}>
              {conditionOperators.map(op => <option key={op} value={op}>{word(t, 'op_', op)}</option>)}</select>
            {clause.operator !== 'FILLED' && clause.operator !== 'EMPTY' && <ValueInput t={t} label={`${t.conditionValue} ${j + 1}`} type={target?.type ?? 'TEXT'}
              options={target?.type === 'LOOKUP' ? optionsOf(target.listCode) : []} many={clause.operator === 'IN'} values={clause.values ?? []}
              invalid={!!err(`${at}.values`)} onChange={values => setClause(j, { values })}/>}
            <Button type="button" variant="outline" size="sm" onClick={() => set(condition.clauses.length > 1 ? { ...condition, clauses: condition.clauses.filter((_, k) => k !== j) } : null)}>{t.removeClause}</Button>
            {[`${at}.field`, `${at}.operator`, `${at}.values`].map(p => err(p) && <span key={p} className="config-error">{err(p)}</span>)}
          </li> })}</ul>
        {condition.clauses.length < 10 && candidates.length > 0 && <Button type="button" variant="outline" size="sm"
          onClick={() => set({ ...condition, clauses: [...condition.clauses, { field: candidates[0].key, operator: 'FILLED', values: null }] })}>{t.addClause}</Button>}
      </>}
    </fieldset>
  }
  return <div className="config-conditions" role="group" aria-label={fill(t.conditionsEdit, { field: field.label || field.key })} data-testid={`conditions-${index}`}>
    {!candidates.length && <p className="config-hint">{t.conditionNoFields}</p>}
    {attributes.length > 0 && <p className="config-hint">{t.conditionRecordHint}</p>}
    {rule('visibleWhen', t.visibleWhen, null)}
    {rule('requiredWhen', t.requiredWhen, field.required ? t.requiredWhenConflict : null)}
    <p className="config-hint">{t.conditionUnknownHint}</p>
  </div>
}

function ValueInput({ t, label, type, options, many, values, invalid, onChange }: { t: ConfigCopy; label: string; type: string; options: ListOption[]; many: boolean
  values: string[]; invalid: boolean; onChange: (values: string[]) => void }) {
  if (type === 'LOOKUP' && many) return <fieldset aria-label={label} aria-invalid={invalid || undefined}>{options.map(o => <label key={o.code}>
    <input type="checkbox" checked={values.includes(o.code)} onChange={e => onChange(e.target.checked ? [...values, o.code] : values.filter(v => v !== o.code))}/>{o.label}</label>)}</fieldset>
  if (type === 'LOOKUP' || type === 'BOOLEAN') {
    const choices = type === 'BOOLEAN' ? [{ code: 'true', label: t.yes }, { code: 'false', label: t.no }] : options
    return <select aria-label={label} value={values[0] ?? ''} aria-invalid={invalid || undefined} onChange={e => onChange(e.target.value ? [e.target.value] : [])}>
      <option value="">{t.choose}</option>{choices.map(o => <option key={o.code} value={o.code}>{o.label}</option>)}</select>
  }
  if (many) return <ManyValues t={t} label={label} values={values} invalid={invalid} onChange={onChange}/>
  return <input aria-label={label} type={type === 'DATE' ? 'date' : 'text'} inputMode={type === 'NUMBER' ? 'decimal' : undefined} value={values[0] ?? ''} maxLength={1000}
    aria-invalid={invalid || undefined} onChange={e => onChange(e.target.value === '' ? [] : [e.target.value])}/>
}

// Comma-separated values for "is one of" on a non-list field; the typed text stays as typed while the parsed values go up.
function ManyValues({ t, label, values, invalid, onChange }: { t: ConfigCopy; label: string; values: string[]; invalid: boolean; onChange: (values: string[]) => void }) {
  const [text, setText] = useState(() => values.join(', '))
  return <><input aria-label={label} value={text} aria-invalid={invalid || undefined} maxLength={2000}
    onChange={e => { setText(e.target.value); onChange(e.target.value.split(',').map(v => v.trim()).filter(v => v !== '')) }}/>
    <span className="config-hint">{t.conditionValuesHint}</span></>
}
