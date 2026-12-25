import { afterEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { EvidenceWithdrawalPanel } from './EvidenceWithdrawalPanel'
import { blank, type Row, type Withdrawal } from './control-evidence-api'

const vessel = '10000000-0000-4000-8000-000000000001', id = '10000000-0000-4000-8000-000000000002'
const evidence = { id, vesselId: vessel, kind: 'Evidence', revision: 2, version: 7, content: blank() } as unknown as Row
const open = (patch: Partial<Withdrawal> = {}) => { const onDone = vi.fn(); render(<EvidenceWithdrawalPanel vessel={vessel} evidence={evidence} state={{ id, withdrawnAt: null, reason: null, canWithdraw: true, ...patch }} language="en" csrf="synthetic-csrf" locked={false} onDone={onDone}/>); return onDone }
const button = () => screen.getByRole('button', { name: 'Withdraw draft' })
const response = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
afterEach(() => vi.unstubAllGlobals())

it('needs a reason and sends an unanswered request again with the same key', async () => {
  let count = 0; const fetch = vi.fn<(url: string, init: RequestInit) => Promise<Response>>(async () => { if (++count === 1) throw new TypeError('network'); return response({ id, vesselId: vessel, revision: 2, version: 8, withdrawnAt: '2026-12-15T10:00:00Z', reason: 'entered twice' }) })
  vi.stubGlobal('fetch', fetch); const onDone = open(), user = userEvent.setup()
  expect(button()).toBeDisabled(); await user.type(screen.getByLabelText(/^Reason/), ' entered twice '); await user.click(button())
  expect(await screen.findByRole('alert')).toHaveTextContent('the same request is not recorded twice'); expect(onDone).not.toHaveBeenCalled()
  await user.click(button()); await waitFor(() => expect(onDone).toHaveBeenCalledOnce())
  expect(JSON.parse(String(fetch.mock.calls[0][1].body))).toEqual({ expectedVersion: 7, revision: 2, reason: 'entered twice' })
  const key = (i: number) => (fetch.mock.calls[i][1].headers as Record<string, string>)['Idempotency-Key']; expect(key(1)).toBe(key(0))
})
it('says why another person cannot withdraw the draft', () => {
  open({ canWithdraw: false }); expect(button()).toBeDisabled(); expect(button()).toHaveAccessibleDescription(/Only the person who started the draft/); expect(screen.queryByLabelText(/^Reason/)).toBeNull()
})
it('shows a withdrawn draft with its reason and without a command', () => {
  open({ canWithdraw: false, withdrawnAt: '2026-12-15T10:00:00Z', reason: 'entered twice' }); expect(screen.getByRole('note')).toHaveTextContent(/Withdrawn.*entered twice/); expect(screen.queryByRole('button')).toBeNull()
})
it('shows a refusal of the server in words', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response({ code: 'evidence_not_a_draft' }, 409))); const onDone = open(), user = userEvent.setup()
  await user.type(screen.getByLabelText(/^Reason/), 'x'); await user.click(button()); expect(await screen.findByRole('alert')).toHaveTextContent('was submitted or reviewed before'); expect(onDone).not.toHaveBeenCalled()
})
