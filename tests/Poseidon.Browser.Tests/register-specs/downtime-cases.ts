import { chooseLanguage } from './choose-language.ts';
import { expect, type Page } from '@playwright/test';
import { requireDowntimeContext, requireDowntimeFixture, downtimeSignedId } from './downtime-fixture.ts';
// Genuine disposable-host journeys, authored only. Missing private fixtures fail.
// Only actual signed owning responses are used; a loss is injected AFTER route.fetch.
async function downtimeExactLoss(page: Page) {
    const fixture = requireDowntimeFixture(), { root, user, fields, sourceVersion } = await requireDowntimeContext(page, fixture), id = downtimeSignedId(fixture, page, 'loss-record'), query = '?vessel=' + fixture.vesselId;
    expect((await page.request.get(root + '/' + id + query)).status()).toBe(404);
    const create = await page.request.post(root + query, { headers: { 'X-CSRF-TOKEN': user.csrfToken, 'Idempotency-Key': downtimeSignedId(fixture, page, 'loss-create') }, data: { id, expectedVersion: 0, fields, origin: null, sourceVersion } });
    expect(create.status()).toBe(200);
    const original = await create.json();
    expect(original.currentRevision === false && original.canEdit === false && original.state === 'DRAFT').toBe(true);
    await page.goto('/app/operational-downtime/' + fixture.vesselId + '?id=' + id + '&edit=1');
    await chooseLanguage(page, "en");
    const form = page.getByRole('form', { name: 'Downtime draft form', exact: true });
    await expect(form).toBeVisible();
    await expect(form.getByLabel('Claim evidence reference value state', { exact: true }).locator('option[value="Known"]')).toBeDisabled();
    await form.getByLabel('Declared duration (minutes) value state', { exact: true }).selectOption('Known');
    await form.getByLabel('Declared duration (minutes)', { exact: true }).fill('-0009007199254740993.123456789');
    let writes = 0, body = '', key = '', receipt = '';
    page.on('request', request => { if (new URL(request.url()).pathname === root + '/' + id && request.method() === 'PUT')
        writes++; });
    const lost = new RegExp('/operational-downtime/' + id + '\\?vessel=' + fixture.vesselId + '$');
    await page.route(lost, async (route) => { if (route.request().method() !== 'PUT') {
        await route.continue();
        return;
    } body = route.request().postData() ?? ''; key = route.request().headers()['idempotency-key'] ?? ''; const actual = await route.fetch(); expect(actual.status()).toBe(200); receipt = await actual.text(); await route.abort('connectionfailed'); await page.unroute(lost); });
    await form.getByRole('button', { name: 'Save unassessed draft', exact: true }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'The save outcome is unknown.' })).toBeVisible();
    expect(writes).toBe(1);
    await expect(form.getByLabel('Declared duration (minutes)', { exact: true })).toBeDisabled();
    const repeated = page.waitForResponse(response => new URL(response.url()).pathname === root + '/' + id && response.request().method() === 'PUT');
    await form.getByRole('button', { name: 'Retry exact downtime command', exact: true }).click();
    const result = await repeated;
    expect(result.status()).toBe(200);
    expect(result.request().postData()).toBe(body);
    expect(result.request().headers()['idempotency-key']).toBe(key);
    expect(await result.text()).toBe(receipt);
    const saved = await result.json();
    expect(saved.revision).toBe(original.revision + 1);
    expect(saved.fields.duration_minutes).toEqual({ state: 'Known', value: '-0009007199254740993.123456789' });
    expect(saved.fields.loss_of_hire_flag).toEqual({ state: 'Missing', value: null });
    expect(saved.fields.closure_state).toEqual({ state: 'Unknown', value: null });
    expect(saved.engineeringInterval).toEqual({ state: 'UNAVAILABLE', elapsedTicks: null, unit: 'tick', qualification: 'UNASSESSED' });
    // A saved record opens to read; its form opens with Edit.
    await expect(form).toHaveCount(0);
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await expect(form.getByLabel('Declared duration (minutes)', { exact: true })).toBeEnabled();
    expect(writes).toBe(2);
    const history = await page.request.get(root + '/' + id + '/history' + query);
    expect(history.status()).toBe(200);
    expect((await history.json()).items).toHaveLength(2);
}
async function downtimePinnedInterval(page: Page) {
    const fixture = requireDowntimeFixture(), { root } = await requireDowntimeContext(page, fixture);
    await page.goto('/app/operational-downtime/' + fixture.vesselId + '?originKind=' + fixture.origin.kind + '&originId=' + fixture.origin.id + '&originRevision=' + fixture.origin.revision);
    await chooseLanguage(page, "en");
    const form = page.getByRole('form', { name: 'Downtime draft form', exact: true });
    await expect(form).toBeVisible();
    await expect(form.getByLabel('Declared cause value state', { exact: true })).toHaveValue('Missing');
    await expect(form.getByLabel('Defect reference value state', { exact: true })).toHaveValue('Missing');
    await form.getByLabel('Interruption start value state', { exact: true }).selectOption('Known');
    await form.getByLabel('Interruption start', { exact: true }).fill('2026-11-09T15:30:00.1234567+03:00');
    await form.getByLabel('Interruption end value state', { exact: true }).selectOption('Known');
    await form.getByLabel('Interruption end', { exact: true }).fill('2026-11-09T12:30:00.1234568Z');
    await form.getByLabel('Declared duration (minutes) value state', { exact: true }).selectOption('Known');
    await form.getByLabel('Declared duration (minutes)', { exact: true }).fill('12345.6789');
    await form.getByLabel('Declared cause value state', { exact: true }).selectOption('Known');
    await form.getByLabel('Declared cause', { exact: true }).fill('SYNTHETIC software regression\nNo legal hire or closure decision');
    await page.getByRole('button', { name: 'Back to downtime drafts', exact: true }).click();
    await page.getByRole('button', { name: 'Keep editing', exact: true }).click();
    await expect(form.getByLabel('Declared duration (minutes)', { exact: true })).toHaveValue('12345.6789');
    let writes = 0;
    page.on('request', request => { if (new URL(request.url()).pathname === root && request.method() === 'POST')
        writes++; });
    const response = page.waitForResponse(result => new URL(result.url()).pathname === root && result.request().method() === 'POST');
    await form.getByRole('button', { name: 'Save unassessed draft', exact: true }).click();
    const actual = await response;
    expect(actual.status()).toBe(200);
    const saved = await actual.json(), command = actual.request().postDataJSON();
    expect(Object.keys(command.fields)).toHaveLength(11);
    expect(command.origin).toEqual(fixture.origin);
    expect(command.fields.linked_defect).toEqual({ state: 'Missing', value: null });
    expect(command.fields.closure_state).toBeUndefined();
    expect(saved.fields.duration_minutes.value).toBe('12345.6789');
    expect(saved.fields.start_at.value).toBe('2026-11-09T15:30:00.1234567+03:00');
    expect(saved.fields.end_at.value).toBe('2026-11-09T12:30:00.1234568Z');
    expect(saved.engineeringInterval).toEqual({ state: 'KNOWN', elapsedTicks: '1', unit: 'tick', qualification: 'UNASSESSED' });
    expect(saved.fields.loss_of_hire_flag).toEqual({ state: 'Missing', value: null });
    expect(saved.fields.closure_state).toEqual({ state: 'Unknown', value: null });
    expect(saved.state === 'DRAFT' && saved.qualification === 'REVIEW_REQUIRED' && saved.currentRevision === false && saved.canEdit === false).toBe(true);
    await expect(page).toHaveURL(new RegExp('/app/operational-downtime/' + fixture.vesselId + '\\?id=' + saved.id + '$'));
    // A saved record opens to read; its form opens with Edit.
    await expect(form).toHaveCount(0);
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await expect(form.getByLabel('Declared cause', { exact: true })).toBeEnabled();
    expect(writes).toBe(1);
    expect(await form.getByRole('button', { name: /finalize|verify|approve|close claim/i }).count()).toBe(0);
    const actions = form.getByRole('group', { name: 'Downtime form actions', exact: true });
    await actions.scrollIntoViewIfNeeded();
    const boxes = await actions.getByRole('button').evaluateAll(buttons => buttons.map(button => { const r = button.getBoundingClientRect(); return { left: r.left, right: r.right, top: r.top, bottom: r.bottom, height: r.height }; }));
    expect(boxes).toHaveLength(2);
    for (const box of boxes)
        expect(box.left >= 0 && box.right <= page.viewportSize()!.width && box.height >= (page.viewportSize()!.width <= 650 ? 44 : 40)).toBe(true);
    expect(boxes[0].right <= boxes[1].left || boxes[0].bottom <= boxes[1].top || boxes[1].right <= boxes[0].left || boxes[1].bottom <= boxes[0].top).toBe(true);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    const history = await page.request.get(root + '/' + saved.id + '/history?vessel=' + fixture.vesselId);
    expect(history.status()).toBe(200);
    expect((await history.json()).items).toHaveLength(1);
}
export const downtimeCases = [{ name: 'downtime-signed-loss-exact-draft-receipt', run: downtimeExactLoss, restricted: false }, { name: 'downtime-signed-source-pinned-declared-interval', run: downtimePinnedInterval, restricted: false }] as const;
