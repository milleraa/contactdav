import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "./test-utils";
import App from "./App";
import { authStatus, listContacts } from "./api/client";
import { LOCALE_STORAGE_KEY } from "./i18n";

// App pulls in every page, so the client mock must cover all client exports
// the pages import at module level.
vi.mock("./api/client", () => ({
  authStatus: vi.fn(),
  listContacts: vi.fn(),
  getContact: vi.fn(),
  createContact: vi.fn(),
  updateContact: vi.fn(),
  deleteContact: vi.fn(),
  uploadPhoto: vi.fn(),
  deletePhoto: vi.fn(),
  listEvents: vi.fn(),
  listTokens: vi.fn(),
  createToken: vi.fn(),
  deleteToken: vi.fn(),
}));

const mockedAuthStatus = vi.mocked(authStatus);
const mockedListContacts = vi.mocked(listContacts);

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  document.title = "";
});

describe("App boot locale", () => {
  it("falls back to the server locale when nothing is stored", async () => {
    mockedAuthStatus.mockResolvedValue({ authenticated: false, name: null, locale: "en" });
    mockedListContacts.mockResolvedValue([]);
    render(<App />);
    expect(await screen.findByText("Contacts")).toBeInTheDocument();
    expect(document.title).toBe("Contacts");
    // The server default must not be persisted as a user choice.
    expect(localStorage.getItem(LOCALE_STORAGE_KEY)).toBeNull();
  });

  it("prefers the stored locale over the server default", async () => {
    localStorage.setItem(LOCALE_STORAGE_KEY, "en");
    mockedAuthStatus.mockResolvedValue({ authenticated: false, name: null, locale: "ru" });
    mockedListContacts.mockResolvedValue([]);
    render(<App />);
    expect(await screen.findByText("Contacts")).toBeInTheDocument();
  });

  it("uses Russian by default with the ru server locale", async () => {
    mockedAuthStatus.mockResolvedValue({ authenticated: false, name: null, locale: "ru" });
    mockedListContacts.mockResolvedValue([]);
    render(<App />);
    expect(await screen.findByText("Контакты")).toBeInTheDocument();
    expect(document.title).toBe("Контакты");
  });
});
