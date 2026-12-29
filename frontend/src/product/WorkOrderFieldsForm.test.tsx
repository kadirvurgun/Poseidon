import { useState } from 'react'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { WorkOrderFieldsForm } from './WorkOrderFieldsForm'
import { workOrderSchema, emptyWorkOrderFields } from './work-order-fields'
const vesselId = '31000000-0000-4000-8000-000000000001'
function Harness() { const [fields,setFields]=useState(emptyWorkOrderFields);return <><WorkOrderFieldsForm vessel={vesselId} fields={fields} schema={workOrderSchema()} language="en" disabled={false} onChange={setFields}/><output aria-label="Declared work order fields">{JSON.stringify(fields)}</output></> }
describe('T-S8-003 work order form — authored, not executed', () => {
  it('preserves unknown actual finish and multiline work without treating a phase as approval',async()=>{render(<Harness/>);const user=userEvent.setup();await user.click(screen.getByRole('checkbox',{name:'Declared actual finish: Unknown'}));await user.type(screen.getByLabelText('Work done declaration'),'Declared action{Enter}Not verified');await user.selectOptions(screen.getByLabelText('Declared execution phase'),'EVIDENCE_SUBMITTED');const fields=JSON.parse(screen.getByLabelText('Declared work order fields').textContent!);expect(fields.actual_finish).toEqual({state:'Unknown',value:null});expect(fields.work_done.value).toBe('Declared action\nNot verified');expect(fields.execution_stage.value).toBe('EVIDENCE_SUBMITTED');for(const name of ['Closed','Verified','Ready'])expect(screen.queryByRole('option',{name})).not.toBeInTheDocument()})
  it('offers people, equipment and evidence by name and keeps what the execution record owns closed',async()=>{
    const token='maintenance-asset:11111111-1111-4111-8111-111111111111@2', person='crew-assignment:22222222-2222-4222-8222-222222222222@1'
    const fetch=vi.fn(async(url:string)=>{const q=new URL(url,'https://synthetic.invalid').searchParams, field=q.get('field')!, value=field==='assigned_to'?person:token
      return new Response(JSON.stringify({vesselId,kind:'WorkOrder',field,state:'AVAILABLE',companyList:null,hasMore:false,items:[{token:value,source:value.split(':')[0],id:value.split(':')[1].split('@')[0],revision:Number(value.split('@')[1]),label:field==='assigned_to'?'SYNTHETIC Engineer':'SYNTHETIC Pump',qualification:'RECORDED'}]}),{status:200})})
    vi.stubGlobal('fetch',fetch);render(<Harness/>);const user=userEvent.setup()
    for(const [label,name,value] of [['Assigned person','SYNTHETIC Engineer',person],['Equipment reference','SYNTHETIC Pump',token]]){const box=screen.getByLabelText(label);await user.click(box);await user.selectOptions(box,await within(box).findByRole('option',{name:new RegExp(name)}));expect(screen.getByLabelText('Declared work order fields')).toHaveTextContent(value)}
    await user.selectOptions(screen.getByLabelText('Priority'),'P1');expect(screen.getByLabelText('Declared work order fields')).toHaveTextContent('"value":"P1"')
    expect(screen.getAllByText(/Filled in from the execution record/).length).toBe(2);vi.unstubAllGlobals()})
  it('uses explicit DateOnly controls and associated readonly errors',()=>{render(<WorkOrderFieldsForm vessel={vesselId} fields={emptyWorkOrderFields()} schema={workOrderSchema()} language="en" disabled errors={{planned_finish:['work_order_date_order_invalid']}} onChange={()=>{}}/>);const finish=screen.getByLabelText('Planned finish');expect(finish).toHaveAttribute('type','date');expect(finish).toBeDisabled();expect(finish).toHaveAttribute('aria-invalid','true');expect(finish).toHaveAccessibleDescription(/Check this declaration/)})
})
