import { presentationLabel } from "../i18n/labels";
import type { PresentationLabel } from "../i18n/labels";
import { localizedCopy, localizedLabel } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseField, EnterpriseFormGrid, EnterpriseSectionNotes } from './EnterprisePatterns';
import { sectionNotes, type FieldNote } from './fact-notes';
import { dailyGroups, type DailyField, type DailyFields, type DailyKind, type DailyValue } from './daily-report-fields';
import { RecordReferenceSelect, referenceDepends } from './RecordReferences';
import './daily-operations.css';
// The server schema controls unresolved references. This component never creates
// an approved lookup, review status or implicit Known default.
export function DailyReportFields({ kind, vessel, fields, language, disabled, unavailableKeys, requiredKeys = [], errors, units, maxLengths, narrativeKeys, onChange }: {
    kind: DailyKind;
    vessel: string;
    fields: DailyFields;
    language: AppLocale;
    disabled: boolean;
    unavailableKeys: readonly string[];
    requiredKeys?: readonly string[];
    errors: Record<string, string[]>;
    units?: Record<string, string | null>;
    maxLengths?: Record<string, number>;
    narrativeKeys?: readonly string[];
    onChange: (key: string, value: DailyValue) => void;
}) {
    const en = language === 'en', sheet = useId();
    const help = (field: DailyField) => unavailableKeys.includes(field.key) ? localizedText(en, "pairs.m_4dc5ff97252037b5") : field.kind === 'reference' ? localizedText(en, "pairs.m_5e0d7a1c3b9f2e41")
        : field.kind === 'number' ? `${localizedText(en, "pairs.m_b3253648ba5c53c4")}: ${units?.[field.key] ?? localizedText(en, "pairs.m_f24aaafc4169cb27")}` : null;
    return <div className="form-sections">{dailyGroups[kind].map((group, at) => { const notes = sectionNotes(`${sheet}-${at}`, group.fields.map(field => [field.key, help(field)] as const));
        return <EnterpriseFormGrid columns key={group.en}><legend>{localizedLabel(group, language)}</legend><EnterpriseSectionNotes notes={notes.notes}/>{group.fields.map(field => <DailyFieldInput key={field.key} field={field} note={notes.of(field.key)} value={fields[field.key] ?? { state: 'Missing', value: null }} language={language} disabled={disabled} unavailable={unavailableKeys.includes(field.key)} required={requiredKeys.includes(field.key)} error={!!errors[field.key]?.length} maximum={maxLengths?.[field.key] ?? 512} multiline={narrativeKeys ? narrativeKeys.includes(field.key) : field.kind === 'narrative'} kind={kind} vessel={vessel} fields={fields} onChange={value => onChange(field.key, value)}/>)}</EnterpriseFormGrid>; })}</div>;
}
function DailyFieldInput({ field, note, value, language, disabled, unavailable, required, error, maximum, multiline, kind, vessel, fields, onChange }: {
    field: DailyField;
    note: FieldNote;
    value: DailyValue;
    language: AppLocale;
    disabled: boolean;
    unavailable: boolean;
    required: boolean;
    error: boolean;
    maximum: number;
    multiline: boolean;
    kind: DailyKind;
    vessel: string;
    fields: DailyFields;
    onChange: (value: DailyValue) => void;
}) {
    const id = useId(), en = language === 'en', t = dailyFieldCopy[language], label = localizedLabel(field, language);
    const description = [`${id}-state`, error ? `${id}-error` : '', note.describedBy ?? '', note.hint ? `${id}-help` : ''].filter(Boolean).join(' ');
    // T10 (PO UAT 07.12.2026): typing a value makes it Known; clearing it returns to Missing. Unknown is an explicit secondary choice and
    // is never inferred; the value field stays open so that a later value replaces it.
    const write = (text: string) => onChange(text === '' ? { state: 'Missing', value: null } : { state: 'Known', value: text });
    const common = { id, disabled: disabled || unavailable, 'aria-invalid': error, 'aria-required': required, 'aria-describedby': description, value: value.state === 'Known' ? value.value ?? '' : '',
        placeholder: value.state === 'Unknown' ? t.unknownToggle : undefined, onChange: (e: { target: { value: string } }) => write(e.target.value) };
    const stateText = value.state === 'Known' ? t.stateKnown : value.state === 'Unknown' ? t.stateUnknown : t.stateMissing;
    return <EnterpriseField className="daily-field" data-state={value.state} htmlFor={id} size={multiline || field.kind === 'narrative' ? 'full' : field.kind === 'number' || field.key.endsWith('_date') ? 'short' : 'medium'} label={label} required={required}>
        {field.kind === 'reference' && !unavailable ? <RecordReferenceSelect id={id} vessel={vessel} kind={kind} field={field.key} label={label} known={value.state === 'Known'} value={value.state === 'Known' ? value.value : null} depends={referenceDepends(field.key, fields)} disabled={common.disabled} invalid={error} describedBy={description} onChange={token => onChange(token ? { state: 'Known', value: token } : { state: 'Missing', value: null })}/>
        : field.kind === 'enum' ? <select {...common}><option value="">{localizedText(en, "pairs.m_b99f73d1ac07c92d")}</option>{field.options?.map(option => <option key={option} value={option}>{dailyOptionLabel(option, language)}</option>)}</select>
        : multiline ? <textarea {...common} maxLength={maximum} rows={3}/> : <input {...common} type="text" inputMode={field.kind === 'number' ? 'decimal' : undefined} maxLength={maximum} placeholder={common.placeholder ?? (field.key === 'report_date' ? 'YYYY-MM-DD' : undefined)}/>}
        <div className="daily-field-state"><label className="daily-field-unknown"><input type="checkbox" aria-label={`${label} — ${t.unknownToggle}`} disabled={disabled} checked={value.state === 'Unknown'} onChange={e => onChange({ state: e.target.checked ? 'Unknown' : 'Missing', value: null })}/> {t.unknownToggle}</label>
        <span id={`${id}-state`} className="daily-field-state-text">{t.stateLabel}: {stateText}</span></div>
        {note.hint && <small id={`${id}-help`}>{note.hint}</small>}{error && <p className="field-error" id={`${id}-error`}>{localizedText(en, "pairs.m_e6254b8d2b5aa432")}</p>}</EnterpriseField>;
}
const dailyFieldCopy = localizedCopy('DailyReportFields_tsx_copy');
// Option codes without a shared presentation label (nav_status, review states) read from this screen's own copy.
const dailyOwnOptions: readonly string[] = ['Underway', 'At Anchor', 'Moored', 'Pilotage', 'Restricted', 'PENDING', 'REVIEWED', 'RETURNED'];
const dailyOptionLabels: Readonly<Record<string, PresentationLabel>> = {
  'At Sea': 'atSea', Anchored: 'anchored', Berthing: 'berthing', Berthed: 'berthed', Loading: 'loading',
  Discharging: 'discharging', Drifting: 'drifting', Other: 'other', 'Daily Summary': 'dailySummary',
  OK: 'declaredOk', REVIEW_REQUIRED: 'reviewRequired', ATTENTION: 'attention', RUNNING: 'running',
  STANDBY: 'standby', STOPPED: 'stopped', RESTRICTED: 'restricted',
};
export function dailyOptionLabel(option: string, language: AppLocale) {
  if (dailyOwnOptions.includes(option)) return (dailyFieldCopy[language] as Record<string, string>)['opt_' + option] ?? option;
  const key = Object.hasOwn(dailyOptionLabels, option) ? dailyOptionLabels[option] : undefined;
  return key ? presentationLabel(language, key) : option;
}
