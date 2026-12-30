import { sourceText, localizedLabel } from "../i18n/messages";
import { localizedText, localizedTuple } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { Button } from '../components/ui/button';
import { EnterpriseActions, EnterpriseField, EnterpriseFormGrid } from './EnterprisePatterns';
import { AboutNote, RecordForm, RecordFormActions, patternText, useFailureCount } from '../components/patterns';
import { certificateMetadataLabels, declarationLabels } from './certificate-metadata';
import { renewalFields } from './certificate-copy';
import { CertificateMetadataForm } from './CertificateMetadataForm';
import { CertificateDocumentPicker } from './CertificateDocumentPicker';
import { CertificateRenewalForm } from './CertificateRenewalForm';
import { CertificateSummary } from './CertificateSummary';
import { CertificateRenewalWorkflowPanel } from './CertificateRenewalWorkflowPanel';
import { CertificateRenewalOfflinePanel } from './CertificateRenewalOfflinePanel';
import type { RenewalDto } from './certificates-api';
import type { CertificateWorkflowEditor, CertificateWorkspaceSource } from './certificate-workspace-model';
import type { CertificateRenewalContent, VesselCertificateContent } from './certificate-content';
import type { ApiError } from './api';
import { certificateLocationPath } from './certificate-location';
import { businessProblemMessage } from './request-problem';
export function CertificateEditorView({ editor, source, vessel, language, editable, busy, frozen, failure, conflict, denied, saved, onCertificate, onRenewal, onSave, onCancel, onNavigate, onWorkflowDirty, onTransitioned }: {
    onWorkflowDirty?: (value: boolean) => void;
    onTransitioned?: (receipt: RenewalDto) => void;
    editor: CertificateWorkflowEditor;
    source: CertificateWorkspaceSource;
    vessel: string;
    language: AppLocale;
    editable: boolean;
    busy: boolean;
    frozen: boolean;
    failure: ApiError | null;
    conflict: boolean;
    denied: boolean;
    saved: boolean;
    onCertificate: (content: VesselCertificateContent) => void;
    onRenewal: (content: CertificateRenewalContent) => void;
    onSave: () => void;
    onCancel: () => void;
    onNavigate: (href: string) => void;
}) {
    const en = language === 'en';
    const changedCertificate = editor.kind === 'certificate' && editor.record && source.certificate && editor.record.version !== source.certificate.version;
    const permitted = editor.kind === 'certificate' ? !!source.caps?.canWriteVessel : !!source.renewalCaps?.canWrite;
    // Every field that a save named, with its link; the summary takes the focus after each failed save.
    const failures = useFailureCount(failure), words: Record<string, string> = editor.kind === 'renewal' ? Object.fromEntries(renewalFields.map(([key, label, tr]) => [key, localizedLabel({ en: label, tr }, en)]))
        : Object.fromEntries(Object.entries({ ...declarationLabels, ...certificateMetadataLabels }).map(([key, label]) => [key, localizedTuple(label, en, 0)]));
    const problems = frozen ? [] : Object.keys(failure?.errors ?? {}).map(path => path.split('.').at(-1)!).filter(key => Object.hasOwn(words, key)).map(key => ({ fieldId: 'certificate-form-' + key, label: words[key], message: localizedText(en, "pairs.m_46ee64e256587edc") }));
    const status = frozen || editor.dirty ? { text: patternText('unsaved', undefined, language), tone: frozen ? 'unknown' as const : 'warning' as const }
        : editor.record ? { text: <>{patternText('savedAt', undefined, language)} · r{editor.record.revision}</>, tone: 'success' as const } : { text: patternText('notSaved', undefined, language), tone: 'unknown' as const };
    const actions = <RecordFormActions sticky label={localizedText(en, "pairs.m_bbb1a7707e5cc0fb")}
    start={<Button variant="outline" disabled={busy || frozen} onClick={onCancel}>{localizedText(en, "pairs.m_dad8ecb8343080c2")}</Button>}
    submit={permitted && <Button type="submit" disabled={busy || denied || conflict || !frozen && !editable}>{frozen ? (localizedText(en, "pairs.m_5df89b5440ef63d0")) : busy ? (localizedText(en, "pairs.m_5b598bccc6931d54")) : (localizedText(en, "pairs.m_7e0cdba2e467dbec"))}</Button>}/>;
    return <section aria-label={localizedText(en, "pairs.m_0ad79cad6feb3a23")}>
    {saved && !editor.dirty && <p role="status">{localizedText(en, "pairs.m_b1d8a4435990c462")}</p>}
    {failure && <p role="alert">{frozen ? (localizedText(en, "pairs.m_3e3733db55d79db6")) : conflict ? (localizedText(en, "pairs.m_505d0414b148a03b")) : failure.status === 409 ? businessProblemMessage(failure.code, language) : (localizedText(en, "pairs.m_f1ba6c8ff9168f37"))}</p>}
    {conflict && !failure && <p role="alert">{localizedText(en, "pairs.m_36006b5c85e6ed83")}</p>}
    {!editable && !frozen && <p>{localizedText(en, "pairs.m_ef3c6006e9676baa")}</p>}
    {editor.kind === 'certificate' ? <>
      <RecordForm columns newRecord={!editor.record} title={localizedText(en, "pairs.m_ea03b2507d92ca14")} label={localizedText(en, "pairs.m_6d941c403a741aff")} language={language} status={status} errors={problems} errorAttempt={failures}
        aside={editor.record && <CertificateSummary row={changedCertificate ? { ...editor.record, currentRevision: false, canEdit: false } : editor.record} language={language}/>}>
      <form noValidate className="form-sheet" aria-label={localizedText(en, "pairs.m_6d941c403a741aff")} aria-busy={busy} onSubmit={event => { event.preventDefault(); onSave(); }}>
        <p className="form-section__description">{localizedText(en, "pairs.m_2b696768fd48ba86")}</p>
        <EnterpriseFormGrid columns disabled={!editable}><legend>{localizedText(en, "pairs.m_1f53a4cdfbbf5985")}</legend>
          {([
                ['documentName', sourceText("en", "pairs.m_fd67fb611a66fe30"), sourceText("tr", "pairs.m_fd67fb611a66fe30")], ['regulatoryBasis', sourceText("en", "pairs.m_9bfd71e78b494846"), sourceText("tr", "pairs.m_9bfd71e78b494846")],
                ['declaredFlag', sourceText("en", "pairs.m_59684b2de6555add"), sourceText("tr", "pairs.m_59684b2de6555add")], ['surveyWindowStart', sourceText("en", "pairs.m_628e6b3597efbb09"), sourceText("tr", "pairs.m_628e6b3597efbb09")],
                ['surveyWindowEnd', sourceText("en", "pairs.m_1b853a028343f20e"), sourceText("tr", "pairs.m_1b853a028343f20e")],
            ] as const).map(([key, label, tr]) => <EnterpriseField key={key} size={key === 'surveyWindowStart' ? 'short' : 'medium'} rowStart={key === 'surveyWindowStart'} htmlFor={'certificate-' + key} label={localizedLabel({ en: label, tr: tr }, en)}>
            <input id={'certificate-' + key} type={key === 'surveyWindowStart' ? 'date' : 'text'} maxLength={4096} value={editor.content[key] ?? ''} onChange={event => onCertificate({ ...editor.content, [key]: event.target.value || null })}/>
          </EnterpriseField>)}
          <EnterpriseField htmlFor="certificate-availability" label={localizedText(en, "pairs.m_f5f657ff5920e9f4")}>
            <select id="certificate-availability" value={editor.content.availability ?? ''} onChange={event => {
                const value = event.target.value;
                if (value === '' || value === 'Available' || value === 'Missing' || value === 'Review')
                    onCertificate({ ...editor.content, availability: value === '' ? null : value });
            }}>
              <option value="">{localizedText(en, "pairs.m_a5a7675bd7000dbd")}</option>
              {source.caps?.availabilityOptions.map(value => <option key={value} value={value}>{value === 'Available' ? (localizedText(en, "pairs.m_234d28f884ac32b6")) : value === 'Missing' ? (localizedText(en, "pairs.m_64db0f6687a1b350")) : (localizedText(en, "pairs.m_5c7e52f1cd883154"))}</option>)}
            </select>
          </EnterpriseField>
        </EnterpriseFormGrid>
        <CertificateMetadataForm idPrefix="certificate-form" value={editor.content.metadata} language={language} disabled={!editable} errors={failure?.errors} onChange={metadata => onCertificate({ ...editor.content, metadata })} documentPicker={<CertificateDocumentPicker vessel={vessel} owner={editor.owner} value={editor.content.document} language={language} disabled={!editable} onChange={document => onCertificate({ ...editor.content, document, metadata: { ...editor.content.metadata, documentReference: document?.id ?? null } })}/>}/>
        {actions}
      </form></RecordForm>
      {editor.record && <EnterpriseActions align="start" aria-label={localizedText(en, "pairs.m_5925dac72aaac1f9")}>
        <Button variant="outline" disabled={busy || frozen || !source.renewalCaps?.canWrite || !editor.record.currentRevision || editor.record.state === 'SUPERSEDED'} onClick={() => onNavigate(certificateLocationPath({ page: 'renewal', vessel, id: null, certificateId: editor.id, offset: 0 }))}>{localizedText(en, "pairs.m_b562720e1bac5a5e")}</Button>
      </EnterpriseActions>}
    </> : <>
      {editor.record && (editor.record.certificateRevision !== editor.certificate.revision || editor.record.certificateVersion !== editor.certificate.version) && <p role="alert">{localizedText(en, "pairs.m_fb88f406a071208b")}</p>}
      <RecordForm columns title={localizedText(en, "pairs.m_60ddeb550474f1f0")} label={localizedText(en, "pairs.m_ac7c39e0cce4206a")} language={language} status={status} errors={problems} errorAttempt={failures} aside={<CertificateSummary row={editor.certificate} language={language}/>}>
      <form noValidate className="form-sheet" aria-label={localizedText(en, "pairs.m_ac7c39e0cce4206a")} aria-busy={busy} onSubmit={event => { event.preventDefault(); onSave(); }}>
        <p className="form-section__description">{localizedText(en, "pairs.m_2b696768fd48ba86")}</p>
        <CertificateRenewalForm idPrefix="certificate-form" value={editor.content} vessel={vessel} owner={editor.owner} certificateId={editor.record?.certificateId ?? editor.certificate.id} ownerOptions={source.renewalCaps?.ownerOptions ?? []} disabled={!editable} language={language} errors={failure?.errors} onChange={onRenewal}/>
        {actions}
      </form></RecordForm>
      {/* UAT-QA-031: what a draft replacement link does not do is a standing explanation; the renewal steps below carry the decisions. */}
      <AboutNote language={language}>{localizedText(en, "pairs.m_7e4e96172f321199")}</AboutNote>
      {editor.record ? <CertificateRenewalWorkflowPanel key={editor.owner + '/' + editor.record.id + '/' + editor.record.version} vessel={vessel} record={editor.record} enabled={!busy && !frozen && !denied && !conflict} unsaved={editor.dirty} language={language} onDirty={onWorkflowDirty ?? (() => undefined)} onApplied={receipt => onTransitioned?.(receipt)}/>
        : <Button disabled>{localizedText(en, "pairs.m_8cb7f72fb9fa00d9")}</Button>}
      {editor.record?.currentRevision && editor.record.canEdit && <CertificateRenewalOfflinePanel key={editor.owner + '/' + editor.record.id} vessel={vessel} renewal={editor.record.id} language={language}/>}
    </>}
  </section>;
}
