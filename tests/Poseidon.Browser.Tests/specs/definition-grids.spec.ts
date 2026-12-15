import { chooseLanguage } from '../register-specs/choose-language.ts';
import { test, expect, type Page } from '@playwright/test';
// DEF-GRID-20261215: a definition page opens on the standard grid with New / View / Edit / Retire / Delete, on a desktop and on a phone.
// Synthetic transport proves browser behavior only, never server authorization.
const tenantId = '10000000-0000-4000-8000-000000000098', actorId = '10000000-0000-4000-8000-000000000099';
const unused = { id: '60000000-0000-4000-8000-000000000001', code: 'FIC-NORTH', name: 'FICTIONAL north group', description: 'FICTIONAL', status: 'Active',
    statusChangedAt: null, statusReason: null, version: 2, vesselCount: 0, canManage: true, canDelete: true };
const used = { ...unused, id: '60000000-0000-4000-8000-000000000002', code: 'FIC-SOUTH', name: 'FICTIONAL south group', vesselCount: 3, canDelete: false };
async function mockDefinitions(page: Page) {
    const deleted: string[] = [];
    await page.route('**/api/v1/**', async (route) => {
        const request = route.request(), path = new URL(request.url()).pathname.replace('/api/v1/', '');
        if (request.method() === 'DELETE') { deleted.push(path); return route.fulfill({ status: 204 }); }
        if (request.method() !== 'GET') return route.fulfill({ status: 405, json: { code: 'unexpected_mutation' } });
        if (path === 'auth/session') return route.fulfill({ json: { authenticated: true, tenantId, actorId, tenantName: 'FICTIONAL workspace', canRead: true, canReadCompanies: false,
            canCreate: true, canSearch: false, csrfToken: 'synthetic-browser-only' } });
        if (path === 'workspace') return route.fulfill({ json: { destinations: [{ key: 'fleet-groups', href: '/app/fleet-groups' }], canSearch: false, canWriteRegulatory: false } });
        if (path === 'fleet-groups') return route.fulfill({ json: { items: deleted.length ? [used] : [unused, used], offset: 0, limit: 25, total: deleted.length ? 1 : 2 } });
        if (path === `fleet-groups/${unused.id}`) return route.fulfill({ json: unused });
        return route.fulfill({ status: 404, json: { code: 'resource_not_found' } });
    });
    return deleted;
}
const fits = async (page: Page, state: string) => expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth), state).toBeLessThanOrEqual(0);

test('a definition is viewed, edited and deleted from the grid without sideways scroll', async ({ page }, info) => {
    const phone = info.project.name === 'mobile-chromium', deleted = await mockDefinitions(page);
    await page.goto('/app/fleet-groups');
    await chooseLanguage(page, 'en');
    const row = page.getByRole('row').filter({ hasText: 'FIC-NORTH' });
    await expect(row).toBeVisible();
    await expect(page.getByRole('button', { name: 'New', exact: true })).toBeVisible();
    await fits(page, 'grid');
    const actions = row.getByRole('button', { name: /^Actions for/ });
    await actions.click();
    const commands = row.locator('[data-command]');
    expect(await commands.evaluateAll(nodes => nodes.map(n => (n as HTMLElement).dataset.command))).toEqual(['view', 'edit', 'retire', 'delete']);
    if (phone)
        for (const target of [actions, ...await commands.all(), page.getByRole('button', { name: 'New', exact: true })])
            expect((await target.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    await row.locator('[data-command="delete"]').click();
    const confirm = page.getByRole('alertdialog');
    await expect(confirm).toContainText('FIC-NORTH');
    expect(deleted).toEqual([]);
    await fits(page, 'delete confirmation');
    await confirm.getByRole('button', { name: 'Cancel', exact: true }).click();
    await actions.click();
    await row.locator('[data-command="view"]').click();
    await expect(page).toHaveURL(new RegExp(`/app/fleet-groups/${unused.id}$`));
    await expect(page.locator('main').getByRole('textbox')).toHaveCount(0);
    await fits(page, 'detail');
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await expect(page.locator('main').getByRole('textbox').first()).toBeVisible();
    await fits(page, 'edit form');
    await page.goto('/app/fleet-groups');
    await actions.click();
    await row.locator('[data-command="delete"]').click();
    await confirm.getByRole('button', { name: 'Confirm', exact: true }).click();
    await expect(row).toHaveCount(0);
    expect(deleted).toEqual([`fleet-groups/${unused.id}`]);
});

test('a definition that is in use offers no delete', async ({ page }) => {
    await mockDefinitions(page);
    await page.goto('/app/fleet-groups');
    await chooseLanguage(page, 'en');
    const row = page.getByRole('row').filter({ hasText: 'FIC-SOUTH' });
    await row.getByRole('button', { name: /^Actions for/ }).click();
    await expect(row.locator('[data-command="delete"]')).toBeDisabled();
});
