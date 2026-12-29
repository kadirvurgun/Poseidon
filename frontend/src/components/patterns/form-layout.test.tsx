import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../../i18n'
import { navigateTo } from '../../product/app-navigation'
import { sectionNotes } from '../../product/fact-notes'
import { EnterpriseFactField, type Fact, EnterpriseField, EnterpriseFormGrid } from '../../product/EnterprisePatterns'
import { HrForm, type HrCopy } from '../../product/hr-shared'
import { leaveThen, releaseLeaveGuards } from '../../product/leave-guard'
import { useLeaveGuard } from '../../product/use-leave-guard'
import { RecordFacts } from './RecordFacts'
import { RecordForm, RecordFormActions, RecordFormSection, useFailureCount, useFormAttempt } from './RecordForm'

// DESIGN-06: one layout, one action bar and one question before unsaved values are left, for every record form.
beforeEach(async () => { await changeAppLanguage('en', false); history.replaceState(null, '', '/app/start'); HTMLDialogElement.prototype.showModal = function () { this.open = true }; HTMLDialogElement.prototype.close = function () { this.open = false } })
afterEach(() => { releaseLeaveGuards(); vi.restoreAllMocks() })

it('keeps the older form frame unchanged unless the screen asks for columns', () => {
  const { container } = render(<><RecordForm label="Old"><RecordFormSection title="Old part"><i/></RecordFormSection><RecordFormActions label="Old actions"/></RecordForm><EnterpriseFormGrid/></>)
  expect(container.querySelector('.record-form--columns, .form-section, .form-grid, .record-form-actions--sticky')).toBeNull()
})

it('titles a section, marks a required field in words and carries the width of a field', () => {
  render(<RecordForm columns label="Form"><RecordFormSection columns title="Dates"><EnterpriseField label="Start" htmlFor="start" size="short" required rowStart><input id="start"/></EnterpriseField></RecordFormSection>
    <RecordFormSection columns fieldset disabled title="Locked"><input aria-label="Closed"/></RecordFormSection></RecordForm>)
  expect(within(screen.getByRole('region', { name: 'Dates' })).getByLabelText('Start (required)').parentElement).toHaveAttribute('data-size', 'short')
  expect(screen.getByLabelText('Start (required)').parentElement).toHaveAttribute('data-row-start', 'true')
  expect(within(screen.getByRole('group', { name: 'Locked' })).getByLabelText('Closed')).toBeDisabled()
})

function FactHost({ onFact, allowUnknown, initial = { state: 'Missing', value: null } }: { onFact?: (fact: Fact) => void; allowUnknown?: boolean; initial?: Fact }) { const [fact, setFact] = useState<Fact>(initial)
  return <EnterpriseFactField id="n" label="Number" stateLabel="Number state" fact={fact} allowUnknown={allowUnknown} words={state => state} onFact={next => { setFact(next); onFact?.(next) }}>{input => <input {...input}/>}</EnterpriseFactField> }
// UAT-QA-020: one input per field; no second state box.
it('shows one input per field and no state box unless Unknown is a meaningful answer', () => {
  render(<FactHost/>)
  expect(screen.getByLabelText('Number')).toHaveAttribute('id', 'n'); expect(screen.queryByRole('combobox')).toBeNull(); expect(screen.queryByRole('checkbox')).toBeNull()
})

it('derives the state from the field: a value is Known, an emptied field is Missing again', () => {
  const sent = vi.fn(); render(<FactHost onFact={sent}/>)
  const number = () => screen.getByLabelText('Number')
  expect(number()).toBeEnabled(); expect(sent).not.toHaveBeenCalled()
  fireEvent.change(number(), { target: { value: 'FIC-7' } }); expect(sent).toHaveBeenLastCalledWith({ state: 'Known', value: 'FIC-7' })
  fireEvent.change(number(), { target: { value: '' } }); expect(sent).toHaveBeenLastCalledWith({ state: 'Missing', value: null })
})

it('offers Unknown inside the field where allowed, keeps the typed text aside and never sends it', () => {
  const sent = vi.fn(); render(<FactHost onFact={sent} allowUnknown/>)
  const number = () => screen.getByLabelText('Number'), unknown = () => screen.getByRole('checkbox', { name: 'Number: Unknown' })
  fireEvent.change(number(), { target: { value: 'FIC-7' } }); expect(unknown()).not.toBeChecked()
  fireEvent.click(unknown()); expect(sent).toHaveBeenLastCalledWith({ state: 'Unknown', value: null }); expect(number()).toHaveValue(''); expect(number()).toBeDisabled()
  expect(number()).toHaveAccessibleDescription(/This value is not saved.*FIC-7/)
  fireEvent.click(unknown()); expect(sent).toHaveBeenLastCalledWith({ state: 'Known', value: 'FIC-7' }); expect(screen.queryByRole('status')).toBeNull()
})

it('keeps a saved Unknown visible and checked even where Unknown is not offered for new values (never silently Missing)', () => {
  const sent = vi.fn(); render(<FactHost onFact={sent} initial={{ state: 'Unknown', value: null }}/>)
  expect(screen.getByRole('checkbox', { name: 'Number: Unknown' })).toBeChecked(); expect(sent).not.toHaveBeenCalled()
})

it('says shared help once per section and links it to its fields, and leaves single help at the field', () => {
  const { notes, of } = sectionNotes('s', [['a', 'Shared'], ['b', 'Shared'], ['c', 'Own']])
  expect(notes).toEqual([{ id: 's-note-0', text: 'Shared', mark: '¹' }]); expect(of('a')).toEqual({ hint: null, describedBy: 's-note-0', mark: '¹' }); expect(of('c')).toEqual({ hint: 'Own' })
  expect(sectionNotes('s', [['a', 'All'], ['b', 'All']]).notes[0].mark).toBe('')
})

it('shows the facts of a record in titled groups', () => {
  render(<RecordFacts groups={[{ title: 'Plan', items: [{ label: 'Yard', value: 'FICTIONAL yard' }, { label: 'Note', value: 'Unknown', size: 'full' }] }]}/>)
  expect(screen.getByRole('heading', { name: 'Plan' })).toBeInTheDocument()
  expect(screen.getByText('Unknown').parentElement).toHaveAttribute('data-size', 'full')
})

it('says in the bar how many fields are open and leads to the first one', () => {
  render(<><input id="a"/><input id="b"/><RecordFormActions sticky label="Save the record" start={<button>Cancel</button>} submit={<button disabled>Save</button>}
    problems={[{ fieldId: 'b', label: 'B', message: 'x' }, { fieldId: 'a', label: 'A', message: 'x' }]}/></>)
  const bar = screen.getByRole('group', { name: 'Save the record' }), [fix, cancel, save] = within(bar).getAllByRole('button')
  expect(fix).toHaveTextContent('2'); expect(cancel).toHaveTextContent('Cancel'); expect(save).toHaveTextContent('Save')
  fireEvent.click(fix); expect(document.getElementById('b')).toHaveFocus()
})

it('keeps the scroll room of the page for the bar only while the bar is there', () => {
  const { unmount } = render(<RecordFormActions sticky/>)
  expect(document.documentElement.style.scrollPaddingBlockEnd).not.toBe(''); unmount(); expect(document.documentElement.style.scrollPaddingBlockEnd).toBe('')
})

it('counts each failed save once', () => {
  const one = {}, two = {}
  function Host({ failure }: { failure: unknown }) { return <p>{useFailureCount(failure)}</p> }
  const { rerender, container } = render(<Host failure={null}/>), shows = (failure: unknown, n: string) => { rerender(<Host failure={failure}/>); expect(container).toHaveTextContent(n) }
  shows(one, '1'); shows(one, '1'); shows(null, '1'); shows(two, '2')
})

function Dirty() { const [text, setText] = useState(''), leaving = useLeaveGuard(text !== ''); return <><input aria-label="Text" value={text} onChange={e => setText(e.target.value)}/>{leaving}</> }
const type = () => fireEvent.change(screen.getByLabelText('Text'), { target: { value: 'FICTIONAL' } })

it('leaves a clean form at once and asks in the page before typed values are left', () => {
  render(<Dirty/>); const step = vi.fn(), browser = vi.spyOn(window, 'confirm')
  act(() => leaveThen(step)); expect(step).toHaveBeenCalledTimes(1)
  type(); act(() => leaveThen(step)); expect(step).toHaveBeenCalledTimes(1)
  const [stay] = within(screen.getByRole('dialog')).getAllByRole('button'); fireEvent.click(stay)
  expect(screen.queryByRole('dialog')).toBeNull(); expect(screen.getByLabelText('Text')).toHaveValue('FICTIONAL'); expect(step).toHaveBeenCalledTimes(1)
  act(() => leaveThen(step)); fireEvent.click(within(screen.getByRole('dialog')).getAllByRole('button')[1])
  expect(step).toHaveBeenCalledTimes(2); expect(browser).not.toHaveBeenCalled()
})

it('asks for links and for Back, and not after the values were saved', async () => {
  history.replaceState(null, '', '/app/list'); history.pushState(null, '', '/app/form'); render(<Dirty/>); type()
  act(() => navigateTo('/app/other')); expect(screen.getByRole('dialog')).toBeInTheDocument(); expect(location.pathname).toBe('/app/form')
  fireEvent.click(within(screen.getByRole('dialog')).getAllByRole('button')[0])
  act(() => history.back()); await screen.findByRole('dialog'); expect(location.pathname).toBe('/app/form')
  fireEvent.click(within(screen.getByRole('dialog')).getAllByRole('button')[1]); await waitFor(() => expect(location.pathname).toBe('/app/list'))
  const step = vi.fn(); releaseLeaveGuards(); act(() => leaveThen(step)); expect(screen.queryByRole('dialog')).toBeNull(); expect(step).toHaveBeenCalled()
})

it('refuses an empty required field of a page form at the field and in a focused summary, and sends nothing', async () => {
  const send = vi.fn(), cancel = vi.fn(), t = { required: 'Fill this in', f_code: 'Code', f_note: 'Note' } as unknown as HrCopy
  render(<HrForm page t={t} id="v" label="Voyage" submit="Save" disabled={false} onCancel={cancel} onSubmit={send} sections={[{ title: 'Details', fields: ['code'] }]} fields={[{ name: 'code', required: true }, { name: 'note', kind: 'area' }]}/>)
  fireEvent.submit(screen.getByRole('form', { name: 'Voyage' })); expect(send).not.toHaveBeenCalled()
  expect(screen.getByLabelText('Code (required)')).toHaveAttribute('aria-invalid', 'true')
  await waitFor(() => expect(document.activeElement).toHaveTextContent('Fill this in'))
  fireEvent.change(screen.getByLabelText('Code (required)'), { target: { value: 'FIC-V1' } }); fireEvent.submit(screen.getByRole('form', { name: 'Voyage' }))
  expect(send).toHaveBeenCalledWith({ code: 'FIC-V1', note: null })
  fireEvent.click(screen.getByRole('button', { name: 'Cancel' })); expect(cancel).toHaveBeenCalled()
})

function AttemptHost({ onSave }: { onSave: () => void }) {
  const [text, setText] = useState(''), check = useFormAttempt(text ? [] : [{ fieldId: 'name', label: 'Name', message: 'Missing' }])
  return <RecordForm columns label="Form" errors={check.shown} errorAttempt={check.attempt}><form noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) onSave() }}>
    <input id="name" aria-label="Name" required value={text} onChange={e => setText(e.target.value)}/><em>{check.of('name')}</em>
    <RecordFormActions sticky label="Bar" problems={check.shown} submit={<button>Save</button>}/></form></RecordForm>
}
it('leaves Save open on an untouched form, names the gaps on the first press and sends only a complete form', () => {
  const save = vi.fn(); render(<AttemptHost onSave={save}/>)
  const button = screen.getByRole('button', { name: 'Save' }); expect(button).toBeEnabled(); expect(screen.queryByText('Fix 1 field')).toBeNull()
  fireEvent.click(button); expect(save).not.toHaveBeenCalled(); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
  expect(screen.getByText('Missing')).toBeInTheDocument(); expect(screen.getByRole('button', { name: 'Fix 1 field' })).toBeInTheDocument()
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'x' } }); expect(screen.queryByText('Fix 1 field')).toBeNull()
  // Emptied again while typing: the message returns, the focus stays in the field.
  screen.getByLabelText('Name').focus(); fireEvent.change(screen.getByLabelText('Name'), { target: { value: '' } }); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toBeInTheDocument()
  expect(screen.getByLabelText('Name')).toHaveFocus(); fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'x' } })
  fireEvent.click(button); expect(save).toHaveBeenCalledOnce()
})

it('names the open field again with the focus for a failed save that follows a successful one', () => {
  const save = vi.fn(); render(<AttemptHost onSave={save}/>)
  const button = screen.getByRole('button', { name: 'Save' }), name = () => screen.getByLabelText('Name')
  fireEvent.click(button); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
  fireEvent.change(name(), { target: { value: 'x' } }); fireEvent.click(button); expect(save).toHaveBeenCalledOnce()
  // Emptied while typing: nothing red and no jump of the focus until Save is pressed again.
  name().focus(); fireEvent.change(name(), { target: { value: '' } }); expect(screen.queryByRole('group', { name: 'Fix 1 field' })).toBeNull(); expect(name()).toHaveFocus()
  fireEvent.click(button); expect(save).toHaveBeenCalledOnce(); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
})

function DateHost({ onSave }: { onSave: (body: { due: string; done: string }) => void }) {
  const [due, setDue] = useState(''), [done, setDone] = useState(''), check = useFormAttempt(due ? [] : [{ fieldId: 'due', label: 'Due date', message: 'Missing' }])
  return <RecordForm columns label="Dates" errors={check.shown} errorAttempt={check.attempt}><form aria-label="Dates" noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) onSave({ due, done }) }}>
    <label htmlFor="due">Due date</label><input id="due" type="date" required value={due} onChange={e => setDue(e.target.value)}/>
    <label htmlFor="done">Done on</label><input id="done" type="date" value={done} onChange={e => setDone(e.target.value)}/>
    <button>Save</button></form></RecordForm>
}
/** jsdom cannot hold a half-typed date; the browser reports one as badInput with an empty value. */
const halfTyped = (input: HTMLElement, bad: boolean) => Object.defineProperty(input, 'validity', { configurable: true, get: () => ({ badInput: bad, valid: !bad }) })
it('never sends a half-typed date: a required and an optional one are named with the focus on the summary', () => {
  const save = vi.fn(); render(<DateHost onSave={save}/>)
  const due = screen.getByLabelText('Due date'), done = screen.getByLabelText('Done on'), button = screen.getByRole('button', { name: 'Save' })
  halfTyped(due, true); halfTyped(done, true); fireEvent.click(button)
  expect(save).not.toHaveBeenCalled(); expect(screen.getByRole('group', { name: 'Fix 2 fields' })).toHaveFocus()
  expect(due).toHaveAttribute('aria-invalid', 'true'); expect(done).toHaveAttribute('aria-invalid', 'true')
  expect(screen.getByRole('link', { name: /^Done on: / })).toBeInTheDocument()
  // The required date is finished; the optional one stays half typed and still stops the save.
  halfTyped(due, false); fireEvent.change(due, { target: { value: '2026-12-20' } }); expect(due).not.toHaveAttribute('aria-invalid')
  fireEvent.click(button); expect(save).not.toHaveBeenCalled(); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
  // Cleared, the optional date is no longer half typed: the save goes out with it empty.
  halfTyped(done, false); fireEvent.change(done, { target: { value: '' } }); fireEvent.input(done)
  fireEvent.click(button); expect(save).toHaveBeenCalledWith({ due: '2026-12-20', done: '' })
})
it('lets the save go out once a typed date is emptied with the picker Clear button (browsers without badInput)', () => {
  const save = vi.fn(); render(<DateHost onSave={save}/>)
  const due = screen.getByLabelText('Due date'), done = screen.getByLabelText('Done on'), button = screen.getByRole('button', { name: 'Save' })
  fireEvent.change(due, { target: { value: '2026-12-20' } })
  // Digits typed into the optional date leave an empty value and no badInput: the typed mark stops the save.
  halfTyped(done, false); fireEvent.keyDown(done, { key: '1' }); expect(done.dataset.typed).toBe('true')
  fireEvent.click(button); expect(save).not.toHaveBeenCalled(); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
  // The picker's Clear fires an input event without badInput and without any key: the mark goes and the save is sent.
  fireEvent.input(done); expect(done.dataset.typed).toBeUndefined()
  fireEvent.click(button); expect(save).toHaveBeenCalledWith({ due: '2026-12-20', done: '' })
})
it('stops a half-typed date also in a form outside RecordForm, and the browser names it', () => {
  const save = vi.fn(); render(<form aria-label="Plain" noValidate onSubmit={e => { e.preventDefault(); save() }}><label htmlFor="p">On</label><input id="p" type="date"/><button>Go</button></form>)
  const input = screen.getByLabelText('On'), report = vi.fn(() => false); halfTyped(input, true); Object.assign(input, { reportValidity: report })
  fireEvent.click(screen.getByRole('button', { name: 'Go' })); expect(save).not.toHaveBeenCalled(); expect(report).toHaveBeenCalled()
})
