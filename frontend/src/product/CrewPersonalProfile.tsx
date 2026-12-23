import { sourceText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useEffect, useRef, useState } from 'react';
import { ApiError, request } from './api';
import { RecordFormActions } from '../components/patterns';
import { Button } from '../components/ui/button';
import { businessProblemMessage, isVersionConflict } from './request-problem';
// Authored consumer contract; generated parity is deferred with the larger gate.
const fields = [
    ['nationality', sourceText("en", "pairs.m_772cc086671705f3"), sourceText("tr", "pairs.m_772cc086671705f3")], ['dateOfBirth', sourceText("en", "pairs.m_95f7dac1f70de34f"), sourceText("tr", "pairs.m_95f7dac1f70de34f")],
    ['passportNo', sourceText("en", "pairs.m_7b8e61edc3dab98b"), sourceText("tr", "pairs.m_7b8e61edc3dab98b")], ['passportExpiry', sourceText("en", "pairs.m_b75e06a48966d863"), sourceText("tr", "pairs.m_b75e06a48966d863")],
    ['seamanBookNo', sourceText("en", "pairs.m_addf989d619cf9d0"), sourceText("tr", "pairs.m_addf989d619cf9d0")], ['seamanBookExpiry', sourceText("en", "pairs.m_2c4714a7d2f3a857"), sourceText("tr", "pairs.m_2c4714a7d2f3a857")],
    ['companyStartDate', sourceText("en", "pairs.m_0952cbe751342642"), sourceText("tr", "pairs.m_0952cbe751342642")], ['seaServiceMonths', sourceText("en", "pairs.m_bda7719c9ff66c0c"), sourceText("tr", "pairs.m_bda7719c9ff66c0c")],
    ['tankerExperienceMonths', sourceText("en", "pairs.m_b27b476b5347a04e"), sourceText("tr", "pairs.m_b27b476b5347a04e")], ['vesselTypeExperience', sourceText("en", "pairs.m_f2cf38047cdd7498"), sourceText("tr", "pairs.m_f2cf38047cdd7498")],
    ['companyExperienceMonths', sourceText("en", "pairs.m_d0c1f89ff06b8377"), sourceText("tr", "pairs.m_d0c1f89ff06b8377")], ['emergencyContact', sourceText("en", "pairs.m_9b41ccca6f9dfb11"), sourceText("tr", "pairs.m_9b41ccca6f9dfb11")],
    ['preferredLanguage', sourceText("en", "pairs.m_0ef8be49224b6023"), sourceText("tr", "pairs.m_0ef8be49224b6023")], ['contactPhone', sourceText("en", "pairs.m_9591201e8a464c41"), sourceText("tr", "pairs.m_9591201e8a464c41")], ['email', sourceText("en", "pairs.m_b2881dde054d43fd"), sourceText("tr", "pairs.m_b2881dde054d43fd")],
    ['medicalExpiry', sourceText("en", "pairs.m_a29d4431c4e28e27"), sourceText("tr", "pairs.m_a29d4431c4e28e27")],
] as const;
export type PersonalData = Partial<Record<typeof fields[number][0], string | null>>;
export type PersonalProfile = {
    version: number | null;
    revision: number;
    policyVersion: string;
    purpose: string;
    data: PersonalData;
    readable: number[];
    writable: number[];
    storageState: string;
    options: {
        field: number;
        values: string[];
    }[];
};
type Attempt = {
    key: string;
    body: {
        baseVersion: number | null;
        policyVersion: string;
        purpose: string;
        fields: number[];
        data: PersonalData;
    };
};
export function CrewPersonalProfile({ vessel, assignment, csrf, language, onDirty }: {
    vessel: string;
    assignment: string;
    csrf: string;
    language: AppLocale;
    onDirty: (dirty: boolean) => void;
}) {
    const tr = language === 'tr';
    const [profile, setProfile] = useState<PersonalProfile | null>(null);
    const [changes, setChanges] = useState<PersonalData>({});
    const [state, setState] = useState<'loading' | 'ready' | 'denied' | 'unavailable' | 'saving' | 'uncertain' | 'conflict' | 'business'>('loading');
    const [refusal, setRefusal] = useState<string | null>(null);
    const [generation, setGeneration] = useState(0);
    const attempt = useRef<Attempt | null>(null);
    const inFlight = useRef(false);
    const active = useRef<AbortController | null>(null);
    const path = `vessels/${encodeURIComponent(vessel)}/crew/${encodeURIComponent(assignment)}/personal-profile`;
    const resetScope1 = [path, csrf, generation, onDirty] as const;
    const [previousScope1, setPreviousScope1] = useState(resetScope1);
    // Withdraw stale state in the same render that changes the request scope.
    if (!Object.is(previousScope1[0], path) || !Object.is(previousScope1[1], csrf) || !Object.is(previousScope1[2], generation) || !Object.is(previousScope1[3], onDirty)) {
        setPreviousScope1(resetScope1);
        setProfile(null);
        setChanges({});
        setState('loading');
    }
    useEffect(() => {
        const controller = new AbortController();
        active.current = controller;
        attempt.current = null;
        onDirty(false);
        request<PersonalProfile>(`${path}?purpose=crew-profile`, controller.signal).then(value => {
            if (!value || !value.data || !Array.isArray(value.readable) || !Array.isArray(value.writable) || !Array.isArray(value.options) ||
                [...value.readable, ...value.writable].some(f => !Number.isInteger(f) || f < 0 || f >= fields.length) || value.writable.some(f => !value.readable.includes(f)))
                throw new ApiError(502);
            if (!controller.signal.aborted) {
                setProfile(value);
                setState('ready');
            }
        }).catch(error => {
            if (!controller.signal.aborted)
                setState(error instanceof ApiError && [401, 403, 404].includes(error.status) ? 'denied' : 'unavailable');
        });
        return () => { controller.abort(); active.current?.abort(); };
    }, [path, csrf, generation, onDirty]);
    const save = async () => {
        if (!profile || inFlight.current)
            return;
        if (!attempt.current) {
            const changedFields = fields.flatMap(([key], i) => Object.hasOwn(changes, key) ? [i] : []);
            if (!changedFields.length)
                return;
            attempt.current = { key: crypto.randomUUID(), body: { baseVersion: profile.version, policyVersion: profile.policyVersion,
                    purpose: profile.purpose, fields: changedFields, data: { ...changes } } };
        }
        const frozen = attempt.current;
        const controller = new AbortController();
        active.current = controller;
        inFlight.current = true;
        setState('saving');
        const timer = setTimeout(() => controller.abort(), 15000);
        try {
            await request(path, controller.signal, { method: 'PUT', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': frozen.key }, body: JSON.stringify(frozen.body) });
            setChanges({});
            attempt.current = null;
            onDirty(false);
            setGeneration(v => v + 1);
        }
        catch (error) {
            if (error instanceof ApiError && [401, 403, 404].includes(error.status)) {
                setProfile(null);
                setChanges({});
                attempt.current = null;
                onDirty(false);
                setState('denied');
            }
            else
            {
                // UAT4: a 409 that is not a version conflict is a business refusal with its own sentence.
                const business = error instanceof ApiError && error.status === 409 && !isVersionConflict(error.status, error.code);
                setRefusal(business ? error.code : null);
                setState(business ? 'business' : error instanceof ApiError && error.status === 409 ? 'conflict' : 'uncertain');
            }
        }
        finally {
            clearTimeout(timer);
            inFlight.current = false;
        }
    };
    if (state === 'loading')
        return <p role="status">{tr ? 'Kişisel profil yükleniyor…' : 'Loading personal profile…'}</p>;
    if (!profile)
        return <p role="status">{state === 'denied' ? (tr ? 'Kişisel alan erişimi kapalı.' : 'Personal field access withheld.') : (tr ? 'Korumalı profil servisi kullanılamıyor.' : 'Protected profile service unavailable.')}</p>;
    const locked = ['saving', 'uncertain', 'conflict'].includes(state);
    return <section aria-label={tr ? 'Korumalı kişisel profil' : 'Protected personal profile'}><h2>{tr ? 'Kişisel profil · doğrulanmamış beyan' : 'Personal profile · unverified declaration'}</h2>
    <form onSubmit={event => { event.preventDefault(); void save(); }}><fieldset disabled={locked}>
      {fields.map(([key, en, turkish], i) => profile.readable.includes(i) && <label key={key}>{tr ? turkish : en}
        {profile.options.find(option => option.field === i) ? <select disabled={!profile.writable.includes(i)} value={changes[key] === undefined ? profile.data[key] ?? '' : changes[key] ?? ''} onChange={event => { setChanges(old => ({ ...old, [key]: event.target.value || null })); onDirty(true); }}><option value="">{tr ? 'Bilinmiyor' : 'Unknown'}</option>
          {profile.options.find(option => option.field === i)!.values.map(value => <option key={value}>{value}</option>)}</select> :
                <input type={['dateOfBirth', 'passportExpiry', 'seamanBookExpiry', 'companyStartDate', 'medicalExpiry'].includes(key) ? 'date' : 'text'} autoComplete="off" maxLength={4096} readOnly={!profile.writable.includes(i)} value={changes[key] === undefined ? profile.data[key] ?? '' : changes[key] ?? ''} onChange={event => { setChanges(old => ({ ...old, [key]: event.target.value || null })); onDirty(true); }}/>}
      </label>)}
    </fieldset>
    {state === 'uncertain' && <p role="alert">{tr ? 'Sonuç belirsiz. Aynı denemeyi tekrar sorgulayın.' : 'Outcome uncertain. Retry the same attempt.'}</p>}
    {state === 'business' && <p role="alert">{businessProblemMessage(refusal, language)}</p>}
    {state === 'conflict' && <p role="alert">{tr ? 'Sürüm çakışması. Girdiyi inceleyip güncel profili yükleyin.' : 'Version conflict. Review the input and reload the current profile.'}</p>}
    {/* UXF-10: the shared action row; Discard stands first, Save last. */}
    <RecordFormActions label={tr ? 'Korumalı kişisel profil' : 'Protected personal profile'} language={language}
      start={<Button variant="outline" disabled={state === 'saving' || state === 'uncertain'} type="button" onClick={() => { onDirty(false); setGeneration(v => v + 1); }}>{tr ? 'Vazgeç ve yeniden yükle' : 'Discard and reload'}</Button>}
      submit={<Button disabled={state === 'saving' || state === 'conflict' || !profile.writable.length || !Object.keys(changes).length} type="submit">{state === 'uncertain' ? (tr ? 'Aynı denemeyi tekrarla' : 'Retry same attempt') : (tr ? 'Beyanı kaydet' : 'Save declaration')}</Button>}/>
    </form></section>;
}
