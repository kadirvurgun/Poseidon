import { test, expect, type Page } from '@playwright/test';
// PO UAT 23.12.2026: the assistant panel leaves no empty strip above its header, the person menu stays reachable, and the
// "only my reports" checkbox sits on the centre line of the filter chips. Synthetic transport proves browser layout only, never server authorization.
const tenantId = '10000000-0000-0000-0000-000000000098';
const actorId = '10000000-0000-0000-0000-000000000099';
const destinations = ['today', 'fleet', 'safety-events', 'poseidon-copilot'].map(key => ({ key, href: '/app/' + key }));

async function mockShell(page: Page) {
    await page.route('**/api/v1/**', async (route) => {
        const request = route.request(), path = new URL(request.url()).pathname;
        if (request.method() !== 'GET') { await route.fulfill({ status: 405, json: { code: 'unexpected_mutation' } }); return; }
        if (path.endsWith('/auth/session')) {
            await route.fulfill({ json: { authenticated: true, tenantId, actorId, tenantName: 'FICTIONAL workspace', canRead: true, canReadCompanies: false, canCreate: false,
                canSearch: false, csrfToken: 'synthetic-browser-only' } });
            return;
        }
        if (path === '/api/v1/workspace') { await route.fulfill({ json: { destinations, canSearch: false, canWriteRegulatory: false } }); return; }
        if (path === '/api/v1/safety-events') {
            await route.fulfill({ json: { items: [], offset: 0, limit: 50, hasMore: false, vessels: [], coverage: [], blockers: null, capabilities: null } });
            return;
        }
        await route.fulfill({ json: {} });
    });
}

async function openPanel(page: Page) {
    // The top-bar button appears once the shell has read the workspace and the assistant settings.
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.app-topbar .user-menu__trigger')).toBeVisible();
    const toggle = page.locator('.app-topbar .copilot-chat__toggle');
    if (await toggle.isVisible()) await toggle.click();
    else { await page.locator('.user-menu__trigger').click(); await page.locator('.user-menu__item[aria-controls="copilot-drawer"]').click(); }
    await expect(page.getByRole('complementary', { name: /POSEIDON Asistan|POSEIDON Assistant/ })).toBeVisible();
}

for (const viewport of [{ width: 1365, height: 900 }, { width: 768, height: 1024 }]) {
    test(`assistant panel has no empty strip above it at ${viewport.width}px`, async ({ page }, info) => {
        test.skip(info.project.name !== 'chromium', 'desktop widths');
        await page.setViewportSize(viewport);
        await mockShell(page);
        await page.goto('/app/safety-events');
        await openPanel(page);
        const box = await page.evaluate(() => {
            const panel = document.querySelector('.copilot-drawer')!.getBoundingClientRect(), bar = document.querySelector('.app-topbar')!.getBoundingClientRect();
            const person = document.querySelector('.user-menu__trigger')!.getBoundingClientRect();
            return { top: panel.top, left: panel.left, barBottom: bar.bottom, barRight: bar.right, personRight: person.right, personBottom: person.bottom };
        });
        // The top bar either runs across the panel (panel under the bar) or stops where the panel begins (panel from the top).
        if (box.barRight <= box.left + 1) expect(box.top).toBe(0);
        else expect(Math.abs(box.top - box.barBottom)).toBeLessThanOrEqual(1);
        // The person menu button is not covered by the panel.
        expect(box.personRight <= box.left + 1 || box.personBottom <= box.top + 1).toBe(true);
        await page.locator('.copilot-drawer').getByRole('button', { name: /Asistanı kapat|Close assistant/ }).click();
        await expect(page.locator('.copilot-drawer')).toHaveCount(0);
    });
}

test('assistant panel fills the phone screen from the top', async ({ page }, info) => {
    test.skip(info.project.name !== 'mobile-chromium', 'phone width');
    await mockShell(page);
    await page.goto('/app/safety-events');
    await openPanel(page);
    expect(await page.evaluate(() => document.querySelector('.copilot-drawer')!.getBoundingClientRect().top)).toBe(0);
});

test('only-my-reports checkbox sits on the centre line of the filter chips', async ({ page }) => {
    await mockShell(page);
    await page.goto('/app/safety-events');
    const chip = page.locator('.erp-filter-chips .erp-filter-chip').first(), mine = page.locator('.erp-filter-chips > label');
    await expect(mine).toBeVisible();
    const [a, b] = [await chip.boundingBox(), await mine.boundingBox()];
    expect(Math.abs((a!.y + a!.height / 2) - (b!.y + b!.height / 2))).toBeLessThanOrEqual(1);
});
