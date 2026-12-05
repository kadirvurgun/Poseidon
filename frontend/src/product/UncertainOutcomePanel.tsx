import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { presentationText } from '../i18n/presentation'

// U-07: the shared panel for a save with an unknown result. Three ways out, all safe:
// check (resend the identical command; the server's idempotency answers with the first outcome, no duplicate),
// edit (stop checking; the draft and its record identity stay), leave (the command stays parked in this tab).
export function UncertainOutcomePanel({ busy, parked, language, onCheck, onEdit, onLeave }: {
  busy: boolean; parked?: boolean; language?: Locale
  onCheck: () => void; onEdit?: () => void; onLeave?: () => void
}) {
  const [current] = useAppLanguage(), locale = language ?? current
  const t = (key: string) => presentationText(key, undefined, locale)
  return <div role="alert" className="uncertain-outcome" data-testid="uncertain-outcome" aria-busy={busy}>
    <p><strong>{t('outcome.title')}</strong></p>
    <p>{t(parked ? 'outcome.parked' : 'outcome.body')}</p>
    <div className="uncertain-outcome__actions">
      <Button type="button" disabled={busy} onClick={onCheck}>{busy ? t('outcome.checking') : t('outcome.check')}</Button>
      {onEdit && <Button type="button" variant="outline" disabled={busy} onClick={onEdit}>{t('outcome.edit')}</Button>}
      {onLeave && <Button type="button" variant="ghost" disabled={busy} onClick={onLeave}>{t('outcome.leave')}</Button>}
    </div>
  </div>
}
