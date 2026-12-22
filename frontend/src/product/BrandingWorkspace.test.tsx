import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { BrandingWorkspace } from './BrandingWorkspace'
import { loadTenantBranding, resetTenantBranding, useTenantBranding } from './tenant-branding'

// UXF-04 (PO 21.12.2026 "Marka ve görünüm"): the saved company name reaches the shell at once and after sign-in; the logo upload stays folded
// and names the formats, recommended sizes and the server limits. Synthetic values only.
const me = '11111111-1111-4111-8111-111111111111', tenant = '22222222-2222-4222-8222-222222222222', at = '2026-12-05T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const limits = { types: ['image/png', 'image/jpeg'], maxBytes: 131072, minPixels: 16, maxWidth: 1024, maxHeight: 512, wideWidth: 240, wideHeight: 64, square: 64 }
const branding = (patch: Record<string, unknown> = {}) => ({ configured: true, displayName: 'FICTIONAL Denizcilik', shortName: 'FD', palette: 'harbor', mode: 'system', revision: 1, version: 5, savedAt: at,
  palettes: ['harbor', 'emerald', 'ocean', 'graphite'], modes: ['system', 'light', 'dark'], canEdit: true, logoState: 'NONE', logo: null, logoLimits: limits, ...patch })
type Sent = { path: string; body: Record<string, unknown> }
let sent: Sent[] = [], current: Record<string, unknown> = branding()

// The shell's view of the branding, as the top bar reads it.
function ShellProbe({ signedIn = false }: { signedIn?: boolean }) {
  const b = useTenantBranding(signedIn)
  return <span data-testid="shell-name">{b?.configured ? b.displayName : 'none'}</span>
}

beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; current = branding(); resetTenantBranding(); document.title = 'POSEIDON'
  history.replaceState(null, '', '/app/system-branding')
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: me, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') {
      const body = JSON.parse(String(init.body)); sent.push({ path, body })
      if (path === 'tenant-branding') current = branding({ displayName: body.displayName, shortName: body.shortName, revision: 2, version: 6 })
      if (path === 'tenant-branding/logo') current = branding({ revision: 2, version: 6, ...(body.data ? { logoState: 'PRESENT', logo: { url: '/api/v1/tenant-branding/logo?v=2', type: 'image/png', width: 240, height: 64, bytes: 4096 } } : {}) })
      return json(current)
    }
    if (path === 'tenant-branding') return json(current)
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

it('saves the company name and shows it in the shell at once', async () => {
  render(<><ShellProbe/><BrandingWorkspace/></>)
  const name = await screen.findByRole('textbox', { name: 'Company name' })
  await waitFor(() => expect(screen.getByTestId('shell-name')).toHaveTextContent('FICTIONAL Denizcilik'))
  // UXF-09: the fields stand in the shared column section and the save sits in the shared action row.
  expect(name.closest('fieldset.form-section')).not.toBeNull()
  expect(screen.getByRole('button', { name: 'Save brand' }).closest('[role="group"]')).toHaveClass('record-form-actions')
  fireEvent.change(name, { target: { value: '  FICTIONAL Liman A.Ş.  ' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save brand' }))
  await waitFor(() => expect(sent[0]).toEqual({ path: 'tenant-branding', body: { expectedVersion: 5, displayName: 'FICTIONAL Liman A.Ş.', shortName: 'FD', palette: 'harbor', mode: 'system' } }))
  await waitFor(() => expect(screen.getByTestId('shell-name')).toHaveTextContent('FICTIONAL Liman A.Ş.'))
  expect(await screen.findByText('Brand saved.')).toBeInTheDocument()
})

it('reads the branding again after a refused first read (sign-in without a page reload)', async () => {
  const fetcher = vi.mocked(fetch), real = fetcher.getMockImplementation()!
  fetcher.mockImplementationOnce(async () => json({ code: 'unauthenticated' }, 401))
  loadTenantBranding()
  await waitFor(() => expect(fetcher).toHaveBeenCalledTimes(1))
  fetcher.mockImplementation(real)
  render(<ShellProbe signedIn/>)
  await waitFor(() => expect(screen.getByTestId('shell-name')).toHaveTextContent('FICTIONAL Denizcilik'))
})

it('refuses a short mark with spaces or symbols before sending it', async () => {
  render(<BrandingWorkspace/>)
  const mark = await screen.findByRole('textbox', { name: 'Short mark' })
  fireEvent.change(mark, { target: { value: 'F D' } })
  expect(screen.getByText(/can only be 1–4 letters or digits/)).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Save brand' })).toBeDisabled(); expect(sent).toHaveLength(0)
})

it('keeps the logo upload folded and names formats, recommended sizes and the size limit', async () => {
  render(<BrandingWorkspace/>)
  const panel = await screen.findByTestId('logo-panel')
  expect(panel.tagName).toBe('DETAILS'); expect(panel).not.toHaveAttribute('open')
  expect(within(panel).getByText('Upload logo').tagName).toBe('SUMMARY')
  expect(panel).toHaveTextContent('Accepted formats: PNG, JPEG. SVG is not accepted')
  expect(panel).toHaveTextContent('horizontal logo of 240×64 pixels or a square icon of 64×64 pixels')
  expect(panel).toHaveTextContent('Largest file size: 128 KB.')
  expect(panel).toHaveTextContent('No logo has been uploaded yet.')
  expect(within(panel).getByLabelText('Choose a logo file')).toHaveAttribute('accept', 'image/png,image/jpeg')
})

it('refuses an SVG file and uploads a PNG as base64, then shows the current logo', async () => {
  render(<BrandingWorkspace/>)
  const panel = await screen.findByTestId('logo-panel'), input = within(panel).getByLabelText('Choose a logo file') as HTMLInputElement
  fireEvent.change(input, { target: { files: [new File(['<svg/>'], 'logo.svg', { type: 'image/svg+xml' })] } })
  expect(await within(panel).findByText('This file is not a PNG or JPEG image.')).toBeInTheDocument()
  expect(within(panel).getByRole('button', { name: 'Save logo' })).toBeDisabled()
  const png = new Uint8Array([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])
  fireEvent.change(input, { target: { files: [new File([png], 'logo.png', { type: 'image/png' })] } })
  await waitFor(() => expect(within(panel).getByTestId('logo-picked')).toHaveTextContent('logo.png'))
  fireEvent.click(within(panel).getByRole('button', { name: 'Save logo' }))
  await waitFor(() => expect(sent[0]).toEqual({ path: 'tenant-branding/logo', body: { expectedVersion: 5, data: 'iVBORw0KGgo=' } }))
  const shown = await screen.findByTestId('logo-panel')
  await waitFor(() => expect(within(shown).getByRole('img', { name: 'Current logo' })).toHaveAttribute('src', '/api/v1/tenant-branding/logo?v=2'))
  expect(shown).toHaveTextContent('PNG · 240×64 pixels · 4 KB')
})

it('asks for the name and mark before a logo when no brand is saved yet', async () => {
  current = branding({ configured: false, displayName: null, shortName: null, revision: 0, version: null, savedAt: null })
  render(<BrandingWorkspace/>)
  const panel = await screen.findByTestId('logo-panel')
  expect(within(panel).getByRole('note')).toHaveTextContent('Save the company name and short mark before uploading a logo.')
  expect(within(panel).getByLabelText('Choose a logo file')).toBeDisabled()
})
