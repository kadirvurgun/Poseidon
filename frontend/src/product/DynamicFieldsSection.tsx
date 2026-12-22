import { useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { patternText } from '../components/patterns'
import type { Locale } from '../i18n'
import { ApiError } from './api'
import { configApi, type DynamicField, type DynamicValues } from './config-reports-api'
import { configCopy, failureText, fieldError, fill, word, type ConfigCopy } from './ConfigShell'
import { attributePrefix, evaluateFields, isAttribute, missingValues, type FieldState } from './dynamic-field-conditions'
import { useLeaveGuard } from './use-leave-guard'
import { localizedText } from './bilingual-display'

// UXF-08: the label, help and list values in the screen language (the English wording when recorded and the screen is not Turkish).
const localizedField = (language: Locale, f: DynamicField): DynamicField => ({ ...f, label: localizedText(language, f.label, f.labelEn),
  help: f.help === null ? null : localizedText(language, f.help, f.helpEn),
  options: f.options.map(o => o.label === null ? o : { ...o, label: localizedText(language, o.label, o.labelEn) }) })

// v6 dynamic-fields on a host form. The tenant's published added fields of one record type, stored with the record and editable while the
// host's draft is open. A required field without a value stops the host's submission (the server adds "extra_field:<key>" to its missing
// list); a draft is saved without it. Extension: render this section with another record type once the server registers its host.
// UAT4-FIELDS-ATTR-20261207: `attributes` are the host form's live values of its registered attributes (e.g. the change type); without them the
// server's values (the stored record) are used. Types come from the server.
// DESIGN-07: typed values not yet saved are unsaved edits of the page. The host hears of them (`onDirty`), so that its steps on the saved
// version wait; leaving the page asks first.
export function DynamicFieldsSection({ recordType, recordId, vessel, csrf, language, offline, onSaved, onDirty, attributes }: {
  recordType: string; recordId: string; vessel: string; csrf: string | null; language: Locale; offline: boolean; onSaved?: () => void
  onDirty?: (dirty: boolean) => void
  attributes?: Readonly<Record<string, string | null>>
}) {
  const t = configCopy[language]
  const [data, setData] = useState<DynamicValues | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [draft, setDraft] = useState<Record<string, string | null>>({}), [errors, setErrors] = useState<Record<string, string[]>>({})
  const [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const dirty = !!data && !failed && Object.keys({ ...data.values, ...draft }).some(key => (draft[key] ?? null) !== (data.values[key] ?? null))
  const leaving = useLeaveGuard(dirty)
  useEffect(() => { onDirty?.(dirty) }, [dirty, onDirty])
  useEffect(() => () => onDirty?.(false), [onDirty])
  useEffect(() => {
    const controller = new AbortController()
    configApi.values(recordType, recordId, vessel, controller.signal)
      .then(value => { if (!controller.signal.aborted) { setData(value); setDraft(value.values); setFailed(null) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [recordType, recordId, vessel, attempt])
  if (failed) return failed.status === 403 ? null : <section className="config-dynamic" aria-label={t.extraFields}><p role="alert">{failureText(t, failed)}</p>
    <Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{t.retry}</Button></section>
  if (!data) return <p role="status">{t.loading}</p>
  // No published field set: the form has no added fields and nothing is required.
  if (!data.fields.length) return null
  const save = async () => {
    if (!csrf) return
    setBusy(true); setErrors({}); setMessage(null)
    try {
      const saved = await configApi.saveValues(recordType, recordId, vessel, { expectedVersion: data.version, values: draft }, csrf, crypto.randomUUID())
      setData(saved); setDraft(saved.values); setMessage(t.valuesSaved); onSaved?.()
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const editable = data.editable && !offline && !!csrf
  // UAT3-DYNFIELD-CONDITIONS-20261207: show/hide and the required mark follow the conditions live, with the server's evaluation table. A hidden
  // field that still holds a value is not dropped: it stays listed, read-only, with a note (the server keeps the value and no longer counts it).
  const live = Object.fromEntries(Object.entries(data.attributes).map(([key, a]) => [key, { type: a.type, value: attributes && Object.hasOwn(attributes, key) ? attributes[key] ?? null : a.value }]))
  const states = evaluateFields(data.fields, draft, live), missing = missingValues(data.fields, draft, live)
  const labelOf = (key: string) => isAttribute(key) ? word(t, 'attr_', `${recordType}_${key.slice(attributePrefix.length)}`) : (f => f ? localizedText(language, f.label, f.labelEn) : key)(data.fields.find(f => f.key === key))
  return <section className="config-dynamic" aria-labelledby="dynamic-fields-title" data-testid="dynamic-fields">
    <h3 id="dynamic-fields-title">{t.extraFields}</h3>
    <p className="config-hint">{editable ? t.extraFieldsHint : t.extraFieldsClosed}</p>
    {message && <p role={Object.keys(errors).length || message !== t.valuesSaved ? 'alert' : 'status'}>{message}</p>}
    <div className="config-form">{data.fields.filter(f => states[f.key]?.visible || states[f.key]?.hiddenValue).map(f => <FieldInput key={f.key} field={localizedField(language, f)} t={t} value={draft[f.key] ?? null}
      state={states[f.key]} disabled={!editable || busy || !f.active || !states[f.key].visible} error={fieldError(t, errors, `values.${f.key}`)} missing={missing.includes('extra_field:' + f.key)}
      dependsOn={[...(f.visibleWhen?.clauses ?? []), ...(f.requiredWhen?.clauses ?? [])].map(c => labelOf(c.field)).filter((x, i, all) => all.indexOf(x) === i).join(', ')}
      onChange={value => setDraft(d => ({ ...d, [f.key]: value }))}/>)}</div>
    {editable && <Button disabled={busy} onClick={() => void save()}>{t.saveValues}</Button>}
    {/* QA PR #80 L5: typed added-field values can be dropped in place, back to the saved ones, without leaving the page. */}
    {editable && dirty && <Button variant="outline" disabled={busy} onClick={() => { setDraft(data.values); setErrors({}); setMessage(null) }}>{patternText('discardChanges', undefined, language)}</Button>}
    {leaving}
  </section>
}

function FieldInput({ field: f, t, value, state, disabled, error, missing, dependsOn, onChange }: { field: DynamicField; t: ConfigCopy; value: string | null; state: FieldState
  disabled: boolean; error: string | null; missing: boolean; dependsOn: string; onChange: (value: string | null) => void }) {
  const id = `dynamic-${f.key}`, hint = `${id}-hint`
  const required = state.required
  const set = (v: string) => onChange(v === '' ? null : v)
  const label = (o: { code: string; label: string | null }) => o.label ?? word(t, 'sysv_', o.code)
  return <div className="config-field" data-field={f.key} data-state={state.hiddenValue ? 'hidden-value' : state.review ? 'review' : undefined}>
    {f.type === 'BOOLEAN'
      ? <fieldset disabled={disabled} aria-describedby={hint}><legend>{f.label}{required && <span aria-hidden="true"> *</span>}</legend>
          {/* Three states: not answered stays unknown, never "no". */}
          {(['true', 'false', ''] as const).map(v => <label key={v}><input type="radio" name={id} checked={(value ?? '') === v} onChange={() => set(v)}/>{v === 'true' ? t.yes : v === 'false' ? t.no : t.notAnswered}</label>)}
        </fieldset>
      : <><label htmlFor={id}>{f.label}{required && <span aria-hidden="true"> *</span>}</label>
        {f.type === 'LOOKUP' ? <select id={id} value={value ?? ''} disabled={disabled} required={required} aria-invalid={!!error || missing || undefined} aria-describedby={hint} onChange={e => set(e.target.value)}>
            <option value="">{t.notAnswered}</option>
            {f.options.filter(o => o.active || o.code === value).map(o => <option key={o.code} value={o.code}>{label(o)}{!o.active ? ` (${t.inactive})` : ''}</option>)}</select>
          : <input id={id} type={f.type === 'NUMBER' ? 'text' : f.type === 'DATE' ? 'date' : 'text'} inputMode={f.type === 'NUMBER' ? 'decimal' : undefined} value={value ?? ''}
              maxLength={f.type === 'TEXT' ? 1000 : 32} disabled={disabled} required={required} aria-invalid={!!error || missing || undefined} aria-describedby={hint} onChange={e => set(e.target.value)}/>}</>}
    <p id={hint} className="config-hint">{f.help}{required && <> {t.requiredForSubmit}</>}
      {state.review && <> <Badge tone="warning">{t.conditionReview}</Badge> {fill(t.conditionReviewHint, { fields: dependsOn })}</>}
      {state.hiddenValue && <> <Badge tone="neutral">{t.conditionHiddenValue}</Badge> {t.conditionHiddenValueHint}</>}{f.type === 'NUMBER' && <> {t.numberHint}</>}{!f.active && <> <Badge tone="neutral">{t.inactive}</Badge></>}</p>
    {missing && !error && <p className="config-error">{t.missingValue}</p>}
    {error && <p className="config-error">{error}</p>}
  </div>
}
