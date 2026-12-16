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

// LIST-GRID-20261216: selecting a row moved the rows, so the second click of a double click landed on another row.
const typeId = (n: number) => `60000000-0000-4000-8000-0000000000${10 + n}`;
async function mockSelectable(page: Page) {
    const types = Array.from({ length: 8 }, (_, n) => ({ id: typeId(n), code: `FIC-T${n}`, name: `FICTIONAL training type ${n}`, category: 'Company', validityMonths: 12, notes: null, status: 'Active',
        statusChangedAt: null, statusReason: null, revision: 1, version: 1, canManage: true, canDelete: true }));
    await page.route('**/api/v1/**', async (route) => {
        const url = new URL(route.request().url()), path = url.pathname.replace('/api/v1/', '');
        if (route.request().method() !== 'GET') return route.fulfill({ status: 405, json: { code: 'unexpected_mutation' } });
        if (path === 'auth/session') return route.fulfill({ json: { authenticated: true, tenantId, actorId, tenantName: 'FICTIONAL workspace', canRead: true, canReadCompanies: false,
            canCreate: true, canSearch: false, csrfToken: 'synthetic-browser-only' } });
        if (path === 'workspace') return route.fulfill({ json: { destinations: ['executive-dashboard', 'fleet-dashboard', 'safety-intelligence', 'safety-performance'].map(key => ({ key, href: '/app/' + key })),
            canSearch: false, canWriteRegulatory: false } });
        if (path === 'training-types') { const category = url.searchParams.get('category'), items = category && category !== 'Company' ? [] : types;
            return route.fulfill({ json: { items, offset: 0, limit: 25, total: items.length } }); }
        if (path.startsWith('training-types/')) return route.fulfill({ json: types.find(t => path.endsWith(t.id)) });
        if (path === 'reporting/standard-reports') return route.fulfill({ json: { contractVersion: 'standard-reports.v1', items: [], vessels: [], canExport: false } });
        return route.fulfill({ status: 404, json: { code: 'resource_not_found' } });
    });
}
const tops = (page: Page) => page.locator('tr[data-row-key]').evaluateAll(rows => rows.map(row => Math.round(row.getBoundingClientRect().top + scrollY)));
const widths = (phone: boolean) => phone ? [390, 768] : [390, 768, 1024, 1440];

for (const language of ['en', 'ru'] as const)
    test(`selecting a row never moves the rows and a double click opens that row (${language})`, async ({ page }, info) => {
        test.setTimeout(90_000);
        await mockSelectable(page);
        let chosen = false;
        for (const width of widths(info.project.name === 'mobile-chromium')) {
            await page.setViewportSize({ width, height: 900 });
            for (const n of [0, 4]) {
                await page.goto('/app/training-types');
                // The choice is kept for the next visits; the chooser is named in the chosen language from then on.
                if (!chosen) { await chooseLanguage(page, language); chosen = true; }
                const row = page.locator(`tr[data-row-key="${typeId(n)}"]`);
                await expect(row).toBeVisible();
                const before = await tops(page);
                await row.getByRole('radio').check();
                await expect(page.locator('.entity-grid__selection')).toBeVisible();
                expect(await tops(page), `${width} px, row ${n} selected`).toEqual(before);
                await fits(page, `${width} px, selected`);
                // Every command of the selection can be reached, and the last one ends it.
                const commands = page.locator('.entity-grid__selection button');
                if (width <= 640) await expect(commands.last()).toBeInViewport({ ratio: 1 });
                await commands.last().click();
                await expect(page.locator('.entity-grid__selection')).toHaveCount(0);
                expect(await tops(page), `${width} px, selection ended`).toEqual(before);
                // Two real clicks at one place of the page, beside the name link. A phone opens the record on the first tap.
                await row.scrollIntoViewIfNeeded();
                const box = (await row.boundingBox())!, name = row.getByText(`FICTIONAL training type ${n}`, { exact: true }), at = (await name.boundingBox())!;
                expect(at.y).toBeGreaterThanOrEqual(box.y);
                if (width <= 640) await page.mouse.click(at.x + 4, at.y + at.height / 2);
                else await page.mouse.dblclick(at.x + 4, at.y + at.height / 2, { delay: 40 });
                await expect(page).toHaveURL(new RegExp(`/app/training-types/${typeId(n)}$`));
            }
        }
    });

test('several selected rows do not move the rows either', async ({ page }, info) => {
    await mockSelectable(page);
    for (const width of widths(info.project.name === 'mobile-chromium')) {
        await page.setViewportSize({ width, height: 900 });
        await page.goto('/app/analytics-reports?view=dashboards');
        await chooseLanguage(page, 'en');
        await expect(page.locator('tr[data-row-key]')).toHaveCount(4);
        const before = await tops(page), boxes = page.locator('tr[data-row-key]').getByRole('checkbox');
        for (const n of [0, 1, 2]) {
            await boxes.nth(n).check();
            expect(await tops(page), `${width} px, ${n + 1} selected`).toEqual(before);
        }
        await fits(page, `${width} px, several selected`);
    }
});

test('on a phone the commands of the selection stay at the bottom of the window and cover neither the last row, the pager nor what has the focus', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 700 });
    await mockSelectable(page);
    await page.goto('/app/training-types');
    await chooseLanguage(page, 'en');
    const rows = page.locator('tr[data-row-key]'), bar = page.locator('.entity-grid__bottom-bar'), end = () => page.evaluate(() => scrollTo(0, document.documentElement.scrollHeight));
    await expect(rows).toHaveCount(8);
    // Far down the list the commands are in sight without scrolling, and 44 px high.
    await rows.nth(5).getByRole('radio').check();
    const scrolled = await page.evaluate(() => scrollY);
    expect(scrolled).toBeGreaterThan(0);
    await expect(bar).toBeInViewport({ ratio: 1 });
    const place = (await bar.boundingBox())!;
    expect(Math.abs(place.y + place.height - 700)).toBeLessThanOrEqual(1);
    for (const button of await bar.getByRole('button').all()) expect((await button.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    await page.screenshot({ path: test.info().outputPath('selection-bar.png') });
    // Going backwards and forwards with the keyboard, what has the focus is never under the bar.
    await page.evaluate(() => scrollTo(0, 0));
    await rows.first().focus();
    for (let step = 0; step < 40; step++) {
        await page.keyboard.press('Tab');
        const hidden = await page.evaluate(() => {
            const node = document.activeElement!, box = document.querySelector('.entity-grid__bottom-bar')!, a = node.getBoundingClientRect(), b = box.getBoundingClientRect();
            return box.contains(node) || node === document.body || a.height > 300 || a.top >= b.bottom || a.bottom <= b.top + 1 ? null : `${node.tagName} ${node.getAttribute('aria-label')} ${a.bottom} > ${b.top}`;
        });
        expect(hidden, `step ${step}`).toBeNull();
    }
    // At the end of the page the last row and the pager are free.
    await end();
    const free = async () => (await bar.boundingBox())!.y;
    for (const part of [rows.last(), page.locator('.entity-grid__pager')]) { const box = (await part.boundingBox())!; expect(box.y + box.height).toBeLessThanOrEqual(await free() + 1); }
    // Ending the selection there does not move the rows either.
    const at = () => rows.last().evaluate(row => Math.round(row.getBoundingClientRect().top)), before = await at();
    await bar.getByRole('button').last().click();
    await expect(bar).toHaveCount(0);
    expect(await at()).toBe(before);
    await fits(page, 'selection ended');
});

test('the name link, Enter and the row menu open the record', async ({ page }) => {
    await mockSelectable(page);
    const row = page.locator(`tr[data-row-key="${typeId(3)}"]`), opened = new RegExp(`/app/training-types/${typeId(3)}$`);
    for (const open of [
        () => row.getByRole('link', { name: 'FIC-T3', exact: true }).click(),
        async () => { await row.focus(); await page.keyboard.press('Enter'); },
        async () => { await row.getByRole('button', { name: /^Actions for/ }).click(); await row.locator('[data-command="view"]').click(); },
    ]) {
        await page.goto('/app/training-types');
        await chooseLanguage(page, 'en');
        await expect(row).toBeVisible();
        await open();
        await expect(page).toHaveURL(opened);
    }
});

test('a phone shows two toolbar lines; the rest is behind Filter, which counts the active filters', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await mockSelectable(page);
    await page.goto('/app/training-types');
    await chooseLanguage(page, 'en');
    const toolbar = page.locator('.data-table__toolbar'), filter = toolbar.locator('.entity-grid__filter-toggle');
    await expect(page.locator('tr[data-row-key]')).toHaveCount(8);
    expect((await toolbar.boundingBox())!.height).toBeLessThanOrEqual(120);
    for (const target of [filter, toolbar.getByRole('searchbox'), toolbar.getByRole('button', { name: 'New', exact: true }), toolbar.getByRole('combobox')])
        expect((await target.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    await expect(filter).toHaveAttribute('aria-expanded', 'false');
    await expect(toolbar.locator('[data-command="export"]')).toBeHidden();
    await filter.focus();
    await page.keyboard.press('Enter');
    await expect(filter).toHaveAttribute('aria-expanded', 'true');
    await expect(toolbar.locator('[data-command="export"]')).toBeVisible();
    await fits(page, 'filters open');
    await toolbar.locator('.entity-grid__moved-filters select').first().selectOption('Stcw');
    await expect(page.locator('tr[data-row-key]')).toHaveCount(0);
    await filter.click();
    await expect(toolbar.locator('[data-command="export"]')).toBeHidden();
    await expect(filter).toHaveAccessibleName(/1$/);
});
