import type { MouseEvent } from 'react'
import { useAppLanguage } from '../i18n'
import { presentationText } from '../i18n/presentation'
import './back-link.css'

// QA-039 (UAT 29.12.2026, POSEIDON_UAT_denetim_raporu QA-039: "Tek yeşil bildirim ve solda tek Geri bağlantısı"): every record and form
// page has one way back, at the left above its content, that reads "Geri" / "Back". Its accessible name says where it goes
// ("Listeye geri dön" / "Back to list"), and it contains the visible word, so a voice user can say what they see.
// A screen's own name for its list ("Listeye dön") is used only when it contains the visible word; otherwise the shared one.
function words(language: ReturnType<typeof useAppLanguage>[0], name?: string) {
  const text = presentationText('address.back', undefined, language)
  return { text, name: name && name.toLocaleLowerCase(language).includes(text.toLocaleLowerCase(language)) ? name : presentationText('address.backToList', undefined, language) }
}

/** The back link of a record or form page: a real address (opens in a new tab with a modified click), followed in place otherwise. */
export function BackLink({ href, go, name }: { href: string; go: (href: string) => void; name?: string }) {
  const [language] = useAppLanguage(), w = words(language, name)
  const follow = (event: MouseEvent<HTMLAnchorElement>) => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return
    event.preventDefault(); go(href)
  }
  return <p className="back-link"><a href={href} aria-label={w.name} onClick={follow}><span aria-hidden="true">← </span>{w.text}</a></p>
}

/** The same way back where it is an action that can be unavailable (a save in flight) or has no address of its own. */
export function BackButton({ onClick, disabled = false, name }: { onClick: () => void; disabled?: boolean; name?: string }) {
  const [language] = useAppLanguage(), w = words(language, name)
  return <p className="back-link"><button type="button" aria-label={w.name} disabled={disabled} onClick={onClick}><span aria-hidden="true">← </span>{w.text}</button></p>
}
