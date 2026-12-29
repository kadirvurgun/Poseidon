import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseFactField, EnterpriseFormGrid, EnterpriseSectionNotes } from './EnterprisePatterns';
import { sectionNotes } from './fact-notes';
import { factValue, RecordReferenceSelect } from './RecordReferences';
import { detailsCopy } from './technical-details';
import { workOrderOption } from './work-order-copy';
import { workOrderFactLabel, workOrderGroups, workOrderRows, type WorkOrderFieldDefinition, type WorkOrderFieldKey, type WorkOrderFields } from './work-order-fields';
import './work-order-workspace.css';
export function WorkOrderFieldsForm({ vessel, fields, schema, language, disabled, errors = {}, idPrefix, onChange }: {
    vessel: string;
    fields: WorkOrderFields;
    schema: WorkOrderFieldDefinition[];
    language: AppLocale;
    disabled: boolean;
    errors?: Record<string, string[]>;
    /** Fixed field ids, so that the error summary of the screen can lead to a field. */
    idPrefix?: string;
    onChange: (fields: WorkOrderFields) => void;
}) {
    const ownId = useId(), id = idPrefix ?? ownId, en = language === 'en', definition = (key: string) => schema.find(field => field.key === key);
    const help = (key: WorkOrderFieldKey) => { const field = definition(key); return !field ? null : field.knownUnavailable ? detailsCopy[language].fromExecution : field.type === 'Reference' ? localizedText(en, "pairs.m_5e0d7a1c3b9f2e41") : field.type === 'Date' ? (localizedText(en, "pairs.m_553453ef86b7939f")) : field.type === 'Number' ? (localizedText(en, "pairs.m_b9bbaa308c990dbb")) : key === 'execution_stage' || key === 'verification_result' ? (localizedText(en, "pairs.m_8ceb5f768c332c06")) : field.required || field.requiredWhen ? (localizedText(en, "pairs.m_7efb039c0539952f")) : null; };
    return <div className="work-order-fields form-sections"><p className="form-section__description">{localizedText(en, "pairs.m_b9d4cf378d86a52e")}</p>{workOrderGroups.map((group, at) => { const shown = workOrderRows(group.fields), notes = sectionNotes(`${id}-section-${at}`, shown.map(info => [info.key, help(info.key)] as const));
            return <EnterpriseFormGrid key={group.en} columns disabled={disabled}><legend>{localizedLabel(group, en)}</legend><EnterpriseSectionNotes notes={notes.notes}/>{shown.map(info => {
                const field = definition(info.key), fact = fields[info.key], label = localizedLabel(info, en), fieldId = id + '-' + info.key;
                if (!field)
                    return <p role="alert" key={info.key}>{localizedText(en, "pairs.m_31bd810f3ae41f5a")}{label}</p>;
                const invalid = !!(errors[info.key]?.length || errors['fields.' + info.key]?.length), note = notes.of(info.key);
                return <EnterpriseFactField key={info.key} id={fieldId} label={label} stateLabel={label + (localizedText(en, "pairs.m_08c5c606755993dd"))} size={field.type === 'Narrative' ? 'full' : 'medium'} rowStart={info.rowStart} disabled={disabled} noKnown={field.knownUnavailable} allowUnknown={field.required || ['Number', 'Instant', 'Date', 'Code'].includes(field.type)}
        fact={fact} words={state => workOrderFactLabel(state, en)} onFact={value => onChange({ ...fields, [info.key]: value })} invalid={invalid} hint={note.hint} note={note} error={localizedText(en, "pairs.m_a6e667fd999725c3")} show={value => factValue(info.key, workOrderOption(info.key, value, language))}>{(input, set) =>
        field.type === 'Reference' && !field.knownUnavailable ? <RecordReferenceSelect id={fieldId} vessel={vessel} kind="WorkOrder" field={info.key} label={label} known={fact.state === 'Known'} value={fact.value} disabled={input.disabled} invalid={invalid} describedBy={input['aria-describedby']} onChange={set}/> : field.type === 'Narrative' ? <textarea {...input} maxLength={4000} rows={3}/> : field.type === 'Code' ? <select {...input}><option value="">{localizedText(en, "pairs.m_5937f0fbabdf68cc")}</option>{field.options.map(option => <option key={option} value={option}>{workOrderOption(info.key, option, language)}</option>)}</select> : <input {...input} type={field.type === 'Date' ? 'date' : 'text'} inputMode={field.type === 'Number' ? 'decimal' : undefined} maxLength={field.type === 'Number' ? 48 : 256}/>}
      </EnterpriseFactField>;
            })}</EnterpriseFormGrid>; })}</div>;
}
