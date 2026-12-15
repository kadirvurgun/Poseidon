import { test, expect, type Page } from '@playwright/test';
// DEV-021/022/025; T-S2-002/003/006. Authored, execution deferred to S2 bundle.
// Synthetic transport proves browser behavior only, never server authorization.
const tenantId = '10000000-0000-0000-0000-000000000098';
const actorId = '10000000-0000-0000-0000-000000000099';
const masterRole = '20000000-0000-0000-0000-000000000001';
const engineerRole = '20000000-0000-0000-0000-000000000002';
const vessels = [
    { id: '30000000-0000-0000-0000-000000000001', companyId: tenantId, code: 'SYN-A', name: 'FICTIONAL Alpha', kind: 'Ship', status: 'Active', version: 1, canEdit: true },
    { id: '30000000-0000-0000-0000-000000000002', companyId: tenantId, code: 'SYN-B', name: 'FICTIONAL Beta', kind: 'Ship', status: 'Active', version: 1, canEdit: true },
];
const roles = [
    { reference: masterRole, tr: 'KURGUSAL kaptan', en: 'FICTIONAL Master' },
    { reference: engineerRole, tr: 'KURGUSAL başmühendis', en: 'FICTIONAL Engineer' },
];
async function mockShell(page: Page, options: { search?: boolean } = {}) {
    const control = { denyTarget: false, wrongTenant: false, targetContextReads: 0, targetTodayReads: 0, writes: 0, searches: [] as URLSearchParams[] };
    await page.route('**/api/v1/**', async (route) => {
        const request = route.request(), url = new URL(request.url()), path = url.pathname;
        if (request.method() !== 'GET') {
            control.writes++;
            await route.fulfill({ status: 405, json: { code: 'unexpected_mutation' } });
            return;
        }
        if (path.endsWith('/auth/session')) {
            await route.fulfill({ json: { authenticated: true, tenantId, actorId, tenantName: 'FICTIONAL workspace',
                    canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, csrfToken: 'synthetic-browser-only' } });
            return;
        }
        if (path === '/api/v1/workspace') {
            await route.fulfill({ json: { destinations: [{ key: 'fleet', href: '/app/fleet' }, { key: 'today', href: '/app/today' }],
                    canSearch: options.search === true, canWriteRegulatory: false } });
            return;
        }
        if (path === '/api/v1/workspace/search') {
            // Synthetic stand-in for the server: only the two authorized destinations and the granted vessel exist.
            control.searches.push(url.searchParams);
            // Mirrors the server: destinations match by route key OR TR/EN display label (Turkish-aware fold).
            const fold = (value: string) => value.replace(/[İIı]/g, 'i').toLowerCase().normalize('NFD').replace(/\p{M}/gu, '').trim();
            const q = fold(url.searchParams.get('q') ?? '');
            const labels: Record<string, string[]> = { today: ['Bugün', 'Today'], fleet: ['Filo', 'Fleet'] };
            const items = [{ key: 'today', href: '/app/today', label: 'today', kind: 'Destination' }, { key: 'fleet', href: '/app/fleet', label: 'fleet', kind: 'Destination' },
                { key: vessels[0].id, href: '/app/fleet/' + vessels[0].id, label: vessels[0].code + ' · ' + vessels[0].name, kind: 'Ship' }]
                .filter(item => [item.kind === 'Destination' ? item.key : item.label, ...(labels[item.key] ?? [])].some(text => fold(text).includes(q)));
            await route.fulfill({ json: { items, offset: 0, limit: 25, hasMore: false } });
            return;
        }
        if (path.startsWith('/api/v1/workspace/context')) {
            const selected = vessels.find(v => path.endsWith('/' + v.id));
            if (selected?.id === vessels[1].id) {
                control.targetContextReads++;
                if (control.denyTarget) {
                    await route.fulfill({ status: 404, json: {} });
                    return;
                }
            }
            await route.fulfill({ json: { tenantId: selected?.id === vessels[1].id && control.wrongTenant ? actorId : tenantId,
                    actorId, roleContext: { state: 'Configured', catalogVersion: 'synthetic-menu-v1', roles },
                    company: selected ? { id: selected.companyId, code: 'SYN-CO', name: selected.id === vessels[0].id ? 'FICTIONAL Alpha company' : 'FICTIONAL Beta company' } : null,
                    vessel: selected ? { id: selected.id, companyId: selected.companyId, code: selected.code, name: selected.name, kind: selected.kind, status: selected.status } : null } });
            return;
        }
        if (path.startsWith('/api/v1/workspace/lenses')) {
            const selected = vessels.find(v => path.endsWith('/' + v.id)), vesselId = selected?.id ?? null;
            await route.fulfill({ json: { tenantId, actorId, vesselId, mode: selected ? 'Ship' : 'Fleet', state: 'Configured',
                    version: 'synthetic-menu-v1', canSearch: true, lenses: [
                        { ...roles[0], items: [{ key: 'today', href: '/app/today' + (vesselId ? '/' + vesselId : ''), group: 'daily' },
                                { key: 'fleet', href: '/app/fleet', group: 'daily' }] },
                        { ...roles[1], items: vesselId ? [{ key: 'maintenance', href: '/app/maintenance-plan/' + vesselId, group: 'daily' }] : [] },
                    ] } });
            return;
        }
        if (path === '/api/v1/vessels') {
            await route.fulfill({ json: { items: vessels, offset: 0, limit: 25, hasMore: false } });
            return;
        }
        const selected = vessels.find(v => path === '/api/v1/vessels/' + v.id);
        if (selected) {
            await route.fulfill({ json: selected });
            return;
        }
        if (path === '/api/v1/poseidon-today') {
            const vessel = vessels.find(v => v.id === url.searchParams.get('vesselId'))!;
            if (vessel.id === vessels[1].id)
                control.targetTodayReads++;
            await route.fulfill({ json: { vessel, readAt: '2026-11-04T12:00:00Z',
                    coverage: ['RegulatoryDraft', 'OperationalTasks', 'SafetyDecisions', 'Permits', 'EvidenceVerification', 'TechnicalMaintenance', 'TugPlanning']
                        .map((source, i) => ({ source, status: i === 0 ? 'Missing' : 'Unavailable' })),
                    cards: { items: [{ key: 'regulatory-draft', priority: 'Advisory', source: 'RegulatoryDraft', reason: 'DraftAbsent', owner: null,
                                nextAction: 'ReviewDraft', href: `/app/fleet/${vessel.id}/profile`,
                                sourceRef: { owner: 'REGULATORY', kind: 'RegulatoryDraft', id: vessel.id, revision: null, savedAt: null } }], offset: 0, limit: 25, hasMore: false },
                    viewState: 'Partial' } });
            return;
        }
        await route.fulfill({ status: 404, json: { code: 'unconfigured_synthetic_read' } });
    });
    return control;
}
async function openChooser(page: Page) {
    const context = page.getByRole('region', { name: 'Current workspace context', exact: true });
    const trigger = context.getByRole('button', { name: 'Change vessel context', exact: true });
    await trigger.focus();
    await page.keyboard.press('Enter');
    return page.getByRole('dialog', { name: 'Change vessel context', exact: true });
}
test('S2 keyboard vessel switch rechecks current access and rejects a mismatched tenant projection', async ({ page }) => {
    const control = await mockShell(page);
    await page.goto(`/app/today/${vessels[0].id}`);
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    const context = await openChooser(page);
    const target = context.getByRole('button', { name: 'SYN-B · FICTIONAL Beta · Ship', exact: true });
    control.denyTarget = true;
    await Promise.all([page.waitForResponse(r => r.url().endsWith('/workspace/context/' + vessels[1].id) && r.status() === 404), target.click()]);
    await expect(context.getByRole('alert')).toContainText('Vessel access could not be confirmed. Choose another vessel or retry. It is not in your current authorized scope or access was withdrawn. Your current context is unchanged.');
    await expect(page).toHaveURL(new RegExp(`/app/today/${vessels[0].id}$`));
    expect(control.targetTodayReads).toBe(0);
    control.denyTarget = false;
    control.wrongTenant = true;
    await expect(target).toBeEnabled();
    await Promise.all([page.waitForResponse(r => r.url().endsWith('/workspace/context/' + vessels[1].id) && r.status() === 200), target.click()]);
    await expect(context.getByRole('alert')).toContainText('The context service is unavailable or did not answer in time. Your current context is unchanged; retry.');
    await expect(page).toHaveURL(new RegExp(`/app/today/${vessels[0].id}$`));
    expect(control.targetTodayReads).toBe(0);
    control.wrongTenant = false;
    await expect(target).toBeEnabled();
    await target.focus();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(new RegExp(`/app/today/${vessels[1].id}$`));
    await expect(page.getByRole('region', { name: 'Current workspace context' })).toContainText('FICTIONAL Beta');
    expect(control.targetContextReads).toBeGreaterThanOrEqual(3);
    expect(control.writes).toBe(0);
});
test('S2 global context change preserves a dirty form until explicit discard', async ({ page }) => {
    const control = await mockShell(page);
    await page.goto(`/app/fleet/${vessels[0].id}`);
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByLabel('Name *', { exact: true }).fill('Unsaved operator draft');
    let context = await openChooser(page);
    await context.getByRole('button', { name: 'SYN-B · FICTIONAL Beta · Ship', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Discard the unsaved draft?', exact: true });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessels[0].id}$`));
    // DEV021-AC-06 / UX-038: Stay sends no switch request for the target context.
    expect(control.targetContextReads).toBe(0);
    await expect(page.getByLabel('Name *', { exact: true })).toHaveValue('Unsaved operator draft');
    context = page.getByRole('dialog', { name: 'Change vessel context', exact: true });
    await context.getByRole('button', { name: 'SYN-B · FICTIONAL Beta · Ship', exact: true }).click();
    await dialog.getByRole('button', { name: 'Discard draft', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessels[1].id}$`));
    await expect(page.getByRole('region', { name: 'Details', exact: true })).toContainText('FICTIONAL Beta');
    // After the explicit discard the destination re-verifies the new context server-side.
    await expect(page.getByRole('region', { name: 'Current workspace context' })).toContainText('FICTIONAL Beta');
    expect(control.targetContextReads).toBeGreaterThanOrEqual(1);
    expect(control.writes).toBe(0);
});

test('L17-AC-RTL: Arabic navigation indents from the inline start while retaining a dirty vessel form', async ({ page }) => {
    const control = await mockShell(page);
    await page.goto(`/app/today/${vessels[0].id}`);
    const selector = page.locator('.language-selector select');
    await selector.selectOption('ar');
    const back = page.locator('.today-card-toolbar [data-inline-navigation-icon]');
    await expect(back).toHaveCSS('transform', 'matrix(-1, 0, 0, -1, 0, 0)');
    await selector.selectOption('en');
    await expect(back).toHaveCSS('transform', 'none');
    await page.goto(`/app/fleet/${vessels[0].id}`);
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByLabel('Name *', { exact: true }).fill('SYNTHETIC retained RTL draft');
    // The field label is localized (17-locale i18n), so retention is tracked by the stable input id.
    const name = page.locator('#dir-name');
    await selector.selectOption('ar');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
    await expect(name).toHaveValue('SYNTHETIC retained RTL draft');
    await expect(page.getByLabel('الاسم *', { exact: true })).toHaveValue('SYNTHETIC retained RTL draft');
    const trigger = page.locator('.workspace-menu');
    if (await trigger.isVisible()) await trigger.click();
    // DESIGN-02: the sidebar is the only navigation; the area of the current page starts expanded and lists the fleet page.
    // In RTL the sidebar sits at the inline-start (right) edge and each entry starts its label at the inline start.
    const fleetItem = page.locator('#workspace-navigation [data-navigation-key="fleet"]').first();
    const area = page.locator('#workspace-navigation .app-nav__trigger[data-current="true"]');
    if (await area.getAttribute('aria-expanded') !== 'true') await area.click();
    await expect(fleetItem).toBeVisible();
    const inlineStart = () => fleetItem.evaluate(el => {
        const item = el.getBoundingClientRect(), label = el.querySelector('span')!.getBoundingClientRect();
        const nav = document.querySelector('#workspace-navigation')!.getBoundingClientRect();
        return { rtl: getComputedStyle(el).direction === 'rtl', labelGap: getComputedStyle(el).direction === 'rtl' ? item.right - label.right : label.left - item.left,
            navEdge: getComputedStyle(el).direction === 'rtl' ? innerWidth - nav.right : nav.left };
    });
    await expect.poll(inlineStart).toMatchObject({ rtl: true });
    let edge = await inlineStart();
    expect(Math.abs(edge.labelGap - 10), 'RTL label starts at the inline-start padding').toBeLessThanOrEqual(2);
    expect(Math.abs(edge.navEdge), 'RTL sidebar is anchored to the inline-start edge').toBeLessThanOrEqual(1);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    if (await trigger.isVisible()) await page.keyboard.press('Escape');
    await selector.selectOption('en');
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
    await expect(name).toHaveValue('SYNTHETIC retained RTL draft');
    if (await trigger.isVisible()) await trigger.click();
    await expect.poll(inlineStart).toMatchObject({ rtl: false });
    edge = await inlineStart();
    expect(Math.abs(edge.labelGap - 10), 'LTR label starts at the inline-start padding').toBeLessThanOrEqual(2);
    expect(Math.abs(edge.navEdge), 'LTR sidebar is anchored to the inline-start edge').toBeLessThanOrEqual(1);
    expect(control.writes).toBe(0);
});
test('S2 primary menu follows the selected role lens without granting full product search', async ({ page }) => {
    await mockShell(page);
    await page.goto(`/app/today/${vessels[0].id}`);
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    // DESIGN-02: the role view selector ("Work view") heads the sidebar, which a narrow screen opens as a drawer;
    // the sidebar lists the work areas and an area lists its pages.
    const trigger = page.getByRole('button', { name: 'Menu', exact: true });
    if (await trigger.isVisible())
        await trigger.click();
    await page.locator('summary').filter({ hasText: /^Work view$/ }).click();
    await page.getByRole('combobox', { name: 'Menu lens', exact: true }).selectOption(engineerRole);
    await expect(page.getByRole('button', { name: 'Search workspace', exact: true })).toHaveCount(0);
    const navigation = page.getByRole('navigation', { name: 'POSEIDON', exact: true })
        .or(page.getByRole('dialog', { name: 'POSEIDON', exact: true }));
    // DESIGN-02: the area of the current page starts expanded; expand it only when it is folded.
    const area = navigation.getByRole('button', { name: 'Technical area', exact: true });
    if (await area.getAttribute('aria-expanded') !== 'true') await area.click();
    await expect(area).toHaveAttribute('aria-expanded', 'true');
    await expect(navigation.getByRole('button', { name: 'Maintenance jobs', exact: true })).toBeVisible();
    await expect(navigation.getByRole('button', { name: 'Today area', exact: true })).toHaveCount(0);
    if (await trigger.isVisible()) {
        await page.keyboard.press('Escape');
        await expect(trigger).toBeFocused();
    }
    await page.keyboard.press('Control+k');
    await expect(page.getByRole('dialog', { name: 'Search workspace', exact: true })).toHaveCount(0);
});
test('existing vessel form actions align and remain keyboard accessible without horizontal overflow', async ({ page }, testInfo) => {
    await mockShell(page);
    await page.goto(`/app/fleet/${vessels[0].id}`);
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await expect(page.getByLabel('Name *', { exact: true })).toHaveValue(vessels[0].name);
    const actions = page.getByRole('group', { name: 'Form actions', exact: true });
    const cancel = actions.getByRole('button', { name: 'Cancel', exact: true });
    const save = actions.getByRole('button', { name: 'Save', exact: true });
    await expect(cancel).toBeVisible();
    await expect(save).toBeVisible();
    await cancel.focus();
    await page.keyboard.press('Tab');
    await expect(save).toBeFocused();
    const [cancelBox, saveBox, actionsBox] = await Promise.all([cancel.boundingBox(), save.boundingBox(), actions.boundingBox()]);
    expect(cancelBox).not.toBeNull();
    expect(saveBox).not.toBeNull();
    expect(actionsBox).not.toBeNull();
    const minimumControlHeight = testInfo.project.name === 'mobile-chromium' ? 44 : 40;
    expect(cancelBox!.height).toBeGreaterThanOrEqual(minimumControlHeight);
    expect(saveBox!.height).toBeGreaterThanOrEqual(minimumControlHeight);
    expect(Math.abs(cancelBox!.y - saveBox!.y)).toBeLessThanOrEqual(2);
    expect(Math.abs(cancelBox!.height - saveBox!.height)).toBeLessThanOrEqual(2);
    expect(saveBox!.x - (cancelBox!.x + cancelBox!.width)).toBeGreaterThanOrEqual(8);
    expect(saveBox!.x + saveBox!.width).toBeLessThanOrEqual(actionsBox!.x + actionsBox!.width + 1);
    const width = await page.evaluate(() => ({ content: document.documentElement.scrollWidth, viewport: document.documentElement.clientWidth }));
    expect(width.content).toBeLessThanOrEqual(width.viewport + 1);
    // Entire transport is synthetic; retain both viewport renders for visual
    // inspection at the bundle gate without capturing IdP or real-person data.
    await page.screenshot({ path: testInfo.outputPath('vessel-form-actions.png'), fullPage: true });
});
test('DEV-022 menu search and authorized search never name, count or match hidden entries', async ({ page }) => {
    const control = await mockShell(page, { search: true });
    await page.goto(`/app/today/${vessels[0].id}`);
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    const trigger = page.getByRole('button', { name: 'Menu', exact: true });
    if (await trigger.isVisible())
        await trigger.click();
    const navigation = page.getByRole('navigation', { name: 'POSEIDON', exact: true })
        .or(page.getByRole('dialog', { name: 'POSEIDON', exact: true }));
    // UAT2 menu v2: the rail shows only sections holding a projected page and never counts hidden entries. UAT4: the only
    // numbers on the rail are the server's pending-work badges (workspace/badges, not mocked here: a failed read shows none).
    await expect(navigation.getByRole('button', { name: 'Fleet area', exact: true })).toBeVisible();
    await expect(navigation.getByRole('button', { name: 'Compliance area', exact: true })).toHaveCount(0);
    for (const label of await navigation.locator('.enterprise-rail .enterprise-rail-label').allTextContents()) expect(label).not.toMatch(/\d/);
    await expect(navigation.locator('.enterprise-rail .enterprise-count-badge')).toHaveCount(0);
    if (await trigger.isVisible()) {
        await page.keyboard.press('Escape');
        await expect(trigger).toBeFocused();
    }
    // Ctrl+K replaces the old in-panel menu filter: authorized pages match, a hidden destination (audit) does not.
    await page.getByRole('button', { name: 'Search workspace', exact: true }).first().click();
    const dialog = page.getByRole('dialog', { name: 'Search workspace', exact: true });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('searchbox').fill('fle');
    await expect(dialog.getByRole('option', { name: /^Fleet overview/ })).toBeVisible();
    await dialog.getByRole('searchbox').fill('Action history');
    await expect(dialog.getByRole('option')).toHaveCount(0);
    await dialog.getByRole('searchbox').fill('audit');
    await dialog.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(dialog.getByText('No records found.')).toBeVisible();
    await expect(dialog.getByRole('link')).toHaveCount(0);
    // A hidden destination's display label is no different from a miss.
    await dialog.getByRole('searchbox').fill('Action history');
    await dialog.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(dialog.getByText('No records found.')).toBeVisible();
    await expect(dialog.getByRole('link')).toHaveCount(0);
    // An authorized destination is found by its TR label and shown with its localized label.
    await dialog.getByRole('searchbox').fill('FİLO');
    await dialog.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(dialog.getByRole('link', { name: 'Fleet', exact: true })).toBeVisible();
    await expect(dialog.getByRole('link')).toHaveCount(1);
    await dialog.getByRole('searchbox').fill('syn-a');
    await dialog.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(dialog.getByRole('link', { name: /SYN-A · FICTIONAL Alpha/ })).toBeVisible();
    await expect(dialog.getByRole('link', { name: /FICTIONAL Beta/ })).toHaveCount(0);
    // The browser sends no tenant, vessel, role or mode selector; scope is the server's.
    expect(control.searches.length).toBeGreaterThanOrEqual(2);
    for (const params of control.searches)
        expect([...params.keys()].sort()).toEqual(['limit', 'offset', 'q']);
    expect(control.writes).toBe(0);
});
test('DEV022-AC-11 a direct URL to an unprojected audit screen shows neither its name nor data', async ({ page }) => {
    const control = await mockShell(page);
    await page.goto('/app/audit');
    await page.getByRole("combobox", { name: /^(Dil seçin|Choose language)$/ }).selectOption("en");
    await expect(page.getByRole('alert').filter({ hasText: 'Audit permission is required.' })).toBeVisible();
    await expect(page.getByText('Action history', { exact: true })).toHaveCount(0);
    await expect(page.locator('[data-navigation-key="audit"]')).toHaveCount(0);
    expect(control.writes).toBe(0);
});
