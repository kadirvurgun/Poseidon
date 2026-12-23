import { sourceText, localizedLabel } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useId } from 'react';
import { EnterpriseField, EnterpriseFormGrid } from './EnterprisePatterns';
import type { CertificateRenewalContent } from './certificate-content';
import { renewalFields, renewalRowStart } from './certificate-copy';
import { CertificateDocumentPicker } from './CertificateDocumentPicker';
import { CertificateReplacementPicker } from './CertificateReplacementPicker';
export function CertificateRenewalForm({ value, vessel, owner, certificateId, ownerOptions, disabled, language, errors = {}, idPrefix, onChange }: {
    value: CertificateRenewalContent;
    vessel: string;
    owner: string;
    certificateId: string;
    ownerOptions: {
        roleId: string;
    }[];
    disabled: boolean;
    language: AppLocale;
    errors?: Record<string, string[]>;
    /** Fixed field ids, so that the error summary of the screen can lead to a field. */
    idPrefix?: string;
    onChange: (value: CertificateRenewalContent) => void;
}) {
    const ownId = useId(), id = idPrefix ?? ownId, en = language === 'en';
    return <div className="certificate-metadata-form form-sections"><EnterpriseFormGrid columns disabled={disabled}><legend>{localizedText(en, "pairs.m_cd79c8e8146b7e1d")}</legend>{renewalFields.map(([key, label, tr, type]) => <EnterpriseField key={key} rowStart={renewalRowStart.includes(key)} size={type === 'date' || type === 'numeric' ? 'short' : 'medium'} htmlFor={`${id}-${key}`} label={localizedLabel({ en: label, tr: tr }, en)}><input id={`${id}-${key}`} type={type === 'date' ? 'date' : 'text'} inputMode={type === 'numeric' ? 'decimal' : undefined} disabled={disabled} maxLength={type === 'numeric' ? 1024 : 4096} value={value[key] ?? ''} aria-invalid={!!errors[key]?.length} aria-describedby={errors[key]?.length ? `${id}-${key}-error` : undefined} onChange={event => onChange({ ...value, [key]: event.target.value || null })}/>{errors[key]?.length && <p id={`${id}-${key}-error`} className="field-error">{localizedText(en, "pairs.m_46ee64e256587edc")}</p>}</EnterpriseField>)}<EnterpriseField htmlFor={`${id}-owner`} label={localizedText(en, "pairs.m_62ed9a9257e07811")}><select id={`${id}-owner`} disabled={disabled} value={value.ownerRoleId ?? ''} onChange={event => onChange({ ...value, ownerRoleId: event.target.value || null })}><option value="">{localizedText(en, "pairs.m_f0469a54ecf94f73")}</option>{value.ownerRoleId && !ownerOptions.some(option => option.roleId === value.ownerRoleId) && <option disabled value={value.ownerRoleId}>{localizedText(en, "pairs.m_5492353e67e74080")}</option>}{ownerOptions.map((option, index) => <option key={option.roleId} value={option.roleId}>{localizedText(en, "pairs.m_757b3858bfe2b087")} {index + 1} · {option.roleId.slice(-8)}</option>)}</select>{!ownerOptions.length && <p className="certificate-field-hint">{localizedText(en, "pairs.m_4653a0c77ec0b32e")}</p>}</EnterpriseField>{([['requiredSurvey', sourceText("en", "pairs.m_e92ed1891cbf5171"), sourceText("tr", "pairs.m_e92ed1891cbf5171")], ['requiredDocuments', sourceText("en", "pairs.m_d8e071f454301dd3"), sourceText("tr", "pairs.m_d8e071f454301dd3")], ['requiredActions', sourceText("en", "pairs.m_46c645f01757020a"), sourceText("tr", "pairs.m_46c645f01757020a")]] as const).map(([key, label, tr]) => <EnterpriseField key={key} size="short" htmlFor={`${id}-${key}`} label={localizedLabel({ en: label, tr: tr }, en)}><select id={`${id}-${key}`} disabled={disabled} value={value[key] === null ? '' : String(value[key])} onChange={event => onChange({ ...value, [key]: event.target.value === '' ? null : event.target.value === 'true' })}><option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option><option value="true">{localizedText(en, "pairs.m_13ec430971cbc4d6")}</option><option value="false">{localizedText(en, "pairs.m_2cd3fe348e592de7")}</option></select></EnterpriseField>)}<p className="certificate-field-hint">{localizedText(en, "pairs.m_4d25dfcdb817c61e")}</p></EnterpriseFormGrid><CertificateReplacementPicker vessel={vessel} owner={owner} originalId={certificateId} value={value.newCertificateId && value.newCertificateRevision && value.newCertificateVersion ? { id: value.newCertificateId, revision: value.newCertificateRevision, version: value.newCertificateVersion } : null} language={language} disabled={disabled} onChange={pin => onChange({ ...value, newCertificateId: pin?.id ?? null, newCertificateRevision: pin?.revision ?? null, newCertificateVersion: pin?.version ?? null })}/><CertificateDocumentPicker vessel={vessel} owner={owner} value={value.newDocument} disabled={disabled} language={language} onChange={document => onChange({ ...value, newDocument: document })}/></div>;
}
