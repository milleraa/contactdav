// Theme mode handling: persisted user preference, system-preference
// resolution and the actual MUI theme construction.
import { createContext, useContext, useEffect, useState } from "react";
import { createTheme } from "@mui/material";

export type ThemeMode = "light" | "dark" | "system";

export type ResolvedMode = "light" | "dark";

export const THEME_STORAGE_KEY = "contactdav-theme";

export interface MediaQueryLike {
  matches: boolean;
}

export type MatchMediaFn = (query: string) => MediaQueryLike;

function defaultMatchMedia(query: string): MediaQueryLike {
  if (typeof window !== "undefined" && typeof window.matchMedia === "function") {
    return window.matchMedia(query);
  }
  return { matches: false };
}

/** Map a mode to an actual palette; "system" consults prefers-color-scheme. */
export function resolveMode(mode: ThemeMode, matchMedia: MatchMediaFn = defaultMatchMedia): ResolvedMode {
  if (mode === "system") {
    return matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }
  return mode;
}

export function buildTheme(resolved: ResolvedMode) {
  return createTheme({
    palette: {
      mode: resolved,
      // MUI's dark palette already uses dark surfaces (#121212); just make the
      // primary explicit so it always reads well on them.
      ...(resolved === "dark" ? { primary: { main: "#90caf9" } } : {}),
    },
  });
}

export interface ThemeModeState {
  mode: ThemeMode;
  resolved: ResolvedMode;
  setMode: (mode: ThemeMode) => void;
}

function readStoredMode(): ThemeMode {
  try {
    const value = localStorage.getItem(THEME_STORAGE_KEY);
    if (value === "light" || value === "dark" || value === "system") return value;
  } catch {
    // localStorage unavailable: fall back to the default
  }
  return "system";
}

/** Persisted theme mode (localStorage, default "system") + live resolved mode. */
export function useThemeMode(): ThemeModeState {
  const [mode, setModeState] = useState<ThemeMode>(readStoredMode);
  const [resolved, setResolved] = useState<ResolvedMode>(() => resolveMode(mode));

  // Recompute the resolved mode; while in "system" follow the OS preference
  // live via the matchMedia change listener.
  useEffect(() => {
    setResolved(resolveMode(mode));
    if (mode !== "system") return;
    if (typeof window === "undefined" || typeof window.matchMedia !== "function") return;
    const mql = window.matchMedia("(prefers-color-scheme: dark)");
    if (typeof mql.addEventListener !== "function") return;
    const onChange = () => setResolved(resolveMode(mode));
    mql.addEventListener("change", onChange);
    return () => {
      mql.removeEventListener("change", onChange);
    };
  }, [mode]);

  const setMode = (next: ThemeMode) => {
    setModeState(next);
    try {
      localStorage.setItem(THEME_STORAGE_KEY, next);
    } catch {
      // persisting is best-effort
    }
  };

  return { mode, resolved, setMode };
}

/**
 * Shared theme state: App provides it via ThemeModeContext so the ThemeProvider
 * and the app-bar toggles stay in sync. Falls back to a local hook (tests,
 * standalone page renders).
 */
export const ThemeModeContext = createContext<ThemeModeState | null>(null);

export function useThemeModeState(): ThemeModeState {
  const fromContext = useContext(ThemeModeContext);
  const local = useThemeMode();
  return fromContext ?? local;
}
