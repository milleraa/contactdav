import { expect, test, type APIRequestContext } from "@playwright/test";

/**
 * Generates README screenshots. Run on demand:
 *   SHOTS=1 npx playwright test screenshots.spec.ts
 */

test.skip(!process.env.SHOTS, "only on demand: SHOTS=1 npx playwright test screenshots.spec.ts");

async function seed(api: APIRequestContext) {
    await api.post("/api/contacts", {
        data: {
            displayName: "Анна Петрова",
            givenName: "Анна",
            familyName: "Петрова",
            organization: "Ромашка",
            phones: [{ label: "mobile", value: "+7 921 111-22-33" }],
            emails: [{ label: "home", value: "anna@example.com" }],
            dates: [
                { kind: "birthday", label: null, date: { year: 1990, month: 12, day: 15 } },
                { kind: "custom", label: "Свадьба", date: { year: null, month: 1, day: 20 } },
            ],
        },
    });
    await api.post("/api/contacts", {
        data: {
            displayName: "Борис Панин",
            phones: [{ label: "work", value: "+7 495 200-30-40" }],
            dates: [{ kind: "birthday", label: null, date: { year: 1980, month: 12, day: 25 } }],
        },
    });
    await api.post("/api/contacts", {
        data: {
            displayName: "Мария Козлова",
            emails: [{ label: "home", value: "maria@example.com" }],
            dates: [{ kind: "birthday", label: null, date: { year: 1995, month: 1, day: 8 } }],
        },
    });
    await api.post("/api/contacts", {
        data: {
            displayName: "Иван Смирнов",
            phones: [{ label: "mobile", value: "+7 900 555-66-77" }],
            dates: [
                { kind: "birthday", label: null, date: { year: 1972, month: 2, day: 3 } },
                { kind: "anniversary", label: null, date: { year: 2001, month: 2, day: 14 } },
            ],
        },
    });
}

test("generate README screenshots", async ({ page, request }) => {
    await page.clock.install({ time: new Date("2026-11-30T10:00:00Z") });
    await seed(request);
    await page.setViewportSize({ width: 1440, height: 900 });

    // list, light theme
    await page.goto("/#/");
    await expect(page.getByText("Анна Петрова").first()).toBeVisible();
    await page.screenshot({ path: "../docs/screenshots/list-light.png" });

    // list, dark theme (persisted preference; hash-only goto does not reload the SPA)
    await page.evaluate(() => localStorage.setItem("contactdav-theme", "dark"));
    await page.reload();
    await expect(page.getByText("Анна Петрова").first()).toBeVisible();
    await page.screenshot({ path: "../docs/screenshots/list-dark.png" });

    // upcoming dates
    await page.evaluate(() => localStorage.setItem("contactdav-theme", "light"));
    await page.reload();
    await page.getByRole("button", { name: "Даты" }).click();
    await expect(page.getByText("Анна Петрова").first()).toBeVisible();
    await page.screenshot({ path: "../docs/screenshots/events-light.png" });

    // contact editor with dates — via the event row
    await page.getByText("Анна Петрова").first().click();
    await expect(page.getByLabel("Отображаемое имя *")).toHaveValue("Анна Петрова");
    await page.screenshot({ path: "../docs/screenshots/edit-light.png", fullPage: true });
});
