import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { hrCopy, type HrCopy } from './hr-shared'

// NP-11 B: the own words of the appraisal pages first, then the shared words of the records. An unknown code stays visible as a code.
export const appraisalCopy = localizedCopy('CrewAppraisal_tsx_copy')
const safety = localizedCopy('SafetyRecords_tsx_copy'), review = localizedCopy('SmsReview_tsx_copy')
export type Words = (key: string) => string
export const wordsOf = (language: Locale): Words => key => [appraisalCopy, safety, review].map(c => (c[language] as Record<string, string>)[key]).find(v => v !== undefined) ?? key
/** The reason and the missing part of a refusal in the words of these pages. */
export const refusals = (language: Locale): HrCopy => ({ ...hrCopy[language],
  ...Object.fromEntries([...Object.entries(appraisalCopy[language]).filter(([k]) => k.startsWith('code_') || k.startsWith('mi_')), ['mi_period_not_over', wordsOf(language)('mi_period_not_over')]].map(([k, v]) => [k.replace(/^mi_/, 'f_'), v])) })
export const stateWord = (w: Words, state: string) => w('st_' + (state === 'SUBMITTED' ? 'IN_REVIEW' : state))
