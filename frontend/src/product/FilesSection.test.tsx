import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { FilesSection } from './FilesSection'
import { acceptedType, decodeRecordFiles, safeFileName } from './record-files-api'

// UAT QA-055 (30.12.2026): the common Files section of a certificate and an invoice.
const vessel = '20000000-0000-0000-0000-000000000001', cert = '20000000-0000-0000-0000-000000000002', invoice = '20000000-0000-0000-0000-000000000003'
const fileId = '20000000-0000-0000-0000-000000000004'
const owner = { kind: 'certificate' as const, vessel, id: cert }
const row = (o: Partial<Record<string, unknown>> = {}) => ({ id: fileId, ownerKind: 'CERTIFICATE', ownerId: cert, name: 'IOPP certificate.pdf', mime: 'application/pdf', length: 2048,
  state: 'CleanTransport', createdAt: '2026-12-30T08:00:00Z', uploadedByYou: true, canWithdraw: true, version: 7, ...o })
const list = (o: Partial<Record<string, unknown>> = {}) => ({ items: [row()], canWrite: true, available: true, maxBytes: 10485760, allowedTypes: ['application/pdf', 'image/png', 'image/jpeg'], truncated: false, ...o })
const response = (value: unknown, status = 200) => ({ ok: status < 300, status, json: async () => value, arrayBuffer: async () => new ArrayBuffer(2048) }) as unknown as Response
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('record files contract', () => {
  it('accepts only the closed shape of the owner it was asked for', () => {
    expect(decodeRecordFiles(list(), owner).items[0].name).toBe('IOPP certificate.pdf')
    expect(() => decodeRecordFiles(list({ items: [row({ ownerId: invoice })] }), owner)).toThrow()
    expect(() => decodeRecordFiles(list({ items: [row({ ownerKind: 'INVOICE' })] }), owner)).toThrow()
    expect(() => decodeRecordFiles(list({ items: [row({ mime: 'text/html' })] }), owner)).toThrow()
    expect(() => decodeRecordFiles({ ...list(), extra: true }, owner)).toThrow()
    // m1: the truncation flag is part of the closed shape; the server caps documents at 50 and own attempts at 10.
    expect(() => decodeRecordFiles({ ...list(), truncated: undefined }, owner)).toThrow()
    expect(decodeRecordFiles(list({ truncated: true }), owner).truncated).toBe(true)
    expect(() => decodeRecordFiles(list({ items: Array.from({ length: 11 }, (_, i) => row({ id: `20000000-0000-0000-0000-0000000001${String(i).padStart(2, '0')}`, state: 'Pending' })) }), owner)).toThrow()
    expect(() => decodeRecordFiles(list({ items: [row({ state: 'Withdrawn' })] }), owner)).toThrow()
  })
  it('keeps the name inside the server rule and maps types by declared type or extension', () => {
    expect(safeFileName('Fatura #12 (son).PDF', 'application/pdf')).toBe('Fatura _12 _son_.pdf')
    expect(safeFileName('scan.v2.final.jpeg', 'image/jpeg')).toBe('scan_v2_final.jpg')
    expect(safeFileName('.pdf', 'application/pdf')).toBe('document.pdf')
    expect(acceptedType({ name: 'a.docx', type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }, ['application/pdf'])).toBeNull()
    expect(acceptedType({ name: 'photo.JPG', type: '' }, ['image/jpeg'])).toBe('image/jpeg')
  })
})

describe('FilesSection', () => {
  it('lists the files of the record and offers open and withdraw by rights', async () => {
    const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => response(list())); vi.stubGlobal('fetch', fetch)
    render(<FilesSection owner={owner} language="en"/>)
    const item = await screen.findByText('IOPP certificate.pdf')
    expect(String(fetch.mock.calls[0][0])).toBe(`/api/v1/vessels/${vessel}/certificates/${cert}/files`)
    const li = item.closest('li')!
    expect(within(li).getByRole('button', { name: 'Open' })).toBeEnabled()
    expect(within(li).getByRole('button', { name: 'Remove' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Add file' })).toBeEnabled()
    expect(screen.getByText(/Accepted types: PDF, PNG, JPEG/)).toBeVisible()
  })
  it('shows no upload or withdraw to a reader without write rights', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => response(list({ canWrite: false, items: [row({ ownerKind: 'INVOICE', ownerId: invoice, canWithdraw: false, uploadedByYou: false })] }))))
    render(<FilesSection owner={{ kind: 'invoice', id: invoice }} language="en"/>)
    expect(await screen.findByRole('button', { name: 'Open' })).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Remove' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Add file' })).toBeNull()
  }, 10000)
  it('refuses an unsupported type before sending and says which types are accepted', async () => {
    const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => response(list({ items: [] }))); vi.stubGlobal('fetch', fetch)
    const user = userEvent.setup({ applyAccept: false })
    const { container } = render(<FilesSection owner={owner} language="en"/>)
    await screen.findByText('No files are attached to this record yet.')
    await user.upload(container.querySelector('input[type=file]') as HTMLInputElement, new File(['x'], 'notes.docx', { type: 'application/msword' }))
    expect(screen.getByRole('alert')).toHaveTextContent('This file is not accepted. Upload only PDF, PNG, JPEG up to 10.0 MB.')
    expect(fetch).toHaveBeenCalledTimes(1)
  })
  it('says when the list does not carry every file', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => response(list({ truncated: true }))))
    render(<FilesSection owner={owner} language="en"/>)
    expect(await screen.findByText(/the first 50 files and your last 10 upload attempts are shown/)).toBeVisible()
  })
  it('opens the tab in the click itself and shows the checked bytes in it, cut from this page', async () => {
    const order: string[] = []
    const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url: string) => { order.push(url.endsWith('/access') ? 'access' : url.endsWith('/bytes') ? 'bytes' : 'other')
      return response(url.endsWith('auth/session') ? { csrfToken: 'csrf' } : url.endsWith('/access') ? { token: 'cap', expiresAt: '2026-12-30T09:00:00Z' } : list()) })
    vi.stubGlobal('fetch', fetch)
    const tab = { closed: false, opener: {} as unknown, location: { href: 'about:blank' }, close: vi.fn() }
    const open = vi.spyOn(window, 'open').mockImplementation(() => { order.push('window.open'); return tab as unknown as Window })
    const create = vi.fn(() => 'blob:synthetic'), revoke = vi.fn(); vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: create, revokeObjectURL: revoke }))
    render(<FilesSection owner={owner} language="en"/>)
    order.length = 0
    await userEvent.click(await screen.findByRole('button', { name: 'Open' }))
    await waitFor(() => expect(tab.location.href).toBe('blob:synthetic'))
    expect(open).toHaveBeenCalledWith('about:blank', '_blank')
    expect(order[0]).toBe('window.open') // before any await, so the browser counts it as the click's own window
    expect(tab.opener).toBeNull()
  })
  it('saves the document by a download link when the browser gives no tab', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => response(url.endsWith('auth/session') ? { csrfToken: 'csrf' } : url.endsWith('/access') ? { token: 'cap', expiresAt: '2026-12-30T09:00:00Z' } : list())))
    vi.spyOn(window, 'open').mockImplementation(() => null)
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:synthetic'), revokeObjectURL: vi.fn() }))
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { expect(this.download).toBe('IOPP certificate.pdf'); expect(this.href).toBe('blob:synthetic') })
    render(<FilesSection owner={owner} language="en"/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Open' }))
    await waitFor(() => expect(click).toHaveBeenCalledTimes(1))
    expect(document.querySelector('a[download]')).toBeNull()
  })
  it('withdraws a file with its version after confirmation', async () => {
    const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url: string) => response(url.endsWith('/withdraw') ? row({ state: 'Withdrawn', version: 8 }) : url.endsWith('auth/session') ? { csrfToken: 'csrf' } : list()))
    vi.stubGlobal('fetch', fetch)
    const user = userEvent.setup()
    render(<FilesSection owner={owner} language="en"/>)
    await user.click(await screen.findByRole('button', { name: 'Remove' }))
    await user.click(screen.getByRole('button', { name: 'Yes, remove' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('The file was removed from the record.'))
    const call = fetch.mock.calls.find(c => String(c[0]).endsWith('/withdraw'))!
    expect(JSON.parse(String((call[1] as RequestInit).body))).toEqual({ expectedVersion: 7 })
    expect((call[1] as RequestInit).headers).toMatchObject({ 'X-CSRF-TOKEN': 'csrf' })
  })
})
