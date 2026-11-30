import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { THEME_STORAGE_KEY, buildTheme, resolveMode, useThemeMode } from "./theme";

beforeEach(() => {
  localStorage.clear();
});

afterEach(() => {
  vi.unstubAllGlobals();
});

/** Stub window.matchMedia with a fixed `matches` result. */
function stubMatchMedia(matches: boolean): ReturnType<typeof vi.fn> {
  const fn = vi.fn(() => ({
    matches,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  }));
  vi.stubGlobal("matchMedia", fn);
  return fn;
}

describe("resolveMode", () => {
  it("maps light and dark directly, ignoring the media query", () => {
    const mm = stubMatchMedia(true);
    expect(resolveMode("light", mm)).toBe("light");
    expect(resolveMode("dark", mm)).toBe("dark");
  });

  it("consults prefers-color-scheme for the system mode", () => {
    expect(resolveMode("system", stubMatchMedia(true))).toBe("dark");
    expect(resolveMode("system", stubMatchMedia(false))).toBe("light");
  });

  it("queries the dark media query", () => {
    const mm = stubMatchMedia(false);
    resolveMode("system", mm);
    expect(mm).toHaveBeenCalledWith("(prefers-color-scheme: dark)");
  });
});

describe("useThemeMode", () => {
  it("defaults to system (resolved light) when storage is empty", () => {
    stubMatchMedia(false);
    const { result } = renderHook(() => useThemeMode());
    expect(result.current.mode).toBe("system");
    expect(result.current.resolved).toBe("light");
  });

  it("reads the persisted mode from localStorage", () => {
    stubMatchMedia(true);
    localStorage.setItem(THEME_STORAGE_KEY, "dark");
    const { result } = renderHook(() => useThemeMode());
    expect(result.current.mode).toBe("dark");
    expect(result.current.resolved).toBe("dark");
  });

  it("ignores unknown stored values", () => {
    stubMatchMedia(false);
    localStorage.setItem(THEME_STORAGE_KEY, "neon");
    const { result } = renderHook(() => useThemeMode());
    expect(result.current.mode).toBe("system");
  });

  it("resolves the persisted system mode via matchMedia", () => {
    stubMatchMedia(true);
    localStorage.setItem(THEME_STORAGE_KEY, "system");
    const { result } = renderHook(() => useThemeMode());
    expect(result.current.resolved).toBe("dark");
  });

  it("setMode updates the mode and persists it", () => {
    stubMatchMedia(false);
    const { result } = renderHook(() => useThemeMode());
    act(() => result.current.setMode("dark"));
    expect(result.current.mode).toBe("dark");
    expect(result.current.resolved).toBe("dark");
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe("dark");
  });

  it("follows live system-preference changes while in system mode", () => {
    const listeners: Array<() => void> = [];
    const mql = {
      matches: false,
      addEventListener: (_type: string, cb: () => void) => {
        listeners.push(cb);
      },
      removeEventListener: vi.fn(),
    };
    vi.stubGlobal("matchMedia", vi.fn(() => mql));
    const { result } = renderHook(() => useThemeMode());
    expect(result.current.resolved).toBe("light");

    act(() => {
      mql.matches = true;
      for (const cb of listeners) cb();
    });
    expect(result.current.resolved).toBe("dark");
  });
});

describe("buildTheme", () => {
  it("builds a light theme", () => {
    expect(buildTheme("light").palette.mode).toBe("light");
  });

  it("builds a dark theme with a primary that reads well on dark surfaces", () => {
    const theme = buildTheme("dark");
    expect(theme.palette.mode).toBe("dark");
    expect(theme.palette.primary.main).toBe("#90caf9");
  });
});
