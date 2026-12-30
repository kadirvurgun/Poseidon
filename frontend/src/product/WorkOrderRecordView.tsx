import { RecordFacts } from '../components/patterns';
import { localizedLabel, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { EnterprisePagination } from './EnterprisePatterns';
import type { WorkOrderPlanContext, WorkOrderPlanPin, WorkOrderHistory, WorkOrderRecord } from './work-order-api';
import { workOrderGroups, workOrderRows, workOrderSchema, workOrderCodeLabel, workOrderFactLabel, workOrderFieldInfo } from './work-order-fields';
import { factValue } from './RecordReferences';
import { workOrderBlockerLabel, workOrderOption } from './work-order-copy';
import { DateTimeText } from '../components/DateTimeText';
import { SystemValue } from '../components/CodeLabel';
import { presentTitle } from '../lib/synthetic-text';
import { AboutNote } from '../components/patterns/AboutNote'
export function WorkOrderSourceSummary({ value, language, beside = false }: {
    value: WorkOrderRecord;
    language: AppLocale;
    /** The facts of the record stand beside it: they are not said twice. */
    beside?: boolean;
}) {
    const en = language === 'en', phase = value.fields.execution_stage;
    return <section className="work-order-source enterprise-summary-stack" aria-label={localizedText(en, "pairs.m_f43a0a4d8ccef23e")}><div className="work-order-status"><Badge tone="neutral">{localizedText(en, "pairs.m_6f7b0af9992cd6bf")}</Badge><Badge tone="warning">{localizedText(en, "pairs.m_6edb7d9a4aca3fd7")}</Badge><Badge tone="neutral">{value.currentRevision ? (localizedText(en, "pairs.m_1a3d3c3350a777f0")) : (localizedText(en, "pairs.m_ff547086f1eac9a3"))}</Badge></div><p>r{value.revision} · <DateTimeText value={value.savedAt}/></p>
    <p>{localizedText(en, "pairs.m_e81e83068386a55c")}{phase.state === 'Known' ? workOrderCodeLabel(phase.value!, en) + (localizedText(en, "pairs.m_6c12608d1399f4ac")) : workOrderFactLabel(phase.state, en)}</p>
    {!beside && <dl className="work-order-summary-grid">{workOrderFieldInfo().filter(field => ['equipment_id', 'job_id', 'work_order_type', 'priority', 'criticality', 'assigned_to', 'due_date'].includes(field.key)).map(field => <div key={field.key}><dt>{localizedLabel(field, en)}</dt><dd>{value.fields[field.key].state === 'Known' ? factValue(field.key, workOrderOption(field.key, value.fields[field.key].value!, language)) : workOrderFactLabel(value.fields[field.key].state, en)}</dd></div>)}</dl>}
    <AboutNote><p>{localizedText(en, "pairs.m_d4ded3f8a1bec68c")}</p></AboutNote>
    <details><summary>{localizedText(en, "pairs.m_acaca6ac79bc7f42")}</summary><p>{value.id} / {value.revision} / {value.version} · {value.provenance}</p><SystemValue value={value.hash}/><p><SystemValue value={value.sourceVersion}/></p><dl className="work-order-summary-grid">{workOrderFieldInfo().map(field => <div key={field.key}><dt>{localizedLabel(field, en)}</dt><dd>{value.fields[field.key].state === 'Known' ? factValue(field.key, workOrderOption(field.key, value.fields[field.key].value!, language)) : workOrderFactLabel(value.fields[field.key].state, en)}</dd></div>)}</dl>{value.plan && <p>{localizedText(en, "pairs.m_a7baebb651ea8368")}: {value.plan.id} / {value.plan.revision} / {value.plan.version}<br /><SystemValue value={value.plan.hash}/><br /><SystemValue value={value.plan.sourceVersion}/></p>}</details>
    <details><summary>{localizedText(en, "pairs.m_f3756323508b1048")}</summary><ul>{value.blockers.map(code => <li key={code}>{workOrderBlockerLabel(code, en)}</li>)}</ul></details>
  </section>;
}
export function WorkOrderPlanAside({ value, retained, issue, language, onNavigate }: {
    value?: WorkOrderPlanContext;
    retained?: WorkOrderPlanPin | null;
    issue?: 'stale' | 'unavailable';
    language: AppLocale;
    onNavigate: (href: string) => void;
}) {
    const en = language === 'en';
    return <aside className="work-order-plan-context" aria-label={localizedText(en, "pairs.m_ab9741448c1d77ac")}><h2>{localizedText(en, "pairs.m_48675e18dff978b4")}</h2>{value ? <><p>{value.asset.code ?? '—'} · {presentTitle(value.asset.name) ?? (localizedText(en, "pairs.m_d86a85c4434a7368"))} · {localizedText(en, "pairs.m_aa8965b14ede67f9")}{value.pin.revision}</p><p className="work-order-hint">{localizedText(en, "pairs.m_b4e2b0955a14c155")}</p><details><summary>{localizedText(en, "pairs.m_ab81d359e05794cd")}</summary><dl className="work-order-summary-grid">{(['level', 'criticality', 'maker', 'model', 'location'] as const).map(key => <div key={key}><dt>{({ level: localizedText(en, "pairs.m_565ed7408ff7fbf5"), criticality: localizedText(en, "pairs.m_091fe1ec03e6eb2c"), maker: localizedText(en, "pairs.m_ab795242cd8f1169"), model: localizedText(en, "pairs.m_f900b2cb121f8415"), location: localizedText(en, "pairs.m_541dc83c56397469") })[key]}</dt><dd>{value.asset[key] ?? (localizedText(en, "pairs.m_ee32b29512abd890"))}</dd></div>)}</dl><p>{localizedText(en, "pairs.m_67f8140be9b17d0f")}{value.plan.assetRevision}</p><p>{value.pin.id} / {value.pin.revision} / {value.pin.version}</p><SystemValue value={value.pin.hash}/><p>{value.provenance} · <DateTimeText value={value.savedAt}/></p><Button variant="outline" onClick={() => onNavigate(value.href)}>{localizedText(en, "pairs.m_40aba9265669a3f4")}</Button></details></> : <p role={issue ? 'alert' : 'status'}>{issue === 'stale' ? (retained ? (localizedText(en, "pairs.m_6009c2200a275f24")) : (localizedText(en, "pairs.m_2efe1158ec0dbf37"))) : (localizedText(en, "pairs.m_af6398fa24e34753"))}</p>}{retained && !value && <details><summary>{localizedText(en, "pairs.m_3877edfc15b6c738")}</summary><p>{retained.id} / {retained.revision} / {retained.version}</p><SystemValue value={retained.hash}/><br /><SystemValue value={retained.sourceVersion}/></details>}</aside>;
}
// Every entered field of the record, to read. A field nobody entered or knows stays marked so.
export function WorkOrderRecordFacts({ value, language }: { value: WorkOrderRecord; language: AppLocale }) {
    const en = language === 'en';
    // The same sections and columns as the form; a narrative takes the full row in both.
    const full = (key: string) => workOrderSchema().find(field => field.key === key)?.type === 'Narrative';
    return <RecordFacts data-record={value.id} groups={workOrderGroups.map(group => ({ key: group.en, title: localizedLabel(group, en), items: workOrderRows(group.fields).map(field => { const fact = value.fields[field.key];
        return { key: field.key, label: localizedLabel(field, en), size: full(field.key) ? 'full' as const : undefined, rowStart: field.rowStart, value: fact.state !== 'Known' ? workOrderFactLabel(fact.state, en) : factValue(field.key, workOrderOption(field.key, fact.value!, language)) }; }) }))}/>;
}
export function WorkOrderRecordHistory({ value, offset, disabled, language, onOffset }: {
    value: WorkOrderHistory;
    offset: number;
    disabled: boolean;
    language: AppLocale;
    onOffset: (value: number) => void;
}) {
    const en = language === 'en';
    return <section aria-label={localizedText(en, "pairs.m_e57197451f015fc7")}><h2>{localizedText(en, "pairs.m_d1c06f2335fcdcea")}</h2><p>{localizedText(en, "pairs.m_1b9308f5ab86e2d3")}</p>{!value.items.length && <p>{localizedText(en, "pairs.m_722c14de890f0967")}</p>}{value.items.map(record => <details key={record.revision}><summary>r{record.revision} · <DateTimeText value={record.savedAt}/></summary><WorkOrderSourceSummary value={record} language={language}/></details>)}<EnterprisePagination label={localizedText(en, "pairs.m_1f4da3b6b9c30d83")} previous={localizedText(en, "pairs.m_79ebddaec7d89db0")} next={localizedText(en, "pairs.m_a41fcf745e74b43d")} previousDisabled={!offset || disabled} nextDisabled={!value.hasMore || disabled || offset >= 100000} onPrevious={() => onOffset(Math.max(0, offset - 25))} onNext={() => onOffset(offset + 25)}/></section>;
}
