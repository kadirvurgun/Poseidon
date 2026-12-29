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
    // UAT QA-004/QA-021 review: log_date/report_date (Date) and report_time_utc (time) were free text before. A saved text that is no
    // valid date or time is not dropped by the picker silently: it is shown as it was saved, the field reads invalid, and the server
    // refuses the save until a valid value is chosen.
    const legacy = legacyDateText(field.kind, value);
    const description = [`${id}-state`, error ? `${id}-error` : '', legacy !== null ? `${id}-legacy` : '', note.describedBy ?? '', note.hint ? `${id}-help` : ''].filter(Boolean).join(' ');
    // T10 (PO UAT 07.12.2026): typing a value makes it Known; clearing it returns to Missing. Unknown is an explicit secondary choice and
    // is never inferred; the value field stays open so that a later value replaces it.
    const write = (text: string) => onChange(text === '' ? { state: 'Missing', value: null } : { state: 'Known', value: text });
    const common = { id, disabled: disabled || unavailable, 'aria-invalid': error || legacy !== null, 'aria-required': required, 'aria-describedby': description, value: value.state === 'Known' ? value.value ?? '' : '',
        placeholder: value.state === 'Unknown' ? t.unknownToggle : undefined, onChange: (e: { target: { value: string } }) => write(e.target.value) };
    const stateText = value.state === 'Known' ? t.stateKnown : value.state === 'Unknown' ? t.stateUnknown : t.stateMissing;
    return <EnterpriseField className="daily-field" data-state={value.state} htmlFor={id} size={multiline || field.kind === 'narrative' ? 'full' : field.kind === 'number' || field.key.endsWith('_date') ? 'short' : 'medium'} label={label} required={required}>
        {field.kind === 'reference' && !unavailable ? <RecordReferenceSelect id={id} vessel={vessel} kind={kind} field={field.key} label={label} known={value.state === 'Known'} value={value.state === 'Known' ? value.value : null} depends={referenceDepends(field.key, fields)} disabled={common.disabled} invalid={error} describedBy={description} onChange={token => onChange(token ? { state: 'Known', value: token } : { state: 'Missing', value: null })}/>
        : field.kind === 'enum' ? <select {...common}><option value="">{localizedText(en, "pairs.m_b99f73d1ac07c92d")}</option>{field.options?.map(option => <option key={option} value={option}>{dailyOptionLabel(option, language)}</option>)}</select>
        : multiline ? <textarea {...common} maxLength={maximum} rows={3}/>
        // UAT QA-004/QA-021: a date is picked as a calendar date (yyyy-MM-dd) and a time of day with a time picker (HH:mm), never typed as free text.
        : field.kind === 'date' ? <input {...common} value={legacy !== null ? '' : common.value} type="date" placeholder={undefined}/>
        : field.kind === 'time' ? <input {...common} value={legacy !== null ? '' : common.value} type="time" step={60} placeholder={undefined}/>
        : <input {...common} type="text" inputMode={field.kind === 'number' ? 'decimal' : undefined} maxLength={maximum}/>}
        <div className="daily-field-state"><label className="daily-field-unknown"><input type="checkbox" aria-label={`${label} — ${t.unknownToggle}`} disabled={disabled} checked={value.state === 'Unknown'} onChange={e => onChange({ state: e.target.checked ? 'Unknown' : 'Missing', value: null })}/> {t.unknownToggle}</label>
        <span id={`${id}-state`} className="daily-field-state-text">{t.stateLabel}: {stateText}</span></div>
        {legacy !== null && <p className="field-error" id={`${id}-legacy`} data-testid="daily-field-legacy">{t.legacyValue} <bdi>{legacy}</bdi></p>}
        {note.hint && <small id={`${id}-help`}>{note.hint}</small>}{error && <p className="field-error" id={`${id}-error`}>{localizedText(en, "pairs.m_e6254b8d2b5aa432")}</p>}</EnterpriseField>;
}
const dailyFieldCopy = localizedCopy('DailyReportFields_tsx_copy');
/** The saved Known text of a date/time field that the picker cannot show (older free text), else null. */
export function legacyDateText(kind: DailyField['kind'], value: DailyValue): string | null {
  if (value.state !== 'Known' || value.value == null || value.value === '') return null;
  if (kind === 'date') return /^\d{4}-\d{2}-\d{2}$/.test(value.value) && !Number.isNaN(Date.parse(value.value + 'T00:00:00Z')) ? null : value.value;
  if (kind === 'time') return /^([01]\d|2[0-3]):[0-5]\d(:[0-5]\d)?$/.test(value.value) ? null : value.value;
  return null;
}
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
