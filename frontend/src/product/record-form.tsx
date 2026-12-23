import { useId, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import './record-form.css'

// NP-11: the plain controls of a record form, and the closed form of one step with its reason. One column on a phone, 44 px for a finger.
type Common = { label: string; disabled?: boolean; required?: boolean
  /** UXF-10: a form that names its open fields (useFormRules) gives the control its own id and error props. */
  id?: string; 'aria-invalid'?: boolean; 'aria-describedby'?: string }
// An empty field is "not recorded", never an empty text.
export function TextInput({ label, value, onChange, max = 4000, area = false, hint, ...rest }: Common & { value: string | null; onChange: (value: string | null) => void; max?: number; area?: boolean; hint?: string }) {
  const own = useId(), id = rest.id ?? own, given = { id, value: value ?? '', maxLength: max, 'aria-describedby': hint ? id + '-hint' : undefined, ...rest }
  return <EnterpriseField label={label} htmlFor={id}>{area ? <textarea rows={3} {...given} onChange={e => onChange(e.target.value || null)}/> : <input type="text" autoComplete="off" {...given} onChange={e => onChange(e.target.value || null)}/>}
    {hint && <small id={id + '-hint'}>{hint}</small>}</EnterpriseField>
}
export function DateInput({ label, value, onChange, ...rest }: Common & { value: string | null; onChange: (value: string | null) => void; min?: string; max?: string }) {
  const own = useId(), id = rest.id ?? own
  return <EnterpriseField label={label} htmlFor={id}><input id={id} type="date" value={value ?? ''} {...rest} onChange={e => onChange(e.target.value || null)}/></EnterpriseField>
}
export function Choice({ label, value, onChange, options, empty, ...rest }: Common & { value: string | null; onChange: (value: string | null) => void; options: readonly (readonly [string, string])[]; empty: string }) {
  const own = useId(), id = rest.id ?? own
  return <EnterpriseField label={label} htmlFor={id}><select id={id} value={value ?? ''} {...rest} onChange={e => onChange(e.target.value || null)}>
    <option value="">{empty}</option>{options.map(([key, text]) => <option key={key} value={key}>{text}</option>)}</select></EnterpriseField>
}

/** One step of a record as a closed form: the reader sees what the step needs before it is done. reason: the label of the reason, null when the step needs none. */
export function StepForm({ label, name, reason, reasonHint, note, disabled, blocked = false, onRun, children }: {
  label: string; name: string; reason: string | null; reasonHint?: string; note?: string; disabled: boolean
  /** The step still needs something; its fields stay open. */
  blocked?: boolean; onRun: (reason: string | null) => void; children?: ReactNode
}) {
  const [text, setText] = useState<string | null>(null)
  return <details className="record-step" data-step={name}><summary>{label}</summary>
    <form aria-label={label} onSubmit={e => { e.preventDefault(); onRun(reason ? text?.trim() ?? null : null) }}>
      {note && <p role="note">{note}</p>}{children}
      {reason && <TextInput label={reason} value={text} onChange={setText} area required max={1000} hint={reasonHint} disabled={disabled}/>}
      <EnterpriseActions layout="form" aria-label={label}><Button type="submit" disabled={disabled || blocked || reason !== null && (text?.trim().length ?? 0) < 10}>{label}</Button></EnterpriseActions>
    </form></details>
}
