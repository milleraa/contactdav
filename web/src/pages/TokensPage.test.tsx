import { fireEvent } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { useMediaQuery } from "@mui/material";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "../test-utils";
import TokensPage from "./TokensPage";
import {
  createToken,
  deleteToken,
  listTokens,
  type AppToken,
  type AppTokenCreated,
} from "../api/client";

vi.mock("@mui/material", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@mui/material")>();
  return { ...actual, useMediaQuery: vi.fn() };
});

vi.mock("../api/client", () => ({
  listTokens: vi.fn(),
  createToken: vi.fn(),
  deleteToken: vi.fn(),
}));

const mockedListTokens = vi.mocked(listTokens);
const MockedCreateToken = vi.mocked(createToken);
const mockedDeleteToken = vi.mocked(deleteToken);
const mockedUseMediaQuery = vi.mocked(useMediaQuery);

function token(overrides: Partial<AppToken> = {}): AppToken {
  return {
    id: "t1",
    name: "DAVx5-телефон",
    prefix: "davx_abc123",
    createdAt: "2026-11-01T10:30:00",
    lastUsedAt: "2026-11-20T12:00:00",
    ...overrides,
  };
}

function createdToken(overrides: Partial<AppTokenCreated> = {}): AppTokenCreated {
  return { ...token(), secret: "top-secret-123", ...overrides };
}

beforeEach(() => {
  vi.clearAllMocks();
  // Wide-screen layout by default, so existing tests exercise the table view.
  mockedUseMediaQuery.mockReturnValue(true);
});

describe("TokensPage", () => {
  it("renders the table layout on wide screens", async () => {
    mockedListTokens.mockResolvedValue([token()]);
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    expect(await screen.findByRole("table")).toBeInTheDocument();
    expect(screen.queryByRole("list")).not.toBeInTheDocument();
  });

  it("renders a card list on narrow screens with the same data and delete", async () => {
    mockedUseMediaQuery.mockReturnValue(false);
    mockedListTokens.mockResolvedValue([
      token(),
      token({
        id: "t2",
        name: "KOrganizer",
        prefix: "korg_xyz",
        createdAt: "2026-11-25T09:15:00",
        lastUsedAt: null,
      }),
    ]);
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("DAVx5-телефон")).toBeInTheDocument();
    // No table on narrow screens; the mobile list shows the same data.
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByText("KOrganizer")).toBeInTheDocument();
    expect(screen.getByText("davx_abc123")).toBeInTheDocument();
    expect(screen.getByText(/Создан: 01\.11\.2026 10:30/)).toBeInTheDocument();
    expect(screen.getByText("ещё не использовался")).toBeInTheDocument();
    expect(screen.getAllByLabelText("Удалить")).toHaveLength(2);

    // Deleting from the mobile list goes through the same confirm dialog.
    fireEvent.click(screen.getAllByLabelText("Удалить")[0]!);
    const confirmDialog = await screen.findByRole("dialog");
    expect(within(confirmDialog).getByText("Удалить токен?")).toBeInTheDocument();
  });

  it("renders the app bar with the create button and token rows", async () => {
    mockedListTokens.mockResolvedValue([
      token(),
      token({
        id: "t2",
        name: "KOrganizer",
        prefix: "korg_xyz",
        createdAt: "2026-11-25T09:15:00",
        lastUsedAt: null,
      }),
    ]);
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    expect(screen.getByText("Токены")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Назад" })).toBeInTheDocument();
    expect(await screen.findByText("DAVx5-телефон")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Создать токен" })).toBeInTheDocument();
    expect(screen.getByText("KOrganizer")).toBeInTheDocument();
    expect(screen.getByText("davx_abc123")).toBeInTheDocument();
    expect(screen.getByText("korg_xyz")).toBeInTheDocument();
    // createdAt / lastUsedAt formatted as local date+time.
    expect(screen.getByText("01.11.2026 10:30")).toBeInTheDocument();
    expect(screen.getByText("25.11.2026 09:15")).toBeInTheDocument();
    expect(screen.getByText("20.11.2026 12:00")).toBeInTheDocument();
    // The never-used token shows the placeholder instead of a date.
    expect(screen.getByText("ещё не использовался")).toBeInTheDocument();
    expect(screen.getAllByLabelText("Удалить")).toHaveLength(2);
  });

  it("shows the empty state when there are no tokens", async () => {
    mockedListTokens.mockResolvedValue([]);
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    expect(
      await screen.findByText("Нет токенов. Создайте токен для DAVx5/KOrganizer."),
    ).toBeInTheDocument();
  });

  it("deletes a token after confirmation and removes it from the table", async () => {
    mockedListTokens.mockResolvedValue([token(), token({ id: "t2", name: "KOrganizer" })]);
    mockedDeleteToken.mockResolvedValue(undefined);
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    await screen.findByText("DAVx5-телефон");

    fireEvent.click(screen.getAllByLabelText("Удалить")[0]!);
    const confirmDialog = await screen.findByRole("dialog");
    expect(within(confirmDialog).getByText("Удалить токен?")).toBeInTheDocument();
    fireEvent.click(within(confirmDialog).getByRole("button", { name: "Удалить" }));

    await waitFor(() => expect(mockedDeleteToken).toHaveBeenCalledWith("t1"));
    await waitFor(() => expect(screen.queryByText("DAVx5-телефон")).not.toBeInTheDocument());
    expect(screen.getByText("KOrganizer")).toBeInTheDocument();
  });

  it("shows the backend error when deleting the last token fails with 409", async () => {
    mockedListTokens.mockResolvedValue([token()]);
    mockedDeleteToken.mockRejectedValue(
      new Error("HTTP 409: Нельзя удалить последний токен"),
    );
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    await screen.findByText("DAVx5-телефон");

    fireEvent.click(screen.getByLabelText("Удалить"));
    const confirmDialog = await screen.findByRole("dialog");
    fireEvent.click(within(confirmDialog).getByRole("button", { name: "Удалить" }));

    expect(await screen.findByText(/Нельзя удалить последний токен/)).toBeInTheDocument();
    // The token stays in the list after a failed delete.
    expect(screen.getByText("DAVx5-телефон")).toBeInTheDocument();
  });

  it("creates a token and shows the one-time secret dialog", async () => {
    mockedListTokens.mockResolvedValue([]);
    MockedCreateToken.mockResolvedValue(createdToken());
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    await screen.findByText(/Нет токенов/);

    fireEvent.click(screen.getByRole("button", { name: "Создать токен" }));
    fireEvent.change(await screen.findByLabelText("Название"), {
      target: { value: "DAVx5-телефон" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Создать" }));

    await waitFor(() => expect(MockedCreateToken).toHaveBeenCalledWith("DAVx5-телефон"));
    expect(await screen.findByText("top-secret-123")).toBeInTheDocument();
    expect(
      screen.getByText(/Скопируйте секрет сейчас — он больше не будет показан/),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Скопировать" })).toBeInTheDocument();
    // The list is refreshed after creation.
    await waitFor(() => expect(mockedListTokens).toHaveBeenCalledTimes(2));
  });

  it("copies the secret to the clipboard and confirms", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText },
      configurable: true,
    });

    mockedListTokens.mockResolvedValue([]);
    MockedCreateToken.mockResolvedValue(createdToken());
    render(
      <MemoryRouter>
        <TokensPage />
      </MemoryRouter>,
    );
    await screen.findByText(/Нет токенов/);

    fireEvent.click(screen.getByRole("button", { name: "Создать токен" }));
    fireEvent.change(await screen.findByLabelText("Название"), {
      target: { value: "KOrganizer" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Создать" }));
    fireEvent.click(await screen.findByRole("button", { name: "Скопировать" }));

    await waitFor(() => expect(writeText).toHaveBeenCalledWith("top-secret-123"));
    expect(await screen.findByText("Скопировано")).toBeInTheDocument();
  });
});
