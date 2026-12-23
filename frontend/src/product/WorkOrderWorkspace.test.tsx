import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, configure, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { WorkOrderWorkspace } from './WorkOrderWorkspace';
import { workOrderSourceVersion } from './work-order-fields';
import type { WorkOrderRecord } from './work-order-api';
import { workOrderActor, workOrderPlanFixture, workOrderPlanPinFixture, workOrderCapsFixture, workOrderId, workOrderRecordFixture, workOrderTenant, workOrderVessel } from './work-order-test-fixtures';
// Measured alone on 20.12.2026 with --maxWorkers=2: the slowest test takes 2.3 s (17.4 s for the file); a first findBy waits up to about 1.5 s for its record.
// Under the full suite both run two to three times slower, so the waits and the test limit get room here. Nothing is skipped.
configure({ asyncUtilTimeout: 5000 }); vi.setConfig({ testTimeout: 15000 });
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
function transport() {
    const state = { actor: workOrderActor, writable: true, writeStatus: 200, refusal: null as unknown, readStatus: 200, planStatus: 200, sessionDenied: false, denyAfterReceipt: false, linked: false, cancelled: false, canCancel: true };
    const rows = new Map<string, WorkOrderRecord>([[workOrderId, workOrderRecordFixture()]]), receipts = new Map<string, WorkOrderRecord>();
    const vessel = { id: workOrderVessel, companyId: workOrderTenant, code: 'SYN-WORK-ORDER', name: 'Synthetic technical vessel', kind: 'Tug', status: 'Active', version: 1, canEdit: true };
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
        const path = new URL(url, 'https://synthetic.invalid').pathname;
        if (path === '/api/v1/auth/session')
            return state.sessionDenied ? json({}, 403) : json({ authenticated: true, canRead: true, actorId: state.actor, tenantId: workOrderTenant, csrfToken: 'synthetic-workOrder-csrf' });
        if (path === '/api/v1/vessels')
            return json({ items: [vessel], offset: 0, limit: 25, hasMore: false });
        if (path === '/api/v1/vessels/' + workOrderVessel)
            return json(vessel);
        if (path.includes('/work-order-plan-origins/'))
            return state.planStatus === 200 ? json(workOrderPlanFixture()) : json({ code: state.planStatus === 409 ? 'plan_context_stale' : 'permission_denied' }, state.planStatus);
        if (path === '/api/v1/work-orders/fleet')
            return json({ items: [{ id: workOrderId, vesselId: workOrderVessel, vesselCode: 'SYN-WORK-ORDER', vesselName: 'Synthetic technical vessel', version: 1, number: { state: 'Known', value: 'SYN-001' }, description: { state: 'Missing', value: null }, type: { state: 'Missing', value: null }, priority: { state: 'Missing', value: null }, dueDate: { state: 'Missing', value: null }, state: 'DRAFT', cancelled: state.cancelled, canEdit: state.writable && !state.cancelled, canCancel: state.canCancel && !state.cancelled, savedAt: '2026-11-20T08:00:00Z' }],
                truncated: false, canWrite: state.writable, fleet: [{ id: workOrderVessel, code: 'SYN-WORK-ORDER', name: 'Synthetic technical vessel', kind: 'Tug', canWrite: state.writable, status: 'Active' }], coverage: [] });
        if (path.includes('/record-cancellations/work-orders/')) {
            if (init?.method === 'POST') { state.cancelled = true; return json({ id: workOrderId, revision: 1, version: 1, replayed: false }); }
            return json({ recordId: path.split('/').at(-1), vesselId: workOrderVessel, module: 'WorkOrder', version: 1, canCancel: state.canCancel && !state.cancelled, refusal: state.cancelled ? 'record_cancelled' : state.canCancel ? null : 'work_order_released',
                cancellation: state.cancelled ? { recordRevision: 1, reason: 'Entered twice', actorId: workOrderActor, byCurrentActor: true, cancelledAt: '2026-11-20T09:00:00Z' } : null });
        }
        if (path === '/api/v1/work-orders/capabilities')
            return json({ ...workOrderCapsFixture(), canWrite: state.writable });
        if (init?.method === 'POST' || init?.method === 'PUT') {
            if (state.writeStatus !== 200)
                return json(state.refusal ?? { code: 'command_outcome_withheld' }, state.writeStatus);
            const key = (init.headers as Record<string, string>)['Idempotency-Key'];
            let receipt = receipts.get(key);
            if (!receipt) {
                const body = JSON.parse(init.body as string), previous = rows.get(body.id), record = { ...workOrderRecordFixture(), id: body.id, fields: body.fields, plan: body.plan, revision: (previous?.revision ?? 0) + 1, version: (previous?.version ?? 0) + 1 };
                rows.set(record.id, record);
                receipt = { ...record, currentRevision: false, canEdit: false };
                receipts.set(key, receipt);
            }
            if (state.denyAfterReceipt)
                state.sessionDenied = true;
            return json(receipt);
        }
        if (path === '/api/v1/work-orders')
            return json({ items: [...rows.values()], offset: 0, limit: 25, hasMore: false, canWrite: state.writable, sourceVersion: workOrderSourceVersion });
        const record = [...rows.values()].find(row => path === '/api/v1/work-orders/' + row.id || path === '/api/v1/work-orders/' + row.id + '/history');
        if (record && path.endsWith('/history'))
            return json({ items: [{ ...record, plan: state.linked ? workOrderPlanPinFixture() : record.plan, canEdit: false }], offset: 0, limit: 25, hasMore: false });
        if (record)
            return state.readStatus === 200 ? json({ ...record, plan: state.linked ? workOrderPlanPinFixture() : record.plan, canEdit: state.writable }) : json({ code: 'service_unavailable' }, state.readStatus);
        return json({}, 403);
    });
    vi.stubGlobal('fetch', fetch);
    return { state, fetch };
}
const writes = (fetch: ReturnType<typeof transport>['fetch']) => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT');
beforeEach(() => { history.replaceState(null, '', '/app/work-order-center/' + workOrderVessel); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); });
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });
async function open() { render(<WorkOrderWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled()); return user; }
async function editNew(user: ReturnType<typeof userEvent.setup>) { await user.click(screen.getByRole('button', { name: 'New' })); await user.selectOptions(await screen.findByLabelText('Work order number value state'), 'Known'); await user.type(screen.getByLabelText('Work order number'), 'PRIVATE retained work order'); }
describe('T-S8-003 workOrder workspace — authored, not executed', () => {
    it('saves an incomplete unassessed declaration then establishes current edit rights from owning GET', async () => {
        const { fetch } = transport(), user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Draft outcome recorded for revision/);
        const body = JSON.parse(writes(fetch)[0][1]!.body as string);
        expect(body).toMatchObject({ expectedVersion: 0, plan: null, sourceVersion: workOrderSourceVersion, fields: { work_order_no: { state: 'Known', value: 'PRIVATE retained work order' }, equipment_id: { state: 'Missing', value: null }, actual_finish: { state: 'Missing', value: null } } });
        expect(Object.keys(body.fields)).toHaveLength(25);
        expect(body.actorId).toBeUndefined();
        // The saved record is shown to read; its form opens with Edit.
        expect(window.location.search).toBe('?id=' + body.id);
        await user.click(await screen.findByRole('button', { name: 'Edit' }));
        await waitFor(() => expect(screen.getByLabelText('Work order number')).toBeEnabled());
        expect(window.location.search).toBe('?id=' + body.id + '&edit=1');
        expect(fetch.mock.calls.some(([url, init]) => url.startsWith('/api/v1/work-orders/' + body.id + '?vessel=') && !init?.method)).toBe(true);
    });
    it('pins confirmed identity before readback503 and reopens the same record without a new POST', async () => {
        const { state, fetch } = transport();
        state.readStatus = 503;
        const view = render(<WorkOrderWorkspace />), user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled());
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Work order records or current access are unavailable/);
        const body = JSON.parse(writes(fetch)[0][1]!.body as string);
        expect(window.location.search).toBe('?id=' + body.id);
        view.unmount();
        render(<WorkOrderWorkspace />);
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/Work order records or current access are unavailable/);
        expect(writes(fetch)).toHaveLength(1);
        state.readStatus = 200;
        await user.click(screen.getByRole('button', { name: 'Retry source read' }));
        // The saved record is shown to read; its form opens with Edit.
        expect(window.location.search).toBe('?id=' + body.id);
        await user.click(await screen.findByRole('button', { name: 'Edit' }));
        await waitFor(() => expect(screen.getByLabelText('Work order number')).toBeEnabled());
        expect(window.location.search).toBe('?id=' + body.id + '&edit=1');
        expect(writes(fetch)).toHaveLength(1);
    });
    it('keeps and explicitly discards unsaved declarations without automatic commands', async () => {
        const { fetch } = transport(), user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Back to work orders' }));
        await user.click(screen.getByRole('button', { name: 'Keep editing' }));
        expect(screen.getByLabelText('Work order number')).toHaveValue('PRIVATE retained work order');
        const unload = new Event('beforeunload', { cancelable: true });
        window.dispatchEvent(unload);
        expect(unload.defaultPrevented).toBe(true);
        await user.click(screen.getByRole('button', { name: 'Back to work orders' }));
        await user.click(screen.getByRole('button', { name: 'Discard draft' }));
        await screen.findByText('SYN-001');
        expect(writes(fetch)).toHaveLength(0);
    });
    it('withdraws private inputs on identity change and restores only the original exact unknown command', async () => {
        const { state, fetch } = transport();
        state.writeStatus = 503;
        const user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByRole('button', { name: 'Retry exact work order command' });
        state.actor = workOrderId;
        act(() => requestWorkspaceRevalidation());
        await screen.findByText(/This retained draft belongs to another signed-in context/);
        expect(screen.queryByDisplayValue('PRIVATE retained work order')).not.toBeInTheDocument();
        expect(writes(fetch)).toHaveLength(1);
        state.actor = workOrderActor;
        state.writeStatus = 200;
        act(() => requestWorkspaceRevalidation());
        await user.click(await screen.findByRole('button', { name: 'Retry exact work order command' }));
        await screen.findByText(/Draft outcome recorded for revision/);
        expect(writes(fetch)).toHaveLength(2);
        expect(writes(fetch)[1][1]!.body).toBe(writes(fetch)[0][1]!.body);
        expect(writes(fetch)[1][1]!.headers).toEqual(writes(fetch)[0][1]!.headers);
    });
    it('retains an owning receipt across post-response403 until original-context recovery', async () => {
        const { state, fetch } = transport();
        state.denyAfterReceipt = true;
        const user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Work order records or current access are unavailable/);
        // U-07: leaving is never locked by an unresolved result; the frozen command stays in the page.
        expect(screen.getByRole('button', { name: 'Back to work orders' })).toBeEnabled();
        state.sessionDenied = false;
        state.denyAfterReceipt = false;
        await user.click(screen.getByRole('button', { name: 'Retry source read' }));
        await user.click(await screen.findByRole('button', { name: 'Retry exact work order command' }));
        await screen.findByText(/Draft outcome recorded for revision/);
        expect(writes(fetch)).toHaveLength(2);
        expect(writes(fetch)[1][1]!.body).toBe(writes(fetch)[0][1]!.body);
        expect(writes(fetch)[1][1]!.headers).toEqual(writes(fetch)[0][1]!.headers);
    });
    it('retains an old plan pin on context409 while allowing another declaration edit, without source criticality autofill', async () => {
        history.replaceState(null, '', '/app/work-order-center/' + workOrderVessel + '?id=' + workOrderId + '&edit=1');
        const { state, fetch } = transport();
        state.linked = true;
        state.planStatus = 409;
        render(<WorkOrderWorkspace />);
        const user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/Linked maintenance plan changed/);
        expect(screen.getByLabelText('Criticality value state')).toHaveValue('Missing');
        expect(screen.queryByText('Synthetic plan equipment')).not.toBeInTheDocument();
        await user.selectOptions(screen.getByLabelText('Work description value state'), 'Known');
        await user.type(screen.getByLabelText('Work description'), 'Retain exact equipment provenance');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Draft outcome recorded for revision/);
        expect(JSON.parse(writes(fetch)[0][1]!.body as string).plan).toEqual(workOrderPlanPinFixture());
    });
    it('does not invent a historical plan concurrency version for a new stale-context launch', async () => {
        const plan = workOrderPlanPinFixture();
        history.replaceState(null, '', '/app/work-order-center/' + workOrderVessel + '?planId=' + plan.id + '&planRevision=' + plan.revision);
        const { state, fetch } = transport();
        state.planStatus = 409;
        render(<WorkOrderWorkspace />);
        const user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/This maintenance plan context cannot be captured/);
        expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled();
        expect(writes(fetch)).toHaveLength(0);
    });
    const english = async () => { render(<WorkOrderWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); return user; };
    it('opens on the records of every vessel, shows a row to read without a form, and goes back to the same list', async () => {
        history.replaceState(null, '', '/app/work-order-center?sort=number&dir=asc');
        const { fetch } = transport(), user = await english();
        expect(await screen.findByText('SYN-WORK-ORDER · Synthetic technical vessel')).toBeInTheDocument();
        await user.dblClick(await screen.findByText('SYN-001'));
        expect(await screen.findByRole('button', { name: 'Edit' })).toBeEnabled();
        expect(screen.queryByRole('form', { name: /Work order|work order/ })).toBeNull();
        expect(window.location.pathname).toBe('/app/work-order-center/' + workOrderVessel);
        await user.click(screen.getByRole('link', { name: /Back to list/ }));
        await screen.findByText('SYN-001');
        expect(window.location.pathname + window.location.search).toBe('/app/work-order-center?sort=number&dir=asc');
        expect(writes(fetch)).toHaveLength(0);
    });
    it('cancels an open record with a reason and keeps it readable without further steps', async () => {
        history.replaceState(null, '', '/app/work-order-center/' + workOrderVessel + '?id=' + workOrderId);
        const { fetch } = transport(), user = await english();
        await user.click(await screen.findByRole('button', { name: 'Cancel record' }));
        expect(window.location.search).toBe('?id=' + workOrderId + '&remove=1');
        await user.type(await screen.findByRole('textbox', { name: /Reason/ }), 'Entered twice');
        await user.click(screen.getByRole('button', { name: 'Cancel record' }));
        expect(await screen.findByText('Entered twice')).toBeInTheDocument();
        const sent = writes(fetch);
        expect(sent).toHaveLength(1);
        expect(sent[0][0]).toContain('/vessels/' + workOrderVessel + '/record-cancellations/work-orders/' + workOrderId);
        expect(JSON.parse(sent[0][1]!.body as string)).toEqual({ expectedVersion: 1, reason: 'Entered twice' });
        expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull();
        expect(screen.queryByRole('button', { name: 'Cancel record' })).toBeNull();
    });
    it('offers no cancellation for a record the server keeps and says why at its address', async () => {
        history.replaceState(null, '', '/app/work-order-center/' + workOrderVessel + '?id=' + workOrderId + '&remove=1');
        const { state } = transport(); state.canCancel = false;
        await english();
        expect(await screen.findByText('The work order is released. It is completed or closed in its own steps.')).toHaveAttribute('data-code', 'work_order_released');
        expect(screen.queryByRole('button', { name: 'Cancel record' })).toBeNull();
    });
});
it.each([['equipment_differs_from_plan', 'equipment_id', /: The equipment is not the equipment of the linked maintenance plan/], ['job_differs_from_plan', 'job_id', /: The job is not the job of the linked maintenance plan/], ['linked_resource_unavailable', 'assigned_to', /: The linked record is not available to you/]] as const)('names the link that does not belong to the linked plan: %s', async (code, field, shown) => {
    const { state } = transport(); state.writeStatus = 422; const user = await open(); await editNew(user);
    state.refusal = { code, errors: { [field]: [code] } };
    await user.click(screen.getByRole('button', { name: 'Save draft' }));
    expect(await screen.findByText(shown)).toHaveAttribute('role', 'alert'); expect(screen.getByLabelText('Work order number')).toHaveValue('PRIVATE retained work order');
});
