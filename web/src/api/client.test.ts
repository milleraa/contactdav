import { afterEach, describe, expect, it, vi } from "vitest";
import {
  ApiError,
  authStatus,
  createContact,
  createToken,
  deleteContact,
  deletePhoto,
  deleteToken,
  listContacts,
  listEvents,
  listTokens,
  updateContact,
  uploadPhoto,
} from "./client";

function mockFetchOnce(body: unknown, ok = true, status = 200): void {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockResolvedValue({
      ok,
      status,
      statusText: "status text",
      json: () => Promise.resolve(body),
      text: () => Promise.resolve(body === undefined ? "" : JSON.stringify(body)),
    }),
  );
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("listContacts", () => {
  it("fetches all contacts without a query parameter when q is empty", async () => {
    mockFetchOnce([]);
    await listContacts("");
    expect(fetch).toHaveBeenCalledWith("/api/contacts", undefined);
  });

  it("encodes the search string into q", async () => {
    mockFetchOnce([]);
    await listContacts("Иван П");
    expect(fetch).toHaveBeenCalledWith("/api/contacts?q=%D0%98%D0%B2%D0%B0%D0%BD%20%D0%9F", undefined);
  });

  it("trims the query before sending", async () => {
    mockFetchOnce([]);
    await listContacts("  ");
    expect(fetch).toHaveBeenLastCalledWith("/api/contacts", undefined);
  });
});

describe("listEvents", () => {
  it("builds from/to query parameters as YYYY-MM-DD", async () => {
    mockFetchOnce([]);
    await listEvents(new Date(2026, 10, 30), new Date(2027, 1, 28));
    expect(fetch).toHaveBeenCalledWith("/api/events?from=2026-11-30&to=2027-02-28", undefined);
  });

  it("zero-pads single-digit months and days", async () => {
    mockFetchOnce([]);
    await listEvents(new Date(2026, 0, 5), new Date(2026, 2, 9));
    expect(fetch).toHaveBeenLastCalledWith("/api/events?from=2026-01-05&to=2026-03-09", undefined);
  });
});

describe("createContact", () => {
  it("POSTs a JSON body to /api/contacts", async () => {
    const created = { id: "x.vcf", uid: "x" };
    mockFetchOnce(created, true, 201);
    const result = await createContact({
      displayName: "Иван",
      givenName: "Иван",
      familyName: null,
      organization: null,
      phones: [],
      emails: [],
      dates: [],
    });
    expect(result).toEqual(created);
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/contacts");
    expect(init?.method).toBe("POST");
    expect(init?.headers).toEqual({ "Content-Type": "application/json" });
    expect(JSON.parse(init?.body as string)).toMatchObject({ displayName: "Иван" });
  });
});

describe("updateContact", () => {
  it("PUTs a JSON body to /api/contacts/{id}", async () => {
    mockFetchOnce({ id: "uid123.vcf" });
    await updateContact("uid123.vcf", { displayName: "Новое имя", organization: null }, '"abc"');
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/contacts/uid123.vcf");
    expect(init?.method).toBe("PUT");
    expect(new Headers(init?.headers).get("If-Match")).toBe('"abc"');
    const body = JSON.parse(init?.body as string) as Record<string, unknown>;
    expect(body["displayName"]).toBe("Новое имя");
    expect(body["organization"]).toBeNull();
    // Arrays omitted in UpdateContact must not be serialized.
    expect(body).not.toHaveProperty("phones");
  });

  it("url-encodes ids with special characters", async () => {
    mockFetchOnce({ id: "a b.vcf" });
    await updateContact("a b.vcf", { displayName: "x" }, '"abc"');
    expect((fetch as ReturnType<typeof vi.fn>).mock.calls[0]?.[0]).toBe(
      "/api/contacts/a%20b.vcf",
    );
  });
});

describe("delete endpoints", () => {
  it("DELETEs the contact", async () => {
    mockFetchOnce(undefined, true, 204);
    await deleteContact("uid123.vcf", '"abc"');
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/contacts/uid123.vcf");
    expect(init?.method).toBe("DELETE");
    expect(new Headers(init?.headers).get("If-Match")).toBe('"abc"');
  });

  it("DELETEs the photo", async () => {
    mockFetchOnce(undefined, true, 204);
    await deletePhoto("uid123.vcf");
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/contacts/uid123.vcf/photo");
    expect(init?.method).toBe("DELETE");
  });
});

describe("uploadPhoto", () => {
  it("PUTs the data URL as JSON", async () => {
    mockFetchOnce(undefined, true, 204);
    await uploadPhoto("uid123.vcf", "data:image/jpeg;base64,abc");
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/contacts/uid123.vcf/photo");
    expect(init?.method).toBe("PUT");
    expect(JSON.parse(init?.body as string)).toEqual({
      photo: "data:image/jpeg;base64,abc",
    });
  });
});

describe("authStatus", () => {
  it("fetches /auth/status (NOT under /api) and returns the payload", async () => {
    mockFetchOnce({ authenticated: true, name: "Иван", locale: "ru" });
    const result = await authStatus();
    expect(fetch).toHaveBeenCalledWith("/auth/status", undefined);
    expect(result).toEqual({ authenticated: true, name: "Иван", locale: "ru" });
  });
});

describe("listTokens", () => {
  it("GETs /api/tokens", async () => {
    mockFetchOnce([]);
    const result = await listTokens();
    expect(result).toEqual([]);
    expect(fetch).toHaveBeenCalledWith("/api/tokens", undefined);
  });
});

describe("createToken", () => {
  it("POSTs { name } to /api/tokens and returns the one-time secret", async () => {
    const created = {
      id: "t1",
      name: "DAVx5-телефон",
      prefix: "davx_abc",
      createdAt: "2026-11-30T10:00:00Z",
      secret: "s3cr3t-value",
    };
    mockFetchOnce(created, true, 201);
    const result = await createToken("DAVx5-телефон");
    expect(result).toEqual(created);
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/tokens");
    expect(init?.method).toBe("POST");
    expect(init?.headers).toEqual({ "Content-Type": "application/json" });
    expect(JSON.parse(init?.body as string)).toEqual({ name: "DAVx5-телефон" });
  });
});

describe("deleteToken", () => {
  it("DELETEs /api/tokens/{id}", async () => {
    mockFetchOnce(undefined, true, 204);
    await deleteToken("t1");
    const [url, init] = (fetch as ReturnType<typeof vi.fn>).mock.calls[0] as [
      string,
      RequestInit | undefined,
    ];
    expect(url).toBe("/api/tokens/t1");
    expect(init?.method).toBe("DELETE");
  });

  it("url-encodes ids with special characters", async () => {
    mockFetchOnce(undefined, true, 204);
    await deleteToken("a b");
    expect((fetch as ReturnType<typeof vi.fn>).mock.calls[0]?.[0]).toBe("/api/tokens/a%20b");
  });

  it("surfaces the backend error field on 409", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue({
        ok: false,
        status: 409,
        statusText: "Conflict",
        json: () => Promise.resolve({ error: "Нельзя удалить последний токен" }),
        text: () => Promise.resolve("{}"),
      }),
    );
    await expect(deleteToken("t1")).rejects.toMatchObject({
      name: "ApiError",
      status: 409,
      message: expect.stringContaining("Нельзя удалить последний токен"),
    });
  });
});

describe("error handling", () => {
  it("throws ApiError with the status for non-2xx responses", async () => {
    mockFetchOnce({ message: "not found" }, false, 404);
    await expect(getContact404()).rejects.toMatchObject({
      name: "ApiError",
      status: 404,
    });
  });

  it("rejects POST with 500", async () => {
    mockFetchOnce({}, false, 500);
    await expect(
      createContact({
        displayName: "x",
        givenName: null,
        familyName: null,
        organization: null,
        phones: [],
        emails: [],
        dates: [],
      }),
    ).rejects.toBeInstanceOf(ApiError);
  });
});

async function getContact404(): Promise<unknown> {
  const { getContact } = await import("./client");
  return getContact("missing.vcf");
}
