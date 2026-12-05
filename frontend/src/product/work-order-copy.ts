import { sourceText, localizedTuple } from "../i18n/messages";
import { localizedText } from "../i18n/messages";
import type { Locale } from "../i18n";
import { codeName } from "./technical-details";
import { workOrderCodeLabel } from "./work-order-fields";
import { pmsCopy } from "./PmsPanels";
import { word } from "./technical-screens-view";
const copy: Record<string, [
    string,
    string
]> = {
    UNVERIFIED_DECLARATION: [sourceText("en", "pairs.m_c5dfbbabdd1ab7af"), sourceText("tr", "pairs.m_c5dfbbabdd1ab7af")], EXECUTION_STAGE_UNASSESSED: [sourceText("en", "pairs.m_bf36e85ccd3bfe15"), sourceText("tr", "pairs.m_bf36e85ccd3bfe15")], RELEASE_AUTHORITY_UNAVAILABLE: [sourceText("en", "pairs.m_296099290eb0730e"), sourceText("tr", "pairs.m_296099290eb0730e")], PERMIT_AND_RISK_NOT_AUTHORIZED: [sourceText("en", "pairs.m_3d053f04ade63393"), sourceText("tr", "pairs.m_3d053f04ade63393")], REQUIRED_EVIDENCE_POLICY_UNAVAILABLE: [sourceText("en", "pairs.m_e1db39f5fd88fcc2"), sourceText("tr", "pairs.m_e1db39f5fd88fcc2")], EVIDENCE_ADOPTION_UNAVAILABLE: [sourceText("en", "pairs.m_386b0bd6cfa9c6ba"), sourceText("tr", "pairs.m_386b0bd6cfa9c6ba")], HUMAN_VERIFICATION_NOT_RECORDED: [sourceText("en", "pairs.m_1a0d0fccd81d40f6"), sourceText("tr", "pairs.m_1a0d0fccd81d40f6")], VERIFICATION_AND_CLOSURE_UNAVAILABLE: [sourceText("en", "pairs.m_b71da6bc110a8554"), sourceText("tr", "pairs.m_b71da6bc110a8554")], OFFLINE_POLICY_UNAVAILABLE: [sourceText("en", "pairs.m_069a95cf2339a8af"), sourceText("tr", "pairs.m_069a95cf2339a8af")], SOURCE_POLICY_REVIEW_REQUIRED: [sourceText("en", "pairs.m_cb51b8de0e460113"), sourceText("tr", "pairs.m_cb51b8de0e460113")],
};
export const workOrderBlockerLabel = (code: string, en: boolean) => localizedTuple(copy[code], en, 0) ?? (code.startsWith('REQUIRED_') ? (localizedText(en, "pairs.m_0802d5802b63cffc")) + code.slice(9).toLowerCase().replaceAll('_', ' ') : code.startsWith('SOURCE_UNAVAILABLE_') ? (localizedText(en, "pairs.m_9c35318b95fdd2ce")) + code.slice(19).toLowerCase().replaceAll('_', ' ') : code.startsWith('CONDITIONAL_REQUIREMENT_UNRESOLVED_') ? (localizedText(en, "pairs.m_74534efc8736a43b")) + code.replace('CONDITIONAL_REQUIREMENT_UNRESOLVED_', '').toLowerCase().replaceAll('_', ' ') : code);
// Codes of 59.04 Rev2 by name. Priority is a code of the company (P1 to P4) and has no other name in the source.
export function workOrderOption(field: string, value: string, language: Locale): string {
    if (field === 'execution_stage') return workOrderCodeLabel(value, language === 'en');
    if (field === 'criticality') return word(pmsCopy[language], 'crit_', value);
    const prefix = field === 'work_order_type' ? (value === 'CONDITION' ? 'ms_' : value === 'INSPECTION' || value === 'TEST' ? 'jt_' : 'wt_') : null;
    return prefix ? codeName(prefix, value, language)! : value;
}
