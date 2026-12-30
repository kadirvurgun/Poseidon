import { useEffect, useId, useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import { FieldError } from '../components/patterns/RecordForm'
import { usePatternText } from '../components/patterns/text'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { DraftConfirmation } from './DraftConfirmation'
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { registerRecordFormLead, type RecordFormLeadProps } from '../components/patterns/record-form-lead'
import { retargetNewRecord, useNewRecordTarget } from './new-record-vessel'
import { currentUnsavedState } from './unsaved-changes'
import { VesselPicker, type PickerVessel } from './VesselPicker'
import './new-record-vessel.css'

// QA-007 (UAT 30.12.2026): the vessel is the first field of a new record form. See new-record-vessel.ts for how the form gets it.
const copy = localizedCopy('NewRecordVessel_tsx_copy'), gridCopy = localizedCopy('OperationGrid_tsx_copy')

/**
 * The vessel field at the top of a new record form opened by New of a grid (RecordForm and CheckedForm render it; it renders nothing
 * for any other form: see new-record-vessel.ts for the explicit signal, the address New opened or `newRecord`). Changing it reopens the form for the chosen vessel through the grid's own New, so permissions and lookups are
 * those of that vessel. Typed values are never dropped silently: the form's leave guard asks, and when the form has none but values
 * were typed into it, the same unsaved-changes question is asked here.
 */
export function NewRecordVesselField({ language: given, newRecord }: RecordFormLeadProps) {
  const [appLanguage] = useAppLanguage(), language = given ?? appLanguage
  const target = useNewRecordTarget(newRecord), id = useId(), box = useRef<HTMLDivElement>(null)
  const [typed, setTyped] = useState(false), [asking, setAsking] = useState<string | null>(null)
  const shown = !!target
  useEffect(() => {
    const form = box.current?.parentElement?.closest('form, [data-slot="record-form"]') ?? box.current?.parentElement
    if (!shown || !form) return
    const mark = (event: Event) => { if (!box.current?.contains(event.target as Node)) setTyped(true) }
    form.addEventListener('input', mark); form.addEventListener('change', mark)
    return () => { form.removeEventListener('input', mark); form.removeEventListener('change', mark) }
  }, [shown])
  if (!target) return null
  const c = copy[language], words = gridCopy[language]
  const change = (vessel: string | null) => {
    if (!vessel || vessel === target.vessel) return
    // A screen that keeps its own unsaved-changes question asks it itself when its New is run (one question, not two).
    if (currentUnsavedState() !== 'clean') retargetNewRecord(vessel)
    else if (typed) setAsking(vessel)
    else leaveThen(() => retargetNewRecord(vessel))
  }
  return <div ref={box} className="form-field new-record-vessel" data-size="medium" data-testid="new-record-vessel">
    <VesselPicker id={`${id}-vessel`} language={language} vessels={target.vessels} value={target.vessel} onChange={change}
      label={words.vessel} choose={c.choose} hintId={target.vessels.length > 1 ? `${id}-hint` : undefined}/>
    {target.vessels.length > 1 && <small id={`${id}-hint`}>{c.changeHint}</small>}
    {asking && <DraftConfirmation language={language} description={c.discard} onStay={() => setAsking(null)}
      onDiscard={() => { const vessel = asking; setAsking(null); releaseLeaveGuards(); retargetNewRecord(vessel) }}/>}
  </div>
}

// RecordForm (pattern layer) renders this field through its lead slot, without importing product code.
registerRecordFormLead(NewRecordVesselField)

/**
 * New of a grid when no vessel can be taken without asking (no working vessel in the top bar that New may target, and more than one
 * vessel New may target): the new record form opens with its vessel field empty and required. Nothing is chosen for the reader;
 * Continue without a vessel names the field. Picking a vessel opens the form of that vessel.
 */
export function NewRecordStart({ language, vessels, onCancel, onPick }: {
  language: Locale; vessels: readonly PickerVessel[]; onCancel: () => void; onPick: (vessel: string) => void
}) {
  const c = copy[language], words = gridCopy[language], t = usePatternText(language), id = useId()
  const [missing, setMissing] = useState(false)
  const field = `${id}-vessel`, error = missing ? `${field}-error` : null
  useEffect(() => { document.getElementById(field)?.focus() }, [field])
  return <form className="record-form new-record-start" data-slot="new-record-start" aria-labelledby={`${id}-title`} noValidate
    onSubmit={event => { event.preventDefault(); setMissing(true); document.getElementById(field)?.focus() }}>
    <section className="record-form__main">
      <div className="record-form__head"><h2 id={`${id}-title`}>{c.startTitle}</h2></div>
      <div className="form-field" data-size="medium">
        <VesselPicker id={field} language={language} vessels={vessels} value={null} onChange={vessel => { if (vessel) onPick(vessel) }}
          label={words.vessel} choose={c.choose} required={t('field.required')} errorId={error} hintId={`${id}-hint`}/>
        <small id={`${id}-hint`}>{c.startHint}</small>
        <FieldError id={`${field}-error`} message={missing ? c.required : null}/>
      </div>
      <div className="record-form-actions new-record-start__actions">
        <Button type="button" variant="outline" onClick={onCancel} data-action="cancel">{t('form.cancel')}</Button>
        <Button type="submit" data-action="continue">{c.continue}</Button>
      </div>
    </section>
  </form>
}
export { openNewRecord } from './new-record-vessel'
