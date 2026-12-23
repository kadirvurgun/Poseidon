import { useState } from 'react'
import { useAppLanguage } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { Button } from './ui/button'

// UAT5 T08/T41 (PO E2E 07.12.2026): a one-time secret (e.g. the confidential report tracking code) is copied with one press instead of by
// hand. The value is written only to the clipboard the person chose; it is never stored, logged or put in the address.
export function CopyButton({ value, label }: { value: string; label?: string }) {
  const [language] = useAppLanguage(), [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle')
  const copy = async () => {
    try { await navigator.clipboard.writeText(value); setState('copied') } catch { setState('failed') }
  }
  return <span className="copy-button" data-state={state}>
    <Button type="button" variant="outline" onClick={() => void copy()} aria-label={label}>{presentationText('copy.copy', undefined, language)}</Button>
    {state !== 'idle' && <small role="status">{presentationText(state === 'copied' ? 'copy.copied' : 'copy.failed', undefined, language)}</small>}
  </span>
}
