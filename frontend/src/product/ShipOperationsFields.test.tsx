import { useState } from 'react'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ShipOperationsFields } from './ShipOperationsFields'
import { emptyShipOpsFields, type ShipOpsKind } from './ship-operation-fields'
import { shipOpsSchemaFixture, shipOpsVessel } from './ship-operation-test-fixtures'
import { changeAppLanguage, type Locale } from '../i18n'
function Harness({ kind = 'Fuel' }: { kind?: ShipOpsKind }) {
  const [fields, setFields] = useState(() => emptyShipOpsFields(kind))
  return <><ShipOperationsFields kind={kind} vessel={shipOpsVessel} fields={fields} schema={shipOpsSchemaFixture(kind)} language="en" disabled={false} onChange={setFields} /><output aria-label="Declared operational fields">{JSON.stringify(fields)}</output></>
}
afterEach(() => { vi.unstubAllGlobals() })
describe('DEV100/101 source declaration form — authored, not executed', () => {
  it('retains explicit no-discrepancy as Known/NONE across language changes and clears it only on explicit Unknown', async () => {
    function LocalizedFuel({ language }: { language: Locale }) {
      const [fields, setFields] = useState(() => emptyShipOpsFields('Fuel'))
      return <><ShipOperationsFields kind="Fuel" vessel={shipOpsVessel} fields={fields} schema={shipOpsSchemaFixture('Fuel')} language={language} disabled={false} onChange={setFields} />
        <output aria-label="Canonical discrepancy">{JSON.stringify(fields.delivery_discrepancy)}</output></>
    }
    const user = userEvent.setup(), { rerender } = render(<LocalizedFuel language="en" />)
    const state = screen.getByLabelText('Delivery discrepancy declaration value state')
    expect(state).toHaveValue('Missing')
    await user.selectOptions(state, 'Known')
    const discrepancy = screen.getByLabelText('Delivery discrepancy declaration')
    await user.selectOptions(discrepancy, 'NONE')
    expect(screen.getByRole('option', { name: 'Declared no discrepancy' })).toHaveValue('NONE')
    expect(JSON.parse(screen.getByLabelText('Canonical discrepancy').textContent!)).toEqual({ state: 'Known', value: 'NONE' })
    await changeAppLanguage('tr', false)
    rerender(<LocalizedFuel language="tr" />)
    expect(discrepancy).toBeInTheDocument()
    expect(discrepancy).toHaveValue('NONE')
    expect(screen.getByRole('option', { name: 'Fark yok (beyan)' })).toHaveValue('NONE')
    expect(screen.queryByRole('option', { name: 'Fark beyan edilmedi' })).not.toBeInTheDocument()
    expect(JSON.parse(screen.getByLabelText('Canonical discrepancy').textContent!)).toEqual({ state: 'Known', value: 'NONE' })
    await user.selectOptions(state, 'Unknown')
    expect(discrepancy).toHaveValue('')
    expect(JSON.parse(screen.getByLabelText('Canonical discrepancy').textContent!)).toEqual({ state: 'Unknown', value: null })
  })

  it('preserves zero and long lexical decimal text separately from missing or unknown', async () => {
    render(<Harness />); const user = userEvent.setup()
    await user.selectOptions(screen.getByLabelText('Quantity received (mt) value state'), 'Known')
    await user.type(screen.getByLabelText('Quantity received (mt)'), '9007199254740993.123456789')
    await user.selectOptions(screen.getByLabelText('ROB before (mt) value state'), 'Known')
    await user.type(screen.getByLabelText('ROB before (mt)'), '0')
    let fields = JSON.parse(screen.getByLabelText('Declared operational fields').textContent!)
    expect(fields.quantity_received_mt).toEqual({ state: 'Known', value: '9007199254740993.123456789' })
    expect(fields.rob_before_mt).toEqual({ state: 'Known', value: '0' })
    await user.selectOptions(screen.getByLabelText('Quantity received (mt) value state'), 'Unknown')
    fields = JSON.parse(screen.getByLabelText('Declared operational fields').textContent!)
    expect(fields.quantity_received_mt).toEqual({ state: 'Unknown', value: null })
    expect(fields.quantity_consumed_mt).toEqual({ state: 'Missing', value: null })
  })
  it('chooses a supplier by name from the approved list and stores the exact entry, never typed text', async () => {
    const token = 'supplier-list:' + shipOpsVessel + '@3', fetch = vi.fn(async (url: string) => new Response(JSON.stringify({ vesselId: shipOpsVessel, kind: 'Fuel', field: new URL(url, 'http://x').searchParams.get('field'), state: 'AVAILABLE', companyList: 'SUPPLIER_LIST', items: [{ token, source: 'supplier-list', id: shipOpsVessel, revision: 3, label: 'FICTIONAL bunkers (FIC-BUNKER)', qualification: 'DEFINED_BY_THE_COMPANY' }], hasMore: false }), { headers: { 'Content-Type': 'application/json' } }))
    vi.stubGlobal('fetch', fetch)
    render(<Harness />); const user = userEvent.setup()
    expect(screen.getByLabelText('Supplier reference')).toHaveValue(''); expect(screen.getByLabelText('Supplier reference value state')).toHaveValue('Missing')
    await user.selectOptions(screen.getByLabelText('Supplier reference value state'), 'Known')
    await within(screen.getByLabelText('Supplier reference')).findByRole('option', { name: 'FICTIONAL bunkers (FIC-BUNKER)' }); await user.selectOptions(screen.getByLabelText('Supplier reference'), token)
    expect(JSON.parse(screen.getByLabelText('Declared operational fields').textContent!).supplier).toEqual({ state: 'Known', value: token })
    await user.selectOptions(screen.getByLabelText('Supplier reference value state'), 'Unknown')
    expect(JSON.parse(screen.getByLabelText('Declared operational fields').textContent!).supplier).toEqual({ state: 'Unknown', value: null })
    expect(screen.queryByLabelText('Compliance review state')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Verification review state')).not.toBeInTheDocument()
    expect(screen.queryByRole('option', { name: 'READY' })).not.toBeInTheDocument()
  })
  it('retains explicit offset timestamp text and multiline port remarks without guessing cargo/draught units', async () => {
    render(<Harness kind="Port" />); const user = userEvent.setup()
    await user.selectOptions(screen.getByLabelText('Event start value state'), 'Known')
    await user.type(screen.getByLabelText('Event start'), '2026-11-05T15:30:00+03:00')
    await user.selectOptions(screen.getByLabelText('Activity remarks value state'), 'Known')
    await user.type(screen.getByLabelText('Activity remarks'), 'Declared event{Enter}Source review pending')
    const fields = JSON.parse(screen.getByLabelText('Declared operational fields').textContent!)
    expect(fields.event_start.value).toBe('2026-11-05T15:30:00+03:00')
    expect(fields.remarks.value).toBe('Declared event\nSource review pending')
    expect(screen.getByLabelText('Cargo quantity')).toHaveValue(''); expect(fields.cargo_quantity).toEqual({ state: 'Missing', value: null })
    expect(screen.queryByLabelText('Cargo quantity (mt)')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Draught forward (m)')).not.toBeInTheDocument()
  })
})
