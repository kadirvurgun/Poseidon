import { chooseLanguage } from '../register-specs/choose-language.ts';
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
    await chooseLanguage(page, "en");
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
    await chooseLanguage(page, "en");
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByLabel('Name (required)', { exact: true }).fill('Unsaved operator draft');
    let context = await openChooser(page);
    await context.getByRole('button', { name: 'SYN-B · FICTIONAL Beta · Ship', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Discard the unsaved draft?', exact: true });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/app/fleet/${vessels[0].id}$`));
    // DEV021-AC-06 / UX-038: Stay sends no switch request for the target context.
    expect(control.targetContextReads).toBe(0);
    await expect(page.getByLabel('Name (required)', { exact: true })).toHaveValue('Unsaved operator draft');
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
    await chooseLanguage(page, 'ar');
    const back = page.locator('.today-card-toolbar [data-inline-navigation-icon]');
    await expect(back).toHaveCSS('transform', 'matrix(-1, 0, 0, -1, 0, 0)');
    await chooseLanguage(page, 'en');
    await expect(back).toHaveCSS('transform', 'none');
    await page.goto(`/app/fleet/${vessels[0].id}`);
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByLabel('Name (required)', { exact: true }).fill('SYNTHETIC retained RTL draft');
    // The field label is localized (17-locale i18n), so retention is tracked by the stable input id.
    const name = page.locator('#dir-name');
    await chooseLanguage(page, 'ar');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
    await expect(name).toHaveValue('SYNTHETIC retained RTL draft');
    await expect(page.getByLabel('الاسم (إلزامي)', { exact: true })).toHaveValue('SYNTHETIC retained RTL draft');
    const trigger = page.locator('.workspace-menu');
    if (await trigger.isVisible()) await trigger.click();
    // DESIGN-02: the sidebar is the only navigation; the area of the current page starts expanded and lists the fleet page.
    // In RTL the sidebar sits at the inline-start (right) edge; each entry is its icon at the inline-start padding, then its label.
    const fleetItem = page.locator('#workspace-navigation [data-navigation-key="fleet"]').first();
    const area = page.locator('#workspace-navigation .app-nav__trigger[data-current="true"]');
    if (await area.getAttribute('aria-expanded') !== 'true') await area.click();
    await expect(fleetItem).toBeVisible();
    const inlineStart = () => fleetItem.evaluate(el => {
        const item = el.getBoundingClientRect(), icon = el.querySelector('svg')!.getBoundingClientRect(), label = el.querySelector('span')!.getBoundingClientRect();
        const nav = document.querySelector('#workspace-navigation')!.getBoundingClientRect(), style = getComputedStyle(el), rtl = style.direction === 'rtl';
        return { rtl, padding: parseFloat(style.paddingInlineStart), gap: parseFloat(style.columnGap), iconWidth: icon.width,
            iconInset: rtl ? item.right - icon.right : icon.left - item.left, labelGap: rtl ? icon.left - label.right : label.left - icon.right,
            navEdge: rtl ? innerWidth - nav.right : nav.left };
    });
    await expect.poll(inlineStart).toMatchObject({ rtl: true });
    let edge = await inlineStart();
    const expectStart = (direction: string) => {
        expect(edge.padding, `${direction} rows are indented`).toBeGreaterThanOrEqual(10);
        expect(edge.iconWidth, `${direction} rows show their icon`).toBeGreaterThan(0);
        expect(Math.abs(edge.iconInset - edge.padding), `${direction} icon starts at the inline-start padding`).toBeLessThanOrEqual(2);
        expect(edge.gap, `${direction} icon and label are set apart`).toBeGreaterThan(0);
        expect(Math.abs(edge.labelGap - edge.gap), `${direction} label starts directly after the icon`).toBeLessThanOrEqual(2);
    };
    expectStart('RTL');
    const rtlPadding = edge.padding;
    expect(Math.abs(edge.navEdge), 'RTL sidebar is anchored to the inline-start edge').toBeLessThanOrEqual(1);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    if (await trigger.isVisible()) await page.keyboard.press('Escape');
    await chooseLanguage(page, 'en');
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
    await expect(name).toHaveValue('SYNTHETIC retained RTL draft');
    if (await trigger.isVisible()) await trigger.click();
    await expect.poll(inlineStart).toMatchObject({ rtl: false });
    edge = await inlineStart();
    expectStart('LTR');
    expect(edge.padding, 'both directions use the same indent').toBe(rtlPadding);
    expect(Math.abs(edge.navEdge), 'LTR sidebar is anchored to the inline-start edge').toBeLessThanOrEqual(1);
    expect(control.writes).toBe(0);
});
test('S2 primary menu follows the selected role lens without granting full product search', async ({ page }) => {
    await mockShell(page);
    await page.goto(`/app/today/${vessels[0].id}`);
    await chooseLanguage(page, "en");
    // DESIGN-04: the role view selector ("Work view") is a section of the signed-in person's menu; the sidebar, which a narrow
    // screen opens as a drawer, lists the work areas and an area lists its pages.
    const trigger = page.getByRole('button', { name: 'Menu', exact: true });
    await expect(page.locator('#workspace-navigation').getByText('Work view', { exact: true })).toHaveCount(0);
    const userMenu = page.locator('.user-menu__trigger');
    await userMenu.click();
    await page.getByRole('combobox', { name: 'Menu lens', exact: true }).selectOption(engineerRole);
    await page.keyboard.press('Escape');
    await expect(userMenu).toHaveAttribute('aria-expanded', 'false');
    if (await trigger.isVisible())
        await trigger.click();
    await expect(page.getByRole('button', { name: 'Search workspace', exact: true })).toHaveCount(0);
    const navigation = page.getByRole('navigation', { name: 'POSEIDON', exact: true })
        .or(page.getByRole('dialog', { name: 'POSEIDON', exact: true }));
    // DESIGN-04: only the area of the current page starts unfolded; unfold this one when it is folded.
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
    await chooseLanguage(page, "en");
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await expect(page.getByLabel('Name (required)', { exact: true })).toHaveValue(vessels[0].name);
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
test('DESIGN-04 the sidebar is an accordion and the dashboards of Today are one authorized row with an overflow list', async ({ page }) => {
    const control = await mockShell(page);
    const dashboards = ['command-center', 'command-bridge', 'decision-center', 'executive-dashboard', 'master-dashboard', 'dpa-dashboard', 'crew-dashboard'];
    const items = ['today', ...dashboards, 'fleet', 'defects', 'user-admin', 'companies', 'ports'].map(key => ({ key, href: '/app/' + key }));
    await page.route('**/api/v1/workspace', route => route.fulfill({ json: { destinations: items, canSearch: false, canWriteRegulatory: false } }));
    await page.route('**/api/v1/workspace/lenses', route => route.fulfill({ json: { tenantId, actorId, vesselId: null, mode: 'Fleet', state: 'Missing', version: null, canSearch: false, lenses: [] } }));
    await page.goto('/app/today');
    await chooseLanguage(page, "en");
    const row = page.getByRole('navigation', { name: 'Dashboards', exact: true });
    const more = row.getByRole('button', { name: 'Other dashboards', exact: true });
    await expect(row.getByRole('link').first()).toHaveAttribute('aria-current', 'page');
    await more.click();
    // Exactly the projected dashboards: the row and the list together, nothing that the server did not project.
    expect((await row.getByRole('link').evaluateAll(links => links.map(link => link.getAttribute('href')))).sort()).toEqual(['today', ...dashboards].map(key => '/app/' + key).sort());
    const list = row.getByRole('list', { name: 'Other dashboards', exact: true });
    const box = (await list.boundingBox())!, width = page.viewportSize()!.width;
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(width);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await page.keyboard.press('Escape');
    await expect(list).toBeHidden();
    await expect(more).toBeFocused();
    const trigger = page.getByRole('button', { name: 'Menu', exact: true });
    if (await trigger.isVisible()) await trigger.click();
    const nav = page.locator('#workspace-navigation'), open = nav.locator('.app-nav__trigger[aria-expanded="true"]');
    await expect(nav.locator('.app-nav__leading [data-page]')).toHaveCount(1);
    await expect(nav.locator('.app-nav__leading [data-page="today"]')).toHaveAttribute('aria-current', 'page');
    await expect(open).toHaveCount(0);
    for (const area of ['fleet', 'technical', 'settings']) {
        await nav.locator(`[data-area="${area}"]`).click();
        await expect(open).toHaveCount(1);
        await expect(open).toHaveAttribute('data-area', area);
    }
    expect(control.writes).toBe(0);
});
for (const viewport of [{ width: 360, height: 740 }, { width: 390, height: 844 }, { width: 768, height: 1024 }, { width: 1024, height: 768 }])
    for (const locale of ['tr', 'ar'])
        test(`DESIGN-04 responsive menu at ${viewport.width} px (${locale}): no sideways scroll, one tab line, drawer accordion and focus return`, async ({ page }, info) => {
            const control = await mockShell(page);
            const items = ['today', 'command-center', 'command-bridge', 'decision-center', 'executive-dashboard', 'master-dashboard', 'dpa-dashboard', 'masters-command', 'mobile-task-center', 'safety-inbox', 'fleet', 'noon-report', 'defects', 'user-admin', 'companies', 'ports', 'poseidon-copilot']
                .map(key => ({ key, href: '/app/' + key }));
            await page.route('**/api/v1/workspace', route => route.fulfill({ json: { destinations: items, canSearch: true, canWriteRegulatory: false } }));
            await page.route('**/api/v1/workspace/lenses', route => route.fulfill({ json: { tenantId, actorId, vesselId: null, mode: 'Fleet', state: 'Missing', version: null, canSearch: true, lenses: [] } }));
            // A long company name must shorten rather than push the actions out of the bar.
            await page.route('**/api/v1/workspace/context', route => route.fulfill({ json: { tenantId, actorId, roleContext: { state: 'Missing', catalogVersion: null, roles: [] },
                company: { id: tenantId, code: 'SYN-CO', name: 'FICTIONAL Deniz Tasimaciligi ve Romorkor Isletmeciligi' }, vessel: null } }));
            await page.setViewportSize(viewport);
            await page.goto('/app/masters-command');
            const phone = viewport.width <= 640, userMenu = page.locator('.user-menu__trigger');
            await chooseLanguage(page, locale);
            await expect(page.locator('html')).toHaveAttribute('dir', locale === 'ar' ? 'rtl' : 'ltr');
            const fits = async (state: string) => expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth), state).toBeLessThanOrEqual(0);
            const touch = !!info.project.use.hasTouch;
            // Every named control lies inside the window; on touch layouts it offers at least 44 x 44 px.
            const reachable = async (selector: string) => {
                for (const box of await page.locator(selector).evaluateAll(nodes => nodes.filter(node => node.getClientRects().length).map(node => {
                    const r = node.getBoundingClientRect(); return { name: (node.getAttribute('aria-label') ?? node.textContent ?? '').trim(), left: r.left, right: r.right, width: r.width, height: r.height };
                }))) {
                    expect(box.left, box.name).toBeGreaterThanOrEqual(-0.5);
                    expect(box.right, box.name).toBeLessThanOrEqual(viewport.width + 0.5);
                    if (touch) { expect(box.height, box.name).toBeGreaterThanOrEqual(44); expect(box.width, box.name).toBeGreaterThanOrEqual(44); }
                }
            };
            await fits('page');
            await expect(page.locator('.user-menu__trigger')).toBeVisible();
            await reachable('.app-topbar :is(.workspace-menu, .user-menu__trigger, .enterprise-search-trigger, .context-summary-toggle, .menu-v2-copilot, .help-trigger, .notice-bell > button, select)');
            const bar = page.locator('.app-topbar'), tools = page.locator('.user-menu__panel');
            // One instance of language, page guide and Copilot at any width: in the bar, or on a phone in the person's menu.
            const language = page.locator('.enterprise-shell .language-selector select'), guide = page.locator('[aria-keyshortcuts="Shift+?"]'), copilot = page.locator('.app-topbar :is(.copilot-chat__toggle, .user-menu__item[aria-controls="copilot-drawer"])'); // UXF-01: the assistant opens as a side panel
            await expect(language).toHaveCount(1); await expect(guide).toHaveCount(1); await expect(copilot).toHaveCount(1);
            if (phone) {
                const height = (await bar.boundingBox())!.height;
                expect(height).toBeGreaterThanOrEqual(48);
                expect(height, 'one-row phone bar').toBeLessThanOrEqual(56);
                const tops = await page.locator('.app-topbar :is(.workspace-menu, .app-topbar__brand, .enterprise-search-trigger, .context-summary-toggle, .notice-bell > button, .user-menu__trigger)')
                    .evaluateAll(nodes => nodes.map(node => { const r = node.getBoundingClientRect(); return Math.round(r.top + r.height / 2); }));
                expect(tops.length).toBe(6);
                expect(Math.max(...tops) - Math.min(...tops), 'all controls in one row').toBeLessThanOrEqual(2);
                for (const control of [language, guide, copilot]) await expect(control).toBeHidden();
                // Keyboard: the menu opens with Enter and Tab reaches each of them.
                await userMenu.focus(); await page.keyboard.press('Enter');
                for (const control of [language, guide, copilot]) await expect(control).toBeVisible();
                const reached = new Set<string>();
                for (let step = 0; step < 12; step++) {
                    await page.keyboard.press('Tab');
                    reached.add(await page.evaluate(() => { const node = document.activeElement!; return node.matches('.language-selector select') ? 'language' : node.matches('[aria-keyshortcuts="Shift+?"]') ? 'guide' : node.matches('.copilot-chat__toggle, .user-menu__item[aria-controls="copilot-drawer"]') ? 'copilot' : ''; }));
                }
                expect([...reached].filter(Boolean).sort()).toEqual(['copilot', 'guide', 'language']);
                await reachable('.user-menu__panel :is(a, button, select, summary)');
                await fits('user menu');
                if (await tools.isHidden()) await userMenu.click();
                await guide.click();
                const panel = page.getByRole('dialog');
                await expect(panel).toBeVisible();
                await page.keyboard.press('Escape');
                await expect(panel).toHaveCount(0);
                await expect(userMenu).toBeFocused();
                // The connection state is a dot in the bar and words in the opened context.
                await page.locator('.context-summary-toggle').click();
                await expect(page.locator('.context-details .context-state')).toBeVisible();
                await reachable('.context-details button');
                await fits('context');
                await page.locator('.context-summary-toggle').click();
            } else {
                for (const control of [language, guide, copilot]) await expect(control).toBeVisible();
                await expect(tools).toBeHidden();
            }
            // The dashboards stay on one line with the open one among them; the rest is in the overflow list, inside the window.
            await expect(page.locator('.today-tabs__row a[aria-current="page"]')).toHaveAttribute('data-navigation-key', 'masters-command');
            await page.locator('.today-tabs__trigger').click();
            expect(new Set(await page.locator('.today-tabs__row a, .today-tabs__trigger').evaluateAll(nodes => nodes.map(node => Math.round(node.getBoundingClientRect().top)))).size).toBe(1);
            await reachable('.today-tabs :is(a, button)');
            await fits('overflow list');
            await page.keyboard.press('Escape');
            const menu = page.locator('.workspace-menu'), nav = page.locator('#workspace-navigation'), drawer = viewport.width <= 900;
            await expect(menu).toBeVisible({ visible: drawer });
            if (drawer) await menu.click();
            for (const area of ['settings', 'operations']) {
                await nav.locator(`[data-area="${area}"]`).click();
                await expect(nav.locator('.app-nav__trigger[aria-expanded="true"]')).toHaveCount(1);
            }
            await reachable('#workspace-navigation :is(.app-nav__trigger, .enterprise-nav-item, .app-nav__group, .enterprise-help-center-link)');
            expect(await nav.locator('.app-nav__label, .enterprise-nav-item > span').evaluateAll(nodes => nodes.filter(node => node.clientWidth > 1 && node.scrollWidth > node.clientWidth + 1).map(node => node.textContent)), 'no shortened menu label').toEqual([]);
            await fits('menu');
            await nav.locator('[data-page="noon"]').click();
            await expect(page).toHaveURL(/\/app\/noon-report/);
            if (drawer) { await expect(nav).not.toHaveClass(/is-open/); await expect(menu).toBeFocused(); }
            await fits('after navigation');
            expect(control.writes).toBe(0);
        });
for (const locale of ['tr', 'ar'])
    test(`DESIGN-04 long sidebar names wrap inside their row and the page info button fits the window (${locale})`, async ({ page }, info) => {
        await mockShell(page);
        const items = ['today', 'arrival-readiness', 'departure-signoff', 'port-activity-sof', 'tenant-configuration', 'integration-hub'].map(key => ({ key, href: '/app/' + key }));
        await page.route('**/api/v1/workspace', route => route.fulfill({ json: { destinations: items, canSearch: false, canWriteRegulatory: false } }));
        await page.route('**/api/v1/workspace/lenses', route => route.fulfill({ json: { tenantId, actorId, vesselId: null, mode: 'Fleet', state: 'Missing', version: null, canSearch: false, lenses: [] } }));
        await page.addInitScript(value => localStorage.setItem('poseidon.locale', value), locale);
        await page.goto('/app/departure-readiness');
        await expect(page.locator('html')).toHaveAttribute('dir', locale === 'ar' ? 'rtl' : 'ltr');
        const help = page.locator('.page-header-help button');
        const size = (await help.boundingBox())!;
        // 44 px on touch; on desktop the small icon does not raise the title row.
        if (info.project.use.hasTouch) { expect(size.width).toBeGreaterThanOrEqual(44); expect(size.height).toBeGreaterThanOrEqual(44); }
        expect((await page.locator('.enterprise-page-header').boundingBox())!.height).toBeLessThanOrEqual(40);
        await help.click();
        const panel = (await page.locator('.page-header-help .pattern-popover__panel').boundingBox())!;
        expect(panel.x).toBeGreaterThanOrEqual(0);
        expect(panel.x + panel.width).toBeLessThanOrEqual(page.viewportSize()!.width);
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await page.keyboard.press('Escape');
        await expect(help).toBeFocused();
        const trigger = page.locator('.workspace-menu');
        if (await trigger.isVisible()) await trigger.click();
        const inside = () => page.locator('#workspace-navigation :is(.app-nav__view, .enterprise-nav-item)').evaluateAll(rows => rows.filter(row => row.getClientRects().length).map(row => {
            const range = document.createRange(); range.selectNodeContents(row);
            const text = range.getBoundingClientRect(), box = row.getBoundingClientRect();
            return { name: row.textContent, fits: text.left >= box.left && text.right <= box.right && text.top >= box.top && text.bottom <= box.bottom && row.scrollWidth <= row.clientWidth + 1 };
        }));
        await expect(page.locator('.app-nav__view[aria-current="page"]')).toHaveAttribute('data-navigation-key', 'departure-signoff');
        for (const row of await inside()) expect(row).toMatchObject({ fits: true });
        await page.locator('#workspace-navigation [data-area="settings"]').click();
        for (const row of await inside()) expect(row).toMatchObject({ fits: true });
    });
// PO 16.12.2026: the grouped views of a page (nine on the requirement library) take one line at every width; the open one is always on it.
for (const locale of ['tr', 'en', 'ar'])
    test(`the views of a page stay on one line and the rest open from one button (${locale})`, async ({ page }, info) => {
        await mockShell(page);
        const touch = !!info.project.use.hasTouch;
        const keys = ['requirement-master', 'ism-requirements', 'ism-atomic', 'ism-complete-map', 'solas-control', 'solas-chapters', 'stcw-control', 'mlc-control', 'marpol-control'];
        await page.route('**/api/v1/workspace', route => route.fulfill({ json: { destinations: keys.map(key => ({ key, href: '/app/' + key })), canSearch: false, canWriteRegulatory: false } }));
        await page.route('**/api/v1/workspace/lenses', route => route.fulfill({ json: { tenantId, actorId, vesselId: null, mode: 'Fleet', state: 'Missing', version: null, canSearch: false, lenses: [] } }));
        await page.addInitScript(value => localStorage.setItem('poseidon.locale', value), locale);
        const line = page.locator('.page-chips'), more = line.locator('.page-chips__trigger'), list = line.locator('.page-chips__list');
        for (const width of touch ? [390, 768] : [390, 768, 1024, 1440]) {
            await page.setViewportSize({ width, height: 900 });
            for (const open of [keys[0], keys[8]]) {
                await page.goto('/app/' + open);
                await expect(page.locator('html')).toHaveAttribute('dir', locale === 'ar' ? 'rtl' : 'ltr');
                await expect(line.locator('.page-chips__row a[aria-current="page"]')).toHaveAttribute('data-navigation-key', open);
                await expect(line.locator('.page-chips__row a[aria-current="page"]')).toBeInViewport({ ratio: 1 });
                const parts = await line.locator('.page-chips__row a, .page-chips__trigger').evaluateAll(nodes => nodes.map(node => { const box = node.getBoundingClientRect(); return { top: Math.round(box.top), height: box.height, left: box.left, right: box.right }; }));
                expect(new Set(parts.map(part => part.top)).size, `${width} px ${open}`).toBe(1);
                for (const part of parts) { expect(part.left).toBeGreaterThanOrEqual(0); expect(part.right).toBeLessThanOrEqual(width); if (touch) expect(part.height).toBeGreaterThanOrEqual(44); }
                expect((await line.boundingBox())!.height).toBeLessThanOrEqual(touch ? 46 : 34);
                // By keyboard: the button opens the list, every view is there once, Escape gives the focus back.
                await more.focus();
                await page.keyboard.press('Enter');
                await expect(list).toBeVisible();
                expect((await line.locator('a').evaluateAll(nodes => nodes.map(node => node.getAttribute('data-navigation-key')))).sort()).toEqual([...keys].sort());
                const box = (await list.boundingBox())!;
                expect(box.x).toBeGreaterThanOrEqual(0); expect(box.x + box.width).toBeLessThanOrEqual(width);
                if (touch) for (const link of await list.locator('a').all()) expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(44);
                expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
                await page.keyboard.press('Tab');
                await expect(list.locator('a').first()).toBeFocused();
                await page.keyboard.press('Escape');
                await expect(list).toBeHidden(); await expect(more).toBeFocused();
            }
        }
        await more.click();
        const target = list.locator('a').first(), key = (await target.getAttribute('data-navigation-key'))!;
        await target.click();
        await expect(page).toHaveURL(new RegExp(`/app/${key}`));
    });
test('DEV-022 menu search and authorized search never name, count or match hidden entries', async ({ page }) => {
    const control = await mockShell(page, { search: true });
    await page.goto(`/app/today/${vessels[0].id}`);
    await chooseLanguage(page, "en");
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
    await chooseLanguage(page, "en");
    await expect(page.getByRole('alert').filter({ hasText: 'Audit permission is required.' })).toBeVisible();
    await expect(page.getByText('Action history', { exact: true })).toHaveCount(0);
    await expect(page.locator('[data-navigation-key="audit"]')).toHaveCount(0);
    expect(control.writes).toBe(0);
});
