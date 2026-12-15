import { expect, type Page } from '@playwright/test';
// The language selector is in the top bar; on a phone (<= 640 px) with a signed-in person it is in that person's menu instead.
// One instance is visible at any width. The menu is closed again, so the caller continues from the page.
export async function chooseLanguage(page: Page, locale: string) {
    const select = page.getByRole('combobox', { name: /^(Dil seçin|Choose language|اختر اللغة)$/ }), menu = page.locator('.user-menu__trigger');
    await expect(async () => {
        if (await select.count() === 0) await menu.click({ timeout: 1000 });
        await select.selectOption(locale, { timeout: 1000 });
    }).toPass({ timeout: 10000 });
    if (await menu.count() && await menu.getAttribute('aria-expanded') === 'true') await menu.click();
}
