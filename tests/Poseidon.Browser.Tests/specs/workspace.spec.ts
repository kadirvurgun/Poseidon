import { chooseLanguage } from '../register-specs/choose-language.ts';
import { test, expect } from '@playwright/test';
// Synthetic browser transport only. API/PostgreSQL authorization is verified in WorkspaceTests.cs.
test('workspace URL history, dirty cancel/discard and responsive drawer work with keyboard', async ({ page }) => {
    const vessel = { id: '10000000-0000-0000-0000-000000000001', companyId: '10000000-0000-0000-0000-000000000002', code: 'T1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', version: 1, canEdit: true };
    await page.route('**/api/v1/**', async (route) => {
        const url = route.request().url();
        const body = url.includes('auth/session') ? { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: true, tenantId: vessel.id, actorId: vessel.companyId, csrfToken: 'synthetic' }
            : new URL(url).pathname === '/api/v1/workspace' ? { destinations: [{ key: 'fleet', href: '/app/fleet' }], canSearch: true, canWriteRegulatory: false }
                : url.includes('workspace/context') ? { tenantId: vessel.id, actorId: vessel.companyId, roleContext: { state: 'Missing', catalogVersion: null, roles: [] },
                    company: url.includes('/context/' + vessel.id) ? { id: vessel.companyId, code: 'SYN-CO', name: 'Synthetic company' } : null,
                    vessel: url.includes('/context/' + vessel.id) ? vessel : null }
                    : url.includes('workspace/lenses') ? { tenantId: vessel.id, actorId: vessel.companyId, vesselId: url.includes('/lenses/' + vessel.id) ? vessel.id : null, mode: url.includes('/lenses/' + vessel.id) ? 'Tug' : 'Fleet', state: 'Missing', version: null, lenses: [], canSearch: true }
                        : url.includes('workspace/search') ? { items: [{ key: vessel.id, href: `/app/fleet/${vessel.id}`, label: vessel.name, kind: 'Tug' }], offset: 0, limit: 25, hasMore: false }
                            : url.includes('vessels?') ? { items: [vessel], offset: 0, limit: 25, hasMore: false } : vessel;
        await route.fulfill({ json: body });
    });
    await page.goto('/app/fleet');
    await chooseLanguage(page, "en");
    // The fleet opens on the standard grid: View in the row menu opens the vessel.
    await page.getByRole('button', { name: /^Actions.*Synthetic Tug/ }).click();
    await page.getByRole('button', { name: 'View', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessel.id}$`));
    // DESIGN-02: the vessel record shows its type once in the key facts (Details).
    await expect(page.getByRole('heading', { level: 1, name: vessel.name, exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Details', exact: true }).getByRole('definition').filter({ hasText: /^Tug$/ })).toHaveCount(1);
    await page.reload();
    await chooseLanguage(page, "en");
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByLabel('Name (required)', { exact: true }).fill('Retained draft');
    await page.goBack();
    await expect(page.getByRole('dialog', { name: 'Discard the unsaved draft?' })).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessel.id}$`));
    await page.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page.getByLabel('Name (required)', { exact: true })).toHaveValue('Retained draft');
    await page.keyboard.press('Control+k');
    const search = page.getByRole('dialog', { name: 'Search workspace' });
    await expect(search).toBeVisible();
    await search.getByRole('button', { name: 'Close', exact: true }).click();
    await expect(page.getByLabel('Name (required)', { exact: true })).toHaveValue('Retained draft');
    await page.getByRole('button', { name: 'Switch vessel', exact: true }).click();
    await page.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page.getByLabel('Name (required)', { exact: true })).toHaveValue('Retained draft');
    const menu = page.getByRole('button', { name: 'Menu', exact: true });
    if (await menu.isVisible()) {
        await menu.click();
        await expect(page.getByRole('dialog', { name: 'POSEIDON' })).toBeVisible();
        await page.keyboard.press('Escape');
        await expect(menu).toBeFocused();
    }
    // A fresh explicit discard creates the route used to exercise native browser Back/Forward.
    await page.getByRole('button', { name: 'Switch vessel', exact: true }).click();
    await page.getByRole('button', { name: 'Discard draft', exact: true }).click();
    await expect(page).toHaveURL(/\/app\/fleet$/);
    await page.goBack();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessel.id}$`));
    await expect(page.getByRole('region', { name: 'Details' })).toContainText(vessel.name);
    await page.goForward();
    await expect(page).toHaveURL(/\/app\/fleet$/);
});
