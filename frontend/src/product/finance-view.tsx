import { useMemo } from 'react'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Amount, purchasingCopy, word, type PurchasingCopy } from './purchasing-view'

// NP-13: the words of the finance pages on top of the shared purchasing words, and the few marks only finance needs. An amount the server could not
// work out (no recorded exchange rate, no approved tolerance) is shown as unknown, never as zero, and an unknown match never looks like a match.
export const financeCopy = localizedCopy('Finance_tsx_copy')
export type FinanceCopy = PurchasingCopy & (typeof financeCopy)[Locale]
export function useFinanceLanguage() {
  const [language] = useAppLanguage()
  return useMemo(() => ({ language, c: { ...purchasingCopy[language], ...financeCopy[language] } as FinanceCopy }), [language])
}

const tones: Readonly<Record<string, BadgeTone>> = {
  MATCHED: 'success', WITHIN_TOLERANCE: 'info', MISMATCH: 'danger', UNKNOWN: 'unknown', NOT_APPLICABLE: 'neutral',
  UNPAID: 'neutral', PARTLY_PAID: 'warning', PAID: 'success', ACTIVE: 'success', EXPIRED: 'neutral', REVOKED: 'neutral', RECEIVED: 'info', ACCEPTED: 'success', DECLINED: 'neutral',
  NOT_CONFIGURED: 'unknown', PENDING: 'neutral', SAME: 'neutral', CONVERTED: 'info', NO_RATE: 'unknown', OVERDUE: 'danger',
}
/** A finance state with its own word: match, payment, base currency, portal link and submission states. `prefix` keeps equal codes of different lists apart. */
export const FinanceBadge = ({ c, code, prefix = '' }: { c: FinanceCopy; code: string; prefix?: string }) =>
  <Badge tone={tones[code] ?? 'unknown'} data-state={code}>{word(c, code, prefix)}</Badge>
/** An amount that may be unknown. Unknown says why when the server counted the records it could not convert. */
export function MaybeAmount({ value, currency, language, c, unconverted }: { value: string | null | undefined; currency: string; language: Locale; c: FinanceCopy; unconverted?: number }) {
  if (value != null) return <Amount value={value} currency={currency} language={language}/>
  return <span data-state="UNKNOWN">{c.unknown}{unconverted ? <small> · {c.unconverted.replace('{{count}}', String(unconverted))}</small> : null}</span>
}
/** A setting nobody decided yet: not configured, never a default. */
export const NotConfigured = ({ c }: { c: FinanceCopy }) => <span data-state="NOT_CONFIGURED">{c.notConfigured}</span>
export const monthName = (period: number, language: Locale) => new Intl.DateTimeFormat(language, { month: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2026, period - 1, 1)))
/** A negative amount for the reversal of a payment: the server checks that it is exactly the original. */
export const negated = (amount: string) => amount.startsWith('-') ? amount.slice(1) : '-' + amount
