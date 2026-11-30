import { MemoryRouter, Route, Routes } from "react-router-dom";
import { useMediaQuery } from "@mui/material";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "../test-utils";
import ContactEditPage from "./ContactEditPage";
import {
  getContact,
  type ContactSummary,
} from "../api/client";

vi.mock("@mui/material", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@mui/material")>();
  return { ...actual, useMediaQuery: vi.fn() };
});

vi.mock("../api/client", () => ({
  getContact: vi.fn(),
  createContact: vi.fn(),
  updateContact: vi.fn(),
  deleteContact: vi.fn(),
  deletePhoto: vi.fn(),
  uploadPhoto: vi.fn(),
}));

const mockedGetContact = vi.mocked(getContact);
const mockedUseMediaQuery = vi.mocked(useMediaQuery);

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
    dates: [],
    hasPhoto: false,
    ...overrides,
  };
}

function renderEditPage(): void {
  render(
    <MemoryRouter initialEntries={["/contacts/uid123.vcf"]}>
      <Routes>
        <Route path="/contacts/:id" element={<ContactEditPage />} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  // Wide screens (>= sm breakpoint) keep the inline action buttons.
  mockedUseMediaQuery.mockReturnValue(true);
});

describe("ContactEditPage actions", () => {
  it("renders inline save/delete buttons on wide screens", async () => {
    mockedGetContact.mockResolvedValue(contact());
    renderEditPage();
    expect(await screen.findByRole("button", { name: "Сохранить" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Удалить контакт" })).toBeInTheDocument();
    // Exactly one save button: no sticky mobile bar on wide screens.
    expect(screen.queryAllByRole("button", { name: "Сохранить" })).toHaveLength(1);
  });

  it("moves the save/delete actions to a sticky bottom bar on mobile", async () => {
    mockedUseMediaQuery.mockReturnValue(false);
    mockedGetContact.mockResolvedValue(contact());
    renderEditPage();
    expect(await screen.findByRole("button", { name: "Сохранить" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Удалить контакт" })).toBeInTheDocument();
    // The sticky bar is the only place with the actions: the inline
    // bottom-of-form buttons are not rendered on narrow screens.
    expect(screen.queryAllByRole("button", { name: "Сохранить" })).toHaveLength(1);
  });
});
