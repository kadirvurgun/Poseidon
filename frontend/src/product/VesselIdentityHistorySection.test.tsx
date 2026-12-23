import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { locales } from '../i18n/locales'
import { VesselIdentityHistorySection } from './VesselIdentityHistorySection'
import { decodeIdentityHistory, identityAttributes, readIdentityDraft } from './vessel-identity-history-api'

// RAD-006 identity history section. Mocked API only; FICTIONAL names, owners and ids; no credential exists.
const vessel = '11111111-1111-4111-8111-111111111111'
const id = (n: number) => `${String(n).repeat(8)}-0000-4000-8000-${String(n).repeat(12)}`
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const entry = (n: number, patch: Record<string, unknown> = {}) => ({ id: id(n), attribute: 'Name', value: `KURGUSAL ${n}`, effectiveFrom: '2019-07-15', sourceReference: null, note: null,
  supersedesId: null, supersededById: null, current: false, recordedAt: '2026-12-13T10:00:00+00:00', provenance: 'Declared', ...patch })
const history = (items: unknown[], patch: Record<string, unknown> = {}) => ({ vesselId: vessel, imoNumber: '9074729', items,
  current: items.filter(x => (x as { current: boolean }).current), total: items.length, offset: 0, limit: 50,
  screening: 'NotConfigured', canRecord: true, ...patch })
const session = { authenticated: true, canRead: true, actorId: id(4), tenantId: id(5), csrfToken: 'synthetic-only' } as never
const c = localizedCopy('VesselIdentityHistory_tsx_copy').tr
let posts: { body: Record<string, unknown>; headers: Record<string, string> }[]
let answer: () => Response
const fetcher = vi.fn()
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  posts = []
  answer = () => json(history([entry(2, { current: true, supersedesId: id(1), note: 'Yazım hatası' }), entry(1, { supersededById: id(2) }),
    entry(3, { attribute: 'Flag', value: 'PA', effectiveFrom: '2015-01-01', current: true, sourceReference: 'KURGUSAL sicil özeti' })]))
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { posts.push({ body: JSON.parse(init.body as string), headers: init.headers as Record<string, string> }); return answer() }
    return url.includes(`vessels/${vessel}/identity-history`) ? answer() : json({ code: 'resource_unavailable' }, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => vi.unstubAllGlobals())

describe('RAD-006 identity history contract', () => {
  it('accepts only declared entries and a not-configured screening, never a screening result', () => {
    expect(decodeIdentityHistory(history([entry(1)])).items[0].provenance).toBe('Declared')
    expect(() => decodeIdentityHistory({ ...history([]), current: undefined })).toThrow()
    expect(() => decodeIdentityHistory(history([entry(1, { provenance: 'Verified' })]))).toThrow()
    expect(() => decodeIdentityHistory(history([], { screening: 'Clear' }))).toThrow()
    expect(() => decodeIdentityHistory(history([entry(1, { attribute: 'ImoNumber' })]))).toThrow()
    expect(() => decodeIdentityHistory(history([entry(1, { effectiveFrom: '15.07.2019' })]))).toThrow()
  })
  it('mirrors the server validation before sending', () => {
    const draft = { attribute: 'Flag' as const, value: ' pa ', effectiveFrom: '2015-01-01', sourceReference: '', note: '', supersedesId: null }
    expect(readIdentityDraft(draft, '2026-12-13').body).toMatchObject({ attribute: 'Flag', value: 'PA', sourceReference: null, note: null })
    expect(readIdentityDraft({ ...draft, value: 'PAN' }, '2026-12-13').errors.value).toBe('iso_country_code_required')
    expect(readIdentityDraft({ ...draft, effectiveFrom: '2027-01-01' }, '2026-12-13').errors.effectiveFrom).toBe('out_of_range')
    expect(readIdentityDraft({ ...draft, effectiveFrom: '' }, '2026-12-13').errors.effectiveFrom).toBe('required')
    expect(readIdentityDraft({ ...draft, attribute: 'Mmsi', value: '2000' }, '2026-12-13').errors.value).toBe('nine_digits_required')
    expect(readIdentityDraft({ ...draft, attribute: 'CallSign', value: 'fic 0001' }, '2026-12-13').body?.value).toBe('FIC0001')
    expect(readIdentityDraft({ ...draft, supersedesId: id(1) }, '2026-12-13').errors.note).toBe('correction_reason_required')
  })
  it('has every label in all 17 locales', () => {
    const catalogs = import.meta.glob<{ copies: { VesselIdentityHistory_tsx_copy: Record<string, string> } }>('../i18n/messages/*.json', { eager: true, import: 'default' })
    const copyOf = (locale: string) => catalogs[`../i18n/messages/${locale}.json`].copies.VesselIdentityHistory_tsx_copy
    for (const locale of locales) {
      for (const attribute of identityAttributes) expect(copyOf(locale)[`attr${attribute}`], `${locale} ${attribute}`).toBeTruthy()
      expect(Object.keys(copyOf(locale)).sort(), locale).toEqual(Object.keys(copyOf('tr')).sort())
      for (const value of Object.values(copyOf(locale))) expect(value, locale).toBeTruthy()
    }
  })
})

describe('RAD-006 identity history section', () => {
  it('lists current values, keeps a corrected entry struck through and states that no screening was performed', async () => {
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    const table = await screen.findByRole('table', { name: c.listLabel })
    const rows = within(table).getAllByRole('row')
    expect(rows).toHaveLength(4)
    const corrected = rows.find(r => r.getAttribute('data-superseded'))!
    expect(corrected.querySelector('s')?.textContent).toBe('KURGUSAL 1')
    expect(within(corrected).getByText(c.stateCorrected)).toBeTruthy()
    expect(within(corrected).queryByRole('button', { name: new RegExp(c.correct) })).toBeNull()
    const current = screen.getByLabelText(c.currentTitle)
    expect(current.textContent).toContain('KURGUSAL 2'); expect(current.textContent).toContain('PA')
    expect(screen.getByRole('note').textContent).toBe(c.screeningNotConfigured)
    expect(document.body.textContent).not.toMatch(/doğrulandı|verified/i)
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('records a change with an idempotency key and shows field errors from the server', async () => {
    const user = userEvent.setup(), dirty = vi.fn()
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={dirty}/>)
    await screen.findByRole('table', { name: c.listLabel })
    await user.selectOptions(screen.getByLabelText(c.colAttribute), 'RegisteredOwner')
    await user.type(screen.getByLabelText(c.colValue), 'KURGUSAL Armatörlük A.Ş.')
    await user.type(screen.getByLabelText(c.colEffective), '2020-02-01')
    expect(dirty).toHaveBeenLastCalledWith(true)
    answer = () => json({ code: 'validation_failed', errors: { effectiveFrom: ['out_of_range'] } }, 400)
    await user.click(screen.getByRole('button', { name: c.save }))
    expect(await screen.findByText(c.err_out_of_range)).toBeTruthy()
    const firstKey = posts[0].headers['Idempotency-Key']
    expect(posts[0].body).toEqual({ attribute: 'RegisteredOwner', value: 'KURGUSAL Armatörlük A.Ş.', effectiveFrom: '2020-02-01', sourceReference: null, note: null, supersedesId: null })
    expect(posts[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    answer = () => json(history([entry(9, { attribute: 'RegisteredOwner', value: 'KURGUSAL Armatörlük A.Ş.', current: true })]))
    await user.click(screen.getByRole('button', { name: c.save }))
    expect(await screen.findByText(c.saved)).toBeTruthy()
    // The unchanged body is retried with the same key (exactly-once), and the form is cleared after success.
    expect(posts[1].headers['Idempotency-Key']).toBe(firstKey)
    expect((screen.getByLabelText(c.colValue) as HTMLInputElement).value).toBe('')
    expect(dirty).toHaveBeenLastCalledWith(false)
  })
  it('corrects an entry only with a reason, as a new entry superseding the old one', async () => {
    const user = userEvent.setup()
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    await user.click(await screen.findByRole('button', { name: `${c.correct}: ${c.attrFlag} PA` }))
    expect(screen.getByRole('heading', { name: c.correctTitle })).toBeTruthy()
    expect((screen.getByLabelText(c.colAttribute) as HTMLSelectElement).disabled).toBe(true)
    await user.clear(screen.getByLabelText(c.colValue)); await user.type(screen.getByLabelText(c.colValue), 'MT')
    await user.click(screen.getByRole('button', { name: c.saveCorrection }))
    expect(await screen.findByText(c.err_correction_reason_required)).toBeTruthy()
    expect(posts).toHaveLength(0)
    await user.type(screen.getByLabelText(c.correctionReason), 'Bayrak yanlış girilmişti')
    answer = () => json({ code: 'identity_entry_superseded', errors: { supersedesId: ['identity_entry_superseded'] } }, 409)
    await user.click(screen.getByRole('button', { name: c.saveCorrection }))
    expect(await screen.findByText(c.alreadyCorrected)).toBeTruthy()
    expect(posts[0].body).toMatchObject({ attribute: 'Flag', value: 'MT', supersedesId: id(3), note: 'Bayrak yanlış girilmişti', sourceReference: 'KURGUSAL sicil özeti' })
  })
  it('shows current values from the whole history even when they are not on the listed page (QA #3)', async () => {
    answer = () => json(history([entry(5, { attribute: 'Operator', value: 'KURGUSAL İşletme', current: true })],
      { current: [entry(5, { attribute: 'Operator', value: 'KURGUSAL İşletme', current: true }), entry(6, { attribute: 'Flag', value: 'MT', current: true })], total: 80 }))
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    const current = await screen.findByLabelText(c.currentTitle)
    expect(current.textContent).toContain('MT')
    expect(screen.getByText(c.more.replace('{{count}}', '1').replace('{{total}}', '80'))).toBeTruthy()
  })
  it('says a failed save is a save failure and reloads the list after an already-corrected refusal (QA #4)', async () => {
    const user = userEvent.setup()
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    await user.click(await screen.findByRole('button', { name: `${c.correct}: ${c.attrFlag} PA` }))
    await user.type(screen.getByLabelText(c.correctionReason), 'gerekçe')
    answer = () => json({ code: 'service_unavailable' }, 503)
    await user.click(screen.getByRole('button', { name: c.saveCorrection }))
    expect(await screen.findByText(c.saveFailed)).toBeTruthy()
    expect(screen.queryByText(c.loadError)).toBeNull()
    const gets = () => fetcher.mock.calls.filter(([, init]) => (init as RequestInit | undefined)?.method !== 'POST').length
    const before = gets()
    answer = () => json({ code: 'identity_entry_superseded', errors: {} }, 409)
    await user.click(screen.getByRole('button', { name: c.saveCorrection }))
    expect(await screen.findByText(c.alreadyCorrected)).toBeTruthy()
    await waitFor(() => expect(gets()).toBe(before + 1))
  })
  it('shows empty, read-only, loading-failure and retry states', async () => {
    answer = () => json(history([], { canRecord: false, imoNumber: null }))
    const { unmount } = render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    expect(await screen.findByText(c.empty)).toBeTruthy()
    expect(screen.getByText(`${c.imo}: ${c.imoMissing}`)).toBeTruthy()
    expect(screen.queryByRole('button', { name: c.save })).toBeNull()
    unmount()
    let fail = true
    answer = () => fail ? json({ code: 'service_unavailable' }, 503) : json(history([]))
    const user = userEvent.setup()
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    expect(await screen.findByText(c.loadError)).toBeTruthy()
    fail = false
    await user.click(screen.getByRole('button', { name: c.retry }))
    await waitFor(() => expect(screen.getByText(c.empty)).toBeTruthy())
  })
})

describe('UXF-10 shared action row of the identity form', () => {
  it('keeps Save open, names the open fields without sending, and puts Vazgeç before Save', async () => {
    const user = userEvent.setup()
    render(<VesselIdentityHistorySection vesselId={vessel} session={session} onDirty={() => {}}/>)
    await screen.findByRole('table', { name: c.listLabel })
    const save = screen.getByRole('button', { name: c.save }); expect(save).toBeEnabled()
    await user.click(save)
    const summary = await screen.findByRole('group', { name: '2 alanı düzeltin' })
    expect(within(summary).getByRole('link', { name: new RegExp(c.colValue) })).toBeTruthy()
    expect(within(summary).getByRole('link', { name: new RegExp(c.colEffective) })).toBeTruthy()
    expect(posts).toHaveLength(0)
    await user.type(screen.getByLabelText(c.colValue), 'KURGUSAL 3')
    const bar = save.closest<HTMLElement>('.record-form-actions')!
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual([c.cancel, c.save])
    await user.click(within(bar).getByRole('button', { name: c.cancel }))
    expect(screen.queryByRole('group', { name: /alanı düzeltin$/ })).toBeNull()
    expect(posts).toHaveLength(0)
  })
})
