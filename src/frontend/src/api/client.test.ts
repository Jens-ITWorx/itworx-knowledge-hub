import { afterEach, describe, expect, it, vi } from "vitest";
import { apiGet, apiPost, ApiError, resetCsrfCache } from "./client";

// V2-R3 (docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-completeness.md): a
// genuine network failure (offline, DNS failure, connection refused) makes fetch()
// itself throw a raw browser TypeError, not an HTTP error response — previously left
// completely unhandled here, surfacing that raw, non-actionable browser string to the
// user via ToastProvider's generic Error branch instead of a clear Dutch message.
describe("api client network-failure handling", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("wraps a raw fetch rejection (offline/DNS/connection-refused) into a clear ApiError, not the raw browser message", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));

    const caught = await apiGet("/api/v1/pages/roots").catch((error: unknown) => error);

    expect(caught).toBeInstanceOf(ApiError);
    const apiError = caught as ApiError;
    expect(apiError.status).toBe(0);
    expect(apiError.message).toBe("Controleer uw internetverbinding en probeer het opnieuw.");
  });

  it("wraps a network failure on a mutating request (after the CSRF fetch would also fail) the same way", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));

    const caught = await apiPost("/api/v1/pages", { title: "Test" }).catch((error: unknown) => error);

    expect(caught).toBeInstanceOf(ApiError);
    expect((caught as ApiError).status).toBe(0);
  });

  it("still surfaces a real HTTP error response normally (unaffected by the network-failure wrapping)", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue({
        ok: false,
        status: 404,
        headers: new Headers({ "content-type": "application/problem+json" }),
        json: () => Promise.resolve({ title: "Niet gevonden", status: 404 })
      })
    );

    const caught = await apiGet("/api/v1/pages/unknown").catch((error: unknown) => error);

    expect(caught).toBeInstanceOf(ApiError);
    expect((caught as ApiError).status).toBe(404);
  });
});
