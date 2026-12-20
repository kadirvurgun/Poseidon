import { expect, test, type Page } from '@playwright/test';
import { downtimeCapsFixture, downtimeVessel } from '../../../frontend/src/product/downtime-test-fixtures';
import { riskActor, riskTenant, riskVessel } from '../../../frontend/src/product/risk-test-fixtures';
import { techVessel } from '../../../frontend/src/product/technical-records-test-fixtures';

// DESIGN-06, groups C and D: the create form of each screen keeps the shared layout, its bar and its question on leaving. All data is FICTIONAL and mocked.
type Screen = { name: string; path: string; vessel: string; first: string; cancel: string; replies: (path: string) => unknown };
const options = { vesselId: techVessel, canWrite: true, canApprove: false, canVerifyIsolation: false, canRecordGas: false, canClose: false, workTypeRule: 'APPROVED', workTypes: [{ code: 'HOT_WORK', label: 'FICTIONAL hot work' }],
    riskAssessments: [], people: [], gasLimits: null, sourceVersion: '50.01-Rev3', equipment: [], equipmentReadable: true, simopsRights: [] };
const screens: Screen[] = [
    { name: 'service report', path: `/app/service-engineer-report/${techVessel}?new=1`, vessel: techVessel, first: '#service-report-no', cancel: 'Cancel', replies: path =>
        path === 'service-reports/capabilities' ? { vesselId: techVessel, canRead: true, canWrite: true, canVerify: false, canLinkWorkOrder: false, canLinkDefect: false, canAttachEvidence: false, measurementResults: [] }
            : path.startsWith('equipment-hierarchy/') ? { complete: true, canWrite: false, canReadHistory: false, items: [] } : null },
    { name: 'permit application', path: `/app/ptw-application?vessel=${techVessel}`, vessel: techVessel, first: '#ptw-permit_no', cancel: 'Cancel', replies: path => path === 'hse/permits/options' ? options
        : path === 'hse/permits' ? { items: [], offset: 0, limit: 25, hasMore: false, stages: [], workTypes: options.workTypes, vessels: [{ id: techVessel, code: 'FICT-A', name: 'FICTIONAL SHIP A', canWrite: true, status: 'Active' }], coverage: [], evaluatedAt: '2026-12-05T08:00:00Z' } : null },
    { name: 'risk assessment', path: `/app/risk-assessment/${riskVessel}?new=1`, vessel: riskVessel, first: '#risk-no', cancel: 'Cancel', replies: path =>
        path === 'hse/risk-assessments/capabilities' ? { vesselId: riskVessel, canRead: true, canWrite: true, canApprove: true, canAcknowledge: false, methodConfigured: false, publishedMethods: [], linkKinds: [], workTypes: [], sourceVersion: 'synthetic' }
            : path === 'hse/risk-methods' ? { items: [], canWrite: false, canPublish: false }
                : path === 'hse/risk-assessments' ? { items: [], offset: 0, limit: 25, hasMore: false, canWrite: true, vessels: [{ id: riskVessel, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', status: 'Active', canWrite: true }], coverage: [] } : null },
    { name: 'downtime', path: `/app/operational-downtime/${downtimeVessel}?new=1`, vessel: downtimeVessel, first: '#downtime-form-cause', cancel: 'Cancel', replies: path => path === 'operational-downtime/capabilities' ? downtimeCapsFixture() : null },
];

async function open(page: Page, screen: Screen, locale = 'en') {
    await page.addInitScript(value => localStorage.setItem('poseidon.locale', value), locale);
    await page.route('**/api/v1/**', async route => {
        const path = new URL(route.request().url()).pathname.slice('/api/v1/'.length), own = route.request().method() === 'GET' ? screen.replies(path) : null;
        if (own) await route.fulfill({ json: own });
        else if (path === 'auth/session') await route.fulfill({ json: { authenticated: true, setupRequired: false, tenantId: riskTenant, actorId: riskActor, tenantName: 'FICTIONAL workspace', displayName: 'FICTIONAL user', accountName: 'fictional@synthetic.invalid',
            canRead: true, canReadCompanies: true, canCreate: true, canSearch: true, csrfToken: 'synthetic-csrf' } });
        else if (path === 'workspace') await route.fulfill({ json: { destinations: [], areas: [], canSearch: false, canWriteRegulatory: true } });
        else if (path === 'vessels' || path === `vessels/${screen.vessel}`) { const ship = { id: screen.vessel, companyId: riskTenant, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', status: 'Active', version: 1, canEdit: true };
            await route.fulfill({ json: path === 'vessels' ? { items: [ship], offset: 0, limit: 25, hasMore: false } : ship }); }
        else if (route.request().method() !== 'GET') await route.fulfill({ status: 422, json: { code: 'validation_failed' } });
        else { if (process.env.POSEIDON_SHOTS) console.log('unmocked', screen.name, path); await route.fulfill({ status: 404, json: { code: 'resource_not_found' } }); }
    });
    await page.goto(screen.path);
    await expect(page.locator(screen.first)).toBeVisible();
}
const shot = async (page: Page, name: string) => { if (process.env.POSEIDON_SHOTS) await page.screenshot({ path: `${process.env.POSEIDON_SHOTS}/${name.replace(/\W/g, '-')}.png` }); };

for (const screen of screens) {
    for (const width of [390, 768, 1024, 1440]) test(`${screen.name} form at ${width} px keeps its fields and its bar on the screen`, async ({ page }, info) => {
        test.skip(info.project.name !== 'chromium' && width !== 390, 'one touch size is enough');
        await page.setViewportSize({ width, height: 900 });
        await open(page, screen);
        await shot(page, `${screen.name}-${info.project.name}-${width}`);
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
        const form = page.locator(`.form-sheet:has(${screen.first})`), bar = form.locator('.record-form-actions--sticky');
        const counts = await form.locator('.form-grid').evaluateAll(grids => grids.filter(g => g.getClientRects().length > 0).map(g =>
            new Set([...g.children].filter(x => x.matches('.enterprise-form-field, .form-field, .fact-field, .risk-field')).map(x => Math.round(x.getBoundingClientRect().left))).size));
        if (width === 390) expect(Math.max(...counts)).toBe(1); else expect(Math.max(...counts)).toBeGreaterThanOrEqual(2);
        await expect(bar.getByRole('button', { name: screen.cancel, exact: true })).toBeInViewport({ ratio: 1 });
        await expect(bar.getByRole('button', { name: /^Save/ })).toBeInViewport({ ratio: 1 });
        if (info.project.name !== 'chromium') for (const box of await form.locator(':is(button, select, textarea, input:not([type=checkbox], [type=radio]))').all()) if (await box.isVisible()) expect((await box.boundingBox())!.height).toBeGreaterThanOrEqual(43.5);
    });

    test(`${screen.name}: typed values stay after a refused save and are left only after the question`, async ({ page }) => {
        await page.setViewportSize({ width: 1024, height: 900 });
        await open(page, screen);
        await page.locator(screen.first).fill('FICTIONAL-1');
        await page.getByRole('button', { name: 'Save draft', exact: true }).click();
        await expect(page.locator('main').getByRole('alert').first()).toBeVisible();
        await shot(page, `${screen.name}-refused`);
        await expect(page.locator(screen.first)).toHaveValue('FICTIONAL-1');
        const address = page.url();
        await page.getByRole('button', { name: screen.cancel, exact: true }).first().click();
        const question = page.getByRole('alertdialog').or(page.getByRole('dialog')).first();
        await expect(question).toBeVisible();
        expect(page.url()).toBe(address);
        await expect(page.locator(screen.first)).toHaveValue('FICTIONAL-1');
    });

    test(`${screen.name} form follows the reading direction`, async ({ page }) => {
        await page.setViewportSize({ width: 1440, height: 900 });
        await open(page, screen, 'ar');
        await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
        const form = (await page.locator(`.form-sheet:has(${screen.first})`).boundingBox())!, buttons = await page.locator('.record-form-actions--sticky [data-slot="button"]').last().boundingBox();
        expect(buttons!.x - form.x).toBeLessThan(form.width / 3);
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
        await shot(page, `${screen.name}-ar`);
    });
}
