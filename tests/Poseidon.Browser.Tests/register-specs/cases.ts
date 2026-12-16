import { chooseLanguage } from './choose-language.ts';
import { complianceInputCases } from './compliance-input-cases.ts';
import { dailyCases } from './daily-cases.ts';
import { dailyOfflineCases } from './daily-offline-cases.ts';
import { certificateExtractionCases } from './certificate-extraction-cases.ts';
import { certificateCases } from './certificate-cases.ts';
import { shipOperationsCases } from './ship-operations-cases.ts';
import { defectCases } from './defect-cases.ts';
import { workOrderCases } from './work-order-cases.ts';
import { downtimeCases } from './downtime-cases.ts';
import { enterpriseShellCases } from './enterprise-shell-cases.ts';
import { crewCatalogCases } from './crew-catalog-cases.ts';
import { regulatoryAdmissionCases } from './regulatory-admission-cases.ts';
import { crewIdentityCases } from './crew-identity-cases.ts';
import { humanReviewCases } from './human-review-cases.ts';
import { controlEvidenceCases } from './control-evidence-cases.ts';
import { lifecycleApplicabilityCases } from './lifecycle-applicability-cases.ts';
import { operationEquipmentCases } from './operation-equipment-cases.ts';
import { offlineApplicationCases } from './offline-application-cases.ts';
import { crewLegacyCases } from './crew-legacy-cases.ts';
import { personFileCases } from './person-file-cases.ts';
import { searchCases } from './search-cases.ts';
import { contextCases } from './context-cases.ts';
import { navigationRoleLensCases } from './navigation-role-lens-cases.ts';
import { importCases } from './import-cases.ts';
import { tugCases } from './tug-cases.ts';
import { todayTugCases } from './today-tug-cases.ts';
import { technicalCases } from './technical-cases.ts';
import { crewCases } from './crew-cases.ts';
import { fileCases } from './file-cases.ts';
import { auditCases } from './audit-cases.ts';
import { auditReadyCases } from './audit-ready-cases.ts';
import { expect, type Page } from '@playwright/test';
import { openEnterpriseMenu, revealEnterpriseKey } from './enterprise-shell-navigation.ts';
// "Requirements" is a view of the "Requirements and controls" page (Compliance area). The page row opens the page's first
// authorized view; when that is another view (e.g. requirement master), the view row under the open page opens Requirements.
// With an unsaved draft the first click raises the discard dialog, which the caller answers.
async function openRequirements(page: Page) {
    await (await revealEnterpriseKey(page, 'requirements')).click();
    if (await page.getByRole('dialog').isVisible() || /\/app\/requirements(?:[/?]|$)/.test(new URL(page.url()).pathname))
        return;
    await (await openEnterpriseMenu(page)).locator('.app-nav__view[data-navigation-key="requirements"]').click();
    await expect(page).toHaveURL(/\/app\/requirements(?:[/?]|$)/);
}
export async function draftCitation(page: Page) {
    await page.goto('/app/sources');
    await chooseLanguage(page, "en");
    const capability = await (await page.request.get('/api/v1/workspace')).json();
    expect(capability.canWriteRegulatory === true).toBe(true);
    await page.getByRole('button', { name: 'New draft', exact: true }).click();
    await page.getByLabel('Title · State', { exact: true }).selectOption('Known');
    const label = 'FICTIONAL-REG-' + crypto.randomUUID();
    await page.getByLabel('Title', { exact: true }).fill(label);
    await page.getByLabel('Declared authority · State', { exact: true }).selectOption('Unknown');
    await page.getByLabel('Source observed at (with UTC offset) · State', { exact: true }).selectOption('Unknown');
    await openRequirements(page);
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(page.getByLabel('Title', { exact: true })).toHaveValue(label);
    await page.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(page.getByText('Draft saved. Unverified.', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Open saved draft and history', exact: true }).click();
    // A saved record opens read-only; Edit opens its fields.
    await expect(page.getByLabel('Title · State', { exact: true })).toBeDisabled();
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    const sourceId = new URL(page.url()).pathname.split('/').at(-1)!;
    const before = await (await page.request.get(`/api/v1/source-drafts/${sourceId}`)).json();
    expect(before.current.lifecycle === 'DRAFT').toBe(true);
    expect(before.current.content.authority.state === 'Unknown').toBe(true);
    await page.getByLabel('Title', { exact: true }).fill(label + '-edited');
    await page.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(page.getByText('Draft saved. Unverified.', { exact: true })).toBeVisible();
    const history = await (await page.request.get(`/api/v1/source-drafts/${sourceId}/history`)).json();
    expect(history.items.length === 2 && history.items[1].content.title.value === label).toBe(true);
    await openRequirements(page);
    await page.getByRole('button', { name: 'New draft', exact: true }).click();
    await page.getByLabel('Find a source', { exact: true }).fill(label);
    await page.getByRole('button', { name: 'Search sources', exact: true }).click();
    await page.getByLabel('Source draft', { exact: true }).selectOption(sourceId);
    await page.getByLabel('Exact revision', { exact: true }).selectOption(String(before.current.revision));
    await page.getByLabel('Instrument · State', { exact: true }).selectOption('Unknown');
    await page.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(page.getByText('Draft saved. Unverified.', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Open saved draft and history', exact: true }).click();
    const requirementId = new URL(page.url()).pathname.split('/').at(-1)!;
    const requirement = await (await page.request.get(`/api/v1/requirement-drafts/${requirementId}`)).json();
    expect(requirement.current.sourceId === sourceId && requirement.current.sourceRevision === before.current.revision).toBe(true);
    expect(requirement.current.lifecycle === 'DRAFT' && requirement.current.provenance === 'DeclaredUnverified').toBe(true);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
}
export async function responseLossConflict(page: Page) {
    await page.goto('/app/sources');
    await chooseLanguage(page, "en");
    await page.getByRole('button', { name: 'New draft', exact: true }).click();
    // A network fault only: the intercepted command actually reaches the real API and commits.
    // No fabricated business response or runtime mock is returned.
    let committedId = '';
    let firstBody = '';
    let firstKey = '';
    let retryMatches = false;
    await page.route('**/api/v1/source-drafts', async (route) => {
        if (route.request().method() !== 'POST') {
            await route.continue();
            return;
        }
        if (!firstBody) {
            firstBody = route.request().postData()!;
            firstKey = route.request().headers()['idempotency-key'];
            const actual = await route.fetch();
            expect(actual.status()).toBe(200);
            committedId = (await actual.json()).current.id;
            await route.abort('connectionreset');
        }
        else {
            retryMatches = route.request().postData() === firstBody && route.request().headers()['idempotency-key'] === firstKey;
            await route.continue();
        }
    });
    await page.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Retry frozen command', exact: true })).toBeVisible();
    await expect(page.getByLabel('Title · State', { exact: true })).toBeDisabled();
    await page.getByRole('button', { name: 'Retry frozen command', exact: true }).click();
    await expect(page.getByText('Draft saved. Unverified.', { exact: true })).toBeVisible();
    expect(retryMatches).toBe(true);
    expect((await (await page.request.get(`/api/v1/source-drafts/${committedId}/history`)).json()).items.length === 1).toBe(true);
    await page.getByRole('button', { name: 'Open saved draft and history', exact: true }).click();
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    const old = await (await page.request.get(`/api/v1/source-drafts/${committedId}`)).json();
    await page.getByLabel('Title · State', { exact: true }).selectOption('Known');
    await page.getByLabel('Title', { exact: true }).fill('Retained local declaration');
    const session = await (await page.request.get('/api/v1/auth/session')).json();
    const concurrent = await page.request.put(`/api/v1/source-drafts/${committedId}`, { headers: { 'X-CSRF-TOKEN': session.csrfToken, 'Idempotency-Key': crypto.randomUUID() }, data: { expectedVersion: old.version, content: old.current.content } });
    expect(concurrent.status()).toBe(200);
    await page.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Reload saved draft', exact: true })).toBeVisible();
    await expect(page.getByLabel('Title', { exact: true })).toHaveValue('Retained local declaration');
    await expect(page.getByRole('button', { name: 'Save draft', exact: true })).toBeDisabled();
}
export async function restrictedRegister(page: Page) {
    await page.goto('/app/today');
    await chooseLanguage(page, "en");
    expect((await page.request.get('/api/v1/source-drafts')).status()).toBe(403);
    expect((await page.request.get('/api/v1/requirement-drafts')).status()).toBe(403);
    const workspace = await (await page.request.get('/api/v1/workspace')).json();
    expect(workspace.destinations.some((v: {
        key: string;
    }) => ['sources', 'requirements'].includes(v.key))).toBe(false);
    await expect(page.getByRole('button', { name: 'Source drafts', exact: true })).toHaveCount(0);
    expect((await page.request.post('/api/v1/source-drafts', { data: { expectedVersion: 0, content: {} } })).status()).toBe(403);
}
export const registerCases = [
    ...dailyCases,
    ...dailyOfflineCases,
    ...certificateExtractionCases,
    ...certificateCases,
    ...shipOperationsCases,
    ...defectCases,
    ...workOrderCases,
    ...downtimeCases,
    ...enterpriseShellCases,
    ...operationEquipmentCases,
    ...complianceInputCases,
    ...crewCatalogCases,
    ...lifecycleApplicabilityCases,
    ...controlEvidenceCases,
    ...humanReviewCases,
    ...regulatoryAdmissionCases,
    ...offlineApplicationCases,
    ...crewIdentityCases,
    ...crewLegacyCases,
    ...personFileCases,
    ...searchCases,
    ...contextCases,
    ...navigationRoleLensCases,
    ...importCases,
    ...tugCases,
    ...todayTugCases,
    ...technicalCases,
    ...crewCases,
    ...auditCases,
    ...auditReadyCases,
    ...fileCases,
    { name: 'draft-citation', run: draftCitation, restricted: false },
    { name: 'response-loss-conflict', run: responseLossConflict, restricted: false },
    { name: 'restricted-membership', run: restrictedRegister, restricted: true },
] as const;
