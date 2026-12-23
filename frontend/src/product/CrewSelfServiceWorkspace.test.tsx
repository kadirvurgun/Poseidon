import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { MyProfileWorkspace, SelfServiceReviewsWorkspace } from './CrewSelfServiceWorkspace'
import { RiskStartersWorkspace } from './RiskStartersWorkspace'
import { profileShape, reviewPageShape } from './crew-self-service-api'
import { starterListShape } from './risk-starter-api'
import { menuPlace } from './menu-v2'

// NP-06 / NP-09. Mocked API only; FICTIONAL people and synthetic ids, no credential exists.
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const empty = { linkState: 'NOT_LINKED', personal: null, credentials: [], drafts: [], requests: [], rest: [], appraisals: [], assignments: [], rotation: [], canUploadFiles: false, maxBytes: 0, allowedTypes: [],
  correctionFields: [], qualifications: ['OWN_RECORDS_ONLY'] }
const personal = { nameState: 'Visible', fullName: 'FICTIONAL Deniz Yılmaz', employeeNo: null, detailState: 'Visible', nationality: 'TR', dateOfBirth: null, passportExpiry: '2030-01-01', seamanBookExpiry: null,
  medicalExpiry: null, preferredLanguage: 'tr-TR', contactPhone: null, email: null, emergencyContact: null }
const draft = (state: string, patch: Record<string, unknown> = {}) => ({ id: id(10), certificateType: 'FICTIONAL STCW II/1', certificateNumber: null, issuer: null, issueDate: null, expiryDate: '2030-06-01', state,
  expiry: state === 'VERIFIED' ? 'CURRENT' : 'NOT_VERIFIED', fileState: 'CleanTransport', reviewReason: null, reviewedAt: state === 'DRAFT' ? null : '2026-12-20T10:00:00Z', createdAt: '2026-12-19T10:00:00Z', version: 3,
  canWithdraw: state === 'DRAFT', canUpload: false, ...patch })
const linked = { ...empty, linkState: 'LINKED', personal, canUploadFiles: true, maxBytes: 5 * 1024 * 1024, allowedTypes: ['application/pdf', 'image/png'], correctionFields: ['EMAIL', 'OTHER'],
  credentials: [{ id: id(1), certificateType: 'FICTIONAL GMDSS', issueDate: null, expiryDate: '2031-01-01', verification: 'Verified', expiry: 'CURRENT', daysLeft: 1500 },
    { id: id(2), certificateType: 'FICTIONAL medical', issueDate: null, expiryDate: '2027-01-01', verification: 'Unverified', expiry: 'NOT_VERIFIED', daysLeft: 10 }],
  drafts: [draft('DRAFT')], requests: [{ id: id(20), field: 'EMAIL', requested: 'FICTIONAL new address', state: 'OPEN', decisionNote: null, decidedAt: null, createdAt: '2026-12-19T10:00:00Z', version: 1 }] }
const person = { id: id(30), displayName: 'FICTIONAL Ali Kaya', nameState: 'Visible' }
const reviewDraft = { id: id(10), person, certificateType: 'FICTIONAL STCW II/1', certificateNumber: null, issuer: null, issueDate: null, expiryDate: '2030-06-01', state: 'DRAFT', fileState: 'CleanTransport',
  createdAt: '2026-12-19T10:00:00Z', version: 3, canReview: true, canOpenFile: true }
const reviewPage = { drafts: [reviewDraft], requests: [{ id: id(20), person, field: 'EMAIL', requested: 'FICTIONAL new address', state: 'OPEN', createdAt: '2026-12-19T10:00:00Z', version: 1, canDecide: false }], readsDrafts: true, readsRequests: true }
const starters = { qualification: 'STARTER_PROPOSAL_COPY_IS_A_DRAFT_SECOND_PERSON_PUBLISHES', canCopyMethods: true, canCopyTemplates: false, copies: [],
  items: [{ code: 'RM-STARTER-5X5', kind: 'METHOD', version: 'NP-09-starter-v1', title: 'Starter 5x5 risk matrix', workType: 'GENERAL', sourceNotes: ['POSEIDON starter proposal NP-09 v1: not an approved catalog'],
    likelihoods: 5, severities: 5, hazardCount: 0, method: { cells: [] }, template: null },
  { code: 'RT-STARTER-ENCLOSED', kind: 'TEMPLATE', version: 'NP-09-starter-v1', title: 'Enclosed space entry', workType: 'ENCLOSED_SPACE', sourceNotes: ['IMO A.1050(27)'], likelihoods: 5, severities: 5, hazardCount: 4,
    method: null, template: { hazards: [] } }] }

const fetcher = vi.fn()
let routes: Record<string, () => Response>
const sent: { url: string; body: unknown; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false); sent.length = 0
  routes = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: false, canReadCompanies: false, canCreate: false, canSearch: false,
      actorId: id(40), tenantId: id(50), csrfToken: 'synthetic-only' })
    if (url.endsWith('/workspace')) return json({ destinations: [{ key: 'my-profile', href: '/app/my-profile' }], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') sent.push({ url, body: JSON.parse(String(init.body ?? 'null')), headers: init.headers as Record<string, string> })
    const hit = Object.entries(routes).find(([path]) => url.endsWith(path))
    return hit ? hit[1]() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

// UXF-10: a record command of the standard grid runs on the selected row (selection bar of that grid).
const section = (name: string) => screen.getAllByRole('region', { name }).find(node => node.tagName === 'SECTION')!
async function command(sectionName: string, label: string, row = 0) {
  await screen.findAllByRole('region', { name: sectionName })
  const box = section(sectionName)
  await userEvent.click(within(box).getAllByRole('radio')[row])
  await userEvent.click(within(box.querySelector<HTMLElement>('.entity-grid__selection')!).getByRole('button', { name: label }))
}
const noExport = () => expect(document.querySelector('[data-command="export"]')).toBeNull()

describe('self-service contracts', () => {
  it('fails closed on a draft counted before verification, a person sent without a link or a review offered on a closed draft', () => {
    expect(profileShape(linked)).toBe(true); expect(profileShape(empty)).toBe(true)
    expect(profileShape({ ...empty, personal })).toBe(false)
    expect(profileShape({ ...empty, credentials: linked.credentials })).toBe(false)
    expect(profileShape({ ...linked, drafts: [draft('DRAFT', { expiry: 'CURRENT' })] })).toBe(false)
    expect(profileShape({ ...linked, credentials: [{ ...linked.credentials[1], expiry: 'CURRENT' }] })).toBe(false) // UNKNOWN/unverified never valid
    expect(profileShape({ ...linked, drafts: [draft('VERIFIED', { canWithdraw: true })] })).toBe(false)
    expect(profileShape({ ...linked, hidden: 1 })).toBe(false)
    expect(reviewPageShape(reviewPage)).toBe(true)
    expect(reviewPageShape({ ...reviewPage, drafts: [{ ...reviewDraft, state: 'VERIFIED' }] })).toBe(false)
    expect(reviewPageShape({ ...reviewPage, drafts: [{ ...reviewDraft, fileState: 'Pending' }] })).toBe(false)
    expect(reviewPageShape({ ...reviewPage, readsDrafts: false })).toBe(false)
    expect(starterListShape(starters)).toBe(true)
    expect(starterListShape({ ...starters, qualification: 'APPROVED_CATALOG' })).toBe(false)
    expect(starterListShape({ ...starters, items: [{ ...starters.items[0], sourceNotes: [] }] })).toBe(false)
  })

  it('places the three pages in the menu once', () => {
    expect(menuPlace('my-profile')?.page.id).toBe('my-profile-page')
    expect(menuPlace('self-service-reviews')?.page.id).toBe('crew-people')
    expect(menuPlace('risk-starters')?.page.id).toBe('risk')
  })
})

describe('Profilim', () => {
  it('explains the missing link and shows nothing else', async () => {
    history.replaceState(null, '', '/app/my-profile'); routes['/me/profile'] = () => json(empty)
    render(<MyProfileWorkspace/>)
    expect(await screen.findByText(/onaylı bir personel kaydına bağlı değil/)).toBeTruthy()
    expect(screen.queryByTestId('my-profile-body')).toBeNull()
  })

  it('shows own records, never an unverified certificate as current, and withdraws the own draft with the version', async () => {
    history.replaceState(null, '', '/app/my-profile'); routes['/me/profile'] = () => json(linked)
    routes[`/me/credential-drafts/${id(10)}/withdraw`] = () => json(draft('WITHDRAWN', { canWithdraw: false, version: 4 }))
    render(<MyProfileWorkspace/>)
    expect(await screen.findByText('FICTIONAL Deniz Yılmaz')).toBeTruthy()
    const certificates = screen.getAllByRole('region', { name: 'Sertifikalarım' }).at(-1)!
    expect(within(certificates).getByText('Geçerli')).toBeTruthy(); expect(within(certificates).getByText('Doğrulanmadı')).toBeTruthy()
    expect(screen.getByText('Taslak – doğrulama bekliyor')).toBeTruthy()
    await command('Yüklediğim belgeler', 'Geri çek')
    expect(sent.at(-1)?.body).toEqual({ expectedVersion: 3 })
    expect(sent.at(-1)?.headers['X-CSRF-TOKEN']).toBe('synthetic-only'); expect(sent.at(-1)?.headers['Idempotency-Key']).toBeTruthy()
    // The own personal records leave the page as no file: none of the grids offers a CSV export.
    noExport()
  })

  it('opens an own draft beside the list and asks for the missing type and file on Save without sending', async () => {
    history.replaceState(null, '', '/app/my-profile'); routes['/me/profile'] = () => json(linked)
    render(<MyProfileWorkspace/>)
    await command('Yüklediğim belgeler', 'Görüntüle')
    const view = await screen.findByTestId('self-draft-view')
    expect(within(view).getByText('Dosya tarandı')).toBeTruthy()
    await userEvent.click(within(section('Yüklediğim belgeler')).getByRole('button', { name: 'Belge yükle' }))
    const form = await screen.findByRole('form', { name: 'Belge yükle' })
    const save = within(form).getByRole('button', { name: 'Kaydet' }) as HTMLButtonElement
    expect(save.disabled).toBe(false) // Save stays open on an untouched form
    await userEvent.click(save)
    const summary = document.querySelector('.form-error-summary')!
    expect(summary.textContent).toContain('Belge türü'); expect(summary.textContent).toContain('Dosya')
    expect(document.getElementById('draft-type')?.getAttribute('aria-invalid')).toBe('true')
    expect(sent).toHaveLength(0)
  })

  it('sends a correction request to HR instead of editing the record', async () => {
    history.replaceState(null, '', '/app/my-profile'); routes['/me/profile'] = () => json(linked)
    routes['/me/correction-requests'] = () => json(linked.requests[0])
    render(<MyProfileWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Düzeltme talep et' }))
    await userEvent.type(screen.getByLabelText(/^İstenen düzeltme/), 'FICTIONAL new address')
    await userEvent.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(sent.at(-1)?.body).toMatchObject({ field: 'EMAIL', requested: 'FICTIONAL new address' })
    expect(screen.queryAllByRole('button', { name: 'Vazgeç' })).toHaveLength(0) // the form closed after the request was saved
  })

  it('names an empty correction on Save and sends nothing', async () => {
    history.replaceState(null, '', '/app/my-profile'); routes['/me/profile'] = () => json(linked)
    render(<MyProfileWorkspace/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Düzeltme talep et' }))
    await userEvent.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(document.querySelector('.form-error-summary')?.textContent).toContain('İstenen düzeltme')
    expect(sent).toHaveLength(0)
  })
})

describe('Profilim record states (QA-UXF-10)', () => {
  it('reads every state in words and an unknown code as "Bilinmiyor", never the raw code', async () => {
    history.replaceState(null, '', '/app/my-profile')
    routes['/me/profile'] = () => json({ ...linked,
      assignments: [{ id: id(70), vesselCode: 'FIC-1', vesselName: 'FICTIONAL Vessel', positionCode: null, rank: null, from: '2026-01-01', to: null, status: 'Draft' }],
      rotation: [{ id: id(71), vesselCode: 'FIC-1', planningReason: 'ROTATION', plannedReliefOn: null, proposedFrom: '2027-01-01', proposedTo: '2027-02-01', state: 'APPLIED' }],
      rest: [{ id: id(72), vesselCode: 'FIC-1', coverageStart: '2026-12-01T00:00:00Z', coverageEnd: '2026-12-02T00:00:00Z', state: 'VERIFIED', workSeconds: 3600, restSeconds: 3600, unknownSeconds: 0 }],
      appraisals: [{ id: id(73), vesselId: id(74), periodFrom: '2026-01-01', periodTo: '2026-06-30', state: 'MYSTERY_STATE', acknowledgement: null }] })
    render(<MyProfileWorkspace/>)
    await screen.findByTestId('my-profile-body')
    const body = screen.getByTestId('my-profile-body')
    for (const word of ['Taslak', 'Uygulandı', 'Doğrulandı', 'Bilinmiyor']) expect(within(body).getAllByText(word).length, word).toBeGreaterThan(0)
    for (const raw of ['APPLIED', 'VERIFIED', 'MYSTERY_STATE', 'Draft']) expect(within(body).queryByText(raw), raw).toBeNull()
  })
})

describe('Personel self-servis incelemeleri', () => {
  it('needs a reason, verifies another person\'s draft and shows a refusal as a sentence', async () => {
    history.replaceState(null, '', '/app/self-service-reviews'); routes['/crew-self-service/reviews'] = () => json(reviewPage)
    routes[`/crew-self-service/credential-drafts/${id(10)}/review`] = () => json({ code: 'reviewer_person_required' }, 422)
    render(<SelfServiceReviewsWorkspace/>)
    await screen.findByTestId('self-service-review-body')
    // The queue shows the name the server sent and offers no export of other people's records.
    expect(within(section('Doğrulama bekleyen belgeler')).getByText('FICTIONAL Ali Kaya')).toBeTruthy()
    noExport()
    await command('Doğrulama bekleyen belgeler', 'İncele')
    // Cancel at the start, Reject beside the main action Verify.
    const verify = await screen.findByRole('button', { name: 'Doğrula' })
    expect([...verify.closest('.record-form-actions')!.querySelectorAll('button')].map(b => b.textContent)).toEqual(['Vazgeç', 'Reddet', 'Doğrula'])
    await userEvent.click(verify)
    expect(document.querySelector('.form-error-summary')?.textContent).toContain('10')
    expect(sent).toHaveLength(0)
    await userEvent.type(screen.getByLabelText(/^Gerekçe \(en az 10 karakter\)/), 'FICTIONAL compared with the original')
    await userEvent.click(screen.getByRole('button', { name: 'Doğrula' }))
    expect(sent.at(-1)?.body).toEqual({ expectedVersion: 3, decision: 'VERIFY', reason: 'FICTIONAL compared with the original' })
    expect((await screen.findByRole('alert')).textContent).toContain('kayıtlı bir kişiye bağlı')
    // The own request is not offered for a decision: no Answer command, and its record says why.
    await userEvent.click(within(section('Düzeltme talepleri')).getAllByRole('radio')[0])
    expect(within(section('Düzeltme talepleri').querySelector<HTMLElement>('.entity-grid__selection')!).queryByRole('button', { name: 'Yanıtla' })).toBeNull()
    await userEvent.click(within(section('Düzeltme talepleri').querySelector<HTMLElement>('.entity-grid__selection')!).getByRole('button', { name: 'Görüntüle' }))
    expect(within(await screen.findByTestId('review-request-panel')).getByText(/başka bir kişi karar verir/)).toBeTruthy()
  })
})

describe('Başlangıç risk şablonları', () => {
  it('names every starter a proposal and offers copy only with the matching right', async () => {
    history.replaceState(null, '', '/app/risk-starters'); routes['/hse/risk-starters'] = () => json(starters)
    routes['/hse/risk-starters/copy'] = () => json({ id: id(60), starterCode: 'RM-STARTER-5X5', starterVersion: 'NP-09-starter-v1', targetKind: 'METHOD', targetId: id(61), targetCode: 'FIC-5X5', targetRevision: 1,
      targetStatus: 'DRAFT', actorId: id(40), copiedAt: '2026-12-20T10:00:00Z' })
    render(<RiskStartersWorkspace/>)
    expect(await screen.findAllByText('Öneri – onaylı değil')).toHaveLength(2)
    const bar = () => document.querySelector<HTMLElement>('.entity-grid__selection')!
    // The template kind has no copy right: its row offers no copy, and its record says why.
    await userEvent.click(screen.getAllByRole('radio')[1])
    expect(within(bar()).queryByRole('button', { name: 'Taslak olarak kopyala' })).toBeNull()
    await userEvent.click(within(bar()).getByRole('button', { name: 'Görüntüle' }))
    expect(within(await screen.findByTestId('risk-starter-panel')).getByText(/Kopyalama için ilgili yazma yetkiniz yok/)).toBeTruthy()
    await userEvent.click(screen.getAllByRole('radio')[0])
    await userEvent.click(within(bar()).getByRole('button', { name: 'Taslak olarak kopyala' }))
    // An empty code is named on Save and nothing is sent.
    await userEvent.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(document.querySelector('.form-error-summary')?.textContent).toContain('Şirket kodu')
    expect(sent).toHaveLength(0)
    await userEvent.type(screen.getByLabelText(/^Şirket kodu/), 'FIC-5X5')
    await userEvent.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(sent.at(-1)?.body).toMatchObject({ starterCode: 'RM-STARTER-5X5', code: 'FIC-5X5' })
    expect(await screen.findByText('FIC-5X5 taslağı oluşturuldu.')).toBeTruthy()
  })
})
