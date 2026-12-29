import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { OfflineDocumentShelf, type ShelfAccess } from './OfflineDocumentShelf'
import { formatInstant } from '../lib/datetime'
import { decodeOfflineDocumentSnapshot, rememberOfflineIdentity, type ControlledDocumentShelf, type OfflineDocumentShelfState } from './controlled-document-offline'

vi.mock('./api', async original => ({ ...(await original<typeof import('./api')>()), session: vi.fn(async () => ({ authenticated: true, tenantId: tenant, actorId: actor, csrfToken: 'csrf' })) }))

// OFF-04 / RAD-001-AC7: crew open the controlled documents in force from the last synchronized copy, with
// "Revision X · synced: <server time>"; expired, stale and unchecked copies are never presented as current.
const tenant = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555'
const vessel = '11111111-1111-4111-8111-111111111111', doc = '22222222-2222-4222-8222-222222222222', file = '33333333-3333-4333-8333-333333333333'
const other = '66666666-6666-4666-8666-666666666666', third = '77777777-7777-4777-8777-777777777777'
const hash = 'A'.repeat(64)
const item = (patch: Record<string, unknown> = {}) => ({ documentId: doc, code: 'SMS-01', title: 'FICTIONAL mooring procedure', classification: 'INTERNAL', revision: 3,
  effectiveFrom: '2026-12-01T08:00:00+00:00', fileId: file, mime: 'image/png', contentSha256: hash, contentLength: 1200, contentState: 'INCLUDED', ...patch })
const snapshot = (items: Record<string, unknown>[] = [item()], patch: Record<string, unknown> = {}) => decodeOfflineDocumentSnapshot({ vesselId: vessel,
  policyVersion: 'controlled-document-offline-v1', snapshotAt: '2026-12-13T08:00:00+00:00', notAfter: '2026-12-14T20:00:00+00:00', maxItems: 50, maxContentBytes: 33554432,
  itemCount: items.length, contentBytes: items.filter(x => x.contentState === 'INCLUDED').reduce((n, x) => n + (x.contentLength as number), 0), omittedCount: 0,
  truncated: items.some(x => x.contentState === 'OVER_QUOTA'), items, classification: 'ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval', ...patch }, vessel)
const stored = { documentId: doc, revision: 3, contentSha256: hash, contentLength: 1200, mime: 'image/png', attribution: 'SMS-01 r3 · copy 1234abcd' }

function fakeShelf(state: OfflineDocumentShelfState | null, content: () => Promise<Uint8Array<ArrayBuffer>> = async () => new Uint8Array([1, 2, 3])) {
  const shelf = { read: vi.fn(async () => state), content: vi.fn(content), synchronize: vi.fn(), close: vi.fn() }
  const access: ShelfAccess = { open: vi.fn(async () => shelf as unknown as ControlledDocumentShelf) }
  return { shelf, access }
}
const serverAnswer = (value: unknown) => vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(value))))
const rawServer = (revision: number) => ({ vesselId: vessel, policyVersion: 'controlled-document-offline-v1', snapshotAt: '2026-12-13T10:00:00+00:00',
  notAfter: '2026-12-14T22:00:00+00:00', maxItems: 50, maxContentBytes: 33554432, itemCount: 1, contentBytes: 1200, omittedCount: 0, truncated: false,
  items: [item({ revision })], classification: 'ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval' })
const at = (iso: string) => () => Date.parse(iso)

describe('OFF-04 offline controlled document shelf', () => {
  beforeEach(() => { rememberOfflineIdentity({ tenantId: tenant, actorId: actor }); URL.createObjectURL = vi.fn(() => 'blob:offline'); URL.revokeObjectURL = vi.fn() })
  afterEach(() => { vi.unstubAllGlobals(); rememberOfflineIdentity(null) })

  it('offline: lists the copy with "Revision X · synced: <server time>" and opens it read-only, without any sync or edit action', async () => {
    const { access, shelf } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    const row = await screen.findByTestId('offline-document-' + doc)
    const synced = formatInstant('2026-12-13T08:00:00Z', { locale: 'en' })
    expect(within(row).getByTestId('offline-document-band')).toHaveTextContent(`Revision 3 · synced: ${synced}`)
    expect(row).toHaveAttribute('data-window', 'valid')
    expect(row).toHaveAttribute('data-freshness', 'unknown')
    expect(screen.getByTestId('offline-document-offline')).toHaveTextContent(/may not be current/)
    expect(screen.queryByRole('button', { name: 'Update offline copy' })).not.toBeInTheDocument()
    await userEvent.click(within(row).getByRole('button', { name: 'Open' }))
    const viewer = await screen.findByTestId('offline-document-viewer')
    expect(viewer).toHaveTextContent(`SMS-01 · Revision 3 · synced: ${synced}`)
    expect(within(viewer).getByRole('img')).toHaveAttribute('src', 'blob:offline')
    expect(viewer).toHaveTextContent('SMS-01 r3 · copy 1234abcd')
    expect(shelf.content).toHaveBeenCalledWith(stored)
    expect(screen.queryByRole('button', { name: /acknowledge|approve|edit/i })).not.toBeInTheDocument()
  })

  it('an expired copy (now > notAfter) is labelled expired, never current', async () => {
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access} now={at('2026-12-15T00:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-expired')).toHaveTextContent(/expired .* it is not current/)
    expect(screen.getByTestId('offline-document-shelf')).toHaveAttribute('data-window', 'expired')
    expect(screen.getByTestId('offline-document-' + doc)).toHaveAttribute('data-window', 'expired')
  })

  it('a device clock earlier than the server snapshot time is suspect, not current', async () => {
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access} now={at('2026-12-12T00:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-clock')).toHaveAttribute('role', 'alert')
  })

  it('back online: a newer revision on the server marks the stored document "not current"', async () => {
    serverAnswer(rawServer(4))
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline={false} shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-stale')).toHaveTextContent('Not current: revision 4 is now in force on the server.')
    expect(screen.getByTestId('offline-document-' + doc)).toHaveAttribute('data-freshness', 'stale')
    expect(screen.getByRole('button', { name: 'Update offline copy' })).toBeEnabled()
  })

  it('back online with the same revision is current; a server failure leaves currency unchecked', async () => {
    serverAnswer(rawServer(3))
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    const view = render(<OfflineDocumentShelf vessel={vessel} language="en" offline={false} shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    await waitFor(() => expect(screen.getByTestId('offline-document-' + doc)).toHaveAttribute('data-freshness', 'current'))
    view.unmount()
    vi.stubGlobal('fetch', vi.fn(async () => new Response('{}', { status: 503 })))
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline={false} shelfAccess={fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] }).access} now={at('2026-12-13T12:00:00Z')}/>)
    expect(await screen.findByText('Currency not checked: no server answer.')).toBeVisible()
  })

  it('restricted and over-quota documents are listed as not copied and the truncation is announced', async () => {
    const value = snapshot([item(), item({ documentId: other, code: 'SSP-01', classification: 'RESTRICTED', contentState: 'DOWNLOAD_RESTRICTED' }),
      item({ documentId: third, code: 'ZZ-01', contentState: 'OVER_QUOTA' })])
    const { access } = fakeShelf({ snapshot: value, stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-truncated')).toHaveTextContent('Quota limit: 2 document(s)')
    expect(within(screen.getByTestId('offline-document-' + other)).getByText(/classification does not allow/)).toBeVisible()
    expect(within(screen.getByTestId('offline-document-' + third)).getByText(/device quota is full/)).toBeVisible()
    expect(within(screen.getByTestId('offline-document-' + other)).queryByRole('button', { name: 'Open' })).not.toBeInTheDocument()
  })

  it('QA finding 6: a revision the device could not store is "not available offline" with its reason, never a current copy', async () => {
    serverAnswer(rawServer(3))
    const value = snapshot([item(), item({ documentId: other, code: 'SMS-02', revision: 5 })], { contentBytes: 2400 })
    const { access, shelf } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    shelf.synchronize.mockResolvedValue({ snapshot: value, stored: [stored], notStored: [{ documentId: other, revision: 5, state: 'NOT_STORED', reason: 'NOT_FOUND' }] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline={false} shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Update offline copy' }))
    expect(await screen.findByTestId('offline-document-partial')).toHaveTextContent('Offline copy updated; 1 document(s) could not be stored on this device')
    const row = screen.getByTestId('offline-document-' + other)
    expect(row).toHaveAttribute('data-copy', 'notStored')
    expect(row).toHaveAttribute('data-freshness', 'notStored')
    expect(within(row).getByTestId('offline-document-not-stored')).toHaveAttribute('data-reason', 'NOT_FOUND')
    expect(within(row).getByTestId('offline-document-not-stored')).toHaveTextContent("Not available offline: the server could not provide this revision's file.")
    expect(within(row).getByTestId('offline-document-band-missing')).toHaveTextContent('Revision 5 · not available offline')
    expect(within(row).queryByTestId('offline-document-band')).not.toBeInTheDocument()
    expect(within(row).queryByRole('button', { name: 'Open' })).not.toBeInTheDocument()
    expect(screen.getByTestId('offline-document-' + doc)).toHaveAttribute('data-copy', 'stored')
  })

  it('QA finding 6: offline, a stored not-stored entry keeps its reason; a failed sync says the previous copy is kept', async () => {
    const value = snapshot([item(), item({ documentId: other, code: 'SMS-02', revision: 5 })], { contentBytes: 2400 })
    const { access } = fakeShelf({ snapshot: value, stored: [stored], notStored: [{ documentId: other, revision: 5, state: 'NOT_STORED', reason: 'STORAGE_FAILED' }] })
    const view = render(<OfflineDocumentShelf vessel={vessel} language="tr" offline shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-not-stored')).toHaveTextContent('Çevrimdışı kullanılamaz: bu cihaz kopyayı saklayamadı.')
    view.unmount()
    serverAnswer(rawServer(3))
    const failing = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    failing.shelf.synchronize.mockRejectedValue(new TypeError('Failed to fetch'))
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline={false} shelfAccess={failing.access} now={at('2026-12-13T12:00:00Z')}/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Update offline copy' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('the previous copy is kept')
    expect(within(screen.getByTestId('offline-document-' + doc)).getByTestId('offline-document-band')).toBeVisible()
  })

  it('a copy that fails its integrity check is not shown', async () => {
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] }, async () => { throw new Error('offline_copy_hash_mismatch') })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access} now={at('2026-12-13T12:00:00Z')}/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Open' }))
    expect(await screen.findByTestId('offline-document-invalid')).toHaveTextContent(/integrity check/)
    expect(screen.queryByRole('img')).not.toBeInTheDocument()
  })

  it('without an identity verified online in this tab the copy stays closed', async () => {
    rememberOfflineIdentity(null)
    const { access } = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="en" offline shelfAccess={access}/>)
    expect(await screen.findByTestId('offline-document-no-identity')).toHaveTextContent(/only after you have signed in online/)
    expect(access.open).not.toHaveBeenCalled()
  })

  it('no copy yet and a Turkish band label', async () => {
    const { access } = fakeShelf(null)
    render(<OfflineDocumentShelf vessel={vessel} language="tr" offline shelfAccess={access}/>)
    expect(await screen.findByTestId('offline-document-empty')).toBeVisible()
    const filled = fakeShelf({ snapshot: snapshot(), stored: [stored], notStored: [] })
    render(<OfflineDocumentShelf vessel={vessel} language="tr" offline shelfAccess={filled.access} now={at('2026-12-13T12:00:00Z')}/>)
    expect(await screen.findByTestId('offline-document-band')).toHaveTextContent(/^Revizyon 3 · senkron: /)
  })
})
