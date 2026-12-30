import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { RecordForm } from '../components/patterns'
import { CheckedForm } from './checked-form'
import { clearNewRecord, NewRecordScope, openNewRecord } from './new-record-vessel'
import { registerUnsavedSource } from './unsaved-changes'
import './NewRecordVessel'

// QA-007 (UAT 30.12.2026): New of a grid opens the form at once and the vessel is its first field, changeable for a new record; changing it
// reopens the form of the chosen vessel through the grid's own New and never drops typed values without asking. Which form is the new one is
// an explicit signal (the address New opened, or the screen's own mark), never a time window. Synthetic FICTIONAL vessels.
const vessel = (n: number, kind: 'Ship' | 'Tug' = 'Ship') => ({ id: `30000000-0000-4000-8000-00000000000${n}`, code: `FIC-${100 + n}`, name: `FICTIONAL ${kind} ${n}`, kind })
const fleet = [vessel(1), vessel(2, 'Tug')]
const list = '/app/fic-records'
const go = (href: string) => { window.history.pushState(null, '', href); window.dispatchEvent(new CustomEvent('poseidon:navigate')) }
// The grid's own New: it opens the new record form of the vessel at its own address.
const newForm = vi.fn((id: string) => go(`${list}?vessel=${id}&record=new`))
const Form = ({ name = 'FICTIONAL form', newRecord }: { name?: string; newRecord?: boolean }) =>
  <RecordForm label={name} language="en" newRecord={newRecord}><CheckedForm language="en" aria-label={name} onSubmit={() => {}}><label>Title<input/></label></CheckedForm></RecordForm>

beforeAll(() => {
  // jsdom has no <dialog> methods.
  HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.setAttribute('open', '') }
  HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.removeAttribute('open') }
})
beforeEach(() => { window.history.replaceState(null, '', list); newForm.mockClear() })
afterEach(() => { clearNewRecord(); vi.useRealTimers() })

describe('vessel field of a new record form', () => {
  it('is the first field of the form New opened, shown once, with the vessel New opened', () => {
    act(() => openNewRecord(fleet, vessel(2).id, newForm))
    expect(newForm).toHaveBeenCalledWith(vessel(2).id)
    render(<Form/>)
    const fields = screen.getAllByTestId('new-record-vessel')
    expect(fields).toHaveLength(1)
    expect(within(fields[0]).getByRole('button', { name: 'Vessel' }).textContent).toContain('FIC-102 · FICTIONAL Tug 2')
    // It stands before the screen's own fields.
    const title = screen.getByRole('textbox', { name: 'Title' })
    expect(fields[0].compareDocumentPosition(title) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('never shows on an existing record: at its own address, marked as one, or on a page New did not open', () => {
    // A form no New opened.
    const first = render(<Form/>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    first.unmount()
    act(() => openNewRecord(fleet, vessel(1).id, newForm))
    // The screen marks the record on screen as an existing one, at the very address New opened.
    const marked = render(<Form name="FICTIONAL existing record" newRecord={false}/>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    marked.unmount()
    // A list that opens its records in place marks them; that mark wins over the form's own.
    const scoped = render(<NewRecordScope.Provider value={false}><Form newRecord/></NewRecordScope.Provider>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    scoped.unmount()
    // An existing record opens at its own address: the hand-over ends there and does not come back.
    act(() => go(`${list}?vessel=${vessel(1).id}&record=30000000-0000-4000-8000-0000000000aa`))
    render(<Form name="FICTIONAL existing record"/>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
  })

  it('is not taken over by a form on the list address when New opens its form in place, unless the screen marks it new', () => {
    // A screen whose New opens the form without an address of its own.
    act(() => openNewRecord(fleet, vessel(1).id, () => {}))
    const unmarked = render(<Form/>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    unmarked.unmount()
    render(<Form newRecord/>)
    expect(screen.getByTestId('new-record-vessel')).toBeVisible()
  })

  it('has no time window: the form New opened shows the field however late it mounts', () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    act(() => openNewRecord(fleet, vessel(1).id, newForm))
    vi.setSystemTime(Date.now() + 10 * 60 * 1000)
    render(<Form/>)
    expect(screen.getByTestId('new-record-vessel')).toBeVisible()
  })

  it('ends when the page leaves the address of the new form', () => {
    act(() => openNewRecord(fleet, vessel(1).id, newForm))
    const view = render(<Form/>)
    expect(screen.getByTestId('new-record-vessel')).toBeVisible()
    act(() => go(list))
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    view.unmount()
    // Coming back to the same address later is not New.
    act(() => go(`${list}?vessel=${vessel(1).id}&record=new`))
    render(<Form/>)
    expect(screen.queryByTestId('new-record-vessel')).toBeNull()
  })

  it('reopens the new form of the chosen vessel and keeps the field for it', async () => {
    const user = userEvent.setup()
    act(() => openNewRecord(fleet, vessel(1).id, newForm))
    const view = render(<Form key="a"/>)
    await user.click(screen.getByRole('button', { name: 'Vessel' }))
    await user.click(screen.getByRole('option', { name: 'FIC-102 · FICTIONAL Tug 2' }))
    expect(newForm).toHaveBeenLastCalledWith(vessel(2).id)
    expect(window.location.search).toContain(vessel(2).id)
    // The screen mounts the form of the other vessel.
    view.rerender(<Form key="b"/>)
    expect(screen.getByRole('button', { name: 'Vessel' }).textContent).toContain('FIC-102')
  })

  it('asks before typed values are dropped, and Stay keeps the form', async () => {
    const user = userEvent.setup()
    act(() => openNewRecord(fleet, vessel(1).id, newForm))
    render(<Form/>)
    await user.type(screen.getByRole('textbox', { name: 'Title' }), 'FICTIONAL title')
    await user.click(screen.getByRole('button', { name: 'Vessel' }))
    await user.click(screen.getByRole('option', { name: 'FIC-102 · FICTIONAL Tug 2' }))
    const question = screen.getByRole('dialog', { hidden: true })
    expect(question.textContent).toContain('The values you entered are not saved')
    await user.click(within(question).getAllByRole('button', { hidden: true })[0])
    expect(newForm).toHaveBeenCalledTimes(1)
    expect((screen.getByRole('textbox', { name: 'Title' }) as HTMLInputElement).value).toBe('FICTIONAL title')
    await user.click(screen.getByRole('button', { name: 'Vessel' }))
    await user.click(screen.getByRole('option', { name: 'FIC-102 · FICTIONAL Tug 2' }))
    await act(async () => { await user.click(within(screen.getByRole('dialog', { hidden: true })).getAllByRole('button', { hidden: true })[1]) })
    expect(newForm).toHaveBeenLastCalledWith(vessel(2).id)
  })

  it('follows a screen that asks its own question before it opens the form of the other vessel (one question, not two)', async () => {
    const user = userEvent.setup()
    // A screen with its own unsaved-changes question (work order, defect, tug job, daily report ...): its New waits for the answer.
    let dirty = true, answer: (() => void) | null = null
    const release = registerUnsavedSource(() => dirty ? 'dirty' : 'clean')
    const asking = vi.fn((id: string) => { const move = () => window.history.pushState(null, '', `${list}/${id}?new=1`); if (dirty) answer = move; else move() })
    try {
      dirty = false
      act(() => openNewRecord(fleet, vessel(1).id, asking))
      dirty = true
      const view = render(<Form key="a"/>)
      await user.click(screen.getByRole('button', { name: 'Vessel' }))
      await user.click(screen.getByRole('option', { name: 'FIC-102 · FICTIONAL Tug 2' }))
      // The field asks nothing itself; the screen's question is open and the form on screen is still the one of vessel 1.
      expect(screen.queryByRole('dialog', { hidden: true })).toBeNull()
      expect(asking).toHaveBeenLastCalledWith(vessel(2).id)
      expect(screen.getByRole('button', { name: 'Vessel' }).textContent).toContain('FIC-101')
      // Discard: the screen moves with its own history entry (no navigation event) and mounts the form of vessel 2.
      act(() => { dirty = false; answer!() })
      view.rerender(<Form key="b"/>)
      expect(screen.getByRole('button', { name: 'Vessel' }).textContent).toContain('FIC-102')
      // An existing record of that vessel is another address: no field there.
      view.unmount()
      act(() => window.history.pushState(null, '', `${list}/${vessel(2).id}?id=30000000-0000-4000-8000-0000000000aa`))
      render(<Form key="c"/>)
      expect(screen.queryByTestId('new-record-vessel')).toBeNull()
    } finally { release() }
  })

  it('shows no vessel outside those New may target', async () => {
    const user = userEvent.setup()
    act(() => openNewRecord([vessel(1)], vessel(1).id, newForm))
    render(<Form/>)
    await user.click(screen.getByRole('button', { name: 'Vessel' }))
    expect(screen.getAllByRole('option').map(o => o.getAttribute('aria-label'))).toEqual(['FIC-101 · FICTIONAL Ship 1'])
  })
})
