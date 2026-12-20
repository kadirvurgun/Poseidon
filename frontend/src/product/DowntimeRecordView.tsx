import { sourceText, localizedTuple, localizedCopy } from "../i18n/messages";
import { ticksToMinutes } from './ship-operations-ledger-api';
import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useState } from 'react';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns';
import type { DowntimeOriginContext, DowntimeOriginPin, DowntimeHistory, DowntimePage, DowntimeRecord } from './downtime-api';
import { factValue } from './RecordReferences';
import { downtimeValue } from './downtime-value';
import { RecordFacts } from '../components/patterns';
import { downtimeCodeLabel, downtimeFactLabel, downtimeFieldInfo, downtimeGroups, downtimeSchema } from './downtime-fields';
import { DateTimeText } from '../components/DateTimeText';
import { defectCodeLabel } from './defect-fields';
import { workOrderOption } from './work-order-copy';
import { SystemValue } from '../components/CodeLabel';
// Exact minutes of the recorded interval (lossless from ticks); never the declared source minutes.
const ledgerCopy = localizedCopy('ShipOperationsLedgerPanel_tsx_copy'), lifecycleCopy = localizedCopy('ShipOpsLifecyclePanel_tsx_copy');
const sourceLabel = (kind: DowntimeOriginPin['kind'], en: boolean) => kind === 'Defect' ? (localizedText(en, "pairs.m_5a545c0743bf17ab")) : kind === 'WorkOrder' ? (localizedText(en, "pairs.m_9654434147f84cde")) : (localizedText(en, "pairs.m_21eb6ede9f2b37f9"));
const blockerLabel = (code: string, en: boolean) => ({ REVIEW_REQUIRED: localizedText(en, "pairs.m_33ca4856970bc649"), LOSS_OF_HIRE_ASSESSMENT_UNAVAILABLE: localizedText(en, "pairs.m_a9c1d9016a9ce9c1"), VERIFIED_CLOSURE_UNAVAILABLE: localizedText(en, "pairs.m_b07808047dabf912") } as Record<string, string>)[code] ?? (localizedText(en, "pairs.m_7ec6b15aa4eb7f7c")) + code;
// The facts of the source record in the words of that record: a defect by its criticality, a work order by its type, priority and stage.
const originValue = (key: string, value: string, language: AppLocale) => key === 'criticality' ? defectCodeLabel(value, language === 'en') : factValue(key, workOrderOption(key, value, language));
export function DowntimeSourceSummary({ value, language }: {
    value: DowntimeRecord;
    language: AppLocale;
}) {
    const en = language === 'en', type = value.fields.downtime_type, flag = value.fields.loss_of_hire_flag, interval = value.engineeringInterval;
    return <section className="downtime-source" aria-label={localizedText(en, "pairs.m_f3dd1000b482b11c")}><div className="downtime-status"><Badge tone="neutral">{localizedText(en, "pairs.m_6f7b0af9992cd6bf")}</Badge><Badge tone="warning">{localizedText(en, "pairs.m_6edb7d9a4aca3fd7")}</Badge><Badge tone="neutral">{value.currentRevision ? (localizedText(en, "pairs.m_1a3d3c3350a777f0")) : (localizedText(en, "pairs.m_ff547086f1eac9a3"))}</Badge></div><p>{type.state === 'Known' ? downtimeCodeLabel(type.value!, en) : downtimeFactLabel(type.state, en)} · r{value.revision} · <DateTimeText value={value.savedAt}/></p>
 <dl className="downtime-summary-grid"><div><dt>{localizedText(en, "pairs.m_51771f089050bd76")}</dt><dd>{flag.state === 'Known' ? downtimeCodeLabel(flag.value!, en) : downtimeFactLabel(flag.state, en)}</dd></div><div><dt>{localizedText(en, "pairs.m_7884f6ae0f04a382")}</dt><dd>{value.fields.closure_state.state === 'Known' ? lifecycleCopy[language].states[value.lifecycle.state] : localizedText(en, "pairs.m_3fb1b1bfbc2adcb7")}</dd></div><div><dt>{localizedText(en, "pairs.m_d40cafe20b56da0d")}</dt><dd>{value.fields.duration_minutes.state === 'Known' ? value.fields.duration_minutes.value : downtimeFactLabel(value.fields.duration_minutes.state, en)}</dd></div><div><dt>{localizedText(en, "pairs.m_4b6f66735448a657")}</dt><dd>{interval.state === 'KNOWN' ? interval.elapsedTicks + ' tick · ' + ledgerCopy[language].minutes.replace('{{value}}', ticksToMinutes(interval.elapsedTicks!)) : (localizedText(en, "pairs.m_3eba0a5fd7fb1500"))}</dd></div></dl>
 <p className="downtime-hint">{localizedText(en, "pairs.m_77510b4e74a04170")}</p>
 <details><summary>{localizedText(en, "pairs.m_acaca6ac79bc7f42")}</summary><p>{value.id} / {value.revision} / {value.version} · {value.provenance}</p><SystemValue value={value.hash}/><p><SystemValue value={value.sourceVersion}/></p><dl className="downtime-summary-grid">{downtimeFieldInfo().map(field => <div key={field.key}><dt>{localizedLabel(field, en)}</dt><dd>{value.fields[field.key].state === 'Known' ? downtimeValue(field.key, value.fields[field.key].value!, en) : downtimeFactLabel(value.fields[field.key].state, en)}</dd></div>)}</dl>{value.origin && <p>{sourceLabel(value.origin.kind, en)}: {value.origin.id} / {value.origin.revision} / {value.origin.version}<br /><SystemValue value={value.origin.hash}/><br /><SystemValue value={value.origin.sourceVersion}/></p>}</details><details><summary>{localizedText(en, "pairs.m_f3756323508b1048")}</summary><ul>{value.blockers.map(code => <li key={code}>{blockerLabel(code, en)}</li>)}</ul></details></section>;
}
export function DowntimeOriginAside({ value, retained, issue, language, onNavigate }: {
    value?: DowntimeOriginContext;
    retained?: DowntimeOriginPin | null;
    issue?: 'stale' | 'unavailable';
    language: AppLocale;
    onNavigate: (href: string) => void;
}) {
    const en = language === 'en';
    return <aside className="downtime-origin-context" aria-label={localizedText(en, "pairs.m_640fb6bd5385f1ce")}><h2>{localizedText(en, "pairs.m_03afceff561c3aaf")}</h2>{value ? <><p>{sourceLabel(value.pin.kind, en)} · r{value.pin.revision} · {value.current ? (localizedText(en, "pairs.m_ff36f72ef414d549")) : (localizedText(en, "pairs.m_6d82c7ea7dd77d06"))}</p><p className="downtime-hint">{localizedText(en, "pairs.m_56c7635afd2a157c")}</p><dl className="downtime-summary-grid">{value.fields.map(field => <div key={field.key}><dt>{originFieldLabel(field.key, en)}</dt><dd>{field.value.state === 'Known' ? originValue(field.key, field.value.value!, language) : downtimeFactLabel(field.value.state, en)}</dd></div>)}</dl><details><summary>{localizedText(en, "pairs.m_8b4cebaf459dcf53")}</summary><p>{value.pin.id} / {value.pin.revision} / {value.pin.version}</p><SystemValue value={value.pin.hash}/><p>{value.provenance} · <DateTimeText value={value.savedAt}/></p><Button variant="outline" onClick={() => onNavigate(value.href)}>{localizedText(en, "pairs.m_a28cf990e95c2dfa")}</Button></details></> : <p role={issue ? 'alert' : 'status'}>{issue === 'stale' ? (localizedText(en, "pairs.m_b41d5a8921949f3c")) : (localizedText(en, "pairs.m_085ca88463d6a77a"))}</p>}{retained && !value && <details><summary>{localizedText(en, "pairs.m_a19b45037b87be5f")}</summary><p>{sourceLabel(retained.kind, en)}: {retained.id} / {retained.revision} / {retained.version}</p><SystemValue value={retained.hash}/><br /><SystemValue value={retained.sourceVersion}/></details>}</aside>;
}
function originFieldLabel(key: string, en: boolean) {
    const labels: Record<string, [
        string,
        string
    ]> = { record_datetime: [sourceText("en", "pairs.m_2ed72dbf1f367b17"), sourceText("tr", "pairs.m_2ed72dbf1f367b17")], criticality: [sourceText("en", "pairs.m_442bb3be7a6d4b52"), sourceText("tr", "pairs.m_442bb3be7a6d4b52")], failure_consequence: [sourceText("en", "pairs.m_2c1e086b454d429b"), sourceText("tr", "pairs.m_2c1e086b454d429b")], restriction: [sourceText("en", "pairs.m_e38c32b7651af4ed"), sourceText("tr", "pairs.m_e38c32b7651af4ed")], temporary_measure: [sourceText("en", "pairs.m_b398ece81ee52515"), sourceText("tr", "pairs.m_b398ece81ee52515")], work_order_type: [sourceText("en", "pairs.m_3add116e33ab9703"), sourceText("tr", "pairs.m_3add116e33ab9703")], priority: [sourceText("en", "pairs.m_24e0f41d01eeed37"), sourceText("tr", "pairs.m_24e0f41d01eeed37")], planned_start: [sourceText("en", "pairs.m_30d2e6e7628a2599"), sourceText("tr", "pairs.m_30d2e6e7628a2599")], planned_finish: [sourceText("en", "pairs.m_447a8901aa5d298b"), sourceText("tr", "pairs.m_447a8901aa5d298b")], work_done: [sourceText("en", "pairs.m_eccf24d8c9e33351"), sourceText("tr", "pairs.m_eccf24d8c9e33351")], findings: [sourceText("en", "pairs.m_515d575bb23c0ba2"), sourceText("tr", "pairs.m_515d575bb23c0ba2")], defects: [sourceText("en", "pairs.m_bb40a7e360c1f02e"), sourceText("tr", "pairs.m_bb40a7e360c1f02e")], alarms: [sourceText("en", "pairs.m_5ec9abecca4ad0be"), sourceText("tr", "pairs.m_5ec9abecca4ad0be")], handover_note: [sourceText("en", "pairs.m_e51c373fb9df709c"), sourceText("tr", "pairs.m_e51c373fb9df709c")], defect_no: [sourceText("en", "pairs.m_4efd84c874659c1a"), sourceText("tr", "pairs.m_4efd84c874659c1a")], title: [sourceText("en", "pairs.m_fa3e5e76e1977a4f"), sourceText("tr", "pairs.m_fa3e5e76e1977a4f")], description: [sourceText("en", "pairs.m_5d3b4a139cd37eae"), sourceText("tr", "pairs.m_5d3b4a139cd37eae")], defect_description: [sourceText("en", "pairs.m_eb012dd6862ebbd8"), sourceText("tr", "pairs.m_eb012dd6862ebbd8")], detected_at: [sourceText("en", "pairs.m_fbd2c5c5338ad14d"), sourceText("tr", "pairs.m_fbd2c5c5338ad14d")], reported_date: [sourceText("en", "pairs.m_43acdc983e356ec8"), sourceText("tr", "pairs.m_43acdc983e356ec8")], work_order_no: [sourceText("en", "pairs.m_e354d090e981aa67"), sourceText("tr", "pairs.m_e354d090e981aa67")], execution_stage: [sourceText("en", "pairs.m_8f7eaa808f9001d5"), sourceText("tr", "pairs.m_8f7eaa808f9001d5")], actual_start: [sourceText("en", "pairs.m_da2f74383eba6581"), sourceText("tr", "pairs.m_da2f74383eba6581")], actual_finish: [sourceText("en", "pairs.m_0f859f41d6490030"), sourceText("tr", "pairs.m_0f859f41d6490030")], log_date: [sourceText("en", "pairs.m_a22354f180a0f486"), sourceText("tr", "pairs.m_a22354f180a0f486")], watch_period: [sourceText("en", "pairs.m_302b2d24e89b8df4"), sourceText("tr", "pairs.m_302b2d24e89b8df4")], abnormality: [sourceText("en", "pairs.m_ec49e10abb1c76d3"), sourceText("tr", "pairs.m_ec49e10abb1c76d3")], abnormalities: [sourceText("en", "pairs.m_524344fe6f695d44"), sourceText("tr", "pairs.m_524344fe6f695d44")], operational_restriction: [sourceText("en", "pairs.m_cb9e099f2c6be375"), sourceText("tr", "pairs.m_cb9e099f2c6be375")] };
    return localizedTuple(labels[key], en, 0) ?? key;
}
// Every entered field of the record, to read. A field nobody entered or knows stays marked so.
export function DowntimeRecordFacts({ value, language }: { value: DowntimeRecord; language: AppLocale }) {
    const en = language === 'en';
    // The same sections and columns as the form; a narrative takes the full row in both.
    const full = (key: string) => downtimeSchema().find(field => field.key === key)?.type === 'Narrative';
    return <RecordFacts data-record={value.id} groups={downtimeGroups.map(group => ({ key: group.en, title: localizedLabel(group, en), items: group.fields.map(field => { const fact = value.fields[field.key];
        return { key: field.key, label: localizedLabel(field, en), size: full(field.key) ? 'full' as const : undefined, value: fact.state !== 'Known' ? downtimeFactLabel(fact.state, en) : downtimeValue(field.key, fact.value!, en) }; }) }))}/>;
}
export function DowntimeRecordList({ page, offset, language, onOffset, onOpen }: {
    page: DowntimePage;
    offset: number;
    language: AppLocale;
    onOffset: (value: number) => void;
    onOpen: (id: string) => void;
}) {
    const en = language === 'en', [filter, setFilter] = useState(''), items = page.items.filter(record => !filter || record.fields.cause.value?.toLocaleLowerCase(language).includes(filter.toLocaleLowerCase(language)));
    return <section aria-label={localizedText(en, "pairs.m_bb645689944d9e16")}><h2>{localizedText(en, "pairs.m_a0c9b412f34e15b1")}</h2><EnterpriseToolbar><label>{localizedText(en, "pairs.m_59f7ce17ebcd3612")}<input type="search" value={filter} onChange={event => setFilter(event.target.value)}/></label><p className="downtime-hint">{localizedText(en, "pairs.m_0c7e0f6a9d1d1cc0")}</p></EnterpriseToolbar>{!page.items.length ? <p>{localizedText(en, "pairs.m_cb3e179286d4cfa0")}</p> : !items.length ? <p>{localizedText(en, "pairs.m_1c5341334d9aa4fa")}</p> : <ul className="downtime-records">{items.map(record => <li key={record.id}><Button variant="outline" onClick={() => onOpen(record.id)}>{record.fields.downtime_type.state === 'Known' ? downtimeCodeLabel(record.fields.downtime_type.value!, en) : (localizedText(en, "pairs.m_7da03cd2977144a1"))} · r{record.revision}</Button><DowntimeSourceSummary value={record} language={language}/></li>)}</ul>}<EnterprisePagination label={localizedText(en, "pairs.m_d4022f8458ddc97f")} previous={localizedText(en, "pairs.m_4935c0022d8aa09c")} next={localizedText(en, "pairs.m_408fc41e575d1974")} previousDisabled={!offset} nextDisabled={!page.hasMore || offset >= 100000} onPrevious={() => { setFilter(''); onOffset(Math.max(0, offset - 25)); }} onNext={() => { setFilter(''); onOffset(offset + 25); }}/></section>;
}
export function DowntimeRecordHistory({ value, offset, disabled, language, onOffset }: {
    value: DowntimeHistory;
    offset: number;
    disabled: boolean;
    language: AppLocale;
    onOffset: (value: number) => void;
}) { const en = language === 'en'; return <section aria-label={localizedText(en, "pairs.m_872b15672bdb5a7a")}><h2>{localizedText(en, "pairs.m_d1c06f2335fcdcea")}</h2><p>{localizedText(en, "pairs.m_4e0b075a60516a91")}</p>{!value.items.length && <p>{localizedText(en, "pairs.m_722c14de890f0967")}</p>}{value.items.map(record => <details key={record.revision}><summary>r{record.revision} · <DateTimeText value={record.savedAt}/></summary><DowntimeSourceSummary value={record} language={language}/></details>)}<EnterprisePagination label={localizedText(en, "pairs.m_9204e77de7e3a3ce")} previous={localizedText(en, "pairs.m_79ebddaec7d89db0")} next={localizedText(en, "pairs.m_a41fcf745e74b43d")} previousDisabled={!offset || disabled} nextDisabled={!value.hasMore || disabled || offset >= 100000} onPrevious={() => onOffset(Math.max(0, offset - 25))} onNext={() => onOffset(offset + 25)}/></section>; }
