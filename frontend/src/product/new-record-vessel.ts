import { createContext, useContext, useLayoutEffect, useState, useSyncExternalStore } from 'react'
import type { PickerVessel } from './VesselPicker'

// QA-007 (UAT 30.12.2026): New of a grid of every vessel opens the form at once, and the first field of that form is the vessel.
// The grid (OperationGrid, SupplyGrid) knows the vessels New may target (the server's create predicate, newRecordVessels) and how
// to open the form of one of them (its onNew). It hands both over here when New opens a form. Changing the vessel opens the same new
// form of the chosen vessel through the grid's own onNew, so the form's permissions and lookups are those of that vessel (never a
// client-side swap of the vessel id). Presentation only: nothing is stored beyond this page and nothing is sent.
//
// Which form is the new one is an explicit signal, never a time window:
// - the address New opened (`at`, read right after onNew moved the page there): a form shows the field only while the page is at
//   exactly that address. An existing record is opened at its own address (its id), so it can never show the editable field;
//   leaving that address (Cancel, Save that opens the record, the menu, Back) ends the hand-over;
// - a screen whose New does not change the address (it opens the form in place) marks its new form itself (`newRecord` of
//   RecordForm, CheckedForm or NewRecordVesselField); a form with `newRecord={false}` (an existing record) never shows the field.
export type NewRecordTarget = Readonly<{ vessels: readonly PickerVessel[]; vessel: string }>
// `pending`: a change of vessel whose new form the screen has not opened yet (its own unsaved-changes question is still open).
type State = { vessels: readonly PickerVessel[]; vessel: string; open: (vessel: string) => void; from: string; at: string; opening: boolean; pending: string | null }

let state: State | null = null
// The one form of the page that shows the field (a CheckedForm inside a RecordForm leaves it to the RecordForm).
let owner: symbol | null = null
let version = 0
const listeners = new Set<() => void>()
const changed = () => { version++; listeners.forEach(listener => listener()) }
const here = () => window.location.pathname + window.location.search
// The same address with another vessel in it: the new form of the other vessel (an existing record has its id in its own address).
const sameForm = (a: string, aVessel: string, b: string, bVessel: string) => a.split(aVessel).join('\u0000') === b.split(bVessel).join('\u0000')

function moveTo(current: State, vessel: string) {
  const before = here()
  current.opening = true
  try { current.open(vessel) } finally { current.opening = false }
  if (state !== current) return
  const after = here()
  // New of the grid, or a screen that opens the new form in place: the form is the one of this vessel now.
  if (after !== before || current.at === current.from) { current.at = after; current.vessel = vessel; current.pending = null; return }
  // The screen asks first (unsaved values of its own): the form on screen stays the one of its vessel until the screen opens the other.
  current.pending = vessel
}
/** The screen opened the new form of the pending vessel after its own question: the hand-over follows it there. */
function adopt() {
  const current = state, now = here()
  if (!current?.pending || now === current.at || !sameForm(current.at, current.vessel, now, current.pending)) return false
  current.at = now; current.vessel = current.pending; current.pending = null
  return true
}
/** New of a grid opens the form of `vessel`; the form then shows the vessel as its first field, changeable among `vessels`. */
export function openNewRecord(vessels: readonly PickerVessel[], vessel: string, open: (vessel: string) => void) {
  const from = here(), next: State = { vessels, vessel, open, from, at: from, opening: false, pending: null }
  state = next
  moveTo(next, vessel)
  changed()
}
/** Opens the new form of another vessel (after the form asked about typed values, or while the screen asks itself). */
export function retargetNewRecord(vessel: string) {
  const current = state
  if (!current || vessel === current.vessel || !current.vessels.some(v => v.id === vessel)) return
  moveTo(current, vessel)
  changed()
}
/** Forgets the hand-over (tests; a grid that is left). */
export function clearNewRecord() { if (state) { state = null; changed() } }

// The page moved to another address (menu, Back, Save that opens the record): the new form is left, and so is the hand-over.
function moved() {
  if (!state || state.opening) return
  if (adopt()) changed(); else if (here() !== state.at) clearNewRecord()
}
if (typeof window !== 'undefined') { window.addEventListener('popstate', moved); window.addEventListener('poseidon:navigate', moved) }

/** Marks the forms inside: true for the new record form a screen opens in place, false for an existing record. */
export const NewRecordScope = createContext<boolean | undefined>(undefined)

function subscribe(listener: () => void) { listeners.add(listener); return () => { listeners.delete(listener) } }
const snapshot = () => version

/** Whether New of a grid opened the page on screen (a screen hides its own vessel choice then: the form shows the vessel field). */
export function useNewRecordOpen(): boolean {
  useSyncExternalStore(subscribe, snapshot, snapshot)
  return !!state && here() === state.at && state.at !== state.from
}

/** Whether a form marked `newRecord` (true, false or not marked) may show the vessel field now. */
function eligible(newRecord: boolean | undefined) {
  if (!state || newRecord === false || here() !== state.at) return false
  // Marked new by the screen, or opened at an address of its own by New (the address the form is at is that one).
  return newRecord === true || state.at !== state.from
}

/**
 * The hand-over of New for the form that calls this, or null. Only one form of the page takes it; it ends when the page leaves the
 * address New opened. `newRecord`: true when the screen opened this form as its new record form in place (no address of its own),
 * false for an existing record (never), undefined: the address New opened decides.
 */
export function useNewRecordTarget(newRecord?: boolean): NewRecordTarget | null {
  const [me] = useState(() => Symbol('new-record-form')), scoped = useContext(NewRecordScope)
  useSyncExternalStore(subscribe, snapshot, snapshot)
  // A screen that moves with its own history entry (no navigation event) mounts the form of the pending vessel: the hand-over follows it.
  useLayoutEffect(() => { if (adopt()) changed() }, [])
  // An existing record stays one whatever the form says (a scope of false wins).
  const may = eligible(scoped === false ? false : newRecord ?? scoped), taken = owner
  // Takes the field when it is free (also when the form that had it is closed while this one stays).
  useLayoutEffect(() => { if (may && taken === null) { owner = me; changed() } }, [may, me, taken])
  // Gives it back when this form is closed or no longer the new record form.
  useLayoutEffect(() => {
    if (!may) return
    return () => { if (owner === me) { owner = null; changed() } }
  }, [may, me])
  if (!may || owner !== me || !state) return null
  return { vessels: state.vessels, vessel: state.vessel }
}
