import { useState } from 'react'
import { Button } from '../components/ui/button'
import { SegmentedControl } from '../components/patterns/SegmentedControl'
import { ChoiceTiles, QuickProgress, TabletSwitch, useManageCopy } from '../components/manage'
import { CaptureForm, label, type Copy } from './SafetyEventsWorkspace'
import { categories, contexts, emptyDraft, missingFields, type DraftFields } from './safety-events-api'
import { patternText } from '../components/patterns'
import { useLeaveGuard } from './use-leave-guard'
import './safety-quick-capture.css'

/**
 * DESIGN-D6-20261206 (TabletRamak.dc.html): the quick report on a field tablet. It writes the same draft as the full form
 * (POL-DEFAULT-01: a draft may be incomplete; the record page lists what a submission still needs). It sends nothing else:
 * no place list, photo or voice is invented here. Anonymous reporting is offered only when the company rule opens an
 * anonymous channel; the incident channel contract has none today, so the switch stays off and says why.
 */
type When = 'now' | 'today' | 'other'
const storageKey = 'poseidon.capture.layout'
type Layout = 'quick' | 'full'
function initialLayout(): Layout {
  try { const stored = localStorage.getItem(storageKey); if (stored === 'quick' || stored === 'full') return stored } catch { /* storage unavailable */ }
  try { return typeof window.matchMedia === 'function' && window.matchMedia('(pointer: coarse)').matches ? 'quick' : 'full' } catch { return 'full' }
}

/** The full form or the tablet quick report; the choice is kept on this device only. */
export function CaptureChooser(props: { t: Copy; busy: boolean; confidential?: true; category?: string | null; onCancel?: () => void; onCreate: (mode: string, fields: DraftFields, contact: string | null) => void }) {
  const c = useManageCopy(), [layout, setLayout] = useState<Layout>(initialLayout)
  const choose = (value: Layout) => { setLayout(value); try { localStorage.setItem(storageKey, value) } catch { /* storage unavailable */ } }
  return <div className="capture-chooser">
    <SegmentedControl label={c.formLayout} value={layout} onChange={choose} options={[{ value: 'quick', label: c.quickForm }, { value: 'full', label: c.fullForm }]}/>
    {layout === 'quick' ? <QuickCaptureForm {...props}/> : <CaptureForm {...props}/>}
  </div>
}

const todayLocal = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

export function QuickCaptureForm({ t, busy, onCreate, confidential, category = null, onCancel }: { onCancel?: () => void; t: Copy; busy: boolean; confidential?: true; category?: string | null
  onCreate: (mode: string, fields: DraftFields, contact: string | null) => void }) {
  const c = useManageCopy()
  const [fields, setFields] = useState<DraftFields>(() => ({ ...emptyDraft(), category })), [when, setWhen] = useState<When | null>(null), [other, setOther] = useState('')
  const set = (patch: Partial<DraftFields>) => setFields(f => ({ ...f, ...patch }))
  const pickWhen = (value: When) => {
    setWhen(value)
    if (value === 'now') set({ occurrencePrecision: 'EXACT', occurredAt: new Date().toISOString(), occurrenceDate: null, occurrenceUnknownReason: null })
    else if (value === 'today') set({ occurrencePrecision: 'DATE_ONLY', occurredAt: null, occurrenceDate: todayLocal(), occurrenceUnknownReason: null })
    else set({ occurrencePrecision: 'EXACT', occurredAt: other ? new Date(other + 'Z').toISOString() : null, occurrenceDate: null, occurrenceUnknownReason: null })
  }
  const [initial] = useState(fields), guard = useLeaveGuard(JSON.stringify(fields) !== JSON.stringify(initial))
  const missing = missingFields(fields), mode = confidential ? 'CONFIDENTIAL' : 'NAMED'
  const done = [!!fields.category, !!fields.operationContext || !!fields.locationText?.trim(), !!fields.summary?.trim()]
  return <form className="quick-capture" aria-label={c.quickTitle} data-testid="quick-capture" onSubmit={e => { e.preventDefault(); onCreate(mode, fields, confidential ? 'IN_APP_FOLLOW_UP' : null) }}>{guard}
    <header className="quick-capture__head"><h2>{c.quickTitle}</h2><p>{c.quickIntro}</p><QuickProgress done={done}/></header>
    <ChoiceTiles number={1} legend={c.quickWhat} name="qc-category" value={fields.category as typeof categories[number] | null} disabled={busy}
      options={categories.map(v => ({ value: v, label: label(t, 'cat_' + v) }))} onChange={v => set({ category: v })}/>
    <ChoiceTiles number={2} legend={c.quickContext} name="qc-context" variant="chip" value={fields.operationContext as typeof contexts[number] | null} disabled={busy}
      options={contexts.map(v => ({ value: v, label: label(t, 'ctx_' + v) }))} onChange={v => set({ operationContext: v })}/>
    <div className="quick-capture__field"><label htmlFor="qc-location">{t.f_location}</label>
      <input id="qc-location" value={fields.locationText ?? ''} maxLength={500} disabled={busy} onChange={e => set({ locationText: e.target.value || null })}/></div>
    <ChoiceTiles number={3} legend={c.quickWhen} name="qc-when" variant="chip" value={when} disabled={busy} onChange={pickWhen}
      options={[{ value: 'now', label: c.whenNow }, { value: 'today', label: c.whenToday }, { value: 'other', label: c.whenOther }]}/>
    {when === 'other' && <div className="quick-capture__field"><label htmlFor="qc-at">{t.f_occurred_at}</label>
      <input id="qc-at" type="datetime-local" value={other} disabled={busy} onChange={e => { setOther(e.target.value); set({ occurredAt: e.target.value ? new Date(e.target.value + 'Z').toISOString() : null }) }}/>
      <small>{t.utcHint}</small></div>}
    <div className="quick-capture__field"><label htmlFor="qc-summary">{c.quickTell}</label>
      <textarea id="qc-summary" rows={3} maxLength={500} value={fields.summary ?? ''} disabled={busy} onChange={e => set({ summary: e.target.value || null })}/></div>
    <TabletSwitch label={c.anonymous} description={c.anonymousClosed} checked={false} disabled/>
    {missing.length > 0 && <p role="note" className="quick-capture__missing">{c.quickDraftNote} {t.draftIncomplete}: {missing.map(m => label(t, 'f_' + m)).join(', ')}</p>}
    <div className="quick-capture__actions">{onCancel && <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{patternText('entity.cancel')}</Button>}<Button type="submit" disabled={busy}>{t.saveDraft}</Button></div>
  </form>
}
