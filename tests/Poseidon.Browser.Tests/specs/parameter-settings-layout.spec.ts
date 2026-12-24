import { test, expect, type Page } from '@playwright/test';
// PO UAT 24.12.2026 ("bu ekrandaki boyutlar yamuklukları düzelt"): on Ayarlar > Sistem > Parametreler ve sistem tanımları the search icon
// sits inside the search field, the field and "Tümünü göster" share one height and centre line, every value control (number or switch)
// has the same height, and the group counts line up on one right edge. Synthetic transport proves browser layout only, never server authorization.
const tenantId = '10000000-0000-0000-0000-000000000098';
const actorId = '10000000-0000-0000-0000-000000000099';
const destinations = ['today', 'tenant-configuration'].map(key => ({ key, href: '/app/' + key }));
const resolved = (value: number | boolean, fallbackUsed = true) => ({ status: 'RESOLVED', value, sourceScope: 'GLOBAL', sourceVersion: 1, selectedFrom: '2026-12-01T08:00:00Z',
    fallbackUsed, positiveUseAllowed: false, reasonCodes: [] });
// [key, owner document, type, unit, minimum, maximum, default]
const rows: [string, string, 'INTEGER' | 'BOOLEAN', string | null, string | null, string | null, string][] = [
    ['hr.organization.max_depth', '52.01', 'INTEGER', 'COUNT', '2', '30', '12'],
    ['hr.team.cross_company.enabled', '52.01', 'BOOLEAN', null, null, null, 'false'],
    ['rpt.export.rows', '55.01', 'INTEGER', 'COUNT', '1', '100000', '10000'],
    ['rpt.preview.rows', '55.01', 'INTEGER', 'COUNT', '1', '5000', '1000'],
    ['rpt.export.bytes', '55.01', 'INTEGER', 'BYTE', '1048576', '1073741824', '104857600'],
    ['notification.email.enabled', '58.01', 'BOOLEAN', null, null, null, 'true'],
    ['document.copy.enabled', '58.02', 'BOOLEAN', null, null, null, 'false'],
    ['credential.notice_days', '60.04', 'INTEGER', 'DAY', '1', '365', '30'],
    ['mobile.offline.idleLockSeconds', '63.03', 'INTEGER', 'SECOND', '30', '3600', '300'],
    ['delegation.max_days', '58.04', 'INTEGER', 'DAY', '1', '90', '14'],
    ['reward.appeal_days', '59.03', 'INTEGER', 'DAY', '1', '60', '10'],
    ['safety.offline.capture_enabled', '61.03', 'BOOLEAN', null, null, null, 'true'],
];
const items = rows.map(([key, ownerDomain, valueType, unit, minimum, maximum, sourceDefault], i) => ({ ordinal: i + 1, key, classification: 'PARAMETER', ownerDomain,
    ownerDocument: ownerDomain + '_Synthetic.docx', sourceLocator: 'paragraph:' + (100 + i), risk: null, valueType, unit, minimum, maximum, allowedScopes: ['TENANT'],
    requiredSelectors: [], fallback: 'APPROVED_DEFAULT', sourceDefault, status: 'IMPLEMENTED', writable: true, managedAt: null, effectiveState: 'EVALUATED',
    effective: resolved(valueType === 'BOOLEAN' ? sourceDefault === 'true' : Number(sourceDefault)), lastChangedAt: null, pendingChangeId: null }));

async function mockParameters(page: Page) {
    await page.route('**/api/v1/**', async (route) => {
        const request = route.request(), path = new URL(request.url()).pathname;
        if (request.method() !== 'GET') { await route.fulfill({ status: 405, json: { code: 'unexpected_mutation' } }); return; }
        if (path.endsWith('/auth/session')) {
            await route.fulfill({ json: { authenticated: true, tenantId, actorId, tenantName: 'FICTIONAL workspace', canRead: true, canReadCompanies: false, canCreate: false,
                canSearch: false, csrfToken: 'synthetic-browser-only' } });
            return;
        }
        if (path === '/api/v1/workspace') { await route.fulfill({ json: { destinations, canSearch: false, canWriteRegulatory: false } }); return; }
        if (path === '/api/v1/parameter-inventory') {
            await route.fulfill({ json: { items, source: { path: 'synthetic/54.01.docx', sha256: 'a'.repeat(64) }, canResolve: true, canDraft: true, canApprove: false, canReject: false } });
            return;
        }
        if (path === '/api/v1/parameter-definitions') {
            await route.fulfill({ json: { items: items.map(i => ({ key: i.key, definitionVersion: 1, ownerVerification: 'OWNER_ADAPTER_NOT_REGISTERED',
                runtimeStatus: 'FOUNDATION_REGISTERED_OWNER_ADAPTER_NOT_REGISTERED' })) } });
            return;
        }
        await route.fulfill({ json: {} });
    });
}

const box = async (page: Page, selector: string) => {
    const b = await page.locator(selector).first().boundingBox();
    expect(b, selector).not.toBeNull();
    return b!;
};
const centre = (b: { y: number; height: number }) => b.y + b.height / 2;

for (const viewport of [{ width: 1890, height: 900 }, { width: 1365, height: 900 }, { width: 1024, height: 900 }, { width: 768, height: 1024 }, { width: 390, height: 844 }]) {
    test(`parameter settings controls line up at ${viewport.width}px`, async ({ page }, info) => {
        test.skip(info.project.name !== 'chromium', 'widths are set per test');
        await page.setViewportSize(viewport);
        await mockParameters(page);
        await page.goto('/app/tenant-configuration');
        await expect(page.getByTestId('parameter-settings')).toBeVisible();
        await expect(page.locator('.parameter-setting')).toHaveCount(items.length);
        const shots = process.env.PARAMS_SHOT_DIR;
        if (shots) await page.screenshot({ path: `${shots}/params-${viewport.width}.png` });

        // The search icon is inside the field, on its centre line; field and button share one height and centre line.
        const field = await box(page, '.parameter-settings__bar .enterprise-search-field'), icon = await box(page, '.parameter-settings__bar .enterprise-search-field > svg');
        const input = await box(page, '.parameter-settings__bar .enterprise-search-field > input'), all = await box(page, '.parameter-settings__bar > button');
        expect(icon.x).toBeGreaterThanOrEqual(field.x);
        expect(icon.x + icon.width).toBeLessThanOrEqual(input.x + 1);
        expect(icon.y).toBeGreaterThanOrEqual(field.y);
        expect(icon.y + icon.height).toBeLessThanOrEqual(field.y + field.height);
        expect(Math.abs(centre(icon) - centre(field))).toBeLessThanOrEqual(1);
        expect(Math.abs(field.height - all.height)).toBeLessThanOrEqual(1);
        if (Math.abs(field.y - all.y) < field.height) expect(Math.abs(centre(field) - centre(all))).toBeLessThanOrEqual(1);

        // Every value control (number field or switch) has the same height.
        const heights = await page.locator('.parameter-setting__field').evaluateAll(els => els.map(e => Math.round(e.getBoundingClientRect().height)));
        expect(heights).toHaveLength(items.length);
        expect(new Set(heights).size).toBe(1);

        // No sideways scroll.
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);

        // Side list (wide screens): every count ends on the same right edge.
        if (viewport.width > 900) {
            const rights = await page.locator('.parameter-settings__groups button .parameter-settings__count').evaluateAll(els => els.map(e => Math.round(e.getBoundingClientRect().right)));
            expect(rights.length).toBeGreaterThan(1);
            expect(new Set(rights).size).toBe(1);
        }
    });
}
