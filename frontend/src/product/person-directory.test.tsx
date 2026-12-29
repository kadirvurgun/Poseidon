import { render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { PersonRef, resetPersonDirectory } from './person-directory'

// UAT5-SCREENS-20261207 (PO T20/T28/T34): people by name, one batched server read, the id never shown as a name. Synthetic ids only.
const named = '10000000-0000-4000-8000-0000000000a1', hidden = '10000000-0000-4000-8000-0000000000a2', unlinked = '10000000-0000-4000-8000-0000000000a3'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
beforeEach(async () => { await changeAppLanguage('tr', false); resetPersonDirectory() })
afterEach(() => vi.unstubAllGlobals())

describe('PersonRef', () => {
  it('labels several accounts with one read: name, hidden, no linked person', async () => {
    const fetcher = vi.fn(async () => json({ items: [{ accountId: named, displayName: 'Örnek Kişi', nameState: 'Visible' },
      { accountId: hidden, displayName: null, nameState: 'Restricted' }, { accountId: unlinked, displayName: null, nameState: 'NotLinked' }] }))
    vi.stubGlobal('fetch', fetcher)
    render(<p><PersonRef id={named}/> <PersonRef id={hidden}/> <PersonRef id={unlinked}/></p>)
    expect(await screen.findByText('Örnek Kişi')).toBeTruthy()
    expect(screen.getByText('Adı gizli kişi')).toBeTruthy()
    expect(screen.getAllByText('Adı tanımsız kişi')[0]).toBeTruthy()
    expect(fetcher).toHaveBeenCalledTimes(1)
    expect(String((fetcher.mock.calls[0] as unknown[])[0])).toBe(`/api/v1/people/accounts?id=${named}&id=${hidden}&id=${unlinked}`)
    expect(document.body.textContent).not.toContain(named)
    expect(document.body.textContent).not.toContain('10000000')
  })

  it('says "Siz" for the signed-in account and keeps the plain sentence when the read fails or breaks the contract', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json({ items: [{ accountId: named, displayName: 'Örnek Kişi', nameState: 'Restricted' }] })))
    render(<p><PersonRef id={hidden} self={hidden}/> <PersonRef id={named}/></p>)
    expect(screen.getByText('Siz')).toBeTruthy()
    await waitFor(() => expect(screen.getAllByText('Adı tanımsız kişi')[0]).toBeTruthy())
    expect(screen.queryByText('Örnek Kişi')).toBeNull() // a name with a non-visible state is a contract failure, never shown
  })

  it('shows free text the record holds as it is', () => {
    vi.stubGlobal('fetch', vi.fn())
    render(<PersonRef id="Company DPA office"/>)
    expect(screen.getByText('Company DPA office')).toBeTruthy()
  })
})
