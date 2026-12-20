import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseFactField, EnterpriseFormGrid } from './EnterprisePatterns';
import { defectCodeLabel, defectFactLabel, defectGroups, type DefectFieldDefinition, type DefectFields } from './defect-fields';
import { defectValue } from './defect-value';
import './defect-workspace.css';
import { DateTimeInput } from '../components/DateTimeInput';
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
                return <EnterpriseFactField key={info.key} id={fieldId} label={label} stateLabel={label + (localizedText(en, "pairs.m_08c5c606755993dd"))} size={field.type === 'Narrative' ? 'full' : 'medium'} disabled={disabled}
        fact={fact} words={state => defectFactLabel(state, en)} onFact={value => onChange({ ...fields, [info.key]: value })} invalid={invalid} hint={info.key === 'lifecycle_stage' ? localizedText(en, "pairs.m_b1865e282245fbce") : undefined}
        error={localizedText(en, "pairs.m_11d432b5561ce971")} show={value => defectValue(info.key, value, en)}>{(input, set) =>
        field.type === 'Narrative' ? <textarea {...input} maxLength={4000} rows={3}/> : field.type === 'Code' ? <select {...input}><option value="">{localizedText(en, "pairs.m_5937f0fbabdf68cc")}</option>{field.options.map(option => <option key={option} value={option}>{defectCodeLabel(option, en)}</option>)}</select>
            : field.type === 'Instant' ? <DateTimeInput id={fieldId} value={fact.value} disabled={input.disabled} aria-invalid={invalid} aria-describedby={input['aria-describedby']} onChange={set}/> : <input {...input} type="text" maxLength={256}/>}
      </EnterpriseFactField>;
            })}</EnterpriseFormGrid>)}</div>;
}
