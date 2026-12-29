import type { ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { usePatternText } from './text'
import './about-note.css'

/**
 * UAT-QA-031 (29.12.2026): the standing explanation of a page (what it reads, what it does not decide or prove) sits in a
 * closed "Hakkında" disclosure, not in the yellow box. The yellow box stays for real warnings that need attention now.
 */
export function AboutNote({ children, language, open = false }: { children: ReactNode; language?: Locale; open?: boolean }) {
  const t = usePatternText(language)
  return <details className="about-note" data-slot="about-note" open={open || undefined}>
    <summary>{t('aboutNote')}</summary>
    <div className="about-note__body">{children}</div>
  </details>
}
