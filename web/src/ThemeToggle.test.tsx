import { fireEvent } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "./test-utils";
import ThemeToggle from "./ThemeToggle";
import { THEME_STORAGE_KEY } from "./theme";

beforeEach(() => {
  localStorage.clear();
});

afterEach(() => {
  vi.unstubAllGlobals();
});

function stubMatchMedia(matches = false): void {
  vi.stubGlobal(
    "matchMedia",
    vi.fn(() => ({ matches, addEventListener: vi.fn(), removeEventListener: vi.fn() })),
  );
}

function hoverTooltip(button: HTMLElement): void {
  // MUI Tooltip opens on hover; mousemove makes sure the enter fires.
  fireEvent.mouseOver(button);
  fireEvent.mouseMove(button);
}

describe("ThemeToggle", () => {
  it("shows the cycle button with the current mode state", async () => {
    stubMatchMedia();
    localStorage.setItem(THEME_STORAGE_KEY, "light");
    render(<ThemeToggle />);
    const button = screen.getByRole("button", { name: "Сменить тему" });
    hoverTooltip(button);
    expect(await screen.findByText("Тема: светлая")).toBeInTheDocument();
  });

  it("advances light -> dark on click and persists the choice", async () => {
    stubMatchMedia();
    localStorage.setItem(THEME_STORAGE_KEY, "light");
    render(<ThemeToggle />);
    const button = screen.getByRole("button", { name: "Сменить тему" });

    hoverTooltip(button);
    expect(await screen.findByText("Тема: светлая")).toBeInTheDocument();

    fireEvent.click(button);
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe("dark");
    hoverTooltip(button);
    expect(await screen.findByText("Тема: тёмная")).toBeInTheDocument();
  });

  it("cycles from the default system mode to light", async () => {
    stubMatchMedia();
    render(<ThemeToggle />);
    const button = screen.getByRole("button", { name: "Сменить тему" });

    hoverTooltip(button);
    expect(await screen.findByText("Тема: системная")).toBeInTheDocument();

    fireEvent.click(button);
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe("light");
  });
});
