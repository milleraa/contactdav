import { expect, test, type APIRequestContext } from "@playwright/test";

/**
 * User scenarios against the real stack:
 * the built backend hosts the web/dist bundle; Basic credentials come from playwright.config.
 * Helper data is created through the real API.
 */

async function createContact(api: APIRequestContext, contact: object)
{
    const response = await api.post("/api/contacts", { data: contact });
    expect(response.status()).toBe(201);
    return response.json() as Promise<{ id: string }>;
}

test("creating a contact with dates: appears in the list and the dates calendar", async ({ page }) => {
    // fixed clock: the events window and ages are deterministic regardless of run date
    await page.clock.install({ time: new Date("2026-11-30T10:00:00Z") });
    await page.goto("/#/");

    await page.getByRole("button", { name: "Новый контакт" }).click();
    await page.getByLabel("Отображаемое имя *").fill("Анна Петрова");
    await page.getByLabel("Имя", { exact: true }).fill("Анна");
    await page.getByLabel("Фамилия").fill("Петрова");

    // phone
    await page.getByRole("button", { name: "Добавить" }).first().click();
    const phone = page.getByLabel("Телефоны", { exact: true });
    await phone.fill("+7 900 111-22-33");
    await expect(phone).toHaveValue("+7 900 111-22-33");

    // birthday: December 15, 1990
    await page.getByRole("button", { name: "Добавить" }).last().click();
    await page.getByLabel("День", { exact: true }).first().fill("15");
    await page.getByLabel("Месяц", { exact: true }).first().fill("12");
    // a fresh date defaults to unknown year — uncheck it
    await page.getByLabel("Год неизвестен", { exact: true }).first().uncheck();
    await page.getByLabel("Год", { exact: true }).first().fill("1990");

    // wedding anniversary: January 20, year unknown (default)
    await page.getByRole("button", { name: "Добавить" }).last().click();
    // phones also have a «Тип» select — match by the selected date value
    await page.getByRole("combobox", { name: /Тип День рождения/ }).nth(1).click();
    await page.getByRole("option", { name: "Другое" }).click();
    await page.getByLabel("Название", { exact: true }).fill("Свадьба");
    await page.getByLabel("День", { exact: true }).nth(1).fill("20");
    await page.getByLabel("Месяц", { exact: true }).nth(1).fill("1");

    await page.getByRole("button", { name: "Сохранить" }).click();
    // the form already holds the typed value — wait for navigation to the created contact
    await page.waitForURL(/\/contacts\/.+\.vcf/);
    await expect(page.getByLabel("Отображаемое имя *")).toHaveValue("Анна Петрова");

    // back to the list — like a user
    await page.getByRole("button", { name: "Назад" }).click();
    await expect(page.getByText("Анна Петрова")).toBeVisible();

    // and in the dates calendar: the birthday (with age) and the wedding
    await page.getByRole("button", { name: "Даты" }).click();
    await expect(page.getByText("Анна Петрова").first()).toBeVisible();
    await expect(page.getByText("исполняется 36")).toBeVisible();
    await expect(page.getByText("20 января 2027 г.")).toBeVisible();
    await expect(page.getByText("Свадьба", { exact: true })).toBeVisible();
});

test("search filters the list", async ({ page, request }) => {
    await createContact(request, { displayName: "Иван Смирнов" });
    await createContact(request, { displayName: "Мария Козлова" });

    await page.goto("/#/");
    await expect(page.getByText("Иван Смирнов")).toBeVisible();
    await expect(page.getByText("Мария Козлова")).toBeVisible();

    await page.getByLabel("Поиск").fill("иван"); // case-insensitive
    await expect(page.getByText("Иван Смирнов")).toBeVisible();
    await expect(page.getByText("Мария Козлова")).not.toBeVisible();

    await page.getByLabel("Поиск").fill("козл");
    await expect(page.getByText("Мария Козлова")).toBeVisible();
    await expect(page.getByText("Иван Смирнов")).not.toBeVisible();
});

test("editing: name and birthday update, the calendar follows", async ({ page, request }) => {
    await page.clock.install({ time: new Date("2026-11-30T10:00:00Z") });
    await createContact(request, {
        displayName: "Борис Мишин",
        dates: [{ kind: "birthday", label: null, date: { year: 1980, month: 12, day: 10 } }],
    });

    await page.goto("/#/");
    await page.getByText("Борис Мишин").click();

    // rename + move the birthday to December 25
    await page.getByLabel("Отображаемое имя *").fill("Борис Панин");
    await page.getByLabel("День", { exact: true }).first().fill("25");
    const saved = page.waitForResponse((r) => r.request().method() === "PUT" && new URL(r.url()).pathname.startsWith("/api/contacts/"));
    await page.getByRole("button", { name: "Сохранить" }).click();
    expect((await saved).status()).toBe(200);

    await page.goto("/#/");
    await expect(page.getByText("Борис Панин")).toBeVisible();
    await expect(page.getByText("Борис Мишин")).not.toBeVisible();

    // calendar: same event, new date, age unchanged
    await page.getByRole("button", { name: "Даты" }).click();
    await expect(page.getByText("Борис Панин")).toBeVisible();
    await expect(page.getByText("25 декабря 2026 г.")).toBeVisible();
    await expect(page.getByText("исполняется 46")).toBeVisible(); // age from the birth year
});

test("saving a stale contact preserves the draft and the newer server version", async ({ page, request }) => {
    const { id } = await createContact(request, { displayName: "Original" });
    const path = `/api/contacts/${encodeURIComponent(id)}`;
    await page.goto(`/#/contacts/${encodeURIComponent(id)}`);
    const name = page.getByLabel("Отображаемое имя *");
    await expect(name).toHaveValue("Original");
    await name.fill("Browser draft");

    expect((await request.put(path, { data: { displayName: "Newer server version" } })).status()).toBe(200);
    await page.getByRole("button", { name: "Сохранить" }).click();

    await expect(page.getByRole("alert")).toContainText("Контакт изменился");
    await expect(name).toHaveValue("Browser draft");
    expect(await (await request.get(path)).json()).toMatchObject({ displayName: "Newer server version" });
});

test("deletion: the contact disappears from the list and the calendar", async ({ page, request }) => {
    await page.clock.install({ time: new Date("2026-11-30T10:00:00Z") });
    const { id } = await createContact(request, {
        displayName: "Зина Ветрова",
        dates: [{ kind: "birthday", label: null, date: { year: 1992, month: 12, day: 8 } }],
    });

    await page.goto("/#/");
    await expect(page.getByText("Зина Ветрова")).toBeVisible();
    await page.getByText("Зина Ветрова").click();

    await page.getByRole("button", { name: "Удалить контакт" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByText("Удалить контакт?")).toBeVisible();
    await dialog.getByRole("button", { name: "Удалить", exact: true }).click();

    await expect(page).toHaveURL(/\/#\/$/);
    expect((await request.get(`/api/contacts/${encodeURIComponent(id)}`)).status()).toBe(404);
    await expect(page.getByText("Зина Ветрова", { exact: true })).not.toBeVisible();

    const events = page.waitForResponse((r) => new URL(r.url()).pathname === "/api/events");
    await page.goto("/#/events");
    const response = await events;
    expect(response.ok()).toBe(true);
    expect(await response.json()).not.toContainEqual(expect.objectContaining({ contactId: id }));
});
