import { navigationTestIdentity, navigationTestRole, navigationTestWorkspace, openNavigationTestWorkView, openNavigationTestOverview } from './workspace-navigation.test-fixture';
import { loadLenses } from './workspace-lens-api';
vi.mock('./workspace-lens-api', async (original) => ({ ...await original<typeof import('./workspace-lens-api')>(),
    loadLenses: vi.fn(async (tenant: string, actor: string, vessel: string | null) => (await import('./workspace-navigation.test-fixture')).navigationTestLenses(tenant, actor, vessel)) }));
vi.mock('./workspace-context-api', async (original) => ({ ...await original<typeof import('./workspace-context-api')>(),
    loadWorkspaceContext: (await import('./workspace-navigation.test-fixture')).navigationTestContext }));
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ProductApp } from './ProductApp';
import { readLocation } from './workspace-location';
import { profileFields } from './profile-contract';
const vessel = { id: '10000000-0000-0000-0000-000000000001', companyId: '10000000-0000-0000-0000-000000000002', code: 'S1', name: 'Synthetic Ship', kind: 'Ship', status: 'Active', version: 7, canEdit: true };
const company = { id: vessel.companyId, code: 'C1', name: 'Synthetic Company', version: 7, canEdit: true };
const session = { ...navigationTestIdentity, authenticated: true, setupRequired: false, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, csrfToken: crypto.randomUUID() };
const content = { ...Object.fromEntries(profileFields.map(([key]) => [key, { state: 'Missing', value: null }])), constructionRecord: null };
const profile = { tenantId: session.tenantId, vessel, version: 19, revision: 1, savedAt: '2026-01-01T00:00:00Z', provenance: 'Synthetic', content };
const reply = (body: unknown, status = 200) => ({ ok: status === 200, status, json: async () => body }) as Response;
function mock(overrides: Partial<typeof session> = {}, detailStatus = 200) {
    vi.mocked(loadLenses).mockImplementation(async (tenant, actor, vessel) => (await import('./workspace-navigation.test-fixture')).navigationTestLenses(tenant, actor, vessel, overrides.canSearch ?? false, overrides.canReadCompanies ?? true));
    const fetch = vi.fn(async (url: string) => {
        if (url.endsWith('auth/session'))
            return reply({ ...session, ...overrides });
        if (url === '/api/v1/workspace')
            return reply(navigationTestWorkspace(overrides.canSearch ?? false, overrides.canReadCompanies ?? true));
        if (url.includes('workspace/search'))
            return reply({ items: [{ key: vessel.id, href: `/app/fleet/${vessel.id}`, label: vessel.name, kind: 'Ship' }], offset: 0, limit: 25, hasMore: false });
        if (url.includes('/history?'))
            return reply({ items: [], offset: 0, limit: 25, hasMore: false });
        if (url.endsWith('regulatory-profile'))
            return reply(profile);
        if (url.endsWith(vessel.id))
            return reply(vessel, detailStatus);
        if (url.endsWith(company.id))
            return reply(company);
        return reply({ items: url.includes('vessels?') ? [vessel] : [company], offset: 0, limit: 25, hasMore: false });
    });
    vi.stubGlobal('fetch', fetch);
    return fetch;
}
beforeEach(() => window.history.replaceState(null, '', '/app'));
afterEach(() => vi.restoreAllMocks());
describe('NAV-WORKSPACE-01 mocked component journeys, separate from real API/browser evidence', () => {
    it('uses a neutral workspace heading until the server provisions a destination', () => {
        vi.stubGlobal('fetch', vi.fn(() => new Promise(() => { })));
        render(<ProductApp />);
        expect(screen.getByRole('heading', { name: 'Çalışma alanı' })).toBeVisible();
        expect(document.title).toBe('POSEIDON · Çalışma alanı');
        expect(screen.queryByRole('button', { name: 'Şirketler' })).not.toBeInTheDocument();
    });
    it.each(['/app/fleet/%2Fsecret', '/app/fleet/%', '/app/unknown', '/app/companies/one/profile', '/app//fleet'])('fails closed for malformed or unsupported route %s', async (path) => {
        expect(readLocation(path).invalid).toBe(true);
        history.replaceState(null, '', path);
        const fetch = mock();
        render(<ProductApp />);
        // PO-UAT U-09: an address without a screen is "not found", not a missing permission.
        expect(await screen.findByRole('alert')).toHaveTextContent('Sayfa bulunamadı');
        expect(screen.queryByText(/erişim yetkiniz yok/)).not.toBeInTheDocument();
        expect(fetch).toHaveBeenCalledTimes(1);
    });
    it('refreshes an allowed profile deep link with distinct vessel context and exact fields', async () => {
        history.replaceState(null, '', `/app/fleet/${vessel.id}/profile`);
        mock();
        render(<ProductApp />);
        expect(await screen.findByLabelText('GT — Bilgi durumu')).toHaveValue('Missing');
        expect(screen.getByText(/Etkin araç/)).toHaveTextContent('Gemi · Synthetic Ship');
        expect(screen.queryByRole('region', { name: 'Geçerli sayfa özeti' })).not.toBeInTheDocument();
        expect(screen.queryByRole('table')).not.toBeInTheDocument();
        // DESIGN-01: the signed-in person's menu (with sign out) stays in the top bar while editing.
        expect(document.querySelector('.user-menu__trigger')).toBeVisible();
        expect(screen.getByRole('button', { name: 'Araca dön' })).toBeVisible();
        expect(window.location.pathname).toBe(`/app/fleet/${vessel.id}/profile`);
    });
    it.each([401, 403, 404])('denies stale or wrong-scope vessel detail (%s) without opening a profile', async (status) => {
        history.replaceState(null, '', `/app/fleet/${vessel.id}/profile`);
        const fetch = mock({}, status);
        render(<ProductApp />);
        const details = await screen.findByRole('region', { name: 'Ayrıntılar' });
        const alert = await within(details).findByRole('alert');
        expect(alert).toBeVisible();
        expect(screen.queryByLabelText('GT')).not.toBeInTheDocument();
        expect(fetch.mock.calls.some(([url]) => url.endsWith('regulatory-profile'))).toBe(false);
    });
    it('returns an expired deep link to the same validated local profile path after sign-in', async () => {
        const path = `/app/fleet/${vessel.id}/profile`;
        history.replaceState(null, '', path);
        mock({ authenticated: false, canRead: false });
        render(<ProductApp />);
        expect(await screen.findByRole('link', { name: 'Oturum aç' })).toHaveAttribute('href', path === '/app' ? '/app/sign-in' : `/app/sign-in?returnUrl=${encodeURIComponent(path)}`);
    });
    it('does not discover company or search destinations for restricted readers', async () => {
        // DESIGN-02: /app opens Bugün; a restricted reader reaches the fleet list by its address.
        history.replaceState(null, '', '/app/fleet');
        const fetch = mock({ canReadCompanies: false, canCreate: false });
        const user = userEvent.setup();
        render(<ProductApp />);
        expect(await screen.findByRole('button', { name: vessel.name })).toBeVisible();
        expect(screen.queryByRole('button', { name: 'Şirketler' })).not.toBeInTheDocument();
        await user.keyboard('{Control>}k{/Control}');
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(fetch.mock.calls.some(([url]) => url.includes('companies') || url.includes('workspace/search'))).toBe(false);
    });
    it('guards Back repeatedly; cancel preserves draft and URL, discard and Forward reload saved state', async () => {
        mock();
        const user = userEvent.setup();
        render(<ProductApp />);
        await openNavigationTestWorkView(user);
        await user.selectOptions(await screen.findByLabelText('Menü merceği'), navigationTestRole);
        await openNavigationTestOverview(user);
        await user.click(await within(screen.getByRole('navigation', { name: 'POSEIDON' })).findByRole('button', { name: 'Filo genel bakış' }));
        await user.click(await screen.findByRole('button', { name: vessel.name }));
        await user.click(await screen.findByRole('button', { name: 'Mevzuat profili' }));
        await user.selectOptions(await screen.findByLabelText('GT — Bilgi durumu'), 'Known');
        await user.type(screen.getByLabelText('GT'), '123.4567890123456789');
        const url = window.location.pathname;
        act(() => history.back());
        const dialog = await screen.findByRole('dialog');
        await waitFor(() => expect(window.location.pathname).toBe(url));
        await user.click(within(dialog).getByRole('button', { name: 'Düzenlemeye devam et' }));
        expect(screen.getByLabelText('GT')).toHaveValue('123.4567890123456789');
        act(() => history.back());
        await user.click(await screen.findByRole('button', { name: 'Taslağı bırak' }));
        await waitFor(() => expect(window.location.pathname).toBe(`/app/fleet/${vessel.id}`));
        expect(screen.queryByLabelText('GT')).not.toBeInTheDocument();
        act(() => history.forward());
        expect(await screen.findByLabelText('GT — Bilgi durumu')).toHaveValue('Missing');
    });
    it('focuses editing on the form and restores the original browse context only after an explicit discard', async () => {
        const path = `/app/fleet/${vessel.id}`;
        history.replaceState(null, '', path);
        mock();
        const user = userEvent.setup();
        render(<ProductApp />);
        // DESIGN-02 (Detail.dc.html): an open vessel is its own record page: title, key facts once, related workspaces; no list beside it.
        await waitFor(() => expect(screen.getByRole('region', { name: 'Ayrıntılar' })).toHaveTextContent(vessel.name));
        expect(screen.getByRole('heading', { level: 1, name: vessel.name })).toBeVisible();
        expect(screen.getByRole('navigation', { name: 'Araç çalışma alanları' })).toBeVisible();
        expect(screen.queryByRole('table')).not.toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Yeni kayıt' })).not.toBeInTheDocument();
        await user.click(await screen.findByRole('button', { name: 'Düzenle' }));
        expect(screen.getByLabelText('Ad *')).toHaveValue(vessel.name);
        expect(screen.queryByRole('table')).not.toBeInTheDocument();
        expect(screen.queryByRole('region', { name: 'Ayrıntılar' })).not.toBeInTheDocument();
        expect(screen.queryByRole('navigation', { name: 'Araç çalışma alanları' })).not.toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Araç değiştir' })).toBeVisible();
        // DESIGN-01: the signed-in person's menu (with sign out) stays in the top bar while editing.
        expect(document.querySelector('.user-menu__trigger')).toBeVisible();
        await user.type(screen.getByLabelText('Ad *'), ' retained');
        await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
        await user.click(await screen.findByRole('button', { name: 'Düzenlemeye devam et' }));
        expect(screen.getByLabelText('Ad *')).toHaveValue(vessel.name + ' retained');
        expect(screen.queryByRole('region', { name: 'Ayrıntılar' })).not.toBeInTheDocument();
        expect(window.location.pathname).toBe(path);
        await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
        await user.click(await screen.findByRole('button', { name: 'Taslağı bırak' }));
        await waitFor(() => expect(screen.getByRole('region', { name: 'Ayrıntılar' })).toHaveTextContent(vessel.name));
        expect(screen.getByRole('navigation', { name: 'Araç çalışma alanları' })).toBeVisible();
        expect(screen.queryByLabelText('Ad *')).not.toBeInTheDocument();
        expect(window.location.pathname).toBe(path);
    });
    it('search and language and mobile drawer preserve a dirty profile; vessel switch uses the guard', async () => {
        history.replaceState(null, '', `/app/fleet/${vessel.id}/profile`);
        mock({ canSearch: true, canReadCompanies: false, canCreate: false });
        const user = userEvent.setup();
        render(<ProductApp />);
        await user.selectOptions(await screen.findByLabelText('GT — Bilgi durumu'), 'Known');
        await user.type(screen.getByLabelText('GT'), '42.1');
        await user.selectOptions(screen.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }), "en");
        await user.click(screen.getByRole('button', { name: 'Menu' }));
        const drawer = screen.getByRole('dialog', { name: 'POSEIDON' });
        await user.click(within(drawer).getByRole('button', { name: 'Close' }));
        await user.keyboard('{Control>}k{/Control}');
        const search = screen.getByRole('dialog', { name: 'Search workspace' });
        await within(search).findByRole('link', { name: /Synthetic Ship/ });
        await user.click(within(search).getByRole('button', { name: 'Close' }));
        expect(screen.getByLabelText('GT')).toHaveValue('42.1');
        await user.click(screen.getByRole('button', { name: 'Switch vessel' }));
        await user.click(await screen.findByRole('button', { name: 'Keep editing' }));
        expect(screen.getByLabelText('GT')).toHaveValue('42.1');
        expect(window.location.pathname).toContain('/profile');
        await user.click(screen.getByRole('link', { name: /^POSEIDON\b/ }));
        await user.click(await screen.findByRole('button', { name: 'Keep editing' }));
        expect(screen.getByLabelText('GT')).toHaveValue('42.1');
    });
    it('restores drawer focus and traps keyboard movement without navigation', async () => {
        history.replaceState(null, '', '/app/companies');
        mock();
        const user = userEvent.setup();
        render(<ProductApp />);
        await screen.findByLabelText('Menü merceği');
        const menu = screen.getByRole('button', { name: 'Menü' });
        await user.click(menu);
        const drawer = screen.getByRole('dialog', { name: 'POSEIDON' });
        const url = window.location.pathname;
        expect(within(drawer).getByRole('link', { name: /^POSEIDON\b/ })).toHaveFocus();
        // DESIGN-02: the sidebar is the only navigation, so the role view selector sits in the drawer, collapsed by default.
        expect(within(drawer).getByText('Çalışma görünümü', { selector: 'summary' }).closest('details')).not.toHaveAttribute('open');
        within(drawer).getByRole('link', { name: /^POSEIDON\b/ }).focus();
        await user.tab({ shift: true });
        // HELP-CENTER-01: the static Help center link follows the granted destinations
        // and the visible role controls, so it is the drawer's final tabbable stop.
        // DESIGN-01: Hesabım moved to the top bar's user menu; the sidebar's collapse toggle (hidden by CSS on narrow
        // screens) closes the sidebar foot.
        expect(within(drawer).getByRole('button', { name: 'Menüyü daralt' })).toHaveFocus();
        await user.tab({ shift: true });
        expect(within(drawer).getByRole('link', { name: 'Yardım merkezi' })).toHaveFocus();
        await user.tab();
        await user.tab();
        expect(within(drawer).getByRole('link', { name: /^POSEIDON\b/ })).toHaveFocus();
        await user.keyboard('{Escape}');
        expect(menu).toHaveFocus();
        expect(menu).toHaveAttribute('aria-expanded', 'false');
        expect(window.location.pathname).toBe(url);
    });
    it('keeps directory unknown saves frozen, blocks history and links, and retries the same command', async () => {
        history.replaceState(null, '', '/app/companies');
        const fetch = mock();
        let request: RequestInit | undefined;
        vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
            if (init?.method === 'PUT') {
                if (!request) {
                    request = init;
                    return reply({}, 503);
                }
                expect(init.body).toBe(request.body);
                expect(init.headers).toEqual(request.headers);
                return reply(company);
            }
            return fetch(url);
        }));
        const user = userEvent.setup();
        render(<ProductApp />);
        await user.click(await screen.findByRole('button', { name: company.name }));
        await user.click(await screen.findByRole('button', { name: 'Düzenle' }));
        await user.type(screen.getByLabelText('Ad *'), ' draft');
        await user.click(screen.getByRole('button', { name: 'Kaydet' }));
        await screen.findByText(/sonucu doğrulanamadı/);
        const url = window.location.pathname;
        await openNavigationTestWorkView(user);
        await user.selectOptions(await screen.findByLabelText('Menü merceği'), navigationTestRole);
        await openNavigationTestOverview(user);
        await user.click(within(screen.getByRole('navigation', { name: 'POSEIDON' })).getByRole('button', { name: 'Filo genel bakış' }));
        act(() => history.back());
        await new Promise(resolve => setTimeout(resolve, 60));
        await waitFor(() => expect(window.location.pathname).toBe(url));
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(screen.getByLabelText('Ad *')).toBeDisabled();
        await user.click(screen.getByRole('button', { name: 'Aynı komutu tekrar dene' }));
        await waitFor(() => expect(screen.queryByLabelText('Ad *')).not.toBeInTheDocument());
    });
    it('marks offline data unverified and never turns failed transport into success', async () => {
        history.replaceState(null, '', '/app/companies');
        mock();
        render(<ProductApp />);
        await screen.findByRole('table');
        vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);
        act(() => window.dispatchEvent(new Event('offline')));
        expect(screen.getByRole('alert')).toHaveTextContent('doğrulanmadı');
    });
});
