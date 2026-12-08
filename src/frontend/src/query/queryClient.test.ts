import { describe, expect, it } from "vitest";
import { ApiError } from "../api/client";
import { createQueryClient } from "./queryClient";

describe("server state", () => {
  it("deduplicates concurrent reads and keeps fresh data", async () => {
    const client = createQueryClient();
    let calls = 0;
    const options = { queryKey: ["services", "one"], queryFn: () => { calls++; return Promise.resolve({ name: "one" }); } };
    const [first, second] = await Promise.all([client.fetchQuery(options), client.fetchQuery(options)]);
    expect(first).toEqual(second);
    await client.fetchQuery(options);
    expect(calls).toBe(1);
    await client.invalidateQueries({ queryKey: ["services"] });
    await client.fetchQuery(options);
    expect(calls).toBe(2);
    client.clear();
  });

  it("does not retry forbidden or conflicting reads", async () => {
    for (const status of [401, 403, 404, 409, 412, 428]) {
      const client = createQueryClient();
      let calls = 0;
      await expect(client.fetchQuery({ queryKey: [status], queryFn: () => { calls++; return Promise.reject(new ApiError(status, { status })); } })).rejects.toBeInstanceOf(ApiError);
      expect(calls).toBe(1);
      client.clear();
    }
  });

  it("isolates caches between authenticated sessions", () => {
    const first = createQueryClient();
    const second = createQueryClient();
    first.setQueryData(["knowledge", "private"], { body: "private" });
    expect(second.getQueryData(["knowledge", "private"])).toBeUndefined();
    first.clear();
    expect(first.getQueryData(["knowledge", "private"])).toBeUndefined();
    second.clear();
  });
});
