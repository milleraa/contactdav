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

    // The sticky action bar keeps Save reachable on mobile.
    await page.getByRole("button", { name: "Новый контакт" }).click();
    await page.getByLabel("Отображаемое имя *").fill("Мобильный Тест");
    await page.getByRole("button", { name: "Сохранить" }).click();
    await page.waitForURL(/\/contacts\/.+\.vcf/);
    await expect(page.getByLabel("Отображаемое имя *")).toHaveValue("Мобильный Тест");

    // Return to the contact list and open the Dates page.
    await page.getByRole("button", { name: "Назад" }).click();
    await page.getByRole("button", { name: "Даты" }).click();
    await expect(page.getByText("Ближайшие 90 дней: важных дат нет")).toBeVisible();
});

for (const width of [320, 390, 600, 1440]) {
    test(`fields with a type selector do not overlap at ${width}px`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        await page.goto("/#/contacts/new");
        const add = page.getByRole("button", { name: "Добавить", exact: true });
        await add.nth(0).click();
        await add.nth(1).click();
        await add.nth(2).click();

        const types = page.getByRole("combobox", { name: /Тип/ });
        await types.nth(2).click();
        await page.getByRole("option", { name: "Другое", exact: true }).click();

        const fields = [
            ["Телефоны", "+7 921 111-22-33"],
            ["Email", "anna@example.com"],
            ["Название", "Свадьба"],
        ] as const;
        for (const [index, [label, text]] of fields.entries()) {
            const value = page.getByRole("textbox", { name: label, exact: true });
            await value.fill(text);
            const typeBox = (await types.nth(index).boundingBox())!;
            const valueBox = (await value.boundingBox())!;
            if (width >= 600) {
                expect(valueBox.y).toBeCloseTo(typeBox.y);
                expect(valueBox.x).toBeGreaterThan(typeBox.x + typeBox.width);
            } else {
                // Leave enough room for the floating label above the value field.
                expect(valueBox.y - (typeBox.y + typeBox.height)).toBeGreaterThanOrEqual(12);
            }
        }
        expect(await page.evaluate(() => document.documentElement.scrollWidth))
            .toBeLessThanOrEqual(width);
    });
}
