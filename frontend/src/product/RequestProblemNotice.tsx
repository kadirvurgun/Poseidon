import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { reauthenticateHref } from './session-keeper'
import { readProblem } from './request-problem'

// U-14: the shared notice for a failed request. Retry stays enabled for every retryable kind; a conflict offers
// "load the latest server version and reapply my changes" while the caller keeps the draft.
export function RequestProblemNotice({ error, language, onRetry, onReloadLatest, fieldLabel, fieldId, attempt = 0 }: {
  error: unknown; language?: Locale
  onRetry?: () => void
  /** Conflict only: reload the server's current record and reapply the kept draft on top of it. */
  onReloadLatest?: () => void
  fieldLabel?: (path: string) => string | undefined
  fieldId?: (path: string) => string | undefined
  attempt?: number
}) {
  const [current] = useAppLanguage(), locale = language ?? current, problem = readProblem(error, locale)
  const t = (key: string, options?: Record<string, string>) => presentationText(key, options, locale)
  const items = problem.fields.map(field => ({ fieldId: fieldId?.(field.path) ?? field.path, label: fieldLabel?.(field.path) ?? field.path, message: field.message }))
  return <div role="alert" className="request-problem" data-problem={problem.kind} data-status={problem.status}>
    <p>{problem.message}</p>
    {items.length > 0 && <FormErrorSummary title={t('problem.fieldsTitle')} errors={items} attempt={attempt}/>}
    <div className="request-problem__actions">
      {problem.kind === 'session' && <Button asChild variant="outline"><a href={reauthenticateHref()}>{t('session.signIn')}</a></Button>}
      {problem.kind === 'conflict' && onReloadLatest && <Button variant="outline" onClick={onReloadLatest}>{t('problem.conflictReload')}</Button>}
      {problem.retryable && problem.kind !== 'validation' && onRetry && <Button variant="outline" onClick={onRetry}>{t('problem.retry')}</Button>}
    </div>
    {problem.correlationId && <details className="request-problem__reference"><summary>{t('code.technicalDetails')}</summary>
      <small>{t('problem.reference', { id: problem.correlationId })}</small></details>}
  </div>
}
