import { localizedCopy, localizedText } from "../i18n/messages";
import { useEffect, useRef, useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import * as api from './api';
import { editorCopy } from './editor-copy';
import type { Language } from './editor-copy';
import { Button } from '../components/ui/button';
import { EnterpriseField } from './EnterprisePatterns';
import { RecordFacts, RecordFormActions, RecordFormSection } from '../components/patterns';
import { fill } from './AnalyticsShell';
import { LegalEntitySummary } from './LegalEntitySummary';
import { FormErrorSummary } from '../components/a11y/FormErrorSummary';
import { SystemValue } from '../components/CodeLabel';
export type EditorTarget = {
    instanceKey?: string;
    resource: 'companies' | 'vessels';
    record?: api.DirectoryRecord;
};
const choiceCopy = localizedCopy('RecordReferences_tsx_copy');
type Props = {
    target: EditorTarget;
    language: Language;
    csrf: string;
    onDirty: (dirty: boolean) => void;
    onSaving: (saving: boolean) => void;
    onCancel: () => void;
    onReload: () => void;
    onSaved: (record: api.DirectoryRecord) => void;
    /** PO6-D (one Save per form): another part of the same record that is saved with the same Save, before the directory fields. */
    extra?: DirectoryExtra;
};
/**
 * PO6-D form action standard (docs/design/form-actions-standard.md): "Aynı kaydın iki bölümü tek Kaydet ile birlikte kaydedilir". The part is shown
 * inside this form above the one action bar. `check` validates it and marks its own fields (nothing is sent while either part is wrong); `save` sends it
 * when it changed and says the record version it left (both parts share the record's version), or null when it sent nothing. A refused or failed
 * part shows its own message and stops the save; the directory fields are then not sent.
 */
export type DirectoryExtra = {
    node: ReactNode;
    check: () => boolean;
    save: () => Promise<{ ok: true; version: number | null } | { ok: false }>;
};
export function DirectoryEditor({ target, language, csrf, onDirty, onSaving, onCancel, onReload, onSaved, extra }: Props) {
    const initial = target.record;
    // The record version after a save of the extra part (the directory save must name it, or the server answers version_conflict).
    const knownVersion = useRef<number | null>(null);
    const [code, setCode] = useState(initial?.code ?? '');
    const [name, setName] = useState(initial?.name ?? '');
    const [kind, setKind] = useState('');
    const [companyId, setCompanyId] = useState('');
    const [choices, setChoices] = useState<api.Page<api.Company> | null>(null);
    const [searchText, setSearchText] = useState('');
    const [search, setSearch] = useState('');
    const [chosen, setChosen] = useState('');
    const [choiceAttempt, setChoiceAttempt] = useState(0);
    const [choiceError, setChoiceError] = useState(false);
    const [errors, setErrors] = useState<Record<string, string[]>>({});
    const [submitAttempt, setSubmitAttempt] = useState(0);
    const [failure, setFailure] = useState<api.ApiError | null>(null);
    const [saving, setSaving] = useState(false);
    const [uncertain, setUncertain] = useState(false);
    const busy = useRef(false);
    const command = useRef({ key: '', payload: '' });
    const abort = useRef<AbortController | null>(null);
    const heading = useRef<HTMLHeadingElement>(null);
    const t = editorCopy[language];
    const choice = choiceCopy[language];
    const vesselCreate = target.resource === 'vessels' && !initial;
    useEffect(() => { const previous = document.activeElement as HTMLElement | null; heading.current?.focus(); return () => { abort.current?.abort(); if (previous?.isConnected)
        previous.focus(); }; }, []);
    useEffect(() => {
        if (!vesselCreate)
            return;
        const controller = new AbortController();
        let active = true;
        // The company directory searches on the server; the last list stays until the next one is there.
        api.companies(0, controller.signal, search).then(data => { if (active) {
            setChoices(data);
            setChoiceError(false);
        } }).catch(() => { if (active)
            setChoiceError(true); });
        return () => { active = false; controller.abort(); };
    }, [vesselCreate, search, choiceAttempt]);
    useEffect(() => { const timer = setTimeout(() => setSearch(searchText.trim()), 300); return () => clearTimeout(timer); }, [searchText]);
    function change(field: string, value: string) {
        if (saving || uncertain)
            return;
        if (field === 'code')
            setCode(value);
        if (field === 'name')
            setName(value);
        if (field === 'kind')
            setKind(value);
        if (field === 'companyId')
            setCompanyId(value);
        setErrors(current => ({ ...current, [field]: [] }));
        setFailure(null);
        onDirty(true);
    }
    async function submit(event: FormEvent) {
        event.preventDefault();
        if (busy.current)
            return;
        const fields: Record<string, string[]> = {};
        for (const [field, value, max] of [['code', code, 64], ['name', name, 200]] as const) {
            if (!value.trim())
                fields[field] = ['required'];
            else if (value.length > max || Array.from(value).some(c => c.charCodeAt(0) < 32 || (c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159)))
                fields[field] = ['invalid'];
        }
        if (vesselCreate && !kind)
            fields.kind = ['required'];
        if (vesselCreate && !companyId)
            fields.companyId = ['required'];
        setErrors(fields);
        // Both parts are checked before anything is sent, so that every wrong field is named at once.
        const extraValid = extra ? extra.check() : true;
        if (Object.keys(fields).length) {
            // DEV-025 / 65.03 paragraph 167: focus the error summary; each entry links to its field.
            setSubmitAttempt(n => n + 1);
            return;
        }
        if (!extraValid)
            return;
        busy.current = true;
        onDirty(true);
        setSaving(true);
        onSaving(true);
        setFailure(null);
        const controller = new AbortController();
        abort.current = controller;
        const timeout = setTimeout(() => controller.abort(), 15000);
        let navigationFrozen = false;
        try {
            if (extra) {
                const step = await extra.save();
                if (!step.ok)
                    return;
                if (step.version !== null)
                    knownVersion.current = step.version;
            }
            // The version left by the extra part counts only while it is newer than the loaded record: after "reload latest" the record is newer and wins.
            const version = knownVersion.current !== null && (initial?.version ?? -1) < knownVersion.current ? knownVersion.current : initial?.version;
            // Only the other part changed: it is saved and the directory fields need no second command.
            if (initial && extra && code.trim() === initial.code && name.trim() === initial.name) {
                onDirty(false);
                onSaved({ ...initial, version: version ?? initial.version });
                return;
            }
            const body = vesselCreate ? { code: code.trim(), name: name.trim(), kind: kind as 'Ship' | 'Tug', companyId } :
                { code: code.trim(), name: name.trim(), ...(initial ? { expectedVersion: version } : {}) };
            const payload = JSON.stringify(body);
            if (!command.current.key || command.current.payload !== payload)
                command.current = { key: crypto.randomUUID(), payload };
            const record = await api.saveDirectory(target.resource, initial?.id, body, csrf, command.current.key, controller.signal);
            onDirty(false);
            onSaved(record);
        }
        catch (error) {
            const failure = error instanceof api.ApiError ? error : new api.ApiError(0);
            setFailure(failure);
            setErrors(failure.errors);
            if (Object.values(failure.errors ?? {}).some(list => list?.length))
                setSubmitAttempt(n => n + 1);
            // A failed response or transport can follow a committed transaction. Retry keeps key and payload.
            setUncertain(failure.status === 0 || failure.status >= 500);
            navigationFrozen = failure.status === 0 || failure.status >= 500;
        }
        finally {
            clearTimeout(timeout);
            busy.current = false;
            setSaving(false);
            onSaving(navigationFrozen);
        }
    }
    const errorText = failure?.code === 'version_conflict' ? t.conflict : failure?.code === 'duplicate_code' ? t.duplicate :
        failure?.status === 401 || failure?.status === 403 ? t.forbidden : uncertain ? t.uncertain : t.failed;
    const fieldError = (field: string) => errors[field]?.length ? <span id={`dir-${field}-error`} className="field-error">{errors[field][0] === 'required' ? t.required : t.invalid}</span> : null;
    const fieldLabels: Record<string, string> = { code: t.code, name: t.name, kind: t.kind, companyId: t.company };
    const summary = Object.entries(errors).filter(([field, list]) => list?.length && fieldLabels[field])
        .map(([field, list]) => ({ fieldId: `dir-${field}`, label: fieldLabels[field], message: list[0] === 'required' ? t.required : t.invalid }));
    const described = (field: string, ...more: string[]) => [errors[field]?.length ? `dir-${field}-error` : '', ...more].filter(Boolean).join(' ') || undefined;
    const choiceNote = !choices ? choiceError ? null : t.loading : choices.items.length === 0 ? search ? choice.noMatch : choice.empty : choices.hasMore ? choice.more : null;
    return <section className="directory-editor" aria-labelledby="editor-heading">
    <form className="form-sheet form-sheet--card" noValidate aria-label={localizedText(language, "pairs.m_097dbb5a6d51f871")} onSubmit={e => void submit(e)} aria-busy={saving}>
      <h2 id="editor-heading" ref={heading} tabIndex={-1}>{initial ? t.edit : t.create}</h2>
      <p className="technical-note">{t.requiredNote}</p>
      <FormErrorSummary title={t.errorSummary} errors={summary} attempt={submitAttempt}/>
      <RecordFormSection columns fieldset disabled={saving || uncertain}>
        <EnterpriseField label={t.code} required size="short" htmlFor="dir-code"><input id="dir-code" value={code} maxLength={64} required aria-invalid={!!errors.code?.length} aria-describedby={described('code')} onChange={e => change('code', e.target.value)}/>{fieldError('code')}</EnterpriseField>
        <EnterpriseField label={t.name} required htmlFor="dir-name"><input id="dir-name" value={name} maxLength={200} required aria-invalid={!!errors.name?.length} aria-describedby={described('name')} onChange={e => change('name', e.target.value)}/>{fieldError('name')}</EnterpriseField>
        {vesselCreate && <>
          <EnterpriseField label={t.kind} required size="short" htmlFor="dir-kind"><select id="dir-kind" required value={kind} aria-invalid={!!errors.kind?.length} aria-describedby={described('kind')} onChange={e => change('kind', e.target.value)}><option value="">{t.choose}</option><option value="Ship">{t.ship}</option><option value="Tug">{t.tug}</option></select>{fieldError('kind')}</EnterpriseField>
          <EnterpriseField label={t.company} required htmlFor="dir-companyId">
            <input type="search" maxLength={100} aria-label={fill(choice.search, { field: t.company })} placeholder={fill(choice.search, { field: t.company })} value={searchText} onChange={e => setSearchText(e.target.value)}/>
            <select id="dir-companyId" required value={companyId} aria-invalid={!!errors.companyId?.length} aria-describedby={described('companyId', choiceNote ? 'dir-companyId-note' : '')}
              onChange={e => { const next = choices?.items.find(c => c.id === e.target.value); setChosen(next ? `${next.code} · ${next.name}` : ''); change('companyId', e.target.value); }}>
              <option value="">{t.choose}</option>{companyId && !choices?.items.some(c => c.id === companyId) && <option value={companyId}>{chosen}</option>}{choices?.items.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select>
            {choiceNote && <small id="dir-companyId-note" role="status">{choiceNote}</small>}
            {choiceError && <div role="alert"><p>{choice.failed}</p><Button type="button" variant="outline" size="sm" onClick={() => { setChoiceError(false); setChoiceAttempt(v => v + 1); }}>{t.reloadCompanies}</Button></div>}
            {fieldError('companyId')}</EnterpriseField>
        </>}
      </RecordFormSection>
      {initial && 'kind' in initial && <RecordFacts className="record-facts--inline" groups={[{ items: [{ key: 'kind', label: t.kind, value: initial.kind === 'Ship' ? t.ship : t.tug }] }]}><p className="technical-note">{t.immutable}</p></RecordFacts>}
      {extra?.node}
      {failure && <div role="alert"><p>{errorText}</p>{failure.correlationId && <p>{t.reference}: <SystemValue value={failure.correlationId}/></p>}{failure.code === 'version_conflict' && <Button variant="outline" onClick={onReload}>{t.reload}</Button>}</div>}
      <RecordFormActions sticky language={language} label={localizedText(language, "pairs.m_ae1f2ff34e96c6a8")} start={<Button type="button" variant="outline" disabled={saving} onClick={onCancel}>{t.cancel}</Button>}
        submit={<Button type="submit" disabled={saving || failure?.code === 'version_conflict'}>{saving ? t.saving : uncertain ? t.retry : t.save}</Button>}/>
    </form>
    {target.resource === 'companies' && initial && <LegalEntitySummary companyId={initial.id} language={language}/>}
  </section>;
}
