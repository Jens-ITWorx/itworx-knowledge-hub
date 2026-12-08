import type { PageDetail } from "../../api/knowledgeTypes";

export type RecentKnowledgePage = Pick<PageDetail, "id" | "title" | "slug" | "documentType" | "updatedAt">;

const storageKey = (userId: string) => `itworx.preferences.v1.${userId}.recent-knowledge`;

export function readRecentKnowledge(userId: string): RecentKnowledgePage[] {
  try {
    const parsed = JSON.parse(window.localStorage.getItem(storageKey(userId)) ?? "[]") as unknown;
    if (!Array.isArray(parsed)) return [];
    return parsed.filter((item): item is RecentKnowledgePage => typeof item === "object" && item !== null && "id" in item && "title" in item).slice(0, 8);
  } catch {
    return [];
  }
}

export function recordRecentKnowledge(userId: string, page: PageDetail): void {
  const item: RecentKnowledgePage = { id: page.id, title: page.title, slug: page.slug, documentType: page.documentType, updatedAt: page.updatedAt };
  const next = [item, ...readRecentKnowledge(userId).filter((existing) => existing.id !== page.id)].slice(0, 8);
  window.localStorage.setItem(storageKey(userId), JSON.stringify(next));
}
