import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { TugWorkspace } from './TugWorkspace';
import { emptyTugInputs, tugRequestSource } from './tug-api';
import { WorkspaceVesselSwitcher } from './WorkspaceVesselSwitcher';
import { currentUnsavedState } from './unsaved-changes';
const vessel = '11111111-1111-1111-1111-111111111111', id = '22222222-2222-2222-2222-222222222222';
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } });
const context = { vessel: { id: vessel, code: 'FICTIONAL', name: 'Synthetic tug' }, mode: 'Tug', crossMode: false, roleReferences: null, roleLens: { roleState: 'Missing', roleCatalogVersion: null, roles: [], lensState: 'Missing', lensVersion: null, lenses: [] }, shipModeDestinations: [],
    canWrite: true, owners: [], jobTypes: ['Harbour Towage'], priorities: ['Normal', 'High'], requestSources: ['Customer'], tugType: 'Unavailable', tugTypeContext: null, tugTypeOptions: [], tugTypePolicyVersion: null,
    bollardPull: { value: '45.01', version: 7, provenance: 'LegacyMeasurementUnverified', freshness: 'Unknown', observedAt: null, source: 'TugProfile' }, equipment: null, equipmentCoverage: 'Unavailable', readiness: 'Unknown', reason: 'VerifiedMeasurementCertificateCrewAndAssignmentAdaptersUnavailable' };
const row = { id, vesselId: vessel, jobNumber: 'TUG-SYNTHETIC', revision: 1, version: 8, inputs: emptyTugInputs(), provenance: 'UserDeclaredUnverified', savedAt: '2026-11-01T00:00:00Z', missing: ['requested_start'], replayed: false, sourceVersion: tugRequestSource, state: 'Draft' as const };
const fetcher = vi.fn();
let mutate: (init: RequestInit) => Promise<Response>;
let actorId: string, tenantId: string, canWrite: boolean;
let savedRow: typeof row | null;
beforeEach(() => {
    savedRow = null;
    actorId = '33333333-3333-3333-3333-333333333333';
    tenantId = '44444444-4444-4444-4444-444444444444';
    canWrite = true;
    history.replaceState(null, '', `/app/tug-job-intake?vessel=${vessel}`);
    Object.defineProperty(navigator, 'onLine', { value: true, configurable: true });
    mutate = async (init) => json({ ...row, id: JSON.parse(init.body as string).clientId, inputs: JSON.parse(init.body as string).inputs });
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
        if (url.includes('/plan/options'))
            return json({ state: 'Unavailable', policyVersion: null, canWrite: false, tugs: [], types: [], offline: 'UnavailableForTug' });
        if (url.includes('/plan/history'))
            return json({ items: [], coverage: 'Latest100CurrentlyAuthorizedRevisions' });
        if (url.includes('/plan?'))
            return json({ state: 'Missing', plan: null, evidence: null });
        if (init?.method === 'POST' || init?.method === 'PUT') {
            const response = await mutate(init);
            if (response.ok)
                savedRow = await response.clone().json() as typeof row;
            return response;
        }
        if (url.endsWith('auth/session'))
            return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' });
        if (url === '/api/v1/workspace')
            return json({ destinations: [], canSearch: false, canWriteRegulatory: false });
        if (url.includes('tug-command'))
            return json({ ...context, canWrite });
        if (url.includes('tug-job-board'))
            return json({ items: [{ request: row, windowState: 'MissingStart', plannedTimeSource: 'RequestedWindowOnly;NoApprovedPlan', assignedTugs: [], assignmentCoverage: 'UnavailableControlledAssignmentAdapter', availableBollardPull: null, readiness: 'Unknown', conflict: 'Unknown', declaredComparisons: [], comparisonCoverage: 'VisiblePageEnteredDataOnly', blockingReasons: ['AssignmentCoverageUnavailable'], nextAction: 'CompleteDraft', detailHref: `/app/tug-job-detail/${id}?vessel=${vessel}` }], hasMore: false });
        return json(savedRow ?? row);
    });
    vi.stubGlobal('fetch', fetcher);
});
afterEach(() => { cleanup(); vi.unstubAllGlobals(); fetcher.mockReset(); });
async function english() { await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByLabelText('Assisted vessel', { exact: true }); }
describe('T-TUG-001/002/003 UI behavior; mocked API, all execution DEFERRED', () => {
    it('keeps exact BP and optional end in an explicitly incomplete draft request', async () => {
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Required BP (tonnes, exact decimal)'), '45.01');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText('Draft saved. Operational approval remains unavailable.');
        const write = fetcher.mock.calls.find(c => c[1]?.method === 'POST')!;
        expect(JSON.parse(write[1].body).inputs.requiredBollardPull).toBe('45.01');
        expect(JSON.parse(write[1].body).inputs.requestedEnd).toBeNull();
    });
    it('retains uncertain attempt including original ID, key and body, freezing edits until retry', async () => {
        let count = 0;
        mutate = async (init) => { if (count++ === 0)
            throw new TypeError('synthetic transport loss'); return json({ ...row, id: JSON.parse(init.body as string).clientId }); };
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL retained');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Save outcome uncertain/);
        expect(screen.getByLabelText('Assisted vessel', { exact: true })).toBeDisabled();
        await userEvent.click(screen.getByRole('button', { name: 'Retry' }));
        await screen.findByText('Draft saved. Operational approval remains unavailable.');
        const attempts = fetcher.mock.calls.filter(c => c[1]?.method === 'POST');
        expect(attempts).toHaveLength(2);
        expect(attempts[0][1].body).toBe(attempts[1][1].body);
        expect(attempts[0][1].headers['Idempotency-Key']).toBe(attempts[1][1].headers['Idempotency-Key']);
    });
    it('DEV021-AC-07 blocks a shell vessel switch with the saving reason and no request while the outcome is uncertain', async () => {
        mutate = async () => { throw new TypeError('synthetic transport loss'); };
        const other = '55555555-5555-5555-5555-555555555555';
        const base = fetcher.getMockImplementation()!;
        fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.includes('/vessels?')
            ? json({ items: [{ id: other, companyId: tenantId, code: 'SYN-2', name: 'FICTIONAL vessel 2', kind: 'Tug', status: 'Active', version: 1, canEdit: false }], offset: 0, limit: 25, hasMore: false })
            : base(url, init));
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL retained');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Save outcome uncertain/);
        expect(currentUnsavedState()).toBe('saving');
        const onNavigate = vi.fn(), onClose = vi.fn();
        const switcher = render(<WorkspaceVesselSwitcher session={{ authenticated: true, canRead: true, actorId, tenantId, tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic-only', setupRequired: false, canReadCompanies: false, canCreate: false, canSearch: false }} vessel={vessel} language="en" onClose={onClose} onNavigate={onNavigate}/>);
        const writes = fetcher.mock.calls.filter(c => c[1]?.method === 'POST').length;
        const contextChecks = () => fetcher.mock.calls.filter(c => String(c[0]).includes(`workspace/context/${other}`)).length;
        const before = contextChecks();
        await userEvent.click(await within(switcher.container).findByRole('button', { name: 'SYN-2 · FICTIONAL vessel 2 · Tug' }));
        expect(await within(switcher.container).findByRole('alert')).toHaveTextContent('A save is still in progress.');
        expect(onNavigate).not.toHaveBeenCalled();
        expect(onClose).not.toHaveBeenCalled();
        expect(contextChecks()).toBe(before);
        expect(before).toBe(0);
        expect(fetcher.mock.calls.filter(c => c[1]?.method === 'POST')).toHaveLength(writes);
        expect(screen.getByLabelText('Assisted vessel', { exact: true })).toHaveValue('FICTIONAL retained');
    });
    it('protects dirty navigation and retains the draft when the user stays', async () => {
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL keep');
        await userEvent.click(screen.getByRole('link', { name: 'Job board' }));
        await userEvent.click(screen.getByRole('button', { name: 'Keep editing' }));
        expect(screen.getByLabelText('Assisted vessel', { exact: true })).toHaveValue('FICTIONAL keep');
        expect(location.pathname).toBe('/app/tug-job-intake');
    });
    it('shows actual coverage and Unknown without claiming assigned tugs or approved planned times', async () => {
        history.replaceState(null, '', `/app/tug-job-board?vessel=${vessel}&view=board`);
        render(<TugWorkspace />);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByRole('link', { name: 'TUG-SYNTHETIC' });
        expect(screen.getByText('Controlled assignment data unavailable')).toBeVisible();
        expect(screen.getByText('Requested window only; no approved plan')).toBeVisible();
        expect(screen.queryByText('Ready', { exact: true })).not.toBeInTheDocument();
        await userEvent.click(screen.getByRole('link', { name: 'TUG-SYNTHETIC' }));
        await waitFor(() => expect(location.pathname).toBe(`/app/tug-job-detail/${id}`));
    });
    it('denies malformed duplicate query selectors before fetching product data', async () => {
        history.replaceState(null, '', `/app/tug-job-board?vessel=${vessel}&vessel=${id}`);
        render(<TugWorkspace />);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByText('Data unavailable. Reconnect and retry.');
        expect(fetcher).not.toHaveBeenCalled();
    });
    it('groups the intake by work context and associates server validation with the exact field', async () => {
        mutate = async () => json({ code: 'invalid_tug_request', errors: { assisted_vessel: ['synthetic-field-error'] } }, 400);
        render(<TugWorkspace />);
        await english();
        expect(screen.getByRole('group', { name: 'Request and assisted vessel' })).toBeVisible();
        expect(screen.getByRole('group', { name: 'Requested time and location' })).toBeVisible();
        expect(screen.getByRole('group', { name: 'Resource needs and notes' })).toBeVisible();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        const input = await screen.findByLabelText('Assisted vessel', { exact: true });
        await waitFor(() => expect(input).toHaveAttribute('aria-invalid', 'true'));
        expect(input).toHaveAccessibleDescription('Invalid value.');
        expect(input).not.toBeDisabled();
    });
    it.each(['actor', 'tenant'] as const)('never sends retained inputs after the %s changes before saving', async (change) => {
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL private draft');
        if (change === 'actor')
            actorId = id;
        else
            tenantId = id;
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByRole('button', { name: 'Recheck access' });
        expect(fetcher.mock.calls.filter(c => ['POST', 'PUT'].includes(c[1]?.method))).toHaveLength(0);
        expect(screen.queryByDisplayValue('FICTIONAL private draft')).not.toBeInTheDocument();
        expect(screen.queryByText('Draft saved. Operational approval remains unavailable.')).not.toBeInTheDocument();
    });
    it('withholds a successful write after identity changes and restores only its original frozen attempt', async () => {
        const original = actorId;
        mutate = async (init) => { actorId = id; return json({ ...row, id: JSON.parse(init.body as string).clientId, inputs: JSON.parse(init.body as string).inputs }); };
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL original owner');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByRole('button', { name: 'Recheck access' });
        expect(screen.queryByText('Draft saved. Operational approval remains unavailable.')).not.toBeInTheDocument();
        expect(location.pathname).toBe('/app/tug-job-intake');
        actorId = original;
        await userEvent.click(screen.getByRole('button', { name: 'Recheck access' }));
        await screen.findByText(/Save outcome uncertain/);
        expect(screen.getByLabelText('Assisted vessel', { exact: true })).toBeDisabled();
        mutate = async (init) => json({ ...row, id: JSON.parse(init.body as string).clientId, inputs: JSON.parse(init.body as string).inputs });
        await userEvent.click(screen.getByRole('button', { name: 'Retry' }));
        await screen.findByText('Draft saved. Operational approval remains unavailable.');
        const writes = fetcher.mock.calls.filter(c => c[1]?.method === 'POST');
        expect(writes).toHaveLength(2);
        expect(writes[0][1].body).toBe(writes[1][1].body);
        expect(writes[0][1].headers['Idempotency-Key']).toBe(writes[1][1].headers['Idempotency-Key']);
    });
    it('preserves an uncertain command through a later denial and current-access recovery', async () => {
        let count = 0;
        mutate = async (init) => ++count === 1 ? json({}, 503) : count === 2 ? json({}, 403) : json({ ...row, id: JSON.parse(init.body as string).clientId, inputs: JSON.parse(init.body as string).inputs });
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL exact retry');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Save outcome uncertain/);
        await userEvent.click(screen.getByRole('button', { name: 'Retry' }));
        await screen.findByRole('button', { name: 'Recheck access' });
        await userEvent.click(screen.getByRole('button', { name: 'Recheck access' }));
        expect(await screen.findByLabelText('Assisted vessel', { exact: true })).toBeDisabled();
        await userEvent.click(screen.getByRole('button', { name: 'Retry' }));
        await screen.findByText('Draft saved. Operational approval remains unavailable.');
        const writes = fetcher.mock.calls.filter(c => c[1]?.method === 'POST');
        expect(writes).toHaveLength(3);
        expect(new Set(writes.map(call => call[1].body)).size).toBe(1);
        expect(new Set(writes.map(call => call[1].headers['Idempotency-Key'])).size).toBe(1);
    });
    it('locks duplicate submits synchronously before the first identity request finishes', async () => {
        let resolve!: (response: Response) => void;
        mutate = () => new Promise<Response>(done => { resolve = done; });
        render(<TugWorkspace />);
        await english();
        const form = screen.getByRole('form', { name: 'Job intake' });
        act(() => { fireEvent.submit(form); fireEvent.submit(form); });
        await waitFor(() => expect(fetcher.mock.calls.filter(c => c[1]?.method === 'POST')).toHaveLength(1));
        const write = fetcher.mock.calls.find(c => c[1]?.method === 'POST')!;
        await act(async () => { resolve(json({ ...row, id: JSON.parse(write[1].body).clientId })); });
        await screen.findByText('Draft saved. Operational approval remains unavailable.');
    });
    it('explains that discarding an uncertain local draft cannot cancel an already submitted command', async () => {
        mutate = async () => json({}, 503);
        render(<TugWorkspace />);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Save outcome uncertain/);
        await userEvent.click(screen.getByRole('link', { name: 'Job board' }));
        const dialog = screen.getByRole('dialog');
        expect(dialog).toHaveAccessibleDescription(/does not cancel a command already sent/);
        await userEvent.click(screen.getByRole('button', { name: 'Keep editing' }));
        expect(screen.getByRole('button', { name: 'Retry' })).toBeEnabled();
        expect(location.pathname).toBe('/app/tug-job-intake');
    });
    it('withdraws retained inputs on focus identity change and recovers them only for the original actor', async () => {
        const original = actorId;
        render(<TugWorkspace />);
        await english();
        await userEvent.type(screen.getByLabelText('Assisted vessel', { exact: true }), 'FICTIONAL retained on focus');
        actorId = id;
        fireEvent(window, new Event('focus'));
        await screen.findByRole('button', { name: 'Recheck access' });
        expect(screen.queryByDisplayValue('FICTIONAL retained on focus')).not.toBeInTheDocument();
        actorId = original;
        await userEvent.click(screen.getByRole('button', { name: 'Recheck access' }));
        expect(await screen.findByLabelText('Assisted vessel', { exact: true })).toHaveValue('FICTIONAL retained on focus');
        expect(fetcher.mock.calls.filter(c => ['POST', 'PUT'].includes(c[1]?.method))).toHaveLength(0);
    });
    // UAT3 B-11 (PO UAT 07.12.2026): the refusal names the fields in words and never shows the server code.
    it('words a validation refusal per field without the raw validation_failed code', async () => {
        mutate = async () => json({ code: 'validation_failed', errors: { 'inputs.requestedEnd': ['end_before_start'] }, correlationId: 'synthetic' }, 400);
        render(<TugWorkspace />);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        const alert = await screen.findByText('Some fields are invalid. Correct the marked fields and save again.');
        const box = alert.closest('[role="alert"]') as HTMLElement;
        expect(within(box).getByText('Requested end (conditional): The end cannot be before the start.')).toBeInTheDocument();
        expect(document.body.textContent).not.toContain('validation_failed');
    });
    // UAT3 B-08: a business 409 is not "the record changed"; the draft stays editable.
    it('words a business refusal on save by its code and keeps the draft editable', async () => {
        mutate = async () => json({ code: 'idempotency_key_reused', correlationId: 'synthetic' }, 409);
        render(<TugWorkspace />);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));
        expect(await screen.findByText('This request was already sent with different content. Reload the page and try again.')).toBeInTheDocument();
        expect(screen.getByLabelText('Assisted vessel', { exact: true })).not.toBeDisabled();
    });
    // UAT3 B-10: the lifecycle and planning panels shared one React key; each refused submit added another lifecycle section.
    it('keeps exactly one request lifecycle section after repeated refused submissions', async () => {
        const errors = vi.spyOn(console, 'error');
        history.replaceState(null, '', `/app/tug-job-detail/${id}?vessel=${vessel}`);
        mutate = async () => json({ code: 'tug_request_incomplete', missing: ['requested_start'], correlationId: 'synthetic' }, 422);
        render(<TugWorkspace />);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        for (let i = 0; i < 3; i++) {
            await userEvent.click(await screen.findByRole('button', { name: 'Submit request' }));
            await waitFor(() => expect(screen.getAllByText('Submission blocked: required data is missing', { exact: false }).length).toBeGreaterThan(1));
            await waitFor(() => expect(screen.getByRole('button', { name: 'Submit request' })).toBeEnabled());
        }
        expect(screen.getAllByRole('region', { name: 'Request lifecycle' })).toHaveLength(1);
        expect(errors.mock.calls.some(call => String(call[0]).includes('same key'))).toBe(false);
        errors.mockRestore();
    });
    it('opens a request read only; its form and its cancel step have their own address', async () => {
        history.replaceState(null, '', `/app/tug-job-detail/${id}?vessel=${vessel}&q=FIC&list=all`);
        render(<TugWorkspace />);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await screen.findByRole('region', { name: 'Request lifecycle' });
        expect(screen.queryByLabelText('Assisted vessel', { exact: true })).toBeNull();
        expect(screen.getByRole('link', { name: /Back to list/ })).toHaveAttribute('href', '/app/tug-job-board?q=FIC');
        await userEvent.click(screen.getByRole('button', { name: 'Edit draft' }));
        expect(location.search).toBe(`?vessel=${vessel}&mode=edit&q=FIC&list=all`);
        expect(await screen.findByLabelText('Assisted vessel', { exact: true })).toBeEnabled();
        cleanup(); history.replaceState(null, '', `/app/tug-job-detail/${id}?vessel=${vessel}&mode=remove`); render(<TugWorkspace />);
        expect(await screen.findByLabelText(/Cancel(lation)? reason/i)).toBeVisible();
    });
    it('shows the jobs of one tug in the standard grid and leads to the readiness board', async () => {
        history.replaceState(null, '', `/app/tug-job-board?vessel=${vessel}`);
        render(<TugWorkspace />);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        const view = await screen.findByRole('group', { name: 'View' });
        expect(within(view).getByRole('button', { name: 'List' })).toHaveAttribute('aria-pressed', 'true');
        await userEvent.click(within(view).getByRole('button', { name: 'Job board' }));
        expect(location.search).toBe(`?vessel=${vessel}&view=board`);
        expect(await screen.findByRole('link', { name: 'TUG-SYNTHETIC' })).toBeVisible();
    });
});
