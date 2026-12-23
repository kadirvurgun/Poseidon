import { useEffect, useState } from 'react'
import { FormField } from '../components/patterns'
import { financeApi, type FinanceChoice } from './finance-api'
import { useFinanceLanguage } from './finance-view'
import { failureText } from './purchasing-view'

// ---- Choices of the finance API: a search box and the matching records. ------------------------------------------------------------------------
export function ChoiceField({ id, label, kind, params = '', value, onChange, required, disabled }: { id: string; label: string; kind: 'suppliers' | 'orders'; params?: string; value: FinanceChoice | null; onChange: (value: FinanceChoice | null) => void; required?: boolean; disabled?: boolean }) {
  const { language, c } = useFinanceLanguage(), [text, setText] = useState(''), [found, setFound] = useState<{ items: FinanceChoice[]; total: number } | null>(null), [error, setError] = useState<unknown>(null)
  const search = [params, text.trim() && 'q=' + encodeURIComponent(text.trim().slice(0, 100))].filter(Boolean).join('&')
  useEffect(() => {
    if (disabled) return
    const controller = new AbortController(), timer = setTimeout(() => financeApi.choices(kind, search, controller.signal).then(page => { if (!controller.signal.aborted) { setFound(page); setError(null) } })
      .catch(failure => { if (!controller.signal.aborted) setError(failure) }), text ? 200 : 0)
    return () => { clearTimeout(timer); controller.abort() }
  }, [kind, search, text, disabled])
  const items = [...(value ? [value] : []), ...(found?.items ?? []).filter(x => x.id !== value?.id)], label2 = (x: FinanceChoice) => [x.label, x.detail].filter(Boolean).join(' · ')
  return <FormField id={id} label={label} required={required} hint={error ? failureText(error, language) : found && found.total > found.items.length ? c.shownOf.replace('{{shown}}', String(found.items.length)).replace('{{count}}', String(found.total)) : undefined}>
    <div className="purchasing-form__row"><input type="search" aria-label={`${label}: ${c.searchChoice}`} placeholder={c.searchChoice} value={text} maxLength={100} disabled={disabled} onChange={e => setText(e.target.value)}/>
      <select id={id} value={value?.id ?? ''} required={required} disabled={disabled} aria-describedby={`${id}-hint`} onChange={e => onChange(items.find(x => x.id === e.target.value) ?? null)}>
        <option value="">{c.choose}</option>{items.map(x => <option key={x.id} value={x.id}>{label2(x)}</option>)}</select></div></FormField>
}

