import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { DowntimeWorkspace } from './DowntimeWorkspace';
import type { DowntimeRecord } from './downtime-api';
import { downtimeSourceVersion } from './downtime-fields';
import { downtimeActor, downtimeCapsFixture, downtimeId, downtimeOriginFixture, downtimeOriginId, downtimeOriginPinFixture, downtimeRecordFixture, downtimeTenant, downtimeVessel } from './downtime-test-fixtures';
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
function transport() {
    const state = { actor: downtimeActor, writable: true, writeStatus: 200, refusal: null as unknown, readStatus: 200, originStatus: 200, linked: false, sessionDenied: false, denyAfterReceipt: false, kind: 'Ship', originKinds: ['Defect', 'WorkOrder', 'Engine'] }, rows = new Map<string, DowntimeRecord>([[downtimeId, downtimeRecordFixture()]]), receipts = new Map<string, DowntimeRecord>();
    const ship = () => ({ id: downtimeVessel, companyId: downtimeTenant, code: 'SYN-DOWNTIME', name: 'Synthetic operational ship', kind: state.kind, status: 'Active', version: 1, canEdit: true });
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
        const path = new URL(url, 'https://synthetic.invalid').pathname;
        if (path === '/api/v1/auth/session')
            return state.sessionDenied ? json({}, 403) : json({ authenticated: true, canRead: true, actorId: state.actor, tenantId: downtimeTenant, csrfToken: 'synthetic-downtime-csrf' });
        if (path === '/api/v1/vessels')
            return json({ items: [ship()], offset: 0, limit: 25, hasMore: false });
        if (path === '/api/v1/vessels/' + downtimeVessel)
            return json(ship());
        if (path.includes('/downtime-origins/'))
            return state.originStatus === 200 ? json(downtimeOriginFixture()) : json({ code: state.originStatus === 409 ? 'origin_context_stale' : 'permission_denied' }, state.originStatus);
        if (path === '/api/v1/operational-downtime/capabilities')
            return json({ ...downtimeCapsFixture(), canWrite: state.writable, originKinds: state.originKinds });
        if (init?.method === 'POST' || init?.method === 'PUT') {
            if (state.writeStatus !== 200)
                return json(state.refusal ?? { code: 'command_outcome_withheld' }, state.writeStatus);
            const key = (init.headers as Record<string, string>)['Idempotency-Key'];
            let receipt = receipts.get(key);
            if (!receipt) {
                const body = JSON.parse(init.body as string), previous = rows.get(body.id), record = { ...downtimeRecordFixture(body.fields), id: body.id, origin: body.origin, revision: (previous?.revision ?? 0) + 1, version: (previous?.version ?? 0) + 1 };
                rows.set(record.id, record);
                receipt = { ...record, currentRevision: false, canEdit: false };
                receipts.set(key, receipt);
            }
            if (state.denyAfterReceipt)
                state.sessionDenied = true;
            return json(receipt);
        }
        if (path === '/api/v1/operational-downtime')
            return json({ items: [...rows.values()], offset: 0, limit: 25, hasMore: false, canWrite: state.writable, sourceVersion: downtimeSourceVersion });
        const record = [...rows.values()].find(row => path === '/api/v1/operational-downtime/' + row.id || path === '/api/v1/operational-downtime/' + row.id + '/history');
        if (record && path.endsWith('/history'))
            return json({ items: [{ ...record, origin: state.linked ? downtimeOriginPinFixture() : record.origin, canEdit: false }], offset: 0, limit: 25, hasMore: false });
        if (record)
            return state.readStatus === 200 ? json({ ...record, origin: state.linked ? downtimeOriginPinFixture() : record.origin, canEdit: state.writable }) : json({ code: 'service_unavailable' }, state.readStatus);
        return json({}, 403);
    });
    vi.stubGlobal('fetch', fetch);
    return { state, fetch };
}
const writes = (fetch: ReturnType<typeof transport>['fetch']) => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT');
beforeEach(() => { history.replaceState(null, '', '/app/operational-downtime/' + downtimeVessel); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); });
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });
async function open() { render(<DowntimeWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByRole('button', { name: 'New downtime draft' }); return user; }
async function editNew(user: ReturnType<typeof userEvent.setup>) { await user.click(screen.getByRole('button', { name: 'New downtime draft' })); await user.selectOptions(screen.getByLabelText('Declared cause value state'), 'Known'); await user.type(screen.getByLabelText('Declared cause'), 'PRIVATE retained interruption\nNo closure decision'); }
describe('T-OPS2-006 downtime workspace — authored, not executed', () => {
    it('saves an incomplete 12-fact draft without a stated loss of hire and current rights from owning GET', async () => { const { fetch } = transport(), user = await open(); await editNew(user); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' })); await screen.findByText(/Draft outcome recorded for revision/); const body = JSON.parse(writes(fetch)[0][1]!.body as string); expect(Object.keys(body.fields)).toHaveLength(12); expect(body.fields.cause.value).toBe('PRIVATE retained interruption\nNo closure decision'); expect(body.fields.loss_of_hire_flag).toEqual({ state: 'Missing', value: null }); expect(body.fields.closure_state).toBeUndefined(); expect(body.origin).toBeNull(); expect(body.sourceVersion).toBe(downtimeSourceVersion); await waitFor(() => expect(screen.getByLabelText('Declared cause')).toBeEnabled()); expect(window.location.search).toBe('?id=' + body.id); expect(screen.getByRole('group', { name: 'Downtime form actions' })).toHaveAttribute('data-layout', 'form'); });
    it('persists confirmed canonical UUID before current read503 and reopens without a new POST', async () => { const { state, fetch } = transport(); state.readStatus = 503; const view = render(<DowntimeWorkspace />), user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByRole('button', { name: 'New downtime draft' }); await editNew(user); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' })); await screen.findByText(/Downtime records or current access are unavailable/); const body = JSON.parse(writes(fetch)[0][1]!.body as string); expect(window.location.search).toBe('?id=' + body.id); view.unmount(); render(<DowntimeWorkspace />); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByText(/Downtime records or current access are unavailable/); expect(writes(fetch)).toHaveLength(1); state.readStatus = 200; await user.click(screen.getByRole('button', { name: 'Retry source read' })); await waitFor(() => expect(screen.getByLabelText('Declared cause')).toBeEnabled()); expect(writes(fetch)).toHaveLength(1); });
    it('keeps a dirty draft on cancelled navigation and explicitly discards without a command', async () => { const { fetch } = transport(), user = await open(); await editNew(user); await user.click(screen.getByRole('button', { name: 'Back to downtime drafts' })); await user.click(screen.getByRole('button', { name: 'Keep editing' })); expect(screen.getByLabelText('Declared cause')).toHaveValue('PRIVATE retained interruption\nNo closure decision'); await user.click(screen.getByRole('button', { name: 'Back to downtime drafts' })); await user.click(screen.getByRole('button', { name: 'Discard draft' })); await screen.findByRole('heading', { name: 'Recorded operational interruptions' }); expect(writes(fetch)).toHaveLength(0); });
    it('hides retained private entries from a different actor and retries the exact original body and key only after recovery', async () => { const { state, fetch } = transport(); state.writeStatus = 503; const user = await open(); await editNew(user); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' })); await screen.findByRole('button', { name: 'Retry exact downtime command' }); state.actor = downtimeId; act(() => requestWorkspaceRevalidation()); await screen.findByText(/This retained draft belongs to another signed-in context/); expect(screen.queryByLabelText('Declared cause')).not.toBeInTheDocument(); expect(writes(fetch)).toHaveLength(1); state.actor = downtimeActor; state.writeStatus = 200; act(() => requestWorkspaceRevalidation()); await user.click(await screen.findByRole('button', { name: 'Retry exact downtime command' })); await screen.findByText(/Draft outcome recorded for revision/); expect(writes(fetch)).toHaveLength(2); expect(writes(fetch)[1][1]!.body).toBe(writes(fetch)[0][1]!.body); expect(writes(fetch)[1][1]!.headers).toEqual(writes(fetch)[0][1]!.headers); });
    it('retains a confirmed receipt when the post-response session403 is unresolved', async () => { const { state, fetch } = transport(); state.denyAfterReceipt = true; const user = await open(); await editNew(user); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' })); await screen.findByText(/Downtime records or current access are unavailable/); expect(screen.getByRole('button', { name: 'Back to downtime drafts' })).toBeEnabled() /* U-07: leaving is never locked */; state.sessionDenied = false; state.denyAfterReceipt = false; await user.click(screen.getByRole('button', { name: 'Retry source read' })); await user.click(await screen.findByRole('button', { name: 'Retry exact downtime command' })); await screen.findByText(/Draft outcome recorded for revision/); expect(writes(fetch)).toHaveLength(2); expect(writes(fetch)[1][1]!.body).toBe(writes(fetch)[0][1]!.body); expect(writes(fetch)[1][1]!.headers).toEqual(writes(fetch)[0][1]!.headers); });
    it('retains exact old source pin on409 without autofilling the interruption cause or generic linked reference', async () => { history.replaceState(null, '', '/app/operational-downtime/' + downtimeVessel + '?id=' + downtimeId); const { state, fetch } = transport(); state.linked = true; state.originStatus = 409; render(<DowntimeWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByText(/The source changed/); await user.selectOptions(screen.getByLabelText('Declared cause value state'), 'Known'); await user.type(screen.getByLabelText('Declared cause'), 'Retain exact original source'); expect(screen.getByLabelText('Defect reference value state')).toHaveValue('Missing'); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' })); await screen.findByText(/Draft outcome recorded for revision/); expect(JSON.parse(writes(fetch)[0][1]!.body as string).origin).toEqual(downtimeOriginPinFixture()); });
    it('blocks stale prospective sources and never provides a successful-looking empty source or automatic retry', async () => { history.replaceState(null, '', '/app/operational-downtime/' + downtimeVessel + '?originKind=Defect&originId=' + downtimeOriginId + '&originRevision=2'); const { state, fetch } = transport(); state.originStatus = 409; render(<DowntimeWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByText(/This owning source context cannot be captured/); expect(screen.getByRole('button', { name: 'Save unassessed draft' })).toBeDisabled(); expect(writes(fetch)).toHaveLength(0); });
    it('excludes actual Tug vessels even when returned by a broad cross-mode directory', async () => { history.replaceState(null, '', '/app/operational-downtime'); const { state } = transport(); state.kind = 'Tug'; render(<DowntimeWorkspace />); const user = userEvent.setup(); await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByText('No authorized vessels returned.'); expect(screen.queryByRole('button', { name: /SYN-DOWNTIME/ })).not.toBeInTheDocument(); });
});
it('names the linked record that the server refused', async () => {
    const { state } = transport(); state.writeStatus = 400; state.refusal = { code: 'linked_resource_unavailable', errors: { voyage_id: ['linked_resource_unavailable'] } };
    const user = await open(); await editNew(user); await user.click(screen.getByRole('button', { name: 'Save unassessed draft' }));
    expect(await screen.findByText(/^.+: The linked record is not available to you/)).toHaveAttribute('role', 'alert');
});
