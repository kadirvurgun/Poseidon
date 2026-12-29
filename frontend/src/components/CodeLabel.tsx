import type { ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { codeText, looksLikeCode } from '../lib/code-label'
import { isIsoDay, isIsoInstant } from '../lib/datetime'
import { DateTimeText } from './DateTimeText'
import './code-label.css'

// U-05: a system code shown in business words. The technical code is secondary: a muted small text for an
// unknown code (so support can still name it), and only the title/data attribute for a known one.
export function CodeLabel({ code, language, fallback }: { code: string | null | undefined; language?: Locale
  /** Caller's own translation for this code, used before the shared dictionary. */ fallback?: string }) {
  const [current] = useAppLanguage(), locale = language ?? current, value = codeText(code, locale)
  const technical = presentationText('code.technical', undefined, locale)
  if (fallback) return <span className="code-label" data-code={value.code} title={value.code ? `${technical}: ${value.code}` : undefined}>{fallback}</span>
  if (value.known) return <span className="code-label" data-code={value.code} title={`${technical}: ${value.code}`}>{value.label}</span>
  // QA-017: an unknown code that reads as words (humanized) keeps the code only in its title; one that has no words shows it next to the sentence.
  if (value.code && value.label !== presentationText('code.unknown', undefined, locale))
    return <span className="code-label code-label--unknown" data-code={value.code} title={`${technical}: ${value.code}`}>{value.label}</span>
  return <span className="code-label code-label--unknown" data-code={value.code}>{value.label}
    {value.code && <small className="code-label__code" title={`${technical}: ${value.code}`}><bdi dir="ltr">{value.code}</bdi></small>}</span>
}

/**
 * U-04/U-05: a server value that used to be printed in a <code> element. A machine code becomes its business word
 * (unknown codes: a neutral sentence + the code), an ISO date becomes the reader's date; identifiers, hashes and other
 * literal values stay in <code> as before.
 */
export function SystemValue({ value, language, className }: { value: ReactNode; language?: Locale; className?: string }) {
  const [current] = useAppLanguage(), locale = language ?? current
  if (typeof value === 'string') {
    const trimmed = value.trim()
    // UAT3 B-09: a one-word code the dictionary knows ("Attention", "Credential") is a business word too.
    if (looksLikeCode(trimmed) || codeText(trimmed, locale).known) return <CodeLabel code={trimmed} language={locale}/>
    if (isIsoInstant(trimmed) || isIsoDay(trimmed)) return <DateTimeText value={trimmed} language={locale}/>
  }
  return <code className={className}>{value}</code>
}
