import { expect, test, type Page } from '@playwright/test';
import { dailyActor, dailyCapsFixture, dailyPageFixture } from '../../../frontend/src/product/daily-test-fixtures';
import { shipOpsCapsFixture } from '../../../frontend/src/product/ship-operation-test-fixtures';
import { controlKinds, outcomes } from '../../../frontend/src/product/cargo-records-api';
import { emptyTugInputs, tugRequestSource } from '../../../frontend/src/product/tug-api';
import { fuelLedgerFixture } from '../../../frontend/src/product/ship-operations-ledger-test-fixtures';
import { checklistFixture, surveyCapsFixture, surveyChecklistId } from '../../../frontend/src/product/survey-test-fixtures';

// DESIGN-06, groups B and E: the form of each screen keeps the shared layout. All data is FICTIONAL and mocked.
const tenant = '10000000-0000-4000-8000-000000000098', source = '10000000-0000-4000-8000-000000000001';
const fleet = (id: string) => [{ id, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', canWrite: true, status: 'Active' }];
const daily = dailyPageFixture('Noon').items, dailyVessel = dailyCapsFixture('Noon').vesselId, opsVessel = shipOpsCapsFixture('Fuel').vesselId, surveyVessel = checklistFixture().vesselId;
const page0 = (items: unknown[] = []) => ({ items, offset: 0, limit: 25, hasMore: false });
const dashboard = (screenId: string, ...sections: string[]) => ({ contractVersion: 'command-dashboard.v1', screenId, scope: 'VESSEL_REQUIRED', asOf: '2026-12-04T08:00:00Z', vesselId: opsVessel, vessels: [{ id: opsVessel, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship' }],
    context: [], openTasks: { value: 0, partial: false }, indicators: [], queue: [], links: [], canSearch: false,
    sections: sections.map(key => ({ key, group: 'OPERATIONS', kind: 'RECORD', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1, total: 0, partial: false, coverage: null, rows: [] })) });
type Screen = { name: string; path: string; ready: string; start?: string | RegExp; panel?: true; replies: (path: string) => unknown };
const press = async (page: Page, name?: string | RegExp) => { if (name) await page.getByRole('button', { name, exact: typeof name === 'string' }).first().click(); };

const screens: Screen[] = [
    { name: 'fuel record', path: `/app/fuel-bunker-log/${opsVessel}`, ready: 'form.form-sheet', start: 'New', replies: path =>
        path.endsWith('/capabilities') ? shipOpsCapsFixture('Fuel') : path.endsWith('/ledger') ? fuelLedgerFixture()
            : path === 'fuel-bunker-logs' ? { ...page0(), canWrite: true, sourceVersion: shipOpsCapsFixture('Fuel').sourceVersion, offline: shipOpsCapsFixture('Fuel').offline, fleet: fleet(opsVessel), coverage: [] } : null },
    { name: 'noon report', path: `/app/noon-report/${dailyVessel}`, ready: 'form.form-sheet', start: 'New', replies: path =>
        path.endsWith('/capabilities') ? dailyCapsFixture('Noon') : path.endsWith('/fleet') ? { items: daily, truncated: false, canWrite: true, fleet: fleet(dailyVessel), coverage: [] } : path === 'noon-reports' ? dailyPageFixture('Noon') : null },
    { name: 'source draft', path: `/app/sources/${source}#edit`, ready: 'form.form-sheet', replies: path => {
        const current = { id: source, kind: 'Source', revision: 1, savedAt: '2026-11-01T00:00:00Z', provenance: 'DeclaredUnverified', hash: 'A'.repeat(64), sourceId: null, sourceRevision: null, lifecycle: 'DRAFT',
            content: Object.fromEntries(['title', 'authority', 'locator', 'instrument', 'amendment', 'effectiveDate', 'declaration', 'observedAt'].map(key => [key, { state: 'Missing', value: null }])) };
        return path.endsWith('/history') ? page0([current]) : path.endsWith(source) ? { version: 19, canEdit: true, current } : null;
    } },
    { name: 'fleet group', path: '/app/fleet-groups/new', ready: 'form.form-sheet', replies: path => path === 'fleet-groups' ? { items: [], offset: 0, limit: 25, total: 0 } : null },
    { name: 'pre-survey checklist', path: `/app/pre-survey-checklist/${surveyVessel}?id=${surveyChecklistId}&mode=edit`, ready: 'form.form-sheet', replies: path =>
        path.endsWith('/capabilities') ? surveyCapsFixture() : path.endsWith(surveyChecklistId) ? checklistFixture() : path.endsWith('/history') ? page0() : null },
    { name: 'cyber system', path: `/app/cyber-control?vessel=${opsVessel}`, ready: 'form.form-sheet', start: 'New system', panel: true, replies: path =>
        path === 'command-dashboards/cyber-control' ? dashboard('cyber-control', 'cyber_assets', 'cyber_controls', 'cyber_restores') : path.endsWith('cyber-assets') ? { vesselId: opsVessel, items: [], truncated: false, equipmentState: 'AVAILABLE', equipment: [], canWrite: true }
            : path.endsWith('cyber-controls') ? { vesselId: opsVessel, items: [], truncated: false, assets: [], evidenceState: 'AVAILABLE', evidence: [], canWrite: true, canReview: true, required: null }
                : path.endsWith('cyber-restore-tests') ? { vesselId: opsVessel, items: [], truncated: false, assets: [], required: null, canWrite: true, canReview: true } : null },
    { name: 'cargo file', path: `/app/imdg-control?vessel=${opsVessel}&record=new`, ready: 'form.form-sheet', replies: path => path === 'command-dashboards/imdg-control' ? dashboard('imdg-control', 'cargo_packaged')
        : path.endsWith('cargo-cases') ? { vesselId: opsVessel, items: [], truncated: false, voyages: [], documents: [], rights: { details: true, logistics: true, write: true, submit: true, observe: true, verifyClassification: true, reviewObservation: true,
            verifyRetraction: true, confirmClassification: false, acceptPass: false, acceptNotApplicable: false }, missingSources: ['SEGREGATION_SOURCE_MISSING'], rule: null, requiredPapers: [],
            outcomes: controlKinds.map(kind => ({ kind, outcomes: ['SEGREGATION', 'MARKING', 'COMPATIBILITY'].includes(kind) ? outcomes(kind).filter(o => o !== 'NOT_APPLICABLE') : ['UNKNOWN'] })) } : null },
    { name: 'voyage', path: `/app/voyage-live?vessel=${opsVessel}&record=new`, ready: 'form.form-sheet', replies: path => path === 'command-dashboards/voyage-live' ? dashboard('voyage-live', 'voyage')
        : path.endsWith('/voyages') ? { vesselId: opsVessel, items: [], truncated: false, canWrite: true, livePosition: 'NOT_CONFIGURED', closureRule: null } : null },
    { name: 'tug request', path: `/app/tug-job-intake?vessel=${opsVessel}`, ready: 'form.form-sheet', replies: path => path.includes('tug-command') ? { vessel: { id: opsVessel, code: 'FICT-T', name: 'FICTIONAL tug' }, mode: 'Tug', crossMode: false, roleReferences: null,
        roleLens: { roleState: 'Missing', roleCatalogVersion: null, roles: [], lensState: 'Missing', lensVersion: null, lenses: [] }, shipModeDestinations: [], canWrite: true, owners: [], jobTypes: ['Harbour Towage'], priorities: ['Normal', 'High'], requestSources: ['Customer'],
        tugType: 'Unavailable', tugTypeContext: null, tugTypeOptions: [], tugTypePolicyVersion: null, bollardPull: { value: '45.01', version: 7, provenance: 'LegacyMeasurementUnverified', freshness: 'Unknown', observedAt: null, source: 'TugProfile' }, equipment: null,
        equipmentCoverage: 'Unavailable', readiness: 'Unknown', reason: 'VerifiedMeasurementCertificateCrewAndAssignmentAdaptersUnavailable' }
        : path.startsWith('tug-job') ? { id: source, vesselId: opsVessel, jobNumber: 'RMK-2026-0001', revision: 1, version: 8, inputs: emptyTugInputs(), provenance: 'UserDeclaredUnverified', savedAt: '2026-11-01T00:00:00Z', missing: ['requested_start'], replayed: false, sourceVersion: tugRequestSource, state: 'Draft' } : null },
];

async function openScreen(page: Page, screen: Screen, locale = 'en') {
    await page.addInitScript(value => localStorage.setItem('poseidon.locale', value), locale);
    await page.route('**/api/v1/**', async route => {
        const path = new URL(route.request().url()).pathname.slice('/api/v1/'.length);
        const own = route.request().method() === 'GET' ? screen.replies(path) : null;
        if (own) await route.fulfill({ json: own });
        else if (path === 'auth/session') await route.fulfill({ json: { authenticated: true, setupRequired: false, tenantId: tenant, actorId: dailyActor, tenantName: 'FICTIONAL workspace', displayName: 'FICTIONAL user', accountName: 'fictional', canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, csrfToken: 'fictional-only' } });
        else if (path === 'workspace') await route.fulfill({ json: { destinations: [], areas: [], canSearch: false, canWriteRegulatory: true } });
        else if (/^vessels\/[0-9a-f-]+$/.test(path)) await route.fulfill({ json: { id: path.slice(8), companyId: tenant, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', status: 'Active', version: 1, canEdit: true } });
        else if (route.request().method() !== 'GET') await route.fulfill({ status: 422, json: { code: 'validation_failed' } });
        else { if (process.env.POSEIDON_SHOTS) console.log('unmocked', screen.name, path); await route.fulfill({ status: 404, json: { code: 'resource_not_found' } }); }
    });
    await page.goto(screen.path);
    if (locale === 'en') await press(page, screen.start);
    await expect(page.locator(screen.ready).first()).toBeVisible();
}

for (const screen of screens) for (const width of [390, 768, 1024, 1440]) {
    test(`${screen.name} form at ${width} px keeps its fields and its bar on the screen`, async ({ page }, info) => {
        test.skip(info.project.name !== 'chromium' && width !== 390, 'one touch size is enough');
        await page.setViewportSize({ width, height: 900 });
        await openScreen(page, screen);
        const shots = process.env.POSEIDON_SHOTS, file = `${shots}/${screen.name.replace(/\W/g, '-')}-${width}`;
        if (shots) { await page.screenshot({ path: `${file}.png` }); await page.screenshot({ path: `${file}-full.png`, fullPage: true }); }
        const form = page.locator(screen.ready).first();
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
        expect((await form.boundingBox())!.width).toBeLessThanOrEqual(1120);
        // Counted by where the fields start: a fieldset does not report the columns that it was laid out with. A display:contents wrapper (the TR/EN pair of UXF-02)
        // lays its own fields out in the grid, so they are counted.
        const counts = await form.locator('.form-grid').evaluateAll(grids => grids.filter(g => g.getClientRects().length > 0).map(g =>
            new Set([...g.children].flatMap(x => getComputedStyle(x).display === 'contents' ? [...x.children] : [x]).filter(x => x.matches('.enterprise-form-field, .form-field, .fact-field')).map(x => Math.round(x.getBoundingClientRect().left))).size));
        expect(counts.length).toBeGreaterThan(0);
        // A form in the side panel follows the width of the panel: one column beside the list, two where the panel stands under it.
        if (width === 390 || screen.panel && width > 900) expect(Math.max(...counts)).toBe(1); else expect(Math.max(...counts)).toBeGreaterThanOrEqual(2);
        const bar = form.locator('.record-form-actions--sticky');
        // The panel opens in view; its bar stands at the end of the panel.
        if (screen.panel) { await expect(page.locator('.detail-drawer__title')).toBeInViewport(); await bar.scrollIntoViewIfNeeded(); }
        await expect(bar.getByRole('button', { name: 'Cancel', exact: true })).toBeInViewport({ ratio: 1 });
        await expect(bar.getByRole('button', { name: /^Save/ })).toBeInViewport({ ratio: 1 });
    });
}

test('the planned departure and the planned arrival of a voyage stand in one row from two columns on', async ({ page }) => {
    await openScreen(page, screens.find(x => x.name === 'voyage')!);
    for (const width of [768, 1024, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        const [departure, arrival] = [(await page.getByLabel(/^Planned departure/).boundingBox())!, (await page.getByLabel(/^Planned arrival/).boundingBox())!];
        expect(Math.abs(departure.y - arrival.y)).toBeLessThanOrEqual(1);
        expect(arrival.x).toBeGreaterThan(departure.x + departure.width);
    }
});

test('a refused save of a new record leads to the fields, and the typed values stay', async ({ page }) => {
    await page.setViewportSize({ width: 1024, height: 900 });
    await openScreen(page, screens.find(x => x.name === 'fleet group')!);
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.locator('#cf-code')).toBeFocused();
    await expect(page.locator('#cf-code')).toHaveAttribute('aria-invalid', 'true');
    if (process.env.POSEIDON_SHOTS) await page.screenshot({ path: `${process.env.POSEIDON_SHOTS}/error-fleet-group.png` });
    await page.locator('#cf-code').fill('FICT-1');
    await page.locator('#cf-name').fill('FICTIONAL group');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.locator('main').getByRole('alert').first()).toBeVisible();
    await expect(page.locator('#cf-name')).toHaveValue('FICTIONAL group');
});

test('a source draft is left only after the question when it has unsaved values', async ({ page }) => {
    await openScreen(page, screens.find(x => x.name === 'source draft')!);
    await page.getByLabel('Title · State', { exact: true }).selectOption('Known');
    await page.getByLabel('Title', { exact: true }).fill('FICTIONAL source');
    await page.getByRole('button', { name: 'Cancel', exact: true }).click();
    const ask = page.locator('dialog[open]');
    await expect(ask).toBeVisible();
    await ask.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page.getByLabel('Title', { exact: true })).toHaveValue('FICTIONAL source');
});

for (const width of [390, 768, 1024, 1440]) test(`a step on the saved record waits for unsaved edits, and an untouched form warns about nothing, at ${width} px`, async ({ page }, info) => {
    test.skip(info.project.name !== 'chromium' && width !== 390, 'one touch size is enough');
    await page.setViewportSize({ width, height: 900 });
    const base = screens.find(x => x.name === 'pre-survey checklist')!, sent: string[] = [];
    page.on('request', request => { if (request.method() !== 'GET') sent.push(request.url()); });
    const answered = { ...checklistFixture().items[0], answer: 'READY' as const };
    await openScreen(page, { ...base, replies: path => path.endsWith('/capabilities') ? { ...surveyCapsFixture(), canVerify: true } : path.endsWith(surveyChecklistId) ? checklistFixture({ canVerify: true, items: [answered] }) : base.replies(path) });
    const bar = page.locator('.record-form-actions--sticky'), save = bar.getByRole('button', { name: 'Save', exact: true }), step = bar.getByRole('button', { name: 'Record verification', exact: true });
    await expect(page.getByText(/^Fix \d+ field/)).toHaveCount(0);
    await expect(step).toBeEnabled();
    await step.click();
    await expect(page.locator('.form-error-summary')).toBeFocused();
    if (process.env.POSEIDON_SHOTS) await page.screenshot({ path: `${process.env.POSEIDON_SHOTS}/step-error-${width}.png` });
    await page.getByLabel(/^Planned location/).first().fill('FICTIONAL berth');
    await expect(step).toHaveAttribute('aria-disabled', 'true');
    await expect(step).toHaveAccessibleDescription('Save the draft first');
    await expect(bar.getByText('Save the draft first')).toBeInViewport({ ratio: 1 });
    await step.focus();
    await expect(step).toBeFocused();
    await page.keyboard.press('Enter');
    if (process.env.POSEIDON_SHOTS) await page.screenshot({ path: `${process.env.POSEIDON_SHOTS}/step-held-${width}.png` });
    await expect(save).toBeInViewport({ ratio: 1 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    expect(sent).toEqual([]);
});
