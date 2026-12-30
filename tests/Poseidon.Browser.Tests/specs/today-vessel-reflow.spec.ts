import { expect, test } from '@playwright/test';

// TODAY-VESSEL-REFLOW-01: authored/deferred. Synthetic transport verifies layout
// and keyboard navigation only; it supplies no real authority/operational evidence.
// Trace/video options force a new worker, so Playwright only accepts them at file scope.
test.use({ trace: 'off', screenshot: 'off', video: 'off' });
test.describe('Today vessel selector reflow', () => {
    const tenant = '10000000-0000-0000-0000-000000000098';
    const actor = '10000000-0000-0000-0000-000000000099';
    const vessels = Array.from({ length: 6 }, (_, index) => ({
        id: `30000000-0000-0000-0000-${String(index + 1).padStart(12, '0')}`,
        companyId: tenant, code: `SYNTHETIC-${'X'.repeat(53)}${index}`,
        name: `FICTIONAL-${'Y'.repeat(189)}${index}`, kind: 'Ship', status: 'Active', version: 1, canEdit: false,
    }));

    for (const scenario of [
        { locale: 'tr', width: 1365 }, { locale: 'tr', width: 580 },
        { locale: 'tr', width: 390 }, { locale: 'ar', width: 390 }, { locale: 'ar', width: 360 }, { locale: 'tr', width: 320 },
    ]) {
        test(`${scenario.locale} at ${scenario.width}px keeps long identities and controls inside the page`, async ({ page }) => {
            await page.setViewportSize({ width: scenario.width, height: 900 });
            await page.addInitScript(locale => localStorage.setItem('poseidon.locale', locale), scenario.locale);
            let writes = 0;
            await page.route('**/api/v1/**', async route => {
                const request = route.request(), path = new URL(request.url()).pathname;
                if (request.method() !== 'GET') { writes++; await route.fulfill({ status: 405, json: {} }); return; }
                if (path.endsWith('/auth/session')) {
                    await route.fulfill({ json: { authenticated: true, tenantId: tenant, actorId: actor,
                        tenantName: 'FICTIONAL workspace', canRead: true, canReadCompanies: false,
                        canCreate: false, canSearch: false, csrfToken: 'synthetic-browser-only' } }); return;
                }
                if (path === '/api/v1/system/status') {
                    await route.fulfill({ json: { service: 'poseidon', status: 'available' } }); return;
                }
                if (path === '/api/v1/workspace') {
                    await route.fulfill({ json: { destinations: [{ key: 'today', href: '/app/today' }, { key: 'fleet', href: '/app/fleet' }], canSearch: false, canWriteRegulatory: false } }); return;
                }
                if (path.startsWith('/api/v1/workspace/context')) {
                    const selected = vessels.find(vessel => path.endsWith('/' + vessel.id));
                    await route.fulfill({ json: { tenantId: tenant, actorId: actor,
                        roleContext: { state: 'Unavailable', catalogVersion: null, roles: [] },
                        company: selected ? { id: selected.companyId, code: 'SYN-CO', name: 'FICTIONAL company' } : null,
                        vessel: selected ? { id: selected.id, companyId: selected.companyId, code: selected.code, name: selected.name, kind: selected.kind, status: selected.status } : null } }); return;
                }
                if (path.startsWith('/api/v1/workspace/lenses')) {
                    const selected = vessels.find(vessel => path.endsWith('/' + vessel.id));
                    await route.fulfill({ json: { tenantId: tenant, actorId: actor, vesselId: selected?.id ?? null,
                        mode: selected ? 'Ship' : 'Fleet', state: 'Unavailable', version: null, canSearch: false, lenses: [] } }); return;
                }
                if (path === '/api/v1/vessels') {
                    await route.fulfill({ json: { items: vessels, offset: 0, limit: 25, hasMore: false } }); return;
                }
                await route.fulfill({ status: 404, json: {} });
            });
            await page.goto('/app/today');
            await expect(page.locator('html')).toHaveAttribute('dir', scenario.locale === 'ar' ? 'rtl' : 'ltr');
            // PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar"): the vessels of Today are rows of the standard grid, not cards.
            // QA-009 (UAT 30.12.2026): with no vessel Bugün shows the fleet summary (each state unknown), not a vessel pick list.
            await expect(page.getByTestId('fleet-summary')).toBeVisible();
            await expect(page.locator('[data-grid-id="today-vessels"]')).toHaveCount(0);
            const rows = page.getByTestId('fleet-summary').locator('tr[data-row-key]');
            await expect(rows).toHaveCount(vessels.length);
            // The page itself never scrolls sideways: a long identity stays inside the grid frame.
            await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(1);
            for (const vessel of vessels) {
                const identity = `${vessel.code} · ${vessel.name}`;
                const row = page.getByRole('row', { name: identity, exact: true });
                await expect(row).toHaveCount(1);
                await expect(row).toContainText(vessel.code);
                await expect(row).toContainText(vessel.name);
                // The row fits the page: columns that do not fit move into the row's detail instead of pushing it out of the window.
                const box = await row.boundingBox();
                expect(box).not.toBeNull();
                expect(box!.x).toBeGreaterThanOrEqual(-1);
                expect(box!.x + box!.width).toBeLessThanOrEqual(scenario.width + 1);
            }
            // Keyboard: the row takes the focus and Enter opens the vessel.
            const first = rows.first();
            await first.focus(); await expect(first).toBeFocused(); await page.keyboard.press('Enter');
            await expect(page).toHaveURL(new RegExp(`/app/today/${vessels[0].id}$`));
            expect(writes).toBe(0);
        });
    }
});
