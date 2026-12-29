import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'

// UAT-QA-019: service report links are chosen from the vessel's records, not typed as identifiers.
const wo1 = '11111111-1111-4111-8111-111111111111', wo2 = '22222222-2222-4222-8222-222222222222', d1 = '33333333-3333-4333-8333-333333333333', f1 = '44444444-4444-4444-8444-444444444444'
const known = (value: string) => ({ state: 'Known', value })
vi.mock('./work-order-api', () => ({ workOrderApi: { list: vi.fn(async () => ({ hasMore: false, items: [
  { id: wo1, fields: { work_order_no: known('FICTIONAL-WO-1'), description: known('FICTIONAL pump overhaul') } },
  { id: wo2, fields: { work_order_no: { state: 'Missing', value: null }, description: known('FICTIONAL valve check') } }] })) } }))
vi.mock('./defect-api', () => ({ defectApi: { list: vi.fn(async () => ({ hasMore: false, items: [
  { id: d1, fields: { defect_no: known('FICTIONAL-DF-7'), criticality: known('High'), failure_consequence: known('FICTIONAL leak') } }] })) } }))
vi.mock('./file-api', () => ({ filePage: vi.fn(async () => ({ hasMore: false, items: [
  { id: f1, name: 'fictional-report.pdf', state: 'CleanTransport' }, { id: '55555555-5555-4555-8555-555555555555', name: 'pending.pdf', state: 'Pending' }] })) }))
vi.mock('./VesselFiles', () => ({ VesselFiles: () => null }))
const { WorkOrderPicker, DefectPicker, EvidenceFilePicker } = await import('./ServiceReportLinkPickers')
const vessel = '66666666-6666-4666-8666-666666666666'

describe('service report link pickers', () => {
  it('lists work orders by number and words, filters by search and keeps a saved link not in the list', async () => {
    const onChange = vi.fn(), user = userEvent.setup()
    const { rerender } = render(<WorkOrderPicker id="wo" label="Work order" vessel={vessel} value="" language="en" onChange={onChange}/>)
    const select = screen.getByRole('combobox', { name: 'Work order' })
    expect(await within(select).findByRole('option', { name: 'FICTIONAL-WO-1 · FICTIONAL pump overhaul' })).toBeInTheDocument()
    expect(within(select).getByRole('option', { name: 'Record without a number · FICTIONAL valve check' })).toBeInTheDocument()
    for (const o of within(select).getAllByRole('option')) expect(o.textContent).not.toMatch(/[0-9a-f]{8}-/)
    await user.type(screen.getByRole('searchbox', { name: 'Search: Work order' }), 'valve')
    expect(within(select).queryByRole('option', { name: /pump/ })).toBeNull()
    await user.selectOptions(select, wo2)
    expect(onChange).toHaveBeenCalledWith(wo2)
    rerender(<WorkOrderPicker id="wo" label="Work order" vessel={vessel} value="77777777-7777-4777-8777-777777777777" language="en" onChange={onChange}/>)
    expect(within(select).getByRole('option', { name: 'Saved link (not in the list)' })).toBeInTheDocument()
  })
  it('ticks defects from the list and offers only clean files as evidence', async () => {
    const onDefects = vi.fn(), onFiles = vi.fn(), user = userEvent.setup()
    render(<><DefectPicker id="df" label="Linked defects" vessel={vessel} value={[]} language="en" onChange={onDefects}/>
      <EvidenceFilePicker id="ev" label="Evidence files" vessel={vessel} value={[]} language="en" csrf="synthetic-only" onChange={onFiles}/></>)
    await user.click(await screen.findByRole('checkbox', { name: /FICTIONAL-DF-7 · High · FICTIONAL leak/ }))
    expect(onDefects).toHaveBeenCalledWith([d1])
    await user.click(await screen.findByRole('checkbox', { name: /fictional-report\.pdf/ }))
    expect(onFiles).toHaveBeenCalledWith([f1])
    expect(screen.queryByRole('checkbox', { name: /pending\.pdf/ })).toBeNull()
    expect(screen.getByText('Upload a file')).toBeInTheDocument()
  })
})
