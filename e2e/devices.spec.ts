import { expect, test } from "@playwright/test";

test("theme switching (light/dark) persists across reloads", async ({ page }) => {
    await page.goto("/#/");
    await expect(page.getByRole("button", { name: "Новый контакт" })).toBeVisible();

    const body = page.locator("body");
    const background = async () => body.evaluate((el) => getComputedStyle(el).backgroundColor);
    const lightBefore = await background();
    expect(await page.evaluate(() => localStorage.getItem("contactdav-theme"))).toBe(null); // system by default

    // cycle: system → light
    await page.getByRole("button", { name: "Сменить тему" }).click();
    expect(await page.evaluate(() => localStorage.getItem("contactdav-theme"))).toBe("light");

    // light → dark: the background must turn dark
    await page.getByRole("button", { name: "Сменить тему" }).click();
    expect(await page.evaluate(() => localStorage.getItem("contactdav-theme"))).toBe("dark");
    await expect.poll(background).not.toBe(lightBefore);

    // reload keeps the choice
    await page.reload();
    expect(await page.evaluate(() => localStorage.getItem("contactdav-theme"))).toBe("dark");
    expect(await background()).not.toBe(lightBefore);
});

test("language switch to English persists", async ({ page }) => {
    await page.goto("/#/");
    await expect(page.getByRole("button", { name: "Новый контакт" })).toBeVisible();

    await page.getByRole("button", { name: "Язык" }).click();
    await page.getByRole("menuitem", { name: "English" }).click();

    await expect(page.getByRole("button", { name: "New contact" })).toBeVisible();
    expect(await page.evaluate(() => localStorage.getItem("contactdav-locale"))).toBe("en");

    // reload keeps the choice
    await page.reload();
    await expect(page.getByRole("button", { name: "New contact" })).toBeVisible();
});

test("mobile viewport (390×844): list and creation form work", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/#/");

    // no horizontal scrolling
    const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    expect(overflow).toBeLessThanOrEqual(0);

    // create a contact from the mobile form: «Сохранить» stays reachable (sticky bar)
    await page.getByRole("button", { name: "Новый контакт" }).click();
    await page.getByLabel("Отображаемое имя *").fill("Мобильный Тест");
    await page.getByRole("button", { name: "Сохранить" }).click();
    await page.waitForURL(/\/contacts\/.+\.vcf/);
    await expect(page.getByLabel("Отображаемое имя *")).toHaveValue("Мобильный Тест");

    // назад и на страницу «Даты»
    await page.getByRole("button", { name: "Назад" }).click();
    await page.getByRole("button", { name: "Даты" }).click();
    await expect(page.getByText("Ближайшие 90 дней: важных дат нет")).toBeVisible();
});
