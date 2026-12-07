import { render, screen } from '@testing-library/react'
import { beforeEach, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ReturnedNotice } from './ReturnedNotice'

beforeEach(async () => { await changeAppLanguage('en', false) })
const event = (state: string, reason: string | null, savedAt: string) => ({ state, reason, savedAt, actorId: 'r-1' })

// UAT2 T35: the preparer sees the latest return reason above the record, not only in the closed history.
it('shows the latest return reason, by whom, for a returned record', () => {
  render(<ReturnedNotice state="RETURNED" person={() => 'FICTIONAL reviewer'} history={[event('IN_REVIEW', null, '2026-12-06T10:00:00Z'),
    event('RETURNED', 'FICTIONAL first reason', '2026-12-06T11:00:00Z'), event('IN_REVIEW', null, '2026-12-06T12:00:00Z'), event('RETURNED', 'FICTIONAL latest reason', '2026-12-06T13:00:00Z')]}/>)
  expect(screen.getByRole('alert')).toHaveTextContent('This record was returned for correction.')
  expect(screen.getByRole('alert')).toHaveTextContent('Reason for return: FICTIONAL latest reason')
  expect(screen.getByRole('alert')).toHaveTextContent('FICTIONAL reviewer')
})

it('stays silent once the record is no longer returned', () => {
  const { container } = render(<ReturnedNotice state="IN_REVIEW" person={() => 'x'} history={[event('RETURNED', 'FICTIONAL reason', '2026-12-06T11:00:00Z')]}/>)
  expect(container).toBeEmptyDOMElement()
})

// UAT5 T36: a correction saved after the return keeps the state RETURNED, but the notice says it was edited and is not yet resubmitted.
it('says edited, not yet resubmitted after a correction is saved', () => {
  render(<ReturnedNotice state="RETURNED" person={() => 'FICTIONAL reviewer'} history={[event('IN_REVIEW', null, '2026-12-06T10:00:00Z'),
    event('RETURNED', 'FICTIONAL reason', '2026-12-06T11:00:00Z'), event('RETURNED', null, '2026-12-06T12:00:00Z')]}/>)
  expect(screen.getByRole('alert')).toHaveAttribute('data-state', 'returned-edited')
  expect(screen.getByTestId('returned-edited')).toHaveTextContent('Returned · edited, not yet resubmitted')
})

it('does not claim an edit while nothing changed after the return', () => {
  render(<ReturnedNotice state="RETURNED" person={() => 'x'} history={[event('RETURNED', 'FICTIONAL reason', '2026-12-06T11:00:00Z')]}/>)
  expect(screen.queryByTestId('returned-edited')).toBeNull()
})
