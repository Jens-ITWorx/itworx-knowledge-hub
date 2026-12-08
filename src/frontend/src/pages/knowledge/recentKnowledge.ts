import type { PageDetail } from "../../api/knowledgeTypes";

/**
 * Before M10 (ADR-038), recent pages lived only in this browser's localStorage. Recent
 * visits are now recorded on the server per user; this module only reads the old
 * browser list so the user can take it over explicitly, and remembers per user that
 * the takeover offer was completed or dismissed. It never deletes the old list.
 */
export type RecentKnowledgePage = Pick<PageDetail, "id" | "title" | "slug" | "documentType" | "updatedAt">;

const storageKey = (userId: string) => `itworx.preferences.v1.${userId}.recent-knowledge`;
const takeoverKey = (userId: string) => `itworx.preferences.v1.${userId}.personal-navigation-takeover`;

export function readRecentKnowledge(userId: string): RecentKnowledgePage[] {
  try {
    const parsed = JSON.parse(window.localStorage.getItem(storageKey(userId)) ?? "[]") as unknown;
    if (!Array.isArray(parsed)) return [];
    return parsed
      .filter((item): item is RecentKnowledgePage =>
        typeof item === "object" && item !== null && typeof (item as { id?: unknown }).id === "string" && "title" in item)
      .slice(0, 8);
  } catch {
    return [];
  }
}

export function isPersonalNavigationTakeoverSettled(userId: string): boolean {
  try {
    return window.localStorage.getItem(takeoverKey(userId)) === "settled";
  } catch {
    return false;
  }
}

/** Marks the takeover offer as done or dismissed for this user in this browser. A
 * storage failure only means the (idempotent) offer may be shown again. */
export function settlePersonalNavigationTakeover(userId: string): void {
  try {
    window.localStorage.setItem(takeoverKey(userId), "settled");
  } catch {
    // Optional UI state; never block navigation on browser storage.
  }
}
