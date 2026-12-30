import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useState } from 'react';
import { RegulatoryProfile } from './RegulatoryProfile';
import { RequiredDataField } from './RequiredDataField';
import { ProductApp } from './ProductApp';
import * as profileApi from './profile-api';
import { loadProfile, loadProfileHistory, saveProfile, validDecimal } from './profile-api';
import { profileFields } from './profile-contract';
import type { Profile, ProfileContent } from './profile-contract';
import { formatInstant } from '../lib/datetime';
const vessel = { id: '10000000-0000-0000-0000-000000000001', companyId: '10000000-0000-0000-0000-000000000002', code: 'S1', name: 'Synthetic Ship', kind: 'Ship', status: 'Active', version: 7, canEdit: true };
const content = { ...Object.fromEntries(profileFields.map(([key]) => [key, { state: 'Missing', value: null }])), constructionRecord: null } as ProfileContent;
const profile = { tenantId: '10000000-0000-0000-0000-000000000003', vessel, version: 19, revision: 1, savedAt: '2026-01-01T00:00:00Z', provenance: 'Synthetic', content } as Profile;
const history = { items: [{ revision: 1, savedAt: profile.savedAt, provenance: 'Synthetic', content }], offset: 0, limit: 25, hasMore: false };
const reply = (body: unknown, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body }) as Response;
const freshCsrf = crypto.randomUUID();
const callbacks = () => ({ id: vessel.id, language: 'en' as const, csrf: 'synthetic-csrf', onDirty: vi.fn(), onSaving: vi.fn() });
function mock(save: (init: RequestInit) => Promise<Response> = async init => reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', version: 20, revision: 2 })) {
    const fetchMock = vi.fn((url: string, init: RequestInit) => url.includes('/files?') ? Promise.resolve(reply({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ["image/png"] })) : url.endsWith('/history?offset=0&limit=25') ? Promise.resolve(reply(history)) : init?.method === 'PUT' ? save(init) : Promise.resolve(reply(profile)));
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
}
beforeEach(() => {
    window.history.replaceState(null, '', '/app');
    // Legacy presentation/validation cases keep their transport focus. The new
    // recovery suite below separately exercises actual session-wire fencing.
    vi.spyOn(profileApi, 'loadProfileSession').mockResolvedValue({ owner: profile.tenantId+'/10000000-0000-0000-0000-000000000004', tenant: profile.tenantId, csrf: freshCsrf });
});
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });
describe('VESSEL-PROFILE-DRAFT-01 component and transport coverage (mocked API, no external IdP)', () => {
  it('removes saved source context when a history read withdraws access', async () => {
    let finish: ((response: Response) => void) | undefined
    vi.stubGlobal('fetch', vi.fn(async (url: string) => url.includes('/history?') ? new Promise<Response>(resolve => { finish = resolve }) : url.includes('/files?') ?
      reply({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ['image/png'] }) : reply(profile)))
    render(<RegulatoryProfile {...callbacks()} />)
    expect(await screen.findByRole('region', { name: 'Saved source context' })).toBeVisible()
    // The history read starts only after the profile read and its session proof settle, so it can lag the
    // rendered region. Withdraw access only once that exact pending history request has been issued.
    await waitFor(() => expect(finish).toBeTypeOf('function'))
    finish!(reply({}, 403))
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Saved source context' })).not.toBeInTheDocument())
    expect(screen.queryByLabelText('GT')).not.toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('permission')
  })
  it('keeps saved source time distinct from save time and from unsaved form edits across languages', async () => {
    const observed = '2001-01-01T00:00:00Z'
    const saved = { ...profile, content: { ...content, sourceObservedAt: { state: 'Known', value: observed }, sourceReference: { state: 'Unknown', value: null } } }
    vi.stubGlobal('fetch', vi.fn(async (url: string) => url.includes('/files?') ? reply({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ['image/png'] }) : url.includes('/history?') ? reply(history) : reply(saved)))
    const props = callbacks(); const user = userEvent.setup(); const view = render(<RegulatoryProfile {...props} />)
    const summary = await screen.findByRole('region', { name: 'Saved source context' })
    expect(within(summary).getByText(formatInstant(observed))).toHaveAttribute('datetime', observed)
    expect(within(summary).getByText(formatInstant(profile.savedAt!))).toHaveAttribute('datetime', profile.savedAt!)
    expect(within(summary).getByText('Unknown')).toBeVisible()
    expect(within(summary).getByText('Not assessed')).toBeVisible()
    const input = screen.getByLabelText('Source observed at (with timezone)')
    await user.clear(input); await user.type(input, '2026-01-01T00:00:00Z')
    expect(within(summary).getByText(formatInstant(observed))).toBeVisible()
    view.rerender(<RegulatoryProfile {...props} language="tr" />)
    const translated = screen.getByRole('region', { name: 'Kayıtlı kaynak bağlamı' })
    expect(within(translated).getByText('Değerlendirilmedi')).toBeVisible()
    expect(within(translated).getByText(formatInstant(observed))).toBeVisible()
    expect(screen.getByLabelText('Kaynak gözlem zamanı (saat dilimi ile)')).toHaveValue('2026-01-01T00:00:00Z')
    expect(props.onDirty).toHaveBeenLastCalledWith(true)
  })
    it('DEV-020 shows the saved source observation and keeps an unsaved timestamp out of its provenance context', async () => {
        const observed = '2026-10-30T08:00:00Z';
        const saved = { ...profile, content: { ...content, sourceObservedAt: { state: 'Known', value: observed } } };
        vi.stubGlobal('fetch', vi.fn(async (url: string) => url.includes('/history?') ? reply(history) : url.includes('/files?') ? reply({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ['image/png'] }) : reply(saved)));
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()}/>);
        const source = await screen.findByRole('complementary', { name: 'Saved source context' });
        expect(within(source).getByText(formatInstant(observed))).toHaveAttribute('datetime', observed);
        expect(source).toHaveTextContent('Input freshness is unverified');
        await user.clear(screen.getByLabelText('Source observed at (with timezone)'));
        await user.type(screen.getByLabelText('Source observed at (with timezone)'), '2026-11-04T12:00:00Z');
        expect(source).toHaveTextContent(formatInstant(observed));
        expect(source).not.toHaveTextContent(formatInstant('2026-11-04T12:00:00Z'));
    });
    it('renders accessible draft fields, server context, unknown provenance and saved history without readiness', async () => {
        mock();
        render(<RegulatoryProfile {...callbacks()}/>);
        expect(screen.getAllByRole('status')[0]).toHaveTextContent('Loading profile');
        expect(await screen.findByText(/10000000-0000-0000-0000-000000000003/)).toHaveTextContent('S1 · Synthetic Ship');
        expect(screen.getByLabelText('GT')).toBeDisabled();
        expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Missing');
        expect(screen.getByText(/Mandatory submission policy is unresolved/)).toBeVisible();
        expect(screen.getByText(/does not authorize submission or operations/)).toBeInTheDocument(); // UAT-QA-031: About note
        expect(screen.getByRole('heading', { name: 'Version history' })).toBeVisible();
        // History has its own owner-authorized asynchronous read after the
        // profile is visible; wait for that response rather than its heading.
        expect(await screen.findByText(/Version 1 ·/)).toHaveTextContent('Synthetic');
        expect(screen.queryByText('Ready', { exact: true })).not.toBeInTheDocument();
    });
    it('saves incomplete drafts with explicit Unknown and Known zero and bounded same-origin transport', async () => {
        const fetchMock = mock(async (init) => reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', version: 20, revision: 2 }));
        const props = callbacks();
        const user = userEvent.setup();
        render(<RegulatoryProfile {...props}/>);
        await screen.findByLabelText('GT');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Unknown');
        await user.selectOptions(screen.getByLabelText('GT — Data state'), 'Known');
        await user.type(screen.getByLabelText('GT'), '0');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText('Draft saved.');
        const call = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')!;
        expect(call[0]).toBe('/api/v1/vessels/10000000-0000-0000-0000-000000000001/regulatory-profile');
        expect(call[1]).toMatchObject({ credentials: 'same-origin', method: 'PUT', headers: { 'X-CSRF-TOKEN': freshCsrf, 'Idempotency-Key': expect.any(String) } });
        expect(JSON.parse(call[1].body as string)).toMatchObject({ expectedVersion: 19, content: { flag: { state: 'Unknown', value: null }, gt: { state: 'Known', value: '0' } } });
        expect(props.onDirty).toHaveBeenLastCalledWith(false);
    });
    it('retains conflict values and blocks another save until explicit reload even after more edits', async () => {
        const fetchMock = mock(async () => reply({ code: 'version_conflict' }, 409));
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()}/>);
        await screen.findByLabelText('Flag');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Known');
        await user.type(screen.getByLabelText('Flag'), 'Local declaration');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        expect(await screen.findByRole('alert')).toHaveTextContent('Your draft is retained');
        await user.type(screen.getByLabelText('Flag'), ' retained');
        expect(screen.getByLabelText('Flag')).toHaveValue('Local declaration retained');
        expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled();
        await user.click(screen.getByRole('button', { name: 'Reload saved draft' }));
        await waitFor(() => expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Missing'));
        expect(fetchMock.mock.calls.filter(([, init]) => init?.method === 'PUT')).toHaveLength(1);
    });
    it('freezes uncertain save and retries an identical key/payload across language changes with no double submit', async () => {
        let complete!: (response: Response) => void;
        let saves = 0;
        const fetchMock = mock(async () => { if (++saves === 1)
            throw new TypeError('lost response'); return new Promise<Response>(r => { complete = r; }); });
        const props = callbacks();
        const user = userEvent.setup();
        const view = render(<RegulatoryProfile {...props}/>);
        await screen.findByLabelText('GT');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        expect(await screen.findByRole('alert')).toHaveTextContent('Fields are frozen');
        expect(screen.getByLabelText('Flag — Data state')).toBeDisabled();
        expect(props.onSaving).toHaveBeenLastCalledWith(true);
        view.rerender(<RegulatoryProfile {...props} language="tr"/>);
        await user.dblClick(screen.getByRole('button', { name: 'Aynı komutu tekrar dene' }));
        const calls = fetchMock.mock.calls.filter(([, init]) => init?.method === 'PUT');
        expect(calls).toHaveLength(2);
        expect(calls[1][1].body).toBe(calls[0][1].body);
        expect(calls[1][1].headers).toEqual(calls[0][1].headers);
        complete(reply({ ...profile, provenance: 'Missing', version: 20, revision: 2 }));
        await screen.findByText('Taslak kaydedildi.');
        // onSaving is reported from a passive effect (use-profile-recovery.ts:44) that React
        // flushes after the commit that renders the notice; await it instead of racing it.
        await waitFor(() => expect(props.onSaving).toHaveBeenLastCalledWith(false));
    });
    it('associates safe server validation with fields and never displays arbitrary server text', async () => {
        mock(async () => reply({ code: 'validation_failed', errors: { imo: ['secret or unsafe error text'] } }, 400));
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()}/>);
        await screen.findByLabelText('IMO');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await waitFor(() => expect(screen.getByLabelText('IMO')).toHaveAttribute('aria-invalid', 'true'));
        expect(screen.getByLabelText('IMO')).toHaveAccessibleDescription('Check the value and data state.');
        expect(screen.queryByText('secret or unsafe error text')).not.toBeInTheDocument();
    });
    it.each([[401, 'Sign in to continue.'], [403, 'You do not have permission'], [404, 'Profile not found'], [503, 'Unable to load']])('shows load failure %s and allows retry', async (status, text) => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue(reply({}, status)));
        render(<RegulatoryProfile {...callbacks()}/>);
        expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent(text);
        expect(screen.getAllByRole('button', { name: 'Retry loading' }).length).toBeGreaterThan(0);
    });
    it('shows absent draft and empty history and honors server read-only context', async () => {
        vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(reply(url.includes('/history?') ? { ...history, items: [] } : { ...profile, version: 0, revision: 0, savedAt: null, provenance: 'Missing', vessel: { ...vessel, canEdit: false } }))));
        render(<RegulatoryProfile {...callbacks()}/>);
        expect(await screen.findByText('No saved profile draft yet.')).toBeVisible();
        expect(await screen.findByText('No saved versions.')).toBeVisible();
        expect(screen.getByText('Read-only profile')).toBeVisible();
        expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument();
        expect(screen.getByLabelText('Flag — Data state')).toBeDisabled();
    });
    it('keeps Known false separate from Missing and Unknown in reusable boolean fields with TR/EN labels', async () => {
        function Field() {
            const [value, setValue] = useState<{
                state?: string;
                value?: boolean | null;
            }>({ state: 'Missing', value: null });
            return <RequiredDataField kind="boolean" language="en" label="Declared choice" value={value} onChange={setValue}/>;
        }
        const user = userEvent.setup();
        render(<Field />);
        await user.selectOptions(screen.getByLabelText('Declared choice — Data state'), 'Known');
        expect(screen.getByLabelText('Declared choice')).toHaveValue('');
        await user.selectOptions(screen.getByLabelText('Declared choice'), 'false');
        expect(screen.getByLabelText('Declared choice')).toHaveValue('false');
        await user.selectOptions(screen.getByLabelText('Declared choice — Data state'), 'Unknown');
        expect(screen.getByLabelText('Declared choice')).toBeDisabled();
        expect(screen.getByLabelText('Declared choice')).toHaveValue('');
    });
    it('rejects a wrong-vessel or malformed successful response instead of rendering foreign data', async () => {
        const fetchMock = vi.fn().mockResolvedValue(reply({ ...profile, vessel: { ...vessel, id: 'wrong-vessel' } }));
        vi.stubGlobal('fetch', fetchMock);
        await expect(loadProfile(vessel.id, new AbortController().signal)).rejects.toMatchObject({ status: 502 });
        fetchMock.mockResolvedValue(reply({ ...profile, content: { ...content, gt: { state: 'Unknown', value: 0 } } }));
        await expect(saveProfile(vessel.id, { expectedVersion: 19, content }, 'csrf', 'synthetic-command-key', new AbortController().signal)).rejects.toMatchObject({ status: 502 });
    });
    it('opens from fleet details and guards vessel/tab navigation while a profile draft is dirty', async () => {
        vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(reply(url.includes('/auth/session') ?
            { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, csrfToken: freshCsrf, setupRequired: false, actorId: '10000000-0000-0000-0000-000000000004', tenantId: '10000000-0000-0000-0000-000000000003' } :
            url === '/api/v1/workspace' ? { destinations: [{ key: 'fleet', href: '/app/fleet' }], canSearch: false, canWriteRegulatory: false } :
                url.includes('/history?') ? history : url.includes('/regulatory-profile') ? profile :
                    url.includes('/vessels?') ? { items: [vessel], offset: 0, limit: 25, hasMore: false } : vessel))));
        const user = userEvent.setup();
        render(<ProductApp />);
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        const fleet = await screen.findByRole('region', { name: 'Fleet' });
        expect(fleet).toBeVisible();
        // UX-OPS-GRID: a vessel of the standard grid opens by a double click on its row.
        const vesselRow = (await within(fleet).findByText('Synthetic Ship')).closest('tr')!;
        expect(vesselRow).toBeVisible();
        await user.dblClick(vesselRow);
        const details = await screen.findByRole('region', { name: 'Details' });
        expect(details).toBeVisible();
        // DESIGN-02 (Detail.dc.html): record actions sit in the title row of the vessel record page, not inside the details strip.
        await waitFor(() => expect(details).toHaveTextContent('Synthetic Ship'));
        const profileButton = await screen.findByRole('button', { name: 'Regulatory profile' });
        expect(profileButton).toBeVisible();
        expect(profileButton).toBeEnabled();
        await user.click(profileButton);
        const form = await screen.findByRole('region', { name: 'Regulatory profile draft' });
        expect(form).toBeVisible();
        await user.selectOptions(await within(form).findByLabelText('Flag — Data state'), 'Unknown');
        const backButton = screen.getByRole('button', { name: 'Back to vessel' });
        expect(backButton).toBeVisible();
        expect(backButton).toBeEnabled();
        await user.click(backButton);
        expect(screen.getByRole('dialog')).toBeVisible();
        expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Unknown');
        const event = new Event('beforeunload', { cancelable: true });
        window.dispatchEvent(event);
        expect(event.defaultPrevented).toBe(true);
    });
    it('preserves exact measurements on transport, unrelated save and uncertain replay', async () => {
        const precise = { ...content, gt: { state: 'Known', value: '9007199254740993' }, nt: { state: 'Known', value: '0.1234567890123456789012345678' } };
        let lost = true;
        const fetchMock = vi.fn(async (url: string, init: RequestInit) => {
            if (url.includes('/history?'))
                return reply({ ...history, items: [{ ...history.items[0], content: precise }] });
            if (init?.method === 'PUT') {
                if (lost) {
                    lost = false;
                    throw new TypeError('lost response');
                }
                return reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', revision: 2, version: 20 });
            }
            // Use real JSON decoding, so this would detect a numeric wire regression.
            return new Response(JSON.stringify({ ...profile, content: precise }));
        });
        vi.stubGlobal('fetch', fetchMock);
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()}/>);
        expect(await screen.findByLabelText('GT')).toHaveValue('9007199254740993');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Unknown');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Fields are frozen/);
        await user.click(screen.getByRole('button', { name: 'Retry same command' }));
        await screen.findByText('Draft saved.');
        const saves = fetchMock.mock.calls.filter(([, init]) => init?.method === 'PUT');
        expect(saves[1][1].body).toBe(saves[0][1].body);
        expect(JSON.parse(saves[0][1].body as string).content).toMatchObject({ ...precise, flag: { state: 'Unknown', value: null } });
        const gt = screen.getByLabelText('GT'), nt = screen.getByLabelText('NT');
        expect(gt).toHaveValue('9007199254740993');
        expect(nt).toHaveValue('0.1234567890123456789012345678');
        expect(gt).toBeDisabled();
        await user.click(screen.getByRole('button', { name: 'Discard local changes' }));
        await waitFor(() => expect(screen.getByLabelText('GT')).toBeEnabled());
        const resumedGt = screen.getByLabelText('GT'), resumedNt = screen.getByLabelText('NT');
        expect(resumedNt).toBeEnabled();
        await user.clear(resumedGt);
        await user.type(resumedGt, '7');
        expect(resumedGt).toHaveValue('7');
        expect(resumedNt).toHaveValue('0.1234567890123456789012345678');
    });
    it('preserves exact decimal typing through save and retains the original history snapshot', async () => {
        const precise = { ...content, gt: { state: 'Known', value: '9007199254740993' }, nt: { state: 'Known', value: '0.1234567890123456789012345678' } };
        const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
            if (url.includes('/history?'))
                return reply({ ...history, items: [{ ...history.items[0], content: precise }] });
            if (init?.method === 'PUT')
                return reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', revision: 2, version: 20 });
            return new Response(JSON.stringify({ ...profile, content: precise }));
        });
        vi.stubGlobal('fetch', fetchMock);
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()}/>);
        const form = await screen.findByRole('region', { name: 'Regulatory profile draft' });
        expect(await within(form).findByLabelText('GT')).toHaveValue('9007199254740993');
        expect(within(form).getByLabelText('NT')).toHaveValue('0.1234567890123456789012345678');
        await user.clear(within(form).getByLabelText('GT'));
        await user.type(within(form).getByLabelText('GT'), '7.9228162514264337593543950335');
        expect(within(form).getByLabelText('GT')).toHaveValue('7.9228162514264337593543950335');
        await user.click(within(form).getByRole('button', { name: 'Save draft' }));
        await within(form).findByText('Draft saved.');
        const last = fetchMock.mock.calls.filter(([, init]) => init?.method === 'PUT').at(-1)!;
        const savedRequest = last[1];
        expect(savedRequest).toBeDefined();
        expect(JSON.parse(savedRequest!.body as string).content.gt.value).toBe('7.9228162514264337593543950335');
        expect(JSON.parse(savedRequest!.body as string).content.nt.value).toBe('0.1234567890123456789012345678');
        expect(within(form).getByLabelText('NT')).toHaveValue('0.1234567890123456789012345678');
        await user.click(within(form).getByText(/Version 1 ·/));
        expect(within(form).getByText('9007199254740993')).toBeVisible();
        expect(within(form).getByText('0.1234567890123456789012345678')).toBeVisible();
    });
    const invalidFields = [
        ['gt', { state: 'Known', value: '1\n' }], ['gt', { state: 'Known', value: '-1' }], ['gt', { state: 'Known', value: 9007199254740992 }],
        ['gt', { state: 'Known', value: '79228162514264337593543950336' }],
        ['nt', { state: 'Known', value: '0.12345678901234567890123456789' }],
        ['gt', { state: 'Known', value: '1e2' }], ['gt', { state: 'Known', value: '' }],
        ['flag', { state: 'Unknown', value: 'TR' }], ['flag', { state: 'Missing' }],
        ['flag', { state: 'Verified', value: null }], ['flag', { state: 'Known', value: null }],
        ['flag', { state: 'Known', value: 'x'.repeat(501) }], ['flag', { state: 'Known', value: 'bad\u0001' }],
        ['imo', { state: 'Known', value: '１２３４５６７' }], ['imo', { state: 'Known', value: '123456' }],
        ['buildDate', { state: 'Known', value: '2025-02-29' }], ['buildDate', { state: 'Known', value: '2024-04-31' }],
        ['sourceObservedAt', { state: 'Known', value: '2024-02-30T00:00:00Z' }],
        ['sourceObservedAt', { state: 'Known', value: '2024-01-01T00:00:00' }],
        ['sourceObservedAt', { state: 'Known', value: '2024-01-01T24:00:00Z' }],
        ['sourceObservedAt', { state: 'Known', value: '2024-01-01T00:00:00+14:01' }],
    ] as const;
    it.each(invalidFields)('rejects invalid current AND history field %s %j', async (key, bad) => {
        const badContent = { ...content, [key]: bad };
        vi.stubGlobal('fetch', vi.fn(async (url: string) => reply(url.includes('/history?') ?
            { ...history, items: [{ ...history.items[0], content: badContent }] } : { ...profile, content: badContent })));
        await expect(loadProfile(vessel.id, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_contract' });
        await expect(loadProfileHistory(vessel.id, 0, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_contract' });
    });
    it.each([
        { tenantId: 'invalid' }, { tenantId: profile.tenantId + '\n' }, { vessel: { ...vessel, kind: { toString: null } } }, { savedAt: profile.savedAt + '\n' }, { vessel: { ...vessel, companyId: null } }, { vessel: { ...vessel, name: 12 } },
        { version: 4294967296 }, { revision: 1.5 }, { revision: Number.MAX_SAFE_INTEGER + 1 },
        { savedAt: null }, { savedAt: '2025-02-30T00:00:00Z' }, { provenance: 'Verified' },
        { content: {} }, { content: null }, { content: { ...content, gt: null } },
        { revision: 0, version: 19, savedAt: null },
    ])('rejects malformed current metadata/content %j without displaying it', async (bad) => {
        vi.stubGlobal('fetch', vi.fn(async () => reply({ ...profile, ...bad })));
        render(<RegulatoryProfile {...callbacks()}/>);
        expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Unable to load');
        expect(screen.queryByLabelText('GT')).not.toBeInTheDocument();
    });
    it.each([
        null, {}, { ...history, items: null }, { ...history, items: [null] },
        { ...history, offset: -1 }, { ...history, offset: 25 }, { ...history, limit: 101 },
        { ...history, hasMore: 'false' }, { ...history, hasMore: true },
        { ...history, items: Array(26).fill(history.items[0]) },
        { ...history, items: [history.items[0], history.items[0]] },
        { ...history, items: [history.items[0], { ...history.items[0], revision: 2 }] },
        ...[{ revision: 0 }, { revision: 1.1 }, { savedAt: '2025-02-29T00:00:00Z' },
            { provenance: 'Effective' }, { content: {} }].map(bad => ({ ...history, items: [{ ...history.items[0], ...bad }] })),
    ])('returns controlled contract error for malformed history %j', async (bad) => {
        vi.stubGlobal('fetch', vi.fn(async () => reply(bad)));
        await expect(loadProfileHistory(vessel.id, 0, new AbortController().signal)).rejects.toMatchObject({ status: 502, code: 'invalid_contract' });
    });
    it('retains edits during background history contract failure and retries history independently', async () => {
        let finish!: (response: Response) => void;
        let historyCalls = 0;
        vi.stubGlobal('fetch', vi.fn(async (url: string) => url.includes('/files?') ? reply({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ['image/png'] }) : url.includes('/history?') ?
            (++historyCalls === 1 ? new Promise<Response>(resolve => { finish = resolve; }) : reply(history)) : reply(profile)));
        const user = userEvent.setup();
        const props = callbacks();
        render(<RegulatoryProfile {...props}/>);
        await screen.findByLabelText('Flag');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Known');
        await user.type(screen.getByLabelText('Flag'), 'Local retained');
        finish(reply({ ...history, items: [null] }));
        expect(await screen.findByRole('alert')).toHaveTextContent('Unable to load');
        expect(screen.getByLabelText('Flag')).toHaveValue('Local retained');
        await user.click(screen.getByRole('button', { name: 'Retry loading' }));
        await screen.findByText(/Version 1 ·/);
        expect(screen.getByLabelText('Flag')).toHaveValue('Local retained');
        expect(props.onDirty).toHaveBeenLastCalledWith(true);
    });
    it.each(['0', '9007199254740993', '0.1234567890123456789012345678', '79228162514264337593543950335'])('accepts exact bounded decimal %s', value => {
        expect(validDecimal(value)).toBe(true);
    });
});
describe('S5-ONBOARDING-01 guided real profile commands (authored; execution deferred)', () => {
    it('retains edits across steps and saves an incomplete draft using the existing owning command', async () => {
        const fetch = mock(async (init) => reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', version: 20, revision: 2 }));
        const user = userEvent.setup(), p = callbacks();
        render(<RegulatoryProfile {...p} journey="onboarding"/>);
        await screen.findByLabelText('Flag — Data state');
        expect(screen.queryByLabelText('GT')).not.toBeInTheDocument();
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Unknown');
        await user.click(screen.getByRole('button', { name: 'Next step' }));
        expect(screen.getByRole('button', { name: /Technical particulars/ })).toHaveAttribute('aria-current', 'step');
        await user.selectOptions(screen.getByLabelText('GT — Data state'), 'Known');
        await user.type(screen.getByLabelText('GT'), '9007199254740993');
        await user.click(screen.getByRole('button', { name: 'Previous step' }));
        expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Unknown');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText('Draft saved.');
        const call = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!;
        expect(JSON.parse(call[1].body as string)).toMatchObject({ expectedVersion: 19, content: { flag: { state: 'Unknown', value: null }, gt: { state: 'Known', value: '9007199254740993' }, cargoContext: { state: 'Missing', value: null } } });
        expect(call[0]).toBe(`/api/v1/vessels/${vessel.id}/regulatory-profile`);
        expect(call[1]).toMatchObject({ credentials: 'same-origin', headers: { 'X-CSRF-TOKEN': freshCsrf, 'Idempotency-Key': expect.any(String) } });
        expect(p.onDirty).toHaveBeenLastCalledWith(false);
    });
    it('freezes step navigation after an uncertain save and retries the exact owning bytes/key', async () => {
        let lost = true;
        const fetch = mock(async init => { if (lost) {
            lost = false;
            throw new TypeError('lost reply');
        } return reply({ ...profile, content: JSON.parse(init.body as string).content, provenance: 'Missing', version: 20, revision: 2 }); });
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()} journey="onboarding"/>);
        await screen.findByLabelText('Flag');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Unknown');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await screen.findByText(/Fields are frozen/);
        expect(screen.getByRole('button', { name: 'Next step' })).toBeDisabled();
        for (const b of within(screen.getByRole('navigation', { name: 'Onboarding steps' })).getAllByRole('button'))
            expect(b).toBeDisabled();
        await user.click(screen.getByRole('button', { name: 'Retry same command' }));
        await screen.findByText('Draft saved.');
        const calls = fetch.mock.calls.filter(([, init]) => init?.method === 'PUT');
        expect(calls).toHaveLength(2);
        expect(calls[0][1].body).toBe(calls[1][1].body);
        expect(calls[0][1].headers).toEqual(calls[1][1].headers);
    });
    it('keeps read-only onboarding fields disabled and does not offer a save command', async () => {
        vi.stubGlobal('fetch', vi.fn(async (url: string) => reply(url.includes('/history?') ? history : { ...profile, vessel: { ...vessel, canEdit: false } })));
        render(<RegulatoryProfile {...callbacks()} journey="onboarding"/>);
        await screen.findByLabelText('Flag');
        expect(screen.getByLabelText('Flag — Data state')).toBeDisabled();
        expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Next step' })).toBeEnabled();
    });
    it('makes a server error on another step discoverable without discarding local input', async () => {
        mock(async () => reply({ code: 'validation_failed', errors: { gt: ['unsafe server detail'] } }, 400));
        const user = userEvent.setup();
        render(<RegulatoryProfile {...callbacks()} journey="onboarding"/>);
        await screen.findByLabelText('Flag');
        await user.selectOptions(screen.getByLabelText('Flag — Data state'), 'Unknown');
        await user.click(screen.getByRole('button', { name: 'Save draft' }));
        await user.click(await screen.findByRole('button', { name: 'Review fields in: Technical particulars' }));
        expect(screen.getByLabelText('GT')).toHaveAttribute('aria-invalid', 'true');
        expect(screen.queryByText('unsafe server detail')).not.toBeInTheDocument();
        await user.click(screen.getByRole('button', { name: 'Previous step' }));
        expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Unknown');
    });
    it('routes to the guided form and keeps the existing back action behind the dirty guard', async () => {
        vi.stubGlobal('fetch', vi.fn(async (url: string) => reply(url.includes('/auth/session') ?
            { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, csrfToken: freshCsrf, setupRequired: false, actorId: '10000000-0000-0000-0000-000000000004', tenantId: profile.tenantId } :
            url === '/api/v1/workspace' ? { destinations: [{ key: 'fleet', href: '/app/fleet' }], canSearch: false, canWriteRegulatory: false } :
                url.includes('/history?') ? history : url.includes('/regulatory-profile') ? profile :
                    url.includes('/vessels?') ? { items: [vessel], offset: 0, limit: 25, hasMore: false } : vessel)));
        const user = userEvent.setup();
        render(<ProductApp />);
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        const fleet = await screen.findByRole('region', { name: 'Fleet' });
        await user.dblClick((await within(fleet).findByText(vessel.name)).closest('tr')!);
        await user.click(await screen.findByRole('button', { name: 'Pilot vessel onboarding' }));
        const form = await screen.findByRole('region', { name: 'Pilot vessel onboarding' });
        expect(window.location.pathname).toBe(`/app/fleet/${vessel.id}/onboarding`);
        expect(screen.queryByRole('region', { name: 'Current page overview' })).not.toBeInTheDocument();
        await user.selectOptions(await within(form).findByLabelText('Flag — Data state'), 'Unknown');
        await user.click(screen.getByRole('button', { name: 'Back to vessel' }));
        expect(screen.getByRole('dialog')).toBeVisible();
        expect(screen.getByLabelText('Flag — Data state')).toHaveValue('Unknown');
        const unload = new Event('beforeunload', { cancelable: true });
        window.dispatchEvent(unload);
        expect(unload.defaultPrevented).toBe(true);
    });
});
