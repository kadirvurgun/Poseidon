import { localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import type { ReactNode } from 'react';
import { FileText, Pencil } from 'lucide-react';
import { Badge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import { RecordFacts } from '../components/patterns';
import type { TugRequest } from './tug-api';
import { tugLabel } from './tug-labels';
import { tugJobStateLabel } from './TugJobLifecycle';
import { useTugNames } from './tug-names';
import './tug-request-summary.css';
import { DateTimeText } from '../components/DateTimeText';
import { parseInstant } from '../lib/datetime';
function Field({ label, children }: {
    label: string;
    children: ReactNode;
}) {
    return <div><dt>{label}</dt><dd>{children}</dd></div>;
}
export function TugRequestSummary({ record, language, editing, onEdit }: {
    record: TugRequest;
    language: AppLocale;
    editing: boolean;
    onEdit?: () => void;
}) {
    const en = language === 'en', names = useTugNames(), i = record.inputs, label = (code: string) => tugLabel(code, language);
    const unknown = localizedText(en, "pairs.m_a5a7675bd7000dbd");
    const value = (raw: string | number | null) => raw === null ? unknown : raw;
    const choice = (raw: string | null) => raw === null ? unknown : label(raw);
    // U-04: local time with the zone written out; an empty or placeholder (1970) time reads as unknown.
    const date = (raw: string | null) => parseInstant(raw) ? <DateTimeText value={raw} language={language}/> : unknown;
    return <section className="tug-request-summary" aria-label={localizedText(en, "pairs.m_4edde3f86c681c86")}>
    <div className="tug-request-heading"><div><div><Badge>{tugJobStateLabel(record.state, language)} · r{record.revision}</Badge><Badge tone={['Critical', 'Emergency'].includes(i.priority ?? '') ? 'danger' : i.priority === 'High' ? 'warning' : 'neutral'}>{choice(i.priority)}</Badge></div><h2>{record.jobNumber}</h2><p>{choice(i.jobType)} · {label(record.provenance)}</p></div>
      {!editing && onEdit && <Button onClick={onEdit}><Pencil />{localizedText(en, "pairs.m_2a8233db25e97857")}</Button>}
    </div>
    <div className="tug-request-completeness"><FileText aria-hidden="true"/><div><strong>{localizedText(en, "pairs.m_ea523cc93b670c41")}</strong><p>{record.missing.length > 0
            ? `${localizedText(en, "pairs.m_d74de8c6e1157488")}: ${record.missing.map(label).join(', ')}`
            : (localizedText(en, "pairs.m_edcfa5dba8ac4340"))}</p></div></div>
    {!editing && <RecordFacts groups={[
      { title: localizedText(en, "pairs.m_8ce5bfa631e795c0"), items: [
        { label: localizedText(en, "pairs.m_135f6f7818069194"), value: value(i.assistedVessel) }, { label: localizedText(en, "pairs.m_192d393830307582"), value: value(i.assistedVesselImo) }, { label: localizedText(en, "pairs.m_aef3f92b82b79438"), value: value(i.customerRef) },
        { label: localizedText(en, "pairs.m_b556ace00c560a04"), value: choice(i.requestSource) }, { label: localizedText(en, "pairs.m_b78923f06c7bfa5d"), value: i.requestOwner === null ? unknown : names.role(i.requestOwner) }, { label: localizedText(en, "pairs.m_4936290c1e33377c"), value: choice(i.jobType) }] },
      { title: localizedText(en, "pairs.m_5d8280b3de1f7158"), items: [
        { label: localizedText(en, "pairs.m_edf9d6a77e66393c"), value: date(i.requestedStart), rowStart: true }, { label: localizedText(en, "pairs.m_5fcfa29b787b558b"), value: date(i.requestedEnd) },
        { label: localizedText(en, "pairs.m_6c454ca04f132394"), value: value(i.operationArea), rowStart: true }, { label: localizedText(en, "pairs.m_5ef40c52d6c3bc7a"), value: value(i.pickupPoint) }, { label: localizedText(en, "pairs.m_a5633b4fdbdc5ef0"), value: value(i.destinationPoint) }] },
      { title: localizedText(en, "pairs.m_6412a72ecbdf54dd"), items: [
        { label: localizedText(en, "pairs.m_5ad2709e01f66db5"), value: value(i.requiredBollardPull) }, { label: localizedText(en, "pairs.m_f65b450b39dd7b33"), value: value(i.requiredTugCount) },
        { label: localizedText(en, "pairs.m_ace74de96d335c55"), value: value(i.specialRequirements), size: 'full' }, { label: localizedText(en, "pairs.m_0fb9c90ba8619153"), value: value(i.notes), size: 'full' }] },
    ]}><p className="form-section__description">{localizedText(en, "pairs.m_5adadcd9d4d5402c")}</p></RecordFacts>}
    <details className="tug-request-lineage"><summary>{localizedText(en, "pairs.m_34431f266f301e14")}</summary><dl>
      <Field label={localizedText(en, "pairs.m_6e5e129473b4ca08")}>{record.id}</Field><Field label={localizedText(en, "pairs.m_084ab5b9b7688319")}>{record.sourceVersion}</Field><Field label={localizedText(en, "pairs.m_eab2f86466058965")}>{date(record.savedAt)}</Field>
    </dl></details>
  </section>;
}
