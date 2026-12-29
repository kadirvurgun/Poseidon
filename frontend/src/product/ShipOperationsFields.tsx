import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseFactField, EnterpriseFormGrid, EnterpriseSectionNotes } from './EnterprisePatterns';
import { sectionNotes } from './fact-notes';
import { shipOpsFields, shipOpsGroups, type ShipOpsFieldDefinition, type ShipOpsFields, type ShipOpsFieldType, type ShipOpsKind } from './ship-operation-fields';
import { shipOpsFactLabel, shipOpsOptionLabel } from './ship-operation-copy';
import { factValue, RecordReferenceSelect, referenceDepends } from './RecordReferences';
import './ship-operations.css';
import { DateTimeInput } from '../components/DateTimeInput';
// How a value of a type is written. sectionNotes states it once for a section and not under every field.
// UAT QA-021: an Instant is picked as local date and time; DateTimeInput writes its own zone hint and sends the UTC instant.
const typeHints: Partial<Record<ShipOpsFieldType, string>> = { Reference: "pairs.m_5e0d7a1c3b9f2e41", Number: "pairs.m_582b0aa6b5c6eb08" };
const wide = (info: { type: ShipOpsFieldType }) => info.type === 'Narrative';
// UAT-QA-020: "Unknown" is offered where it is a real answer: a required fact, a quantity, a time or a coded declaration. Text and references are simply left empty.
const unknownMeaningful = (field: { required: boolean; type: string }) => field.required || ['Number', 'Instant', 'Date', 'Code'].includes(field.type);
export function ShipOperationsFields({ kind, vessel, fields, schema, language, disabled, errors = {}, idPrefix, onChange }: {
    kind: ShipOpsKind;
    vessel: string;
    fields: ShipOpsFields;
    schema: ShipOpsFieldDefinition[];
    language: AppLocale;
    disabled: boolean;
    errors?: Record<string, string[]>;
    /** Fixed field ids, so that the error summary of the screen can lead to a field. */
    idPrefix?: string;
    onChange: (fields: ShipOpsFields) => void;
}) {
    const ownId = useId(), id = idPrefix ?? ownId, en = language === 'en', open = shipOpsFields(kind).filter(info => schema.some(field => field.key === info.key && !field.required && !field.readOnly));
    return <div className="form-sections"><p className="form-section__description">{localizedText(en, "pairs.m_11e0b8c8f943cee0")}</p>{shipOpsGroups[kind].map((group, at) => {
            const shown = group.fields.filter(info => !info.readOnly), hint = (type: ShipOpsFieldType) => typeHints[type] ? localizedText(en, typeHints[type]) : null, notes = sectionNotes(`${id}-section-${at}`, shown.map(info => [info.key, hint(info.type)] as const));
            return <EnterpriseFormGrid key={group.en} columns disabled={disabled}><legend>{localizedLabel(group, en)}</legend><EnterpriseSectionNotes notes={notes.notes}/>
    {shown.map(info => {
                const definition = schema.find(field => field.key === info.key), fieldId = id + '-' + info.key, fact = fields[info.key] ?? { state: 'Missing', value: null };
                if (!definition || definition.readOnly || definition.type !== info.type)
                    return <p key={info.key} role="alert">{localizedText(en, "pairs.m_b7340907a3a5b978")}{localizedLabel(info, en)}</p>;
                const label = (localizedLabel(info, en)) + (definition.unit ? ' (' + definition.unit + ')' : ''), invalid = !!(errors[info.key]?.length || errors['fields.' + info.key]?.length), note = notes.of(info.key);
                return <EnterpriseFactField key={info.key} id={fieldId} label={label} stateLabel={label + (localizedText(en, "pairs.m_08c5c606755993dd"))} size={wide(info) ? 'full' : 'medium'} rowStart={info.key === 'event_start'} disabled={disabled} allowUnknown={unknownMeaningful(definition)} fact={fact} words={state => shipOpsFactLabel(state, en)}
          onFact={value => onChange({ ...fields, [info.key]: value })} invalid={invalid} note={note} hint={note.hint} error={localizedText(en, "pairs.m_af9d7f28266f0409")}
          show={value => definition.type === 'Code' ? shipOpsOptionLabel(value, en) : factValue(info.key, value)}>{(input, set) => definition.type === 'Reference' ? <RecordReferenceSelect id={fieldId} vessel={vessel} kind={kind} field={info.key} label={localizedLabel(info, en)} known={fact.state === 'Known'} value={fact.value} depends={referenceDepends(info.key, fields)} disabled={input.disabled} invalid={invalid} describedBy={input['aria-describedby']} onChange={set}/>
            : definition.type === 'Narrative' ? <textarea {...input} maxLength={4000} rows={4}/> : definition.type === 'Code' ? <select {...input}><option value="">{localizedText(en, "pairs.m_91490d057aef40c8")}</option>{definition.options.map(option => <option key={option} value={option}>{shipOpsOptionLabel(option, en)}</option>)}</select>
            : definition.type === 'Instant' ? <DateTimeInput id={fieldId} value={fact.value} disabled={input.disabled} aria-invalid={invalid} aria-describedby={input['aria-describedby']} onChange={set}/>
            : <input {...input} type="text" inputMode={definition.type === 'Number' ? 'decimal' : undefined} maxLength={definition.type === 'Number' ? 48 : 512}/>}</EnterpriseFactField>;
            })}</EnterpriseFormGrid>; })}
    {open.length > 0 && <p className="form-section__description">{localizedText(en, "pairs.m_9a8f0c898d0722cd")}: {open.map(info => localizedLabel(info, en)).join(', ')}</p>}</div>;
}
