// Typed fetch client for the contacts backend (same-origin JSON API).
import type { Locale } from "../i18n";

export type DateKind = "birthday" | "anniversary" | "custom";

export type PhoneLabel = "mobile" | "home" | "work" | "other";

export interface PartialDate {
  year: number | null;
  month: number; // 1-12
  day: number; // 1-31
}

export interface PhoneEntry {
  label: PhoneLabel;
  value: string;
}

export interface EmailEntry {
  label: PhoneLabel;
  value: string;
}

export interface ContactDate {
  kind: DateKind;
  label: string | null; // non-null for "custom"
  date: PartialDate;
}

export interface ContactSummary {
  id: string;
  uid: string;
  etag: string;
  displayName: string;
  givenName: string | null;
  familyName: string | null;
  organization: string | null;
  phones: PhoneEntry[];
  emails: EmailEntry[];
  dates: ContactDate[];
  hasPhoto: boolean;
}

export interface ContactDateInput {
  kind: DateKind;
  label: string | null;
  date: PartialDate;
}

export interface CreateContact {
  displayName: string;
  givenName: string | null;
  familyName: string | null;
  organization: string | null;
  phones: PhoneEntry[];
  emails: EmailEntry[];
  dates: ContactDateInput[];
}

/**
 * UpdateContact: top-level string fields set to null mean "clear".
 * Arrays (phones, emails, dates) may be omitted entirely => unchanged;
 * if provided, they replace the stored arrays completely.
 */
export interface UpdateContact extends Partial<CreateContact> {
  displayName?: string;
}

export interface ContactEvent {
  date: string; // YYYY-MM-DD
  kind: DateKind;
  label: string | null;
  contactId: string;
  contactName: string;
}

export interface AuthStatus {
  authenticated: boolean;
  name: string | null;
  /** Server-wide default locale, used when the user has no stored choice. */
  locale: Locale;
}

export interface AppToken {
  id: string;
  name: string;
  prefix: string;
  createdAt: string; // ISO timestamp
  lastUsedAt: string | null; // ISO timestamp
}

/** Response of POST /api/tokens: the secret is shown only once, here. */
export interface AppTokenCreated extends AppToken {
  secret: string;
}

export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.name = "ApiError";
    this.status = status;
  }
}

/** Tell the app an API call was rejected with 401 (it shows the login panel). */
function noteUnauthorized(status: number): void {
  if (status === 401 && typeof window !== "undefined") {
    window.dispatchEvent(new Event("davx-unauthorized"));
  }
}

async function requestJson<T>(input: string, init?: RequestInit): Promise<T> {
  const response = await fetch(input, init);
  if (!response.ok) {
    noteUnauthorized(response.status);
    let detail = response.statusText;
    try {
      const text = await response.text();
      if (text) detail = text;
    } catch {
      // keep statusText
    }
    throw new ApiError(response.status, `HTTP ${response.status}: ${detail}`);
  }
  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

function requestOk(input: string, init?: RequestInit): Promise<void> {
  return fetch(input, init).then((response) => {
    if (!response.ok) {
      noteUnauthorized(response.status);
      throw new ApiError(response.status, `HTTP ${response.status}: ${response.statusText}`);
    }
  });
}

export function listContacts(q?: string): Promise<ContactSummary[]> {
  const trimmed = q?.trim();
  const url = trimmed ? `/api/contacts?q=${encodeURIComponent(trimmed)}` : "/api/contacts";
  return requestJson<ContactSummary[]>(url);
}

export function getContact(id: string): Promise<ContactSummary> {
  return requestJson<ContactSummary>(`/api/contacts/${encodeURIComponent(id)}`);
}

export function createContact(body: CreateContact): Promise<ContactSummary> {
  return requestJson<ContactSummary>("/api/contacts", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
}

export function updateContact(id: string, body: UpdateContact): Promise<ContactSummary> {
  return requestJson<ContactSummary>(`/api/contacts/${encodeURIComponent(id)}`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
}

export function deleteContact(id: string): Promise<void> {
  return fetch(`/api/contacts/${encodeURIComponent(id)}`, { method: "DELETE" }).then((response) => {
    if (!response.ok) {
      noteUnauthorized(response.status);
      throw new ApiError(response.status, `HTTP ${response.status}: ${response.statusText}`);
    }
  });
}

export function authStatus(): Promise<AuthStatus> {
  // NOTE: /auth/status is NOT under the /api prefix.
  return requestJson<AuthStatus>("/auth/status");
}

export function listTokens(): Promise<AppToken[]> {
  return requestJson<AppToken[]>("/api/tokens");
}

export function createToken(name: string): Promise<AppTokenCreated> {
  return requestJson<AppTokenCreated>("/api/tokens", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ name }),
  });
}

export function deleteToken(id: string): Promise<void> {
  return fetch(`/api/tokens/${encodeURIComponent(id)}`, { method: "DELETE" }).then(async (response) => {
    if (response.ok) return;
    noteUnauthorized(response.status);
    // Business-rule errors (e.g. 409 when deleting the last token) come as
    // JSON { error: "..." } — surface that text instead of the status line.
    let detail = response.statusText;
    try {
      const body = (await response.json()) as { error?: unknown };
      if (typeof body?.error === "string") detail = body.error;
    } catch {
      // keep statusText
    }
    throw new ApiError(response.status, `HTTP ${response.status}: ${detail}`);
  });
}

export function photoUrl(id: string): string {
  return `/api/contacts/${encodeURIComponent(id)}/photo`;
}

export function uploadPhoto(id: string, dataUrl: string): Promise<void> {
  return requestOk(`/api/contacts/${encodeURIComponent(id)}/photo`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ photo: dataUrl }),
  });
}

export function deletePhoto(id: string): Promise<void> {
  return requestOk(`/api/contacts/${encodeURIComponent(id)}/photo`, { method: "DELETE" });
}

function toIsoDate(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${y}-${m}-${day}`;
}

export function listEvents(from: Date, to: Date): Promise<ContactEvent[]> {
  const url = `/api/events?from=${toIsoDate(from)}&to=${toIsoDate(to)}`;
  return requestJson<ContactEvent[]>(url);
}
