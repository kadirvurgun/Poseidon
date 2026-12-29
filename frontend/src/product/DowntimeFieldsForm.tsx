import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseFactField, EnterpriseFormGrid, EnterpriseSectionNotes } from './EnterprisePatterns';
import { sectionNotes } from './fact-notes';
import { downtimeValue } from './downtime-value';
import { downtimeCodeLabel, downtimeFactLabel, downtimeGroups, type DowntimeFieldDefinition, type DowntimeFields } from './downtime-fields';
import { RecordReferenceSelect } from './RecordReferences';
import { DateTimeInput } from '../components/DateTimeInput';
import { fromLocalInputValue, toLocalInputValue } from '../lib/datetime';
import { presentationText } from '../i18n/presentation';
import './downtime-workspace.css';
// A moment is picked in the local zone, which the input names, and is sent as ISO text with its offset. A recorded value with seconds or another
// offset stands beside the input as it is stored and stays untouched until a person picks another moment.
function InstantInput({ value, language, ...input }: { id: string; value: string | null; language: AppLocale; disabled: boolean; 'aria-invalid': boolean; 'aria-describedby'?: string; onChange: (value: string) => void }) {
    const exactId = useId(), exact = !!value && fromLocalInputValue(toLocalInputValue(value)) !== value;
    return <><DateTimeInput {...input} value={value} aria-describedby={[input['aria-describedby'], exact && exactId].filter(Boolean).join(' ') || undefined}/>
        {exact && <small id={exactId} data-state="stored-exact"><bdi>{presentationText('datetime.storedExact', { value }, language)}</bdi></small>}</>;
}
export function DowntimeFieldsForm({ vessel, fields, schema, language, disabled, errors = {}, idPrefix, onChange }: {
    vessel: string;
    fields: DowntimeFields;
    schema: DowntimeFieldDefinition[];
    language: AppLocale;
    disabled: boolean;
    errors?: Record<string, string[]>;
    /** Fixed field ids, so that the error summary of the screen can lead to a field. */
    idPrefix?: string;
    onChange: (fields: DowntimeFields) => void;
}) {
    const ownId = useId(), id = idPrefix ?? ownId, en = language === 'en', definition = (key: string) => schema.find(field => field.key === key);
    const help = (key: string) => { const type = definition(key)?.type; return type === 'Number' ? (localizedText(en, "pairs.m_27947dcf8e1c7ebb")) : null; };
    return <div className="downtime-fields form-sections"><p className="form-section__description">{localizedText(en, "pairs.m_06259a1559d7bbff")}</p>{downtimeGroups.map((group, at) => { const notes = sectionNotes(`${id}-section-${at}`, group.fields.map(info => [info.key as string, help(info.key)] as const));
            return <EnterpriseFormGrid key={group.en} columns disabled={disabled}><legend>{localizedLabel(group, en)}</legend><EnterpriseSectionNotes notes={notes.notes}/>{group.fields.map(info => {
                const field = definition(info.key), fact = fields[info.key], label = localizedLabel(info, en), fieldId = id + '-' + info.key;
                if (!field)
                    return <p role="alert" key={info.key}>{localizedText(en, "pairs.m_31bd810f3ae41f5a")}{label}</p>;
                const invalid = !!(errors[info.key]?.length || errors['fields.' + info.key]?.length), note = notes.of(info.key);
                return <EnterpriseFactField key={info.key} id={fieldId} label={label} stateLabel={label + (localizedText(en, "pairs.m_08c5c606755993dd"))} size={field.type === 'Narrative' ? 'full' : 'medium'} rowStart={info.key === 'start_at'} disabled={disabled} allowUnknown={field.required || ['Number', 'Instant', 'Date', 'Code'].includes(field.type)}
        fact={fact} words={state => downtimeFactLabel(state, en)} onFact={value => onChange({ ...fields, [info.key]: value })} invalid={invalid} hint={note.hint} note={note} error={localizedText(en, "pairs.m_a6e667fd999725c3")} show={value => downtimeValue(info.key, value, en)}>{(input, set) =>
        field.type === 'Reference' ? <RecordReferenceSelect id={fieldId} vessel={vessel} kind="Downtime" field={info.key} label={label} known={fact.state === 'Known'} value={fact.value} disabled={input.disabled} invalid={invalid} describedBy={input['aria-describedby']} onChange={set}/> : field.type === 'Narrative' ? <textarea {...input} maxLength={4000} rows={3}/> : field.type === 'Code' ? <select {...input}><option value="">{localizedText(en, "pairs.m_5937f0fbabdf68cc")}</option>{field.options.map(option => <option key={option} value={option}>{downtimeCodeLabel(option, en)}</option>)}</select> : field.type === 'Instant' ? <InstantInput id={fieldId} value={fact.value} language={language} disabled={input.disabled} aria-invalid={invalid} aria-describedby={input['aria-describedby']} onChange={set}/> : <input {...input} type="text" inputMode={field.type === 'Number' ? 'decimal' : undefined} maxLength={field.type === 'Number' ? 48 : 256}/>}
      </EnterpriseFactField>;
            })}</EnterpriseFormGrid>; })}</div>;
}
