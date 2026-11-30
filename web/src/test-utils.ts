// Shared test helpers: re-export @testing-library/react for tests.
import { createElement, type ReactElement } from "react";
import { render, screen, waitFor, within, act } from "@testing-library/react";
import {
  LocaleContext,
  LOCALE_STORAGE_KEY,
  t as translate,
  type Locale,
  type LocaleState,
} from "./i18n";

export { render, screen, waitFor, within, act };

/** A fixed LocaleState for tests: setLocale only writes localStorage. */
export function localeStateFor(locale: Locale): LocaleState {
  return {
    locale,
    setLocale: (next, persist = true) => {
      if (!persist) return;
      try {
        localStorage.setItem(LOCALE_STORAGE_KEY, next);
      } catch {
        // ignore
      }
    },
    t: (key, params) => translate(locale, key, params),
  };
}

/** Render wrapped in a fixed locale (defaults to ru like the rest of the suite). */
export function renderWithLocale(ui: ReactElement, locale: Locale = "ru") {
  return render(createElement(LocaleContext.Provider, { value: localeStateFor(locale) }, ui));
}
