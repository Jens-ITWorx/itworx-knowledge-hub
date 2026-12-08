import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  isPersonalNavigationTakeoverSettled,
  readRecentKnowledge,
  settlePersonalNavigationTakeover,
} from "./recentKnowledge";

const key = (userId: string) => `itworx.preferences.v1.${userId}.recent-knowledge`;

describe("legacy browser recent knowledge", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  it("reads the old per-user browser list, bounded and ignoring malformed entries", () => {
    window.localStorage.setItem(key("user-a"), JSON.stringify([
      { id: "one", title: "Eerste", slug: "eerste", documentType: "WikiPage", updatedAt: "2026-08-02T00:00:00Z" },
      { title: "zonder id" },
      ...Array.from({ length: 10 }, (_, index) => ({ id: `p${index}`, title: `P${index}` })),
    ]));

    const items = readRecentKnowledge("user-a");

    expect(items[0]?.id).toBe("one");
    expect(items).toHaveLength(8);
    expect(readRecentKnowledge("user-b")).toEqual([]);
  });

  it("treats unreadable storage as an empty list", () => {
    window.localStorage.setItem(key("user-a"), "{niet json");
    expect(readRecentKnowledge("user-a")).toEqual([]);
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => { throw new DOMException("Denied", "SecurityError"); });
    expect(readRecentKnowledge("user-a")).toEqual([]);
    expect(isPersonalNavigationTakeoverSettled("user-a")).toBe(false);
  });

  it("remembers per user that the takeover was settled, and survives refused writes", () => {
    settlePersonalNavigationTakeover("user-a");
    expect(isPersonalNavigationTakeoverSettled("user-a")).toBe(true);
    expect(isPersonalNavigationTakeoverSettled("user-b")).toBe(false);

    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => { throw new DOMException("Full", "QuotaExceededError"); });
    expect(() => settlePersonalNavigationTakeover("user-b")).not.toThrow();
  });

  it("never deletes the old browser list", () => {
    window.localStorage.setItem(key("user-a"), JSON.stringify([{ id: "one", title: "Eerste" }]));
    settlePersonalNavigationTakeover("user-a");
    expect(readRecentKnowledge("user-a")).toHaveLength(1);
  });
});
