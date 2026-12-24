import { readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): the offline shell precaches TR/EN only and caches the language the person selected.
// Real Chromium, the real built offline-shell.js service worker and real network loss (context.setOffline). Online, German is
// selected; offline, a reload still shows German. A language that was never selected online falls back to English with a notice.
// This is public static shell behaviour only: no API response is needed or cached.
const labels = (locale: string) => JSON.parse(readFileSync(new URL(`../../../frontend/src/i18n/labels/${locale}.json`, import.meta.url), 'utf8')) as Record<string, string>;
const record = '/app/work-order-center/11111111-1111-4111-8111-111111111111';
test.use({ serviceWorkers: 'allow' });

async function languageCached(page: Page, locale: string) {
  return page.evaluate(async code => {
    for (const name of await caches.keys()) {
      if (!name.startsWith('poseidon.offline.static.')) continue;
      const paths = (await (await caches.open(name)).keys()).map(request => new URL(request.url).pathname);
      if (paths.some(path => path.startsWith(`/assets/${code}-`)) && paths.some(path => path.startsWith(`/assets/help-${code}-`))) return true;
    }
    return false;
  }, locale);
}

test('OFFLINE-LOCALE-01: German selected online is shown after an offline reload; an uncached language falls back to English with a notice', async ({ page, context }) => {
  test.setTimeout(90_000);
  await page.goto(record);
  // The app registers this worker when offline use is prepared (prepareOfflineShell); the test does the same registration directly.
  await page.evaluate(async () => {
    await navigator.serviceWorker.register('/offline-shell.js', { scope: '/app/', updateViaCache: 'none' });
    await navigator.serviceWorker.ready;
  });
  await page.reload();
  await expect.poll(() => page.evaluate(() => navigator.serviceWorker.controller !== null)).toBe(true);
  // Only the shell (with TR + EN) is precached; German is not there yet.
  expect(await languageCached(page, 'de')).toBe(false);

  const selector = page.getByRole('combobox').first();
  await selector.selectOption('de');
  await expect(page.locator('html')).toHaveAttribute('lang', 'de');
  await expect.poll(() => languageCached(page, 'de'), { timeout: 30_000 }).toBe(true);

  await context.setOffline(true);
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('lang', 'de');
  await expect(page.locator('.enterprise-brand small')).toHaveText(labels('de').maritimeOperations);
  await expect(page.getByTestId('language-fallback-notice')).toHaveCount(0);

  // French was never selected online on this device: English with a visible notice, never blank strings.
  await page.evaluate(() => localStorage.setItem('poseidon.locale', 'fr'));
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  await expect(page.locator('.enterprise-brand small')).toHaveText(labels('en').maritimeOperations);
  await expect(page.getByTestId('language-fallback-notice')).toContainText('Français');
  expect(await page.evaluate(() => localStorage.getItem('poseidon.locale'))).toBe('fr');
  await context.setOffline(false);
});
