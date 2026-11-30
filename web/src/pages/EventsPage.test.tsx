import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "../test-utils";
import EventsPage from "./EventsPage";
import {
  listContacts,
  listEvents,
  type ContactEvent,
  type ContactSummary,
} from "../api/client";

vi.mock("../api/client", () => ({
  listEvents: vi.fn(),
  listContacts: vi.fn(),
}));

const mockedListEvents = vi.mocked(listEvents);
const mockedListContacts = vi.mocked(listContacts);

beforeEach(() => {
  vi.clearAllMocks();
});

function event(overrides: Partial<ContactEvent> = {}): ContactEvent {
  return {
    date: "2026-12-05",
    kind: "birthday",
    label: null,
    contactId: "uid123.vcf",
    contactName: "Иван Петров",
    ...overrides,
  };
}

function contact(overrides: Partial<ContactSummary> = {}): ContactSummary {
  return {
    id: "uid123.vcf",
    uid: "uid123",
    etag: '"abc"',
    displayName: "Иван Петров",
    givenName: "Иван",
    familyName: "Петров",
    organization: null,
    phones: [],
    emails: [],
    dates: [{ kind: "birthday", label: null, date: { year: 1990, month: 12, day: 5 } }],
    hasPhoto: false,
    ...overrides,
  };
}

describe("EventsPage", () => {
  it("renders upcoming events grouped with names and kind chips", async () => {
    mockedListEvents.mockResolvedValue([
      event(),
      event({
        date: "2026-12-24",
        kind: "custom",
        label: "Свадьба",
        contactId: "u2.vcf",
        contactName: "Мария Сидорова",
      }),
    ]);
    mockedListContacts.mockResolvedValue([contact()]);
    render(
      <MemoryRouter>
        <EventsPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("Иван Петров")).toBeInTheDocument();
    expect(screen.getByText("Мария Сидорова")).toBeInTheDocument();
    expect(screen.getByText("День рождения")).toBeInTheDocument();
    expect(screen.getByText("Свадьба")).toBeInTheDocument();
    expect(screen.getByText(/5 декабря/)).toBeInTheDocument();
    expect(screen.getByText(/24 декабря/)).toBeInTheDocument();
    expect(screen.getByText("Декабрь 2026")).toBeInTheDocument();
  });

  it("shows the age a person turns for birthdays with a known birth year", async () => {
    mockedListEvents.mockResolvedValue([event({ date: "2026-12-05" })]);
    mockedListContacts.mockResolvedValue([contact()]);
    render(
      <MemoryRouter>
        <EventsPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText(/исполняется 36/)).toBeInTheDocument();
  });

  it("shows the empty state when there are no events", async () => {
    mockedListEvents.mockResolvedValue([]);
    mockedListContacts.mockResolvedValue([]);
    render(
      <MemoryRouter>
        <EventsPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText(/важных дат нет/)).toBeInTheDocument();
  });

  it("requests a 90-day window ending today+90", async () => {
    mockedListEvents.mockResolvedValue([]);
    mockedListContacts.mockResolvedValue([]);
    render(
      <MemoryRouter>
        <EventsPage />
      </MemoryRouter>,
    );
    await screen.findByText(/важных дат нет/);
    expect(mockedListEvents).toHaveBeenCalledTimes(1);
    const [from, to] = mockedListEvents.mock.calls[0]!;
    const diffDays = Math.round((to.getTime() - from.getTime()) / 86400000);
    expect(diffDays).toBe(90);
  });
});
