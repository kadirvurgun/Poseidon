import { localizedCopy, localizedText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useMemo } from 'react';
import { CircleHelp, ClipboardList, Layers3, TriangleAlert } from 'lucide-react';
import { ScopeMetric } from './DirectoryOverview';
import type { Today, TodayViewState } from './today-api';
const copy = localizedCopy("TodayWorkspace_tsx_copy");
// DEV-023: under any non-Ready composition the item counters (total, attention, review) carry a caveat
// so a visible zero is never read as all clear (61.03 §33 / 55.01: page counters, not owner metrics).
// Empty is an authorized empty result (61.03 paragraph:1061) and gets its own note, not the partial one.
export function todayCounterNote(state: TodayViewState, language: AppLocale): string | undefined {
    const t = copy[language];
    return state === 'Ready' ? undefined : state === 'Empty' ? t.emptyCounters : t.partialCounters;
}
/** UAT-QA-031: "availability is not verification" explains the coverage counter; it is in the Today page's About note. */
export const todayAvailabilityNote = (language: AppLocale) => localizedText(language === 'en', "pairs.m_4e269ec06d16bb2d");
export function TodayOverview({ data, language }: {
    data: Today;
    language: AppLocale;
}) {
    const en = language === 'en';
    const counts = useMemo(() => ({ attention: data.cards.items.filter(c => c.priority === 'Attention').length,
        review: data.cards.items.filter(c => c.priority === 'Review').length, available: data.coverage.filter(c => c.status === 'Available').length }), [data]);
    const pageOnly = localizedText(en, "pairs.m_738a2f08cd443b4a");
    const caveat = todayCounterNote(data.viewState, language);
    const note = caveat ?? pageOnly;
    // DESIGN-02: the composition caveat is stated once in the visible notice above the cards; each counter keeps it as its
    // accessible text and its dashed UNKNOWN tone, so a zero is still never read or painted as all clear.
    const visible = caveat === undefined;
    // DESIGN-SHELL-20261205: counters of a non-Ready composition are shown as UNKNOWN (dashed), so a visible
    // zero is never painted as all clear; items that need a person are warning. No counter is ever success/green.
    const tone = (count: number) => data.viewState !== 'Ready' ? 'unknown' as const : count > 0 ? 'warning' as const : undefined;
    return <section className="enterprise-metrics enterprise-page-summary" aria-label={localizedText(en, "pairs.m_ea0a1686863d5709")}>
    <ScopeMetric title={localizedText(en, "pairs.m_0fbc6d3d6400b38f")} value={data.cards.items.length} note={note} noteVisible={visible} icon={ClipboardList} tone={data.viewState !== 'Ready' ? 'unknown' : undefined}/>
    <ScopeMetric title={localizedText(en, "pairs.m_e33d51673162a1ab")} value={counts.attention} note={note} noteVisible={visible} icon={TriangleAlert} tone={tone(counts.attention)}/>
    <ScopeMetric title={localizedText(en, "pairs.m_8c4a941699614abb")} value={counts.review} note={note} noteVisible={visible} icon={CircleHelp} tone={tone(counts.review)}/>
    <ScopeMetric title={localizedText(en, "pairs.m_20a864600d8d23eb")} value={`${counts.available} / ${data.coverage.length}`} note={todayAvailabilityNote(language)} noteVisible={false} icon={Layers3}/>
  </section>;
}
