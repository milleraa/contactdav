import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { LOCALE_STORAGE_KEY, messages, t, useLocale } from "./i18n";

beforeEach(() => {
  localStorage.clear();
});

describe("messages dictionary", () => {
  it("has identical key sets for ru and en", () => {
    expect(Object.keys(messages.en).sort()).toEqual(Object.keys(messages.ru).sort());
  });
});

describe("t", () => {
  it("translates the same key in both locales", () => {
    expect(t("ru", "login.login")).toBe("Войти");
    expect(t("en", "login.login")).toBe("Sign in");
  });

  it("substitutes {name}-style params", () => {
    expect(t("ru", "contact.edit.deleteText", { name: "Иван" })).toContain("Иван");
    expect(t("en", "tokens.deleteText", { name: "phone" })).toContain("phone");
    expect(t("ru", "events.turns", { age: 36 })).toBe("исполняется 36");
  });

  it("returns the key itself when it is unknown", () => {
    expect(t("en", "no.such.key")).toBe("no.such.key");
  });
});

describe("useLocale", () => {
  it("defaults to ru when nothing is stored", () => {
    const { result } = renderHook(() => useLocale());
    expect(result.current.locale).toBe("ru");
    expect(result.current.t("login.login")).toBe("Войти");
  });

  it("reads the persisted locale", () => {
    localStorage.setItem(LOCALE_STORAGE_KEY, "en");
    const { result } = renderHook(() => useLocale());
    expect(result.current.locale).toBe("en");
    expect(result.current.t("login.login")).toBe("Sign in");
  });

  it("ignores unknown stored values", () => {
    localStorage.setItem(LOCALE_STORAGE_KEY, "de");
    const { result } = renderHook(() => useLocale());
    expect(result.current.locale).toBe("ru");
  });

  it("setLocale persists the choice to localStorage", () => {
    const { result } = renderHook(() => useLocale());
    act(() => result.current.setLocale("en"));
    expect(result.current.locale).toBe("en");
    expect(localStorage.getItem(LOCALE_STORAGE_KEY)).toBe("en");
  });

  it("setLocale can change the state without persisting (server default)", () => {
    const { result } = renderHook(() => useLocale());
    act(() => result.current.setLocale("en", false));
    expect(result.current.locale).toBe("en");
    expect(localStorage.getItem(LOCALE_STORAGE_KEY)).toBeNull();
  });
});
