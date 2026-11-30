import { describe, expect, it } from "vitest";
import { ageOn, daysUntil, formatDate, formatDateTime, initials, kindLabel, monthName } from "../api/format";

describe("formatDate", () => {
  it("formats with year as '<day> <month genitive> <year> г.'", () => {
    expect(formatDate(5, 20, 1990)).toBe("20 мая 1990 г.");
  });

  it("formats without year as '<day> <month genitive>'", () => {
    expect(formatDate(6, 1, null)).toBe("1 июня");
  });

  it("uses Russian genitive month names", () => {
    expect(formatDate(1, 5, 2020)).toBe("5 января 2020 г.");
    expect(formatDate(2, 15, 2020)).toBe("15 февраля 2020 г.");
    expect(formatDate(12, 31, 2020)).toBe("31 декабря 2020 г.");
    expect(formatDate(3, 8, null)).toBe("8 марта");
    expect(formatDate(11, 7, null)).toBe("7 ноября");
  });
});

describe("ageOn", () => {
  it("returns full years after the birthday has passed", () => {
    expect(ageOn(1990, 5, 20, new Date(2026, 10, 30))).toBe(36);
  });

  it("subtracts one year before the birthday in the same year", () => {
    expect(ageOn(1990, 12, 31, new Date(2026, 0, 1))).toBe(35);
  });

  it("counts the birthday itself as having passed", () => {
    expect(ageOn(1990, 11, 30, new Date(2026, 10, 30))).toBe(36);
  });
});

describe("daysUntil", () => {
  it("counts days to the next occurrence within the same year", () => {
    expect(daysUntil(12, 10, new Date(2026, 10, 30))).toBe(10);
  });

  it("rolls over to next year when the date already passed this year", () => {
    // Today: 2026-11-30. Jan 15 already passed, so target is 2027-01-15 => 46 days.
    expect(daysUntil(1, 15, new Date(2026, 10, 30))).toBe(46);
  });

  it("returns >= 1 for today itself (rolls to next year)", () => {
    expect(daysUntil(11, 30, new Date(2026, 10, 30))).toBe(365);
  });
});

describe("initials", () => {
  it("takes first letters of first two words", () => {
    expect(initials("Иван Петров")).toBe("ИП");
  });

  it("uses a single letter for one-word names", () => {
    expect(initials("Мария")).toBe("М");
  });

  it("returns ? for empty or blank names", () => {
    expect(initials("")).toBe("?");
    expect(initials("   ")).toBe("?");
  });

  it("ignores extra whitespace and extra words", () => {
    expect(initials("  Иван   Петров   Сидоров ")).toBe("ИП");
  });
});

describe("kindLabel", () => {
  it("maps standard kinds to Russian labels", () => {
    expect(kindLabel("birthday", null)).toBe("День рождения");
    expect(kindLabel("anniversary", null)).toBe("Годовщина");
  });

  it("uses the custom label when present", () => {
    expect(kindLabel("custom", "Свадьба")).toBe("Свадьба");
  });

  it("maps standard kinds to English labels", () => {
    expect(kindLabel("birthday", null, "en")).toBe("Birthday");
    expect(kindLabel("anniversary", null, "en")).toBe("Anniversary");
    expect(kindLabel("custom", null, "en")).toBe("Other");
  });
});

describe("formatDateTime", () => {
  it("formats local date and time with leading zeros", () => {
    expect(formatDateTime(new Date(2026, 10, 30, 14, 5))).toBe("30.11.2026 14:05");
    expect(formatDateTime(new Date(2026, 0, 2, 9, 7))).toBe("02.01.2026 09:07");
  });

  it("formats English dates with an abbreviated month and AM/PM", () => {
    expect(formatDateTime(new Date(2026, 10, 30, 14, 5), "en")).toBe("Nov 30, 2026 2:05 PM");
    expect(formatDateTime(new Date(2026, 0, 2, 0, 7), "en")).toBe("Jan 2, 2026 12:07 AM");
  });
});

describe("formatDate (en)", () => {
  it("formats with year as 'December 15, 1990'", () => {
    expect(formatDate(12, 15, 1990, "en")).toBe("December 15, 1990");
  });

  it("formats without year as 'January 20'", () => {
    expect(formatDate(1, 20, null, "en")).toBe("January 20");
  });
});

describe("monthName", () => {
  it("returns capitalized nominative months for ru", () => {
    expect(monthName(12)).toBe("Декабрь");
    expect(monthName(1)).toBe("Январь");
  });

  it("returns English months", () => {
    expect(monthName(12, "en")).toBe("December");
  });
});
