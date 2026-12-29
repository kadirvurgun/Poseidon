import { expect, test, type Page } from '@playwright/test';

// DESIGN-06: one layout and one action bar for record forms, shown on the drydock package. All data is FICTIONAL and mocked.
const vessel = '30000000-0000-4000-8000-000000000001', tenant = '10000000-0000-4000-8000-000000000098', actor = '10000000-0000-4000-8000-000000000099';
const record = '50000000-0000-4000-8000-000000000040', at = '2026-12-14T08:00:00Z';
const item = (n: number) => ({ id: `50000000-0000-4000-8000-00000000090${n}`, category: 'WORK_ORDER', title: `FICTIONAL item ${n}`, equipmentId: null, workPackage: null, classRequirement: null, statutoryRequirement: null, priority: 'HIGH', links: [] });
const items = [1, 2, 3].map(item);
const view = {
    package: { id: record, vesselId: vessel, revision: 2, version: 5, state: 'DRAFT', content: { projectReference: 'FICTIONAL dock', yard: null, plannedStart: '2027-01-10', plannedFinish: '2027-01-28',
        external: { estimatedCost: null, currency: null, vendor: null, budgetReference: null }, items, completionEvidence: [] },
        hash: 'A'.repeat(64), actualStart: null, actualFinish: null, completedBy: null, verifiedBy: null, verifiedAt: null, provenance: 'UserDeclaredUnverified', savedAt: at },
    readiness: { state: 'REVIEW_REQUIRED', items: items.map(i => ({ itemId: i.id, state: 'REVIEW_REQUIRED', links: [] })), unlinked: 3, overdue: 0, stale: 0, unavailable: 0, meaning: 'LinkageCompletenessOnly;NotASurveyOrClassResult' },
    timeline: [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', note: null, actorId: actor, savedAt: at }], planBlockers: [], completeBlockers: [], allowedActions: ['PLAN', 'CANCEL'], canEdit: true, canVerify: false,
    unreadableLinkKinds: [], external: 'SupplierBudgetExternalReferenceOnly',
};

async function open(page: Page, mode: 'view' | 'edit', locale = 'en', writes: unknown[] = []) {
    await page.addInitScript(value => localStorage.setItem('poseidon.locale', value), locale);
    await page.route('**/api/v1/**', async route => {
        const url = new URL(route.request().url()), path = url.pathname.slice('/api/v1/'.length);
        if (route.request().method() !== 'GET') {
            writes.push(route.request().postDataJSON());
            await route.fulfill({ status: 400, json: { code: 'validation_failed' } });
        } else if (path === 'auth/session') await route.fulfill({ json: { authenticated: true, setupRequired: false, tenantId: tenant, actorId: actor, tenantName: 'FICTIONAL workspace', displayName: 'FICTIONAL user', accountName: 'fictional', canRead: true, canReadCompanies: true, canCreate: true, canSearch: true, csrfToken: 'synthetic-only' } });
        else if (path === 'workspace') await route.fulfill({ json: { destinations: [{ key: 'drydock-planning', href: '/app/drydock-planning' }], areas: [] } });
        else if (path === `drydock-packages/${record}`) await route.fulfill({ json: view });
        else if (path === 'drydock-choices') await route.fulfill({ json: { vesselId: vessel, field: url.searchParams.get('field'), state: 'AVAILABLE', items: [], hasMore: false } });
        else await route.fulfill({ status: 404, json: { code: 'resource_not_found' } });
    });
    await page.goto(`/app/drydock-planning?vessel=${vessel}&id=${record}${mode === 'edit' ? '&mode=edit' : ''}`);
    await expect(page.locator(mode === 'edit' ? '#dd-project' : '.record-facts').first()).toBeVisible();
}
const columns = (page: Page, selector: string) => page.locator(selector).first().evaluate(grid => getComputedStyle(grid).gridTemplateColumns.split(' ').length);
const noSideScroll = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);

for (const [width, count] of [[390, 1], [768, 2], [1024, 2], [1440, 3]] as const) {
    test(`the form and the record have ${count} column(s) at ${width} px and the page does not scroll sideways`, async ({ page, hasTouch }) => {
        await page.setViewportSize({ width, height: 900 });
        await open(page, 'edit');
        expect(await columns(page, '.form-sheet .form-grid')).toBe(count);
        expect((await page.locator('.form-sheet').first().boundingBox())!.width).toBeLessThanOrEqual(1120);
        const date = (await page.locator('#dd-start').boundingBox())!, name = (await page.locator('#dd-project').boundingBox())!;
        expect(date.width).toBeLessThan(name.width);
        await noSideScroll(page);
        if (hasTouch) for (const box of await page.locator('.form-sheet :is(button, select, input:not([type=checkbox]))').all()) expect((await box.boundingBox())!.height).toBeGreaterThanOrEqual(43.5);
        const edge = name.x;
        await page.getByRole('button', { name: 'Cancel', exact: true }).click();
        await expect(page.locator('.record-facts').first()).toBeVisible();
        expect(await columns(page, '.record-facts__list')).toBe(count);
        expect(Math.abs((await page.locator('.record-facts dt').first().boundingBox())!.x - edge)).toBeLessThanOrEqual(1);
        await noSideScroll(page);
    });
}

test('the action bar stays on the screen and never covers the field that has the focus', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 700 });
    await open(page, 'edit');
    const bar = page.locator('.record-form-actions--sticky');
    await expect(bar.getByRole('button', { name: 'Save', exact: true })).toBeInViewport({ ratio: 1 });
    const tops = await bar.getByRole('button').evaluateAll(buttons => buttons.map(b => Math.round(b.getBoundingClientRect().top)));
    expect(new Set(tops).size, 'Cancel and Save stand on one line').toBe(1);
    await page.locator('#dd-project').focus();
    for (let step = 0; step < 24; step++) {
        await page.keyboard.press('Tab');
        const hidden = await page.evaluate(() => {
            const at = document.activeElement!, bar = document.querySelector('.record-form-actions--sticky')!;
            if (!at.closest('.form-sheet') || bar.contains(at)) return null;
            return at.getBoundingClientRect().bottom > bar.getBoundingClientRect().top + 1 ? at.id || at.textContent : null;
        });
        expect(hidden).toBeNull();
    }
});

test('Save stays open, an untouched form shows no red, and the first press names the open field without sending', async ({ page }) => {
    const writes: unknown[] = [];
    await page.setViewportSize({ width: 390, height: 780 });
    await open(page, 'edit', 'en', writes);
    const bar = page.locator('.record-form-actions--sticky'), save = bar.getByRole('button', { name: 'Save', exact: true });
    await expect(save).toBeEnabled();
    await expect(page.getByText(/^Fix \d/)).toHaveCount(0);
    await page.locator('#dd-currency').fill('E1');
    await expect(page.locator('#dd-currency')).toHaveAttribute('aria-invalid', 'true');
    await save.click();
    await expect(page.getByRole('group', { name: 'Fix 1 field', exact: true })).toBeFocused();
    expect(writes).toHaveLength(0);
    await bar.getByRole('button', { name: 'Fix 1 field', exact: true }).click();
    await expect(page.locator('#dd-currency')).toBeFocused();
    // The message makes the bar taller: the field that is being filled in stays clear of it.
    await expect.poll(async () => (await bar.boundingBox())!.y - (await page.locator('#dd-currency').boundingBox())!.y - (await page.locator('#dd-currency').boundingBox())!.height).toBeGreaterThanOrEqual(0);
});

test('a refused save moves the focus to the message and keeps the typed values', async ({ page }) => {
    const writes: unknown[] = [];
    await open(page, 'edit', 'en', writes);
    await page.locator('#dd-yard').fill('FICTIONAL yard');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect.poll(() => page.evaluate(() => document.activeElement?.closest('[role=alert], [tabindex="-1"]') !== null && document.activeElement !== document.body)).toBe(true);
    expect(writes).toHaveLength(1);
    await expect(page.locator('#dd-yard')).toHaveValue('FICTIONAL yard');
});

test('unsaved values are left only after the question in the page, for Cancel and for Back', async ({ page }) => {
    const native: string[] = [];
    page.on('dialog', dialog => { native.push(dialog.type()); void dialog.accept(); });
    await open(page, 'view');
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.locator('#dd-yard').fill('FICTIONAL yard');
    const ask = page.locator('dialog[open]');
    for (const leave of [() => page.getByRole('button', { name: 'Cancel', exact: true }).click(), () => page.goBack()]) {
        await leave();
        await expect(ask).toBeVisible();
        const box = (await ask.boundingBox())!, size = page.viewportSize()!;
        expect(Math.abs(box.x + box.width / 2 - size.width / 2)).toBeLessThanOrEqual(10);
        await ask.getByRole('button').first().click();
        await expect(page.locator('#dd-yard')).toHaveValue('FICTIONAL yard');
    }
    await page.goBack();
    await ask.getByRole('button').last().click();
    await expect(page.locator('#dd-yard')).toHaveCount(0);
    await expect(page.locator('.record-facts').first()).toBeVisible();
    expect(native).toEqual([]);
});

test('the form follows the reading direction', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await open(page, 'edit', 'ar');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
    const [project, yard] = [(await page.locator('#dd-project').boundingBox())!, (await page.locator('#dd-yard').boundingBox())!];
    expect(project.x).toBeGreaterThan(yard.x);
    const buttons = page.locator('.record-form-actions--sticky button'), cancel = (await buttons.first().boundingBox())!, save = (await buttons.last().boundingBox())!;
    expect(save.x).toBeLessThan(cancel.x);
    await noSideScroll(page);
});

test('the Unknown choice of a declared fact stays beside its control, whatever stands under it', async ({ page }) => {
    await open(page, 'edit');
    for (const width of [390, 768, 1024, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        // The markup of EnterpriseFactField since UAT-QA-020 (no state box per field; a small Unknown choice inside the field),
        // with the two values that used to stretch the state: a note, and a date with help under it.
        const sizes = await page.evaluate(() => ['<textarea rows="6"></textarea>', '<input type="date">'].map(control => {
            const field = document.createElement('div');
            field.className = 'fact-field';
            field.innerHTML = `<div class="enterprise-form-field fact-field__value"><label>Value</label><div class="fact-field__control">${control}</div>
                <span class="fact-field__unknown"><input type="checkbox"><label>Unknown</label></span><p class="fact-field__hint">FICTIONAL help on its own line</p></div>`;
            document.querySelector('.form-sheet .form-grid')!.append(field);
            const choice = field.querySelector('.fact-field__unknown')!.getBoundingClientRect(), value = field.querySelector('textarea, input:not([type=checkbox])')!.getBoundingClientRect();
            field.remove();
            return { height: choice.height, above: value.top - choice.top, below: choice.bottom - value.bottom, beside: choice.left >= value.right };
        }));
        for (const size of sizes) { expect(size.height).toBeLessThanOrEqual(48); expect(size.above).toBeLessThanOrEqual(2); expect(size.below).toBeLessThanOrEqual(2); expect(size.beside).toBe(true); }
    }
});
