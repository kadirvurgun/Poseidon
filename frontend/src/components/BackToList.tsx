import { useAppLanguage } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { Button } from './ui/button'

// UAT5 T39 (PO E2E 07.12.2026): an invalid or unknown record address must always leave a way back. Shown next to the not-found /
// invalid-address message of a record page; `href` is the list of the same module (keeping the vessel when it is valid).
export function BackToList({ href, go }: { href: string; go: (href: string) => void }) {
  const [language] = useAppLanguage()
  return <Button type="button" variant="link" data-testid="back-to-list" onClick={() => go(href)}>{presentationText('address.backToList', undefined, language)}</Button>
}
