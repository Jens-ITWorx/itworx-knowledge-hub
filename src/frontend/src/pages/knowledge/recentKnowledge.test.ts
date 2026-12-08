import { beforeEach, describe, expect, it } from "vitest";
import type { PageDetail } from "../../api/knowledgeTypes";
import { readRecentKnowledge, recordRecentKnowledge } from "./recentKnowledge";

function page(id: string, title: string): PageDetail {
  return { id, title, slug: title.toLowerCase(), documentType: "WikiPage", updatedAt: "2026-08-02T00:00:00Z" } as PageDetail;
}

describe("recent knowledge", () => {
  beforeEach(() => window.localStorage.clear());

  it("keeps recents per user, deduplicated and most-recent first", () => {
    recordRecentKnowledge("user-a", page("one", "Eerste"));
    recordRecentKnowledge("user-a", page("two", "Tweede"));
    recordRecentKnowledge("user-a", page("one", "Eerste bijgewerkt"));

    expect(readRecentKnowledge("user-a").map((item) => item.id)).toEqual(["one", "two"]);
    expect(readRecentKnowledge("user-a")[0]?.title).toBe("Eerste bijgewerkt");
    expect(readRecentKnowledge("user-b")).toEqual([]);
  });
});
