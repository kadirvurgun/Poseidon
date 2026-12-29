import type { ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { presentationText } from '../i18n/presentation'
import './code-label.css'

// U-06: technical identifiers (keys, file names, source locators, record ids) are support detail. They are folded
// under "Technical details" so the screen reads in business language; nothing is hidden from an authorised reader.
export function TechnicalDetails({ children, language, summary }: { children: ReactNode; language?: Locale; summary?: ReactNode }) {
  const [current] = useAppLanguage()
  return <details className="technical-details"><summary>{summary ?? presentationText('code.technicalDetails', undefined, language ?? current)}</summary>
    <div className="technical-details__body">{children}</div></details>
}
