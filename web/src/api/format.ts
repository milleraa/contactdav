// Pure formatting helpers (unit-tested). No React, no I/O.
import type { Locale } from "../i18n";

/** Russian month names in genitive case: "января", "февраля", ... */
const MONTHS_GENITIVE = [
  "января",
  "февраля",
  "марта",
  "апреля",
  "мая",
  "июня",
  "июля",
  "августа",
  "сентября",
  "октября",
  "ноября",
  "декабря",
];

/** Capitalized Russian months in nominative case: "Январь", "Февраль", ... */
const MONTHS_NOMINATIVE = [
  "Январь",
  "Февраль",
  "Март",
  "Апрель",
  "Май",
  "Июнь",
  "Июль",
  "Август",
  "Сентябрь",
  "Октябрь",
  "Ноябрь",
  "Декабрь",
];

const MONTHS_EN = [
  "January",
  "February",
  "March",
  "April",
  "May",
  "June",
  "July",
  "August",
  "September",
  "October",
  "November",
  "December",
];

const MONTHS_EN_SHORT = [
  "Jan",
  "Feb",
  "Mar",
  "Apr",
  "May",
  "Jun",
  "Jul",
  "Aug",
  "Sep",
  "Oct",
  "Nov",
  "Dec",
];

/**
 * Format a partial date:
 * - ru with year:    "20 мая 1990 г."
 * - ru without year: "20 мая"
 * - en with year:    "May 20, 1990"
 * - en without year: "May 20"
 */
export function formatDate(
  month: number,
  day: number,
  year: number | null,
  locale: Locale = "ru",
): string {
  if (locale === "en") {
    const monthName = MONTHS_EN[month - 1] ?? "";
    if (year === null || year === undefined) {
      return `${monthName} ${day}`;
    }
    return `${monthName} ${day}, ${year}`;
  }
  const monthName = MONTHS_GENITIVE[month - 1] ?? "";
  if (year === null || year === undefined) {
    return `${day} ${monthName}`;
  }
  return `${day} ${monthName} ${year} г.`;
}

/**
 * Number of whole years between the birth date and `today`.
 * A birthday later in the current year means the person is a year younger.
 * `today` is a real Date; `birthYear/birthMonth/birthDay` are calendar numbers (month 1-12).
 */
export function ageOn(
  birthYear: number,
  birthMonth: number,
  birthDay: number,
  today: Date,
): number {
  let age = today.getFullYear() - birthYear;
  const hadBirthday =
    today.getMonth() + 1 > birthMonth ||
    (today.getMonth() + 1 === birthMonth && today.getDate() >= birthDay);
  if (!hadBirthday) age -= 1;
  return age;
}

/** Days from `today` (inclusive) until the next occurrence of month/day. Always >= 1. */
export function daysUntil(month: number, day: number, today: Date): number {
  const year = today.getFullYear();
  let target = new Date(year, month - 1, day);
  const todayMidnight = new Date(year, today.getMonth(), today.getDate());
  if (target.getTime() <= todayMidnight.getTime()) {
    target = new Date(year + 1, month - 1, day);
  }
  return Math.round((target.getTime() - todayMidnight.getTime()) / 86400000);
}

/** Initials for an avatar: first letters of up to two words. "Иван Петров" -> "ИП". */
export function initials(name: string): string {
  const parts = name
    .trim()
    .split(/\s+/)
    .filter((p) => p.length > 0)
    .slice(0, 2);
  if (parts.length === 0) return "?";
  return parts.map((p) => p[0]!.toUpperCase()).join("");
}

/** Age a person turns on their birthday in `year`, given they were born in `birthYear`. */
export function turningAge(birthYear: number, year: number): number {
  return year - birthYear;
}

/** Format a Date as local date+time: "30.11.2026 14:05" (ru) / "Nov 30, 2026 2:05 PM" (en). */
export function formatDateTime(d: Date, locale: Locale = "ru"): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  if (locale === "en") {
    const monthName = MONTHS_EN_SHORT[d.getMonth()] ?? "";
    const hours24 = d.getHours();
    const ampm = hours24 < 12 ? "AM" : "PM";
    const hours12 = hours24 % 12 === 0 ? 12 : hours24 % 12;
    return `${monthName} ${d.getDate()}, ${d.getFullYear()} ${hours12}:${pad(d.getMinutes())} ${ampm}`;
  }
  return `${pad(d.getDate())}.${pad(d.getMonth() + 1)}.${d.getFullYear()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** Month name for group headers: "Декабрь" (ru) / "December" (en). */
export function monthName(month: number, locale: Locale = "ru"): string {
  if (locale === "en") return MONTHS_EN[month - 1] ?? "";
  return MONTHS_NOMINATIVE[month - 1] ?? "";
}

export const KIND_LABELS: Record<Locale, Record<string, string>> = {
  ru: {
    birthday: "День рождения",
    anniversary: "Годовщина",
    custom: "Другое",
  },
  en: {
    birthday: "Birthday",
    anniversary: "Anniversary",
    custom: "Other",
  },
};

export function kindLabel(
  kind: string,
  customLabel: string | null,
  locale: Locale = "ru",
): string {
  if (kind === "custom") return customLabel ?? KIND_LABELS[locale].custom ?? kind;
  return KIND_LABELS[locale][kind] ?? kind;
}

export function kindEmoji(kind: string): string {
  switch (kind) {
    case "birthday":
      return "🎂";
    case "anniversary":
      return "💐";
    default:
      return "📅";
  }
}
