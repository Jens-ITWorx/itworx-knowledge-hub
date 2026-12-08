import { afterEach, describe, expect, it, vi } from "vitest";
import { newUuid } from "./uuid";

const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

describe("newUuid", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("uses the native generator when the page is a secure context", () => {
    const randomUUID = vi.fn(() => "11111111-1111-4111-8111-111111111111");
    vi.stubGlobal("crypto", { ...globalThis.crypto, randomUUID });

    expect(newUuid()).toBe("11111111-1111-4111-8111-111111111111");
    expect(randomUUID).toHaveBeenCalledOnce();
  });

  // The production deployment is served over plain HTTP on a LAN address, so
  // `crypto.randomUUID` is undefined there. Calling it directly threw during render and
  // took the whole knowledge editor down behind the route error boundary.
  it("still produces a valid v4 identifier without crypto.randomUUID", () => {
    const getRandomValues = globalThis.crypto.getRandomValues.bind(globalThis.crypto);
    vi.stubGlobal("crypto", { getRandomValues });

    const id = newUuid();

    expect(id).toMatch(UUID_V4);
    expect(id).not.toBe(newUuid());
  });

  it("never throws even when Web Crypto is missing entirely", () => {
    vi.stubGlobal("crypto", undefined);

    expect(newUuid()).toMatch(UUID_V4);
  });
});
