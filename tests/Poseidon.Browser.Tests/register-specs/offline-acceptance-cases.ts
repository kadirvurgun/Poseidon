import { expect, type BrowserContext, type Locator, type Page } from '@playwright/test';
import { offlineAcceptanceId, offlineAcceptanceNumber, offlineAcceptanceSession, requireOfflineAcceptanceFixture } from './offline-acceptance-fixture.ts';
// OFF-10 (RAD-001-AC1 gate; docs/analysis/rad-001-002-gap-20261213.md section OFF-10, sections 5-7).
// 24-hour disconnected-operation acceptance journey on the actual signed disposable host: real production build,
// real static-shell service worker, real API + PostgreSQL with synthetic seed and explicit synthetic operator
// offline policies (docs/examples/offline-application.synthetic.json + offline-acceptance.synthetic.json).
// No mocked/fulfilled business response, injected principal, fake verified evidence or signed decision. The only
// network interference is one genuine response loss AFTER the real server committed (step 7).
//
// Time: page.clock moves only the DEVICE clock (one clock per tab). The lab server cannot be moved, so the 24 hours
// are proven on the device side (lease expiry, read-copy expiry) and the device clock is then realigned to the
// server clock on reconnect, as NTP would. The realignment itself trips any surviving lease (clock mismatch,
// fail-closed): every write after reconnect needs an explicit online renewal.
//
// Order note: a reload drops every in-memory offline authority by design (fail-closed, gap section 7.3). The 24 h
// advance is therefore observed BEFORE the reload, while each tab still holds its lease; then the tabs reload offline.
//
// This is synthetic laboratory evidence. It is NOT ship, pilot or field acceptance (gap section 7.7).
const english = async (page: Page) => page.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }).selectOption('en');
const DAY = '24:00:00';
// A copy that is not current must never present as synchronized/green.
const strip = (scope: Locator) => scope.getByRole('region', { name: 'Synchronization status', exact: true });
// "No enabled write control": the control is either gone or disabled.
const noEnabled = async (control: Locator) => expect(control.and(control.page().locator(':enabled'))).toHaveCount(0);

async function tab(context: BrowserContext, path: string) {
    const page = await context.newPage();
    page.setDefaultTimeout(15_000);
    // Device clock under test control; time keeps flowing until fast-forwarded or realigned.
    await page.clock.install({ time: new Date() });
    await page.goto(path);
    await english(page);
    return page;
}
async function controlled(page: Page) {
    expect(await page.evaluate(() => navigator.serviceWorker.controller?.scriptURL ?? '')).toMatch(/\/offline-shell\.js$/);
}
async function reloadOffline(page: Page) {
    // Pages with unsent drafts may raise beforeunload; accept it (the data is in the encrypted device store).
    page.once('dialog', dialog => void dialog.accept());
    await page.reload();
    await english(page);
}

async function offlineAcceptance(page: Page) {
    const fixture = requireOfflineAcceptanceFixture(page), vessel = fixture.vesselId, context = page.context();
    let user = await offlineAcceptanceSession(page, fixture);
    const workOrder = fixture.workOrders[fixture.lane];
    // ---- Preconditions over real HTTP (policies are explicit synthetic operator configuration; missing = FAIL).
    const dailyId = offlineAcceptanceId(fixture, 'daily-deck'), permitNo = offlineAcceptanceNumber(fixture, 'OFF10-PTW'), riskNo = offlineAcceptanceNumber(fixture, 'OFF10-RA');
    const dailyCaps = await (await page.request.get(`/api/v1/deck-daily-logs/capabilities?vesselId=${vessel}`)).json();
    expect(dailyCaps.canWrite === true && dailyCaps.offline.supported === true && dailyCaps.offline.state === 'CONFIGURED_UNVERIFIED').toBe(true);
    expect((await page.request.get(`/api/v1/deck-daily-logs/${dailyId}?vesselId=${vessel}`)).status()).toBe(404);
    const permitOptions = await (await page.request.get(`/api/v1/hse/permits/options?vesselId=${vessel}`)).json();
    expect(permitOptions.canWrite === true && permitOptions.offlineDraft === 'CONFIGURED_UNVERIFIED').toBe(true);
    const riskCaps = await (await page.request.get(`/api/v1/hse/risk-assessments/capabilities?vesselId=${vessel}`)).json();
    expect(riskCaps.canWrite === true && riskCaps.offlineDraft === 'CONFIGURED_UNVERIFIED').toBe(true);
    const execution = await page.request.get(`/api/v1/work-orders/${workOrder}/execution?vessel=${vessel}`);
    expect(execution.status()).toBe(200);
    expect((await execution.json()).current?.state).toBe('IN_PROGRESS');
    expect((await page.request.get(`/api/v1/vessels/${vessel}/crew-certificate-offline/snapshot`)).status()).toBe(200);
    expect((await page.request.get(`/api/v1/vessels/${vessel}/controlled-documents/offline-snapshot`)).status()).toBe(200);

    // ---- 1. Online preparation: real service worker, enrollments and read snapshots.
    // The product registers the same worker in prepareOfflineShell(); registering it once first makes every tab opened
    // afterwards a controlled client (the worker never claims open tabs).
    await page.goto('/app/today'); await english(page);
    await page.evaluate(async () => { await navigator.serviceWorker.register('/offline-shell.js', { scope: '/app/', updateViaCache: 'none' }); await navigator.serviceWorker.ready; });

    // Daily (deck log): new draft record, bounded authorization.
    const daily = await tab(context, `/app/deck-daily-log/${vessel}?draft=${dailyId}`);
    const dailyPanel = daily.getByRole('region', { name: 'Encrypted daily capture', exact: true });
    const dailyEnrolled = daily.waitForResponse(r => r.request().method() === 'POST' && new URL(r.url()).pathname === `/api/v1/daily-offline/Deck/${dailyId}`);
    await dailyPanel.getByRole('button', { name: 'Authorize encrypted capture', exact: true }).click();
    const dailyResponse = await dailyEnrolled;
    expect(dailyResponse.status()).toBe(200);
    const dailyContext = await dailyResponse.json();
    expect(dailyContext.actorId === fixture.writerActorId && dailyContext.recordId === dailyId && JSON.stringify(dailyContext.allowedFields) === JSON.stringify(['handover_note'])).toBe(true);
    await expect(dailyPanel.getByText('Explicit bounded authorization', { exact: true })).toBeVisible();

    // Permit to work: an ordinary online draft (the later shore change makes it a material conflict), then the device queue.
    const ptw = await tab(context, `/app/ptw-application?vessel=${vessel}`);
    await ptw.locator('#ptw-permit_no').fill(permitNo);
    await ptw.locator('#ptw-title').fill('SYNTHETIC OFF-10 online draft');
    await ptw.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(ptw).toHaveURL(/[?&]permit=[0-9a-f-]{36}/);
    const permitId = new URL(ptw.url()).searchParams.get('permit')!;
    const ptwPanel = ptw.getByTestId('ptw-offline');
    const ptwEnrolled = ptw.waitForResponse(r => r.request().method() === 'POST' && /^\/api\/v1\/permit-to-work-offline(?:\/[0-9a-f-]{36}\/renew)?$/.test(new URL(r.url()).pathname));
    await ptwPanel.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }).click();
    const ptwContext = await (await ptwEnrolled).json();
    await expect(ptwPanel.getByRole('status').filter({ hasText: 'This device can save permit drafts offline until' })).toBeVisible();

    // Risk assessment: an empty new-draft form; the device queue is prepared online.
    const risk = await tab(context, `/app/risk-assessment/${vessel}?new=1`);
    const riskPanel = risk.getByTestId('risk-offline');
    const riskEnrolled = risk.waitForResponse(r => r.request().method() === 'POST' && /^\/api\/v1\/risk-assessment-offline(?:\/[0-9a-f-]{36}\/renew)?$/.test(new URL(r.url()).pathname));
    await riskPanel.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }).click();
    const riskContext = await (await riskEnrolled).json();
    await expect(riskPanel.getByRole('status').filter({ hasText: 'This device can save risk assessment drafts offline until' })).toBeVisible();

    // Work order evidence + completion request (opt-in AllowCompletionRequest).
    const wo = await tab(context, `/app/work-order-center/${vessel}?id=${workOrder}`);
    const woPanel = wo.getByRole('region', { name: 'Offline evidence capture', exact: true });
    await woPanel.getByRole('button', { name: 'Prepare for offline', exact: true }).click();
    await expect(woPanel.getByText('Work order context prepared for offline use.', { exact: true })).toBeVisible();

    // Read copies: crew certificates and controlled documents (encrypted device snapshots, server time).
    const certs = await tab(context, `/app/crew-certificates/${vessel}`);
    const certManage = certs.getByRole('region', { name: 'Offline certificate copy', exact: true });
    await certManage.getByRole('button', { name: 'Update offline copy', exact: true }).click();
    await expect(certManage.getByText(/^Offline copy saved\. Last sync: /)).toBeVisible();
    const docs = await tab(context, `/app/document-compare/${vessel}`);
    const shelf = docs.getByTestId('offline-document-shelf');
    await shelf.getByRole('button', { name: 'Update offline copy', exact: true }).click();
    await expect(shelf.getByText(/^Offline copy updated/)).toBeVisible();

    for (const t of [daily, ptw, risk, wo, certs, docs]) await controlled(t);

    // ---- 2. Connection lost (every tab of the context).
    await context.setOffline(true);

    // ---- 3. Captures without a connection; each is sealed into the encrypted device store before any send.
    await dailyPanel.getByRole('combobox', { name: 'Watch handover note — Offline data state', exact: true }).selectOption('Known');
    await dailyPanel.getByRole('textbox', { name: 'Watch handover note', exact: true }).fill('SYNTHETIC OFF-10 offline handover');
    await dailyPanel.getByRole('button', { name: 'Save classified fields to encrypted queue', exact: true }).click();
    await expect(dailyPanel.getByText('Retained · server outcome unconfirmed', { exact: true })).toBeVisible();
    await noEnabled(dailyPanel.getByRole('button', { name: 'Send exact queued command', exact: true }));

    await ptw.locator('#ptw-title').fill('SYNTHETIC OFF-10 offline title');
    await ptw.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(ptw.getByTestId('ptw-offline-notice')).toContainText('Saved encrypted on this device. Not sent yet.');
    await expect(ptwPanel.locator('tr[data-status="status_queued"]')).toHaveCount(1);
    await expect(strip(ptwPanel)).toHaveAttribute('data-state', 'offline');

    await risk.getByLabel('Assessment number', { exact: true }).fill(riskNo);
    await risk.getByLabel('Title', { exact: true }).fill('SYNTHETIC OFF-10 offline assessment');
    await risk.getByRole('button', { name: 'Add hazard', exact: true }).click();
    await risk.getByLabel('Hazard', { exact: true }).last().fill('SYNTHETIC hazard captured offline');
    await risk.getByRole('button', { name: 'Save draft', exact: true }).click();
    await expect(risk.getByTestId('risk-offline-notice')).toBeVisible();
    await expect(riskPanel.locator('tr[data-status="status_queued"]')).toHaveCount(1);
    await expect(strip(riskPanel)).not.toHaveAttribute('data-state', 'synced');

    await woPanel.getByRole('button', { name: 'Add reading', exact: true }).click();
    await woPanel.getByLabel('Reading', { exact: true }).last().fill('SYN-OFF10');
    await woPanel.getByLabel('Value', { exact: true }).last().fill('1.5');
    await woPanel.getByRole('button', { name: 'Save to offline queue', exact: true }).click();
    await expect(woPanel.getByText('Evidence saved to the encrypted queue.', { exact: true })).toBeVisible();
    await woPanel.getByRole('button', { name: 'Mark completed (pending sync)', exact: true }).click();
    const completion = woPanel.locator('[data-completion]');
    await expect(completion).toHaveAttribute('data-completion', 'pendingSync');
    await expect(completion).toHaveText('Completed – pending sync');
    const woPending = (await woPanel.getByText(/^Pending: \d+$/).textContent())!;

    // ---- 4. Certificate and controlled document queries offline: the last synchronized copy with its server sync time.
    for (const t of [certs, docs]) await reloadOffline(t);
    const certRead = certs.getByRole('region', { name: 'Offline certificate copy', exact: true });
    await expect(strip(certRead)).toHaveAttribute('data-state', 'offline');
    await expect(strip(certRead).locator('dd[data-known="true"]')).toHaveCount(1);
    await expect(certRead.locator('.crew-certificate-offline-band')).toHaveAttribute('data-freshness', 'current');
    await expect(docs.getByTestId('offline-document-offline')).toBeVisible();
    await expect(docs.getByTestId('offline-document-shelf')).not.toHaveAttribute('data-window', 'expired');

    // ---- 6. Device clock +24 h while the leases are still held in memory: an expired copy grants no write.
    for (const t of [daily, ptw, risk, wo, certs, docs]) await t.clock.fastForward(DAY);
    const title = ptw.locator('#ptw-title');
    if (await title.isEnabled()) await title.fill('SYNTHETIC write after lease expiry'); // re-render on the expired lease
    await expect(title).toBeDisabled();
    await expect(ptwPanel.getByText('The offline period has ended. Connect and renew it to save or send drafts; queued drafts are kept.', { exact: true })).toBeVisible();
    await expect(ptwPanel.locator('tr[data-status="status_queued"]')).toHaveCount(1);
    await woPanel.getByRole('button', { name: 'Save to offline queue', exact: true }).click();
    await expect(woPanel.getByText('Online re-authorization is required. Local data is retained.', { exact: true })).toBeVisible();
    await expect(woPanel.getByText(/^Pending: \d+$/)).toHaveText(woPending);
    // Read copies after 24 h: expired/unverified, never current.
    for (const t of [certs, docs]) await reloadOffline(t);
    await expect(certs.locator('.crew-certificate-offline-band')).toHaveAttribute('data-freshness', 'expired');
    await expect(certs.locator('tr[data-status]:not([data-status="SNAPSHOT_EXPIRED_UNVERIFIED"])')).toHaveCount(0);
    await expect(strip(certs.getByRole('region', { name: 'Offline certificate copy', exact: true }))).not.toHaveAttribute('data-state', 'synced');
    await expect(docs.getByTestId('offline-document-shelf')).toHaveAttribute('data-window', 'expired');
    await expect(docs.getByTestId('offline-document-expired')).toBeVisible();

    // ---- 5. Reload every capture tab without a connection: static shell from the worker, data retained, writes locked.
    for (const t of [daily, ptw, risk, wo]) await reloadOffline(t);
    expect(new URL(daily.url()).searchParams.get('draft')).toBe(dailyId);
    await expect(daily.getByRole('button', { name: 'Save classified fields to encrypted queue', exact: true })).toHaveCount(0);
    await expect(daily.getByRole('textbox', { name: 'Watch handover note', exact: true })).toHaveCount(0);
    await noEnabled(ptw.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }));
    await noEnabled(risk.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }));
    await noEnabled(wo.getByRole('button', { name: 'Prepare for offline', exact: true }));
    expect(await daily.evaluate(() => navigator.onLine)).toBe(false);

    // ---- 8. Reconnect. The device clock is realigned to the server clock (the server was not moved).
    await context.setOffline(false);
    const serverNow = new Date((await page.request.get('/api/v1/auth/session')).headers()['date']);
    expect(Number.isFinite(serverNow.getTime())).toBe(true);
    for (const t of [page, daily, ptw, risk, wo, certs, docs]) await t.clock.setSystemTime(serverNow).catch(() => undefined);
    user = await offlineAcceptanceSession(page, fixture);
    // Shore change on the same permit draft while the ship copy was offline (ordinary audited command).
    const permitPath = `/api/v1/hse/permits/${permitId}`;
    const before = await (await page.request.get(`${permitPath}?vesselId=${vessel}`)).json();
    const shore = await page.request.put(`${permitPath}/draft?vesselId=${vessel}`, { headers: { 'X-CSRF-TOKEN': user.csrfToken, 'Idempotency-Key': crypto.randomUUID() },
        data: { expectedVersion: before.version, content: { ...before.content, title: 'SYNTHETIC OFF-10 shore title' } } });
    expect(shore.status()).toBe(200);
    const shoreVersion = (await shore.json()).version;

    // Daily: explicit online reauthorization of the retained context, then the exact queued command.
    const dailyRegion = daily.getByRole('region', { name: 'Encrypted daily capture', exact: true });
    await expect(dailyRegion.getByText('Locked · online authorization required', { exact: true })).toBeVisible();
    await dailyRegion.getByRole('button', { name: 'Find retained contexts', exact: true }).click();
    await dailyRegion.getByRole('combobox', { name: 'Retained daily context', exact: true }).selectOption(dailyContext.id);
    await dailyRegion.getByRole('button', { name: 'Reauthorize retained context', exact: true }).click();
    await expect(dailyRegion.getByText('Retained · server outcome unconfirmed', { exact: true })).toBeVisible();
    await dailyRegion.getByRole('button', { name: 'Send exact queued command', exact: true }).click();
    await expect(dailyRegion.getByText('Server committed', { exact: true })).toBeVisible();

    // ---- 7. Sync interrupted midway: the real server commits the risk draft, the response is lost; the retry
    // presents the exact retained body and key and receives the recorded receipt (no second effect).
    const riskRegion = risk.getByTestId('risk-offline');
    await riskRegion.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }).click();
    await expect(riskRegion.locator('tr[data-status="status_queued"]')).toHaveCount(1);
    const riskReplay = `**/api/v1/risk-assessment-offline/${riskContext.id}/replay?vesselId=${vessel}`;
    let deliveries = 0, firstBody = '', firstKey = '', exactRetry = false;
    await risk.route(riskReplay, async route => {
        deliveries++;
        const headers = route.request().headers();
        if (deliveries === 1) {
            firstBody = route.request().postData() ?? ''; firstKey = headers['idempotency-key'] ?? '';
            const actual = await route.fetch();
            expect(actual.status()).toBe(200);
            expect((await actual.json()).result).toBe('Committed');
            await route.abort('connectionreset');
        } else {
            exactRetry = route.request().postData() === firstBody && headers['idempotency-key'] === firstKey;
            await route.continue();
        }
    });
    try {
        await riskRegion.getByRole('button', { name: 'Send queued drafts', exact: true }).click();
        await expect(riskRegion.locator('tr[data-status="status_queued"]')).toHaveCount(1);
        await riskRegion.getByRole('button', { name: 'Send queued drafts', exact: true }).click();
        await expect(riskRegion.locator('tr[data-status="status_committed"]')).toHaveCount(1);
        expect(exactRetry && deliveries === 2).toBe(true);
    } finally { await risk.unroute(riskReplay); }

    // Permit: the queued edit meets the shore change -> material conflict, never a silent overwrite.
    const ptwRegion = ptw.getByTestId('ptw-offline');
    await ptwRegion.getByRole('button', { name: 'Prepare this device for offline drafts', exact: true }).click();
    await expect(ptwRegion.locator('tr[data-status="status_queued"]')).toHaveCount(1);
    await ptwRegion.getByRole('button', { name: 'Send queued drafts', exact: true }).click();
    await expect(ptwRegion.locator('tr[data-status="status_conflict"]')).toHaveCount(1);
    await expect(strip(ptwRegion)).toHaveAttribute('data-state', 'conflict');

    // ---- 9. Assertions: single effect (receipts), conflict center, explicit human decision.
    const dailyHistory = await (await page.request.get(`/api/v1/daily-offline/Deck/${dailyId}/${dailyContext.id}/history?vesselId=${vessel}`)).json();
    expect(dailyHistory.items.length === 1 && dailyHistory.items[0].result === 'Committed').toBe(true);
    const dailySaved = await (await page.request.get(`/api/v1/deck-daily-logs/${dailyId}?vesselId=${vessel}`)).json();
    expect(dailySaved.revision === 1 && dailySaved.state === 'DRAFT' && dailySaved.reviewState === 'PENDING' && dailySaved.fields.handover_note.value === 'SYNTHETIC OFF-10 offline handover').toBe(true);
    const riskHistory = await (await page.request.get(`/api/v1/risk-assessment-offline/${riskContext.id}/history?vesselId=${vessel}`)).json();
    expect(riskHistory.items.filter((o: { result: string }) => o.result === 'Committed')).toHaveLength(1);
    const riskList = await (await page.request.get(`/api/v1/hse/risk-assessments?vesselId=${vessel}`)).json();
    const riskRows = riskList.items.filter((r: { assessmentNo: string }) => r.assessmentNo === riskNo);
    expect(riskRows).toHaveLength(1);
    expect(riskRows[0].state).toBe('DRAFT'); // a replay never submits, approves or accepts residual risk

    const conflicts = await (await page.request.get(`/api/v1/sync/conflicts?vesselId=${vessel}`)).json();
    const open = conflicts.items.filter((c: { source: string; resourceId: string; state: string }) => c.source === 'permitToWork' && c.resourceId === permitId && c.state === 'Open');
    expect(open).toHaveLength(1);
    await page.goto(`/app/offline-conflict-center?vessel=${vessel}&view=own`); await english(page);
    await expect(page.getByRole('region', { name: 'Material conflicts', exact: true }).locator('tr[data-state="Open"]').filter({ hasText: 'Permit-to-work draft' })).toHaveCount(1);
    await ptwRegion.getByRole('button', { name: 'Review conflict', exact: true }).click();
    const decision = ptw.getByRole('region', { name: 'Draft conflict', exact: true });
    await decision.getByRole('button', { name: 'Keep server copy', exact: true }).click();
    await expect(ptwRegion.getByText('Your decision was recorded.', { exact: true })).toBeVisible();
    const kept = await (await page.request.get(`${permitPath}?vesselId=${vessel}`)).json();
    expect(kept.version === shoreVersion && kept.content.title === 'SYNTHETIC OFF-10 shore title' && kept.state !== 'ACTIVE').toBe(true);
    const ptwHistory = await (await page.request.get(`/api/v1/permit-to-work-offline/${ptwContext.id}/history?vesselId=${vessel}`)).json();
    expect(ptwHistory.items.filter((o: { result: string }) => o.result === 'MaterialConflict')).toHaveLength(1);
    expect(ptwHistory.items.filter((o: { result: string }) => o.result === 'Committed')).toHaveLength(0);
    const after = await (await page.request.get(`/api/v1/sync/conflicts?vesselId=${vessel}`)).json();
    expect(after.items.some((c: { source: string; resourceId: string; state: string }) => c.source === 'permitToWork' && c.resourceId === permitId && c.state === 'Open')).toBe(false);

    // Work order last (gap finding OFF-10-F1, docs/qa/rad-001-002-acceptance.md): the evidence and the completion statement
    // queued before the reload must be recoverable after an explicit online preparation. Completion is only a request
    // awaiting review; the work order never becomes Completed/Verified from a replay.
    const woRegion = wo.getByRole('region', { name: 'Offline evidence capture', exact: true });
    await woRegion.getByRole('button', { name: 'Prepare for offline', exact: true }).click();
    await expect(woRegion.getByText(/^Pending: \d+$/)).toHaveText(woPending);
    await woRegion.getByRole('button', { name: 'Synchronize now', exact: true }).click();
    await expect(woRegion.getByText('Queue synchronized.', { exact: true })).toBeVisible();
    await expect(woRegion.locator('[data-completion]')).toHaveAttribute('data-completion', 'requested');
    await expect(woRegion.locator('[data-completion]')).toHaveText('Completion requested – awaiting review');
    await expect(wo.getByText(/verified/i).and(wo.locator('[data-completion]'))).toHaveCount(0);
    const requests = await (await page.request.get(`/api/v1/work-order-offline/${workOrder}/completion-requests?vesselId=${vessel}`)).json();
    expect(requests.items).toHaveLength(1);
    expect((await (await page.request.get(`/api/v1/work-orders/${workOrder}/execution?vessel=${vessel}`)).json()).current?.state).toBe('IN_PROGRESS');

    for (const t of [daily, ptw, risk, wo, certs, docs]) await t.close();
}
// Separate manifest: the shared register manifest (cases.ts) never depends on the OFF-10 policy fixture. Selected with
// POSEIDON_REGISTER_MANIFEST=offline-acceptance in lab/register-run.ts.
export const offlineAcceptanceCases = [
    { name: 'offline-24h-acceptance-real-shell-real-api-single-effect-conflict-expiry', run: offlineAcceptance, restricted: false },
] as const satisfies readonly { name: string; run: (page: Page) => Promise<void>; restricted: boolean }[];
