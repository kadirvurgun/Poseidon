import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { FollowUpPanel, safetyCopy, safetyRoute } from './SafetyEventsWorkspace'
import { CopyButton } from '../components/CopyButton'
import { BackToList } from '../components/BackToList'

// UAT5 (PO E2E 07.12.2026): T08/T41 tracking code copy and clearing, T39 record address. Synthetic codes only.
const vessel = '11111111-1111-4111-8111-111111111111', eventId = '22222222-2222-4222-8222-222222222222'
const code = 'AAAAAAAAAAAAAAAAAAAAAA.' + 'B'.repeat(43)
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const followUp = { eventNo: 'SE-20261207-22222222', state: 'SUBMITTED', submittedAt: null, messages: [] }
const fetcher = vi.fn()
beforeEach(async () => {
  await changeAppLanguage('en', false)
  fetcher.mockReset()
  fetcher.mockImplementation(async () => json(followUp))
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

it('T39 accepts id as the record parameter of a safety event, never together with event', () => {
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&id=${eventId}`)).toMatchObject({ vessel, event: eventId, invalid: false })
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&id=${eventId}&event=${eventId}`).invalid).toBe(true)
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&id=not-a-guid`).invalid).toBe(true)
})

it('T39 gives an invalid record address a way back to the list', async () => {
  const go = vi.fn()
  render(<BackToList href={`/app/safety-events?vessel=${vessel}`} go={go}/>)
  await userEvent.setup().click(screen.getByRole('button', { name: 'Back to list' }))
  expect(go).toHaveBeenCalledWith(`/app/safety-events?vessel=${vessel}`)
})

it('T08 copies a one-time code to the clipboard and says so', async () => {
  const user = userEvent.setup()
  const write = vi.spyOn(navigator.clipboard, 'writeText').mockResolvedValue(undefined)
  render(<CopyButton value={code}/>)
  await user.click(screen.getByRole('button', { name: 'Copy' }))
  expect(write).toHaveBeenCalledWith(code)
  expect(await screen.findByRole('status')).toHaveTextContent('Copied')
})

it('T08 says when the code could not be copied', async () => {
  const user = userEvent.setup()
  vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('denied'))
  render(<CopyButton value={code}/>)
  await user.click(screen.getByRole('button', { name: 'Copy' }))
  expect(await screen.findByRole('status')).toHaveTextContent('Could not copy')
})

it('T41 clears the code field once the report opens and keeps the code only for its messages', async () => {
  const user = userEvent.setup()
  render(<FollowUpPanel t={safetyCopy.en} csrf="synthetic-only" busy={false}/>)
  const field = screen.getByLabelText('Follow-up code') as HTMLInputElement
  expect(field.type).toBe('password')
  await user.type(field, code)
  await user.click(screen.getByRole('button', { name: 'Open' }))
  expect(await screen.findByText(/SE-20261207-22222222/)).toBeInTheDocument()
  expect(field.value).toBe('')
  expect(screen.getByTestId('follow-up-cleared')).toBeInTheDocument()
  await user.type(screen.getByLabelText('Message'), 'FICTIONAL question')
  await user.click(screen.getByRole('button', { name: 'Send' }))
  await waitFor(() => expect(fetcher).toHaveBeenCalledTimes(2))
  const headers = new Headers((fetcher.mock.calls[1][1] as RequestInit).headers)
  expect(headers.get('X-Safety-Follow-Up')).toBe(code)
  await user.click(screen.getByRole('button', { name: 'Close the report' }))
  expect(screen.queryByText(/SE-20261207-22222222/)).toBeNull()
})
