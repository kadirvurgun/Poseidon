import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, configure, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { DefectWorkspace } from './DefectWorkspace';
import { defectSourceVersion } from './defect-fields';
import type { DefectRecord } from './defect-api';
import { defectActor, defectAssetFixture, defectAssetPinFixture, defectCapsFixture, defectId, defectRecordFixture, defectTenant, defectVessel } from './defect-test-fixtures';
// Measured alone on 20.12.2026 with --maxWorkers=2: the slowest test takes 2.0 s (9.7 s for the file); a first findBy waits up to about 1.5 s for its record.
// Under the full suite both run two to three times slower, so the waits and the test limit get room here. Nothing is skipped.
configure({ asyncUtilTimeout: 5000 }); vi.setConfig({ testTimeout: 15000 });
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
function transport() {
    const state = { actor: defectActor, writable: true, writeStatus: 200, readStatus: 200, assetStatus: 200, sessionDenied: false, denyAfterReceipt: false, linked: false, cancelled: false, canCancel: true, linkedWithheld: false };
    const rows = new Map<string, DefectRecord>([[defectId, defectRecordFixture()]]), receipts = new Map<string, DefectRecord>();
    const vessel = { id: defectVessel, companyId: defectTenant, code: 'SYN-DEFECT', name: 'Synthetic technical vessel', kind: 'Tug', status: 'Active', version: 1, canEdit: true };
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
        const path = new URL(url, 'https://synthetic.invalid').pathname;
        if (path === '/api/v1/auth/session')
            return state.sessionDenied ? json({}, 403) : json({ authenticated: true, canRead: true, actorId: state.actor, tenantId: defectTenant, csrfToken: 'synthetic-defect-csrf' });
        if (path === '/api/v1/vessels')
            return json({ items: [vessel], offset: 0, limit: 25, hasMore: false });
        if (path === '/api/v1/vessels/' + defectVessel)
            return json(vessel);
        if (path.includes('/defect-asset-context/'))
            return state.assetStatus === 200 ? json(defectAssetFixture()) : json({ code: state.assetStatus === 409 ? 'asset_context_stale' : 'permission_denied' }, state.assetStatus);
        if (path === '/api/v1/defects/fleet')
            return json({ items: [{ id: defectId, vesselId: defectVessel, vesselCode: 'SYN-DEFECT', vesselName: 'Synthetic technical vessel', version: 1, number: { state: 'Known', value: 'SYN-001' }, consequence: { state: 'Missing', value: null }, criticality: { state: 'Missing', value: null }, recordedAt: { state: 'Missing', value: null }, assessedCriticality: null, stage: null, temporaryMeasure: 'MEASURE_MISSING', cancelled: state.cancelled, canEdit: state.writable && !state.cancelled && !state.linkedWithheld, canCancel: state.canCancel && !state.cancelled && !state.linkedWithheld, savedAt: '2026-11-20T08:00:00Z', linkedSourceWithheld: state.linkedWithheld }],
                truncated: false, canWrite: state.writable, fleet: [{ id: defectVessel, code: 'SYN-DEFECT', name: 'Synthetic technical vessel', kind: 'Tug', canWrite: state.writable, status: 'Active' }], coverage: [] });
        if (path.includes('/record-cancellations/defects/')) {
            if (init?.method === 'POST') { state.cancelled = true; return json({ id: defectId, revision: 1, version: 1, replayed: false }); }
            return json({ recordId: path.split('/').at(-1), vesselId: defectVessel, module: 'Defect', version: 1, canCancel: state.canCancel && !state.cancelled, refusal: state.cancelled ? 'record_cancelled' : state.canCancel ? null : 'defect_restricts_vessel',
                cancellation: state.cancelled ? { recordRevision: 1, reason: 'Entered twice', actorId: defectActor, byCurrentActor: true, cancelledAt: '2026-11-20T09:00:00Z' } : null });
        }
        if (path === '/api/v1/defects/capabilities')
            return json({ ...defectCapsFixture(), canWrite: state.writable });
        if (init?.method === 'POST' || init?.method === 'PUT') {
            if (state.writeStatus !== 200)
                return json({ code: 'command_outcome_withheld' }, state.writeStatus);
            const key = (init.headers as Record<string, string>)['Idempotency-Key'];
            let receipt = receipts.get(key);
            if (!receipt) {
                const body = JSON.parse(init.body as string), previous = rows.get(body.id), record = { ...defectRecordFixture(), id: body.id, fields: body.fields, asset: body.asset, revision: (previous?.revision ?? 0) + 1, version: (previous?.version ?? 0) + 1 };
                rows.set(record.id, record);
                receipt = { ...record, currentRevision: false, canEdit: false };
                receipts.set(key, receipt);
            }
            if (state.denyAfterReceipt)
                state.sessionDenied = true;
            return json(receipt);
        }
        if (path === '/api/v1/defects')
            return json({ items: [...rows.values()], offset: 0, limit: 25, hasMore: false, canWrite: state.writable, sourceVersion: defectSourceVersion });
        const record = [...rows.values()].find(row => path === '/api/v1/defects/' + row.id || path === '/api/v1/defects/' + row.id + '/history');
        if (record && path.endsWith('/history'))
            return json({ items: [{ ...record, asset: state.linked ? defectAssetPinFixture() : record.asset, canEdit: false }], offset: 0, limit: 25, hasMore: false });
        if (record)
            return state.readStatus === 200 ? json({ ...record, asset: state.linked ? defectAssetPinFixture() : record.asset, canEdit: state.writable }) : json({ code: 'service_unavailable' }, state.readStatus);
        return json({}, 403);
    });
    vi.stubGlobal('fetch', fetch);
    return { state, fetch };
}
const writes = (fetch: ReturnType<typeof transport>['fetch']) => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT');
beforeEach(() => { history.replaceState(null, '', '/app/defects/' + defectVessel); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); });
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });
async function open() { render(<DefectWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled()); return user; }
async function editNew(user: ReturnType<typeof userEvent.setup>) { await user.click(screen.getByRole('button', { name: 'New' })); await user.type(await screen.findByLabelText('Defect number'), 'PRIVATE retained declaration'); }
describe('T-S8-004 defect workspace — authored, not executed', () => {
    it('saves an incomplete unassessed declaration then establishes current edit rights from owning GET', async () => {
        const { fetch } = transport(), user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Declaration outcome recorded for revision/);
        // T34: the confirmed save is also announced in a success toast.
        expect(await screen.findByText(/^Defect record saved \(revision r\d+\)$/)).toBeInTheDocument();
        const body = JSON.parse(writes(fetch)[0][1]!.body as string);
        expect(body).toMatchObject({ expectedVersion: 0, asset: null, sourceVersion: defectSourceVersion, fields: { defect_no: { state: 'Known', value: 'PRIVATE retained declaration' }, safeguard: { state: 'Missing', value: null }, temporary_measure_expires_at: { state: 'Missing', value: null } } });
        expect(Object.keys(body.fields)).toHaveLength(11);
        expect(body.actorId).toBeUndefined();
        // The saved record is shown to read; its form opens with Edit.
        expect(window.location.search).toBe('?id=' + body.id);
        await user.click(await screen.findByRole('button', { name: 'Edit' }));
        await waitFor(() => expect(screen.getByLabelText('Defect number')).toBeEnabled());
        expect(window.location.search).toBe('?id=' + body.id + '&edit=1');
        expect(fetch.mock.calls.some(([url, init]) => url.startsWith('/api/v1/defects/' + body.id + '?vessel=') && !init?.method)).toBe(true);
    });
    // PO6-A item 3 (PO UAT 23.12.2026): an empty defect was saved without a word. A draft stays incomplete, but states one fact.
    it('refuses to save a declaration that states nothing and sends no command', async () => {
        const { fetch } = transport(), user = await open();
        await user.click(screen.getByRole('button', { name: 'New' }));
        await user.click(await screen.findByRole('button', { name: 'Save draft' }));
        expect(await screen.findByTestId('defect-identity-missing')).toHaveTextContent('An empty defect cannot be saved');
        expect(writes(fetch)).toHaveLength(0);
    });
    it('pins confirmed identity before readback503 and reopens the same record without a new POST', async () => {
        const { state, fetch } = transport();
        state.readStatus = 503;
        const view = render(<DefectWorkspace />), user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled());
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Defect records or current access are unavailable/);
        const body = JSON.parse(writes(fetch)[0][1]!.body as string);
        expect(window.location.search).toBe('?id=' + body.id);
        view.unmount();
        render(<DefectWorkspace />);
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/Defect records or current access are unavailable/);
        expect(writes(fetch)).toHaveLength(1);
        state.readStatus = 200;
        await user.click(screen.getByRole('button', { name: 'Retry source read' }));
        // The saved record is shown to read; its form opens with Edit.
        expect(window.location.search).toBe('?id=' + body.id);
        await user.click(await screen.findByRole('button', { name: 'Edit' }));
        await waitFor(() => expect(screen.getByLabelText('Defect number')).toBeEnabled());
        expect(window.location.search).toBe('?id=' + body.id + '&edit=1');
        expect(writes(fetch)).toHaveLength(1);
    });
    it('keeps and explicitly discards unsaved declarations without automatic commands', async () => {
        const { fetch } = transport(), user = await open();
        await editNew(user);
        await user.click(screen.getByRole('button', { name: 'Back to list' }));
        await user.click(screen.getByRole('button', { name: 'Keep editing' }));
        expect(screen.getByLabelText('Defect number')).toHaveValue('PRIVATE retained declaration');
        const unload = new Event('beforeunload', { cancelable: true });
        window.dispatchEvent(unload);
        expect(unload.defaultPrevented).toBe(true);
        await user.click(screen.getByRole('button', { name: 'Back to list' }));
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
        await screen.findByRole('button', { name: 'Retry exact defect command' });
        state.actor = defectId;
        act(() => requestWorkspaceRevalidation());
        await screen.findByText(/This retained draft belongs to another signed-in context/);
        expect(screen.queryByDisplayValue('PRIVATE retained declaration')).not.toBeInTheDocument();
        expect(writes(fetch)).toHaveLength(1);
        state.actor = defectActor;
        state.writeStatus = 200;
        act(() => requestWorkspaceRevalidation());
        await user.click(await screen.findByRole('button', { name: 'Retry exact defect command' }));
        await screen.findByText(/Declaration outcome recorded for revision/);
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
        await screen.findByText(/Defect records or current access are unavailable/);
        // U-07: an unknown or refused result no longer locks leaving; the frozen command stays in the page.
        expect(screen.getByRole('button', { name: 'Back to list' })).toBeEnabled();
        state.sessionDenied = false;
        state.denyAfterReceipt = false;
        await user.click(screen.getByRole('button', { name: 'Retry source read' }));
        await user.click(await screen.findByRole('button', { name: 'Retry exact defect command' }));
        await screen.findByText(/Declaration outcome recorded for revision/);
        expect(writes(fetch)).toHaveLength(2);
        expect(writes(fetch)[1][1]!.body).toBe(writes(fetch)[0][1]!.body);
        expect(writes(fetch)[1][1]!.headers).toEqual(writes(fetch)[0][1]!.headers);
    });
    it('retains an old asset pin on context409 while allowing another declaration edit, without source criticality autofill', async () => {
        history.replaceState(null, '', '/app/defects/' + defectVessel + '?id=' + defectId + '&edit=1');
        const { state, fetch } = transport();
        state.linked = true;
        state.assetStatus = 409;
        render(<DefectWorkspace />);
        const user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/Linked equipment changed after this declaration/);
        expect(screen.getByLabelText('Declared criticality')).toHaveValue('');
        expect(screen.getByLabelText('Declared criticality: Unknown')).not.toBeChecked();
        expect(screen.queryByText('Synthetic equipment')).not.toBeInTheDocument();
        await user.type(screen.getByLabelText('Declaration notes'), 'Retain exact equipment provenance');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Declaration outcome recorded for revision/);
        expect(JSON.parse(writes(fetch)[0][1]!.body as string).asset).toEqual(defectAssetPinFixture());
    });
    it('does not invent a historical asset concurrency version for a new stale-context launch', async () => {
        const asset = defectAssetPinFixture();
        history.replaceState(null, '', '/app/defects/' + defectVessel + '?assetId=' + asset.id + '&assetRevision=' + asset.revision);
        const { state, fetch } = transport();
        state.assetStatus = 409;
        render(<DefectWorkspace />);
        const user = userEvent.setup();
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText(/This equipment context cannot be captured/);
        expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled();
        expect(writes(fetch)).toHaveLength(0);
    });
    const english = async () => { render(<DefectWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); return user; };
    it('opens on the records of every vessel, shows a row to read without a form, and goes back to the same list', async () => {
        history.replaceState(null, '', '/app/defects?sort=number&dir=asc');
        const { fetch } = transport(), user = await english();
        expect(await screen.findByText('SYN-DEFECT · Synthetic technical vessel')).toBeInTheDocument();
        await user.dblClick(await screen.findByText('SYN-001'));
        expect(await screen.findByRole('button', { name: 'Edit' })).toBeEnabled();
        expect(screen.queryByRole('form', { name: /Defect|declaration/ })).toBeNull();
        expect(window.location.pathname).toBe('/app/defects/' + defectVessel);
        await user.click(screen.getByRole('link', { name: /Back to list/ }));
        await screen.findByText('SYN-001');
        expect(window.location.pathname + window.location.search).toBe('/app/defects?sort=number&dir=asc');
        expect(writes(fetch)).toHaveLength(0);
    });
    // UAT QA-001 (29.12.2026): a saved defect vanished from the list because a linked source of its vessel was no longer readable. The server
    // now lists such a record marked; the list shows it with the mark and offers no edit or cancel for it.
    it('lists a record whose linked source is withheld, marked and without edit or cancel', async () => {
        const { state } = transport(); state.linkedWithheld = true;
        await english();
        expect(await screen.findByText('SYN-001')).toBeInTheDocument();
        expect(await screen.findByTestId('defect-linked-withheld')).toHaveTextContent('Linked source not available');
        expect(screen.queryByText(/Some records are not shown/)).toBeNull();
    });
    it('cancels an open record with a reason and keeps it readable without further steps', async () => {
        history.replaceState(null, '', '/app/defects/' + defectVessel + '?id=' + defectId);
        const { fetch } = transport(), user = await english();
        await user.click(await screen.findByRole('button', { name: 'Cancel record' }));
        expect(window.location.search).toBe('?id=' + defectId + '&remove=1');
        await user.type(await screen.findByRole('textbox', { name: /Reason/ }), 'Entered twice');
        await user.click(screen.getByRole('button', { name: 'Cancel record' }));
        expect(await screen.findByText('Entered twice')).toBeInTheDocument();
        const sent = writes(fetch);
        expect(sent).toHaveLength(1);
        expect(sent[0][0]).toContain('/vessels/' + defectVessel + '/record-cancellations/defects/' + defectId);
        expect(JSON.parse(sent[0][1]!.body as string)).toEqual({ expectedVersion: 1, reason: 'Entered twice' });
        expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull();
        expect(screen.queryByRole('button', { name: 'Cancel record' })).toBeNull();
    });
    it('offers no cancellation for a record the server keeps and says why at its address', async () => {
        history.replaceState(null, '', '/app/defects/' + defectVessel + '?id=' + defectId + '&remove=1');
        const { state } = transport(); state.canCancel = false;
        await english();
        expect(await screen.findByText('This defect may restrict the vessel or its criticality is not known. Assess and close it; it is not cancelled.')).toHaveAttribute('data-code', 'defect_restricts_vessel');
        expect(screen.queryByRole('button', { name: 'Cancel record' })).toBeNull();
    });
});
