// Bilingual UI strings: a flat ru/en dictionary with {param} substitution.
import { createContext, useContext, useState } from "react";

export type Locale = "ru" | "en";

export const LOCALE_STORAGE_KEY = "contactdav-locale";

// NOTE: keep the ru and en key sets identical (a unit test enforces this).
export const messages: Record<Locale, Record<string, string>> = {
  ru: {
    "app.title": "Контакты",
    "common.loading": "Загрузка…",
    "common.loadError": "Ошибка загрузки",
    "common.cancel": "Отмена",
    "common.close": "Закрыть",
    "common.create": "Создать",
    "common.delete": "Удалить",
    "common.add": "Добавить",
    "common.back": "Назад",
    "common.save": "Сохранить",
    "common.saving": "Сохранение…",
    "common.type": "Тип",
    "nav.dates": "Даты",
    "nav.tokens": "Токены",
    "contacts.search": "Поиск",
    "contacts.new": "Новый контакт",
    "contacts.empty": "Список контактов пуст",
    "contacts.notFound": "Ничего не найдено",
    "contacts.ageYears": "— {age} лет",
    "contact.edit.newTitle": "Новый контакт",
    "contact.edit.notFound": "Контакт не найден",
    "contact.edit.displayName": "Отображаемое имя *",
    "contact.edit.givenName": "Имя",
    "contact.edit.familyName": "Фамилия",
    "contact.edit.organization": "Организация",
    "contact.edit.validation.displayName": "Отображаемое имя обязательно",
    "contact.edit.validation.dates": "Проверьте важные даты: месяц 1–12, день 1–31",
    "contact.edit.saveError": "Не удалось сохранить",
    "contact.edit.conflict": "Контакт изменился. Скопируйте свои правки, затем обновите страницу.",
    "contact.edit.deleteError": "Не удалось удалить контакт",
    "contact.edit.delete": "Удалить контакт",
    "contact.edit.deleteTitle": "Удалить контакт?",
    "contact.edit.deleteText": "Контакт «{name}» будет удалён безвозвратно.",
    "contact.edit.photo.upload": "Загрузить фото",
    "contact.edit.photo.remove": "Удалить фото",
    "contact.edit.photo.preview": "Предпросмотр фото",
    "contact.edit.photo.readError": "Не удалось прочитать файл изображения",
    "phones.title": "Телефоны",
    "emails.title": "Email",
    "dates.sectionTitle": "Важные даты",
    "entry.empty": "Пока ничего не добавлено",
    "phoneLabel.mobile": "Мобильный",
    "phoneLabel.home": "Домашний",
    "phoneLabel.work": "Рабочий",
    "phoneLabel.other": "Другой",
    "field.day": "День",
    "field.month": "Месяц",
    "field.year": "Год",
    "field.yearUnknown": "Год неизвестен",
    "field.customLabel": "Название",
    "dateKind.birthday": "День рождения",
    "dateKind.anniversary": "Годовщина",
    "dateKind.custom": "Другое",
    "events.title": "Даты",
    "events.empty": "Ближайшие 90 дней: важных дат нет",
    "events.turns": "исполняется {age}",
    "tokens.title": "Токены",
    "tokens.create": "Создать токен",
    "tokens.creating": "Создание…",
    "tokens.empty": "Нет токенов. Создайте токен для DAVx5/KOrganizer.",
    "tokens.createError": "Не удалось создать токен",
    "tokens.deleteError": "Не удалось удалить токен",
    "tokens.name": "Название",
    "tokens.prefix": "Префикс",
    "tokens.createdAt": "Создан",
    "tokens.lastUsed": "Последнее использование",
    "tokens.neverUsed": "ещё не использовался",
    "tokens.createdAtLabel": "Создан:",
    "tokens.usedLabel": "Использован:",
    "tokens.placeholder": "DAVx5-телефон",
    "tokens.deleteTitle": "Удалить токен?",
    "tokens.deleteText": "Токен «{name}» будет удалён. DAV-клиенты с этим токеном потеряют доступ.",
    "tokens.secretTitle": "Токен создан",
    "tokens.secretWarning":
      "Скопируйте секрет сейчас — он больше не будет показан. Используйте его как пароль (имя пользователя = название токена) в DAV-клиенте.",
    "tokens.copy": "Скопировать",
    "tokens.copied": "Скопировано",
    "login.required": "Требуется вход",
    "login.login": "Войти",
    "user.aria": "Пользователь",
    "user.logout": "Выйти",
    "theme.aria": "Сменить тему",
    "theme.light": "Тема: светлая",
    "theme.dark": "Тема: тёмная",
    "theme.system": "Тема: системная",
    "language.aria": "Язык",
    "language.tooltip": "Язык",
  },
  en: {
    "app.title": "Contacts",
    "common.loading": "Loading…",
    "common.loadError": "Failed to load",
    "common.cancel": "Cancel",
    "common.close": "Close",
    "common.create": "Create",
    "common.delete": "Delete",
    "common.add": "Add",
    "common.back": "Back",
    "common.save": "Save",
    "common.saving": "Saving…",
    "common.type": "Type",
    "nav.dates": "Dates",
    "nav.tokens": "Tokens",
    "contacts.search": "Search",
    "contacts.new": "New contact",
    "contacts.empty": "The contact list is empty",
    "contacts.notFound": "Nothing found",
    "contacts.ageYears": "— {age} years",
    "contact.edit.newTitle": "New contact",
    "contact.edit.notFound": "Contact not found",
    "contact.edit.displayName": "Display name *",
    "contact.edit.givenName": "First name",
    "contact.edit.familyName": "Last name",
    "contact.edit.organization": "Organization",
    "contact.edit.validation.displayName": "Display name is required",
    "contact.edit.validation.dates": "Check the important dates: month 1–12, day 1–31",
    "contact.edit.saveError": "Could not save",
    "contact.edit.conflict": "This contact has changed. Copy your edits before reloading the page.",
    "contact.edit.deleteError": "Could not delete the contact",
    "contact.edit.delete": "Delete contact",
    "contact.edit.deleteTitle": "Delete contact?",
    "contact.edit.deleteText": "The contact \"{name}\" will be deleted permanently.",
    "contact.edit.photo.upload": "Upload photo",
    "contact.edit.photo.remove": "Remove photo",
    "contact.edit.photo.preview": "Photo preview",
    "contact.edit.photo.readError": "Could not read the image file",
    "phones.title": "Phones",
    "emails.title": "Email",
    "dates.sectionTitle": "Important dates",
    "entry.empty": "Nothing added yet",
    "phoneLabel.mobile": "Mobile",
    "phoneLabel.home": "Home",
    "phoneLabel.work": "Work",
    "phoneLabel.other": "Other",
    "field.day": "Day",
    "field.month": "Month",
    "field.year": "Year",
    "field.yearUnknown": "Year unknown",
    "field.customLabel": "Label",
    "dateKind.birthday": "Birthday",
    "dateKind.anniversary": "Anniversary",
    "dateKind.custom": "Other",
    "events.title": "Dates",
    "events.empty": "No important dates in the next 90 days",
    "events.turns": "turns {age}",
    "tokens.title": "Tokens",
    "tokens.create": "Create token",
    "tokens.creating": "Creating…",
    "tokens.empty": "No tokens yet. Create one for DAVx5/KOrganizer.",
    "tokens.createError": "Could not create the token",
    "tokens.deleteError": "Could not delete the token",
    "tokens.name": "Name",
    "tokens.prefix": "Prefix",
    "tokens.createdAt": "Created",
    "tokens.lastUsed": "Last used",
    "tokens.neverUsed": "never used yet",
    "tokens.createdAtLabel": "Created:",
    "tokens.usedLabel": "Used:",
    "tokens.placeholder": "DAVx5-phone",
    "tokens.deleteTitle": "Delete token?",
    "tokens.deleteText": "The token \"{name}\" will be deleted. DAV clients using it will lose access.",
    "tokens.secretTitle": "Token created",
    "tokens.secretWarning":
      "Copy the secret now — it will never be shown again. Use it as the password (username = the token name) in your DAV client.",
    "tokens.copy": "Copy",
    "tokens.copied": "Copied",
    "login.required": "Sign-in required",
    "login.login": "Sign in",
    "user.aria": "User",
    "user.logout": "Sign out",
    "theme.aria": "Switch theme",
    "theme.light": "Theme: light",
    "theme.dark": "Theme: dark",
    "theme.system": "Theme: system",
    "language.aria": "Language",
    "language.tooltip": "Language",
  },
};

export type TranslateFn = (key: string, params?: Record<string, string | number>) => string;

/** Translate a key in the given locale; unknown keys fall back to the key. */
export function t(locale: Locale, key: string, params?: Record<string, string | number>): string {
  const template = messages[locale][key] ?? messages.ru[key];
  if (template === undefined) return key;
  if (params === undefined) return template;
  return template.replace(/\{(\w+)\}/g, (match, name: string) => {
    const value = params[name];
    return value === undefined ? match : String(value);
  });
}

export function isLocale(value: unknown): value is Locale {
  return value === "ru" || value === "en";
}

/** The stored user choice, or null when none was persisted yet. */
export function storedLocale(): Locale | null {
  try {
    const value = localStorage.getItem(LOCALE_STORAGE_KEY);
    if (isLocale(value)) return value;
  } catch {
    // localStorage unavailable
  }
  return null;
}

export interface LocaleState {
  locale: Locale;
  /** `persist = false` changes the state without storing it (server default). */
  setLocale: (locale: Locale, persist?: boolean) => void;
  t: TranslateFn;
}

/** Locale state with persistence (localStorage["contactdav-locale"], default ru). */
export function useLocale(): LocaleState {
  const [locale, setLocaleState] = useState<Locale>(() => storedLocale() ?? "ru");

  const setLocale = (next: Locale, persist = true) => {
    setLocaleState(next);
    if (!persist) return;
    try {
      localStorage.setItem(LOCALE_STORAGE_KEY, next);
    } catch {
      // persisting is best-effort
    }
  };

  const translate: TranslateFn = (key, params) => t(locale, key, params);

  return { locale, setLocale, t: translate };
}

export const LocaleContext = createContext<LocaleState | null>(null);

/** Context-aware accessor used by widgets; falls back to a local hook. */
export function useLocaleState(): LocaleState {
  const fromContext = useContext(LocaleContext);
  const local = useLocale();
  return fromContext ?? local;
}
