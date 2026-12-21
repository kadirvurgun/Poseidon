import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { BilingualTextField, EnglishWordingInput } from './BilingualTextField'
import { resetAiSettingsCache, type AiSettings } from './ai-translation-api'
import { englishWordingLabel, localizedOptionalText, localizedText } from './bilingual-display'
import { equipmentTypeBody, decodeEquipmentTypeRow } from './equipment-types-api'
import { classificationBody } from './classification-api'
import { decodePartRow, partBody } from './part-catalog-api'
import { trainingTypeBody } from './training-types-api'
import { leaveTypeShape } from './hr-leave-api'
import { contractTypeShape } from './hr-contract-api'
import { decodeDefinition } from './config-reports-api'
import { companyEntries } from './CompanyListWorkspace'
import { HrForm, hrCopy, type Field } from './hr-shared'

// UXF-08: the English wording of definition texts (names, descriptions, notes, list entries, code list values, added fields).
// Mocked API only; synthetic texts, no credential exists.
const settings = (patch: Partial<AiSettings> = {}): AiSettings => ({ key: 'ai.translation.enabled', translationEnabled: true, providerReady: true, tenantChoice: null,
  source: 'DEFAULT', canManage: true, canTranslate: true, version: null, maxText: 2000, chatEnabled: true, chatChoice: null, chatSource: 'DEFAULT', ...patch })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
beforeEach(() => { fetcher.mockReset(); resetAiSettingsCache(); vi.stubGlobal('fetch', fetcher) })
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

describe('screen language of a definition text', () => {
  it('shows the English wording on non-Turkish screens only when it is recorded', () => {
    expect(localizedText('tr', 'Liman', 'Port')).toBe('Liman')
    expect(localizedText('en', 'Liman', 'Port')).toBe('Port')
    expect(localizedText('de', 'Liman', 'Port')).toBe('Port')
    expect(localizedText('en', 'Liman', null)).toBe('Liman')
    expect(localizedText('en', 'Liman', '   ')).toBe('Liman')
    expect(localizedOptionalText('en', null, null)).toBeNull()
    expect(localizedOptionalText('en', 'Açıklama', 'Description')).toBe('Description')
    expect(englishWordingLabel('tr', 'Açıklama')).toBe('Açıklama – İngilizce karşılığı')
    expect(englishWordingLabel('en', 'Description')).toBe('Description – English wording')
  })
})

describe('request bodies', () => {
  it('sends an English description, notes or name only when written (an update without it clears it)', () => {
    expect(equipmentTypeBody({ code: 'PMP', name: 'Pompa', category: '', description: 'Yağ pompası', descriptionEn: ' Oil pump ' }, null))
      .toEqual({ code: 'PMP', name: 'Pompa', category: null, description: 'Yağ pompası', descriptionEn: 'Oil pump' })
    expect(equipmentTypeBody({ code: 'PMP', name: 'Pompa', category: '', description: '', descriptionEn: '  ' }, 3)).not.toHaveProperty('descriptionEn')
    expect(classificationBody('fleet-groups', { code: 'G1', name: 'Grup', description: 'Liman filosu', kind: '', descriptionEn: 'Port fleet' }, null))
      .toMatchObject({ description: 'Liman filosu', descriptionEn: 'Port fleet' })
    expect(classificationBody('vessel-types', { code: 'T1', name: 'Tip', description: '', kind: 'Tug', descriptionEn: 'ignored' }, null)).not.toHaveProperty('descriptionEn')
    expect(trainingTypeBody({ code: 'BST', name: 'Temel güvenlik', category: 'STCW', validityMonths: '', notes: 'Not', notesEn: 'Note' }, null)).toMatchObject({ notes: 'Not', notesEn: 'Note' })
    expect(partBody({ code: 'P-1', name: 'Conta', maker: '', makerPartNumber: '', unit: 'adet', equipmentType: '', equipmentTypeId: null, notes: 'Yedek', nameEn: 'Gasket', notesEn: 'Spare' }, null))
      .toMatchObject({ name: 'Conta', nameEn: 'Gasket', notes: 'Yedek', notesEn: 'Spare' })
  })
})

describe('answers with and without the English wording', () => {
  it('reads rows of older servers (member absent) and of this server (member null or text)', () => {
    const equipment = { id: 'e1', code: 'PMP', name: 'Pompa', category: null, description: null, nameEn: null, status: 'Active', statusChangedAt: null, statusReason: null,
      revision: 1, version: 1, canManage: true, canDelete: true }
    expect(decodeEquipmentTypeRow(equipment).descriptionEn).toBeNull()
    expect(decodeEquipmentTypeRow({ ...equipment, descriptionEn: 'Oil pump' }).descriptionEn).toBe('Oil pump')
    expect(() => decodeEquipmentTypeRow({ ...equipment, descriptionEn: 5 })).toThrow()
    const part = { id: 'p1', code: 'P-1', name: 'Conta', maker: null, makerPartNumber: null, unit: 'adet', equipmentType: null, notes: null, status: 'Active', statusChangedAt: null,
      statusReason: null, revision: 1, version: 1, canManage: true, canDelete: true, equipmentTypeId: null, equipmentTypeLinkState: 'None' }
    expect(decodePartRow({ ...part, nameEn: 'Gasket', notesEn: null })).toMatchObject({ nameEn: 'Gasket', notesEn: null })
    const leave = { id: '00000000-0000-4000-8000-000000000001', legalEntityId: '00000000-0000-4000-8000-000000000002', code: 'ANNUAL', name: 'Yıllık izin', balanceMode: 'CompanyLedger',
      state: 'Draft', approvedAt: null, revision: 1, version: 1, allowedActions: [], stateChanges: null }
    expect(leaveTypeShape(leave)).toBe(true)
    expect(leaveTypeShape({ ...leave, nameEn: 'Annual leave' })).toBe(true)
    expect(leaveTypeShape({ ...leave, nameEn: null })).toBe(true)
    expect(leaveTypeShape({ ...leave, nameEn: 7 })).toBe(false)
    expect(leaveTypeShape({ ...leave, other: 1 })).toBe(false)
    const contract = { id: leave.id, legalEntityId: leave.legalEntityId, code: 'FIXED', name: 'Belirli süreli', noticeDays: null, state: 'Draft', approvedAt: null, revision: 1, version: 1,
      allowedActions: [], stateChanges: null }
    expect(contractTypeShape({ ...contract, nameEn: 'Fixed term' })).toBe(true)
    expect(contractTypeShape(contract)).toBe(true)
  })

  it('keeps the English list name, value labels and field wordings of a definition', () => {
    const definition = (content: unknown) => ({ id: '00000000-0000-4000-8000-000000000003', kind: 'LOOKUP_LIST', code: 'DAMAGE', revision: 1, version: 1, state: 'DRAFT', content,
      hash: 'a'.repeat(64), missing: [], savedAt: '2026-12-21T10:00:00Z', provenance: 'UserDeclaredUnverified', approvedAt: null, effectiveFrom: null, effectiveTo: null, inForce: false,
      inUse: [], canEdit: true, canPublish: false, canWithdraw: true })
    const read = decodeDefinition(definition({ name: 'Hasar türleri', nameEn: 'Damage types', items: [{ code: 'DENT', label: 'Ezik', active: true, order: 10, labelEn: 'Dent' }], fields: [] }))
    expect(read.content.nameEn).toBe('Damage types')
    expect(read.content.items[0].labelEn).toBe('Dent')
    const older = decodeDefinition(definition({ name: 'Hasar türleri', items: [{ code: 'DENT', label: 'Ezik', active: true, order: 10 }], fields: [] }))
    expect(older.content).not.toHaveProperty('nameEn')
    expect(() => decodeDefinition(definition({ name: 'Hasar', nameEn: 3, items: [], fields: [] }))).toThrow()
  })

  it('counts a changed English wording of a company list entry as a draft change', () => {
    const approved = [{ key: 'TRIST', text: 'İstanbul', area: null, required: null, allowNotApplicable: null }]
    expect(companyEntries(approved, [{ ...approved[0], textEn: null }])[0].state).toBe('APPROVED')
    expect(companyEntries(approved, [{ ...approved[0], textEn: 'Istanbul' }])[0].state).toBe('changed')
  })
})

function Row({ given, source = 'Ezik' }: { given: AiSettings | null; source?: string }) {
  const [value, setValue] = useState('')
  return <EnglishWordingInput id="item-0-labelEn" label="Etiket 1" source={source} value={value} onChange={setValue} maxLength={120} csrf={async () => 'synthetic-only'} language="tr" settings={given}/>
}

describe('English wording in table rows and lazy session token', () => {
  it('fills the English input of a row from its Turkish text with the token read at click time', async () => {
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
      expect(url).toBe('/api/v1/translations')
      expect((init?.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('synthetic-only')
      expect(JSON.parse(String(init?.body))).toEqual({ text: 'Ezik', from: 'tr', to: 'en' })
      return json({ text: 'Dent' })
    })
    const user = userEvent.setup()
    render(<Row given={settings()}/>)
    const input = screen.getByLabelText('Etiket 1 – İngilizce karşılığı')
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    await waitFor(() => expect(input).toHaveValue('Dent'))
    expect(screen.getByRole('status')).toHaveTextContent('yapay zekâ ile dolduruldu')
  })

  it('offers no button while the company switch is off and keeps the input editable by hand', async () => {
    const user = userEvent.setup()
    render(<Row given={settings({ translationEnabled: false })}/>)
    expect(screen.queryByRole('button', { name: 'AI ile çevir' })).toBeNull()
    await user.type(screen.getByLabelText('Etiket 1 – İngilizce karşılığı'), 'Dent')
    expect(screen.getByLabelText('Etiket 1 – İngilizce karşılığı')).toHaveValue('Dent')
    expect(fetcher).not.toHaveBeenCalled()
  })

  it('sends the English wording of an HR definition field next to its Turkish text, and null when left empty', async () => {
    resetAiSettingsCache(settings({ translationEnabled: false }))
    const submitted: Record<string, string | null>[] = []
    const fields: Field[] = [{ name: 'name', label: 'Ad', required: true, max: 200, en: { name: 'nameEn', max: 200 } }]
    const user = userEvent.setup()
    const { unmount } = render(<HrForm t={hrCopy.tr} id="lt" open label="Yeni tür" submit="Kaydet" disabled={false} language="tr" fields={fields} onSubmit={v => submitted.push(v)}/>)
    const english = await screen.findByLabelText(/İngilizce karşılığı$/)
    await user.type(screen.getByLabelText(/^Ad(?! –)/), 'Yıllık izin'); await user.type(english, 'Annual leave')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(submitted).toEqual([{ name: 'Yıllık izin', nameEn: 'Annual leave' }])
    unmount()
    render(<HrForm t={hrCopy.tr} id="lt2" open label="Yeni tür" submit="Kaydet" disabled={false} language="tr" fields={fields} onSubmit={v => submitted.push(v)}/>)
    await user.type(screen.getByLabelText(/^Ad(?! –)/), 'Mazeret izni')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(submitted[1]).toEqual({ name: 'Mazeret izni', nameEn: null })
  })

  it('accepts a function as the token of the field pair (HR forms read the session per command)', async () => {
    fetcher.mockResolvedValue(json({ text: 'Annual leave' }))
    function Pair() {
      const [tr, setTr] = useState('Yıllık izin'), [en, setEn] = useState('')
      return <BilingualTextField label="Ad" language="tr" settings={settings()} csrf={async () => 'synthetic-only'}
        tr={{ id: 'lt-name', value: tr, onChange: setTr, maxLength: 200 }} en={{ id: 'lt-nameEn', value: en, onChange: setEn, maxLength: 200 }}/>
    }
    const user = userEvent.setup()
    render(<Pair/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    await waitFor(() => expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toHaveValue('Annual leave'))
  })
})
