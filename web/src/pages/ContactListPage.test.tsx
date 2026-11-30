import { waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, renderWithLocale, screen } from "../test-utils";
import ContactListPage from "./ContactListPage";
import { listContacts, type ContactSummary } from "../api/client";

vi.mock("../api/client", () => ({
  listContacts: vi.fn(),
}));

const mockedListContacts = vi.mocked(listContacts);

function contact(overrides: Partial<ContactSummary> = {}): ContactSummary {
  return {
    id: "uid123.vcf",
    uid: "uid123",
    etag: '"abc"',
    displayName: "Иван Петров",
    givenName: "Иван",
    familyName: "Петров",
    organization: "Acme",
    phones: [{ label: "mobile", value: "+7 900 123-45-67" }],
    emails: [{ label: "home", value: "ivan@example.com" }],
    dates: [
      { kind: "birthday", label: null, date: { year: 1990, month: 5, day: 20 } },
    ],
    hasPhoto: false,
    ...overrides,
  };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe("ContactListPage", () => {
  it("renders the app bar, search field and the new-contact button", async () => {
    mockedListContacts.mockResolvedValue([]);
    render(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
    );
    expect(screen.getByText("Контакты")).toBeInTheDocument();
    expect(screen.getByLabelText("Поиск")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Новый контакт" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Даты" })).toBeInTheDocument();
    await waitFor(() => expect(mockedListContacts).toHaveBeenCalledWith(""));
  });

  it("shows contact names and first phone numbers", async () => {
    mockedListContacts.mockResolvedValue([
      contact(),
      contact({
        id: "u2.vcf",
        displayName: "Мария Сидорова",
        phones: [{ label: "home", value: "+7 999 000-11-22" }],
        dates: [],
      }),
    ]);
    render(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("Иван Петров")).toBeInTheDocument();
    expect(screen.getByText("+7 900 123-45-67")).toBeInTheDocument();
    expect(screen.getByText("Мария Сидорова")).toBeInTheDocument();
    expect(screen.getByText("+7 999 000-11-22")).toBeInTheDocument();
  });

  it("shows a birthday chip with the formatted date", async () => {
    mockedListContacts.mockResolvedValue([contact()]);
    render(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("Иван Петров")).toBeInTheDocument();
    expect(screen.getByText(/20 мая/)).toBeInTheDocument();
    expect(screen.getByText(/лет/)).toBeInTheDocument();
  });

  it("shows an empty-list message when there are no contacts", async () => {
    mockedListContacts.mockResolvedValue([]);
    render(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("Список контактов пуст")).toBeInTheDocument();
  });

  it("shows an error alert when the API fails", async () => {
    mockedListContacts.mockRejectedValue(new Error("HTTP 500: boom"));
    render(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText(/HTTP 500/)).toBeInTheDocument();
  });
});

describe("ContactListPage (en)", () => {
  it("renders English strings when the locale is forced to en", async () => {
    mockedListContacts.mockResolvedValue([]);
    renderWithLocale(
      <MemoryRouter>
        <ContactListPage />
      </MemoryRouter>,
      "en",
    );
    expect(await screen.findByText("Contacts")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "New contact" })).toBeInTheDocument();
    expect(screen.getByLabelText("Search")).toBeInTheDocument();
    expect(await screen.findByText("The contact list is empty")).toBeInTheDocument();
  });
});
