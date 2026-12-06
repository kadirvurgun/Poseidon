import { useEffect, useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { presentationText } from '../i18n/presentation'
import './session-expired.css'
import { reauthenticateHref, restorePreservedDraft, SESSION_EXPIRED_EVENT, isSessionExpired } from './session-keeper'

// U-03: one notice for the whole application. A 401 that the session keeper could not recover shows this modal
// with a sign-in link back to the same page; after the return, the kept fields are restored and the user is told.
export function SessionExpiredNotice() {
  const [language] = useAppLanguage()
  const [open, setOpen] = useState(isSessionExpired), [restored, setRestored] = useState(false)
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const show = () => setOpen(true)
    window.addEventListener(SESSION_EXPIRED_EVENT, show)
    let live = true
    void restorePreservedDraft().then(value => { if (live && value) setRestored(true) })
    return () => { live = false; window.removeEventListener(SESSION_EXPIRED_EVENT, show) }
  }, [])
  useEffect(() => {
    const node = dialog.current
    if (open && node && !node.open) node.showModal()
  }, [open])
  const t = (key: string) => presentationText(key, undefined, language)
  return <>
    {open && <dialog ref={dialog} className="session-expired" role="alertdialog" aria-labelledby="session-expired-title" aria-describedby="session-expired-body"
      onCancel={event => event.preventDefault()} data-testid="session-expired">
      <h2 id="session-expired-title">{t('session.expiredTitle')}</h2>
      <p id="session-expired-body">{t('session.expiredBody')}</p>
      <Button asChild autoFocus><a href={reauthenticateHref()}>{t('session.signIn')}</a></Button>
    </dialog>}
    {restored && <div className="session-restored" role="status" data-testid="session-draft-restored">
      <p>{t('session.draftRestored')}</p><Button variant="outline" size="sm" onClick={() => setRestored(false)}>{t('session.dismiss')}</Button></div>}
  </>
}
