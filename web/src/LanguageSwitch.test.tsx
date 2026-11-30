import { fireEvent } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "./test-utils";
import LanguageSwitch from "./LanguageSwitch";
import { LOCALE_STORAGE_KEY } from "./i18n";

beforeEach(() => {
  localStorage.clear();
  vi.unstubAllGlobals();
});

describe("LanguageSwitch", () => {
  it("opens a menu with both languages and marks the active one", async () => {
    render(<LanguageSwitch />);
    fireEvent.click(screen.getByRole("button", { name: "Язык" }));
    const menu = await screen.findByRole("menu");
    expect(within(menu).getByText("Русский")).toBeInTheDocument();
    expect(within(menu).getByText("English")).toBeInTheDocument();
    // The default (ru) option is marked as selected.
    expect(within(menu).getByText("Русский").closest("li")).toHaveClass("Mui-selected");
  });

  it("switches to English and persists the choice", async () => {
    render(<LanguageSwitch />);
    fireEvent.click(screen.getByRole("button", { name: "Язык" }));
    const menu = await screen.findByRole("menu");
    fireEvent.click(within(menu).getByText("English"));
    await waitFor(() => expect(localStorage.getItem(LOCALE_STORAGE_KEY)).toBe("en"));
  });
});
