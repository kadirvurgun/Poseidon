import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ImportWorkspace } from './ImportWorkspace';
import * as api from './import-api';
import { currentUnsavedState } from './unsaved-changes';
import { gridRow, rowAction, rowActions } from './list-grid.test-helper';
const vessel = '11111111-1111-1111-1111-111111111111', id = '22222222-2222-2222-2222-222222222222', previewId = '33333333-3333-3333-3333-333333333333';
const template: api.ImportTemplate = { category: 'equipment', version: 'v1/equipment', fingerprint: 'ABC', fields: [{ key: 'record_key', requiredInput: true, userWritable: true }, { key: 'level', requiredInput: true, userWritable: true }], allowSourceColumnReuse: false, format: 'xlsx-single-sheet', maxBytes: 2097152, maxRows: 500, maxColumns: 40, maxCellCharacters: 4096, numericPolicy: 'exact', commitPolicy: 'atomic trial' };
const batch: api.ImportBatch = { id, category: 'equipment', revision: 2, version: 7, state: 'MappingDraft', template, headers: ['PRIVATE HEADER', 'Level'], bindings: [{ sourceColumn: 0, targetField: 'record_key' }, { sourceColumn: 1, targetField: 'level' }], rowCount: 26, sourceHash: 'HASH', createdAt: '2026-11-01T00:00:00Z', reviewerState: 'Unassigned', committedAt: null, committedPreviewId: null };
const page = (offset = 0): api.Preview => ({ previewId, revision: '2', templateVersion: template.version, templateFingerprint: template.fingerprint, totalRows: 26, validRows: 26, rejectedRows: 0, offset, limit: 25, hasMore: offset === 0, rows: Array.from({ length: offset === 0 ? 25 : 1 }, (_, i) => ({ rowNumber: offset + i + 2, outcome: 'valid', issues: [] })) });
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const fetcher = vi.fn();
let commit: (init: RequestInit) => Promise<Response>;
beforeEach(() => {
    history.replaceState(null, '', `/app/excel-migration/${vessel}?batch=${id}`);
    commit = async () => json({ batchId: id, state: 'Committed', importedRows: 26, previewId, replayed: false });
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
        if (url.endsWith('/auth/session'))
            return json({ authenticated: true, canRead: true, tenantId: vessel, actorId: id, csrfToken: 'SYNTHETIC-SESSION' });
        if (url.endsWith('/templates'))
            return json([template]);
        if (url.endsWith('/mapping'))
            return json({ ...batch, state: 'MappingDraft' });
        if (url.endsWith('/commit'))
            return commit(init!);
        if (url.endsWith('/preview'))
            return json(page());
        if (url.includes('/previews/'))
            return json(page(url.includes('offset=25') ? 25 : 0));
        if (url.includes('/imports?'))
            return json({ items: [], hasMore: false });
        return json(batch);
    });
    vi.stubGlobal('fetch', fetcher);
});
afterEach(() => { cleanup(); vi.unstubAllGlobals(); fetcher.mockReset(); });
async function english() { await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en"); await screen.findByRole('button', { name: 'Validate and preview' }); }
describe('DEV-069 connected importer (authored UI mocks; execution DEFERRED)', () => {
    it('makes both handoff components reachable and never commits during preview', async () => {
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await screen.findByRole('table', { name: 'Source row outcomes' });
        expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('/mapping'))).toBe(true);
        expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('/commit'))).toBe(false);
        expect(location.search).toContain(`preview=${previewId}`);
    });
    it('loads real offset pages with the exact schema and preview context', async () => {
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await userEvent.click(await screen.findByRole('button', { name: 'Next page' }));
        await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).includes('offset=25') && String(url).includes('fingerprint=ABC'))).toBe(true));
        expect(await screen.findByText('27', { selector: 'th' })).toBeVisible();
    });
    it('retains an uncertain commit key and does not enable mapping edits', async () => {
        const keys: unknown[] = [];
        commit = async (init) => { keys.push((init.headers as Record<string, string>)['Idempotency-Key']); if (keys.length === 1)
            throw new TypeError('network'); return json({ batchId: id, state: 'Committed', importedRows: 26, previewId, replayed: true }); };
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await userEvent.click(await screen.findByRole('button', { name: 'Commit atomic trial import' }));
        const retry = await screen.findByRole('button', { name: 'Retry same commit' });
        // DEV021-AC-07: the uncertain commit outcome blocks a shell context switch (reported as saving).
        await waitFor(() => expect(currentUnsavedState()).toBe('saving'));
        await userEvent.click(retry);
        expect(keys).toHaveLength(2);
        expect(keys[0]).toBe(keys[1]);
        expect(await screen.findByText(/Committed rows/)).toHaveTextContent('26');
    });
    it('clears result authorization on denied deep links without exposing headers', async () => {
        fetcher.mockImplementation(async (url: string) => url.endsWith('/auth/session') ? json({ authenticated: true, canRead: true, tenantId: vessel, actorId: id, csrfToken: 'SYNTHETIC' }) : json({ code: 'permission_denied', raw: 'PRIVATE SERVER CONTENT' }, 403));
        render(<ImportWorkspace vessel={vessel}/>);
        await userEvent.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        expect(await screen.findByText('Import access denied.')).toBeVisible();
        expect(screen.queryByText(/PRIVATE/)).not.toBeInTheDocument();
        expect(screen.queryByRole('table', { name: 'Source row outcomes' })).not.toBeInTheDocument();
    });
    it('invalidates preview immediately when the parent-controlled mapping changes', async () => {
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await screen.findByRole('table', { name: 'Source row outcomes' });
        await userEvent.selectOptions(screen.getByLabelText('Record key (UUID) (required)'), '');
        expect(screen.queryByRole('table', { name: 'Source row outcomes' })).not.toBeInTheDocument();
        // DESIGN-07: the commit step stays in view and waits for the saved, previewed mapping.
        expect(screen.getByRole('button', { name: 'Commit atomic trial import' })).toHaveAttribute('aria-disabled', 'true');
    });
    it('maps unknown codes to generic presentation and refuses schema substitution', () => {
        const p = page();
        p.rows[0] = { rowNumber: 2, outcome: 'rejected', issues: [{ code: 'PRIVATE SERVER DIAGNOSTIC', fieldOrdinal: 0 }] };
        p.validRows--;
        p.rejectedRows++;
        const result = api.results(p, template, 'actor/tenant/session/vessel/upload/schema');
        expect(result.rows[0].issues[0].code).toBe('unknown');
        expect(JSON.stringify(result)).not.toContain('PRIVATE');
        expect(() => api.results({ ...p, templateFingerprint: 'CHANGED' }, template, 'context')).toThrow();
    });
    it('aborts pending template and batch requests on unmount', async () => {
        const signals: AbortSignal[] = [];
        fetcher.mockImplementation(async (url: string, init: RequestInit) => { if (url.endsWith('/auth/session'))
            return json({ authenticated: true, canRead: true, actorId: id, tenantId: vessel, csrfToken: 'SYNTHETIC' }); signals.push(init.signal! as AbortSignal); return new Promise(() => { }); });
        const view = render(<ImportWorkspace vessel={vessel}/>);
        await waitFor(() => expect(signals.length).toBeGreaterThan(0));
        view.unmount();
        expect(signals.every(s => s.aborted)).toBe(true);
    });
    // DESIGN-07: commit imports the saved, previewed mapping. While the mapping holds unsaved edits the step waits, names the reason and sends nothing.
    it('holds the commit with the visible reason while the mapping is unsaved and commits after save and preview', async () => {
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await screen.findByRole('table', { name: 'Source row outcomes' });
        const key = screen.getByLabelText('Record key (UUID) (required)');
        await userEvent.selectOptions(key, '');
        await userEvent.selectOptions(key, '0');
        const commitStep = screen.getByRole('button', { name: 'Commit atomic trial import' });
        expect(commitStep).toHaveAttribute('aria-disabled', 'true');
        expect(commitStep).toHaveAccessibleDescription('Save the draft first');
        await userEvent.click(commitStep);
        expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('/commit'))).toBe(false);
        await userEvent.click(screen.getByRole('button', { name: 'Validate and preview' }));
        await screen.findByRole('table', { name: 'Source row outcomes' });
        expect(screen.queryByText('Save the draft first')).toBeNull();
        await userEvent.click(screen.getByRole('button', { name: 'Commit atomic trial import' }));
        expect(await screen.findByText(/Committed rows/)).toHaveTextContent('26');
        expect(fetcher.mock.calls.filter(([url]) => String(url).endsWith('/commit'))).toHaveLength(1);
    });
    it('asks before leaving the importer with an unsaved mapping', async () => {
        render(<ImportWorkspace vessel={vessel}/>);
        await english();
        await userEvent.selectOptions(screen.getByLabelText('Record key (UUID) (required)'), '');
        await userEvent.click(screen.getByRole('button', { name: 'New import / reload' }));
        expect(await screen.findByRole('dialog', { name: 'Unsaved import changes' })).toBeInTheDocument();
        expect(location.search).toBe(`?batch=${id}`);
    });
    it('UXF-09 lists the import history in the standard grid and View opens the batch', async () => {
        history.replaceState(null, '', `/app/excel-migration/${vessel}`);
        const other = '44444444-4444-4444-8444-444444444444';
        const base = fetcher.getMockImplementation()!;
        fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.includes('/imports?') ? json({ items: [{ id: other, category: 'equipment', state: 'Previewed', rowCount: 12 }], hasMore: false }) : base(url, init));
        render(<ImportWorkspace vessel={vessel}/>);
        await userEvent.selectOptions(await screen.findByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        const row = await gridRow('12');
        expect(document.querySelector('[data-grid-id="import-history"] input[type="search"]')).not.toBeNull();
        expect(await rowActions(row)).toEqual(['View']);
        await rowAction(row, 'View');
        await waitFor(() => expect(location.search).toBe(`?batch=${other}`));
    });
});
