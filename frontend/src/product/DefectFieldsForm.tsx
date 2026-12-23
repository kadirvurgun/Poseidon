import { localizedCopy, localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId, useState, type ReactNode } from 'react';
import { EnterpriseField, EnterpriseFormGrid, type Fact, type FactInput } from './EnterprisePatterns';
import { defectCodeLabel, defectFactLabel, defectGroups, type DefectFieldDefinition, type DefectFields } from './defect-fields';
import './defect-workspace.css';
import { DateTimeInput } from '../components/DateTimeInput';
const copy = localizedCopy('DefectFieldsForm_tsx_copy');
/** PO6-D: the message of a declared value that cannot be saved, under its field and in the error summary of the form. */
export const defectFieldError = (language: AppLocale) => copy[language].fieldError;
/**
 * PO6-D (PO UAT 23.12.2026, "a separate Missing list beside every field"): one control per field. A typed value is Known, an empty field is
 * Missing (POL-DEFAULT-01: a draft may be incomplete), and Unknown is a declaration of its own that the reader ticks. Unknown is never
 * turned into Missing or Known by itself: the value typed before it is kept and comes back when the tick is taken away.
 */
function DefectFactField({ id, label, unknownLabel, fact, disabled, invalid, hint, error, size, onFact, children }: {
    id: string; label: string; unknownLabel: string; fact: Fact; disabled: boolean; invalid: boolean; hint?: ReactNode; error: string; size: 'full' | 'medium';
    onFact: (fact: Fact) => void; children: (input: FactInput, set: (value: string | null) => void) => ReactNode;
}) {
    const [kept, setKept] = useState<string | null>(null), unknown = fact.state === 'Unknown';
    const set = (value: string | null) => { if (!disabled) onFact(value ? { state: 'Known', value } : { state: 'Missing', value: null }); };
    const mark = (on: boolean) => { if (disabled) return; if (on) { setKept(fact.value); onFact({ state: 'Unknown', value: null }); } else { onFact(kept ? { state: 'Known', value: kept } : { state: 'Missing', value: null }); setKept(null); } };
    const input: FactInput = { id, value: fact.value ?? '', disabled: disabled || unknown, 'aria-invalid': invalid, onChange: event => set(event.target.value),
        'aria-describedby': [hint && id + '-help', invalid && id + '-error'].filter(Boolean).join(' ') || undefined };
    return <EnterpriseField htmlFor={id} label={label} size={size} data-fact={fact.state}>
      {children(input, set)}
      <label className="defect-fact__unknown"><input type="checkbox" id={id + '-unknown'} checked={unknown} disabled={disabled} aria-label={label + ': ' + unknownLabel} onChange={event => mark(event.target.checked)}/> {unknownLabel}</label>
      {hint && <p id={id + '-help'} className="fact-field__hint">{hint}</p>}
      {invalid && <p id={id + '-error'} className="field-error">{error}</p>}
    </EnterpriseField>;
}
export function DefectFieldsForm({ fields, schema, language, disabled, errors = {}, idPrefix, onChange }: {
    fields: DefectFields;
    schema: DefectFieldDefinition[];
    language: AppLocale;
    disabled: boolean;
    errors?: Record<string, string[]>;
    /** Fixed field ids, so that the error summary of the screen can lead to a field. */
    idPrefix?: string;
    onChange: (fields: DefectFields) => void;
}) {
    const ownId = useId(), id = idPrefix ?? ownId, en = language === 'en';
    return <div className="defect-fields form-sections"><p className="form-section__description">{localizedText(en, "pairs.m_5778670da810c34b")}</p>{defectGroups.map(group => <EnterpriseFormGrid key={group.en} columns disabled={disabled}><legend>{localizedLabel(group, en)}</legend>{group.fields.map(info => {
                const field = schema.find(field => field.key === info.key), fact = fields[info.key], label = localizedLabel(info, en), fieldId = id + '-' + info.key;
                if (!field)
                    return <p role="alert" key={info.key}>{localizedText(en, "pairs.m_31bd810f3ae41f5a")}{label}</p>;
                const invalid = !!(errors[info.key]?.length || errors['fields.' + info.key]?.length);
                // U-04: an Instant is picked as local date and time (DateTimeInput writes its own zone hint and sends UTC).
                return <DefectFactField key={info.key} id={fieldId} label={label} unknownLabel={defectFactLabel('Unknown', en)} size={field.type === 'Narrative' ? 'full' : 'medium'} disabled={disabled}
        fact={fact} onFact={value => onChange({ ...fields, [info.key]: value })} invalid={invalid} hint={info.key === 'lifecycle_stage' ? localizedText(en, "pairs.m_b1865e282245fbce") : undefined}
        error={defectFieldError(language)}>{(input, set) =>
        field.type === 'Narrative' ? <textarea {...input} maxLength={4000} rows={3}/> : field.type === 'Code' ? <select {...input}><option value="">{localizedText(en, "pairs.m_5937f0fbabdf68cc")}</option>{field.options.map(option => <option key={option} value={option}>{defectCodeLabel(option, en)}</option>)}</select>
            : field.type === 'Instant' ? <DateTimeInput id={fieldId} value={fact.value} disabled={input.disabled} aria-invalid={invalid} aria-describedby={input['aria-describedby']} onChange={set}/> : <input {...input} type="text" maxLength={256}/>}
      </DefectFactField>;
            })}</EnterpriseFormGrid>)}</div>;
}
