import { useState } from 'react'
import { usePatternText } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { useCommandKey, useRecord, useSession } from './EntityWorkspace'
import { dueNoticeApi, type DueSource, type NoticePreference, type PushMute } from './due-notice-api'
import { asApiError, dueNoticeCopy, dueNoticeFailure, word } from './due-notice-shared'

// NP-03: the signed-in person chooses the channel of each kind of reminder. A kind the company made mandatory stays in the app.
const load = (_: string, signal: AbortSignal) => dueNoticeApi.preferences(signal)
export function NoticePreferences({ language }: { language: Locale }) {
  const c = dueNoticeCopy(language), pt = usePatternText(language)
  const { record, setRecord, reload } = useRecord('own', load)
  if (record.state === 'loading') return <p role="status">{c.loading}</p>
  if (record.state === 'error') return <div role="alert"><p>{dueNoticeFailure(c, record.error)}</p><Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div>
  return <PreferenceForm language={language} value={record.data} reload={reload} onSaved={data => setRecord({ state: 'ready', data })}/>
}

function PreferenceForm({ language, value, reload, onSaved }: { language: Locale; value: NoticePreference; reload: () => void; onSaved: (value: NoticePreference) => void }) {
  const c = dueNoticeCopy(language), pt = usePatternText(language), session = useSession(), command = useCommandKey()
  // A kind that became mandatory after it was switched off is told again; the next save no longer names it.
  const [app, setApp] = useState<DueSource[]>(value.mutedInApp.filter(s => !value.mandatorySources.includes(s))), [mail, setMail] = useState<DueSource[]>(value.mutedEmail), [push, setPush] = useState<PushMute[]>(value.mutedPush)
  const [busy, setBusy] = useState(false), [saved, setSaved] = useState(false), [failure, setFailure] = useState<string | null>(null)
  const toggle = (list: DueSource[], source: DueSource, on: boolean) => { setSaved(false); return value.sources.filter(s => s === source ? !on : list.includes(s)) }
  const togglePush = (list: PushMute[], code: PushMute, on: boolean): PushMute[] => { setSaved(false); return [...value.sources, 'INBOX' as const].filter(s => s === code ? !on : list.includes(s)) }
  const save = async () => {
    if (!session) return
    const body = { expectedVersion: value.version, mutedInApp: app, mutedEmail: mail, mutedPush: push }
    setBusy(true); setSaved(false); setFailure(null)
    try { onSaved(await dueNoticeApi.savePreferences(body, session.csrfToken, command.keyFor(JSON.stringify(body)), new AbortController().signal)); command.done(); setSaved(true) }
    catch (error) { setFailure(dueNoticeFailure(c, asApiError(error))) } finally { setBusy(false) }
  }
  return <form data-testid="notice-preferences" className="classification-form" onSubmit={e => { e.preventDefault(); void save() }}>
    <p>{c.preferencesIntro}</p>
    {value.emailState === 'NOT_CONFIGURED' ? <p role="status" data-state="email-not-configured">{c.emailNotConfigured}</p> : !value.emailAddressConfirmed && <p role="status" data-state="email-unconfirmed">{c.addressMissing}</p>}
    {value.pushState === 'NOT_CONFIGURED' ? <p role="status" data-state="push-not-configured">{c.pushNotConfigured}</p> : !value.pushDevice && <p role="status" data-state="push-no-device">{c.pushNoDevice}</p>}
    {saved && <p role="status">{c.preferencesSaved}</p>}
    {failure && <div role="alert"><p>{failure}</p><Button type="button" size="sm" variant="outline" onClick={reload}>{pt('entity.retry')}</Button></div>}
    {value.sources.map(s => { const fixed = value.mandatorySources.includes(s); return <fieldset key={s} className="classification-form__field" data-source={s}><legend>{word(c, 'src_' + s)}</legend>
      <label><input type="checkbox" checked={fixed || !app.includes(s)} disabled={fixed} aria-describedby={fixed ? `np-${s}` : undefined} onChange={e => setApp(toggle(app, s, e.target.checked))}/> {c.ch_IN_APP}</label>
      <label><input type="checkbox" checked={!mail.includes(s)} onChange={e => setMail(toggle(mail, s, e.target.checked))}/> {c.ch_EMAIL}</label>
      <label><input type="checkbox" checked={!push.includes(s)} onChange={e => setPush(togglePush(push, s, e.target.checked))}/> {c.ch_PUSH}</label>
      {fixed && <p id={`np-${s}`}>{c.mandatoryFixed}</p>}</fieldset> })}
    <fieldset className="classification-form__field" data-source="INBOX"><legend>{c.pushInbox}</legend>
      <label><input type="checkbox" checked={!push.includes('INBOX')} onChange={e => setPush(togglePush(push, 'INBOX', e.target.checked))}/> {c.ch_PUSH}</label></fieldset>
    <div className="vessel-registry__actions"><Button type="submit" disabled={busy || !session}>{c.save}</Button></div>
  </form>
}
